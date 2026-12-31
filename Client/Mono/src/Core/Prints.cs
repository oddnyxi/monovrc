// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MonoVRC
{
    public sealed class Prints
    {
        const int Main = 5, Pale = 13, Plain = 7, Dim = 8, Line = 4, Bad = 1, Odd = 3, First = 17, Steps = 8;
        const string Esc = "\x1b";

        static readonly Regex time = new Regex(@"^\[(\d\d:\d\d:\d\d)\.\d+\] ?", RegexOptions.CultureInvariant);
        static readonly Regex tag = new Regex(@"^\[([^\[\]]{1,40})\] ?", RegexOptions.CultureInvariant);
        int last = Plain;
        bool empty = true;

        static string In(int n, string s, bool bold = false)
        {
            return Esc + "[" + (bold ? "1;" : "") + "38;5;" + n + "m" + s + Esc + "[0m";
        }

        public static string Colours()
        {
            var b = new StringBuilder();
            Action<int, string> set = (n, h) => b.Append(Esc + "]4;" + n + ";" + Rgb(h) + Esc + "\\");
            set(Main, Spec.Accent);
            set(Pale, Spec.Pale);
            set(Plain, "c8c8d2");
            set(Dim, Spec.Said);
            set(Line, Palette.Glow);
            set(Bad, "ff5555");
            set(Odd, "ffd34d");
            float[] from = Paint.Hex(Spec.Accent), to = Paint.Hex(Palette.Glow);
            for (int i = 0; i < Steps; i++)
            {
                float k = i / (Steps - 1f);
                Func<int, int> c = n => (int)(255 * (from[n] + (to[n] - from[n]) * k) + .5f);
                set(First + i, Palette.Hex(c(0), c(1), c(2)));
            }

            b.Append(Esc + "]10;" + Rgb("c8c8d2") + Esc + "\\");
            b.Append(Esc + "]11;" + Rgb(Spec.Back) + Esc + "\\");
            b.Append(Esc + "]12;" + Rgb(Spec.Accent) + Esc + "\\");
            return b.ToString();
        }

        static string Rgb(string h)
        {
            return "rgb:" + h.Substring(0, 2) + "/" + h.Substring(2, 2) + "/" + h.Substring(4, 2);
        }

        static readonly string[] name =
        {
            "███╗   ███╗    ██████╗    ███╗   ██╗    ██████╗ ",
            "████╗ ████║   ██╔═══██╗   ████╗  ██║   ██╔═══██╗",
            "██╔████╔██║   ██║   ██║   ██╔██╗ ██║   ██║   ██║",
            "██║╚██╔╝██║   ██║   ██║   ██║╚██╗██║   ██║   ██║",
            "██║ ╚═╝ ██║   ╚██████╔╝   ██║ ╚████║   ╚██████╔╝",
            "╚═╝     ╚═╝    ╚═════╝    ╚═╝  ╚═══╝    ╚═════╝ "
        };

        public static string Head(string version)
        {
            var b = new StringBuilder(Esc + "[?25l\r\n");
            foreach (var row in name)
            {
                b.Append("  ");
                for (int i = 0; i < Steps; i++)
                {
                    int a = row.Length * i / Steps, z = row.Length * (i + 1) / Steps;
                    b.Append(In(First + i, row.Substring(a, z - a)));
                }

                b.Append("\r\n");
            }

            return b.Append("\r\n  " + In(Dim, version) + "\r\n\r\n").ToString();
        }

        public string Say(string raw)
        {
            var s = Clean(raw);
            if (s.Trim() == "")
            {
                bool more = !empty;
                empty = true;
                return more ? "" : null;
            }

            var t = time.Match(s);
            string head = "  ";
            int how = last;
            if (s.EndsWith("Preferences Saved!"))
                return null;
            if (t.Success)
            {
                s = s.Substring(t.Length);
                head += In(Dim, t.Groups[1].Value) + "  ";
                how = Plain;
            }
            else
                head += "          ";

            if (s.Trim() == "")
                return null;
            if (s.Trim('-', '=', ' ') == "")
            {
                last = Plain;
                if (empty)
                    return null;
                empty = true;
                return "";
            }

            empty = false;
            string who = "";
            for (int i = 0; t.Success && i < 2; i++)
            {
                var m = tag.Match(s);
                if (!m.Success)
                    break;
                var w = m.Groups[1].Value;
                if (w == "ERROR" || w == "WARNING")
                {
                    how = w == "ERROR" ? Bad : Odd;
                    who += In(how, w == "ERROR" ? "Error" : "Warning", true) + "  ";
                }
                else
                    who += In(w == "MONO" ? Main : Pale, w, true) + "  ";
                s = s.Substring(m.Length);
            }

            last = how;
            return head + who + In(how, s);
        }

        static string Clean(string s)
        {
            var b = new StringBuilder(s.Length);
            foreach (char c in s)
                if (c == '\t')
                    b.Append("  ");
                else if (!char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)
                    b.Append(c);
            return b.ToString();
        }
    }
}
