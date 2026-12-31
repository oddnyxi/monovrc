// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    public static class Text
    {
        const string Hex = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";

        public static string AvatarId(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match(s ?? "", "avtr_" + Hex);
            return m.Success ? m.Value : null;
        }

        public static string Room(string s)
        {
            s = Uri.UnescapeDataString((s ?? "").Trim());
            var m = System.Text.RegularExpressions.Regex.Match(
                s,
                "(wrld_" + Hex
                + ")(?::|&instanceId=|.*?[?&]instanceId=)([A-Za-z0-9]+(?:~[A-Za-z]+(?:\\([A-Za-z0-9_-]*\\))?)*)");
            return m.Success ? m.Groups[1].Value + ":" + m.Groups[2].Value : null;
        }

        public static string Access(string room)
        {
            room = room ?? "";
            return room.Contains("~private(")
                ? room.Contains("~canRequestInvite")
                ? "invite+"
                : "invite only"
                : room.Contains("~hidden(")
                ? "friends of guests"
                : room.Contains("~friends(")
                ? "friends only"
                : "public";
        }

        public static string OneLine(string s, int max = 40)
        {
            var b = new System.Text.StringBuilder();
            foreach (var c in s ?? "")
                b.Append(char.IsControl(c) ? ' ' : c == '<' ? '\u2039' : c == '>' ? '\u203a' : c);
            var r = b.ToString().Trim();
            return r.Length > max ? r.Substring(0, max - 1) + "\u2026" : r;
        }
    }
}
