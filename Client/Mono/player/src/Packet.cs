using System;
using System.IO;
using System.Linq;
using System.Numerics;
using NebulaLocal.Core;
using NebulaLocal.Types;

namespace Mono.Player
{
    public static class Packet
    {
        private const int Weight = 83, Turn = 89, Second = 94, Joints = 100;
        public const int Size = 198, PoseAt = 21;
        public const float Real = .941f;
        private static readonly byte[] Blank = Body.At(0, false);

        private static float Half(byte[] b, int o) => (float)BitConverter.ToHalf(b, o);

        private static void Half(byte[] b, int o, float v) =>
            BitConverter.TryWriteBytes(b.AsSpan(o), (Half)(float.IsFinite(v) ? v : 0));

        private static Vector3 Spot(byte[] b, int o) => new(Half(b, o), Half(b, o + 2), Half(b, o + 4));

        private static void Spot(byte[] b, int o, Vector3 v)
        {
            Half(b, o, v.X);
            Half(b, o + 2, v.Y);
            Half(b, o + 4, v.Z);
        }

        public static byte[] Write(Skeleton s, float yaw, float size)
        {
            var b = (byte[])Blank.Clone();
            var w = s.Weight() * Real * size;
            Spot(b, Weight, w);
            Spot(b, Second, w + new Vector3(0, .017f, .022f));
            var q = s.Facing();
            PoseReader.Pack(b, Turn, new Quat(q.X, q.Y, q.Z, q.W));
            for (int i = 0; i < 49; i++)
                Half(b, Joints + 2 * i, s.M[i]);
            PoseReader.Write(b, PoseAt, default, Quat.Yaw(yaw), 0);
            return b;
        }

        public static bool Read(byte[] b, Skeleton s, ref float size)
        {
            if (b.Length < Size)
                return false;
            for (int i = 0; i < 49; i++)
                s.M[i] = Math.Clamp(Half(b, Joints + 2 * i), -1.5f, 1.5f);
            if (s.M.Any(float.IsNaN))
                return false;
            var t = PoseReader.Unpack(b, Turn);
            var turn = Quaternion.Normalize(new Quaternion(t.x, t.y, t.z, t.w));
            s.Hips = Vector3.Zero;
            s.HipsTurn = Quaternion.Identity;
            s.All();
            s.HipsTurn = turn * Quaternion.Inverse(s.Facing());
            s.All();
            var w = Spot(b, Weight);
            float high = s.Weight().Y - s.Lowest();
            if (high > .85f && w.Y > .05f)
                size += (w.Y / (Real * high) - size) * (size <= 0 ? 1 : .1f);
            if (size <= 0)
                size = 1;
            s.Hips = w / (Real * size) - s.Weight();
            s.All();
            return true;
        }
    }
}
