// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NebulaLocal.Config;
using NebulaLocal.Photon;
using NebulaLocal.Protocol;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public sealed partial class LocalBot
    {
        private readonly BotConfig _c;
        private readonly LocalApi _api;
        private PhotonClient _net;
        private Timer _move, _presence;
        private readonly object _lock = new();
        private readonly Dictionary<int, RemotePlayer> _players = new();
        private int _viewId;
        private ushort _number;
        private static readonly System.Diagnostics.Stopwatch Since = System.Diagnostics.Stopwatch.StartNew();
        public static double Now => Since.Elapsed.TotalSeconds;

        private Vec3 _pos = new Vec3(0, 1, 0), _spawn = new Vec3(0, 1, 0);

        public Motion Motion { get; private set; } = new() { Style = "spawnring" };
        public Vec3 From { get; private set; }
        public double Changed { get; private set; } = -10;

        public Func<LocalBot, (Vec3 pos, Quat rot)> Driver;
        public Func<int[]> Audience;
        public long MirroredAt;
        public volatile bool Trailing;
        private Quat _rot = Quat.Identity;
        private volatile int _rateMs = 250;

        public void SetMotion(Motion m)
        {
            From = _pos;
            Changed = Now;
            Motion = m;
        }

        public string Name { get; }
        public int Actor { get; private set; }
        public string World { get; private set; }
        public string Instance { get; private set; }
        public string Room => InRoom ? $"{World}:{Instance}" : null;

        public volatile bool InRoom;
        public string AvatarId { get; private set; } = "";
        public LocalApi Api => _api;

        public event Action<string, string> OnLog;
        public event Action<byte, int> OnEventCode;
        public event Action<int, byte, PV> OnRaw;
        public event Action<string, byte, int, Func<object>> OnTraffic;
        public event Action OnLost;

        public LocalBot(BotConfig c, LocalApi api = null)
        {
            _c = c;
            _api = api ?? new LocalApi(c);
            Name = c.Username;
        }

        public IReadOnlyList<RemotePlayer> Players
        {
            get
            {
                lock (_lock)
                    return _players.Values.OrderBy(p => p.Actor).ToList();
            }
        }

        public Vec3 Position => _pos;
        public string UserId => _api.UserId;
        public string DisplayName => _api.DisplayName ?? Name;

        public void Teleport(Vec3 p)
        {
            Motion = Motion.For(0, 1);
            Motion.Style = "hold";
            Motion.Copy = false;
            _pos = p;
        }

        public bool TeleportToActor(int actor)
        {
            Vec3 to;
            lock (_lock)
            {
                if (!_players.TryGetValue(actor, out var t))
                    return false;
                to = t.Position;
            }

            Teleport(to);
            return true;
        }

        public void Respawn() => Teleport(_spawn);

        public void Say(string text)
        {
            if (Dialect.Speaks != Game.V2018)
                RaiseEvent(Ev.ChatBoxMessage, Codec.W.Str(text), receivers: 1);
            Nebula("chat", "{\"text\":" + System.Text.Json.JsonSerializer.Serialize(text) + "}");
        }

        public void Typing(bool on)
        {
            if (Dialect.Speaks != Game.V2018)
                RaiseEvent(Ev.ChatBoxTyping, Codec.W.Byte((byte)(on ? 1 : 0)));
        }

        public static string WithRegion(string instance, string region) => instance.Contains("~region(")
            ? instance
            : $"{instance}~region({region})";

        public async Task JoinAsync(string world = null, string instance = null, bool exact = false)
        {
            if (InRoom)
                LeaveRoom();
            if (_api.AuthCookie == null || !await _api.SessionAliveAsync())
            {
                await _api.SignInAsync();
                Log("info", $"signed in to the API as {_api.UserId}");
            }

            world ??= _c.World;
            World = world == "home" || string.IsNullOrEmpty(world) ? await _api.HomeWorldAsync() : world;
            Instance = exact ? instance : WithRegion(instance ?? _c.Instance, _c.Region);
            var room = $"{World}:{Instance}";
            lock (_lock)
            {
                _players.Clear();
            }

            _repeats = 0;
            _hears = false;
            string token;
            string host = _c.PhotonHost ?? _c.Host;
            int port = _c.PhotonPort;
            var master = await Dial();
            try
            {
                string authParams = $"token={_api.AuthCookie}&user={_api.UserId}";
                var a = await master.CallAsync(
                    230, New((P.AuthParams, Codec.W.Str(authParams)), (P.UserId, Codec.W.Str(_api.UserId))), _c.Encrypt);
                if (a.Ret != 0)
                    throw new Exception($"Photon auth rejected (code {a.Ret}: {a.Debug?.S})");
                token = a.P(P.Token)?.S ?? throw new Exception("no session token from auth");
                var r = await master.CallAsync(226, New((P.GameId, Codec.W.Str(room)), (P.JoinMode, Codec.W.Byte(1))));
                if (r.Ret != 0)
                    throw new Exception($"room request rejected (code {r.Ret}: {r.Debug?.S})");
                var addr = r.P(P.Address)?.S;
                token = r.P(P.Token)?.S ?? token;
                if (addr != null)
                {
                    int i = addr.LastIndexOf(':');
                    host = addr[..i];
                    port = int.Parse(addr[(i + 1)..]);
                }
            }
            finally
            {
                master.Disconnect();
            }

            var net = await Dial(host, port);
            var early = new List<Message>();
            bool known = false;
            try
            {
                var g = await net.CallAsync(230, New((P.Token, Codec.W.Str(token))), _c.Encrypt);
                if (g.Ret != 0)
                    throw new Exception($"game-server auth rejected (code {g.Ret})");
                net.OnEvent += m =>
                {
                    lock (early)
                    {
                        if (!known)
                        {
                            early.Add(m);
                            return;
                        }
                    }

                    if (_net == net)
                        OnEvent(m);
                };
                var props = Codec.W.Hash(new[] { (Codec.W.Byte(255), Codec.W.Str(DisplayName)) });
                var join = await net.CallAsync(
                    226, New((P.GameId, Codec.W.Str(room)), (P.JoinMode, Codec.W.Byte(1)), (P.PlayerProps, props)));
                if (join.Ret != 0)
                    throw new Exception($"join rejected (code {join.Ret}: {join.Debug?.S})");
                _net = net;
                Actor = join.P(P.ActorNr).I;
                _viewId = Actor * PoseReader.Scale + 1;
                _number = 0;
                _object = 4;
                SeedRoster(join);
            }
            catch
            {
                net.Disconnect();
                throw;
            }

            net.OnLost += () =>
            {
                if (_net != net || !InRoom)
                    return;
                StopRoom();
                Log("error", "lost the connection to the Photon server");
                OnLost?.Invoke();
            };
            double seat = Actor * 0.9;
            _spawn = new Vec3((float)Math.Cos(seat) * 1.5f, 1, (float)Math.Sin(seat) * 1.5f);
            _pos = _spawn;
            InRoom = true;
            Log("success", $"joined {Short(room)} as actor {Actor}; {Players.Count} other player(s) present");
            lock (early)
            {
                foreach (var m in early)
                    OnEvent(m);
                early.Clear();
                known = true;
            }

            Spawned = false;
            if (!HoldSpawn)
                SpawnNow();
            else
                Nebula("hello", "{\"v\":\"bot\",\"bot\":1}");
        }

        public static volatile bool HoldSpawn;
        public bool Spawned { get; private set; }

        public void SpawnNow()
        {
            if (!InRoom || Spawned)
                return;
            Spawned = true;
            Spawn();
            Nebula("hello", "{\"v\":\"bot\",\"bot\":1}");
            _move = new Timer(_ =>
            {
                try
                {
                    Broadcast();
                }
                catch (Exception e)
                {
                    if (!_moveFailed)
                    {
                        _moveFailed = true;
                        Log("error", $"movement stopped: {e.Message}");
                    }
                }
            }, null, 0, _rateMs);
            _presence = new Timer(async _ =>
            {
                try
                {
                    if (InRoom)
                        await _api.SendAsync(
                            "PUT", "/visits", $"{{\"worldId\":{System.Text.Json.JsonSerializer.Serialize(Room)}}}");
                }
                catch
                {
                }
            }, null, 0, 60000);
        }

        public void SetRate(int ms)
        {
            if (ms == _rateMs)
                return;
            _rateMs = ms;
            if (InRoom)
                _move?.Change(ms, ms);
        }

        private void StopRoom()
        {
            InRoom = false;
            activeCamera = null;
            try
            {
                _move?.Dispose();
            }
            catch
            {
            }

            try
            {
                _presence?.Dispose();
            }
            catch
            {
            }

            lock (_lock)
            {
                _players.Clear();
                cameraCenters.Clear();
            }
        }

        public void LeaveRoom()
        {
            if (!InRoom)
                return;
            StopRoom();
            try
            {
                _net?.Disconnect();
            }
            catch
            {
            }

            _ = Quiet(_api.SendAsync("PUT", "/visits", "{\"worldId\":\"\"}"));
        }

        public void Leave()
        {
            bool was = InRoom;
            StopRoom();
            try
            {
                _net?.Disconnect();
            }
            catch
            {
            }

            if (was || _api.AuthCookie != null)
                _ = Quiet(_api.SignOutAsync());
        }

        private static async Task Quiet(Task t)
        {
            try
            {
                await t;
            }
            catch
            {
            }
        }

        private async Task<PhotonClient> Dial(string host = null, int port = 0)
        {
            var net = new PhotonClient(host ?? _c.PhotonHost ?? _c.Host, port == 0 ? _c.PhotonPort : port);
            net.OnLog += s => Log("warn", s);
            try
            {
                await net.ConnectAsync();
                await net.SecureAsync();
            }
            catch
            {
                net.Disconnect();
                throw;
            }

            return net;
        }

        private void SeedRoster(Message join)
        {
            var list = join.P(P.PlayerProps);
            if (list?.Kind != "hash")
                return;
            foreach (var kv in list.Hash)
                ReadProps(kv.Key.I, kv.Value);
        }

        private void ReadProps(int actor, PV props)
        {
            string avatar = PvJson.Get(props, "avatarId")?.S ?? PvJson.Get(PvJson.Get(props, "avatarDict"), "id")?.S;
            if (actor == Actor)
            {
                if (!string.IsNullOrEmpty(avatar))
                    AvatarId = avatar;
                return;
            }

            var user = PvJson.Get(props, "user");
            lock (_lock)
            {
                if (!_players.TryGetValue(actor, out var p))
                    _players[actor] = p = new RemotePlayer
                    {
                        Actor = actor,
                        Name = $"actor{actor}",
                        Position = new Vec3(0, 1, 0)
                    };
                p.Name = PvJson.Get(user, "displayName")?.S ?? PvJson.Get(props, 255)?.S ?? p.Name;
                p.UserId = PvJson.Get(user, "id")?.S ?? PvJson.Get(props, 253)?.S ?? p.UserId;
                if (!string.IsNullOrEmpty(avatar))
                    p.AvatarId = avatar;
            }
        }

        private void OnEvent(Message m)
        {
            int sender = m.P(P.ActorNr)?.I ?? -1;
            try
            {
                switch (m.Code)
                {
                    case Ev.Join when sender != Actor:
                        ReadProps(sender, m.P(P.PlayerProps));
                        Log("roster", $"{NameFor(sender)} joined");
                        break;
                    case Ev.Leave:
                    {
                        var who = NameFor(sender);
                        lock (_lock)
                        {
                            _players.Remove(sender);
                            cameraCenters.Remove(sender);
                        }

                        PlayerLeftCamera(sender);
                        Log("roster", $"{who} left");
                        break;
                    }

                    case Ev.PropertiesChanged:
                    {
                        int t = m.P(P.TargetActor)?.I ?? 0;
                        if (t > 0)
                            ReadProps(t, m.P(P.Props));
                        break;
                    }

                    case 200 when sender != Actor && Dialect.Finished(m.Code, m.P(P.Data), _net.ServerTime) is byte[] done:
                        RaiseEvent(200, done, to: new[] { sender });
                        break;
                    case not Ev.Voice when sender != Actor && m.P(P.Data)?.Kind is "byte[]" or "hash" && m.Code != 3:
                        Track(sender, m.Code, m.P(P.Data));
                        break;
                    case 3 when sender != Actor:
                        RaiseEvent(5, Codec.W.Nil(), to: new[] { sender });
                        ShowCameraTo(sender);
                        GiveViews();
                        break;
                    case Ev.NebulaCall when sender <= 0:
                        FromServer(m.P(P.Data)?.S);
                        break;
                    case Ev.ChatBoxMessage:
                        Log("chat", $"{NameFor(sender)}: {m.P(P.Data)?.S}");
                        break;
                }
            }
            catch (Exception e)
            {
                Log("warn", $"event {m.Code} handling error: {e.Message}");
            }

            if (sender != Actor)
                OnRaw?.Invoke(sender, m.Code, m.P(P.Data));
            OnEventCode?.Invoke(m.Code, sender);
            OnTraffic?.Invoke(
                "in", m.Code, sender, () => Describe(m.Code, m.P(P.Data) ?? m.P(P.PlayerProps) ?? m.P(P.Props)));
        }

        private static object Describe(byte code, PV v)
        {
            var b = v?.Kind == "byte[]" ? v.Bytes : null;
            if (code == Ev.PlayerSerialization && b?.Length > 60 && PoseReader.Find(b)is int at and >= 0)
            {
                var(p, q) = PoseReader.Read(b, at);
                double N(float f) => Math.Round(f, 3);
                return new
                {
                    viewId = BitConverter.ToInt32(b, 0),
                    position = new { x = N(p.x), y = N(p.y), z = N(p.z) },
                    rotation = new { x = N(q.x), y = N(q.y), z = N(q.z), w = N(q.w) },
                    bytes = b.Length
                };
            }

            if (code == Ev.Voice && b?.Length > 12)
                return new
                {
                    sender = BitConverter.ToInt32(b, 0),
                    serverTime = BitConverter.ToInt32(b, 4),
                    firstPacket = BitConverter.ToUInt16(b, 8),
                    bytes = b.Length
                };
            return new { data = PvJson.Plain(v) };
        }

        private void RaiseEvent(
            byte code, byte[] data, byte receivers = 0, bool reliable = true, byte cache = 0, int[] to = null)
        {
            if (!InRoom)
                return;
            var p = new List<(byte, byte[])>
            {
                (P.Code, Codec.W.Byte(code)),
                (P.Data, data),
                (P.Receivers, Codec.W.Byte(receivers))
            };
            if (cache > 0)
                p.Add((P.Cache, Codec.W.Byte(cache)));
            if (to != null)
                p.Add((P.ActorList, Codec.W.Ints(to)));
            _net.Op(253, p, reliable: reliable);
            OnTraffic?.Invoke("out", code, Actor, () => Describe(code, Codec.ReadValue(data)));
        }

        private async Task SetPropsAsync(params (string k, byte[] v)[] props)
        {
            if (!InRoom)
                return;
            var r = await _net.CallAsync(
                252,
                New(
                    (P.Props, Codec.W.Hash(props.Select(x => (Codec.W.Str(x.k), x.v)).ToList())),
                    (P.ActorNr, Codec.W.Int(Actor))));
            if (r.Ret != 0)
                throw new Exception($"properties rejected (code {r.Ret}: {r.Debug?.S})");
        }

        public async Task<string> WearAsync(string avatarId)
        {
            var name = await _api.WearAsync(avatarId);
            await SetPropsAsync(("avatarId", Codec.W.Str(avatarId)), ("avatarDict", Codec.W.FromJson(_api.Worn)));
            if (Dialect.Speaks == Game.V2018)
                RaiseEvent(40, Codec.W.Hash(new (byte[], byte[])[0]));
            AvatarId = avatarId;
            return name;
        }

        public async Task RenameAsync(string name)
        {
            await _api.RenameAsync(name);
            RaiseEvent(40, Codec.W.Hash(new (byte[], byte[])[0]));
        }

        public async Task SetStatusAsync(string status, string description)
        {
            var(s, b) = await _api.SendAsync(
                "PUT", $"/users/{UserId}",
                System.Text.Json.JsonSerializer.Serialize(new { status, statusDescription = description ?? "" }));
            if (s != 200)
                throw new Exception(LocalApi.ErrorOf(s, b));
            await SetPropsAsync(("status", Codec.W.Str(status)), ("statusDescription", Codec.W.Str(description ?? "")));
        }

        private void Spawn()
        {
            RaiseEvent(Ev.Instantiate, Dialect.Spawn(Actor, _net.ServerTime, _spawn), cache: 4 );
        }

        private void GiveViews()
        {
            foreach (int actor in Players.Select(p => p.Actor).Append(Actor).Distinct().OrderBy(x => x))
                for (int part = 1; part <= 3; part++)
                    RaiseEvent(210, Codec.W.Ints(new[] { actor * PoseReader.Scale + part, actor }), receivers: 1);
        }

        private int _object;

        public int NextObject() => Actor * PoseReader.Scale + (_object = _object >= 990 ? 5 : _object + 1);

        public void Call(Rpc c)
        {
            if (Dialect.Calls)
                RaiseEvent(6, Codec.W.Bytes(c.Write(Actor, _net.ServerTime)));
        }

        public void Raw(byte code, byte[] data, bool cache = false) =>
            RaiseEvent(code, data, receivers: 1, cache: (byte)(cache ? 4 : 0));

        public void Uncache(byte code, byte[] data) => RaiseEvent(code, data, cache: 6);

        private double _movedAt;
        private bool _moveFailed;
        public volatile Acting Acting;
        public volatile int Row;
        private readonly Pose _pose = new(), _spare = new(), _rest = new();
        private byte[] _frame;

        private double _sentAt = -10, _besideAt = -10;
        private Vec3 _sentFrom;

        private byte[] Moving(Vec3 pos, ref Quat rot, bool walking)
        {
            var src = Body.Frame(Now + Actor * 1.7, walking);
            if (_frame == null || _frame.Length != src.Length)
                _frame = new byte[src.Length];
            Buffer.BlockCopy(src, 0, _frame, 0, src.Length);
            var act = Acting;
            if (act?.Clip != null)
                act.Put(_frame, _pose, Now, Row);
            else if (act != null && _frame.Length >= Pose.Bytes)
            {
                _pose.Read(_frame);
                Acts.Apply(act, _pose, Now, Actor, _spare, _rest);
                _pose.Write(_frame, !walking);
                if (_pose.Turn != 0)
                    rot = Quat.Yaw(Patterns.YawOf(rot) + _pose.Turn);
            }

            Mirror.Fill(_frame, 1, 21, Actor, _net.ServerTime, pos, rot, ++_number);
            ApplyCamera(_frame);
            return _frame;
        }

        private void Broadcast()
        {
            if (!InRoom)
                return;
            bool trailing = Trailing && MirroredAt > 0;
            var(pos, rot) = trailing
                ? (_pos, _rot)
                : Driver != null
                ? Driver(this)
                : (
                    new Vec3((float)Math.Cos(Now * 0.3 + Actor) * 3, 1, (float)Math.Sin(Now * 0.3 + Actor) * 3),
                    Quat.Identity);
            double t = Now;
            bool walking = Vec3.Distance(pos, _pos) / Math.Max(0.02, t - _movedAt) > 0.4;
            _movedAt = t;
            _pos = pos;
            if (Sys.TickCount64 - MirroredAt < 600)
                return;
            var to = Audience?.Invoke();
            if (to?.Length == 0)
                return;
            double passed = Math.Max(0.02, t - _sentAt);
            var speed = passed > 1 ? new Vec3(0, 0, 0) : (pos - _sentFrom) * (float)(1 / passed);
            _sentAt = t;
            _sentFrom = pos;
            var body = Moving(pos, ref rot, walking);
            RaiseEvent(
                Dialect.MoveCode, Dialect.Movement(body, Actor, _net.ServerTime, pos, rot, speed, _number),
                reliable: false, to: to);
            if (t - _besideAt < 5)
                return;
            _besideAt = t;
            foreach (var (code, data) in Dialect.Beside(Actor, _net.ServerTime, pos, rot))
                RaiseEvent(code, data, to: to);
        }

        public void MirrorNow(Mirror.Packet p, Vec3 pos)
        {
            if (!InRoom)
                return;
            var to = Audience?.Invoke();
            if (to?.Length == 0)
                return;
            if (p.PoseAt >= 0)
            {
                MirroredAt = Sys.TickCount64;
                _pos = pos;
                _rot = PoseReader.Read(p.Data, p.PoseAt).Item2;
            }

            var frame = Mirror.Rewrite(p.Data, p.Part, p.PoseAt, Actor, _net.ServerTime, pos, null,
                p.PoseAt >= 0 ? ++_number : (ushort)0);
            if (p.Code == Ev.PlayerSerialization && p.Part == 1 && p.PoseAt == 21)
                ApplyCamera(frame);
            RaiseEvent(p.Code, Codec.W.Bytes(frame),
                reliable: p.Code is 9 or 13, to: to);
        }

        public void RepeatVoice(byte[] from, int time, int except)
        {
            var to = Audience?.Invoke()?.Where(a => a != except).ToArray();
            if (to?.Length == 0)
                return;
            var b = (byte[])from.Clone();
            BitConverter.GetBytes(Actor).CopyTo(b, 0);
            BitConverter.GetBytes(time).CopyTo(b, Dialect.VoiceTime);
            RaiseEvent(Ev.Voice, Codec.W.Bytes(b), reliable: false, to: to);
        }

        public void RepeatCall(byte[] from, int sender)
        {
            var b = InRoom && Dialect.Calls ? Rpc.Retarget(from, sender, Actor, _net.ServerTime) : null;
            if (b != null)
                RaiseEvent(6, Codec.W.Bytes(b), receivers: 1);
        }

        private void Nebula(string name, string data) =>
            RaiseEvent(Ev.NebulaCall, Codec.W.Str("{\"n\":\"" + name + "\",\"d\":" + data + "}"));

        private PhotonPass _pass;

        private void FromServer(string text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            var name = doc.RootElement.GetProperty("n").GetString();
            if (name == "nb.auth")
                _ = VerifyAsync(_net, doc.RootElement.GetProperty("d").GetProperty("nonce").GetString());
            else if (name == "nb.auth.ok")
            {
                bool genuine = _pass?.Confirms(
                    doc.RootElement.GetProperty("d").GetProperty("proof").GetString()) == true;
                Log(genuine ? "info" : "error", genuine
                    ? "verified with the game server"
                    : "the game server couldn't prove that it belongs to the API");
            }
        }

        private async Task VerifyAsync(PhotonClient net, string challenge)
        {
            try
            {
                var pass = await _api.PassAsync();
                if (_net != net)
                    return;
                _pass = pass;
                Nebula("auth", pass.Answer(challenge));
            }
            catch (Exception e)
            {
                Log("error", $"not verified: {e.Message}");
            }
        }

        public void Repeats(int who, bool hear)
        {
            if (!InRoom || who == _repeats && hear == _hears)
                return;
            _repeats = who;
            _hears = hear;
            Nebula("repeat", $"{{\"who\":{who},\"hear\":{(hear ? 1 : 0)}}}");
        }

        private int _repeats;
        private bool _hears;

        public int ServerTime => _net?.ServerTime ?? 0;

        public void SendVoice(IReadOnlyList<byte[]> opus, int number, int time)
        {
            if (!Spawned)
                return;
            var to = Audience?.Invoke();
            if (to?.Length == 0 || !InRoom)
                return;
            RaiseEvent(Ev.Voice, Codec.W.Bytes(Dialect.Voice(opus, Actor, number, time)), reliable: false, to: to);
        }

        private void Track(int sender, byte code, PV data)
        {
            if (Dialect.Where(sender, code, data) is not var (pos, rot))
                return;
            lock (_lock)
            {
                if (_players.TryGetValue(sender, out var pl))
                {
                    if (Dialect.Calls && code==7 && CameraHelper.TryReadMovement(sender,data.Bytes,out _,out var body))
                        cameraCenters[sender]=body.Position;
                    pl.Position = pos;
                    pl.Rotation = rot ?? pl.Rotation;
                    pl.LastUpdate = Sys.TickCount64;
                }
            }
        }

        private string NameFor(int actor)
        {
            lock (_lock)
                return _players.TryGetValue(actor, out var p) ? p.Name : actor == Actor ? DisplayName : $"actor{actor}";
        }

        private static (byte, byte[])[] New(params (byte, byte[])[] p) => p;

        private static string Short(string room)
        {
            int i = room.IndexOf(':');
            return i > 12 ? room[..12] + "…" + room[i..] : room;
        }

        private void Log(string level, string msg)
        {
            try
            {
                OnLog?.Invoke(level, msg);
            }
            catch
            {
            }
        }
    }
}
