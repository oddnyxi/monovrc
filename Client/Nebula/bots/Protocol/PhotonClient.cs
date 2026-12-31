// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace NebulaLocal.Protocol
{
    public sealed class PhotonClient : IDisposable
    {
        private readonly UdpClient _sock;
        private readonly IPEndPoint _server;
        private readonly uint _challenge = (uint)new Random().Next(1, int.MaxValue);
        private readonly object _lock = new();
        private readonly Dictionary<byte, uint> _out = new();

        private sealed class Sent
        {
            public byte[] Cmd;
            public long At = Environment.TickCount64;
            public int Tries;
        }

        private readonly Dictionary<string, Sent> _unacked = new();
        private readonly List<byte[]> _acks = new();
        private long _pinged;
        private readonly Dictionary<byte, (uint next, Dictionary<uint, Command> held)> _in = new();
        private readonly Dictionary<uint, (byte[] buf, int got, uint count)> _frags = new();
        private readonly List<Message> _log = new();
        private readonly List<Action> _waiters = new();
        private readonly Timer _timer;
        private ushort _id;
        private int _unrelI;
        private byte[] _secret;
        private volatile bool _dead;
        private const int MaxBody = 1000;

        private long _clock;
        public int ServerTime => unchecked((int)(Interlocked.Read(ref _clock) + Environment.TickCount64));
        public ushort PeerId => _id;
        public bool Encrypted => _secret != null;

        public event Action<Message> OnEvent;
        public event Action<string> OnLog;
        public event Action OnLost;
        private long _heard = Environment.TickCount64;
        private const int LostMs = 10000;

        public PhotonClient(string host, int port)
        {
            if (!IPAddress.TryParse(host, out var ip))
                ip = Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork);
            _server = new IPEndPoint(ip, port);
            _sock = new UdpClient(0, AddressFamily.InterNetwork);
            try
            {
                _sock.Client.ReceiveBufferSize = 1 << 18;
            }
            catch (SocketException)
            {
            }

            if (OperatingSystem.IsWindows())
                try
                {
                    _sock.Client.IOControl(unchecked((int)0x9800000C), new byte[4], null);
                }
                catch (SocketException)
                {
                }

            _timer = new Timer(_ =>
            {
                try
                {
                    Tick();
                }
                catch (Exception e)
                {
                    OnLog?.Invoke("tick: " + e.Message);
                }
            }, null, Timeout.Infinite, Timeout.Infinite);
        }

        public async Task ConnectAsync(int timeoutMs = 8000)
        {
            _ = Task.Run(ReceiveLoop);
            _timer.Change(150, 150);
            lock (_lock)
            {
                _out[255] = 0;
            }

            Reliable(Cmd.Connect, new byte[32], 255);
            await WaitUntil(() => _id != 0, "verify", timeoutMs);
            var init = new byte[]
            {
                0xf3,
                Codec.TInit,
                1,
                8
            }.Concat(System.Text.Encoding.ASCII.GetBytes("NebulaLocal".PadRight(16, '\0'))).ToArray();
            Reliable(Cmd.Reliable, init, 0);
            await Wait(m => m.Type == Codec.TInitResp, "init response", 0, timeoutMs);
        }

        public async Task SecureAsync(int timeoutMs = 8000)
        {
            var kx = new KeyExchange();
            Send(Codec.Internal(0, new (byte, byte[])[] { (1, Codec.W.Bytes(kx.PublicKey)) }), 0, true);
            var r = await Wait(m => m.Type == Codec.TInternalResp && m.Code == 0, "key exchange", 0, timeoutMs);
            _secret = kx.Derive(r.P(1).Bytes);
        }

        public async Task<Message> CallAsync(
            byte op, IReadOnlyList<(byte, byte[])> p, bool encrypt = false, int timeoutMs = 10000)
        {
            int from;
            lock (_lock)
                from = _log.Count;
            Op(op, p, encrypt);
            return await Wait(m => m.Type == Codec.TOpResp && m.Code == op, $"op {op}", from, timeoutMs);
        }

        public void Op(
            byte op, IReadOnlyList<(byte, byte[])> p, bool encrypt = false, bool reliable = true)
            => SendMessage(Codec.Op(op, p), 0, encrypt, reliable);

        public void Raise(
            byte evCode, IReadOnlyList<(byte, byte[])> p, bool reliable = true, bool encrypt = false)
            => SendMessage(Codec.Op(253, p), 0, encrypt, reliable);

        private void SendMessage(byte[] msg, byte channel, bool encrypt, bool reliable = true)
        {
            if (encrypt)
            {
                if (_secret == null)
                    throw new InvalidOperationException("not secured");
                var body = Aes256.Encrypt(msg.Skip(2).ToArray(), _secret);
                msg = new byte[] { 0xf3, (byte)(msg[1] | 0x80) }.Concat(body).ToArray();
            }

            Send(msg, channel, reliable);
        }

        private void Send(byte[] msg, byte channel, bool reliable)
        {
            if (_dead)
                return;
            if (!reliable && msg.Length <= MaxBody)
            {
                uint s;
                lock (_lock)
                {
                    s = PeekSeq(channel);
                }

                Raw(
                    new[] {
                        Wire.Make(
                            Cmd.Unreliable, channel, 0, s, msg,
                            new[] { (uint)System.Threading.Interlocked.Increment(ref _unrelI) })
                    });
                return;
            }

            if (msg.Length <= MaxBody)
            {
                Reliable(Cmd.Reliable, msg, channel);
                return;
            }

            int count = (msg.Length + MaxBody - 1) / MaxBody;
            uint start;
            lock (_lock)
            {
                start = PeekSeq(channel) + 1;
                for (int i = 0; i < count; i++)
                {
                    var part = msg.Skip(i * MaxBody).Take(MaxBody).ToArray();
                    ReliableFrag(channel, part, start, (uint)count, (uint)i, (uint)msg.Length, (uint)(i * MaxBody));
                }
            }
        }

        private uint Seq(byte ch)
        {
            _out.TryGetValue(ch, out var c);
            c++;
            _out[ch] = c;
            return c;
        }

        private uint PeekSeq(byte ch)
        {
            _out.TryGetValue(ch, out var c);
            return c;
        }

        private void Reliable(byte type, byte[] payload, byte channel)
        {
            lock (_lock)
            {
                uint seq = Seq(channel);
                var cmd = Wire.Make(type, channel, 1, seq, payload);
                _unacked[$"{channel}:{seq}"] = new Sent { Cmd = cmd };
                Raw(new[] { cmd });
            }
        }

        private void ReliableFrag(
            byte channel, byte[] part, uint start, uint count, uint index, uint total, uint offset)
        {
            lock (_lock)
            {
                uint seq = Seq(channel);
                var cmd = Wire.Make(Cmd.Fragment, channel, 1, seq, part, new[] { start, count, index, total, offset });
                _unacked[$"{channel}:{seq}"] = new Sent { Cmd = cmd };
                Raw(new[] { cmd });
            }
        }

        private void Raw(IReadOnlyList<byte[]> cmds)
        {
            try
            {
                var f = Wire.Frame(_challenge, cmds, (uint)Environment.TickCount, _id == 0 ? (ushort)0xffff : _id);
                _sock.Send(f, f.Length, _server);
            }
            catch
            {
            }
        }

        private void Tick()
        {
            if (!_dead && _id != 0 && Environment.TickCount64 - _heard > LostMs)
            {
                Lost();
                return;
            }

            lock (_lock)
            {
                if (_dead)
                    return;
                long now = Environment.TickCount64;
                List<byte[]> again = null;
                foreach (var u in _unacked.Values)
                    if (now - u.At >= 300 << Math.Min(u.Tries, 2))
                    {
                        u.At = now;
                        u.Tries++;
                        (again ??= new()).Add(u.Cmd);
                    }

                if (again != null)
                    foreach (var c in again)
                        Raw(new[] { c });
                if (_id != 0 && now - _pinged >= 2000 && now - _heard >= 500 || _id != 0 && now - _pinged >= 4000)
                {
                    _pinged = now;
                    uint seq = Seq(255);
                    var c = Wire.Make(Cmd.Ping, 255, 1, seq);
                    _unacked[$"255:{seq}"] = new Sent { Cmd = c };
                    Raw(new[] { c });
                }
            }
        }

        private async Task ReceiveLoop()
        {
            while (!_dead)
            {
                UdpReceiveResult res;
                try
                {
                    if (_sock.Available == 0)
                        Flush();
                    res = await _sock.ReceiveAsync();
                }
                catch (SocketException e)when (!_dead && e.SocketErrorCode == SocketError.ConnectionReset)
                {
                    continue;
                }
                catch
                {
                    break;
                }

                if (!res.RemoteEndPoint.Address.Equals(_server.Address) || res.RemoteEndPoint.Port != _server.Port)
                    continue;
                try
                {
                    Receive(res.Buffer);
                }
                catch (Exception e)
                {
                    OnLog?.Invoke($"receive error: {e.Message}");
                }
            }
        }

        private void Receive(byte[] b)
        {
            var p = Wire.Parse(b, b.Length);
            if (p == null || p.Challenge != _challenge)
                return;
            _heard = Environment.TickCount64;
            if (p.Commands.Any(c => c.Type == Cmd.Disconnect))
            {
                Lost();
                return;
            }

            Interlocked.Exchange(ref _clock, (long)p.Timestamp - Environment.TickCount64);
            var deliver = new List<byte[]>();
            lock (_lock)
            {
                foreach (var c in p.Commands)
                {
                    if (c.Type == Cmd.Ack)
                    {
                        if (c.Payload.Length >= 4)
                            _unacked.Remove($"{c.Channel}:{Be32(c.Payload, 0)}");
                        continue;
                    }

                    if (c.Type == Cmd.Verify)
                    {
                        _id = (ushort)((c.Payload[0] << 8) | c.Payload[1]);
                    }

                    if (c.Reliable)
                    {
                        _acks.Add(Wire.Ack(c, p.Timestamp));
                        if (_acks.Count >= 40)
                            Flush();
                    }

                    if (c.Type == Cmd.Unreliable)
                    {
                        deliver.Add(c.Payload);
                        continue;
                    }

                    if (c.Type != Cmd.Reliable && c.Type != Cmd.Fragment)
                        continue;
                    if (!_in.TryGetValue(c.Channel, out var s))
                    {
                        s = (c.Channel == 255 ? 1u : 1u, new Dictionary<uint, Command>());
                    }

                    if (c.Seq >= s.next)
                        s.held[c.Seq] = c;
                    while (s.held.TryGetValue(s.next, out var x))
                    {
                        s.held.Remove(s.next);
                        s.next++;
                        if (x.Type == Cmd.Reliable)
                            deliver.Add(x.Payload);
                        else
                        {
                            if (!_frags.TryGetValue(x.FragStart, out var f))
                                f = (new byte[x.FragTotal], 0, x.FragCount);
                            Array.Copy(x.Payload, 0, f.buf, (int)x.FragOffset, x.Payload.Length);
                            f.got++;
                            _frags[x.FragStart] = f;
                            if (f.got == f.count)
                            {
                                _frags.Remove(x.FragStart);
                                deliver.Add(f.buf);
                            }
                        }
                    }

                    _in[c.Channel] = s;
                }
            }

            foreach (var payload in deliver)
                Take(payload);
            FireWaiters();
        }

        private void Flush()
        {
            lock (_lock)
            {
                if (_acks.Count == 0)
                    return;
                Raw(_acks.ToArray());
                _acks.Clear();
            }
        }

        private void FireWaiters()
        {
            List<Action> fire;
            lock (_lock)
                fire = _waiters.ToList();
            foreach (var w in fire)
                w();
        }

        private void Take(byte[] payload)
        {
            if (payload.Length < 2 || payload[0] != 0xf3)
                return;
            byte[] full = payload;
            if ((payload[1] & 0x80) != 0 && _secret != null)
            {
                var plain = Aes256.Decrypt(payload.Skip(2).ToArray(), _secret);
                full = new byte[] { 0xf3, (byte)(payload[1] & 0x7f) }.Concat(plain).ToArray();
            }

            Message m;
            try
            {
                m = Codec.ParseMessage(full);
            }
            catch (Exception e)
            {
                OnLog?.Invoke($"parse failed: {e.Message}");
                return;
            }

            if (m.Type != Codec.TEvent)
                lock (_lock)
                    _log.Add(m);
            if (m.Type == Codec.TEvent)
            {
                try
                {
                    OnEvent?.Invoke(m);
                }
                catch
                {
                }
            }
        }

        private async Task WaitUntil(Func<bool> cond, string what, int timeoutMs)
        {
            int w = 0;
            while (!cond())
            {
                if (w >= timeoutMs)
                    throw new TimeoutException($"timed out waiting for {what}");
                await Task.Delay(20);
                w += 20;
            }
        }

        private Task<Message> Wait(Func<Message, bool> test, string what, int from, int timeoutMs)
        {
            var tcs = new TaskCompletionSource<Message>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action check = null;
            check = () =>
            {
                lock (_lock)
                {
                    for (int i = from; i < _log.Count; i++)
                        if (test(_log[i]))
                        {
                            _waiters.Remove(check);
                            tcs.TrySetResult(_log[i]);
                            if (_waiters.Count == 0)
                                _log.Clear();
                            return;
                        }
                }
            };
            lock (_lock)
                _waiters.Add(check);
            check();
            _ = Task.Delay(timeoutMs).ContinueWith(_ =>
            {
                lock (_lock)
                    _waiters.Remove(check);
                tcs.TrySetException(new TimeoutException($"timed out waiting for {what}"));
            });
            return tcs.Task;
        }

        private static uint Be32(byte[] b, int o) =>
            (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);

        private void Lost()
        {
            lock (_lock)
            {
                if (_dead)
                    return;
                _dead = true;
            }

            Dispose();
            try
            {
                OnLost?.Invoke();
            }
            catch
            {
            }
        }

        public void Disconnect()
        {
            if (_dead)
                return;
            _dead = true;
            try
            {
                lock (_lock)
                {
                    uint seq = Seq(255);
                    Raw(new[] { Wire.Make(Cmd.Disconnect, 255, 1, seq) });
                }
            }
            catch
            {
            }

            Dispose();
        }

        public void Dispose()
        {
            _dead = true;
            try
            {
                _timer.Dispose();
            }
            catch
            {
            }

            try
            {
                _sock.Dispose();
            }
            catch
            {
            }
        }
    }
}
