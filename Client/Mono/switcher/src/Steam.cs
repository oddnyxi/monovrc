// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MonoSwitcher
{
    public class Job
    {
        public Version Of;
        public volatile string Text = "One moment";
        public volatile bool Stop, Over;
        public double Percent = -1, Rate;
        public volatile Code Code;
        public string Trouble, Done;

        public void Say(string s, double percent = -1)
        {
            Text = s;
            Percent = percent;
        }

        public void Check()
        {
            if (Stop)
                throw new OperationCanceledException();
        }
    }

    public class Code
    {
        public int Side;
        public bool[] Dark;
    }

    public static class Tool
    {
        public static void Get(string dir, string there, string url, string sha, string what, Job j)
        {
            if (File.Exists(Path.Combine(dir, there)))
                return;
            var zip = Fetch(url, sha, what, j);
            var part = dir + ".part";
            Files.Wipe(part);
            Directory.CreateDirectory(part);
            Unpack(zip, part);
            Files.Wipe(dir);
            Directory.Move(part, dir);
        }

        public static void Unpack(byte[] zip, string to)
        {
            var root = Path.GetFullPath(to).TrimEnd('\\') + "\\";
            using (var z = new ZipArchive(new MemoryStream(zip)))
                foreach (var e in z.Entries)
                {
                    var p = Path.GetFullPath(Path.Combine(root, e.FullName.Replace('/', '\\')));
                    if (!p.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new Trouble("That package isn't right, so it wasn't used.");
                    if (e.Name == "")
                        continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    using (var a = e.Open())
                    using (var b = File.Create(p))
                        a.CopyTo(b);
                }
        }

        static byte[] Fetch(string url, string sha, string what, Job j)
        {
            j.Say(what);
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            var all = new MemoryStream();
            try
            {
                using (var c = new HttpClient())
                {
                    c.DefaultRequestHeaders.UserAgent.ParseAdd("MonoSwitcher/1");
                    using (var r = c.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                    {
                        r.EnsureSuccessStatusCode();
                        long most = r.Content.Headers.ContentLength ?? 0;
                        using (var s = r.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        {
                            var b = new byte[1 << 16];
                            int n;
                            while ((n = s.Read(b, 0, b.Length)) > 0)
                            {
                                j.Check();
                                all.Write(b, 0, n);
                                if (all.Length > 300 << 20)
                                    throw new Trouble("That file is far too big.");
                                j.Say(what + ", " + Files.Size(all.Length), most > 0 ? 100.0 * all.Length / most : -1);
                            }
                        }
                    }
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is IOException || e is System.Threading.Tasks.TaskCanceledException)
            {
                throw new Trouble("GitHub isn't answering. Check your connection and try again.");
            }
            var d = all.ToArray();
            if (Files.Hash(d) != sha)
                throw new Trouble("What came isn't the file it should be, so it wasn't used.");
            return d;
        }
    }

    public class Heard
    {
        public double Percent = -1;
        public string Status = "", Trouble = "", Account = "";
        public Code Code;
        public bool WantsPassword, Total;
        public long Fetched;
        string part = "";
        int rows, width;
        readonly List<string> grid = new List<string>();

        public void Eat(string d)
        {
            part += d;
            int p;
            while ((p = part.IndexOf('\n')) >= 0)
            {
                var s = part.Substring(0, p).TrimEnd('\r');
                part = part.Substring(p + 1);
                Line(s);
            }
            if (part.Contains("Enter account password"))
                WantsPassword = true;
        }

        static string Between(string s, string a, string b)
        {
            int i = s.IndexOf(a, StringComparison.Ordinal);
            if (i < 0)
                return "";
            i += a.Length;
            int k = s.IndexOf(b, i, StringComparison.Ordinal);
            return k < 0 ? "" : s.Substring(i, k - i);
        }

        void Line(string s)
        {
            if (s.Contains("sign in with this QR code"))
            {
                rows = 1;
                width = 0;
                grid.Clear();
                return;
            }
            if (rows > 0)
            {
                Square(s);
                return;
            }
            var m = Regex.Match(s, @"^ *(\d+(?:[.,]\d+)?)%");
            if (m.Success)
            {
                Percent = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                Status = "Downloading";
                Code = null;
            }
            else if (s.Contains("Logging '"))
            {
                var n = Between(s, "Logging '", "' into");
                if (n != "")
                {
                    Account = n;
                    Code = null;
                }
                Status = "Signing in to Steam";
            }
            else if (s.Contains("login with -username "))
            {
                var n = Between(s, "-username ", " -remember");
                if (n != "")
                    Account = n;
            }
            else if (s.Contains("Logging in with QR"))
                Status = "Asking Steam for a code";
            else if (s.Contains("Connecting to Steam3"))
                Status = "Connecting to Steam";
            else if (s.Contains("Downloading depot"))
            {
                Status = "Reading what's in this version";
                Code = null;
            }
            else if (s.Contains("Validating "))
                Status = "Checking what's already here";
            else if (s.Contains("Pre-allocating"))
            {
                Status = "Making room";
                Code = null;
            }
            else if (s.Contains("Total downloaded:"))
            {
                Total = true;
                long.TryParse(Between(s, "Total downloaded: ", " bytes"), out Fetched);
            }
            else if (s.Contains("not available from this account"))
                Trouble = "This Steam account doesn't have VRChat yet. It's free: press Play on its Steam page once, then try again.";
            else if (s.Contains("No manifest request code") || s.Contains("Unable to download manifest") || s.Contains("for depot manifest") && s.Contains("Aborting"))
            {
                if (Trouble == "")
                    Trouble = "Steam doesn't hand out this version any more, or the number isn't right.";
            }
            else if (s.Contains("RateLimitExceeded"))
                Trouble = "Steam wants a break after too many sign-ins. Try again in half an hour.";
            else if (s.Contains("Unable to login to Steam3"))
                Trouble = "Steam didn't let you in. Try again and scan a new code.";
            else if (s.Contains("Failed to allocate") || s.Contains("not enough space"))
                Trouble = "There isn't enough room on this drive.";
            else if (s.Contains("Failed to authenticate"))
                Trouble = "The code wasn't used in time. Try again.";
        }

        void Square(string s)
        {
            var g = Regex.Replace(s, "[\u00E0-\u00FF][\u0080-\u00BF]{2}", "#");
            g = Regex.Replace(g, "[^ ]", "#");
            if (width == 0)
            {
                if (g.Length < 42)
                {
                    if (g != "")
                        rows = 0;
                    return;
                }
                width = g.Length;
            }
            grid.Add(g.PadRight(width).Substring(0, width));
            int side = width / 2;
            if (grid.Count < side)
                return;
            bool ink = grid[0][0] != ' ';
            var c = new Code { Side = side, Dark = new bool[side * side] };
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                    c.Dark[y * side + x] = grid[y][x * 2] != ' ' != ink;
            Code = c;
            rows = 0;
            Status = "Scan it with the Steam app";
        }
    }

    /// Gets a version from Steam. DepotDownloader (github.com/SteamRE/DepotDownloader) does the downloading and signs
    public static class Steam
    {
        const string Url = "https://github.com/SteamRE/DepotDownloader/releases/download/DepotDownloader_3.4.0/DepotDownloader-windows-x64.zip";
        const string Is = "41c9e9f0df54b3ad02e67a11726756e5c73283bd7c2e1b04acfa5ae4c2ed3767";

        public static void Download(Library l, Version v, Job j)
        {
            Tool.Get(Path.Combine(l.Tools, "DepotDownloader"), "DepotDownloader.exe", Url, Is, "Getting the downloader", j);
            v.Look();
            var mark = v.In(".nebula-partial");
            if (v.Partial)
            {
                j.Say("Going on where it stopped");
                Library.Unshare(v.Dir);
            }
            else
            {
                j.Say("Taking over what's the same");
                if (Directory.Exists(v.Dir) && Directory.EnumerateFileSystemEntries(v.Dir).Any())
                    throw new Trouble("There's something else in " + v.Dir + ". Move it away first.");
                Files.Write(mark, new byte[] { 49 });
                l.Seed(v);
            }
            j.Check();
            var h = Run(l, v, j, l.Account == "");
            if (h.WantsPassword && !j.Stop)
            {
                j.Say("Steam wants you to sign in again");
                h = Run(l, v, j, true);
            }
            if (h.Account != "" && h.Account != l.Account)
            {
                l.Account = h.Account;
                l.Set("steam", h.Account);
            }
            j.Check();
            if (!h.Total || h.Trouble != "" || !File.Exists(v.Exe))
                throw new Trouble(h.Trouble != "" ? h.Trouble : "The download didn't finish. Press Go on to continue where it stopped.");
            j.Say("Putting it in order");
            File.Delete(mark);
            l.Share(v);
            v.Look();
            l.Keep(v);
            l.Save();
            j.Done = "Downloaded " + Files.Size(h.Fetched);
        }

        static Heard Run(Library l, Version v, Job j, bool scan)
        {
            var h = new Heard();
            var i = new ProcessStartInfo(Path.Combine(l.Tools, @"DepotDownloader\DepotDownloader.exe"))
            {
                Arguments = "-app 438100 -depot 438101 -manifest " + v.Manifest + " -dir \"" + v.Dir + "\" -remember-password -max-downloads 12 -loginid 1313164629"
                    + (scan ? " -qr" : " -username \"" + l.Account.Replace("\"", "") + "\""),
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true,
                StandardOutputEncoding = Files.Bytes, WorkingDirectory = l.Tools
            };
            using (var p = Start(i))
            {
                Kill.With(p);
                p.StandardInput.Close();
                var read = new Thread(() =>
                {
                    var b = new char[4096];
                    int n;
                    try
                    {
                        while ((n = p.StandardOutput.Read(b, 0, b.Length)) > 0)
                            lock (h)
                                h.Eat(new string(b, 0, n));
                    }
                    catch (Exception e) when (e is IOException || e is ObjectDisposedException)
                    {
                    }
                }) { IsBackground = true };
                read.Start();
                long was = 0;
                var at = Stopwatch.StartNew();
                while (read.IsAlive)
                {
                    read.Join(100);
                    bool ask;
                    lock (h)
                    {
                        ask = h.WantsPassword;
                        if (h.Status != "")
                            j.Say(h.Status, h.Percent);
                        j.Code = h.Code;
                    }
                    if (j.Stop || ask)
                    {
                        try { p.Kill(); } catch (Exception) { }
                        break;
                    }
                    if (at.ElapsedMilliseconds < 1000)
                        continue;
                    long now = Kill.Written(p);
                    if (was > 0)
                        j.Rate = (now - was) / at.Elapsed.TotalSeconds;
                    was = now;
                    at.Restart();
                }
                p.WaitForExit(10000);
                read.Join(2000);
            }
            j.Code = null;
            j.Rate = 0;
            return h;
        }

        static Process Start(ProcessStartInfo i)
        {
            try { return Process.Start(i); }
            catch (System.ComponentModel.Win32Exception) { throw new Trouble("Windows didn't let the downloader start. Your antivirus may have moved it away."); }
        }

        public static string Now()
        {
            try
            {
                var s = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (s == null)
                    return "";
                var f = Path.Combine(s.Replace('/', '\\'), @"steamapps\libraryfolders.vdf");
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "\"path\"\\s+\"([^\"]+)\""))
                {
                    var g = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\common\VRChat\VRChat_Data\globalgamemanagers");
                    if (!File.Exists(g))
                        continue;
                    var b = Version.Find(Files.Bytes.GetString(Files.Read(g, 32 << 20)));
                    if (b != null)
                        return b.Groups[1].Value + ", build " + b.Groups[2].Value;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
            }
            return "";
        }
    }

    static class Kill
    {
        static IntPtr box;

        public static void With(Process p)
        {
            if (box == IntPtr.Zero)
            {
                box = CreateJobObject(IntPtr.Zero, null);
                var b = new byte[144];
                BitConverter.GetBytes(0x2000).CopyTo(b, 16);
                SetInformationJobObject(box, 9, b, b.Length);
            }
            AssignProcessToJobObject(box, p.Handle);
        }

        public static long Written(Process p)
        {
            var c = new long[6];
            try { return GetProcessIoCounters(p.Handle, c) ? c[4] : 0; }
            catch (InvalidOperationException) { return 0; }
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateJobObject(IntPtr no, string name);
        [DllImport("kernel32")]
        static extern bool SetInformationJobObject(IntPtr job, int what, byte[] b, int n);
        [DllImport("kernel32")]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr p);
        [DllImport("kernel32")]
        static extern bool GetProcessIoCounters(IntPtr p, [Out] long[] c);
    }
}
