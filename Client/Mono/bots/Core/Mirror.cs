// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NebulaLocal.Protocol;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public static class PoseReader
    {
        public const int Scale = 100000;
        private const int Copy = 18, Number = 39;

        private static float F(byte[] b, int o) => BitConverter.ToSingle(b, o);

        private static bool Sane(byte[] b, int o)
        {
            for (int k = 0; k < 3; k++)
            {
                var f = F(b, o + 4 * k);
                if (!Sys.IsFinite(f) || Math.Abs(f) > 100000)
                    return false;
            }

            return true;
        }

        public static bool ViewId(byte[] b, int actor, out int part)
        {
            part = 0;
            if (b == null || b.Length < 8)
                return false;
            int id = BitConverter.ToInt32(b, 0);
            part = id % Scale;
            return id / Scale == actor && part is> 0 and < 1000;
        }

        public static Quat Unpack(byte[] b, int o)
        {
            ulong n = 0;
            for (int i = 4; i >= 0; i--)
                n = n << 8 | b[o + i];
            float V(int k) => (n >> (10 * k) & 1023) / 511.5f - 1;
            return new Quat(V(0), V(1), V(2), V(3));
        }

        public static void Pack(byte[] b, int o, Quat q)
        {
            ulong n = 0;
            int k = 0;
            foreach (var f in new[] { q.x, q.y, q.z, q.w })
                n |= (ulong)Sys.Clamp((int)Math.Round((f + 1) * 511.5), 0, 1023) << (10 * k++);
            for (int i = 0; i < 5; i++)
                b[o + i] = (byte)(n >> (8 * i));
        }

        private static bool Unit(Quat q) => Math.Abs(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w - 1) < 0.02;

        private static bool FitsAt(byte[] b, int o) => o + Number + 2 <= b.Length
            && Sane(b, o)
            && Unit(Unpack(b, o + 12))
            && Sane(b, o + Copy)
            && Unit(Unpack(b, o + Copy + 12))
            && Vec3.Distance(Read(b, o).Item1, Read(b, o + Copy).Item1) < 5;

        public static int Find(byte[] b)
        {
            if (b.Length > 21 && FitsAt(b, 21))
                return 21;
            for (int o = 12; o < 40; o++)
                if (FitsAt(b, o))
                    return o;
            return -1;
        }

        public static (Vec3, Quat) Read(byte[] b, int o) =>
            (new Vec3(F(b, o), F(b, o + 4), F(b, o + 8)), Unpack(b, o + 12));

        public static void Write(byte[] b, int o, Vec3 p, Quat? q, ushort number)
        {
            foreach (int at in new[] { o, o + Copy })
            {
                BitConverter.GetBytes(p.x).CopyTo(b, at);
                BitConverter.GetBytes(p.y).CopyTo(b, at + 4);
                BitConverter.GetBytes(p.z).CopyTo(b, at + 8);
                if (q is Quat r)
                    Pack(b, at + 12, r);
            }

            BitConverter.GetBytes(number).CopyTo(b, o + Number);
        }
    }

    public static class Body
    {
        private static readonly byte[][] Idle, Walk;

        static Body()
        {
            using var r = new StreamReader(typeof(Body).Assembly.GetManifestResourceStream("body.txt"));
            var lines = r.ReadToEnd().Split('\n');
            byte[][] Of(string n) => lines.Where(l => l.StartsWith(n + " "))
                .Select(l => Convert.FromBase64String(l[5..].Trim()))
                .ToArray();
            Idle = Of("idle");
            Walk = Of("walk");
        }

        public static byte[] Frame(double seconds, bool walking)
        {
            int k = (int)(seconds * 4);
            if (walking)
                return Walk[k % Walk.Length];
            int m = Idle.Length - 1;
            k %= 2 * m;
            return Idle[k > m ? 2 * m - k : k];
        }

        public static byte[] At(double seconds, bool walking) => (byte[])Frame(seconds, walking).Clone();
    }

    public static class Mirror
    {
        private static readonly HashSet<byte> Streams = new() { 7, 9, 12, 13, 16, 17 };

        public sealed class Packet
        {
            public byte Code;
            public int Part;
            public byte[] Data;
            public int PoseAt = -1;
        }

        private const int Scale = PoseReader.Scale;

        public static Packet Observe(int actor, byte code, PV data) => Streams.Contains(code)
            && Dialect.Copies
            && data?.Kind == "byte[]"
            && PoseReader.ViewId(data.Bytes, actor, out var part)
            ? new Packet
        {
            Code = code,
            Part = part,
            Data = data.Bytes,
            PoseAt = Dialect.Place(code, part, data.Bytes)
        }

        : null;

        public static byte[] Rewrite(
            byte[] from, int part, int poseAt, int actor, int time, Vec3 pos, Quat? rot, ushort number)
        {
            var b = (byte[])from.Clone();
            Fill(b, part, poseAt, actor, time, pos, rot, number);
            return b;
        }

        public static void Fill(byte[] b, int part, int poseAt, int actor, int time, Vec3 pos, Quat? rot, ushort number)
        {
            BitConverter.GetBytes(actor * Scale + part).CopyTo(b, 0);
            BitConverter.GetBytes(time).CopyTo(b, 4);
            if (poseAt >= 0)
                Dialect.Fill(b, poseAt, pos, rot, number);
        }
    }
}
