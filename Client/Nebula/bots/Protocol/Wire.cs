// SPDX-License-Identifier: GPL-3.0-only
// Photon reliable-UDP framing, ported from the server's photon/wire.js (adapted from Segually/photon-server, GPL-3.0).
using System;
using System.Collections.Generic;

namespace NebulaLocal.Protocol
{
    public static class Cmd
    {
        public const byte Ack = 1;
        public const byte Connect = 2;
        public const byte Verify = 3;
        public const byte Disconnect = 4;
        public const byte Ping = 5;
        public const byte Reliable = 6;
        public const byte Unreliable = 7;
        public const byte Fragment = 8;
        public const byte ServerTime = 12;
    }

    public sealed class Command
    {
        public byte Type, Channel, Flags;
        public uint Seq, Useq;
        public byte[] Payload = Array.Empty<byte>();
        public uint FragStart, FragCount, FragIndex, FragTotal, FragOffset;
        public bool Reliable => (Flags & 1) != 0;
    }

    public sealed class Packet
    {
        public uint Timestamp, Challenge;
        public List<Command> Commands = new();
    }

    public static class Wire
    {
        private static int Extra(byte t) => t == Cmd.Unreliable ? 4 : t == Cmd.Fragment ? 20 : 0;

        private static uint U32(byte[] b, int o) =>
            (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);

        private static void W32(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v >> 24);
            b[o + 1] = (byte)(v >> 16);
            b[o + 2] = (byte)(v >> 8);
            b[o + 3] = (byte)v;
        }

        public static Packet Parse(byte[] b, int len)
        {
            if (len < 12 || b[2] != 0)
                return null;
            var p = new Packet { Timestamp = U32(b, 4), Challenge = U32(b, 8) };
            int count = b[3], o = 12;
            for (int i = 0; i < count; i++)
            {
                if (o + 12 > len)
                    return null;
                uint size = U32(b, o + 4);
                byte type = b[o];
                int x = Extra(type);
                if (size < 12 + x || size > len - o)
                    return null;
                var c = new Command { Type = type, Channel = b[o + 1], Flags = b[o + 2], Seq = U32(b, o + 8) };
                int payStart = o + 12 + x;
                if (x == 4)
                    c.Useq = U32(b, o + 12);
                if (x == 20)
                {
                    c.FragStart = U32(b, o + 12);
                    c.FragCount = U32(b, o + 16);
                    c.FragIndex = U32(b, o + 20);
                    c.FragTotal = U32(b, o + 24);
                    c.FragOffset = U32(b, o + 28);
                }

                int payLen = (int)size - (payStart - o);
                c.Payload = new byte[payLen];
                Array.Copy(b, payStart, c.Payload, 0, payLen);
                p.Commands.Add(c);
                o += (int)size;
            }

            return p;
        }

        public static byte[] Make(
            byte type, byte channel, byte flags, uint seq, byte[] payload = null, uint[] ints = null)
        {
            payload ??= Array.Empty<byte>();
            ints ??= Array.Empty<uint>();
            int head = 12 + ints.Length * 4;
            var b = new byte[head + payload.Length];
            b[0] = type;
            b[1] = channel;
            b[2] = flags;
            b[3] = (byte)(type == Cmd.Ack || type == Cmd.Verify ? 0 : 4);
            W32(b, 4, (uint)b.Length);
            W32(b, 8, seq);
            for (int i = 0; i < ints.Length; i++)
                W32(b, 12 + i * 4, ints[i]);
            Array.Copy(payload, 0, b, head, payload.Length);
            return b;
        }

        public static byte[] Ack(Command c, uint sentTime)
        {
            var p = new byte[8];
            W32(p, 0, c.Seq);
            W32(p, 4, sentTime);
            return Make(Cmd.Ack, c.Channel, 0, 0, p);
        }

        public static byte[] Frame(uint challenge, IReadOnlyList<byte[]> cmds, uint now, ushort peerId = 0xffff)
        {
            int total = 12;
            foreach (var c in cmds)
                total += c.Length;
            var b = new byte[total];
            b[0] = (byte)(peerId >> 8);
            b[1] = (byte)peerId;
            b[2] = 0;
            b[3] = (byte)cmds.Count;
            W32(b, 4, now);
            W32(b, 8, challenge);
            int o = 12;
            foreach (var c in cmds)
            {
                Array.Copy(c, 0, b, o, c.Length);
                o += c.Length;
            }

            return b;
        }
    }
}
