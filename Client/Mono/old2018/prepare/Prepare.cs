// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Prepare
{
    static int Main(string[] a)
    {
        string game = Path.GetFullPath(a[0]), api = a[1].TrimEnd('/');
        if (!File.Exists(Path.Combine(game, "UserData", "LegacyEndpoint.txt")))
            return Say("this isn't the prepared copy: UserData\\LegacyEndpoint.txt is missing");
        var u = new Uri(api);
        if (u.Scheme != "https" || u.Host.EndsWith("vrchat.cloud") || u.Host.EndsWith("vrchat.com"))
            return Say("that has to be your own server, with https");

        string core = Kept(game, "VRChat_Data/Managed/VRCCore-Standalone.dll"), main = Path.Combine(game, "VRChat_Data/Managed/VRCCore-Standalone.dll");
        var where = new DefaultAssemblyResolver();
        where.AddSearchDirectory(Path.GetDirectoryName(main));
        int n = 0;
        using (var m = ModuleDefinition.ReadModule(core, new ReaderParameters { AssemblyResolver = where }))
        {
            foreach (var i in m.GetTypes().SelectMany(t => t.Methods).Where(x => x.HasBody).SelectMany(x => x.Body.Instructions))
            {
                var s = i.OpCode == OpCodes.Ldstr ? (string)i.Operand : null;
                if (s == null)
                    continue;
                if (s.StartsWith("https://") && s.EndsWith("api.vrchat.cloud/api/1/"))
                    i.Operand = api + "/api/1/";
                else if (s.StartsWith("https://api.amplitude.com"))
                    i.Operand = "http://127.0.0.1:9/blocked";
                else
                    continue;
                n++;
            }

            m.Write(main);
        }

        foreach (var file in Directory.GetFiles(Path.Combine(game, "MelonLoader/net35"), "*.dll"))
        {
            bool dirty = false;
            using (var m = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(file))))
            {
                var all = m.GetTypes().ToArray();
                foreach (var g in all.SelectMany(t => t.GenericParameters).Concat(all.SelectMany(t => t.Methods).SelectMany(x => x.GenericParameters)))
                    for (int i = 0; i < g.Constraints.Count; i++)
                    {
                        var mark = g.Constraints[i] as RequiredModifierType;
                        if (mark == null)
                            continue;
                        g.Constraints[i] = mark.ElementType;
                        dirty = true;
                    }

                if (!dirty)
                    continue;
                Kept(game, "MelonLoader/net35/" + Path.GetFileName(file));
                m.Write(file);
            }

            Console.WriteLine("made readable for the old Mono: " + Path.GetFileName(file));
        }

        var empty = Path.Combine(game, "VRChat_Data/Plugins/x86_64");
        if (Directory.Exists(empty) && Directory.GetFileSystemEntries(empty).Length == 0)
            Directory.Delete(empty);

        var p = File.ReadAllBytes(Kept(game, "VRChat_Data/globalgamemanagers"));
        byte[] name = Encoding.ASCII.GetBytes("\x06\0\0\0VRChat\0\0"), both = name.Concat(name).ToArray();
        var at = Enumerable.Range(0, p.Length - both.Length).Where(i => p[i] == 6 && both.Select((b, k) => p[i + k] == b).All(x => x)).ToArray();
        if (at.Length != 1)
            return Say("the game's name was found " + at.Length + " times instead of once");
        Encoding.ASCII.GetBytes("MONO18").CopyTo(p, at[0] + name.Length + 4);
        int unity = Quiet(p);
        File.WriteAllBytes(Path.Combine(game, "VRChat_Data/globalgamemanagers"), p);

        var engine = File.ReadAllBytes(Kept(game, "UnityPlayer.dll"));
        unity += Quiet(engine);
        File.WriteAllBytes(Path.Combine(game, "UnityPlayer.dll"), engine);
        Console.WriteLine(unity + " addresses of Unity lead nowhere");
        Console.WriteLine(n + " addresses changed, settings kept apart");
        return n >= 4 ? 0 : 1;
    }

    static int Quiet(byte[] b)
    {
        var text = Encoding.GetEncoding(28591).GetString(b);
        var found = Regex.Matches(text, @"https://[a-z\-.]+\.cloud\.unity3d\.com[a-zA-Z0-9/\-]*");
        foreach (Match m in found)
            Encoding.ASCII.GetBytes("http://127.0.0.1:9/".PadRight(m.Length, 'x')).CopyTo(b, m.Index);
        return found.Count;
    }

    static int Say(string s)
    {
        Console.WriteLine(s);
        return 1;
    }

    static string Kept(string game, string file)
    {
        string from = Path.Combine(game, file), to = Path.Combine(game, "originals", Path.GetFileName(file));
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        if (!File.Exists(to))
            File.Copy(from, to);
        return to;
    }
}
