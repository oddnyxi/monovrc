// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    public static class Paint
    {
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

        public static float[] Tint(float g, float b, bool text)
        {
            float v = Math.Max(g, b);
            if (v >= .75f)
                return Hex(Spec.Accent);
            if (text || v >= .5f)
                return Hex(Spec.Low);
            var c = Hex(Spec.Edge);
            float k = Math.Min(1, v / .3f);
            return new[] { c[0] * k, c[1] * k, c[2] * k };
        }

        public static bool Pixels(byte[] p)
        {
            int teal = 0, solid = 0;
            for (int i = 0; i < p.Length; i += 4)
                if (p[i + 3] > 8)
                {
                    solid++;
                    if (Teal(p[i] / 255f, p[i + 1] / 255f, p[i + 2] / 255f))
                        teal++;
                }

            if (solid == 0 || teal * 20 < solid)
                return false;
            float[] low = Hex(Spec.Card), high = Hex(Spec.Accent);
            for (int i = 0; i < p.Length; i += 4)
            {
                float r = p[i] / 255f, g = p[i + 1] / 255f, b = p[i + 2] / 255f;
                if (!Teal(r, g, b))
                    continue;
                float k = Clamp((Math.Max(g, b) - .35f) / .4f);
                for (int c = 0; c < 3; c++)
                    p[i + c] = (byte)(255 * (low[c] + (high[c] - low[c]) * k) + .5f);
            }

            return true;
        }

        public static byte[] Rise(int n)
        {
            var p = Rounded(n, n / 2f, 0);
            for (int y = 0; y < n; y++)
            {
                float up = (y + .5f) / n, a = .1f + .9f * (1 - up) * (1 - up);
                for (int x = 0; x < n; x++)
                    p[(y * n + x) * 4 + 3] = (byte)(p[(y * n + x) * 4 + 3] * a + .5f);
            }

            return p;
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

        public static byte[] Hanging(int n, float radius)
        {
            var p = Rounded(n, radius, 0);
            int m = n / 2;
            for (int y = m + 1; y < n; y++)
                Array.Copy(p, m * n * 4, p, y * n * 4, n * 4);
            return p;
        }

        public static byte[] Panel(int n, float radius, float line, string top, string bottom, string edge)
        {
            var p = Rounded(n, radius, 0);
            float[] t = Hex(top), b = Hex(bottom), e = Hex(edge);
            float from = radius + 2, to = n - radius - 2;
            for (int y = 0; y < n; y++)
            {
                float k = Clamp((y + .5f - from) / (to - from));
                for (int x = 0; x < n; x++)
                {
                    float w = line <= 0 ? 0 : Clamp(.5f + Outside(x + .5f, y + .5f, n, radius) + line);
                    int i = (y * n + x) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        float v = b[c] + (t[c] - b[c]) * k;
                        p[i + c] = (byte)(255 * (v + (e[c] - v) * w) + .5f);
                    }
                }
            }

            return p;
        }

        public static byte[] Backdrop(int n, bool ornament)
        {
            float u = n / Spec.Size;
            var p = Panel(n, Spec.Round * u, 4 * u, Spec.Back, Spec.Back, Spec.Edge);
            var curls = ornament ? Curls(n) : new float[n * n];
            float[] red = Hex(Spec.Accent), curl = Hex(Spec.Curl);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = (y * n + x) * 4;
                    if (Outside(x + .5f, y + .5f, n, Spec.Round * u) > -4 * u)
                        continue;
                    float px = x / u, py = Spec.Size - y / u;
                    float a = .1f * Lines(px, py, u) * Clamp(1 - px / 760);
                    float c = curls[y * n + x];
                    for (int k = 0; k < 3; k++)
                    {
                        float v = p[i + k] / 255f;
                        v += (red[k] - v) * a;
                        v += (curl[k] - v) * c;
                        p[i + k] = (byte)(255 * v + .5f);
                    }
                }

            return p;
        }

        public static byte[] Pill(int w, int h)
        {
            var p = new byte[w * h * 4];
            float r = h / 2f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = Math.Max(0, Math.Abs(x + .5f - w / 2f) - w / 2f + r), dy = y + .5f - r;
                    int i = (y * w + x) * 4;
                    p[i] = p[i + 1] = p[i + 2] = 255;
                    p[i + 3] = (byte)(255 * Clamp(r + .5f - (float)Math.Sqrt(dx * dx + dy * dy)) + .5f);
                }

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

        public static bool Yellow(float r, float g, float b)
        {
            return r > .6f && g > .6f && b < .35f;
        }

        public static float[] Slab(float g, float b)
        {
            var c = Hex(Spec.Edge);
            float k = Math.Min(1, Math.Max(g, b) / .45f);
            return new[] { c[0] * k, c[1] * k, c[2] * k };
        }

        static float Lines(float x, float y, float u)
        {
            return Math.Max(Fan(x, y, -260, 1250, 2.2f, u), Fan(x, y, 420, -900, 1.5f, u));
        }

        static float Fan(float x, float y, float ox, float oy, float degrees, float u)
        {
            float dx = x - ox, dy = y - oy, far = (float)Math.Sqrt(dx * dx + dy * dy);
            double turn = Math.Atan2(dy, dx) * 180 / Math.PI / degrees;
            double off = Math.Abs(turn - Math.Round(turn)) * degrees * Math.PI / 180 * far;
            return Clamp(1.3f - (float)off * u);
        }

        static float[] Curls(int n)
        {
            var a = new float[n * n];
            float u = n / Spec.Size;
            var curls = new[]
            {
                new[] { 318f, 34, 62, 200, 1.35f, 15 }, new[] { 404f, 62, 40, 340, -1.3f, 11 },
                new[] { 642f, 58, 50, 200, 1.3f, 13 }, new[] { 742f, 40, 66, 340, -1.4f, 16 },
                new[] { 838f, 86, 34, 200, 1.25f, 10 }, new[] { 232f, 22, 38, 340, -1.2f, 10 }
            };
            foreach (var c in curls)
                for (float t = 0; t < 1; t += .0025f)
                {
                    double at = (c[3] + c[4] * 360 * t) * Math.PI / 180;
                    float r = c[2] * (1 - .86f * t);
                    Dot(a, n, (c[0] + r * (float)Math.Cos(at)) * u, (c[1] + r * (float)Math.Sin(at)) * u,
                        c[5] * (1 - .7f * t) / 2 * u);
                }

            for (float x = 150; x < 900; x += 1.5f)
                Dot(a, n, x * u, (10 + 9 * (float)Math.Sin(x / 47)) * u, (9 - Math.Abs(x - 525) / 60) / 2 * u);
            return a;
        }

        static void Dot(float[] a, int n, float x, float y, float r)
        {
            y = n - y;
            for (int j = Math.Max(0, (int)(y - r - 1)); j < Math.Min(n, y + r + 2); j++)
                for (int i = Math.Max(0, (int)(x - r - 1)); i < Math.Min(n, x + r + 2); i++)
                {
                    float dx = i + .5f - x, dy = j + .5f - y;
                    float v = Clamp(r + .5f - (float)Math.Sqrt(dx * dx + dy * dy));
                    if (v > a[j * n + i])
                        a[j * n + i] = v;
                }
        }

        static float Clamp(float v)
        {
            return v < 0 ? 0 : v > 1 ? 1 : v;
        }

        static float Outside(float x, float y, int n, float r)
        {
            float qx = Math.Abs(x - n / 2f) - n / 2f + r, qy = Math.Abs(y - n / 2f) - n / 2f + r;
            float ax = Math.Max(0, qx), ay = Math.Max(0, qy);
            return (float)Math.Sqrt(ax * ax + ay * ay) + Math.Min(0, Math.Max(qx, qy)) - r;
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
                case "Friend":
                    return "ffe04d";
                case "Admin":
                case "Staff":
                    return Spec.Accent;
                case "Bot":
                    return "00ffec";
                default:
                    return "cccccc";
            }
        }

        public static string C(string hex, string s)
        {
            return "<color=#" + hex + ">" + s + "</color>";
        }

        public static string Net(int ping, int fps)
        {
            if (ping <= 0 && fps <= 0)
                return C("00cc00", "Online");
            return "[P]: " + C(ping > 150 ? "ff3b3b" : ping >= 75 ? "ff7000" : "59d365", ping > 0 ? ping.ToString() : "-")
                + " | [F]: " + C(fps < 30 ? "ff3b3b" : fps <= 80 ? "ff7000" : "59d365", fps > 0 ? fps.ToString() : "-");
        }

        public static string Platform(string name)
        {
            return name == "" ? "" : C(name == "VR" ? "8855ff" : name == "Quest" ? "59e37f" : "aaaaaa", name);
        }

        public static string Entry(
            int n, string name, string rank, bool master, bool friend, bool mobile, bool vr, int fps, int ping)
        {
            return C(Spec.Accent, "[" + n + "]") + " " + C(Rank(rank), name) + (friend ? C("ffe04d", " [F]") : "")
                + (master ? C("f2d600", " [M]") : "")
                + (mobile ? C("59e37f", " [Quest]") : vr ? C("8a5cff", " [VR]") : C("a6a6a6", " [Desktop]"))
                + (ping <= 0 ? "" : "  " + C(Spec.Accent, "[P]: ")
                    + C(ping > 150 ? "ff5555" : ping > 75 ? "ffd34d" : "59e37f", ping.ToString()))
                + (fps <= 0 ? "" : " " + C(Spec.Accent, "[F]: ")
                    + C(fps > 60 ? "59e37f" : fps > 25 ? "ffd34d" : "ff5555", fps.ToString()));
        }

        public static string Log(string time, string kind, string text, int wide)
        {
            string label = kind == "Join" ? "OnPlayerJoined" : kind == "Leave" ? "OnPlayerLeft"
                : kind == "Avatar" ? "OnAvatarIsReady" : kind == "Chat" ? "Chat" : "Info";
            string before = kind == "World" ? "Joined " : "";
            string after = kind == "Join" ? " joined the room." : kind == "Leave" ? " left the room." : "";
            int most = Math.Max(8, wide - time.Length - label.Length - before.Length - after.Length - 6);
            if (text.Length > most)
                text = text.Substring(0, most - 3) + "...";
            string body;
            int cut;
            if (kind == "Join" || kind == "Leave" || kind == "World")
                body = C(Spec.Accent, text);
            else if (kind == "Avatar" && (cut = text.IndexOf(Wears, StringComparison.Ordinal)) > 0)
                body = C(Spec.Accent, text.Substring(0, cut)) + Wears
                    + C(Spec.Accent, text.Substring(cut + Wears.Length));
            else if (kind == "Chat" && (cut = text.IndexOf(": ", StringComparison.Ordinal)) > 0)
                body = C(Spec.Accent, text.Substring(0, cut)) + text.Substring(cut);
            else
                body = text;
            return C(Spec.Dim, "[" + time + "]") + " " + C(Kind(kind), "[" + label + "]") + "  " + before + body + after;
        }

        public const string Wears = " changed avatar to ";

        public static string Kind(string kind)
        {
            switch (kind)
            {
                case "Join":
                    return Spec.Accent;
                case "Leave":
                    return Spec.Worn;
                case "Avatar":
                    return "00ff62";
                case "Chat":
                    return "ffd34d";
                default:
                    return "b4b4c0";
            }
        }
    }
}
