// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NebulaLocal.Core
{
    public enum Joint
    {
        SpineBack,
        SpineRight,
        SpineTurn,
        ChestBack,
        ChestRight,
        ChestTurn,
        UpperBack,
        UpperRight,
        UpperTurn,
        NeckUp,
        NeckTilt,
        NeckTurn,
        HeadUp,
        HeadTilt,
        HeadTurn,
        LegBack,
        LegOut,
        LegTwist,
        KneeStraight,
        KneeTwist,
        FootUp,
        FootTwist,
        ToesUp,
        ShoulderUp = LegBack + 16,
        ShoulderBack,
        ArmUp,
        ArmBack,
        ArmTwist,
        ElbowStraight,
        ElbowTwist,
        HandUp,
        HandOut,
        Count = ShoulderUp + 18
    }

    public sealed class Pose
    {
        private const int First = 100, Hips = 85, Height = 96;
        public const int Bytes = First + (int)Joint.Count * 2;
        private const int LegJoints = 8, ArmJoints = 9;
        public readonly float[] At = new float[(int)Joint.Count];
        public float Lift;
        public float Turn;

        public float this[Joint j] { get => At[(int)j]; set => At[(int)j] = value; }

        private static int Right(Joint j) => (int)j + (j >= Joint.ShoulderUp ? ArmJoints : LegJoints);

        public void Left(Joint j, double v) => At[(int)j] = (float)v;

        public void Right(Joint j, double v) => At[Right(j)] = (float)v;

        public void Both(Joint j, double v)
        {
            Left(j, v);
            Right(j, v);
        }

        public void Swap()
        {
            foreach (var j in new[] { Joint.LegBack, Joint.ShoulderUp })
                for (int i = 0, n = j == Joint.LegBack ? LegJoints : ArmJoints; i < n; i++)
                    (At[(int)j + i], At[(int)j + i + n]) = (At[(int)j + i + n], At[(int)j + i]);
            foreach (var j in new[]
            {
                Joint.SpineRight, Joint.SpineTurn, Joint.ChestRight, Joint.ChestTurn, Joint.UpperRight, Joint.UpperTurn,
                Joint.NeckTilt, Joint.NeckTurn, Joint.HeadTilt, Joint.HeadTurn
            })
                this[j] = -this[j];
        }

        public static bool IsLeg(int joint) => joint >= (int)Joint.LegBack && joint < (int)Joint.ShoulderUp;

        public void From(Pose p)
        {
            Array.Copy(p.At, At, At.Length);
            Lift = p.Lift;
            Turn = p.Turn;
        }

        public void Toward(Pose p, float part)
        {
            for (int i = 0; i < At.Length; i++)
                At[i] += (p.At[i] - At[i]) * part;
            Lift += (p.Lift - Lift) * part;
            float turn = (p.Turn - Turn) % 360;
            Turn += (turn > 180 ? turn - 360 : turn < -180 ? turn + 360 : turn) * part;
        }

        public void Read(byte[] packet)
        {
            for (int i = 0; i < At.Length; i++)
                At[i] = Half(packet, First + i * 2);
            Lift = Turn = 0;
        }

        public void Write(byte[] packet, bool legs, float most = 1)
        {
            for (int i = 0; i < At.Length; i++)
                if (legs || !IsLeg(i))
                    Half(packet, First + i * 2, Sys.IsFinite(At[i]) ? Sys.Clamp(At[i], -most, most) : 0);
            if (!legs || Lift == 0)
                return;
            foreach (int at in new[] { Hips, Height })
                Half(packet, at, Half(packet, at) + Sys.Clamp(Lift, -0.5f, 0.5f));
        }

        internal static float Half(byte[] b, int o)
        {
            int h = b[o] | b[o + 1] << 8, e = h >> 10 & 31, m = h & 1023;
            double v = e == 0 ? m * Math.Pow(2, -24) : (1024 + m) * Math.Pow(2, e - 25);
            return (float)((h & 0x8000) != 0 ? -v : v);
        }

        internal static void Half(byte[] b, int o, float v)
        {
            double a = Math.Abs(v);
            int e = a < Math.Pow(2, -14) ? 0 : (int)Math.Floor(Math.Log(a, 2)) + 15;
            int h = e == 0
                ? (int)Math.Round(a * Math.Pow(2, 24))
                : (e << 10) + (int)Math.Round(a * Math.Pow(2, 25 - e)) - 1024;
            if (v < 0)
                h |= 0x8000;
            b[o] = (byte)h;
            b[o + 1] = (byte)(h >> 8);
        }
    }
}
