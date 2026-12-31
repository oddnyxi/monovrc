// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace MonoSwitcher
{
    public class Trouble : Exception
    {
        public Trouble(string s) : base(s) { }
    }

    public static class Files
    {
        public static readonly Encoding Bytes = Encoding.GetEncoding(28591);

        public static byte[] Read(string p, int most = int.MaxValue)
        {
            using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var b = new byte[Math.Min(f.Length, most)];
                int at = 0, n;
                while (at < b.Length && (n = f.Read(b, at, b.Length - at)) > 0)
                    at += n;
                return b;
            }
        }

        public static void Write(string p, byte[] d)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            var t = p + ".new";
            try
            {
                File.WriteAllBytes(t, d);
                Over(t, p);
            }
            catch
            {
                try { File.Delete(t); } catch { }
                throw;
            }
        }

        public static void Over(string from, string to)
        {
            if (!MoveFileEx(from, to, 1))
                throw new IOException(new System.ComponentModel.Win32Exception().Message);
        }

        public static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var r in All(from))
            {
                var b = Path.Combine(to, r);
                Directory.CreateDirectory(Path.GetDirectoryName(b));
                File.Copy(Path.Combine(from, r), b, true);
            }
        }

        public static IEnumerable<string> All(string dir)
        {
            if (!Directory.Exists(dir))
                yield break;
            var left = new Stack<string>();
            left.Push("");
            while (left.Count > 0)
            {
                var sub = left.Pop();
                FileSystemInfo[] found;
                try { found = new DirectoryInfo(Path.Combine(dir, sub)).GetFileSystemInfos(); }
                catch (Exception) { continue; }
                foreach (var f in found)
                    if ((f.Attributes & FileAttributes.Directory) == 0)
                        yield return Path.Combine(sub, f.Name);
                    else if ((f.Attributes & FileAttributes.ReparsePoint) == 0)
                        left.Push(Path.Combine(sub, f.Name));
            }
        }

        public static void Wipe(string dir)
        {
            if (!Directory.Exists(dir))
                return;
            var d = new DirectoryInfo(dir);
            if ((d.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                d.Delete();
                return;
            }
            foreach (var f in d.GetFileSystemInfos())
            {
                if ((f.Attributes & FileAttributes.Directory) != 0)
                {
                    Wipe(f.FullName);
                    continue;
                }
                if ((f.Attributes & FileAttributes.ReadOnly) != 0)
                    f.Attributes = FileAttributes.Normal;
                f.Delete();
            }
            d.Delete();
        }

        public static string Hash(byte[] d)
        {
            using (var h = SHA256.Create())
                return string.Concat(h.ComputeHash(d).Select(b => b.ToString("x2")));
        }

        public static string Size(double b)
        {
            string[] u = { "bytes", "KB", "MB", "GB" };
            int i = 0;
            for (; b >= 1000 && i < 3; i++)
                b /= 1000;
            return b.ToString(i == 3 || i == 2 && b < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + u[i];
        }

        public static bool Same(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct Info
        {
            public uint Attributes;
            public long Created, Read, Written;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        public static bool Real(string p, out string key, out uint links, out long size)
        {
            key = null;
            links = 0;
            size = 0;
            using (var h = CreateFile(p, 0, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                Info i;
                if (h.IsInvalid || !GetFileInformationByHandle(h, out i))
                    return false;
                key = i.Volume + ":" + i.IndexHigh + ":" + i.IndexLow;
                links = i.Links;
                size = (long)i.SizeHigh << 32 | i.SizeLow;
                return true;
            }
        }

        public static bool Link(string name, string there)
        {
            return CreateHardLink(name, there, IntPtr.Zero);
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string from, string to, int how);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string name, string there, IntPtr no);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string p, uint access, uint share, IntPtr no, uint how, uint flags, IntPtr none);
        [DllImport("kernel32", SetLastError = true)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out Info i);
    }

    public class Ini
    {
        readonly string path;
        readonly List<KeyValuePair<string, Dictionary<string, string>>> parts = new List<KeyValuePair<string, Dictionary<string, string>>>();

        public Ini(string p)
        {
            path = p;
            if (!File.Exists(p))
                return;
            Dictionary<string, string> now = null;
            foreach (var raw in File.ReadAllLines(p))
            {
                var l = raw.Trim('\uFEFF', ' ', '\t', '\r');
                int i = l.IndexOf('=');
                if (l.StartsWith("[") && l.EndsWith("]"))
                    now = Part(l.Substring(1, l.Length - 2));
                else if (now != null && i > 0)
                    now[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim();
            }
        }

        public IEnumerable<string> Parts { get { return parts.Select(x => x.Key).ToList(); } }

        Dictionary<string, string> Part(string name)
        {
            foreach (var x in parts)
                if (x.Key == name)
                    return x.Value;
            var d = new Dictionary<string, string>();
            parts.Add(new KeyValuePair<string, Dictionary<string, string>>(name, d));
            return d;
        }

        public string this[string part, string key]
        {
            get
            {
                string v;
                foreach (var x in parts)
                    if (x.Key == part)
                        return x.Value.TryGetValue(key, out v) ? v : "";
                return "";
            }
            set { Part(part)[key] = (value ?? "").Replace("\r", "").Replace("\n", " "); }
        }

        public void Drop(string part)
        {
            parts.RemoveAll(x => x.Key == part);
        }

        public void Save()
        {
            var s = new StringBuilder();
            foreach (var x in parts)
            {
                s.Append('[').Append(x.Key).Append("]\r\n");
                foreach (var k in x.Value)
                    s.Append(k.Key).Append('=').Append(k.Value).Append("\r\n");
            }
            Files.Write(path, Encoding.UTF8.GetBytes(s.ToString()));
        }
    }
}
