using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Mono.Player
{
    sealed class Sight
    {
        private readonly string _dir;
        public static string Cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow\VRChat\VRChat\Cache-WindowsPlayer");
        public Action<string> Tell = _ => { };
        public Func<string, Task<string>> Ask;
        public string World { get; private set; }
        private string _for = "";

        public Sight(string home)
        {
            _dir = Path.Combine(home, "places");
            Directory.CreateDirectory(_dir);
        }

        private string Cached(string json)
        {
            foreach (var id in Regex.Matches(json, @"file_[0-9a-fA-F-]{36}").Select(m => m.Value).Distinct())
                foreach (var name in new[] { id, id.ToLowerInvariant() }.Distinct())
                {
                    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..16];
                    var d = new DirectoryInfo(Path.Combine(Cache, hash));
                    if (!d.Exists)
                        continue;
                    var f = d.GetDirectories().Select(x => new FileInfo(Path.Combine(x.FullName, "__data"))).Where(x => x.Exists).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
                    if (f != null)
                        return f.FullName;
                }

            return null;
        }

        private string Latest(DateTime since) => !Directory.Exists(Cache) ? null
            : new DirectoryInfo(Cache).GetDirectories().SelectMany(d => d.GetDirectories())
                .Select(d => (info: new FileInfo(Path.Combine(d.FullName, "__info")), data: new FileInfo(Path.Combine(d.FullName, "__data"))))
                .Where(x => x.info.Exists && x.data.Exists && x.info.LastWriteTimeUtc > since)
                .OrderByDescending(x => x.data.Length).FirstOrDefault().data?.FullName;

        private async Task<(string place, string about)> Made(string data)
        {
            var key = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(data)))[..8] + "-" + new FileInfo(data).Length;
            var place = Path.Combine(_dir, key);
            if (File.Exists(place + ".about") && File.Exists(place + ".seen") && File.Exists(place + ".things") && File.Exists(place + ".off") && File.Exists(place + ".spawn"))
                return (place, File.ReadAllText(place + ".about"));
            foreach (var old in new DirectoryInfo(_dir).GetFiles("*.about").OrderByDescending(x => x.LastWriteTimeUtc).Skip(7))
                foreach (var f in Directory.GetFiles(_dir, Path.GetFileNameWithoutExtension(old.Name) + ".*"))
                    File.Delete(f);
            var about = await Run(180, "--read", data, place);
            File.WriteAllText(place + ".about", about);
            return (place, about);
        }

        public async Task<Ground> Arrive(string world, DateTime since)
        {
            _for = world;
            World = null;
            for (int i = 0; i < 24 && _for == world; i++)
            {
                try
                {
                    string how = "by its number", data = Cached(await Ask("/worlds/" + world));
                    if (data == null && i >= 3)
                        (how, data) = ("as the last one the game opened", Latest(since));
                    if (data != null)
                    {
                        var clock = Stopwatch.StartNew();
                        var (place, about) = await Made(data);
                        var x = about.Split('\t');
                        if (x[0] != "world")
                            throw new Exception("that file is no world");
                        if (_for != world)
                            return null;
                        World = place;
                        Tell($"I can see this world ({how}): {x[1]} solid and {x[2]} visible triangles, {x[3]} pictures, {clock.Elapsed.TotalSeconds:0.0} s" + (x[5] != "" ? "; not: " + x[5] : ""));
                        return Ground.Load(place + ".solid");
                    }
                }
                catch (Exception e)
                {
                    Tell("couldn't see the world: " + e.Message);
                    if (i > 5)
                        return null;
                }

                await Task.Delay(5000);
            }

            if (_for == world)
                Tell("couldn't see the world: its file isn't on this PC");
            return null;
        }

        private static string S(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);

        public static string View(Vector3 eye, Vector3 at, float wide, int w, int h, IEnumerable<string> lines = null) =>
            string.Join(";", new[] { string.Join(",", new[] { eye.X, eye.Y, eye.Z, at.X, at.Y, at.Z, wide, w, h }.Select(S)) }.Concat(lines ?? Array.Empty<string>()));

        public static IEnumerable<string> Figure(Func<B, Vector3> p, Vector3 color)
        {
            string L(Vector3 a, Vector3 b, float r) => string.Join(",", new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z, r, color.X, color.Y, color.Z }.Select(S));
            foreach (var (a, b, r) in new[]
                     {
                         (B.Hips, B.Chest, .11f), (B.Chest, B.Neck, .1f), (B.Head, B.Top, .09f),
                         (B.LThigh, B.LShin, .07f), (B.LShin, B.LFoot, .05f), (B.LFoot, B.LToe, .04f), (B.RThigh, B.RShin, .07f), (B.RShin, B.RFoot, .05f), (B.RFoot, B.RToe, .04f),
                         (B.LArm, B.LFore, .045f), (B.LFore, B.LHand, .04f), (B.LHand, B.LTip, .035f), (B.RArm, B.RFore, .045f), (B.RFore, B.RHand, .04f), (B.RHand, B.RTip, .035f)
                     })
                yield return L(p(a), p(b), r);
        }

        public async Task<string> Draw(string png, params string[] views)
        {
            if (World == null)
                throw new Exception("I don't know this world yet");
            return await Run(60, new[] { "--draw", World, png }.Concat(views).ToArray());
        }

        public async Task<string> Portrait(string avatar, string png)
        {
            var data = Cached(await Ask("/avatars/" + avatar)) ?? throw new Exception("that avatar's file isn't on this PC");
            var (place, about) = await Made(data);
            var n = about.Split('\t')[4].Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            var mid = new Vector3((n[0] + n[3]) / 2, (n[1] + n[4]) / 2, (n[2] + n[5]) / 2);
            float far = Math.Max(n[4] - n[1], (n[3] - n[0]) * .8f) * 1.45f;
            await Run(60, new[] { "--draw", place, png }.Concat(new[] { new Vector3(0, .1f, 1), new Vector3(1, .1f, .25f), new Vector3(0, .1f, -1) }
                .Select(d => View(mid + d * far, mid, 45, 560, 700))).ToArray());
            return about.Replace('\t', ' ');
        }

        private static async Task<string> Run(int seconds, params string[] a)
        {
            var i = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
            foreach (var x in a)
                i.ArgumentList.Add(x);
            using var p = Process.Start(i);
            try
            {
                p.PriorityClass = ProcessPriorityClass.BelowNormal;
            }
            catch (InvalidOperationException)
            {
            }

            Task<string> o = p.StandardOutput.ReadToEndAsync(), e = p.StandardError.ReadToEndAsync();
            var end = p.WaitForExitAsync();
            if (await Task.WhenAny(end, Task.Delay(seconds * 1000)) != end)
            {
                p.Kill();
                throw new Exception("it took too long");
            }

            if (p.ExitCode != 0)
                throw new Exception((await e).Trim() is { Length: > 0 } s ? s : "it stopped with " + p.ExitCode);
            return (await o).Trim('\r', '\n');
        }
    }
}
