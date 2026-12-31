// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MonoVRC
{
    public static class Terminal
    {
        delegate bool Handler(uint what);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AllocConsole();

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool FreeConsole();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetConsoleTitleW(string s);

        [DllImport("kernel32.dll")]
        static extern bool SetConsoleCtrlHandler(Handler h, bool add);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr like);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        [DllImport("kernel32.dll")]
        static extern bool GetConsoleMode(IntPtr h, out uint mode);

        [DllImport("kernel32.dll")]
        static extern bool SetConsoleMode(IntPtr h, uint mode);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WriteConsoleW(IntPtr h, string s, int n, out int done, IntPtr none);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr w, int how);

        [DllImport("user32.dll")]
        static extern IntPtr GetSystemMenu(IntPtr w, bool reset);

        [DllImport("user32.dll")]
        static extern bool DeleteMenu(IntPtr menu, uint item, uint how);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr w);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr w, out uint process);

        [DllImport("kernel32.dll")]
        static extern uint GetCurrentProcessId();

        static readonly object gate = new object();
        static readonly Handler handler = Asked;
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static string log, title, head, colours;
        static bool want, started;
        static volatile bool open;

        public static volatile string Trouble;

        public static bool Open
        {
            get { return open; }
        }

        public static void Show(bool yes, string logFile, string name, string top)
        {
            lock (gate)
            {
                log = logFile;
                title = name;
                head = top;
                want = yes;
                if (!started)
                    new Thread(Work) { IsBackground = true, Name = "MONO console" }.Start();
                started = true;
            }

            wake.Set();
        }

        public static void Show(bool yes)
        {
            lock (gate)
                want = yes;
            wake.Set();
        }

        public static void Colour(string codes)
        {
            lock (gate)
                colours = codes;
            wake.Set();
        }

        static void Work()
        {
            var screen = IntPtr.Zero;
            FileStream from = null;
            Prints prints = null;
            Decoder letters = null;
            var rest = new StringBuilder();
            var raw = new byte[32768];
            string painted = null;
            bool topped = false;
            ShowWindow(GetConsoleWindow(), 0);
            FreeConsole();
            while (true)
            {
                try
                {
                    string now;
                    bool yes;
                    lock (gate)
                    {
                        yes = want;
                        now = colours;
                    }

                    if (screen != IntPtr.Zero && (!yes || !open))
                    {
                        open = false;
                        CloseHandle(screen);
                        screen = IntPtr.Zero;
                        FreeConsole();
                        if (from != null)
                            from.Dispose();
                        from = null;
                    }
                    else if (yes && screen == IntPtr.Zero)
                    {
                        screen = Make();
                        open = true;
                        painted = null;
                        prints = new Prints();
                        letters = Encoding.UTF8.GetDecoder();
                        rest.Length = 0;
                        Write(screen, now ?? "");
                        topped = false;
                        painted = now;
                    }

                    if (screen != IntPtr.Zero)
                    {
                        if (now != painted)
                            Write(screen, painted = now);
                        if (from == null && File.Exists(log))
                            from = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        int n;
                        while (from != null && open && (n = from.Read(raw, 0, raw.Length)) > 0)
                            Lines(screen, prints, letters, rest, raw, n);
                        if (!topped)
                            Write(screen, head);
                        topped = true;
                    }
                }
                catch (Exception e)
                {
                    Trouble = e.Message;
                    open = false;
                    lock (gate)
                        want = false;
                    if (screen == IntPtr.Zero)
                        FreeConsole();
                }

                wake.WaitOne(open ? 120 : -1);
            }
        }

        static void Lines(IntPtr screen, Prints prints, Decoder letters, StringBuilder rest, byte[] raw, int n)
        {
            var c = new char[letters.GetCharCount(raw, 0, n)];
            letters.GetChars(raw, 0, n, c, 0);
            rest.Append(c);
            var all = rest.ToString();
            int end = all.LastIndexOf('\n');
            if (end < 0)
                return;
            rest.Length = 0;
            rest.Append(all, end + 1, all.Length - end - 1);
            var b = new StringBuilder();
            foreach (var l in all.Substring(0, end).Split('\n'))
            {
                var s = prints.Say(l.TrimEnd('\r'));
                if (s != null)
                    b.Append(s).Append("\r\n");
            }

            Write(screen, b.ToString());
        }

        static IntPtr Make()
        {
            uint who;
            var front = GetForegroundWindow();
            GetWindowThreadProcessId(front, out who);
            if (!AllocConsole())
                throw new IOException("Windows gave no console, error " + Marshal.GetLastWin32Error());
            SetConsoleCtrlHandler(handler, false);
            SetConsoleCtrlHandler(handler, true);
            SetConsoleTitleW(title);
            DeleteMenu(GetSystemMenu(GetConsoleWindow(), false), 0xF060, 0);
            var h = CreateFileW("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            uint mode;
            if (h == new IntPtr(-1))
                throw new IOException("the console can't be written to, error " + Marshal.GetLastWin32Error());
            if (!GetConsoleMode(h, out mode) || !SetConsoleMode(h, mode | 1 | 2 | 4))
            {
                CloseHandle(h);
                throw new IOException("this console has no colours");
            }

            if (who == GetCurrentProcessId())
            {
                Thread.Sleep(400);
                SetForegroundWindow(front);
            }

            return h;
        }

        static void Write(IntPtr h, string s)
        {
            const int most = 8000;
            for (int at = 0; at < s.Length && open;)
            {
                int done, n = Math.Min(most, s.Length - at);
                if (at + n < s.Length && char.IsHighSurrogate(s[at + n - 1]))
                    n--;
                if (!WriteConsoleW(h, s.Substring(at, n), n, out done, IntPtr.Zero) || done <= 0)
                {
                    open = false;
                    return;
                }

                at += done;
            }
        }

        static bool Asked(uint what)
        {
            const uint close = 2;
            return what < close;
        }
    }
}
