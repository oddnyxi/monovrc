// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using NebulaLocal.Core;
using NebulaLocal.Types;

namespace MonoVRC
{
    static class Puppet
    {
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static readonly Pose pose = new Pose(), spare = new Pose(), rest = new Pose();
        static readonly Acting acting = new Acting();
        static byte[] still;

        internal static bool Freeze, Turn;
        internal static float Lift;

        internal static string Act
        {
            get { return acting.What; }
        }

        internal static bool On
        {
            get { return Freeze || Turn || Lift != 0 || acting.What != ""; }
        }

        internal static float Speed
        {
            get { return (float)acting.Speed; }
            set
            {
                double now = clock.Elapsed.TotalSeconds;
                acting.Done = acting.Moved(now);
                acting.Changed = now;
                acting.Speed = value;
            }
        }

        internal static float Strength
        {
            get { return (float)acting.Strength; }
            set { acting.Strength = value; }
        }

        internal static void Do(string what)
        {
            acting.What = what;
            acting.Since = acting.Changed = clock.Elapsed.TotalSeconds;
            acting.Done = 0;
        }

        internal static void Stop()
        {
            Do("");
            Freeze = Turn = false;
            Lift = 0;
            still = null;
        }

        internal static void NewWorld()
        {
            Freeze = false;
            still = null;
        }

        internal static bool Change(byte[] b)
        {
            int at = PoseReader.Find(b);
            if (at < 0)
                return true;
            if (Tapes.Mine && !Tapes.Change(b, at))
                return false;
            if (!Freeze)
                still = null;
            else if (still == null)
                still = (byte[])b.Clone();
            else
            {
                if (still.Length != b.Length)
                    return false;
                var time = BitConverter.ToInt32(b, 4);
                var number = BitConverter.ToUInt16(b, at + 39);
                still.CopyTo(b, 0);
                BitConverter.GetBytes(time).CopyTo(b, 4);
                BitConverter.GetBytes(number).CopyTo(b, at + 39);
            }

            double now = clock.Elapsed.TotalSeconds;
            float turn = 0;
            if (acting.What != "" && b.Length >= Pose.Bytes)
            {
                pose.Read(b);
                Acts.Apply(acting, pose, now, 0, spare, rest);
                pose.Write(b, true);
                turn = pose.Turn;
            }

            if (Turn)
                turn += (float)(now * 220 * acting.Speed % 360);
            if (turn == 0 && Lift == 0)
                return true;
            var was = PoseReader.Read(b, at);
            var q = turn == 0 ? (Quat?)null : Quat.Yaw(Patterns.YawOf(was.Item2) + turn);
            var spot = new Vec3(was.Item1.x, was.Item1.y + Lift, was.Item1.z);
            PoseReader.Write(b, at, spot, q, BitConverter.ToUInt16(b, at + 39));
            return true;
        }
    }
}
