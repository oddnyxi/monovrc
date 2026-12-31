using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NebulaLocal.Config;
using NebulaLocal.Core;
using NebulaLocal.Photon;
using NebulaLocal.Types;

namespace Mono.Player
{
    sealed class Player
    {
        private const string Server = "vrc.example.com", Room = "pun.example.com";
        private const int TickMs = 20, SendMs = 50;
        private string _home, _target = "Owner", _targetId = "";
        private readonly Brain Mind = new();
        private readonly object Gate = new();
        private static readonly List<Player> All = new();
        private static readonly object Writing = new();
        private static string[] _args;
        private int _n = 1;
        private string _name = "Claude";
        private bool First => _n == 1;
        private LocalBot _bot;
        private float _size = 1;
        private volatile bool _quit, _leave;
        private string _heard = "";
        private long _heardAt;
        private readonly Queue<(double at, string text)> Later = new();
        private Mouth _mouth;
        private Ears _ears;
        private volatile bool _aloud = true;
        private Sight _sight;
        private Asked _speech;
        private string _place = "";
        private long _blind;

        private void Log(string s)
        {
            s = Regex.Replace(s, @"(authcookie_|usr_)[\w-]+", "$1…");
            var line = $"{DateTime.Now:HH:mm:ss} " + (First ? "" : $"[{_n}] ") + s;
            lock (Writing)
                File.AppendAllText(Path.Combine(All.Count > 0 ? All[0]._home : _home, "log.txt"), line + "\n");
            Console.WriteLine(line);
        }

        private static string Arg(string[] a, string name, string other = null)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : other;
        }

        static async Task<int> Main(string[] a)
        {
            if (a.Length > 2 && a[0] is "--read" or "--draw")
                return Look.Run(a);
            _args = a;
            var one = new Player();
            All.Add(one);
            return await one.Run(a);
        }

        private static List<Player> Now()
        {
            lock (All)
                return All.ToList();
        }

        private async Task Bring(int many)
        {
            for (int n = 2; n <= Math.Min(many, 16) && !_quit; n++)
            {
                if (Now().Any(x => x._n == n))
                    continue;
                var dir = Path.Combine(_home, "others", n.ToString());
                Directory.CreateDirectory(dir);
                var p = new Player { _n = n, _home = dir, _target = _target, _targetId = _targetId };
                p.Mind.Apart(n);
                lock (All)
                    All.Add(p);
                _ = Task.Run(async () =>
                {
                    int r = 1;
                    try
                    {
                        r = await p.Run(_args);
                    }
                    catch (Exception e)
                    {
                        p.Log("stopped: " + e.Message);
                    }

                    lock (All)
                        All.Remove(p);
                    Introduce();
                    if (r != 0)
                        Log($"number {n} is out");
                });
                Introduce();
                for (int i = 0; i < 40 && !p.WithThem() && !p._quit; i++)
                    await Task.Delay(500);
                await Task.Delay(1500);
            }

            Log($"there are {Now().Count(x => x.WithThem())} of me here");
        }

        private static void Introduce()
        {
            var all = Now();
            foreach (var p in all)
                p.Mind.Peers = all.Where(x => x != p && x._bot is { InRoom: true } && x._bot.Room == p._bot?.Room).Select(x => x.Mind).ToArray();
        }

        private async Task<int> Run(string[] a)
        {
            if (First)
                _home = Path.GetFullPath(Arg(a, "--home", "live"));
                Sight.Cache = Arg(a, "--cache", Sight.Cache);
            Directory.CreateDirectory(_home);
            string api = Arg(a, "--api"), photon = Arg(a, "--photon");
            bool test = api != null;
            _target = Arg(a, "--to", _target);
            var name = _name = Arg(a, "--name", "Claude") + (First ? "" : _n);
            if (First)
                File.WriteAllText(Path.Combine(_home, "commands.txt"), "");
            var c = new BotConfig
            {
                ApiUrl = api ?? "https://" + Server, PhotonHost = photon ?? Room, PhotonPort = int.Parse(Arg(a, "--port", "5055")),
                Username = name, BotKey = test ? null : Key()
            };
            var login = Login.Load(_home, name);
            var web = new LocalApi(c);
            if (login == null)
            {
                if (First && !a.Contains("--new"))
                {
                    Log($"there is no account called {name} here yet; start with --new to make one");
                    return 2;
                }

                c.Password = login = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                Login.Save(_home, name, login);
                try
                {
                    await web.RegisterAsync();
                }
                catch (Exception e)
                {
                    Login.Forget(_home, name);
                    Log("couldn't make the account: " + e.Message);
                    return 3;
                }

                Log($"made the account {name}");
            }

            c.Password = login;
            _bot = new LocalBot(c, web);
            _bot.OnLog += (level, s) =>
            {
                if (First || !Regex.IsMatch(s, " (joined|left)$") && level != "chat")
                    Log(level == "chat" ? "chat " + s : s);
            };
            _bot.OnRaw += Raw;
            _bot.OnLost += () => Log("lost the room, going back");
            Mind.Tell = s =>
            {
                if (First)
                    Log("* " + s);
            };
            Mind.Say = s => _bot.Say(s);
            _memory = new Memory(Path.Combine(_home, "learned.txt"), _n);
            Mind.Saw = Remember;
            if (First)
                Console.CancelKeyPress += (_, e) =>
                {
                    e.Cancel = true;
                    _quit = true;
                };
            var speech = _speech = First ? new Asked(Path.Combine(AppContext.BaseDirectory, "speech", "Speech.exe")) : All[0]._speech;
            _mouth = new Mouth(_home, speech) { Bot = () => _bot, Tell = Log };
            if (!First)
                (_mouth.Voice, _mouth.Pitch) = (_n % 2 == 0 ? "Zira" : "David", .86 + _n * 5 % 12 * .03);
            _mouth.Starts = (loud, text) =>
            {
                _bot.Say(text.Length > 144 ? text[..144] : text);
                lock (Gate)
                    Mind.Talk(loud);
                var dice = new Random();
                foreach (var p in Now().Where(x => x != this && x._bot?.Room == _bot.Room))
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(dice.Next(120, 900));
                        lock (p.Gate)
                            p.Mind.Attend(Mind, loud.Length * .02 + dice.NextDouble());
                    });
            };
            if (First)
            {
                Mouth.Busy = () => Mind.You is { } y && Mind.Now - y.Spoke < 1.6;
                _ears = new Ears(_home, speech) { Models = Path.GetFullPath(Arg(a, "--models", "models")), Tell = Log, Heard = Heard };
                Log(_ears.Model == null ? "listening with Windows' own recognizer" : "listening with " + Path.GetFileName(_ears.Model));
                _ears.Warm();
                _sight = new Sight(_home) { Tell = Log, Ask = async p => (await _bot.Api.GetAsync(p)).Item2 };
            }

            new Thread(Live) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
            double end = double.Parse(Arg(a, "--for", "0"));
            var clock = Stopwatch.StartNew();
            long read = 0, looked = -99999;
            try
            {
                while (!_quit && (end <= 0 || clock.Elapsed.TotalSeconds < end))
                {
                    if (!_leave && clock.ElapsedMilliseconds - looked > 5000)
                    {
                        looked = clock.ElapsedMilliseconds;
                        try
                        {
                            await Find();
                            _vain = First && _trip == null && _at.StartsWith("w") && !WithThem() ? Math.Min(_vain + 1, 6) : 0;
                            looked = clock.ElapsedMilliseconds + _vain * 5000;
                        }
                        catch (Exception e)
                        {
                            Log("couldn't join: " + e.Message);
                            looked += 5000;
                        }
                    }

                    if (!First)
                    {
                        _quit |= All[0]._quit;
                        if (_trip != null)
                            Around();
                        var one = All[0].Mind;
                        bool blind = WithThem() && one.You != null && one.Now - one.You.Last < 2 && (Mind.You == null || Mind.Now - Mind.You.Last > 12);
                        if (!blind)
                            _blind = clock.ElapsedMilliseconds;
                        else if (clock.ElapsedMilliseconds - _blind > 12000)
                        {
                            _blind = clock.ElapsedMilliseconds;
                            Log($"I lost sight of {_target}, coming in again");
                            _bot.LeaveRoom();
                        }

                        Fetch();
                        await Task.Delay(200);
                        continue;
                    }

                    if (_bot.Players.FirstOrDefault(Them) is { } them)
                        _bot.Repeats(them.Actor, true);
                    read = await Read(read);
                    State();
                    Underfoot();
                    await Task.Delay(100);
                }
            }
            finally
            {
                _quit = true;
                if (First)
                {
                    for (int i = 0; i < 40 && Now().Count > 1; i++)
                        await Task.Delay(100);
                    speech.Dispose();
                    Ffmpeg.Stop();
                }

                _bot.LeaveRoom();
                await Task.Delay(300);
                try
                {
                    await _bot.Api.SignOutAsync();
                }
                catch
                {
                }

                Log("left");
            }

            return 0;
        }

        private static string Key()
        {
            var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NebulaBots", "swarm.json");
            using var d = JsonDocument.Parse(File.ReadAllText(f));
            return d.RootElement.TryGetProperty("botKey", out var k) ? k.GetString() : null;
        }

        private static JsonElement Json((int s, string b) r)
        {
            if (r.s != 200)
                throw new Exception(LocalApi.ErrorOf(r.s, r.b));
            using var d = JsonDocument.Parse(r.b);
            return d.RootElement.Clone();
        }

        private static string Text(JsonElement e, string k) =>
            e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";

        private string _at = "";

        private bool WithThem() => _bot is { InRoom: true } b && b.Players.Any(Them);

        private bool Them(RemotePlayer p) =>
            p.UserId == _targetId && _targetId != "" || p.Name.Equals(_target, StringComparison.OrdinalIgnoreCase);

        private async Task Find()
        {
            var trip = _trip;
            if (trip == null && WithThem())
                return;
            var api = _bot.Api;
            if (api.AuthCookie == null || !await api.SessionAliveAsync())
            {
                await api.SignInAsync();
                Log("signed in as " + api.DisplayName);
            }

            if (trip != null)
            {
                if (All[0].WithThem() && All[0]._bot.World == trip)
                    Home();
                else
                    await Away(trip);
                return;
            }

            if (!First)
            {
                var one = All[0];
                if (!one.WithThem())
                    return;
                _targetId = one._targetId;
                _bot.LeaveRoom();
                await _bot.JoinAsync(one._bot.World, one._bot.Instance, true);
                for (int i = 0; i < 20 && !WithThem(); i++)
                    await Task.Delay(150);
                if (WithThem())
                    Log($"I'm with {_target}");
                return;
            }

            if (_targetId == "")
            {
                try
                {
                    foreach (var w in Json(await api.GetAsync("/worlds?n=100")).EnumerateArray())
                        lock (Names)
                            Names[Text(w, "id")] = Text(w, "name");
                }
                catch (Exception e)
                {
                    Log("couldn't read the names of the worlds: " + e.Message);
                }

                var u = Json(await api.GetAsync($"/users?n=5&search={Uri.EscapeDataString(_target)}")).EnumerateArray()
                    .FirstOrDefault(x => Text(x, "displayName").Equals(_target, StringComparison.OrdinalIgnoreCase));
                if (u.ValueKind != JsonValueKind.Object)
                    throw new Exception("nobody here is called " + _target);
                _targetId = Text(u, "id");
            }

            var at = Text(Json(await api.GetAsync("/users/" + _targetId)), "location");
            if (at != _at)
                Log(at.StartsWith("w") ? $"{_target} is in a world" : $"{_target} is {(at == "" ? "nowhere" : at)}; waiting");
            _at = at;
            int c = at.IndexOf(':');
            if (c < 0 || !at.StartsWith("w"))
                return;
            string world = at[..c], inst = at[(c + 1)..], bare = Regex.Replace(inst, @"~region\([^)]*\)", "");
            foreach (var n in new[] { inst, bare, LocalBot.WithRegion(bare, "us") }.Distinct())
            {
                _bot.LeaveRoom();
                await _bot.JoinAsync(world, n, true);
                for (int i = 0; i < 8; i++)
                {
                    if (WithThem())
                    {
                        Log($"I'm with {_target}");
                        return;
                    }

                    await Task.Delay(150);
                }
            }

            Log($"{_target} isn't in that room (any more)");
            _bot.LeaveRoom();
        }

        private void Raw(int sender, byte code, NebulaLocal.Protocol.PV data)
        {
            var who = _bot.Players.FirstOrDefault(p => p.Actor == sender);
            if (who == null)
                return;
            bool them = Them(who);
            if (them && code is 7 or 9 && data?.Kind == "byte[]" && them && PoseReader.ViewId(data.Bytes, sender, out int part) && part == 1)
            {
                lock (Gate)
                {
                    bool first = Mind.You == null || Mind.You.Actor != sender;
                    if (first)
                        Mind.You = new Seen { Actor = sender };
                    Mind.You.Take(data.Bytes, Mind.Now);
                    if (!Mind.You.Met && Mind.You.Ready(Mind.Now))
                    {
                        Mind.You.Met = true;
                        if (_bot.World != _place || Mind.Ground == null)
                            Arrive(_bot.World);
                        Mind.Appear(Mind.You.At + Seen.Ahead(Mind.You.Yaw + (First ? 0 : (_n % 2 == 0 ? 1 : -1) * _n / 2 * 17)) * (3.4f + (First ? 0 : _n % 3 * .5f)), Mind.You.Yaw + 180);
                        Mind.Do("calibrate");
                        Log($"I see {who.Name}, {Vector3.Distance(Mind.Root, Mind.You.At):0.0} m away, body size {Mind.You.Size:0.00}");
                    }
                }

                return;
            }

            if (code == Ev.Voice && them && data?.Kind == "byte[]" && data.Bytes.Length > 12)
            {
                lock (Gate)
                    if (Mind.You != null)
                        Mind.You.Spoke = Mind.Now;
                _ears?.Take(data.Bytes);
                return;
            }

            string said = code == Ev.ChatBoxMessage ? data?.S : code == Ev.NebulaCall ? Chat(data?.S) : null;
            if (string.IsNullOrWhiteSpace(said) || said == _heard && Environment.TickCount64 - _heardAt < 700)
                return;
            _heard = said;
            _heardAt = Environment.TickCount64;
            if (!First || Now().Any(x => x._name == who.Name))
                return;
            Log($"SAID {who.Name}: {said}");
            if (them)
                Wish(said.ToLowerInvariant());
        }

        private void Heard(string text, double sure)
        {
            string body;
            lock (Gate)
                body = Mind.You?.Lately(Mind.Now, 25);
            Log($"HEARD {_target}: {text}" + (sure < 1 ? $" ({sure:0.00} sure)" : "") + $" [body: {body}]");
            var low = Regex.Replace(text.ToLowerInvariant(), @"[^\w\s'-]", "");
            bool wish = sure > .45 && (low.Split(' ').Length <= 5 || low.Contains("claude") || low.Contains("cloud") || ForAll(low) || low.Contains("circle")) && Wish(low);
            if (!wish)
                lock (Gate)
                    Mind.Think(14);
        }

        private static string Chat(string call)
        {
            try
            {
                using var d = JsonDocument.Parse(call ?? "null");
                return d.RootElement.ValueKind == JsonValueKind.Object && Text(d.RootElement, "n") == "chat"
                    && d.RootElement.TryGetProperty("d", out var x) ? Text(x, "text") : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static readonly (string words, string command, string answer)[] Wishes =
        {
            (@"\b(go|and) explore\b|\bdo whatever\b|\blook around\b", "roam on", null),
            (@"\b(copy|mimic|mirror) me\b", "copy on", "ok, mirroring you"),
            (@"\bstop (copying|mirroring|mimicking)\b", "copy off", "ok"),
            (@"\bstop\b", "stop", "ok"), (@"(?<!\b(i|im|ill|i'm|i'll|gonna|will|to|can)( just| gonna)? )\bstay\b|\bwait here\b", "follow off", "I'll stay here"),
            (@"\b(follow|come (here|with))\b", "follow on", "coming"), (@"\bhigh ?five\b", "do highfive", null),
            (@"\bhug\b", "do hug", null), (@"\bpat\b", "do pat", null), (@"\bdance\b", "do dance", null),
            (@"\bcome (over )?(here|back)\b", "roam off", null),
            (@"\brespawn\b|\brespond (over )?here\b|\bteleport\b", "here", null), (@"\bsit\b", "do sit", null), (@"\b(stand|get) up\b", "do stand", null), (@"\bjump\b", "do jump", null),
            (@"\b(play|make) (me )?(some |a |any )?(noises?|sounds?|music|tune)\b|\bhum\b", "hum 5", null),
            (@"\bwave\b", "do wave", null), (@"\bkick\b", "do kick", null), (@"\bt-?pose\b|\bcalibrat", "do calibrate", null),
            (@"\bbow\b", "do bow", null), (@"\bclap\b", "do clap", null), (@"\bcheer\b", "do cheer", null),
            (@"\b(come )?closer\b", "near 0.9", null), (@"\bback up\b|\bpersonal space\b", "near 2", null)
        };

        private volatile string _trip;
        private static string _tripRoom = "";
        private static readonly Dictionary<string, Task<(Ground ground, List<Thing> things, Vector3 at)>> Places = new();
        private static readonly Dictionary<string, string> Names = new();
        private long _spotAt;
        private Memory _memory;

        private static Task<(Ground ground, List<Thing> things, Vector3 at)> PlaceOf(string world)
        {
            lock (Places)
                return Places.TryGetValue(world, out var t) && !t.IsFaulted ? t : Places[world] = Task.Run(async () =>
                {
                    var one = All[0];
                    var eyes = new Sight(one._home) { Tell = one.Log, Ask = async p => (await one._bot.Api.GetAsync(p)).Item2 };
                    var g = await eyes.Arrive(world, DateTime.MaxValue) ?? throw new Exception("I can't see that world");
                    var things = Thing.Load(eyes.World + ".things");
                    var ways = File.ReadLines(eyes.World + ".spawn").Select(l => l.Split('\t')).Where(x => x.Length == 4)
                        .Select(x => new Vector3(F(x[1]), F(x[2]), F(x[3])));
                    static float F(string x) => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture);
                    if (g.Begin(ways, things) is Vector3 at)
                        return (g, things, at);
                    throw new Exception("no place to stand there");
                });
        }

        private async Task Travel(string name)
        {
            string world = name;
            if (!name.StartsWith("wrld_"))
            {
                var w = Json(await _bot.Api.GetAsync("/worlds?n=100")).EnumerateArray().FirstOrDefault(x => Text(x, "name").Contains(name, StringComparison.OrdinalIgnoreCase));
                if (w.ValueKind != JsonValueKind.Object)
                    throw new Exception("there is no world called " + name);
                world = Text(w, "id");
                lock (Names)
                    Names[world] = Text(w, "name");
            }

            await PlaceOf(world);
            lock (Places)
                if (!_tripRoom.StartsWith(world))
                    _tripRoom = world + ":" + LocalBot.WithRegion(RandomNumberGenerator.GetInt32(10000, 99999).ToString(), "us");
            _trip = world;
        }

        private void Home()
        {
            if (_trip == null)
                return;
            _trip = null;
            _bot.LeaveRoom();
            _place = "";
            lock (Gate)
            {
                Mind.Leave();
                Mind.You = null;
                Mind.Ground = null;
                Mind.Things = Array.Empty<Thing>();
            }
        }

        private async Task Away(string world)
        {
            if (_bot.InRoom && _bot.World == world)
                return;
            await _bot.JoinAsync(world, _tripRoom[(world.Length + 1)..], true);
            var (g, things, at) = await PlaceOf(world);
            _place = world;
            var spot = Seen.Spot();
            lock (Gate)
            {
                Mind.Leave();
                spot.Stand(at, Mind.Now);
                (Mind.You, Mind.Ground, Mind.Things, Mind.Free, Mind.Follow) = (spot, _n == 2 ? g : g.Copy(), things, true, true);
                Mind.Do("stand");
                Mind.Appear(Mind.Ground.Arrive(at, _n), _n * 137.5f);
            }

            Log($"I'm in {Nice(world)}");
        }

        private Vector3 _stood;
        private double _stoodAt;

        private void Fetch()
        {
            lock (Gate)
            {
                bool should = _trip == null && WithThem() && Mind.You is { Nobody: false, Met: true } y && Mind.Follow && !Mind.Free && string.IsNullOrEmpty(Mind.Doing)
                    && Mind.Now - y.Last < 2 && y.At.Y - y.Floor < .5f && Math.Abs(y.Floor - Mind.Root.Y) < 1 && Vector3.Distance(y.At, Mind.Root) > 6;
                if (!should || Vector3.Distance(_stood, Mind.Root) > .8f)
                    (_stood, _stoodAt) = (Mind.Root, Mind.Now);
                else if (Mind.Now - _stoodAt > 20)
                {
                    Log($"stuck at {Mind.Root.X:0.00} {Mind.Root.Y:0.00} {Mind.Root.Z:0.00}, {_target} at {Mind.You.At.X:0.00} {Mind.You.Floor:0.00} {Mind.You.At.Z:0.00}, ground {(Mind.Ground == null ? "unknown" : "known")}, going to {Mind.Go}: coming over at once");
                    _stoodAt = Mind.Now;
                    _ = Obey("here");
                }
            }
        }

        private void Around()
        {
            lock (Gate)
                if (Mind.You is { Nobody: true } spot)
                {
                    bool move = Environment.TickCount64 - _spotAt > 15000 || Vector3.Distance(spot.At, Mind.Root) > 12;
                    if (move)
                        _spotAt = Environment.TickCount64;
                    spot.Stand(move ? Mind.Root : spot.At, Mind.Now);
                }
        }

        private static string Nice(string world)
        {
            lock (Names)
                return !Names.TryGetValue(world, out var n) ? "another place" : n.Contains("home", StringComparison.OrdinalIgnoreCase) ? "home" : "the " + Regex.Replace(n, @"^the ", "", RegexOptions.IgnoreCase);
        }

        private static volatile bool _chatter = true;
        private static double _nextTalk = 45;
        private static readonly HashSet<string> Told = new();

        private static void Chatter()
        {
            var one = All[0];
            double now = Environment.TickCount64 / 1000.0;
            if (!_chatter || now < _nextTalk || one.Mind.You is { } you && one.Mind.Now - you.Spoke < 9 || Mouth.Waiting > 0)
                return;
            var dice = Random.Shared;
            _nextTalk = now + 4;
            var all = Now().Where(p => p._bot is { InRoom: true } && p._memory != null).ToList();
            foreach (var a in all.OrderBy(p => p.Mind.Friend == null ? 1 + dice.NextDouble() : dice.NextDouble()))
            {
                var b = all.Where(p => p != a && p._bot.Room == a._bot.Room && Vector3.Distance(p.Mind.Root, a.Mind.Root) < 3.5f)
                    .OrderBy(p => p.Mind == a.Mind.Friend ? 0 : 1 + dice.NextDouble()).FirstOrDefault();
                if (b == null)
                    continue;
                (List<Talk.Line> lines, Memory.Seen1 about, bool go)? told;
                lock (a._memory)
                lock (b._memory)
                    told = Talk.Make(a._memory, a._n, b._memory, b._n, a._place, Told, dice, Nice);
                if (told is not { } t)
                    continue;
                foreach (var line in t.lines)
                    (line.First ? a : b).Speak(line.Text);
                if (t.go)
                {
                    b._memory.Tip = (a._n, t.about.Name);
                    b.Mind.Wanted = t.about.Thing;
                }

                _nextTalk = now + dice.Next(18, 50);
                return;
            }
        }

        private void Remember(Thing t)
        {
            var (place, around) = (_place, Mind.Things);
            Task.Run(() =>
            {
                lock (_memory)
                    if (_memory.Learn(place, t, around))
                        Log($"learned: {Memory.Words(t.Name)}");
            });
        }

        private int _vain;
        private int _circle;

        private async Task Circle()
        {
            int me = ++_circle;
            var gone = Now().Where(p => p._trip != null).ToList();
            gone.ForEach(p => p.Home());
            for (int i = 0; i < 24 && gone.Any(p => p.Mind.You is not { Met: true }); i++)
                await Task.Delay(500);
            Vector3 mid = default;
            var to = new Dictionary<Player, Vector3>();
            var all = Now().Where(p => p.WithThem()).ToList();
            float r = Math.Max(1.45f, all.Count * .9f / MathF.Tau);
            foreach (var p in all)
                lock (p.Gate)
                {
                    p.Mind.Free = false;
                    p.Mind.Leave();
                    p.Mind.Do("stand");
                }

            for (int i = 0; i < 80 && me == _circle; i++)
            {
                await Task.Delay(400);
                if (Mind.You is not { } y)
                    return;
                bool still = new Vector2(y.Speed.X, y.Speed.Z).Length() < .4f;
                if (to.Count == 0 && i == 0 || Vector3.Distance(mid, y.At) > .7f)
                {
                    if (!still && i < 60)
                        continue;
                    mid = y.At;
                    var o = all.OrderBy(p => MathF.Atan2(p.Mind.Root.X - mid.X, p.Mind.Root.Z - mid.Z)).ToList();
                    Vector3 Spot(int k) => mid + Seen.Ahead(k * 360f / o.Count) * r;
                    int best = Enumerable.Range(0, o.Count).MinBy(s => o.Select((p, k) => Vector3.Distance(p.Mind.Root, Spot(k + s))).Sum());
                    to = o.Select((p, k) => (p, Spot(k + best))).ToDictionary(x => x.p, x => x.Item2);
                    foreach (var p in all.Where(p => p.Mind.Doing == "sit"))
                        lock (p.Gate)
                            p.Mind.Do("stand");
                }

                bool done = true;
                foreach (var (p, at) in to)
                    lock (p.Gate)
                    {
                        if (p.Mind.Doing == "sit")
                            continue;
                        done = false;
                        var d = at - p.Mind.Root;
                        if (new Vector2(d.X, d.Z).Length() < .3f || i > 74 && new Vector2(p.Mind.Root.X - mid.X, p.Mind.Root.Z - mid.Z).Length() < 3)
                        {
                            p.Mind.Go = null;
                            p.Mind.Do("sit");
                        }
                        else if (i > 45 && i % 10 == 0 && new Vector2(d.X, d.Z).Length() > 1)
                            p.Mind.Appear(at, p.Mind.Yaw);
                        else
                            p.Mind.Go = new Vector3(at.X, p.Mind.Root.Y, at.Z);
                    }

                if (done)
                    break;
            }

            Log("the circle is closed");
        }

        private static bool ForAll(string s) => Regex.IsMatch(s, @"\b(everyone|everybody|all of you|you all|y'?all|you guys|guys|claudes|clouds)\b");

        private bool Wish(string said)
        {
            if (Regex.IsMatch(said, @"\bcircle\b|\bcome\b.{0,30}\bsit\b") && !Regex.IsMatch(said, @"\bif you\b|\byou (can|could|want)\b"))
            {
                _ = All[0].Circle();
                return true;
            }

            if (!ForAll(said))
                return Listen(said);
            bool any = false;
            var dice = new Random();
            foreach (var p in Now())
                if (Wishes.FirstOrDefault(w => Regex.IsMatch(said, w.words)) is { words: not null } w)
                {
                    any = true;
                    int late = p.First ? 0 : dice.Next(150, 1400);
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(late);
                        await p.Obey(w.command);
                    });
                }

            return any;
        }

        private bool Listen(string said)
        {
            foreach (var (words, command, answer) in Wishes)
                if (Regex.IsMatch(said, words))
                {
                    _ = Obey(command);
                    if (answer != null)
                        lock (Later)
                            Later.Enqueue((Mind.Now + .8, answer));
                    return true;
                }

            return false;
        }

        private void Live()
        {
            var clock = Stopwatch.StartNew();
            double at = 0, sent = 0;
            while (!_quit)
            {
                Thread.Sleep(Math.Max(1, (int)(at + TickMs - clock.Elapsed.TotalMilliseconds)));
                double now = clock.Elapsed.TotalMilliseconds;
                if (now - at > 500)
                    at = now - TickMs;
                byte[] b = null;
                Vec3 p = default;
                try
                {
                    lock (Gate)
                    {
                        while (at + TickMs <= now)
                        {
                            Mind.Tick(TickMs / 1000f);
                            at += TickMs;
                        }

                        if (_bot.InRoom && now - sent >= SendMs - 2)
                        {
                            sent = now;
                            b = Packet.Write(Mind.Me, Mind.Yaw, _size);
                            p = new Vec3(Mind.Root.X, Mind.Root.Y, Mind.Root.Z);
                        }
                    }

                    if (b != null)
                        _bot.MirrorNow(new Mirror.Packet { Code = 7, Part = 1, Data = b, PoseAt = Packet.PoseAt }, p);
                    string say = null;
                    lock (Later)
                        if (Later.Count > 0 && Later.Peek().at <= Mind.Now)
                            say = Later.Dequeue().text;
                    if (say != null)
                        Speak(say);
                }
                catch (Exception e)
                {
                    Log("moving: " + e.Message);
                    Thread.Sleep(1000);
                }
            }
        }

        private void Speak(string s)
        {
            if (!_bot.InRoom)
                return;
            if (_aloud)
                _mouth.Say(s);
            else
                _mouth.Starts(Enumerable.Range(0, 60 + s.Length * 3).Select(i => .25f + .2f * MathF.Sin(i * .9f)).ToArray(), s);
            Log("I said: " + s);
        }

        private void Arrive(string world)
        {
            _place = world;
            Mind.Ground = null;
            Mind.Things = Array.Empty<Thing>();
            if (!First)
            {
                Task.Run(async () =>
                {
                    var one = All[0];
                    for (int i = 0; i < 300 && _place == world && !_quit; i++)
                    {
                        if (one._place == world && one.Mind.Ground is Ground g && one.Mind.Things.Count > 0)
                        {
                            Mind.Things = one.Mind.Things;
                            Mind.Ground = g.Copy();
                            return;
                        }

                        await Task.Delay(500);
                    }
                });
                return;
            }

            var since = DateTime.UtcNow.AddMinutes(-3);
            Task.Run(async () =>
            {
                var g = await _sight.Arrive(world, since);
                if (_place != world || g == null)
                    return;
                var things = Thing.Load(_sight.World + ".things");
                _off = Ground.Off(_sight.World + ".off");
                var known = _sight.World + ".on";
                foreach (var name in File.Exists(known) ? File.ReadAllLines(known) : Array.Empty<string>())
                    if (_off.Find(p => p.Name == name) is { } p)
                    {
                        g = g.With(p);
                        things.AddRange(p.Things);
                        _off.Remove(p);
                    }

                Mind.Things = things;
                Mind.Ground = g;
                Log($"{Mind.Things.Count} things here to look at; {_off.Count} parts are switched off in the file");
            });
        }

        private List<Ground.Part> _off = new();
        private long _offAt;

        private void Underfoot()
        {
            if (Environment.TickCount64 - _offAt < 700 || _off.Count == 0 || Mind.Ground is not Ground g || Mind.You is not { } y || _bot.World != _place)
                return;
            _offAt = Environment.TickCount64;
            if (y.Speed.Length() > 3 || Math.Abs(y.Speed.Y) > .1f || g.Under(_off, new Vector3(y.At.X, y.Floor, y.At.Z)) is not { } part)
                return;
            _off.Remove(part);
            g = g.With(part);
            var things = Mind.Things.Concat(part.Things).ToList();
            foreach (var p in Now().Where(p => p._place == _place))
                lock (p.Gate)
                {
                    p.Mind.Ground = p.First ? g : g.Copy();
                    p.Mind.Things = things;
                }

            File.AppendAllText(_sight.World + ".on", part.Name + "\n");
            Log($"{_target} stands on {part.Name.Split('#')[0]}, so that is switched on here: {part.Corners.Length / 3} triangles, {part.Things.Count} things more");
        }

        private async Task LookAt(string what)
        {
            var png = Path.Combine(_home, "look.png");
            try
            {
                if (what is "me" or "them")
                {
                    var id = what == "me" ? _bot.AvatarId : _bot.Players.FirstOrDefault(Them)?.AvatarId;
                    if (string.IsNullOrEmpty(id))
                        throw new Exception("no avatar known");
                    Log("LOOKED: look.png, avatar " + await _sight.Portrait(id, png));
                    return;
                }

                var views = new List<string>();
                var near = new List<Thing>();
                lock (Gate)
                {
                    var y = Mind.You;
                    Vector3 Mine(Vector3 p) => Mind.Root + Vector3.Transform(p, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Mind.Yaw * MathF.PI / 180));
                    Vector3 up = new(0, .1f, 0), eye = Mine(Mind.Me[B.Head]) + up;
                    var ahead = Mine(Vector3.Transform(Vector3.UnitZ, Mind.Me.R[(int)B.Head])) - Mind.Root;
                    var you = y == null ? null : Sight.Figure(b => y.World(y.Body[b]), new Vector3(1, .45f, .75f)).ToList();
                    foreach (var p in Now().Where(x => !x.First && x.WithThem()))
                        you?.AddRange(Sight.Figure(b => p.Mind.Root + Vector3.Transform(p.Mind.Me[b], Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Mind.Yaw * MathF.PI / 180)), new Vector3(1, .6f, .2f)));
                    if (what == "you" && y != null)
                    {
                        eye = y.World(y.Body[B.Head]) + up;
                        ahead = y.World(Vector3.Transform(Vector3.UnitZ, y.Body.R[(int)B.Head])) - y.World(Vector3.Zero);
                        views.Add(Sight.View(eye, eye + ahead, 85, 1200, 750, Sight.Figure(b => Mine(Mind.Me[b]), new Vector3(1, .6f, .2f))));
                        ahead = Vector3.Normalize(ahead);
                        var far = Mind.Ground is Ground g ? g.Free(eye, eye + ahead * 8) * 8 : 3;
                        var at = eye + ahead * far;
                        near = Mind.Things.Where(t => t.Away(at) < .8f).OrderBy(t => t.Away(at) + .15f * (t.Hi - t.Lo).Length()).Take(5).ToList();
                        if (far < 7.5f && !near.Take(3).Any(t => Mind.Inspect(t, 9)))
                            Mind.Inspect(new Thing("what you look at", at - new Vector3(.15f), at + new Vector3(.15f)), 9);
                    }
                    else if (what == "around")
                        for (int k = 0; k < 4; k++)
                            views.Add(Sight.View(eye, eye + Seen.Ahead(Mind.Yaw + 90 * k), 90, 640, 560, you));
                    else
                        views.Add(Sight.View(eye, eye + ahead, 85, 1200, 750, you));
                }

                Log("LOOKED: look.png; pictures in it: " + (await _sight.Draw(png, views.ToArray())).Replace("\t", ", ")
                    + (near.Count > 0 ? "; called in the file: " + string.Join(", ", near.Select(t => t.Name).Distinct()) : ""));
            }
            catch (Exception e)
            {
                Log("couldn't look: " + e.Message);
            }
        }

        private async Task<long> Read(long from)
        {
            using var f = new FileStream(Path.Combine(_home, "commands.txt"), FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length < from)
                from = 0;
            if (f.Length == from)
                return from;
            f.Position = from;
            var text = await new StreamReader(f, Encoding.UTF8).ReadToEndAsync();
            int whole = text.LastIndexOf('\n') + 1;
            foreach (var l in text[..whole].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var m = Regex.Match(l, @"^(\d+|all|others):\s*(.+)$");
                if (!m.Success)
                    await Obey(l);
                else
                    foreach (var p in Now().Where(x => m.Groups[1].Value is "all" || (m.Groups[1].Value is "others" ? !x.First : x._n.ToString() == m.Groups[1].Value)))
                        await p.Obey(m.Groups[2].Value);
            }

            return from + Encoding.UTF8.GetByteCount(text[..whole]);
        }

        private async Task Obey(string line)
        {
            int i = line.IndexOf(' ');
            string what = (i < 0 ? line : line[..i]).ToLowerInvariant(), rest = i < 0 ? "" : line[(i + 1)..].Trim();
            bool on = rest != "off";
            float N() => float.Parse(rest);
            try
            {
                switch (what)
                {
                    case "say": Speak(rest); return;
                    case "hum": Speak($"*hums for {(rest == "" ? 5 : Math.Clamp((int)N(), 1, 20))} seconds*"); break;
                    case "bring" when First: _ = Bring((int)N()); break;
                    case "keep" when First:
                        foreach (var p in Now().Where(x => x._n > N()))
                            p._quit = true;
                        break;
                    case "aloud": _aloud = on; break;
                    case "ears": _ears!.Gpu = rest != "cpu"; break;
                    case "explore":
                        lock (Gate)
                            Mind.Leave();
                        Mind.React = on;
                        break;
                    case "look": _ = LookAt(rest.Trim()); return;
                    case "hush": _mouth.Hush(); break;
                    case "voice": _mouth.Voice = rest; break;
                    case "rate": _mouth.Rate = (int)N(); break;
                    case "pitch": _mouth.Pitch = Math.Clamp(N(), .5, 2); break;
                    case "think":
                        lock (Gate)
                            Mind.Think(rest == "" ? 10 : N());
                        break;
                    case "typing": _bot.Typing(on); return;
                    case "do":
                        lock (Gate)
                            if (!Mind.Do(rest))
                                Log("I can't do that: " + rest + ". I know jump, stand, " + string.Join(", ", Brain.Known));
                        break;
                    case "here":
                        lock (Gate)
                            if (Mind.You != null)
                                Mind.Appear(Mind.You.At + Seen.Ahead(Mind.You.Yaw + (_n % 2 == 0 ? 1 : -1) * _n / 2 * 28) * (_n % 2 == 0 ? 1.7f : 2.3f), Mind.You.Yaw + 180);
                        break;
                    case "roam":
                        lock (Gate)
                        {
                            Mind.Free = on;
                            Mind.Follow = true;
                            if (on && Mind.Doing is "sit" or "crouch")
                                Mind.Do("stand");
                            if (!on)
                                Mind.Leave();
                        }

                        if (!on)
                            Home();

                        break;
                    case "travel" when !First:
                        Log("on my way to " + rest);
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await Travel(rest);
                            }
                            catch (Exception e)
                            {
                                Log($"couldn't travel to {rest}: {e.Message}");
                            }
                        });
                        break;
                    case "home": Home(); break;
                    case "chatter": _chatter = on; break;
                    case "circle": _ = All[0].Circle(); break;
                    case "seat": Mind.Seat = (int)N(); break;
                    case "stop":
                        lock (Gate)
                        {
                            Mind.Do("stop");
                            Mind.Copy = false;
                        }

                        break;
                    case "copy": Mind.Copy = on; break;
                    case "follow": Mind.Follow = on; break;
                    case "react": Mind.React = on; break;
                    case "near": Mind.Near = Math.Clamp(N(), .4f, 8); break;
                    case "size": _size = Math.Clamp(N(), .1f, 5); break;
                    case "go":
                        var v = rest.Split(' ').Select(float.Parse).ToArray();
                        lock (Gate)
                            Mind.Go = new Vector3(v[0], Mind.Root.Y, v[1]);
                        break;
                    case "friend":
                        Json(await _bot.Api.PostAsync($"/user/{_targetId}/friendRequest"));
                        Log($"friend request sent to {_target}");
                        return;
                    case "friends":
                        Log("friends: " + Json(await _bot.Api.GetAsync($"/user/{_targetId}/friendStatus")));
                        return;
                    case "wear": Log("wearing " + await _bot.WearAsync(rest)); return;
                    case "avatars":
                        foreach (var x in Json(await _bot.Api.GetAsync("/avatars?n=100")).EnumerateArray())
                            Log("avatar " + Text(x, "id") + " " + Text(x, "name") + " by " + Text(x, "authorName"));
                        return;
                    case "leave": _leave = true; _bot.LeaveRoom(); break;
                    case "join": _leave = false; break;
                    case "quit": _quit = true; break;
                    default: Log("no such command: " + what); return;
                }

                Log("done: " + line);
            }
            catch (Exception e)
            {
                Log($"{line}: {e.Message}");
            }
        }

        private long _told;

        private void State()
        {
            if (Environment.TickCount64 - _told < 1000)
                return;
            _told = Environment.TickCount64;
            Introduce();
            Chatter();
            object s;
            lock (Gate)
            {
                double R(float f) => Math.Round(f, 2);
                object V(Vector3 v) => new[] { R(v.X), R(v.Y), R(v.Z) };
                var y = Mind.You;
                s = new
                {
                    inRoom = _bot.InRoom, others = _bot.Players.Select(p => p.Name), doing = Mind.Doing, me = V(Mind.Root), yaw = R(Mind.Yaw),
                    copy = Mind.Copy, follow = Mind.Follow, ofMe = Now().Select(p => new { n = p._n, here = p.WithThem(), trip = p._trip != null, knows = p._memory?.All.Count, sees = p.Mind.You == null ? -1 : Math.Round(p.Mind.Now - p.Mind.You.Last, 1), at = V(p.Mind.Root), doing = p.Mind.Doing }),
                    them = y == null ? null : new
                    {
                        at = V(y.At), yaw = R(y.Yaw), size = R(y.Size), head = V(y.Head), left = V(y.LHand), right = V(y.RHand),
                        low = y.Low, waving = y.Waving, seconds = Math.Round(Mind.Now - y.Last, 1), far = R(Vector3.Distance(y.At, Mind.Root))
                    }
                };
            }

            File.WriteAllText(Path.Combine(_home, "state.json"), JsonSerializer.Serialize(s));
        }
    }

    static class Login
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Blob
        {
            public int Size;
            public IntPtr At;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref Blob i, string what, IntPtr e, IntPtr r, IntPtr p, int f, out Blob o);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref Blob i, IntPtr what, IntPtr e, IntPtr r, IntPtr p, int f, out Blob o);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr p);

        private static byte[] Run(byte[] b, bool close)
        {
            var i = new Blob { Size = b.Length, At = Marshal.AllocHGlobal(b.Length) };
            Marshal.Copy(b, 0, i.At, b.Length);
            try
            {
                if (!(close ? CryptProtectData(ref i, null, 0, 0, 0, 1, out var o) : CryptUnprotectData(ref i, 0, 0, 0, 0, 1, out o)))
                    throw new Exception("Windows couldn't read or write my saved sign-in");
                var r = new byte[o.Size];
                Marshal.Copy(o.At, r, 0, r.Length);
                LocalFree(o.At);
                return r;
            }
            finally
            {
                Marshal.FreeHGlobal(i.At);
            }
        }

        private static string At(string home, string name) => Path.Combine(home, Regex.Replace(name, @"\W", "_") + ".login");

        public static void Save(string home, string name, string word) =>
            File.WriteAllBytes(At(home, name), Run(Encoding.UTF8.GetBytes(word), true));

        public static string Load(string home, string name) =>
            File.Exists(At(home, name)) ? Encoding.UTF8.GetString(Run(File.ReadAllBytes(At(home, name)), false)) : null;

        public static void Forget(string home, string name) => File.Delete(At(home, name));
    }
}
