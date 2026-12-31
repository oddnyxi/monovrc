using System; using System.IO; using System.Linq; using System.Text; using System.Threading; using System.Threading.Tasks; using MonoSwitcher;
using V = MonoSwitcher.Version;
static class Test
{
    static int bad, good;
    static void Is(string what, object now, object want) { if (Equals(now, want)) good++; else { bad++; Console.WriteLine("WRONG " + what + ": " + now + ", not " + want); } }
    static string Fails(Action a) { try { a(); return "nothing"; } catch (Trouble e) { return e.Message; } catch (OperationCanceledException) { return "stopped"; } }
    static void Put(string p, string s) { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, Files.Bytes.GetBytes(s)); }
    static string Text(string p) { return File.Exists(p) ? Files.Bytes.GetString(File.ReadAllBytes(p)) : null; }
    static void Game(string d, string build, string list = null) { Put(d + @"\VRChat.exe", "exe"); Put(d + @"\VRChat_Data\globalgamemanagers", "x\0.." + build); if (list != null) Put(d + @"\VRChat_Data\il2cpp_data\Metadata\global-metadata.dat", list); }
    static int Main(string[] a)
    {
        string t = Path.GetFullPath(a[0]), neb = t + @"\neb", home = t + @"\home", sky = t + @"\sky", lib = neb + @"\library";
        const string plain = "\u00af\u001b\u00b1\u00fa....", shut = "S\u000e-.....";
        Game(sky + @"\A\depot", "2022.2.1-1201--Release", plain); Game(sky + @"\B", "2025.1.1p1-1568-ab-Release", plain); Game(sky + @"\C", "2018.4.4p4-689-ab-Release");
        Game(lib + @"\1207", "2022.2.1p6-1207--Release", plain); Game(lib + @"\m327777490872210678", "2025.1.1p1-1568-ab-Release", plain); Game(lib + @"\m2437873671786200032", "2026.3.2p1-1902-ab-Release", shut);
        Put(sky + @"\B\Mods\Mono2025.dll", "..MONO 2025\u00050.0.9\u0005Penny.."); Put(sky + @"\B\UserData\LegacyEndpoint.txt", "https://server"); Put(sky + @"\B\UserData\MelonPreferences.cfg", "[NebulaLoader]\nMainColor = \"9236ff\"\nSecondaryColor = \"1a1a35\"\n");
        Put(lib + @"\m327777490872210678\Mods\NebulaRedirect.dll", "redirect"); Put(lib + @"\m327777490872210678\Mods\Other.dll", "other");
        Directory.CreateDirectory(neb); File.WriteAllText(neb + @"\versions.ini", "\r\n[version 1201]\r\nname=2022.2.1\r\nbuild=1201\r\nfolder=" + sky + "\\A\\depot\r\nmods=1\r\nused=50\r\n[version 1207]\r\nname=x\r\nmanifest=1831754904438111685\r\nbuild=1207\r\nmods=1\r\n[settings]\r\nsteam=owner\r\n[version m327777490872210678]\r\nmanifest=327777490872210678\r\nmods=1\r\n", Encoding.Unicode);
        var was = File.ReadAllBytes(neb + @"\versions.ini");

        var l = new Library(home, neb); foreach (var v in l.All) v.Look();
        Is("taken over", l.All.Count, 6); Is("account", l.Account, "owner"); Is("library", l.Root, lib); Is("old list untouched", was.SequenceEqual(File.ReadAllBytes(neb + @"\versions.ini")), true);
        var rows = l.Rows(); Is("rows", string.Join(" ", rows.Select(r => r.Key)), "steam b1902 b1568 b1207 b1201 b689");
        var two = rows.First(r => r.Key == "b1568"); Is("copies", two.Copies.Count, 2); Is("MONO's copy first", two.Now.Dir, sky + @"\B"); Is("its MONO", two.Now.Has, "0.0.9"); Is("colour", two.Now.Main, "9236ff");
        Is("closed", rows[1].Now.Closed, true); Is("open", two.Now.Closed, false); Is("name", rows[1].Now.Name, "2026.3.2p1"); Is("not by engine", V.Find("a2022.3.22f1 9.2021.1.1-123-x 2018.4.4p4-689-q").Groups[2].Value, "689");
        l.Choose(two, two.Copies[1]); l = new Library(home, neb); foreach (var v in l.All) v.Look(); Is("again", l.All.Count, 6); Is("chosen copy kept", l.Rows().First(r => r.Key == "b1568").Now.Id, "m327777490872210678");

        foreach (var b in new[] { 689, 1201, 1568 }) Is("packed " + b, System.Version.TryParse(Edition.For(b).Packed ?? "", out _), true); Is("none for 1902", Edition.For(1902), null);
        Put(neb + @"\tools\melon75\MelonLoader\net6\MelonLoader.dll", "ml75"); Put(neb + @"\tools\melon75\MelonLoader\Dependencies\x.dll", "x"); Put(neb + @"\tools\melon75\winhttp.dll", "gate75");
        Put(neb + @"\tools\melon54\MelonLoader\MelonLoader.dll", "ml54"); Put(neb + @"\tools\melon54\version.dll", "gate54");
        var j = new Job(); var m = l.All.First(v => v.Id == "m327777490872210678");
        Is("MONO first", Fails(() => MonoSwitcher.Game.Start(m)), "MONO isn't in this one yet.");
        m.Edition.Put(l, m, j);
        Is("in", Files.Hash(File.ReadAllBytes(m.In(@"Mods\Mono2025.dll"))), Files.Hash(Edition.Resource("Mono2025.dll"))); Is("has", m.Has, m.Edition.Packed);
        Is("redirect out", File.Exists(m.In(@"Mods\NebulaRedirect.dll")), false); Is("redirect kept", Text(m.In(@"Mods.off\NebulaRedirect.dll")), "redirect"); Is("other mod stays", Text(m.In(@"Mods\Other.dll")), "other");
        Is("server", Text(m.In(@"UserData\LegacyEndpoint.txt")), "https://server"); Is("loader", Text(m.In(@"MelonLoader\net6\MelonLoader.dll")), "ml75"); Is("gate", Text(m.In("winhttp.dll")), "gate75");
        var stamp = File.GetLastWriteTimeUtc(m.In(@"Mods\Mono2025.dll")); Thread.Sleep(30); m.Edition.Put(l, m, j); Is("nothing twice", File.GetLastWriteTimeUtc(m.In(@"Mods\Mono2025.dll")), stamp);
        Put(m.In(@"Mods\Mono2025.dll"), "MONO 2025\u000599.0.0\u0005Penny"); m.Look(); m.Edition.Put(l, m, j); Is("newer stays", m.Has, "99.0.0"); Is("own stays own", Text(m.In(@"UserData\LegacyEndpoint.txt")), "https://server");
        var o = l.All.First(v => v.Build == 1201); o.Edition.Put(l, o, j); Is("2022 gate", Text(o.In("winhttp.dll")), "gate54"); Is("2022 has", o.Has, "7.10.0");
        var e = l.All.First(v => v.Build == 689); e.Edition.Put(l, e, j); Is("2018 as plugin", File.Exists(e.In(@"Plugins\Mono2018.dll")), true);
        using (File.Open(e.In(@"Plugins\Mono2018.dll"), FileMode.Open, FileAccess.Read, FileShare.Read)) { e.Has = null; Is("game open", Fails(() => e.Edition.Put(l, e, j)).StartsWith("The files couldn't"), true); }

        o.Mono = true; o.Vr = false; Is("args 2022", MonoSwitcher.Game.Args(o), "--no-vr --melonloader.hideconsole"); o.Vr = true; o.Mono = false; Is("args off", MonoSwitcher.Game.Args(o), "--no-mods"); m.Mono = true; Is("args 2025", MonoSwitcher.Game.Args(m), "--no-vr");
        var x = l.All.First(v => v.Build == 1902); Is("1902", MonoSwitcher.Game.Will(x), MonoSwitcher.Game.How.Plain);

        Put(neb + @"\tools\DepotDownloader\DepotDownloader.exe", ""); File.Copy(a[1], neb + @"\tools\DepotDownloader\DepotDownloader.exe", true);
        l = new Library(t + @"\home2", t + @"\neb2"); Directory.CreateDirectory(t + @"\home2\tools\DepotDownloader"); File.Copy(a[1], t + @"\home2\tools\DepotDownloader\DepotDownloader.exe", true); Is("empty at first", l.All.Count, 0);
        Is("short number", Fails(() => l.Add("123")), "A manifest number has 15 to 20 digits."); var one = l.Add(" manifest 1831754904438111685 "); Is("number", one.Manifest, "1831754904438111685"); Is("same twice", l.Add("1831754904438111685"), one);
        Code seen = null; double most = -1; Func<V, string> get = v => { var k = new Job { Of = v }; var w = Task.Run(() => Fails(() => Steam.Download(l, v, k))); while (!w.Wait(10)) { seen = k.Code ?? seen; most = Math.Max(most, k.Percent); } return w.Result + "/" + k.Done; };
        Is("first", get(one), "nothing/Downloaded 61 MB"); Is("code", seen != null && seen.Side == 25, true); Is("code right", seen != null && Enumerable.Range(0, 625).All(i => seen.Dark[i] == (i % 25 > 0 && i / 25 > 0 && i % 25 * (i / 25) % 3 == 0)), true);
        Is("percent", most > 50, true); Is("signed in", l.Account, "owner"); Is("build known", one.Build, 1207); Is("whole", one.Ready && !one.Partial, true); Put(one.In(@"UserData\mine.txt"), "mine");
        var next = l.Add("2831754904438111685"); seen = null; Is("second", get(next), "nothing/Downloaded 61 MB"); Is("no code again", seen, null);
        l.Measure(); Is("sizes", next.Size > 6000000 && next.Alone < 700000, true); Is("settings not shared", File.Exists(next.In(@"UserData\mine.txt")), false); Is("first still right", File.ReadAllBytes(one.In(@"VRChat_Data\part10"))[0], (byte)('1' + 10));
        l.Account = "expired"; seen = null; var third = l.Add("3831754904438111685"); Is("signs in again", get(third), "nothing/Downloaded 61 MB"); Is("wide code", seen != null && seen.Dark[3 * 25 + 1], true); Is("comma", third.Build, 1568);
        Is("gone from Steam", get(l.Add("111111111111111")), "Steam doesn't hand out this version any more, or the number isn't right./"); Is("partly", l.All.Last().Partial || new Func<bool>(() => { l.All.Last().Look(); return l.All.Last().Partial; })(), true);
        var slow = l.Add("9831754904438111685"); var sj = new Job { Of = slow }; var st = Task.Run(() => Fails(() => Steam.Download(l, slow, sj))); Thread.Sleep(1500); sj.Stop = true; Is("stop", st.Wait(6000) ? st.Result : "went on", "stopped"); slow.Look(); Is("stopped is partial", slow.Partial, true); Is("goes on", get(slow), "nothing/Downloaded 61 MB");
        Is("others unharmed", File.ReadAllBytes(next.In(@"VRChat_Data\part10"))[0], (byte)('2' + 10));
        l.Remove(one); Is("deleted", Directory.Exists(one.Dir), false); Is("shared file lives on", File.ReadAllBytes(next.In(@"VRChat_Data\part1")).Length, 300000);
        var mine = l.Adopt(sky + @"\C"); l.Remove(mine); Is("own folder stays", File.Exists(sky + @"\C\VRChat.exe"), true); Is("no game", Fails(() => l.Adopt(sky)), "There's no VRChat.exe in that folder.");
        Put(t + @"\home2\library\m4831754904438111685\notes.txt", "mine"); var full = l.Add("4831754904438111685"); Is("not over something else", get(full).StartsWith("There's something else in"), true); Is("it's still there", Text(full.In("notes.txt")), "mine");
        Is("evil package", Fails(() => { var z = new MemoryStream(); using (var y = new System.IO.Compression.ZipArchive(z, System.IO.Compression.ZipArchiveMode.Create, true)) using (var w = y.CreateEntry("../out.txt").Open()) w.WriteByte(1); Tool.Unpack(z.ToArray(), t + @"\zip"); }), "That package isn't right, so it wasn't used."); Is("nothing outside", File.Exists(t + @"\out.txt"), false);
        Console.WriteLine(good + " right, " + bad + " wrong"); return bad;
    }
}
