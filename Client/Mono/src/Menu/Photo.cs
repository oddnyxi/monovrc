// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    public static class Photo
    {
        public static byte[] Fit(byte[] from, int fw, int fh, int w, int h, float zoom, float x, float y, float blur,
            float radius)
        {
            float scale = Math.Max((float)w / fw, (float)h / fh) * Math.Max(1, zoom);
            float vw = w / scale, vh = h / scale;
            var a = new Side(fw, w, (fw - vw) * Limit(x), 1 / scale);
            var b = new Side(fh, h, (fh - vh) * Limit(y), 1 / scale);
            var p = Cut(from, fw, w, h, a, b);
            if (blur >= .5f)
                Soften(p, w, h, blur);
            Round(p, w, h, radius);
            return p;
        }

        static float Limit(float v)
        {
            return v < 0 ? 0 : v > 1 ? 1 : v;
        }

        sealed class Side
        {
            internal readonly int Most;
            internal readonly int[] First, Count;
            internal readonly float[] Part;

            internal Side(int have, int want, float start, float step)
            {
                float reach = Math.Max(1, step);
                Most = (int)Math.Ceiling(reach * 2) + 2;
                First = new int[want];
                Count = new int[want];
                Part = new float[want * Most];
                for (int i = 0; i < want; i++)
                {
                    float middle = start + (i + .5f) * step - .5f;
                    int l = Math.Max(0, (int)Math.Ceiling(middle - reach)),
                        r = Math.Min(have - 1, (int)Math.Floor(middle + reach));
                    if (r < l)
                        l = r = Math.Min(have - 1, Math.Max(0, (int)Math.Round(middle)));
                    r = Math.Min(r, l + Most - 1);
                    float sum = 0;
                    for (int j = l; j <= r; j++)
                        sum += Part[i * Most + j - l] = Math.Max(1e-5f, 1 - Math.Abs(j - middle) / reach);
                    for (int j = l; j <= r; j++)
                        Part[i * Most + j - l] /= sum;
                    First[i] = l;
                    Count[i] = r - l + 1;
                }
            }
        }

        static byte[] Cut(byte[] from, int fw, int w, int h, Side a, Side b)
        {
            int low = b.First[0], high = b.First[h - 1] + b.Count[h - 1];
            var mid = new float[(high - low) * w * 4];
            for (int y = low; y < high; y++)
                for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, l = 0, s = 0;
                    int n = a.Count[x], k = (y * fw + a.First[x]) * 4, q = x * a.Most;
                    for (int j = 0; j < n; j++, k += 4)
                    {
                        float part = a.Part[q + j], solid = part * from[k + 3];
                        s += solid;
                        solid /= 255;
                        r += solid * from[k];
                        g += solid * from[k + 1];
                        l += solid * from[k + 2];
                    }

                    int i = ((y - low) * w + x) * 4;
                    mid[i] = r;
                    mid[i + 1] = g;
                    mid[i + 2] = l;
                    mid[i + 3] = s;
                }

            var to = new byte[w * h * 4];
            var row = new float[w * 4];
            for (int y = 0; y < h; y++)
            {
                Array.Clear(row, 0, row.Length);
                for (int j = 0; j < b.Count[y]; j++)
                {
                    float part = b.Part[y * b.Most + j];
                    int k = (b.First[y] + j - low) * w * 4;
                    for (int i = 0; i < row.Length; i++)
                        row[i] += part * mid[k + i];
                }

                int o = y * w * 4;
                for (int i = 0; i < row.Length; i += 4)
                {
                    float s = row[i + 3], back = s <= 0 ? 0 : 255 / s;
                    to[o + i] = Whole(row[i] * back);
                    to[o + i + 1] = Whole(row[i + 1] * back);
                    to[o + i + 2] = Whole(row[i + 2] * back);
                    to[o + i + 3] = Whole(s);
                }
            }

            return to;
        }

        static byte Whole(float v)
        {
            return (byte)(v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + .5f));
        }

        static void Soften(byte[] p, int w, int h, float blur)
        {
            for (int i = 0; i < p.Length; i += 4)
            {
                int a = p[i + 3];
                if (a == 255)
                    continue;
                p[i] = (byte)(p[i] * a / 255);
                p[i + 1] = (byte)(p[i + 1] * a / 255);
                p[i + 2] = (byte)(p[i + 2] * a / 255);
            }

            int r = Math.Max(1, (int)Math.Round(Math.Sqrt(blur * blur * 4 + 1) / 2));
            var line = new int[Math.Max(w, h) * 4];
            for (int n = 0; n < 3; n++)
            {
                for (int y = 0; y < h; y++)
                    Average(p, y * w * 4, 4, w, r, line);
                for (int x = 0; x < w; x++)
                    Average(p, x * 4, w * 4, h, r, line);
            }

            for (int i = 0; i < p.Length; i += 4)
            {
                int a = p[i + 3];
                if (a == 255 || a == 0)
                    continue;
                p[i] = (byte)Math.Min(255, p[i] * 255 / a);
                p[i + 1] = (byte)Math.Min(255, p[i + 1] * 255 / a);
                p[i + 2] = (byte)Math.Min(255, p[i + 2] * 255 / a);
            }
        }

        static void Average(byte[] p, int at, int step, int n, int r, int[] line)
        {
            for (int i = 0, k = at; i < n; i++, k += step)
            {
                line[i * 4] = p[k];
                line[i * 4 + 1] = p[k + 1];
                line[i * 4 + 2] = p[k + 2];
                line[i * 4 + 3] = p[k + 3];
            }

            int wide = 2 * r + 1, end = (n - 1) * 4;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int j = -r; j <= r; j++)
                    sum += line[Math.Max(0, Math.Min(end, j * 4)) + c];
                for (int i = 0, k = at + c; i < n; i++, k += step)
                {
                    p[k] = (byte)((sum + r) / wide);
                    sum += line[Math.Min(end, (i + r + 1) * 4) + c] - line[Math.Max(0, (i - r) * 4) + c];
                }
            }
        }

        static void Round(byte[] p, int w, int h, float radius)
        {
            int n = (int)Math.Ceiling(radius);
            if (n <= 0)
                return;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = radius - x - .5f, dy = radius - y - .5f;
                    float a = Limit(radius + .5f - (float)Math.Sqrt(dx * dx + dy * dy));
                    if (a >= 1 || dx <= 0 || dy <= 0)
                        continue;
                    foreach (int i in new[]
                    {
                        y * w + x, y * w + w - 1 - x, (h - 1 - y) * w + x, (h - 1 - y) * w + w - 1 - x
                    })
                        p[i * 4 + 3] = (byte)(p[i * 4 + 3] * a + .5f);
                }
        }
    }
}
