// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Text;

namespace Mono2018
{
    static class Bundles
    {
        internal static string MadeWith(byte[] b)
        {
            int at = 0;
            if (b == null || Word(b, ref at) != "UnityFS")
                return null;
            at += 4;
            Word(b, ref at);
            return Word(b, ref at);
        }

        static string Word(byte[] b, ref int at)
        {
            int end = at;
            while (end < b.Length && end < at + 40 && b[end] != 0)
                end++;
            if (end >= b.Length || b[end] != 0)
                return null;
            var s = Encoding.ASCII.GetString(b, at, end - at);
            at = end + 1;
            return s;
        }

        internal static bool TooNew(string version)
        {
            int year;
            var parts = (version ?? "").Split('.');
            return parts.Length > 1 && int.TryParse(parts[0], out year) && year >= 2018;
        }
    }
}
