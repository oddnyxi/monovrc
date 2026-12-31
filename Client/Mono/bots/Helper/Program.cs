// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MonoVRC;
using NebulaLocal.Core;

namespace MonoBots
{
    static class Line
    {
        static StreamWriter to;
        static readonly object gate = new object();

        internal static void Open(Stream s)
        {
            to = new StreamWriter(s, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        }

        internal static void Say(params string[] parts)
        {
            lock (gate)
                try
                {
                    to?.WriteLine(string.Join("\t", parts.Select(p => (p ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '))));
                }
                catch (IOException)
                {
                }
        }
    }

    static class Program
    {
        static readonly HttpClient web = new HttpClient(new HttpClientHandler { UseCookies = false, UseProxy = false, AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(10) };

        static volatile string key, api = "";
        static volatile bool staff, known;
        static readonly ClipWay way = new ClipWay();

        static int Main()
        {
            int port;
            var secret = Environment.GetEnvironmentVariable("MONO_BOTS_SECRET");
            if (!int.TryParse(Environment.GetEnvironmentVariable("MONO_BOTS_PORT"), out port) || string.IsNullOrEmpty(secret))
                return 2;
            Dialect.Speaks = Game.V2018;
            var line = new TcpClient { NoDelay = true };
            line.Connect(IPAddress.Loopback, port);
            var s = line.GetStream();
            Line.Open(s);
            Line.Say(secret);
            Bots.Tell = t => Line.Say("say", t);
            var end = new ManualResetEvent(false);
            new Thread(() => Tick(end)) { IsBackground = true }.Start();
            try
            {
                var read = new StreamReader(s, new UTF8Encoding(false));
                for (string l = read.ReadLine(); l != null; l = read.ReadLine())
                    try
                    {
                        Hear(l.Split('\t'));
                    }
                    catch (Exception e)
                    {
                        Line.Say("log", "that didn't work: " + e.Message);
                    }
            }
            catch (IOException)
            {
            }

            end.Set();
            Bots.Stop();
            Thread.Sleep(600);
            return 0;
        }

        static void Hear(string[] m)
        {
            switch (m[0])
            {
                case "me" when m.Length > 3:
                    if (key != (m[1] == "" ? null : m[1]) || api != m[2])
                        staff = known = false;
                    key = m[1] == "" ? null : m[1];
                    api = m[2];
                    Bots.Photon(m[3]);
                    break;
                case "do" when m.Length > 2:
                    Bots.Post(m[1], m[2]);
                    break;
                case "come" when m.Length > 2:
                    Bots.Come(m[1], m[2]);
                    break;
                case "clip" when m.Length > 5:
                    way.Loop = m[3] == "1";
                    way.Speed = Number(m[4], 1);
                    way.Strength = Number(m[5], 1);
                    Play(m[1], m[2] == "1");
                    break;
                case "watch" when m.Length > 1:
                    Bots.Watched = m[1] == "1";
                    break;
            }
        }

        static double Number(string s, double or)
        {
            double v;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : or;
        }

        static string had;
        static Clip clip;
        static Track song;

        static void Play(string file, bool sing)
        {
            if (file == "")
            {
                Bots.PlayClip(null, way);
                return;
            }

            if (had != file)
            {
                Line.Say("say", "Reading " + Path.GetFileNameWithoutExtension(file));
                clip = Clip.Load(file);
                had = file;
                song = null;
                var tune = Track.FileFor(file);
                try
                {
                    if (tune != null)
                        song = Track.Load(tune);
                }
                catch (Exception e)
                {
                    Line.Say("say", "Its song can't be played: " + e.Message);
                }
            }

            Bots.PlayClip(clip, way, sing ? song : null);
        }

        static void Tick(WaitHandle end)
        {
            var was = new Dictionary<string, string>();
            DateTime asked = DateTime.MinValue;
            do
                try
                {
                    var mine = key;
                    if (mine == null)
                        staff = false;
                    else if (!known || DateTime.UtcNow - asked > TimeSpan.FromSeconds(60))
                    {
                        asked = DateTime.UtcNow;
                        Ask(mine);
                    }

                    if (api != "")
                        Bots.Me(staff, key, api);
                    New(was, "state", staff ? "1" : known ? "0" : "", Bots.Elsewhere ? "elsewhere" : Bots.On ? "on" : "starting", Bots.State, Bots.Follow ? "1" : "0",
                        Bots.Moving == null ? "" : Bots.Moving.Name);
                    New(was, "bots", string.Join("|", Bots.List.Select(b => b.Id + "|" + b.Name + "|" + (b.InWorld ? 2 : b.Active ? 1 : 0))));
                    var now = Bots.Song;
                    New(was, "song", now == null ? "" : now.Name, now != null && now.Paused ? "1" : "0");
                }
                catch (Exception e)
                {
                    New(was, "log", e.GetBaseException().Message);
                }
            while (!end.WaitOne(500));
        }

        static void New(Dictionary<string, string> was, params string[] parts)
        {
            var all = string.Join("\t", parts);
            string old;
            if (was.TryGetValue(parts[0], out old) && old == all)
                return;
            was[parts[0]] = all;
            Line.Say(parts);
        }

        static void Ask(string mine)
        {
            using (var ask = new HttpRequestMessage(HttpMethod.Get, api + "/api/1/auth/user"))
            {
                ask.Headers.TryAddWithoutValidation("Cookie", "auth=" + mine);
                using (var got = web.SendAsync(ask).GetAwaiter().GetResult())
                {
                    if (!got.IsSuccessStatusCode)
                        return;
                    using (var d = JsonDocument.Parse(got.Content.ReadAsStringAsync().GetAwaiter().GetResult()))
                    {
                        JsonElement t;
                        var type = d.RootElement.TryGetProperty("developerType", out t) ? t.GetString() : null;
                        if (mine != key)
                            return;
                        staff = type == "internal" || type == "moderator";
                        known = true;
                    }
                }
            }
        }
    }
}
