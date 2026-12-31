// SPDX-License-Identifier: GPL-3.0-only
namespace MelonLoader
{
    static class MelonLogger
    {
        internal static void Msg(string s)
        {
            MonoBots.Line.Say("log", s);
        }

        internal static void Error(string s)
        {
            MonoBots.Line.Say("log", s);
        }
    }
}

namespace MonoVRC
{
    static class Text
    {
        internal static string OneLine(string s, int most = 80)
        {
            var b = new System.Text.StringBuilder();
            foreach (var c in s ?? "")
                if (b.Length < most)
                    b.Append(char.IsControl(c) || c == '|' ? ' ' : c);
            return b.ToString();
        }
    }
}
