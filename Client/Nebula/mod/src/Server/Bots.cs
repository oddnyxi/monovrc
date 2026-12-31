// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using MelonLoader.TinyJSON;

namespace NebulaLoader
{
    public static class Bots
    {
        public static volatile string State = "Off";
        public static volatile bool On;
        public static volatile int Total, Running, InWorld;
        public static volatile bool Follow;
        public static readonly HashSet<string> Mine = new HashSet<string>();

        public sealed class One
        {
            public string Id, Name;
            public bool Active, InWorld;

            public string About
            {
                get
                {
                    return InWorld ? "In a world" : Active ? "Signed in" : "Off";
                }
            }
        }

        public static volatile One[] List = new One[0];
        public static volatile int Version;

        public static Action<string> Tell = delegate
        {
        };

        static volatile bool stop, watched;
        static int port;
        static long since;
        static Thread loop;

        static readonly System.Collections.Concurrent.ConcurrentQueue<string> coming =
            new System.Collections.Concurrent.ConcurrentQueue<string>();

        static readonly AutoResetEvent wake = new AutoResetEvent(false);

        static string Note
        {
            get
            {
                return Environment.GetEnvironmentVariable("NEBULA_BOTS_NOTE")
                    ?? Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NebulaBots",
                        "panel.json");
            }
        }

        const string NotStaff = "Only moderators and admins can run bots";
        static volatile bool staff;
        static volatile string owner, server, home;
        static NebulaLocal.Core.BotManager engine;
        static IDisposable claim;
        static volatile bool begun;
        static int tries;

        public static void Me(bool isStaff, string key, string root)
        {
            bool off = staff && !isStaff;
            staff = isStaff;
            owner = key;
            if (server != root)
            {
                server = root;
                off = true;
            }

            if (off)
            {
                quit = true;
                wake.Set();
            }

            if (isStaff && !begun)
                Begin();
        }

        public static Func<string, string, Dictionary<string, string>, string,
        System.Threading.Tasks.Task<ValueTuple<int, string, string>>> Through;

        static volatile bool quit;

        public static bool Allowed
        {
            get
            {
                return staff;
            }
        }

        static void Begin()
        {
            begun = true;
            loop = new Thread(Loop) { IsBackground = true, Name = "Nebula Bots" };
            loop.Start();
        }

        public static void Stop()
        {
            stop = true;
            wake.Set();
            if (engine != null)
                try
                {
                    engine.StopAll();
                }
                catch (Exception)
                {
                }
        }

        static bool Engine()
        {
            if (engine != null)
                return true;
            if (!staff || server == null)
                return false;
            claim = NebulaLocal.Core.BotManager.Claim(null);
            if (claim == null)
                return false;
            NebulaLocal.Core.BotManager.InGame = true;
            NebulaLocal.Core.LocalApi.Through = Through;
            var u = new Uri(server);
            bool here = u.IsLoopback;
            engine = new NebulaLocal.Core.BotManager(null, here ? "" : u.Authority, true)
            {
                Owner = () => staff ? owner : null
            };
            if (here)
            {
                engine.Host = u.Host;
                engine.ApiPort = u.Port;
                var p = home;
                int port;
                if (p != null && int.TryParse(p.Substring(p.LastIndexOf(':') + 1), out port))
                    engine.PhotonPort = port;
            }

            engine.OnLine += (level, text) =>
            {
                if (level == "warn" || level == "error")
                    Tell(text);
                else if (level == "success" && !text.StartsWith("["))
                    Tell(text);
            };
            MelonLoader.MelonLogger.Msg("Bots are ready, inside the game.");
            return true;
        }

        public static void Photon(string address)
        {
            home = address;
        }

        static void Close()
        {
            quit = false;
            if (engine != null)
            {
                engine.StopAll();
                engine = null;
            }

            if (claim != null)
            {
                claim.Dispose();
                claim = null;
            }

            Lost();
            State = staff ? "Off" : NotStaff;
        }

        static void Look()
        {
            var r = JSON.Load(engine.Snapshot().GetRawText());
            On = true;
            foreach (var k in new[] { "accounts", "swarm" })
                if (Has(r, k))
                    Read(r[k], false);
            Count();
        }

        static void Count()
        {
            State = Total == 0
                ? "No bots yet"
                : InWorld > 0
                ? InWorld + " of " + Total + " in a world"
                : Running > 0
                ? Running + " of " + Total + " signed in"
                : Total + (Total == 1 ? " bot, off" : " bots, all off");
        }

        public static bool Watched
        {
            get
            {
                return watched;
            }

            set
            {
                if (value && !watched)
                    wake.Set();
                watched = value;
            }
        }

        static System.Threading.Tasks.Task quick = System.Threading.Tasks.Task.CompletedTask;

        static System.Threading.Tasks.Task Run(System.Text.Json.JsonElement j)
        {
            var e = engine;
            return e == null ? System.Threading.Tasks.Task.CompletedTask : e.HandleAsync(j);
        }

        static void Loop()
        {
            while (!stop)
            {
                try
                {
                    if (quit)
                        Close();
                    if (Engine())
                    {
                        string body;
                        while (coming.TryDequeue(out body))
                        {
                            var j = System.Text.Json.JsonDocument.Parse(body).RootElement;
                            if (body.StartsWith("{\"cmd\":\"sound") || body.StartsWith("{\"cmd\":\"mimic"))
                                quick = quick.ContinueWith(_ => Run(j).Wait());
                            else
                                System.Threading.Tasks.Task.Run(() => Run(j));
                        }

                        Look();
                    }
                    else if (staff)
                    {
                        string body;
                        while (coming.TryDequeue(out body))
                            try
                            {
                                Http("POST", "/bridge", body);
                            }
                            catch (Exception e)
                            {
                                Tell("The bots didn't answer: " + e.Message);
                            }

                        try
                        {
                            Pull();
                        }
                        catch (Exception)
                        {
                            Lost();
                        }
                    }
                }
                catch (Exception e)
                {
                    if (tries++ < 4)
                        MelonLoader.MelonLogger.Error("Bots: " + e);
                }

                wake.WaitOne(watched ? 500 : 3000);
            }
        }

        static void Lost()
        {
            On = false;
            since = 0;
            port = 0;
            Total = Running = InWorld = 0;
            lock (Mine)
                Mine.Clear();
            List = new One[0];
            Copy = new Copying();
            looping = fast = false;
            Version++;
            State = "Off";
        }

        static void Pull()
        {
            if (port == 0)
            {
                int p = 8090;
                if (File.Exists(Note))
                {
                    var n = JSON.Load(File.ReadAllText(Note));
                    int.TryParse(Get(n, "port"), NumberStyles.Integer, CultureInfo.InvariantCulture, out p);
                }

                if (p < 1 || p > 65535)
                {
                    Lost();
                    return;
                }

                port = p;
            }

            var r = JSON.Load(Http("GET", "/bridge/pull?since=" + since, null));
            since = long.Parse(Get(r, "seq"), CultureInfo.InvariantCulture);
            bool first = !On;
            On = true;
            foreach (var m in Items(r, "msgs"))
                Read(m, first);
            Count();
        }

        static void Read(Variant m, bool first)
        {
            switch (Get(m, "type") ?? Get(m, "cmd"))
            {
                case "accounts":
                {
                    var l = Items(m, "list").ToArray();
                    Total = l.Length;
                    Running = l.Count(x => Yes(x, "active"));
                    InWorld = l.Count(x => Yes(x, "inRoom"));
                    lock (Mine)
                    {
                        Mine.Clear();
                        foreach (var x in l)
                            Mine.Add(Get(x, "userId"));
                    }

                    var now = l.Select(
                        x => new One {
                            Id = Get(x, "userId"), Name = Text.OneLine(Get(x, "displayName"), 24),
                            Active = Yes(x, "active"), InWorld = Yes(x, "inRoom")
                        }).ToArray();
                    if (!now.Select(x => x.Id + x.About).SequenceEqual(List.Select(x => x.Id + x.About)))
                    {
                        List = now;
                        Version++;
                    }

                    break;
                }

                case "swarm":
                    Follow = Yes(m, "follow");
                    if (Has(m, "sound") && Environment.TickCount - loopSet > 2000)
                        looping = Yes(m["sound"], "on");
                    break;
                case "notify":
                    if (!first && (Get(m, "level") == "warn" || Get(m, "level") == "error"))
                        Tell(Get(m, "title") + (string.IsNullOrEmpty(Get(m, "text")) ? "" : ": " + Get(m, "text")));
                    break;
            }
        }

        public sealed class Copying
        {
            public string Whose = "", Name = "";
            public bool Body, Trail, Voice, Echo, Emoji, Chat, Avatar;
            public float Delay;
            public int Voices = 1;
        }

        public static volatile Copying Copy = new Copying();
        public static NebulaLocal.Core.Sound Sound = new NebulaLocal.Core.Sound();
        public static volatile int Speakers = 1;
        static volatile bool looping, fast;
        static volatile int loopSet;

        public static bool Looping
        {
            get
            {
                return looping;
            }
        }

        public static bool Fast
        {
            get
            {
                return fast;
            }
        }

        public static void SendCopy()
        {
            var c = Copy;
            Send(
                "mimic", "target", c.Whose, "body", c.Body || c.Trail, "trail", c.Trail, "voice", c.Voice, "echo",
                c.Echo, "emoji", c.Emoji, "chat", c.Chat, "avatar", c.Avatar, "delay", c.Delay, "voices", c.Voices);
        }

        public static void SendSound()
        {
            var s = Sound;
            Send(
                "sound", "shape", s.Shape, "pitch", (float)s.Pitch, "volume", (float)s.Volume, "seconds",
                (float)s.Seconds, "slide", (float)s.Slide, "wobble", (float)s.Wobble, "wobbleRate", (float)s.WobbleRate,
                "robot", (float)s.Robot, "crush", (float)s.Crush, "grit", (float)s.Grit, "echo", (float)s.Echo, "chop",
                (float)s.Chop);
        }

        public static void Loop(bool on)
        {
            if (on && InWorld == 0)
            {
                Tell("Bring a bot into the world first");
                return;
            }

            looping = on;
            loopSet = Environment.TickCount;
            Send("soundLoop", "on", on, "voices", Speakers);
        }

        public static void SetFast(bool on)
        {
            fast = on;
            Send("fast", "on", on);
        }

        static bool Has(Variant v, string k)
        {
            var o = v as ProxyObject;
            Variant x;
            return o != null && o.TryGetValue(k, out x) && x != null;
        }

        static string Get(Variant v, string k)
        {
            return Has(v, k) ? v[k].ToString(CultureInfo.InvariantCulture) : null;
        }

        static bool Yes(Variant v, string k)
        {
            return string.Equals(Get(v, k), "true", StringComparison.OrdinalIgnoreCase);
        }

        static IEnumerable<Variant> Items(Variant v, string k)
        {
            return Has(v, k) && v[k] is ProxyArray ? (IEnumerable<Variant>)(ProxyArray)v[k] : new Variant[0];
        }

        static string Http(string method, string path, string body)
        {
            var q = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + path);
            q.Method = method;
            q.Proxy = null;
            q.Timeout = q.ReadWriteTimeout = 3000;
            q.AllowAutoRedirect = false;
            q.KeepAlive = false;
            if (body != null)
            {
                var b = Encoding.UTF8.GetBytes(body);
                q.ContentType = "application/json";
                q.ContentLength = b.Length;
                using (var s = q.GetRequestStream())
                    s.Write(b, 0, b.Length);
            }

            using (var a = (HttpWebResponse)q.GetResponse())
            using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8))
                return s.ReadToEnd();
        }

        public static void Send(string cmd, params object[] more)
        {
            var b = new StringBuilder("{\"cmd\":").Append(Quote(cmd));
            bool ids = false;
            for (int i = 0; i + 1 < more.Length; i += 2)
            {
                ids |= (string)more[i] == "ids";
                b.Append(',').Append(Quote((string)more[i])).Append(':').Append(Value(more[i + 1]));
            }

            if (!ids)
                b.Append(",\"ids\":[]");
            b.Append('}');
            var body = b.ToString();
            if (!staff)
            {
                Tell(NotStaff);
                return;
            }

            if (!On)
            {
                Tell("The bots are still starting. Try again in a moment");
                return;
            }

            coming.Enqueue(body);
            wake.Set();
        }

        public static void Remove(params string[] ids)
        {
            if (ids.Length == 0)
            {
                Tell("There are no bots to remove");
                return;
            }

            Send("removeMany", "ids", ids);
        }

        public static string[] Spare(int n)
        {
            return List.Reverse().OrderBy(b => b.InWorld ? 2 : b.Active ? 1 : 0).Take(n).Select(b => b.Id).ToArray();
        }

        static string Value(object v)
        {
            var many = v as string[];
            if (many != null)
                return "[" + string.Join(",", many.Select(Quote).ToArray()) + "]";
            return v is bool
                ? ((bool)v ? "true" : "false")
                : v is int || v is float || v is double
                ? Convert.ToString(v, CultureInfo.InvariantCulture)
                : Quote(v as string ?? "");
        }

        static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            foreach (var c in s)
                if (c == '"' || c == '\\')
                    b.Append('\\').Append(c);
                else if (c < ' ' || c > '~')
                    b.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    b.Append(c);
            return b.Append('"').ToString();
        }
    }
}
