// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MonoSwitcher
{
    public class Edition
    {
        public int Build;
        public string File, Folder, Args = "";
        public bool New;
        string packed;

        static readonly Edition[] all =
        {
            new Edition { Build = 689, File = "Mono2018.dll", Folder = "Plugins", New = true },
            new Edition { Build = 1201, File = "MonoVRC.dll", Folder = "Mods", Args = "--melonloader.hideconsole" },
            new Edition { Build = 1568, File = "Mono2025.dll", Folder = "Mods", New = true },
        };

        public static Edition For(int build)
        {
            return all.FirstOrDefault(e => e.Build == build);
        }

        public string Packed
        {
            get { return packed ?? (packed = Named(Resource(File))); }
        }

        public string In(Version v)
        {
            var p = v.In(Path.Combine(Folder, File));
            try { return System.IO.File.Exists(p) ? Named(Files.Read(p)) ?? "?" : null; }
            catch (IOException) { return "?"; }
        }

        public bool Newer(Version v)
        {
            return v.Has != null && Number(Packed) > Number(v.Has);
        }

        public static string Named(byte[] dll)
        {
            var m = Regex.Match(Files.Bytes.GetString(dll), @"MONO(?: 20\d\d)?.(\d+\.\d+\.\d+)\x05Penny", RegexOptions.Singleline);
            return m.Success ? m.Groups[1].Value : null;
        }

        public static System.Version Number(string s)
        {
            System.Version v;
            return System.Version.TryParse(s ?? "", out v) ? v : new System.Version(0, 0);
        }

        public static byte[] Resource(string name)
        {
            using (var s = typeof(Edition).Assembly.GetManifestResourceStream(name))
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        const string New075 = "https://github.com/LavaGang/MelonLoader/releases/download/v0.7.5/MelonLoader.x64.zip";
        const string New075Is = "d9907a43f57b8301e5564273e06c143b2acff10df1dfa3722f07ef7ad628e9fc";
        const string Old054 = "https://github.com/LavaGang/MelonLoader/releases/download/v0.5.4/MelonLoader.x64.zip";
        const string Old054Is = "f5e552d66ddfe4f9bb6c8b727d9ed762ae62fa5dedb534763f1b17f6ac6ee016";

        static readonly string[] others = { "NebulaRedirect.dll", "NebulaLoader.dll", "Nebula.dll", "LegacyEndpoint.dll" };

        public void Put(Library l, Version v, Job j)
        {
            try
            {
                Loader(l, v, j);
                foreach (var o in others)
                {
                    var p = v.In(@"Mods\" + o);
                    if (!System.IO.File.Exists(p))
                        continue;
                    Directory.CreateDirectory(v.In("Mods.off"));
                    Files.Over(p, v.In(@"Mods.off\" + o));
                }
                var server = v.In(@"UserData\LegacyEndpoint.txt");
                if (!System.IO.File.Exists(server))
                {
                    var from = l.All.Where(x => x != v && System.IO.File.Exists(x.In(@"UserData\LegacyEndpoint.txt"))).OrderByDescending(x => x.Used).FirstOrDefault();
                    if (from == null)
                        throw new Trouble("MONO has to know your server. Put its address into UserData\\LegacyEndpoint.txt in the game's folder.");
                    Files.Write(server, Files.Read(from.In(@"UserData\LegacyEndpoint.txt")));
                }
                j.Say("Putting MONO in");
                var to = v.In(Path.Combine(Folder, File));
                if (v.Has == null || Newer(v))
                    Files.Write(to, Resource(File));
                v.Has = In(v);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw new Trouble("The files couldn't be put in place. Is the game still open, or the drive full?");
            }
        }

        void Loader(Library l, Version v, Job j)
        {
            string gate = v.In("winhttp.dll"), here = v.In("MelonLoader");
            bool there = System.IO.File.Exists(Path.Combine(here, New ? @"net6\MelonLoader.dll" : "MelonLoader.dll"));
            if (there && System.IO.File.Exists(gate))
                return;
            var from = Path.Combine(l.Tools, New ? "melon75" : "melon54");
            Tool.Get(from, New ? @"MelonLoader\net6\MelonLoader.dll" : @"MelonLoader\MelonLoader.dll", New ? New075 : Old054, New ? New075Is : Old054Is, "Getting MelonLoader", j);
            j.Say("Putting MelonLoader in");
            if (!there)
                Files.Copy(Path.Combine(from, "MelonLoader"), here);
            var proxy = Path.Combine(from, "winhttp.dll");
            Files.Write(gate, Files.Read(System.IO.File.Exists(proxy) ? proxy : Path.Combine(from, "version.dll")));
        }
    }
}
