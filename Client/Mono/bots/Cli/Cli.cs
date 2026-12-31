// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NebulaLocal.Core;

namespace NebulaLocal.Cli
{
    public sealed class Cli
    {
        private const string Help = @"
BOTS
  gen 5 [start]          make 5 bots with random names; 'start' puts them in a world too
  list                   your bots, numbered
  pick 1 3-5 | all       choose which bots the next commands are for
  start [1-3]            go into the world          stop [1-3]     come out, sign off
  remove 1-3 yes         delete saved bots
  login NAME             save an account you have   register NAME  make one with that name

GET THEM TO YOU
  join YOURNAME          they come to your instance (just 'join' next time)
  follow on | off        they come along when you change worlds
  world wrld_...:12345   go somewhere else          leave          leave the instance

CAMERAS (2022)
  cameras 3 heart rpm=6 radius=2 face=in    one native indicator per picked bot around actor 3
  cameras test                             offline packet checks
  cameras off                              hide picked indicators
  ring star sphere heart figure8            face=in|out|tangent|fixed
  radius rpm height phase spacing x z yaw pitch roll spin

MOVEMENT
  ring counter halo wheel helix atom figure8 galaxy wave pulse bounce swarm heart
  square star clover sphere tornado
  sides wings wall train tower grid arc stairs   follow   freeze
  shuffle 20             a new pattern every 20 seconds; shuffle off
  setup NAME | save NAME | list    a saved mix of movement and avatars
  mimic                  half on each side of you, copying your body
  set distance 4         also: speed, height, offset, step, face (in/out/same/ahead), copy (on/off)
  helix speed=8 offset=30  the same, in one go
  respawn   goto 3 (player number)   tp X Y Z

SOUND, PORTALS, CHAT
  play song.mp3          every bot, in sync         queue song.ogg
  skip   quiet   loop on | off   volume 80   resync   resync on | off
  portal                 around you, to your home world    portal clear
  portal The Hub         to a world by name or id          portal bots   at each bot
  say hello              avatar random | avtr_...   status active hi there
  rename Neon Cat        the picked bots, in the world too; several get numbers

OTHER
  status   players   friends   friend NAME   record on | off
  server ADDRESS | local   key BOTKEY   log quiet | normal
  wait 5                 pause, for scripts         quit
";

        private static readonly Dictionary<string, string> Alias = new()
        {
            ["?"] = "help",
            ["ls"] = "list",
            ["bots"] = "list",
            ["generate"] = "gen",
            ["select"] = "pick",
            ["joinme"] = "join",
            ["orbit"] = "ring",
            ["freeze"] = "hold",
            ["travel"] = "world",
            ["next"] = "skip",
            ["mute"] = "quiet",
            ["exit"] = "quit",
            ["q"] = "quit",
            ["chat"] = "say",
            ["me"] = "join",
            ["avatars"] = "avatar"
        };

        private static readonly string[] Names =
        {
            "help",
            "gen",
            "list",
            "pick",
            "start",
            "stop",
            "remove",
            "login",
            "register",
            "join",
            "follow",
            "world",
            "leave",
            "mimic",
            "set",
            "respawn",
            "goto",
            "tp",
            "play",
            "queue",
            "skip",
            "resync",
            "quiet",
            "loop",
            "volume",
            "portal",
            "say",
            "avatar",
            "shuffle",
            "setup",
            "status",
            "rename",
            "players",
            "friends",
            "friend",
            "record",
            "server",
            "key",
            "log",
            "wait",
            "quit"
        };

        private readonly BotManager _m;
        private readonly Screen _s = new();
        private readonly CancellationTokenSource _quit = new();
        private readonly HashSet<string> _picked = new();
        private double _volume = 1;
        private volatile bool _quietLog;
        private bool _failed;
        private string _style = "ring", _face = "in";
        private bool _copy;

        private readonly Dictionary<string, double> _n = new()
        {
            ["radius"] = 3,
            ["rpm"] = 4,
            ["height"] = 0,
            ["spacing"] = 0,
            ["step"] = 0
        };

        private Cli(BotManager m)
        {
            _m = m;
            m.OnLine += (level, text) =>
            {
                if (level is "error" or "warn")
                    _failed = true;
                else if (_quietLog && level != "chat")
                    return;
                _s.Print(text, level switch
                {
                    "success" => ConsoleColor.Green,
                    "error" => ConsoleColor.Red,
                    "warn" => ConsoleColor.Yellow,
                    "chat" => ConsoleColor.Magenta,
                    _ => null
                });
            };
            _s.Complete = typed => typed.Contains(' ') ? Array.Empty<string>() : Names.Concat(Patterns.Around)
                .Concat(Patterns.Beside)
                .Append("freeze")
                .OrderBy(x => x);
        }

        public static async Task<int> Main(string[] argv)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
            }

            string script = null, data = null, server = null;
            bool quiet = false;
            for (int i = 0; i < argv.Length; i++)
                switch (argv[i])
                {
                    case "-c" or "--run" when i + 1 < argv.Length:
                        script = argv[++i];
                        break;
                    case "--data" when i + 1 < argv.Length:
                        data = argv[++i];
                        break;
                    case "--server" when i + 1 < argv.Length:
                        server = argv[++i];
                        break;
                    case "--quiet":
                        quiet = true;
                        break;
                    default:
                        Console.WriteLine(
                            "nebula-bots [-c \"join NAME; ring\"] [--server ADDRESS] [--data FOLDER] [--quiet]\n\n  -c   run these commands, then stay on until Ctrl+C\n\nCommands:"
                            + Help);
                        return argv[i] is "-h" or "--help" ? 0 : 2;
                }

            using var mine = BotManager.Claim(data);
            if (mine == null)
            {
                Console.Error.WriteLine(
                    "Nebula Bots is already running (window or command line). Close it first: two copies would sign the same bots in twice.");
                return 3;
            }

            int apiPort = 8088, photonPort = 5055;
            if (server == "local")
                server = "";
            else if (server != null && server.StartsWith("local:"))
            {
                var p = server.Split(':');
                apiPort = int.Parse(p[1]);
                photonPort = int.Parse(p[2]);
                server = "";
            }

            var cli = new Cli(new BotManager(data, server, true) { ApiPort = apiPort, PhotonPort = photonPort })
            {
                _quietLog = quiet
            };
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cli.End();
            };
            using var term = OperatingSystem.IsWindows()
                ? null
                : PosixSignalRegistration.Create(PosixSignal.SIGTERM, c =>
            {
                c.Cancel = true;
                cli.End();
            });
            await cli.RunAsync(script);
            return script != null && cli._failed ? 1 : 0;
        }

        private int _ending;

        private void End()
        {
            if (Interlocked.Exchange(ref _ending, 1) == 1)
                return;
            _quit.Cancel();
            _m.StopAll();
            Thread.Sleep(500);
            Environment.Exit(0);
        }

        private async Task RunAsync(string script)
        {
            await _m.Ready;
            _s.Print(
                $"Nebula Bots, command line. {Accounts().Count} saved bot(s) for {_m.ServerName}. Type help for commands.");
            if (script != null)
                foreach (var line in Split(script))
                    if (!await Do(line))
                    {
                        End();
                        return;
                    }

            while (!_quit.IsCancellationRequested)
            {
                if (_s.Live)
                {
                    var l = Accounts();
                    int on = l.Count(a => a.GetProperty("inRoom").GetBoolean());
                    _s.Prompt = $"{on}/{l.Count}{(_picked.Count > 0 ? $" ({_picked.Count} picked)" : "")}> ";
                }

                var line = _s.Read();
                if (line == null)
                    break;
                if (!await Do(line))
                {
                    End();
                    return;
                }
            }

            if (script != null)
                await Task.Delay(Timeout.Infinite);
            End();
        }

        private static IEnumerable<string> Split(string s)
        {
            var b = new StringBuilder();
            bool q = false;
            foreach (var c in s)
            {
                if (c == '"')
                    q = !q;
                if (c == ';' && !q)
                {
                    yield return b.ToString();
                    b.Clear();
                }
                else
                    b.Append(c);
            }

            yield return b.ToString();
        }

        private JsonElement See() => _m.Snapshot();

        private List<JsonElement> Accounts() => See()
            .GetProperty("accounts")
            .GetProperty("list")
            .EnumerateArray()
            .ToList();

        private static string S(JsonElement e, string k) => e.TryGetProperty(k, out var v)
            && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : "";

        private List<string> Which(string text)
        {
            var l = Accounts();
            if (text.Trim().ToLowerInvariant() == "all")
                return l.Select(a => S(a, "userId")).ToList();
            var whole = l.FirstOrDefault(
                a => S(a, "displayName").Equals(Bare(text), StringComparison.OrdinalIgnoreCase));
            if (whole.ValueKind == JsonValueKind.Object)
                return new() { S(whole, "userId") };
            var ids = new List<string>();
            foreach (var w in text.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var r = w.Split('-');
                if (
                    r.Length <= 2
                        && int.TryParse(r[0], out int a)
                        && int.TryParse(r[^1], out int b)
                        && a >= 1
                        && b >= a
                        && b <= l.Count)
                {
                    ids.AddRange(l.Skip(a - 1).Take(b - a + 1).Select(x => S(x, "userId")));
                    continue;
                }

                var hit = l.FirstOrDefault(x => S(x, "displayName").Equals(w, StringComparison.OrdinalIgnoreCase));
                if (hit.ValueKind != JsonValueKind.Object)
                {
                    Oops($"no bot '{w}'; see list");
                    return null;
                }

                ids.Add(S(hit, "userId"));
            }

            return ids.Distinct().ToList();
        }

        private void Oops(string s)
        {
            _failed = true;
            _s.Print(s, ConsoleColor.Yellow);
        }

        private static string Bare(string s)
        {
            s = s.Trim();
            return s.Length > 1 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
        }

        private static double? Num(string s) => double.TryParse(
            s.TrimEnd('%'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
            out var d)
            && double.IsFinite(d)
            ? d
            : null;

        private Task Send(string cmd, Dictionary<string, object> more = null, List<string> ids = null)
        {
            var o = more ?? new();
            o["cmd"] = cmd;
            o["ids"] = ids ?? _picked.ToList();
            return _m.HandleAsync(JsonSerializer.SerializeToElement(o));
        }

        private static Dictionary<string, object> With(
            params (string, object)[] x) => x.ToDictionary(p => p.Item1, p => p.Item2);

        private Task Go()
        {
            var o = _n.ToDictionary(x => x.Key, x => (object)x.Value);
            o["style"] = _style;
            o["face"] = _face;
            o["copy"] = _copy;
            return Send("pattern", o);
        }

        private bool Set(string k, string v)
        {
            k = k.ToLowerInvariant();
            v = v.ToLowerInvariant();
            k = k switch
            {
                "distance" or "radius" => "radius",
                "speed" or "rpm" => "rpm",
                "offset" or "spacing" => "spacing",
                _ => k
            };
            if (k == "face" && v is "in" or "out" or "same" or "ahead")
            {
                _face = v;
                return true;
            }

            if (k == "copy" && v is "on" or "off")
            {
                _copy = v == "on";
                return true;
            }

            if (_n.ContainsKey(k) && Num(v)is double d)
            {
                _n[k] = d;
                return true;
            }

            Oops(
                $"can't set {k} to '{v}'. Try: distance, speed, height, offset or step with a number; face in/out/same/ahead; copy on/off");
            return false;
        }

        private async Task<bool> Do(string line)
        {
            line = line.Trim();
            if (line == "" || line[0] == '#')
                return true;
            int sp = line.IndexOf(' ');
            string name = (sp < 0 ? line : line[..sp]).ToLowerInvariant();
            string rest = sp < 0 ? "" : line[(sp + 1)..].Trim();
            name = Alias.GetValueOrDefault(name, name);
            var w = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool on = rest.ToLowerInvariant()is "on" or "yes";
            bool off = rest.ToLowerInvariant()is "off" or "no";
            try
            {
                if (
                    Patterns.Around.Contains(name)
                        || Patterns.Beside.Contains(name)
                        || name is "hold"
                        || name == "follow" && !on && !off)
                {
                    foreach (var x in w)
                    {
                        var kv = x.Split('=', 2);
                        if (kv.Length != 2)
                        {
                            Oops($"write options as name=value, like speed=8 (got '{x}')");
                            return true;
                        }

                        if (!Set(kv[0], kv[1]))
                            return true;
                    }

                    if (!w.Any(x => x.StartsWith("copy=")))
                        _copy = false;
                    _style = name;
                    await Go();
                    return true;
                }

                switch (name)
                {
                    case "cameras":
                    case "camera":
                    {
                        if (w.Length==1 && w[0]=="test") { _s.Print(CameraSelfTest.Run()); break; }
                        if (w.Length==1 && w[0]=="off") { await Send("cameras",With(("on",false))); break; }
                        if (w.Length<2 || !CameraPlan.Shapes.Contains(w[1]))
                        { Oops("cameras ACTOR ring|star|sphere|heart|figure8 [rpm=6 radius=2 face=in] or cameras off"); break; }
                        var options=With(("target",w[0]),("shape",w[1]),("on",true));
                        bool valid=true;
                        foreach (string arg in w.Skip(2))
                        {
                            var pair=arg.Split('=',2);
                            if(pair.Length!=2) { valid=false; break; }
                            if(pair[0]=="face" && CameraPlan.Faces.Contains(pair[1])) { options["face"]=pair[1]; continue; }
                            int idx=Array.IndexOf(CameraPlan.Keys,pair[0]);
                            var value=Num(pair[1]);
                            if(idx<0 || !value.HasValue || value.Value<CameraPlan.Min[idx] || value.Value>CameraPlan.Max[idx])
                            { valid=false; break; }
                            options[pair[0]]=value.Value;
                        }
                        if(valid) await Send("cameras",options);
                        else Oops("Invalid camera parameter or value. See help.");
                        break;
                    }
                    case "help":
                        _s.Print(Help.Trim('\r', '\n'));
                        break;
                    case "quit":
                        return false;
                    case "gen":
                    {
                        if (!(Num(w.FirstOrDefault() ?? "1")is double c && c is >= 1 and <= 20))
                        {
                            Oops("how many? 1 to 20, like: gen 5");
                            break;
                        }

                        await Send("generateAccount", With(("count", (int)c), ("autoLogin", w.Contains("start"))));
                        break;
                    }

                    case "list":
                        List();
                        break;
                    case "pick":
                    {
                        var ids = rest == "" ? new() : Which(rest);
                        if (ids == null)
                            break;
                        _picked.Clear();
                        if (rest.ToLowerInvariant() != "all")
                            _picked.UnionWith(ids);
                        _s.Print(
                            _picked.Count == 0
                                ? "commands now apply to every bot"
                                : $"commands now apply to {_picked.Count} bot(s); 'pick all' to undo");
                        break;
                    }

                    case "start":
                    case "stop":
                    {
                        var ids = rest == "" ? null : Which(rest);
                        if (rest != "" && ids == null)
                            break;
                        await Send(name + "Many", null, ids);
                        break;
                    }

                    case "remove":
                    {
                        bool sure = w.LastOrDefault() == "yes";
                        var ids = Which(string.Join(' ', sure ? w[..^1] : w));
                        if (ids == null)
                            break;
                        if (ids.Count == 0)
                        {
                            Oops("which ones? like: remove 1-3 yes");
                            break;
                        }

                        if (!sure)
                        {
                            Oops(
                                $"this deletes {ids.Count} saved bot(s) and their passwords. To do it: remove {rest} yes");
                            break;
                        }

                        await Send("removeMany", null, ids);
                        _picked.ExceptWith(ids);
                        break;
                    }

                    case "login":
                    case "register":
                    {
                        var user = Bare(rest);
                        if (user == "")
                        {
                            Oops($"{name} NAME");
                            break;
                        }

                        string pass;
                        if (_s.Live)
                        {
                            var was = _s.Prompt;
                            _s.Prompt = "password (hidden): ";
                            pass = _s.Read(true);
                            _s.Prompt = was;
                        }
                        else
                            pass = Console.ReadLine();
                        await Send(name, With(("user", user), ("pass", pass ?? "")));
                        break;
                    }

                    case "join":
                        await Send("joinMe", With(("who", Bare(rest))));
                        break;
                    case "follow":
                        await Send("follow", With(("on", on)));
                        _s.Print(on ? "they'll come along when you change worlds" : "they'll stay where they are");
                        break;
                    case "world":
                    {
                        var at = Bare(rest);
                        int c = at.IndexOf(':');
                        await Send(
                            c > 0 ? "joinDirect" : "travel",
                            With(("worldId", c > 0 ? at[..c] : at), ("instanceId", c > 0 ? at[(c + 1)..] : "")));
                        break;
                    }

                    case "leave":
                    case "respawn":
                        await Send(name);
                        break;
                    case "mimic":
                        _style = "sides";
                        _copy = true;
                        _face = "same";
                        _n["height"] = _n["step"] = 0;
                        await Go();
                        break;
                    case "set":
                        if (w.Length == 2 && Set(w[0], w[1]))
                            await Go();
                        else if (w.Length != 2)
                            _s.Print(
                                $"{(_style == "hold" ? "freeze" : _style)}: distance {_n["radius"]}, speed {_n["rpm"]}, height {_n["height"]}, offset {_n["spacing"]}, step {_n["step"]}, face {_face}, copy {(_copy ? "on" : "off")}");
                        break;
                    case "goto":
                    {
                        if (Num(rest)is double n)
                            await Send("teleportTo", With(("actor", (int)n)));
                        else
                            Oops("goto needs a number from 'players'");
                        break;
                    }

                    case "tp":
                    {
                        var p = w.Select(Num).ToArray();
                        if (p.Length == 3 && p.All(x => x != null))
                            await Send("teleportCoords", With(("x", p[0].Value), ("y", p[1].Value), ("z", p[2].Value)));
                        else
                            Oops("tp X Y Z, like: tp 0 1 5");
                        break;
                    }

                    case "play":
                    case "queue":
                        await Play(Bare(rest), name == "queue");
                        break;
                    case "skip":
                        await Send("voiceNext");
                        break;
                    case "resync":
                        if (on || off)
                            await Send("voiceSync", With(("on", on)));
                        else
                            await Send("voiceSync");
                        _s.Print(
                            off
                                ? "bots no longer re-sync by themselves"
                                : on
                                ? "bots re-sync every 20 seconds"
                                : "starting everyone together again");
                        break;
                    case "quiet":
                        await Send("voiceStop");
                        break;
                    case "loop":
                        if (!on && !off)
                        {
                            Oops("loop on, or loop off");
                            break;
                        }

                        await Send("voiceLoop", With(("on", on)));
                        _s.Print("loop " + (on ? "on" : "off"));
                        break;
                    case "volume":
                        if (Num(rest)is double v && v is >= 0 and <= 200)
                        {
                            _volume = v / 100;
                            _s.Print($"volume {v:0}% from the next song");
                        }
                        else
                            Oops("volume 0 to 200");
                        break;
                    case "portal":
                        if (rest == "clear")
                            await Send("portalClear");
                        else
                        {
                            bool each = rest == "bots" || rest.StartsWith("bots ");
                            await Send(
                                "portal", With(("where", each ? "bots" : "me"), ("to", Bare(each ? rest[4..] : rest))));
                        }

                        break;
                    case "say":
                        if (rest == "")
                            Oops("say what?");
                        else
                            await Send("chat", With(("text", Bare(rest))));
                        break;
                    case "avatar":
                        if (rest is "" or "random")
                            await Send("randomAvatars");
                        else
                            await Send("switchAvatar", With(("avatarId", rest)));
                        break;
                    case "shuffle":
                        if (off)
                        {
                            await Send("shuffle", With(("on", false)));
                            _s.Print("shuffle off");
                        }
                        else if (Num(rest == "" ? "20" : rest)is double sec)
                            await Send("shuffle", With(("on", true), ("every", (int)sec)));
                        else
                            Oops("shuffle how many seconds? or: shuffle off");
                        break;
                    case "setup":
                        if (rest is "" or "list")
                        {
                            var l = See()
                                .GetProperty("library")
                                .GetProperty("setups")
                                .EnumerateArray()
                                .Select(x => S(x, "name"))
                                .ToList();
                            _s.Print(
                                l.Count == 0 ? "no setups yet; make one with: setup save NAME" : string.Join("\n", l));
                        }
                        else if (rest.StartsWith("save "))
                            await Send("saveSetup", With(("name", Bare(rest[5..]))));
                        else
                            await Send("useSetup", With(("name", Bare(rest))));
                        break;
                    case "status":
                        if (rest == "")
                        {
                            Status();
                            break;
                        }

                        var kind = w[0].ToLowerInvariant() switch
                        {
                            "join" => "join me",
                            "ask" => "ask me",
                            "green" => "active",
                            "blue" => "join me",
                            "orange" => "ask me",
                            "red" => "busy",
                            var k => k
                        };
                        if (kind is not ("active" or "join me" or "ask me" or "busy"))
                        {
                            Oops("status active, join, ask or busy, then a message");
                            break;
                        }

                        await Send("setStatus", With(("status", kind), ("description", string.Join(' ', w.Skip(1)))));
                        break;
                    case "rename":
                        if (rest == "")
                            Oops("rename NAME");
                        else
                            await Send("rename", With(("name", Bare(rest))));
                        break;
                    case "players":
                        foreach (var p in See().GetProperty("players").GetProperty("list").EnumerateArray())
                            _s.Print(
                                $"{p.GetProperty("actor").GetInt32(), 4}  {S(p, "name"), -24} {(p.GetProperty("isLocal").GetBoolean() ? "bot" : "player"), -7} {p.GetProperty("x")}, {p.GetProperty("y")}, {p.GetProperty("z")}");
                        break;
                    case "friends":
                        await Send("apiGetFriends");
                        break;
                    case "friend":
                        if (rest == "")
                            Oops("friend NAME");
                        else
                            await Send("apiSendFriend", With(("userId", Bare(rest))));
                        break;
                    case "record":
                        if (!on && !off)
                        {
                            Oops("record on, or record off");
                            break;
                        }

                        if (on != See().GetProperty("swarm").GetProperty("recording").GetBoolean())
                            await Send("record", With(("on", on)));
                        if (off)
                            _s.Print("recordings are in " + Path.Combine(_m.DataDir, "recordings"));
                        break;
                    case "server":
                        if (rest == "")
                            _s.Print(_m.ServerName);
                        else
                            await Send("setServer", With(("server", rest == "local" ? "" : rest), ("key", "")));
                        break;
                    case "key":
                        if (rest == "")
                            Oops("key BOTKEY (from: nebula-vrc bot-key)");
                        else
                            await Send(
                                "setServer", With(("server", S(See().GetProperty("swarm"), "server")), ("key", rest)));
                        break;
                    case "log":
                        _quietLog = rest == "quiet";
                        _s.Print(_quietLog ? "only chat, warnings and errors from now on" : "showing everything");
                        break;
                    case "wait":
                        if (Num(rest)is double t && t is >= 0 and <= 86400)
                            await Task.Delay((int)(t * 1000), _quit.Token);
                        else
                            Oops("wait how many seconds?");
                        break;
                    default:
                        var near = Names.Concat(Patterns.Around)
                            .Concat(Patterns.Beside)
                            .Where(n => n.StartsWith(name))
                            .ToList();
                        Oops(
                            $"no command '{name}'" + (
                                near.Count > 0 ? "; did you mean " + string.Join(" or ", near) + "?" : "; type help"));
                        break;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Oops(e.Message);
            }

            return true;
        }

        private void List()
        {
            var l = Accounts();
            if (l.Count == 0)
            {
                _s.Print("no bots yet; make some with: gen 5");
                return;
            }

            for (int i = 0; i < l.Count; i++)
            {
                bool room = l[i].GetProperty("inRoom").GetBoolean();
                _s.Print(
                    $"{(_picked.Contains(S(l[i], "userId")) ? "*" : " ")}{i + 1, 3}  {S(l[i], "displayName"), -24} {(room ? S(l[i], "style") switch {"hold" => "frozen", "spawnring" => "circling spawn", var x => x} : l[i].GetProperty("active").GetBoolean() ? "not in a world" : "off")}",
                    room ? ConsoleColor.Green : null);
            }
        }

        private void Status()
        {
            var all = See();
            var s = all.GetProperty("status");
            var w = all.GetProperty("swarm");
            var l = Accounts();
            var tune = w.GetProperty("tune");
            bool On(JsonElement e, string name) => e.GetProperty(name).GetBoolean();
            string me = S(w, "me");
            string you = me == "" ? "not set; use: join YOURNAME" : me + (On(w, "meHere") ? " (with the bots)" : "");
            string playing = "nothing";
            if (tune.ValueKind == JsonValueKind.Object)
                playing = $"{S(tune, "name")}, {tune.GetProperty("at")}/{tune.GetProperty("of")}s, "
                    + $"{tune.GetProperty("queued")} queued";
            _s.Print("server   " + _m.ServerName);
            _s.Print($"bots     {l.Count(a => On(a, "inRoom"))} of {l.Count} in a world");
            _s.Print("world    " + S(s, "room"));
            _s.Print($"you      {you}, follow {(On(w, "follow") ? "on" : "off")}");
            _s.Print("playing  " + playing);
            _s.Print($"memory   {Environment.WorkingSet >> 20} MB");
        }

        private async Task Play(string file, bool queue)
        {
            if (file == "")
            {
                Oops("play which file?");
                return;
            }

            if (file.StartsWith("~/"))
                file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), file[2..]);
            if (!File.Exists(file))
            {
                Oops("no such file: " + file);
                return;
            }

            var frames = await Audio.LoadAsync(file, _volume);
            if (frames.Count == 0)
            {
                Oops("no sound in that file");
                return;
            }

            using var ms = new MemoryStream();
            foreach (var f in frames)
            {
                ms.WriteByte((byte)f.Length);
                ms.WriteByte((byte)(f.Length >> 8));
                ms.Write(f);
            }

            await Send(
                "voice",
                With(
                    ("name", Path.GetFileNameWithoutExtension(file)), ("queue", queue),
                    ("frames", Convert.ToBase64String(ms.ToArray()))));
        }
    }
}
