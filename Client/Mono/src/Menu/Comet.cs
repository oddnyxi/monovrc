// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    public static class Comet
    {
        public const int Pieces = 30;
        public const float Step = 6.4f;

        public static float Around(float w, float h)
        {
            return 2 * (w - h) + (float)Math.PI * h;
        }

        public static void At(float far, float w, float h, out float x, out float y, out float turn)
        {
            float flat = Math.Max(0, w - h), r = h / 2, bend = (float)Math.PI * r, all = 2 * (flat + bend);
            far %= all;
            if (far < 0)
                far += all;
            if (far < flat)
            {
                x = far - flat / 2;
                y = r;
                turn = 0;
                return;
            }

            far -= flat;
            bool right = far < bend;
            if (!right && far - bend < flat)
            {
                x = flat / 2 - (far - bend);
                y = -r;
                turn = 180;
                return;
            }

            float a = (right ? far : far - bend - flat) / r;
            float side = right ? 1 : -1;
            x = side * (flat / 2 + r * (float)Math.Sin(a));
            y = side * r * (float)Math.Cos(a);
            turn = -a * 180 / (float)Math.PI + (right ? 0 : 180);
        }

        public const float Rim = 3.5f;

        public static void Piece(int i, bool came, float[] edge, out float thick, float[] rgb)
        {
            float u = i / (Pieces - 1f);
            thick = Rim + 1.5f * (1 - u) * (1 - u);
            float[] b = came ? Paint.Hex(Spec.Accent) : new[] { .55f, .55f, .62f };
            float[] a = came ? new[] { .88f + .12f * b[0], .88f + .12f * b[1], .88f + .12f * b[2] } : new[] { .92f, .92f, .96f };
            for (int k = 0; k < 3; k++)
                rgb[k] = u < .25f ? a[k] + (b[k] - a[k]) * u / .25f : b[k] + (edge[k] - b[k]) * (u - .25f) / .75f;
        }
    }
}
