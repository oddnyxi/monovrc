// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NebulaLocal.Core
{
    public sealed partial class Acting
    {
        public string What = "";
        public double Speed = 1, Strength = 1;
        public bool Together;
        public double Every = 5;
        public double Since;
        public double Changed, Done;

        public double Moved(double now) => Done + Math.Max(0, now - Changed) * Speed;
    }

    public static class Acts
    {
        private const double Tau = 2 * Math.PI, Fade = 0.5;

        private static double Wave(
            double t, double perSecond, double shift = 0) => Math.Sin(Tau * (t * perSecond + shift));

        private static double Swell(double t, double perSecond) => 0.5 - 0.5 * Math.Cos(Tau * t * perSecond);

        public static readonly Dictionary<string, Action<Pose, double>> All = new()
        {
            ["wave"] = (p, t) =>
            {
                p.Right(Joint.ArmUp, 0.75);
                p.Right(Joint.ArmBack, 0.2);
                p.Right(Joint.ArmTwist, 0.9);
                p.Right(Joint.ElbowStraight, 0.35 + 0.35 * Wave(t, 1.6));
                p.Right(Joint.HandOut, 0.4 * Wave(t, 1.6, 0.15));
                p[Joint.HeadTilt] = (float)(0.2 * Wave(t, 0.4));
            },
            ["dance"] = (p, t) =>
            {
                double beat = Wave(t, 1), half = Wave(t, 0.5);
                p.Lift = (float)(-0.05 * Swell(t, 2));
                p[Joint.SpineRight] = (float)(0.35 * beat);
                p[Joint.SpineTurn] = (float)(0.35 * half);
                p[Joint.ChestRight] = (float)(-0.3 * beat);
                p[Joint.HeadUp] = (float)(0.3 * Wave(t, 2));
                p.Left(Joint.ArmUp, 0.1 + 0.6 * half);
                p.Right(Joint.ArmUp, 0.1 - 0.6 * half);
                p.Both(Joint.ArmBack, -0.2);
                p.Left(Joint.ElbowStraight, 0.1 + 0.4 * beat);
                p.Right(Joint.ElbowStraight, 0.1 - 0.4 * beat);
                p.Left(Joint.KneeStraight, 0.5 - 0.35 * Math.Max(0, beat));
                p.Right(Joint.KneeStraight, 0.5 - 0.35 * Math.Max(0, -beat));
                p.Left(Joint.LegBack, 0.4 - 0.2 * Math.Max(0, beat));
                p.Right(Joint.LegBack, 0.4 - 0.2 * Math.Max(0, -beat));
            },
            ["jacks"] = (p, t) =>
            {
                double open = Swell(t, 1);
                p.Lift = (float)(0.08 * Swell(t, 2));
                p.Both(Joint.ArmUp, -0.5 + 1.45 * open);
                p.Both(Joint.ArmBack, 0.3);
                p.Both(Joint.ElbowStraight, 0.95);
                p.Both(Joint.LegOut, 0.5 * open);
                p.Both(Joint.LegBack, 0.6);
                p.Both(Joint.KneeStraight, 0.95);
            },
            ["squat"] = (p, t) =>
            {
                double down = Swell(t, 0.5);
                p.Lift = (float)(-0.42 * down);
                p.Both(Joint.LegBack, 0.6 - 1.1 * down);
                p.Both(Joint.KneeStraight, 0.95 - 1.35 * down);
                p.Both(Joint.LegOut, 0.25);
                p.Both(Joint.FootUp, 0.35 * down);
                p.Both(Joint.ArmBack, -0.6);
                p.Both(Joint.ArmUp, 0.35);
                p.Both(Joint.ElbowStraight, 0.9);
                p[Joint.SpineBack] = (float)(-0.4 * down);
            },
            ["march"] = (p, t) =>
            {
                double left = Math.Max(0, Wave(t, 1));
                double right = Math.Max(0, -Wave(t, 1));
                double swing = Wave(t, 1);
                p.Left(Joint.LegBack, 0.6 - 1.2 * left);
                p.Right(Joint.LegBack, 0.6 - 1.2 * right);
                p.Left(Joint.KneeStraight, 0.95 - 1.1 * left);
                p.Right(Joint.KneeStraight, 0.95 - 1.1 * right);
                p.Both(Joint.ArmUp, -0.5);
                p.Left(Joint.ArmBack, 0.2 + 0.5 * swing);
                p.Right(Joint.ArmBack, 0.2 - 0.5 * swing);
                p.Both(Joint.ElbowStraight, 0);
            },
            ["kick"] = (p, t) =>
            {
                bool other = Math.Floor(t * 0.8) % 2 != 0;
                double up = Math.Pow(Swell(t, 0.8), 2);
                Action<Joint, double> leg = p.Right, hold = p.Left;
                if (other)
                    (leg, hold) = (hold, leg);
                leg(Joint.LegBack, 0.6 - 1.5 * up);
                leg(Joint.KneeStraight, 0.9 - 2.4 * up * (1 - up));
                hold(Joint.LegBack, 0.6);
                hold(Joint.KneeStraight, 0.9);
                p[Joint.SpineBack] = (float)(0.3 * up);
                p.Both(Joint.ArmUp, 0.25);
                p.Both(Joint.ElbowStraight, 0.3);
            },
            ["flail"] = (p, t) =>
            {
                p.Left(Joint.ArmUp, 0.1 + 0.9 * Wave(t, 1.3));
                p.Left(Joint.ArmBack, 0.8 * Wave(t, 1.3, 0.25));
                p.Right(Joint.ArmUp, 0.1 + 0.9 * Wave(t, 1.3, 0.5));
                p.Right(Joint.ArmBack, 0.8 * Wave(t, 1.3, 0.75));
                p.Both(Joint.ElbowStraight, 0.6 + 0.3 * Wave(t, 2.1));
                p[Joint.HeadTurn] = (float)(0.5 * Wave(t, 0.7));
                p[Joint.SpineRight] = (float)(0.4 * Wave(t, 0.9));
            },
            ["headbang"] = (p, t) =>
            {
                double down = Swell(t, 2);
                p[Joint.NeckUp] = p[Joint.HeadUp] = (float)(0.3 - 1.2 * down);
                p[Joint.SpineBack] = (float)(-0.1 - 0.35 * down);
                p.Both(Joint.ArmBack, -0.3);
                p.Both(Joint.ArmUp, -0.35 + 0.1 * down);
                p.Both(Joint.ElbowStraight, -0.3);
            },
            ["nod"] = (p, t) => p[Joint.HeadUp] = p[Joint.NeckUp] = (float)(-0.1 + 0.45 * Wave(t, 1.2)),
            ["no"] = (p, t) => p[Joint.HeadTurn] = p[Joint.NeckTurn] = (float)(0.6 * Wave(t, 1.1)),
            ["look"] = (p, t) =>
            {
                double k = Math.Floor(t * 0.6), f = Math.Min(1, (t * 0.6 - k) * 4);
                double turn = Mix(Some(k, 1), Some(k + 1, 1), f), up = Mix(Some(k, 2), Some(k + 1, 2), f);
                p[Joint.HeadTurn] = p[Joint.NeckTurn] = (float)(0.8 * turn);
                p[Joint.HeadUp] = (float)(0.5 * up);
                p[Joint.ChestTurn] = (float)(0.4 * turn);
            },
            ["stretch"] = (p, t) =>
            {
                double up = Math.Min(1, 1.3 * Swell(t, 0.2));
                p.Both(Joint.ArmUp, -0.5 + 1.5 * up);
                p.Both(Joint.ShoulderUp, 0.8 * up);
                p.Both(Joint.ElbowStraight, 0.6 + 0.35 * up);
                p[Joint.SpineBack] = p[Joint.ChestBack] = (float)(0.45 * up);
                p[Joint.HeadUp] = (float)(0.5 * up);
                p[Joint.SpineRight] = (float)(0.4 * up * Wave(t, 0.4));
            },
            ["bow"] = (p, t) =>
            {
                double down = Math.Min(1, 1.4 * Swell(t, 0.3));
                p[Joint.SpineBack] = p[Joint.ChestBack] = (float)(-0.95 * down);
                p[Joint.HeadUp] = (float)(-0.4 * down);
                p.Both(Joint.LegBack, 0.6 - 0.5 * down);
                p.Both(Joint.KneeStraight, 0.95);
            },
            ["twist"] = (p, t) =>
            {
                double s = Wave(t, 0.9);
                p[Joint.SpineTurn] = p[Joint.ChestTurn] = (float)(0.9 * s);
                p[Joint.HeadTurn] = (float)(-0.6 * s);
                p.Both(Joint.ArmUp, 0.3);
                p.Both(Joint.ElbowStraight, 0.2);
            },
            ["robot"] = (p, t) =>
            {
                double k = Math.Floor(t * 1.5), f = Math.Min(1, (t * 1.5 - k) * 6);
                double At(int which) => Mix(Math.Sign(Some(k, which)), Math.Sign(Some(k + 1, which)), f);
                p.Left(Joint.ArmUp, 0.4);
                p.Right(Joint.ArmUp, 0.4);
                p.Both(Joint.ArmBack, 0.3);
                p.Both(Joint.ElbowStraight, -0.1);
                p.Left(Joint.ArmTwist, 0.7 * At(1));
                p.Right(Joint.ArmTwist, 0.7 * At(2));
                p[Joint.HeadTurn] = (float)(0.7 * At(3));
                p[Joint.SpineTurn] = (float)(0.4 * At(4));
            },
            ["zombie"] = (p, t) =>
            {
                p.Both(Joint.ArmUp, 0.35);
                p.Both(Joint.ArmBack, -0.6);
                p.Left(Joint.ElbowStraight, 0.75 + 0.15 * Wave(t, 0.5));
                p.Right(Joint.ElbowStraight, 0.75 - 0.15 * Wave(t, 0.5));
                p.Both(Joint.HandUp, -0.6);
                p[Joint.HeadTilt] = 0.6f;
                p[Joint.SpineRight] = (float)(0.35 * Wave(t, 0.5));
                p[Joint.SpineBack] = -0.25f;
            },
            ["spin"] = (p, t) =>
            {
                p.Turn = (float)(t * 270 % 360);
                p.Both(Joint.ArmUp, 0.4);
                p.Both(Joint.ArmBack, 0.3);
                p.Both(Joint.ElbowStraight, 0.95);
            },
            ["tpose"] = (p, t) =>
            {
                Array.Clear(p.At, 0, p.At.Length);
                p.Both(Joint.ArmUp, 0.4);
                p.Both(Joint.ArmBack, 0.3);
                p.Both(Joint.ElbowStraight, 1);
                p.Both(Joint.LegBack, 0.6);
                p.Both(Joint.KneeStraight, 1);
            },
            ["wiggle"] = (p, t) =>
            {
                for (int i = 0; i < p.At.Length; i++)
                    if (!Pose.IsLeg(i))
                        p.At[i] = (float)(0.8 * Smooth(t * 1.4, i));
                    else
                        p.At[i] += (float)(0.25 * Smooth(t * 1.4, i));
            },
            ["glitch"] = (p, t) =>
            {
                double k = Math.Floor(t * 6);
                for (int i = 0; i < p.At.Length; i++)
                    p.At[i] = Pose.IsLeg(i) ? p.At[i] + (float)(0.3 * Some(k, i)) : (float)(0.9 * Some(k, i));
                p.Turn = (float)(25 * Some(k, 99));
            },
            ["noodle"] = (p, t) =>
            {
                p.Both(Joint.ArmUp, -0.7);
                p.Left(Joint.ArmBack, 0.5 * Wave(t, 0.7));
                p.Right(Joint.ArmBack, 0.5 * Wave(t, 0.7, 0.4));
                p.Both(Joint.ElbowStraight, 0.6 + 0.3 * Wave(t, 0.9));
                p[Joint.SpineRight] = (float)(0.7 * Wave(t, 0.45));
                p[Joint.SpineBack] = (float)(-0.4 + 0.4 * Wave(t, 0.33));
                p[Joint.ChestRight] = (float)(0.6 * Wave(t, 0.45, 0.2));
                p[Joint.NeckTilt] = (float)(0.8 * Wave(t, 0.45, 0.35));
                p[Joint.HeadTilt] = (float)(0.8 * Wave(t, 0.45, 0.45));
            },
            ["helicopter"] = (p, t) =>
            {
                p.Both(Joint.ArmUp, 0.4);
                p.Both(Joint.ArmBack, 0.3);
                p.Both(Joint.ElbowStraight, 1);
                p.Turn = (float)(t * 540 % 360);
                p.Lift = (float)(0.2 * Swell(t, 0.3));
            },
            ["mirror"] = (p, t) => p.Swap(),
            ["backwards"] = (p, t) => p.Turn = 180
        };

        private static readonly string[] Names = All.Keys.Where(k => k is not ("tpose" or "mirror" or "backwards")).ToArray();

        private static double Mix(double a, double b, double f) => a + (b - a) * f * f * (3 - 2 * f);

        private static double Some(double k, int which)
        {
            double v = Math.Sin(k * 127.1 + which * 311.7) * 43758.5453;
            return (v - Math.Floor(v)) * 2 - 1;
        }

        private static double Smooth(double t, int which)
        {
            double k = Math.Floor(t);
            return Mix(Some(k, which), Some(k + 1, which), t - k);
        }

        public static void Apply(Acting a, Pose p, double now, int bot, Pose spare, Pose rest)
        {
            double t = Math.Max(0, now - a.Since);
            int own = a.Together ? 0 : bot;
            float strength = (float)(Sys.Clamp(a.Strength, 0, 1) * Math.Min(1, t / Fade));
            double moved = a.Moved(now) + own * 0.37;
            rest.From(p);
            if (a.What != "random")
            {
                if (!All.TryGetValue(a.What, out var act))
                    return;
                spare.From(rest);
                act(spare, moved);
                p.Toward(spare, strength);
                return;
            }

            double every = Sys.Clamp(a.Every, 1, 60), slot = t / every + own * 0.619;
            long k = (long)Math.Floor(slot);
            double since = (slot - k) * every;
            if (since < Fade && k > 0)
            {
                spare.From(rest);
                All[Pick(k - 1, own)](spare, moved);
                p.Toward(spare, strength);
            }

            spare.From(rest);
            All[Pick(k, own)](spare, moved);
            if (since < Fade && k > 0)
                p.Toward(spare, (float)(since / Fade) * strength);
            else
                p.Toward(spare, strength);
        }

        internal static string Pick(long slot, int bot)
        {
            int At(long k) => (int)((Some(k, 1000 + bot) + 1) / 2 * Names.Length) % Names.Length;
            int last = -1;
            for (long k = Math.Max(0, slot - 6); k <= slot; k++)
            {
                int now = At(k);
                if (now == last)
                    now = (now + 1) % Names.Length;
                last = now;
            }

            return Names[last];
        }
    }
}
