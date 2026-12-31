// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NebulaLoader
{
    public static class Paint
    {
        public const string Window = "0b0b0c";
        public const string Bar = "111113";
        public const string Card = "161618";
        public const string Over = "2a2a2e";
        public const string Line = "26262a";
        public const string Edge = "3c3c42";
        public const string Dim1 = "a6a6ad";
        public const string Bright1 = "ffffff";
        public const string Accent = "e0263b";

        static double Linear(double v)
        {
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }

        public static float[] Ratio(float[] from, float[] to)
        {
            var r = new float[3];
            for (int i = 0; i < 3; i++)
            {
                double v = Math.Min(1, Linear(to[i]) / Math.Max(1e-5, Linear(from[i])));
                r[i] = (float)(v <= .0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - .055);
            }

            return r;
        }

        public static float[] Hex(string h)
        {
            int v = Convert.ToInt32(h, 16);
            return new[] { (v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f };
        }

        public static bool Teal(float r, float g, float b)
        {
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            if (max < .03f || d / max < .12f || max == r)
                return false;
            float hue = max == g ? 120 + 60 * (b - r) / d : 240 + 60 * (r - g) / d;
            return hue >= 158 && hue <= 202;
        }

        public static void Tint(ref float r, ref float g, ref float b, bool text)
        {
            float v = Math.Max(g, b);
            if (text)
            {
                var c = Hex(v >= .75f ? Bright1 : Dim1);
                r = c[0];
                g = c[1];
                b = c[2];
                return;
            }

            v = v >= .5f ? .35f + .6f * v : v * .5f;
            r = v * .98f;
            g = v * .98f;
            b = Math.Min(1, v * 1.03f);
        }

        public static bool Pixels(byte[] rgba)
        {
            int teal = 0, solid = 0;
            for (int i = 0; i < rgba.Length; i += 4)
                if (rgba[i + 3] > 8)
                {
                    solid++;
                    if (Teal(rgba[i] / 255f, rgba[i + 1] / 255f, rgba[i + 2] / 255f))
                        teal++;
                }

            if (solid == 0 || teal * 20 < solid)
                return false;
            for (int i = 0; i < rgba.Length; i += 4)
            {
                float r = rgba[i] / 255f, g = rgba[i + 1] / 255f, b = rgba[i + 2] / 255f;
                if (!Teal(r, g, b))
                    continue;
                float v = (float)Math.Pow(Math.Max(g, b), 1.5);
                rgba[i] = rgba[i + 1] = (byte)(255 * v * .96f);
                rgba[i + 2] = (byte)(255 * v);
            }

            return true;
        }

        public static byte[] Rounded(int n, float radius, float ring)
        {
            var p = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Outside(x + .5f, y + .5f, n, radius), a = Clamp(.5f - d);
                    if (ring > 0)
                        a *= Clamp(.5f + d + ring);
                    int i = (y * n + x) * 4;
                    p[i] = p[i + 1] = p[i + 2] = 255;
                    p[i + 3] = (byte)(255 * a + .5f);
                }

            return p;
        }

        public static byte[] See(byte[] p, float a)
        {
            if (a < 1)
                for (int i = 3; i < p.Length; i += 4)
                    p[i] = (byte)(p[i] * a);
            return p;
        }

        public static byte[] Hanging(int n, float radius, float ring)
        {
            var p = Rounded(n, radius, ring);
            int m = n / 2;
            for (int y = m + 1; y < n; y++)
                Array.Copy(p, m * n * 4, p, y * n * 4, n * 4);
            return p;
        }

        public static byte[] Pad(byte[] p, int n, int m)
        {
            if (m == 0)
                return p;
            int w = n + m * 2;
            var r = new byte[w * w * 4];
            for (int y = 0; y < n; y++)
                Array.Copy(p, y * n * 4, r, ((y + m) * w + m) * 4, n * 4);
            return r;
        }

        public static byte[] Round(UnityEngine.Color32[] p, int w, int h, int n)
        {
            var o = new byte[n * n * 4];
            int side = Math.Min(w, h), x0 = (w - side) / 2, y0 = (h - side) / 2;
            float k = (float)side / n;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int ax = x0 + (int)(x * k);
                    int bx = Math.Max(ax + 1, x0 + (int)((x + 1) * k));
                    int ay = y0 + (int)(y * k);
                    int by = Math.Max(ay + 1, y0 + (int)((y + 1) * k));
                    int r = 0, g = 0, b = 0, c = 0;
                    for (int j = ay; j < by && j < h; j++)
                        for (int i = ax; i < bx && i < w; i++)
                        {
                            var q = p[j * w + i];
                            r += q.r;
                            g += q.g;
                            b += q.b;
                            c++;
                        }

                    int u = (y * n + x) * 4;
                    if (c == 0)
                        continue;
                    o[u] = (byte)(r / c);
                    o[u + 1] = (byte)(g / c);
                    o[u + 2] = (byte)(b / c);
                    float dx = x + .5f - n / 2f, dy = y + .5f - n / 2f;
                    o[u + 3] = (byte)(255 * Clamp(n / 2f - (float)Math.Sqrt(dx * dx + dy * dy)));
                }

            return o;
        }

        public static byte[] Pill(int w, int h)
        {
            var p = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    p[i] = p[i + 1] = p[i + 2] = 255;
                    p[i + 3] = (byte)(255 * Round(x + .5f, y + .5f, w, h, h / 2f));
                }

            return p;
        }

        public static byte[] CardPicture(int n, float radius, string fill, string line)
        {
            var p = Rounded(n, radius, 0);
            float[] f = Hex(fill), l = Hex(line);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float k = Clamp(.5f + Outside(x + .5f, y + .5f, n, radius) + 3);
                    int i = (y * n + x) * 4;
                    for (int c = 0; c < 3; c++)
                        p[i + c] = (byte)(255 * (f[c] * (1 - k) + l[c] * k) + .5f);
                }

            return p;
        }

        static float Clamp(float v)
        {
            return v < 0 ? 0 : v > 1 ? 1 : v;
        }

        static float Outside(float x, float y, int n, float r)
        {
            float qx = Math.Abs(x - n / 2f) - n / 2f + r;
            float qy = Math.Abs(y - n / 2f) - n / 2f + r;
            float ax = Math.Max(0, qx);
            float ay = Math.Max(0, qy);
            return (float)Math.Sqrt(ax * ax + ay * ay) + Math.Min(0, Math.Max(qx, qy)) - r;
        }

        public enum Block { Keep, Gone, Card, Line, Dark, Field }

        public static Block Plain(float r, float g, float b, float a, float w, float h, bool popup)
        {
            float max = Math.Max(r, Math.Max(g, b));
            bool teal = Teal(r, g, b), small = Math.Min(w, h) < 60;
            if (teal && Math.Min(w, h) <= 12)
                return Block.Line;
            if (teal && a < .1f)
                return Block.Field;
            if (w > 1400 && h < 90)
                return Block.Gone;
            if (teal && max > .3f)
                return popup && h < 150 && h * 3 < w ? Block.Gone : Block.Card;
            if (teal)
                return small && h < 30 ? Block.Dark : Block.Card;
            return max < .22f && a > .02f ? small || a < .2f || w > 1400 ? Block.Dark : Block.Card : Block.Keep;
        }

        public static bool Yellow(float r, float g, float b)
        {
            return r > .6f && g > .6f && b < .35f;
        }

        static float Round(float x, float y, int w, int h, float r)
        {
            float qx = Math.Max(0, Math.Abs(x - w / 2f) - w / 2f + r);
            float qy = Math.Max(0, Math.Abs(y - h / 2f) - h / 2f + r);
            return Math.Min(1, Math.Max(0, r + .5f - (float)Math.Sqrt(qx * qx + qy * qy)));
        }

        public static string Rank(string rank)
        {
            switch (rank)
            {
                case "Trusted":
                    return "8143e6";
                case "Known":
                    return "ff7b42";
                case "User":
                    return "2bcf5c";
                case "New user":
                    return "1778ff";
                default:
                    return "cccccc";
            }
        }

        public static bool Bright(float[] c)
        {
            return c[0] * .3f + c[1] * .59f + c[2] * .11f > .6f;
        }

        public static string PingColor(int ms)
        {
            return ms > 150 ? "ff5555" : ms > 75 ? "ffd34d" : "59e37f";
        }

        public static string FpsColor(int f)
        {
            return f > 60 ? "59e37f" : f > 25 ? "ffd34d" : "ff5555";
        }

        static string C(string hex, string s)
        {
            return "<color=#" + hex + ">" + s + "</color>";
        }

        public static string Entry(
            string name, string rank, bool master, bool friend, bool mobile, bool vr, int fps, int ping)
        {
            return (master ? C("ffb300", "H") + "  " : "") + (friend ? C("ffe04d", "F") + "  " : "")
            + C(Rank(rank), name) + "   " + C(Dim1, mobile ? "Quest" : vr ? "VR" : "PC") + "   "
            + (ping <= 0 ? "" : C(PingColor(ping), ping + " ms") + "   ")
            + (fps <= 0 ? "" : C(FpsColor(fps), fps + " fps"));
        }
    }
}
