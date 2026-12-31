// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MonoVRC
{
    static class Song
    {
        internal static volatile string Now = "";
        static volatile bool busy;
        static float next;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string title);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr window, StringBuilder to, int most);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [DllImport("kernel32.dll")]
        static extern IntPtr OpenProcess(uint access, bool inherit, uint id);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, uint how, StringBuilder to, ref uint size);

        internal static void Tick(float time)
        {
            if (busy || time < next)
                return;
            next = time + 3;
            busy = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Now = Text.OneLine(Find(), 90);
                }
                catch (Exception)
                {
                    Now = "";
                }
                finally
                {
                    busy = false;
                }
            });
        }

        static string Find()
        {
            foreach (var kind in new[] { "Chrome_WidgetWin_1", "Chrome_WidgetWin_0" })
            {
                var w = IntPtr.Zero;
                for (int i = 0; i < 500 && (w = FindWindowEx(IntPtr.Zero, w, kind, null)) != IntPtr.Zero; i++)
                {
                    if (!Spotify(w))
                        continue;
                    var t = new StringBuilder(256);
                    GetWindowText(w, t, t.Capacity);
                    if (t.ToString().Contains(" - "))
                        return t.ToString();
                }
            }

            return "";
        }

        static bool Spotify(IntPtr window)
        {
            uint id;
            GetWindowThreadProcessId(window, out id);
            var p = OpenProcess(0x1000, false, id);
            if (p == IntPtr.Zero)
                return false;
            try
            {
                var s = new StringBuilder(1024);
                uint n = 1024;
                return QueryFullProcessImageName(p, 0, s, ref n)
                    && s.ToString().EndsWith("\\Spotify.exe", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                CloseHandle(p);
            }
        }
    }
}
