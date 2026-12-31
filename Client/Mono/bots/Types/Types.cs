// SPDX-License-Identifier: GPL-3.0-only
// Small value types, ported from the original NebulaBots Types/.
using System;

namespace NebulaLocal.Types
{
    public struct Vec3
    {
        public float x, y, z;

        public Vec3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static Vec3 Up => new Vec3(0, 1, 0);

        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.x - b.x, a.y - b.y, a.z - b.z);

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.x + b.x, a.y + b.y, a.z + b.z);

        public static Vec3 operator *(Vec3 v, float s) => new Vec3(v.x * s, v.y * s, v.z * s);

        public float Magnitude() => (float)Math.Sqrt(x * x + y * y + z * z);

        public Vec3 Normalized()
        {
            float m = Magnitude();
            return m > 1e-5f ? new Vec3(x / m, y / m, z / m) : new Vec3(0, 0, 0);
        }

        public static float Distance(Vec3 a, Vec3 b) => (a - b).Magnitude();

        public override string ToString() => $"({x:F2}, {y:F2}, {z:F2})";
    }

    public struct Quat
    {
        public float x, y, z, w;

        public Quat(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public static Quat Identity => new Quat(0, 0, 0, 1);

        public static Quat Facing(float deg) => Yaw(deg);

        public static Quat Yaw(float deg)
        {
            float r = deg * (float)Math.PI / 360f;
            return new Quat(0, (float)Math.Sin(r), 0, (float)Math.Cos(r));
        }
    }

    public sealed class RemotePlayer
    {
        public int Actor;
        public string Name = "?";
        public string UserId = "";
        public string AvatarId = "";
        public Vec3 Position;
        public Quat Rotation = Quat.Identity;
        public long LastUpdate;
    }
}
