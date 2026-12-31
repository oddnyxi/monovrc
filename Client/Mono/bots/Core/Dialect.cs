// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using NebulaLocal.Photon;
using NebulaLocal.Protocol;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public enum Game
    {
        V2022,
        V2025,
        V2018
    }

    public static class Dialect
    {
        public static volatile Game Speaks = Game.V2022;

        public static bool Calls => Speaks == Game.V2022;

        public static byte MoveCode => Speaks switch { Game.V2025 => 12, Game.V2018 => 201, _ => Ev.PlayerSerialization };

        private const int V = PoseReader.Scale;

        public static Game Of(string name) => name == null ? Game.V2022
            : name.Contains("2018") ? Game.V2018
            : name.Contains("2025") ? Game.V2025 : Game.V2022;

        public static bool Loads(string unity) => Speaks != Game.V2018 || string.IsNullOrEmpty(unity)
            || unity.StartsWith("5.") || unity.StartsWith("2017.");

        public static byte[] Spawn(int actor, int time, Vec3 at)
        {
            int id = actor * V + 1;
            var p = new List<(byte[], byte[])>();
            void Add(byte key, byte[] v) => p.Add((Codec.W.Byte(key), v));
            if (Speaks == Game.V2025)
            {
                Add(6, Codec.W.Int(time));
                Add(7, Codec.W.Int(id));
                Add(4, Codec.W.Ints(new[] { id, id + 1, id + 2, id + 3 }));
                Add(0, Codec.W.Str("VRCPlayer"));
                return Codec.W.Hash(p);
            }

            Add(7, Codec.W.Int(id));
            Add(6, Codec.W.Int(time));
            Add(4, Codec.W.Ints(Speaks == Game.V2018 ? new[] { id, id + 1 } : new[] { id, id + 1, id + 2 }));
            Add(2, Codec.W.Custom((byte)'Q', Big(1, 1, 0, 0)));
            Add(1, Codec.W.Custom((byte)'V', Big(222222399999, 222222399999, 222222399999)));
            Add(0, Codec.W.Str("VRCPlayer"));
            return Codec.W.Hash(p);
        }

        private static byte[] Big(params float[] v) => v.SelectMany(f => Enumerable.Reverse(BitConverter.GetBytes(f))).ToArray();

        public static byte[] Movement(byte[] frame, int actor, int time, Vec3 at, Quat rot, Vec3 speed, ushort number) =>
            Speaks switch
            {
                Game.V2025 => Codec.W.Bytes(To2025(frame, actor, time, at, rot, number)),
                Game.V2018 => To2018(frame, actor, time, at, rot, speed, number),
                _ => Codec.W.Bytes(frame)
            };

        private const int Turned = 89, Weight = 94, Joints = 100;

        private const int Place25 = 21, Number25 = 42, Turned25 = 69, Weight25 = 74, Joints25 = 80;

        private static readonly byte[] Still25 = Convert.FromBase64String(
            "AAAAAAAAAAAGAAQCAAEEAQMqFAEDmG4KQOriAz9MNyNB/93/n2kHAAcVAwAPCgEGAAUACAAABwAAAAMPgAEAPP8QAwAA//333/8+j+g73SVwHAGA"
            + "AQD7JhMBbZAAAAAAAADJLPGZ0Sf0rE8dsKM0ODYWvbE7O7UvK6lzLNogNDgxJFIwOztGIB+rlqVhqFCuuTAzuZUyRa0SOwM1R6d3qG2v3DUwuekw"
            + "a63DOgc0Mi+LrA==");

        private static byte[] To2025(byte[] frame, int actor, int time, Vec3 at, Quat rot, ushort number)
        {
            var b = (byte[])Still25.Clone();
            BitConverter.GetBytes(actor * V + 1).CopyTo(b, 0);
            BitConverter.GetBytes(time).CopyTo(b, 4);
            Put(b, Place25, at, rot);
            BitConverter.GetBytes(number).CopyTo(b, Number25);
            Buffer.BlockCopy(frame, Turned, b, Turned25, 5);
            Buffer.BlockCopy(frame, Weight, b, Weight25, 6);
            Buffer.BlockCopy(frame, Joints, b, Joints25, (int)Joint.Count * 2);
            return b;
        }

        private static void Put(byte[] b, int o, Vec3 at, Quat? rot)
        {
            BitConverter.GetBytes(at.x).CopyTo(b, o);
            BitConverter.GetBytes(at.y).CopyTo(b, o + 4);
            BitConverter.GetBytes(at.z).CopyTo(b, o + 8);
            if (rot is Quat r)
                PoseReader.Pack(b, o + 12, r);
        }

        private static readonly byte[] Head16 = { 5, 4, 2, 0, 1, 4, 1, 1, 1, 1 };

        private static readonly byte[] Avatar13 = Convert.FromBase64String(
            "AAEMAAAACAAMAAQACAAIAAAAEAAAABQAAAAIAAgAAAAEAAgAAAAMAAAAAQAAAAEAAAABAAAADAAAAAAABgAIAAQABgAAAAQAAAAAAAAA");

        public static IEnumerable<(byte code, byte[] data)> Beside(int actor, int time, Vec3 at, Quat rot)
        {
            if (Speaks != Game.V2025)
                yield break;
            var a = new byte[8 + Avatar13.Length];
            BitConverter.GetBytes(actor * V + 3).CopyTo(a, 0);
            BitConverter.GetBytes(time).CopyTo(a, 4);
            Avatar13.CopyTo(a, 8);
            yield return (13, Codec.W.Bytes(a));
            var b = new byte[35];
            BitConverter.GetBytes(actor * V + 4).CopyTo(b, 0);
            BitConverter.GetBytes(time).CopyTo(b, 4);
            Head16.CopyTo(b, 8);
            Put(b, 18, at, rot);
            yield return (16, Codec.W.Bytes(b));
        }

        private const int RootOffset = 1, Bones = 2, HandL = 4, HandR = 8, Gesture = 16, HeadAt = 32, HipAt = 64, FootL = 128,
            FootR = 256, HipPlace = 512, Muscles = 1024, BodyPlace = 2048, BodyTurn = 4096, Small = 8192, AllSmall = 16384;

        internal static int Unity(int joint) => joint < (int)Joint.LegBack ? joint : joint + 6;

        private static readonly long Mask = Enumerable.Range(0, (int)Joint.Count).Aggregate(0L, (m, i) => m | 1L << Unity(i));

        private static byte[] Short(int v) => new byte[] { 4, (byte)v, (byte)(v >> 8) };

        private static byte[] Float(float v)
        {
            var b = new byte[5];
            b[0] = 5;
            BitConverter.GetBytes(v).CopyTo(b, 1);
            return b;
        }

        private static byte[] Half(double v)
        {
            var b = new byte[3];
            b[0] = 4;
            Pose.Half(b, 1, Sys.IsFinite((float)v) ? (float)v : 0);
            return b;
        }

        private static byte[] To2018(byte[] frame, int actor, int time, Vec3 at, Quat rot, Vec3 speed, ushort number)
        {
            var v = new List<byte[]>(96) { Codec.W.Int(actor * V + 1), Codec.W.Bool(false), Codec.W.Nil() };
            v.Add(Short(Muscles | BodyPlace | BodyTurn | Small | AllSmall));
            v.Add(Codec.W.Long(0));
            v.Add(Codec.W.Long(Mask));
            for (int i = 0; i < (int)Joint.Count; i++)
                v.Add(new byte[] { 4, frame[Joints + i * 2], frame[Joints + i * 2 + 1] });
            for (int i = 0; i < 3; i++)
                v.Add(Half(Pose.Half(frame, Weight + i * 2) * 100));
            var e = Euler(PoseReader.Unpack(frame, Turned));
            foreach (var f in new[] { e.x, e.y, e.z })
                v.Add(Half(f * 100));
            v.Add(Codec.W.Byte(0));
            v.Add(Short(0));
            Spot(v, 7, at, rot, speed);
            v.Add(Short(20));
            v.Add(Short(5));
            v.Add(Short(number));
            v.Add(Codec.W.Int(time));
            Spot(v, 23, at, rot, speed);
            return Codec.W.Hash(new[]
            {
                (Codec.W.Byte(10), Codec.W.Objs(v)), (Codec.W.Byte(0), Codec.W.Int(time)), (Codec.W.Byte(1), Short(0))
            });
        }

        private static void Spot(List<byte[]> v, int flags, Vec3 at, Quat rot, Vec3 speed)
        {
            v.Add(Short(flags));
            foreach (var f in new[] { rot.x, rot.y, rot.z, rot.w })
                v.Add(Half(f * 100));
            foreach (var f in new[] { at.x, at.y, at.z, speed.x, speed.y, speed.z })
                v.Add(Float(f));
        }

        internal static Vec3 Euler(Quat q)
        {
            double n = Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (!(n > 1e-6))
                return new Vec3(0, 0, 0);
            double x = q.x / n, y = q.y / n, z = q.z / n, w = q.w / n;
            double up = 2 * (w * x - y * z), a, b, c;
            if (Math.Abs(up) > 0.99999)
            {
                a = Math.Sign(up) * Math.PI / 2;
                b = 2 * Math.Atan2(y, w);
                c = 0;
            }
            else
            {
                a = Math.Asin(up);
                b = Math.Atan2(2 * (w * y + x * z), 1 - 2 * (x * x + y * y));
                c = Math.Atan2(2 * (w * z + x * y), 1 - 2 * (x * x + z * z));
            }

            float Deg(double r) => (float)((r * 180 / Math.PI % 360 + 360) % 360);
            return new Vec3(Deg(a), Deg(b), Deg(c));
        }

        public static (Vec3 at, Quat? rot)? Where(int sender, byte code, PV data)
        {
            if (Speaks == Game.V2018)
                return data?.Kind != "hash" ? null : code == Ev.Instantiate ? Spawned(data) : code is 201 or 206 ? Where18(sender, data) : null;
            var b = data?.Kind == "byte[]" ? data.Bytes : null;
            if (b == null || !PoseReader.ViewId(b, sender, out var part) || part != 1)
                return null;
            if (Speaks == Game.V2025)
            {
                if (code != 12 || b.Length < Place25 + 17)
                    return null;
                var r = PoseReader.Read(b, Place25);
                return Sane(r.Item1) ? (r.Item1, r.Item2) : null;
            }

            if (code is not (7 or 9))
                return null;
            int at = PoseReader.Find(b);
            if (at < 0)
                return null;
            var (p, q) = PoseReader.Read(b, at);
            return (p, q);
        }

        private static bool Sane(Vec3 v) => new[] { v.x, v.y, v.z }.All(f => Sys.IsFinite(f) && Math.Abs(f) <= 100000);

        private static (Vec3, Quat?)? Spawned(PV data)
        {
            if (PvJson.Get(data, 1)?.Value is not Custom { Code: (byte)'V' } c || c.Data.Length != 12)
                return null;
            float F(int o) => BitConverter.ToSingle(Enumerable.Reverse(c.Data.Skip(o).Take(4)).ToArray(), 0);
            var v = new Vec3(F(0), F(4), F(8));
            return Sane(v) ? (v, null) : null;
        }

        private static (Vec3, Quat?)? Where18(int sender, PV data)
        {
            foreach (var kv in data.Hash)
            {
                if (kv.Value.Kind != "object[]" || kv.Value.Arr.Length < 5 || kv.Value.Arr[0].Kind != "int" || kv.Value.Arr[0].I != sender * V + 1)
                    continue;
                var a = kv.Value.Arr;
                int o = 3;
                int flags = a[o++].I;
                if (flags != 0)
                {
                    int Of(int flag, int n) => (flags & flag) != 0 ? n : 0;
                    o += Of(RootOffset, 3) + Of(HipPlace, 3);
                    foreach (int f in new[] { HandL, HandR, HeadAt, HipAt, FootL, FootR })
                        o += Of(f, 6);
                    if ((flags & Muscles) != 0 && o + 1 < a.Length)
                        o += 2 + Bits(a[o].L) + Bits(a[o + 1].L);
                    o += Of(BodyPlace, 3) + Of(BodyTurn, 3);
                    if ((flags & Bones) != 0 && o < a.Length)
                        o += 1 + 3 * Bits(a[o].L & 0xffff);
                    o += Of(Gesture, 2) + 2;
                }

                if (o + 8 > a.Length || a[o].Kind != "short")
                    return null;
                int spot = a[o++].I;
                if ((spot & 8) != 0 || (spot & 1) == 0)
                    return null;
                float H(int i) => Pose.Half(BitConverter.GetBytes((short)a[i].I), 0) / 100;
                var q = new Quat(H(o), H(o + 1), H(o + 2), H(o + 3));
                if (a[o + 4].Kind != "float" || a[o + 5].Kind != "float" || a[o + 6].Kind != "float")
                    return null;
                var v = new Vec3((float)a[o + 4].Value, (float)a[o + 5].Value, (float)a[o + 6].Value);
                return Sane(v) ? (v, q) : null;
            }

            return null;
        }

        private static int Bits(long v)
        {
            int n = 0;
            for (; v != 0; v &= v - 1)
                n++;
            return n;
        }

        public static bool Copies => Speaks != Game.V2018;

        internal static int Place(byte code, int part, byte[] b) => part != 1 ? -1
            : Speaks == Game.V2025 ? code == 12 && b.Length > Joints25 ? Place25 : -1 : PoseReader.Find(b);

        internal static void Fill(byte[] b, int o, Vec3 at, Quat? rot, ushort number)
        {
            if (Speaks != Game.V2025)
            {
                PoseReader.Write(b, o, at, rot, number);
                return;
            }

            Put(b, o, at, rot);
            BitConverter.GetBytes(number).CopyTo(b, Number25);
        }

        public static byte[] Voice(IReadOnlyList<byte[]> opus, int actor, int number, int time)
        {
            using var ms = new System.IO.MemoryStream();
            using var b = new System.IO.BinaryWriter(ms);
            bool old = Speaks == Game.V2018;
            b.Write(actor);
            if (old)
                b.Write((ushort)(number / Math.Max(1, opus.Count)));
            b.Write(time);
            foreach (var f in opus)
            {
                b.Write((ushort)number++);
                if (old)
                    b.Write(f.Length);
                else
                    b.Write((ushort)f.Length);
                b.Write(f);
            }

            b.Flush();
            return ms.ToArray();
        }

        public static int VoiceTime => Speaks == Game.V2018 ? 6 : 4;

        public static byte[] Finished(byte code, PV data, int time)
        {
            if (Speaks != Game.V2018 || code != 200 || data?.Kind != "hash" || PvJson.Get(data, 3)?.S != "SendPastEvents")
                return null;
            var p = new List<(byte[], byte[])>
            {
                (Codec.W.Byte(0), PvJson.Get(data, 0)?.Raw ?? Codec.W.Int(1)), (Codec.W.Byte(2), Codec.W.Int(time)),
                (Codec.W.Byte(3), Codec.W.Str("InitialSyncFinished"))
            };
            if (PvJson.Get(data, 4) is { Raw: { } } about)
                p.Add((Codec.W.Byte(4), about.Raw));
            return Codec.W.Hash(p);
        }
    }
}
