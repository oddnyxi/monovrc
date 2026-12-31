// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MonoVRC
{
    public static class Palette
    {
        public const string UsualMain = "ff0047", UsualSecond = "1a1a35";
        public static string Main = UsualMain, Second = UsualSecond;

        sealed class Shade
        {
            internal string Usual;
            internal Func<string> Get;
            internal Action<string> Set;
            internal Func<float[], float[], float[]> Mix;
            internal bool Red, Blue;
        }

        static float[] Dark(float[] c, float k, float most = 1)
        {
            float top = Math.Max(c[0], Math.Max(c[1], c[2])) * k;
            if (top > most)
                k *= most / top;
            return new[] { c[0] * k, c[1] * k, c[2] * k };
        }

        static float[] Pale(float[] c, float k)
        {
            return new[] { c[0] + (1 - c[0]) * k, c[1] + (1 - c[1]) * k, c[2] + (1 - c[2]) * k };
        }

        static Shade M(string usual, Func<string> get, Action<string> set, Func<float[], float[]> mix)
        {
            return new Shade { Usual = usual, Get = get, Set = set, Mix = (a, b) => mix(a), Red = true };
        }

        static Shade S(string usual, Func<string> get, Action<string> set, float k, float most)
        {
            return new Shade { Usual = usual, Get = get, Set = set, Mix = (a, b) => Dark(b, k, most), Blue = true };
        }

        static readonly Shade[] shades =
        {
            M(UsualMain, () => Spec.Accent, v => Spec.Accent = v, c => c),
            M("950a2f", () => Spec.Low, v => Spec.Low = v, c => Dark(c, .58f)),
            M("7e0021", () => Spec.Lit, v => Spec.Lit = v, c => Dark(c, .49f)),
            M("4a0a1e", () => Spec.Over, v => Spec.Over = v, c => Dark(c, .29f)),
            M("c4003a", () => Spec.Strong, v => Spec.Strong = v, c => Dark(c, .77f)),
            M("e0003e", () => Spec.Icon, v => Spec.Icon = v, c => Dark(c, .88f)),
            M("b0123c", () => Spec.Worn, v => Spec.Worn = v, c => Dark(c, .69f)),
            M("ff6b91", () => Spec.Pale, v => Spec.Pale = v, c => Pale(c, .42f)),
            M("ff7a9c", () => Spec.Soft, v => Spec.Soft = v, c => Pale(c, .48f)),
            M("ff1450", () => Spec.HudRed, v => Spec.HudRed = v, c => Pale(c, .06f)),
            S(UsualSecond, () => Spec.Edge, v => Spec.Edge = v, 1, 1),
            S("181831", () => Spec.Curl, v => Spec.Curl = v, .92f, .35f),
            S("111125", () => Spec.Top, v => Spec.Top = v, .7f, .24f),
            S("0e0e20", () => Spec.Card, v => Spec.Card = v, .6f, .22f),
            S("070714", () => Spec.Back, v => Spec.Back = v, .38f, .16f),
            S("030309", () => Spec.Deep, v => Spec.Deep = v, .17f, .08f),
            S("101021", () => Spec.PillTop, v => Spec.PillTop = v, .62f, .23f),
            S("050509", () => Spec.PillLow, v => Spec.PillLow = v, .17f, .09f),
            new Shade
            {
                Usual = "4a1030", Get = () => Spec.Rim, Set = v => Spec.Rim = v, Red = true, Blue = true,
                Mix = (a, b) => new[]
                {
                    Math.Min(1, .25f * a[0] + .5f * b[0]), Math.Min(1, .25f * a[1] + .5f * b[1]),
                    Math.Min(1, .25f * a[2] + .5f * b[2])
                }
            }
        };

        static readonly string[] kept =
        {
            "ffffff", "000000", Spec.Dim, Spec.Said, Spec.Bright, "33334a", "6c6c7c", "9a9aa8", "0d0d0f", "8143e6", "ff7b42",
            "2bcf5c", "1778ff", "ffe04d", "00ffec", "cccccc", "00cc00", "ff3b3b", "ff7000", "59d365", "8855ff", "59e37f",
            "aaaaaa", "f2d600", "8a5cff", "a6a6a6", "ff5555", "ffd34d", "00ff62", "b4b4c0", "55cc55", "00ff6e", "ff8000",
            "d900ff"
        };

        public static bool Valid(string h)
        {
            int v;
            return h != null && h.Length == 6
                && int.TryParse(h, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out v);
        }

        public static string Hex(int r, int g, int b)
        {
            return (Whole(r) << 16 | Whole(g) << 8 | Whole(b)).ToString("x6");
        }

        static int Whole(int v)
        {
            return Math.Max(0, Math.Min(255, v));
        }

        static string Hex(float[] c)
        {
            return Hex((int)(c[0] * 255 + .5f), (int)(c[1] * 255 + .5f), (int)(c[2] * 255 + .5f));
        }

        static double Light(float[] c)
        {
            double l = 0;
            for (int i = 0; i < 3; i++)
                l += new[] { .2126, .7152, .0722 }[i]
                    * (c[i] <= .03928f ? c[i] / 12.92 : Math.Pow((c[i] + .055) / 1.055, 2.4));
            return l;
        }

        static float[] Seen(float[] c, float[] panel, double least = 2.1)
        {
            double need = least * (Light(panel) + .05) - .05;
            if (Math.Max(c[0], Math.Max(c[1], c[2])) < .1f)
                c = Pale(c, .1f);
            while (Light(c) < need)
            {
                float top = Math.Max(c[0], Math.Max(c[1], c[2]));
                c = top < .999f ? Dark(c, Math.Min(1.03f, 1 / top)) : Pale(c, .03f);
            }

            return c;
        }

        static string[] Mixed(string main, string second)
        {
            bool red = main != UsualMain, blue = second != UsualSecond;
            float[] b = Paint.Hex(second), a = Seen(Paint.Hex(main), Dark(b, .7f, .24f));
            var used = new HashSet<string>(kept);
            var r = new string[shades.Length];
            for (int i = 0; i < r.Length; i++)
            {
                var s = shades[i];
                var h = s.Red && red || s.Blue && blue ? Hex(s.Mix(a, b)) : s.Usual;
                for (int step = 1; !used.Add(h); step++)
                {
                    var c = Paint.Hex(h);
                    int v = (int)(c[2] * 255 + .5f), w = (int)(c[1] * 255 + .5f);
                    h = v < 255 ? Hex((int)(c[0] * 255 + .5f), w, v + 1)
                        : w < 255 ? Hex((int)(c[0] * 255 + .5f), w + 1, 255 - step) : Hex(254, 254, 255 - step);
                }

                r[i] = h;
            }

            return r;
        }

        public static string Glow = Lit(UsualSecond);

        static string Lit(string second)
        {
            var b = Paint.Hex(second);
            return Hex(Seen(b, Dark(b, .7f, .24f), 3.2));
        }

        public static Dictionary<string, string> Choose(string main, string second)
        {
            Main = Valid(main) ? main.ToLowerInvariant() : UsualMain;
            Second = Valid(second) ? second.ToLowerInvariant() : UsualSecond;
            Glow = Lit(Second);
            var to = Mixed(Main, Second);
            var r = new Dictionary<string, string>();
            for (int i = 0; i < to.Length; i++)
            {
                r[shades[i].Get()] = to[i];
                shades[i].Set(to[i]);
            }

            return r;
        }

        public static string[] Look(string main, string second)
        {
            var a = Mixed(main, second);
            return new[] { "ff0047", "950a2f", UsualSecond, "0e0e20" }
                .Select(u => a[Array.FindIndex(shades, s => s.Usual == u)]).ToArray();
        }

        public static bool Usual
        {
            get { return Main == UsualMain && Second == UsualSecond; }
        }

        public static byte[] Frame(byte[] from)
        {
            if (Usual)
                return from;
            var p = (byte[])from.Clone();
            float[] high = Paint.Hex(Spec.HudRed), low = Paint.Hex(Spec.PillLow);
            for (int i = 0; i < p.Length; i += 4)
            {
                float k = Math.Max(0, Math.Min(1, (p[i] - 7) / 248f));
                for (int c = 0; c < 3; c++)
                    p[i + c] = (byte)(255 * (low[c] + (high[c] - low[c]) * k) + .5f);
            }

            return p;
        }

        public static byte[] Sign(byte[] from)
        {
            if (Main == UsualMain)
                return from;
            var p = (byte[])from.Clone();
            float h, s, v, to, much, bright;
            var main = Paint.Hex(Spec.Accent);
            Split(main[0], main[1], main[2], out to, out much, out bright);
            for (int i = 0; i < p.Length; i += 4)
            {
                if (p[i + 3] == 0)
                    continue;
                Split(p[i] / 255f, p[i + 1] / 255f, p[i + 2] / 255f, out h, out s, out v);
                float off = ((h - 343) % 360 + 540) % 360 - 180;
                Join(to + off * .45f, s * much, v * (.4f + .6f * bright), p, i);
            }

            return p;
        }

        static void Split(float r, float g, float b, out float hue, out float much, out float bright)
        {
            float max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
            bright = max;
            much = max <= 0 ? 0 : d / max;
            hue = d <= 0 ? 0 : max == r ? 60 * (g - b) / d : max == g ? 120 + 60 * (b - r) / d : 240 + 60 * (r - g) / d;
        }

        static void Join(float hue, float much, float bright, byte[] p, int i)
        {
            hue = (hue % 360 + 360) % 360 / 60;
            for (int c = 0; c < 3; c++)
            {
                float k = (new[] { 5f, 3, 1 }[c] + hue) % 6;
                float v = bright - bright * much * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k)));
                p[i + c] = (byte)(255 * Math.Max(0, Math.Min(1, v)) + .5f);
            }
        }
    }
}
