// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MonoVRC
{
    public static class Icons
    {
        const float Pen = 1.15f;

        public static readonly Dictionary<string, string> All = new Dictionary<string, string>
        {
            ["ring"] =
                "o 12 12 8.2|c 12 12 1.8|-c 12 3.8 3.4|-c 4.9 16.1 3.4|-c 19.1 16.1 3.4|c 12 3.8 2.1|c 4.9 16.1 2.1|c 19.1 16.1 2.1",
            ["wave"] = "a 6 12 3 180 360|a 12 12 3 0 180|a 18 12 3 180 360",
            ["clock"] = "o 12 12 9|l 12 7 12 12.5|l 12 12.5 15.5 14.5",
        };

        public static readonly Dictionary<string, string> Solid = new Dictionary<string, string>
        {
            ["person"] = "c 12 6.8 4.2|p .9 8.4 13 15.6 13 17.4 20.8 6.6 20.8",
            ["people"] =
                "c 5.7 8.7 2.9|c 18.3 8.7 2.9|p .7 3.8 13 9 13 9 18.8 2.4 18.8|p .7 15 13 20.2 13 21.6 18.8 15 18.8|-c 12 7 4.9|-p 1.7 8.6 13 15.4 13 17 22 7 22|c 12 7 3.9|p .8 8.6 13 15.4 13 17 20.8 7 20.8",
            ["globe"] =
                "c 12 12 9.6|-t .62 2 12 22 12|-t .62 12 2 12 22|-q .62 5 12 11.4 -52 52|-q .62 19 12 11.4 128 232",
            ["shirt"] =
                "p .6 8.2 3.6 3 6.8 4.9 11.4 7 10.4 7 20.4 17 20.4 17 10.4 19.1 11.4 21 6.8 15.8 3.6|-c 12 2.7 3",
            ["shield"] =
                "p .9 12 2.8 19.6 5.8 19.6 12 16.4 17.9 12 20.9 7.6 17.9 4.4 12 4.4 5.8|-c 11.6 11.8 4|c 13.7 10.3 3.5",
            ["wing"] =
                "c 15 4.2 2.3|t 1.75 13.2 8.8 10.8 13.8|t 1.3 13 8.8 17 11.6|t 1.3 17 11.6 20.2 9.8|t 1.3 12.8 8.6 8 8.8|t 1.3 8 8.8 5.8 12.2|t 1.5 11 14 14.8 16.6|t 1.5 14.8 16.6 14.2 21.2|t 1.5 10.8 14 8.8 17.8|t 1.5 8.8 17.8 3.8 18.4",
            ["say"] =
                "b 2.6 3.6 18.8 13 2.8|p .4 6.6 15.5 6.6 21 12.6 15.5|-c 7.6 10.1 1.25|-c 12 10.1 1.25|-c 16.4 10.1 1.25",
            ["note"] =
                "c 6.8 17.4 3.2|c 16.8 15.4 3.2|t .95 9.1 17.2 9.1 6|t .95 19.1 15.2 19.1 4|p .5 8.7 5.4 19.5 3.2 19.5 7 8.7 9.2",
            ["skip"] = "p .7 5.4 5.4 15 12 5.4 18.6|b 16.8 4.8 3 14.4 .9",
            ["skipback"] = "p .7 18.6 5.4 9 12 18.6 18.6|b 4.2 4.8 3 14.4 .9",
            ["playpause"] = "p .7 3.6 5.4 12.4 12 3.6 18.6|b 14.4 4.8 2.8 14.4 .9|b 19 4.8 2.8 14.4 .9",
            ["screen"] = "b 2 3.6 20 13.4 2|-p .5 10 7.2 15 10.3 10 13.4|b 7.5 19.2 9 2.2 1",
            ["pin"] = "c 12 9 6.6|p .5 6.2 12.4 17.8 12.4 12 21.8|-c 12 9 2.5",
            ["gear"] =
                "c 12 12 7.4|b 10 1.8 4 20.4 1.2|t 2 5.1 5.1 18.9 18.9|t 2 18.9 5.1 5.1 18.9|t 2 2.9 12 21.1 12|-c 12 12 3.3",
            ["headset"] =
                "q 1.05 12 12 8.6 180 360|b 1.8 11.6 5 8.6 1.9|b 17.2 11.6 5 8.6 1.9|t .8 19.4 19.6 14.6 21.6|c 13.6 21.6 1.4",
            ["info"] = "c 12 12 9.8|-c 12 7 1.7|-b 10.6 10.2 2.8 8 .8",
            ["bigmenu"] =
                "p .3 2.5 2.5 21.5 2.5 21.5 21.5 2.5 21.5|-p .2 4.7 4.7 19.3 4.7 19.3 19.3 4.7 19.3|b 2.2 13.6 8.2 8.2 .8|-b 2.2 12 1.6 1.6 0|p .3 12.6 6.2 17.8 6.2 17.8 11.4|t 1.1 11.4 12.6 16 8",
            ["burger"] = "t 1.2 3 5 21 5|t 1.2 3 12 21 12|t 1.2 3 19 21 19",
            ["mono"] = "c 11 12.6 9.4|-c 15.6 9.4 8|c 17 8.4 2.7",
        };

        public static float[] Draw(string name, int size)
        {
            string how;
            if (!Solid.TryGetValue(name, out how))
                how = All[name];
            var shapes = how.Split('|').Select(s =>
            {
                bool cut = s[0] == '-';
                var p = (cut ? s.Substring(1) : s).Split(' ');
                return new
                {
                    cut,
                    kind = p[0],
                    n = p.Skip(1).Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray()
                };
            }).ToArray();
            var a = new float[size * size];
            float k = 24f / size;
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    float x = (i + .5f) * k, y = 24 - (j + .5f) * k, v = 0;
                    foreach (var s in shapes)
                    {
                        float c = Math.Min(1, Math.Max(0, .5f - Far(s.kind, s.n, x, y) / k));
                        v = s.cut ? v * (1 - c) : Math.Max(v, c);
                    }

                    a[j * size + i] = v;
                }

            return a;
        }

        static float Len(float x, float y)
        {
            return (float)Math.Sqrt(x * x + y * y);
        }

        static float Far(string kind, float[] n, float x, float y)
        {
            switch (kind)
            {
                case "c":
                    return Len(x - n[0], y - n[1]) - n[2];
                case "o":
                    return Math.Abs(Len(x - n[0], y - n[1]) - n[2]) - Pen;
                case "t":
                case "l":
                {
                    bool own = kind == "t";
                    float w = own ? n[0] : Pen;
                    int o = own ? 1 : 0;
                    float ax = x - n[o], ay = y - n[o + 1], bx = n[o + 2] - n[o], by = n[o + 3] - n[o + 1];
                    float t = Math.Min(1, Math.Max(0, (ax * bx + ay * by) / (bx * bx + by * by)));
                    return Len(ax - bx * t, ay - by * t) - w;
                }

                case "p":
                {
                    int m = (n.Length - 1) / 2;
                    float best = 1e9f;
                    bool inside = false;
                    for (int i = 0, j = m - 1; i < m; j = i++)
                    {
                        float ix = n[1 + i * 2];
                        float iy = n[2 + i * 2];
                        float jx = n[1 + j * 2];
                        float jy = n[2 + j * 2];
                        float ex = jx - ix;
                        float ey = jy - iy;
                        float qx = x - ix;
                        float qy = y - iy;
                        float t = Math.Min(1, Math.Max(0, (qx * ex + qy * ey) / (ex * ex + ey * ey)));
                        best = Math.Min(best, Len(qx - ex * t, qy - ey * t));
                        if (iy > y != jy > y && x < ex * (y - iy) / ey + ix)
                            inside = !inside;
                    }

                    return (inside ? -best : best) - n[0];
                }

                case "q":
                    return Far("a", n.Skip(1).ToArray(), x, y) + Pen - n[0];
                case "b":
                case "r":
                {
                    float hx = n[2] / 2;
                    float hy = n[3] / 2;
                    float r = n[4];
                    float qx = Math.Abs(x - n[0] - hx) - hx + r;
                    float qy = Math.Abs(y - n[1] - hy) - hy + r;
                    float f = Len(Math.Max(qx, 0), Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - r;
                    return kind == "b" ? f : Math.Abs(f) - Pen;
                }

                case "a":
                {
                    float dx = x - n[0], dy = y - n[1];
                    double deg = Math.Atan2(dy, dx) * 180 / Math.PI;
                    while (deg < n[3])
                        deg += 360;
                    while (deg >= n[3] + 360)
                        deg -= 360;
                    if (deg <= n[4])
                        return Math.Abs(Len(dx, dy) - n[2]) - Pen;
                    float best = 99;
                    foreach (var e in new[] { n[3], n[4] })
                        best = Math.Min(
                            best,
                            Len(
                                dx - n[2] * (float)Math.Cos(e * Math.PI / 180),
                                dy - n[2] * (float)Math.Sin(e * Math.PI / 180)));
                    return best - Pen;
                }
            }

            throw new FormatException(kind);
        }
    }
}
