// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MonoSwitcher
{
    public static class Game
    {
        public enum How { Mono, Nebula, Plain }

        public static How Will(Version v)
        {
            return v.Edition != null && v.Mono ? How.Mono : v.Edition == null && v.Nebula && v.Mono ? How.Nebula : How.Plain;
        }

        public static string Args(Version v)
        {
            var how = Will(v);
            return ((v.Vr ? "" : "--no-vr ") + (how == How.Mono ? v.Edition.Args : how == How.Plain ? "--no-mods" : "")).Trim();
        }

        public static void Live()
        {
            try { Process.Start(new ProcessStartInfo("steam://rungameid/438100") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { throw new Trouble("Steam isn't installed here."); }
        }

        public static void Start(Version v)
        {
            if (!File.Exists(v.Exe))
                throw new Trouble("There's no VRChat.exe in that folder any more.");
            var how = Will(v);
            if (how == How.Mono && v.Has == null)
                throw new Trouble("MONO isn't in this one yet.");
            try
            {
                if (!File.Exists(v.In("steam_appid.txt")))
                    File.WriteAllText(v.In("steam_appid.txt"), "438100");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
            Environment.SetEnvironmentVariable("__COMPAT_LAYER", null);
            var s = new Startup { Size = Marshal.SizeOf(typeof(Startup)) };
            Started p;
            var line = new StringBuilder("\"" + v.Exe + "\" " + Args(v));
            if (!CreateProcess(v.Exe, line, IntPtr.Zero, IntPtr.Zero, false, how == How.Nebula ? 4u : 0, IntPtr.Zero, v.Dir, ref s, out p))
                throw new Trouble("Windows didn't let the game start.");
            try
            {
                if (how != How.Nebula)
                    return;
                if (!Enter(p, v.In(@"Nebula\Nebula.Loader.dll")))
                {
                    TerminateProcess(p.Process, 1);
                    throw new Trouble("Nebula didn't start, so the game was closed. Nebula.log in the Nebula folder says why; without one, your antivirus may be in the way.");
                }
                ResumeThread(p.Thread);
            }
            finally
            {
                CloseHandle(p.Thread);
                CloseHandle(p.Process);
            }
        }

        static bool Enter(Started p, string dll)
        {
            using (var ready = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.ManualReset, @"Local\NebulaReady" + p.Id))
            {
                var b = Encoding.Unicode.GetBytes(dll + "\0");
                var at = VirtualAllocEx(p.Process, IntPtr.Zero, (IntPtr)b.Length, 0x3000, 4);
                IntPtr n;
                if (at == IntPtr.Zero || !WriteProcessMemory(p.Process, at, b, (IntPtr)b.Length, out n))
                    return false;
                var t = CreateRemoteThread(p.Process, IntPtr.Zero, IntPtr.Zero, GetProcAddress(GetModuleHandle("kernel32"), "LoadLibraryW"), at, 0, IntPtr.Zero);
                if (t == IntPtr.Zero)
                    return false;
                WaitForSingleObject(t, 120000);
                CloseHandle(t);
                return ready.WaitOne(0);
            }
        }

        public static Process Open(Version v)
        {
            Process found = null;
            foreach (var p in Process.GetProcessesByName("VRChat"))
            {
                if (found == null && string.Equals(Where(p), v.Exe, StringComparison.OrdinalIgnoreCase))
                    found = p;
                else
                    p.Dispose();
            }
            return found;
        }

        public static string[] Running()
        {
            return Process.GetProcessesByName("VRChat").Select(p => { using (p) return Where(p); }).ToArray();
        }

        static string Where(Process p)
        {
            try
            {
                var h = OpenProcess(0x1000, false, p.Id);
                if (h == IntPtr.Zero)
                    return "";
                var s = new StringBuilder(1024);
                int n = s.Capacity;
                bool ok = QueryFullProcessImageName(h, 0, s, ref n);
                CloseHandle(h);
                return ok ? s.ToString() : "";
            }
            catch (InvalidOperationException) { return ""; }
        }

        public static void Front(Version v)
        {
            using (var p = Open(v))
                if (p != null && p.MainWindowHandle != IntPtr.Zero)
                {
                    if (IsIconic(p.MainWindowHandle))
                        ShowWindow(p.MainWindowHandle, 9);
                    SetForegroundWindow(p.MainWindowHandle);
                }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Startup
        {
            public int Size;
            public IntPtr A, B, C;
            public int X, Y, W, H, CX, CY, Fill, Flags;
            public short Show, Extra;
            public IntPtr D, In, Out, Err;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Started
        {
            public IntPtr Process, Thread;
            public int Id, ThreadId;
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcess(string exe, StringBuilder line, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string dir, ref Startup s, out Started p);
        [DllImport("kernel32")] static extern uint ResumeThread(IntPtr t);
        [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr p, uint code);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32")] static extern IntPtr OpenProcess(uint what, bool inherit, int id);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int how, StringBuilder s, ref int n);
        [DllImport("kernel32")] static extern IntPtr VirtualAllocEx(IntPtr p, IntPtr at, IntPtr n, uint how, uint may);
        [DllImport("kernel32")] static extern bool WriteProcessMemory(IntPtr p, IntPtr at, byte[] b, IntPtr n, out IntPtr done);
        [DllImport("kernel32")] static extern IntPtr CreateRemoteThread(IntPtr p, IntPtr a, IntPtr stack, IntPtr f, IntPtr arg, uint flags, IntPtr id);
        [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
        [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr w);
        [DllImport("user32")] static extern bool ShowWindow(IntPtr w, int how);
        [DllImport("user32")] static extern bool IsIconic(IntPtr w);
    }
}
