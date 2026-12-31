// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MonoSwitcher
{
    public class Version
    {
        public string Id, Name = "", Manifest = "", Dir = "";
        public int Build;
        public bool Own;
        public bool Mono = true, Vr;
        public long Used, Size, Alone;

        public bool Ready, Partial, Closed;
        public string Has;
        public bool Nebula;
        public string Main = "", Second = "";

        public Edition Edition { get { return Edition.For(Build); } }
        public string Exe { get { return Path.Combine(Dir, "VRChat.exe"); } }

        public string In(string p)
        {
            return Path.Combine(Dir, p);
        }

        public void Look()
        {
            Partial = File.Exists(In(".nebula-partial"));
            Ready = !Partial && File.Exists(Exe);
            Closed = Nebula = false;
            Has = null;
            if (!Ready)
                return;
            try
            {
                var b = Find(Files.Bytes.GetString(Files.Read(In(@"VRChat_Data\globalgamemanagers"), 32 << 20)));
                if (b != null)
                {
                    Name = b.Groups[1].Value;
                    Build = int.Parse(b.Groups[2].Value);
                }
                var list = In(@"VRChat_Data\il2cpp_data\Metadata\global-metadata.dat");
                if (File.Exists(list))
                    Closed = BitConverter.ToUInt32(Files.Read(list, 4), 0) != 0xFAB11BAF;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
            }
            if (Edition != null)
                Has = Edition.In(this);
            Nebula = File.Exists(In(@"Nebula\Nebula.Loader.dll")) && File.Exists(In(@"Nebula\managed\Nebula.dll"));
            Main = Second = "";
            try
            {
                var s = File.ReadAllText(In(@"UserData\MelonPreferences.cfg"));
                Main = Regex.Match(s, "(?m)^MainColor = \"([0-9a-fA-F]{6})\"").Groups[1].Value;
                Second = Regex.Match(s, "(?m)^SecondaryColor = \"([0-9a-fA-F]{6})\"").Groups[1].Value;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        public static Match Find(string s)
        {
            var m = Regex.Match(s, @"(?<![A-Za-z0-9])(?<!\d\.)(20\d\d\.\d+\.\d+(?:p\d+)?)-(\d{2,5})-");
            return m.Success ? m : null;
        }
    }

    public class Row
    {
        public string Key;
        public List<Version> Copies = new List<Version>();
        public Version Now;
        public bool Steam;
    }

    public class Library
    {
        public readonly string Home, Root;
        public string Account;
        public readonly List<Version> All = new List<Version>();
        public string Live = "";
        readonly Ini ini;
        readonly string old;

        public string Tools { get { return Path.Combine(Directory.Exists(Path.Combine(old, "tools")) ? old : Home, "tools"); } }

        public Library(string home = null, string nebula = null)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Home = home ?? Environment.GetEnvironmentVariable("MONOSWITCHER_HOME") ?? Path.Combine(local, "MonoSwitcher");
            old = nebula ?? Environment.GetEnvironmentVariable("NEBULA_VERSIONS_HOME") ?? Path.Combine(local, "NebulaVersions");
            ini = new Ini(Path.Combine(Home, "versions.ini"));
            bool first = !ini.Parts.Any();
            var from = new Ini(Path.Combine(old, "versions.ini"));
            Root = ini["settings", "library"];
            if (Root == "")
                Root = from["settings", "library"];
            if (Root == "")
                Root = Path.Combine(Directory.Exists(Path.Combine(old, "library")) ? old : Home, "library");
            Account = ini["settings", "steam"];
            if (first)
            {
                Account = from["settings", "steam"];
                ini["settings", "steam"] = Account;
                Take(from);
                foreach (var d in Near())
                    Adopt(d, false);
                foreach (var v in All)
                    Keep(v);
            }
            else
                Take(ini);
            if (Directory.Exists(Root))
                foreach (var d in Directory.GetDirectories(Root))
                    if (!All.Any(v => Files.Same(v.Dir, d)) && File.Exists(Path.Combine(d, "VRChat.exe")))
                    {
                        var id = Path.GetFileName(d);
                        if (All.Any(v => v.Id == id))
                            continue;
                        All.Add(new Version { Id = id, Dir = d, Manifest = Regex.IsMatch(id, @"^m\d{15,20}$") ? id.Substring(1) : "" });
                        Keep(All.Last());
                    }
            Save();
        }

        void Take(Ini from)
        {
            foreach (var p in from.Parts.Where(x => x.StartsWith("version ")))
            {
                var v = new Version { Id = p.Substring(8), Name = from[p, "name"], Manifest = from[p, "manifest"], Dir = from[p, "folder"] };
                int.TryParse(from[p, "build"], out v.Build);
                long.TryParse(from[p, "used"], out v.Used);
                v.Mono = from[p, "mods"] != "0";
                v.Vr = from[p, "vr"] == "1";
                v.Own = v.Dir != "";
                if (!v.Own)
                    v.Dir = Path.Combine(Root, v.Id);
                All.Add(v);
            }
        }

        IEnumerable<string> Near()
        {
            var not = new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.UserProfile }.Select(Environment.GetFolderPath).ToList();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in All.Where(x => x.Own).ToList())
            {
                var up = Path.GetDirectoryName(v.Dir);
                for (int i = 0; i < 2 && up != null; i++, up = Path.GetDirectoryName(up))
                {
                    if (Path.GetPathRoot(up) == up || not.Any(n => n != "" && Files.Same(n, up)) || !Directory.Exists(up))
                        break;
                    foreach (var d in Folders(up).SelectMany(x => new[] { x }.Concat(Folders(x))))
                        if (File.Exists(Path.Combine(d, "VRChat.exe")) && seen.Add(d))
                            yield return d;
                }
            }
        }

        static string[] Folders(string d)
        {
            try { return Directory.GetDirectories(d); }
            catch (Exception) { return new string[0]; }
        }

        public Version Adopt(string dir, bool save = true)
        {
            dir = dir.TrimEnd('\\');
            if (!File.Exists(Path.Combine(dir, "VRChat.exe")))
                throw new Trouble("There's no VRChat.exe in that folder.");
            if (dir.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new Trouble("That's the one Steam keeps up to date. Copy it somewhere else first.");
            var v = All.FirstOrDefault(x => Files.Same(x.Dir, dir));
            if (v == null)
            {
                int n = 1;
                while (All.Any(x => x.Id == "f" + n))
                    n++;
                v = new Version { Id = "f" + n, Dir = dir, Own = true };
                All.Add(v);
            }
            v.Look();
            if (v.Name == "")
                v.Name = Path.GetFileName(dir);
            Keep(v);
            if (save)
                Save();
            return v;
        }

        public Version Add(string typed)
        {
            var m = Regex.Match(typed ?? "", @"(?<!\d)\d{15,20}(?!\d)").Value;
            if (m == "")
                throw new Trouble("A manifest number has 15 to 20 digits.");
            var v = All.FirstOrDefault(x => x.Manifest == m);
            if (v == null)
            {
                v = new Version { Id = "m" + m, Manifest = m, Name = "Version " + m.Substring(0, 6) + "…", Dir = Path.Combine(Root, "m" + m) };
                All.Add(v);
            }
            Keep(v);
            Save();
            return v;
        }

        public void Remove(Version v)
        {
            if (!v.Own && Directory.Exists(v.Dir) && Files.Same(Path.GetDirectoryName(v.Dir), Root))
                Files.Wipe(v.Dir);
            All.Remove(v);
            ini.Drop("version " + v.Id);
            Save();
        }

        public void Keep(Version v)
        {
            var p = "version " + v.Id;
            ini[p, "name"] = v.Name;
            ini[p, "manifest"] = v.Manifest;
            ini[p, "build"] = v.Build.ToString();
            ini[p, "folder"] = v.Own ? v.Dir : "";
            ini[p, "mods"] = v.Mono ? "1" : "0";
            ini[p, "vr"] = v.Vr ? "1" : "0";
            ini[p, "used"] = v.Used.ToString();
        }

        public void Set(string key, string value)
        {
            ini["settings", key] = value;
            Save();
        }

        public string Get(string key)
        {
            return ini["settings", key];
        }

        public void Choose(Row r, Version v)
        {
            ini["copies", r.Key] = v.Id;
            Save();
        }

        public void Save()
        {
            ini.Save();
        }

        public List<Row> Rows()
        {
            var rows = new List<Row> { new Row { Key = "steam", Steam = true } };
            foreach (var g in All.GroupBy(v => v.Build > 0 ? "b" + v.Build : v.Id).OrderByDescending(g => g.First().Build == 0 ? int.MaxValue : g.First().Build))
            {
                var r = new Row { Key = g.Key };
                r.Copies = g.OrderByDescending(v => v.Ready).ThenByDescending(v => Edition.Number(v.Has)).ThenByDescending(v => v.Used).ToList();
                var chosen = ini["copies", r.Key];
                r.Now = r.Copies.FirstOrDefault(v => v.Id == chosen) ?? r.Copies[0];
                rows.Add(r);
            }
            return rows;
        }

        public void Measure()
        {
            var seen = new Dictionary<string, int>();
            var of = new Dictionary<Version, Dictionary<string, long>>();
            foreach (var v in All.ToList())
            {
                var mine = of[v] = new Dictionary<string, long>();
                long size = 0;
                foreach (var r in Files.All(v.Dir))
                {
                    string key;
                    uint links;
                    long n;
                    if (!Files.Real(Path.Combine(v.Dir, r), out key, out links, out n))
                        continue;
                    size += n;
                    if (mine.ContainsKey(key))
                        continue;
                    mine[key] = n;
                    int had;
                    seen.TryGetValue(key, out had);
                    seen[key] = had + 1;
                }
                v.Size = size;
            }
            foreach (var v in of.Keys)
                v.Alone = of[v].Where(k => seen[k.Key] == 1).Sum(k => k.Value);
        }

        static readonly string[] apart = { ".DepotDownloader", "Nebula", "MelonLoader", "Mods", "Mods.off", "Plugins", "UserData", "UserLibs", "Logs" };

        static bool Shared(string r)
        {
            int i = r.IndexOf('\\');
            if (i < 0)
                return !Regex.IsMatch(r, @"^(version\.dll.*|winhttp\.dll|\.nebula-partial|steam_appid\.txt)$", RegexOptions.IgnoreCase);
            return !apart.Contains(r.Substring(0, i), StringComparer.OrdinalIgnoreCase);
        }

        public void Seed(Version v)
        {
            Directory.CreateDirectory(v.Dir);
            var from = All.Where(x => x != v && x.Ready).OrderBy(x => (v.Build > 0 ? Math.Abs(x.Build - v.Build) : 0) + (x.Own ? 5000 : 0)).FirstOrDefault();
            if (from == null)
                return;
            bool list = File.Exists(from.In(@".DepotDownloader\depot.config"));
            foreach (var r in Files.All(from.Dir).Where(Shared))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(v.In(r)));
                if (!list || !Files.Link(v.In(r), from.In(r)))
                    File.Copy(from.In(r), v.In(r), true);
            }
            if (!list)
                return;
            Directory.CreateDirectory(v.In(".DepotDownloader"));
            foreach (var f in Directory.GetFiles(from.In(".DepotDownloader")))
                File.Copy(f, v.In(@".DepotDownloader\" + Path.GetFileName(f)), true);
        }

        public static void Unshare(string dir)
        {
            foreach (var r in Files.All(dir).ToList())
            {
                string key, p = Path.Combine(dir, r);
                uint links;
                long n;
                if (!Files.Real(p, out key, out links, out n) || links < 2)
                    continue;
                File.Copy(p, p + ".own", true);
                Files.Over(p + ".own", p);
            }
        }

        public void Share(Version v)
        {
            foreach (var r in Files.All(v.Dir).Where(Shared).ToList())
                foreach (var x in All.Where(x => x != v && x.Ready && !x.Own))
                {
                    string a = x.In(r), b = v.In(r), ka, kb;
                    uint l;
                    long na, nb;
                    if (!Files.Real(a, out ka, out l, out na) || !Files.Real(b, out kb, out l, out nb) || na != nb || na == 0)
                        continue;
                    if (ka == kb)
                        break;
                    if (!Equal(a, b))
                        continue;
                    File.Delete(b + ".same");
                    if (Files.Link(b + ".same", a))
                        try { Files.Over(b + ".same", b); }
                        catch (IOException) { File.Delete(b + ".same"); }
                    break;
                }
        }

        static bool Equal(string a, string b)
        {
            using (var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
            using (var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
            {
                byte[] p = new byte[1 << 20], q = new byte[1 << 20];
                while (true)
                {
                    int n = Fill(x, p), m = Fill(y, q);
                    if (n != m)
                        return false;
                    if (n == 0)
                        return true;
                    for (int i = 0; i < n; i++)
                        if (p[i] != q[i])
                            return false;
                }
            }
        }

        static int Fill(Stream s, byte[] b)
        {
            int at = 0, n;
            while (at < b.Length && (n = s.Read(b, at, b.Length - at)) > 0)
                at += n;
            return at;
        }
    }
}
