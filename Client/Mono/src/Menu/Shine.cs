// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    public static class Shine
    {
        public const float Round = 14;
        public const float Flow = 9;
        public const float Every = 6, Pass = 1.5f;
        public const int Slices = 26;
        public const float Thick = 13;

        static float Part(double t, float of)
        {
            return (float)(t / of - Math.Floor(t / of));
        }

        public static float Turn(double t)
        {
            float p = Part(t, Round);
            return (float)(360 * (p - .28 * Math.Sin(4 * Math.PI * p) / (2 * Math.PI)));
        }

        public static float Nod(double t)
        {
            return (float)(7 * Math.Sin(2 * Math.PI * Part(t, 7)));
        }

        public static float Depth(int i, float turn)
        {
            float z = Thick * (.5f - i / (Slices - 1f));
            return Math.Cos(turn * Math.PI / 180) < 0 ? -z : z;
        }

        public static float[] Slice(int i, float turn, float[] face, float[] side)
        {
            float facing = (float)Math.Abs(Math.Cos(turn * Math.PI / 180));
            if (i < Slices - 1)
                return Mix(new float[3], side, .55f + .45f * i / (Slices - 2f));
            var c = Mix(side, face, .35f + .65f * facing);
            return Mix(c, new[] { 1f, 1, 1 }, .22f * (float)Math.Pow(facing, 24));
        }

        public static float[] At(float x, double t, float[] main, float[] second)
        {
            float wave = .5f - .5f * (float)Math.Cos(2 * Math.PI * (x * .75 - Part(t, Flow)));
            var c = Mix(main, second, wave);
            float now = Part(t, Every) * Every / Pass;
            if (now >= 1)
                return c;
            float off = (x - (-.35f + 1.7f * now)) / .13f;
            return Mix(c, new[] { 1f, 1, 1 }, .92f * (float)Math.Exp(-off * off));
        }

        public static float Open(double t)
        {
            return .5f - .5f * (float)Math.Cos(2 * Math.PI * Part(t, 4.5f));
        }

        static float[] Mix(float[] a, float[] b, float k)
        {
            return new[] { a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k };
        }
    }
}
