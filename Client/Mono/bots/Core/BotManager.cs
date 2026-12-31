// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NebulaLocal.Config;
using NebulaLocal.Photon;
using NebulaLocal.Protocol;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public sealed partial class BotManager
    {
        public string Host = "127.0.0.1";
        public int ApiPort = 8088, PhotonPort = 5055;
        public string ApiUrl, PhotonHost;
        public string World = "home", Instance = "12345";
        private bool _exact;

        private sealed class Acct
        {
            public string User, Pass, UserId, Display, Server, Avatar;
            public LocalApi Api;
            public LocalBot Bot;
            public Pipeline Pipe;
            public string Name => Display ?? User;
            public string Id => UserId ?? User;
        }

        private sealed class Saved
        {
            public string username { get; set; }
            public string password { get; set; }
            public string userId { get; set; }
            public string displayName { get; set; }
            public string server { get; set; }
            public string avatar { get; set; }
        }

        private sealed class Settings
        {
            public string server { get; set; } = "vrc.example.com";
            public string botKey { get; set; } = "";
            public string meId { get; set; } = "";
            public string meName { get; set; } = "";
            public bool follow { get; set; }
            public bool sync { get; set; } = true;
        }

        public Func<string> Owner;
        private readonly object _lock = new();
        private readonly SemaphoreSlim _session = new(1, 1);
        private readonly List<Acct> _accts = new();
        private readonly string _dir;
        private Motion _motion = new() { Style = "spawnring" };
        private int _groups;
        private Settings _set;
        private bool _found;
        private string _lastSeenAt = "";
        private int _joining;

        private static Dictionary<string, string> Defaults() => new()
        {
            ["photonAppVersion"] = "nebula-local",
            ["platform"] = "standalonewindows",
            ["unityVersion"] = "2019.4.31f1",
            ["clientVersion"] = "nebula-bots",
            ["region"] = "us"
        };

        private Dictionary<string, string> _cfg = Defaults();

        private readonly bool _lean;
        public event Action<string, string> OnLine;
        public Task Ready { get; }

        private static string Folder(string dir) => Directory.CreateDirectory(
            dir
                ?? Environment.GetEnvironmentVariable("NEBULA_BOTS_DATA")
                ?? Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                    "NebulaBots")).FullName;

        public static IDisposable Claim(string dataDir)
        {
            if (
                Sys.IsWindows()
                    && dataDir == null
                    && System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name != "NebulaBots"
                    && Mutex.TryOpenExisting("NebulaBots.Panel", out var old))
            {
                old.Dispose();
                return null;
            }

            try
            {
                return new FileStream(
                    Path.Combine(Folder(dataDir), "in-use"), FileMode.OpenOrCreate, FileAccess.ReadWrite,
                    FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException)
            {
                return null;
            }
        }

        public BotManager(string dataDir = null, string server = null, bool lean = false)
        {
            _lean = lean;
            _dir = Folder(dataDir);
            foreach (var a in Read<List<Saved>>("accounts.json") ?? new())
                _accts.Add(
                    new Acct {
                        User = a.username, Pass = a.password, UserId = a.userId, Display = a.displayName,
                        Server = a.server ?? "", Avatar = a.avatar
                    });
            foreach (var kv in Read<Dictionary<string, string>>("config.json") ?? new())
                if (_cfg.ContainsKey(kv.Key))
                    _cfg[kv.Key] = kv.Value;
            _set = Read<Settings>("swarm.json") ?? new();
            if (server != null)
                _set.server = Clean(server);
            _lib = Read<Library>("library.json") ?? new();
            _ = Task.Run(FollowLoop);
            _ = Task.Run(TrimLoop);
            _ = Task.Run(AutoLoop);
            Ready = Task.Run(async () =>
            {
                try
                {
                    await FindServer();
                    if (_lib.autoStart && !lean && Mine().Count > 0)
                        _ = Session(ConnectAll);
                }
                catch (Exception e)
                {
                    Log("panel", "error", e.Message);
                }
            });
            if (!lean)
                Log("panel", "info", $"Nebula Bots ready; {Mine().Count} saved account(s) for {ServerName}");
        }

        public string DataDir => _dir;

        public void LeaveNote(int port)
        {
            try
            {
                File.WriteAllText(
                    Path.Combine(_dir, "panel.json"),
                    JsonSerializer.Serialize(new { port, exe = Sys.ProcessPath ?? "" }));
            }
            catch
            {
            }
        }

        private T Read<T>(string f)
        {
            try
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(_dir, f)));
            }
            catch
            {
                return default;
            }
        }

        private void Write(string f, object o)
        {
            var path = Path.Combine(_dir, f);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true }));
            if (!Sys.IsWindows())
                Sys.KeepPrivate(tmp);
            Sys.Replace(tmp, path);
        }

        private void SaveAccounts()
        {
            lock (_lock)
                Write(
                    "accounts.json",
                    _accts.Select(
                        a => new Saved {
                            username = a.User, password = a.Pass, userId = a.UserId, displayName = a.Display,
                            server = a.Server, avatar = Wearing(a)
                        }).ToList());
        }

        private static string Clean(string s) =>
            System.Text.RegularExpressions.Regex.Replace((s ?? "").Trim().ToLowerInvariant(), @"^https?://|/.*$", "");

        public string ServerName => _set.server == "" ? "this PC" : _set.server;

        private List<Acct> Mine()
        {
            lock (_lock)
                return _accts.Where(a => a.Server == _set.server).ToList();
        }

        private async Task FindServer()
        {
            if (_found || _set.server == "")
                return;
            var url = "https://" + _set.server;
            try
            {
                using var d = JsonDocument.Parse(
                    Ok(await new LocalApi(new BotConfig { ApiUrl = url }).GetAsync("/health")));
                var ph = d.RootElement.GetProperty("photon").GetString();
                int c = ph.LastIndexOf(':');
                PhotonHost = ph[..c];
                PhotonPort = int.Parse(ph[(c + 1)..]);
                ApiUrl = url;
                _found = true;
                Log("panel", "success", $"connected to {_set.server} (Photon {ph})");
            }
            catch (Exception e)
            {
                throw new Exception($"can't reach {_set.server}: {e.Message}");
            }
        }

        private async Task SetServer(string server, string key)
        {
            server = Clean(server);
            if (key != "")
                _set.botKey = key.Trim();
            if (server != _set.server)
            {
                StopAll();
                _set.server = server;
                _found = false;
                ApiUrl = PhotonHost = null;
                PhotonPort = 5055;
                World = "home";
                Instance = "12345";
                _exact = false;
                _set.meId = _set.meName = "";
            }

            Write("swarm.json", _set);
            await FindServer();
            Notify("Server set", ServerName, "success");
        }

        private readonly LinkedList<(long seq, bool once, object m)> _msgs = new(), _busy = new();
        private long _seq;

        private void Push(object m, bool once = false, bool busy = false)
        {
            if (_lean)
                return;
            lock (_msgs)
            {
                var q = busy ? _busy : _msgs;
                q.AddLast((++_seq, once, m));
                while (q.Count > (busy ? 600 : 1500))
                    q.RemoveFirst();
            }
        }

        private readonly Dictionary<string, (long seq, string text, JsonElement now)> _state = new();

        private long _watched = -10000;
        public bool Watched => Sys.TickCount64 - _watched < 3000;

        public object Pull(long since, bool events = false)
        {
            if (events)
                _watched = Sys.TickCount64;
            lock (_msgs)
            {
                bool first = since <= 0 || since > _seq;
                if (first)
                    since = 0;
                foreach (var(name, now)in new[]
                {
                    ("status", Status()),
                    ("accounts", Accounts()),
                    ("players", Players()),
                    ("swarm", Swarm()),
                    ("library", LibraryMsg()),
                    ("config", ConfigMsg())
                }

                )
                {
                    var e = JsonSerializer.SerializeToElement(now);
                    if (!_state.TryGetValue(name, out var was) || was.text != e.GetRawText())
                        _state[name] = (++_seq, e.GetRawText(), e);
                }

                var list = _msgs.Concat(_busy)
                    .Where(x => x.seq > since && !(first && x.once))
                    .OrderBy(x => x.seq)
                    .Select(x => x.m)
                    .ToList();
                list.AddRange(
                    _state.Values.Where(x => first || x.seq > since).OrderBy(x => x.seq).Select(x => (object)x.now));
                return new { seq = _seq, msgs = list };
            }
        }

        public void Log(string who, string level, string msg)
        {
            OnLine?.Invoke(level, who == "panel" ? msg : $"[{who}] {msg}");
            Push(
                new {
                    type = "log", level, time = DateTime.Now.ToString("HH:mm:ss"),
                    text = who == "panel" ? msg : $"{who}: {msg}"
                });
        }

        public JsonElement Snapshot() => JsonSerializer.SerializeToElement(
            new {
                status = Status(), accounts = Accounts(), players = Players(), swarm = Swarm(), library = LibraryMsg()
            });

        private void Notify(string title, string text = "", string level = "info")
        {
            if (
                level is not ("warn" or "error")
                    && title is not (
                        "Instance opened" or "Signed in" or "Account created" or "Avatar changed" or "Status updated" or "Playing" or "Notification" or "Friend request"))
                OnLine?.Invoke(level, text == "" ? title : $"{title}: {text}");
            Push(new { type = "notify", title, text, level }, once: true);
        }

        private static string Bots(int n) => n == 1 ? "1 bot" : $"{n} bots";

        private void Warn(string title, string text = "")
        {
            Log("panel", "warn", text == "" ? title : $"{title}: {text}");
            Notify(title, text, "warn");
        }

        private void ApiResult(string target, string text)
        {
            OnLine?.Invoke("info", text);
            Push(new { cmd = "apiResult", target, text }, once: true);
        }

        public async Task HandleAsync(JsonElement j)
        {
            string cmd = Str(j, "cmd");
            try
            {
                switch (cmd)
                {
                    case "ready":
                        break;
                    case "login":
                        await FindServer();
                        await SignIn(Str(j, "user").Trim(), Str(j, "pass"), false);
                        break;
                    case "register":
                        await FindServer();
                        await SignIn(Str(j, "user").Trim(), Str(j, "pass"), true);
                        break;
                    case "startBot":
                        await Session(async () =>
                        {
                            var a = Find(Str(j, "userId"));
                            if (a == null)
                                Warn("No such account");
                            else
                                await Start(a, World, Instance, _exact);
                        });
                        break;
                    case "startMany":
                        await Session(async () =>
                        {
                            var l = Picked(j, false);
                            if (l.Count == 0)
                                Warn("No bots picked", "generate or select some first");
                            await StartAll(l, World, Instance, _exact);
                        });
                        break;
                    case "stopMany":
                        await Session(() =>
                        {
                            foreach (var a in Picked(j, true))
                                Stop(a);
                            Renumber();
                            return Task.CompletedTask;
                        });
                        break;
                    case "removeMany":
                        await Session(() =>
                        {
                            if (
                                !j.TryGetProperty("ids", out var which)
                                    || which.ValueKind != JsonValueKind.Array
                                    || which.GetArrayLength() == 0)
                            {
                                Warn("No bots picked");
                                return Task.CompletedTask;
                            }

                            var gone = Picked(j, false);
                            foreach (var a in gone)
                                Remove(a.Id, gone.Count > 1);
                            if (gone.Count > 1)
                                Log("panel", "warn", $"removed {gone.Count} bots");
                            return Task.CompletedTask;
                        });
                        break;
                    case "joinMe":
                        await Session(() => JoinMe(Str(j, "who").Trim(), Picked(j, false), true));
                        break;
                    case "follow":
                        _set.follow = Bool(j, "on");
                        _lastSeenAt = "";
                        Write("swarm.json", _set);
                        break;
                    case "mimic":
                        Mimic(j);
                        break;
                    case "sound":
                        SetSound(SoundIn(j));
                        break;
                    case "soundOnce":
                        SayOnce();
                        break;
                    case "song":
                        Music(j);
                        break;
                    case "mix":
                        _mix = MixIn(j);
                        break;
                    case "act":
                        Act(j);
                        break;
                    case "soundLoop":
                        LoopSound(Bool(j, "on"));
                        break;
                    case "fast":
                        Fast(Bool(j, "on"));
                        break;
                    case "holdSpawn":
                        LocalBot.HoldSpawn = Bool(j, "on");
                        break;
                    case "spawnNow":
                        foreach (var b in InRoom(j))
                            b.SpawnNow();
                        break;
                    case "cameras":
                        CameraCommand(j);
                        break;
                    case "pattern":
                        Pattern(j);
                        break;
                    case "portal":
                        await Portal(j);
                        break;
                    case "portalClear":
                        ClearPortals(Picked(j, true));
                        break;
                    case "record":
                        Record(Bool(j, "on"));
                        break;
                    case "openFolder":
                        Directory.CreateDirectory(Captures);
                        try
                        {
                            Process.Start(new ProcessStartInfo(Captures) { UseShellExecute = true });
                        }
                        catch
                        {
                            Notify("Recordings are in", Captures);
                        }

                        break;
                    case "setServer":
                        await Session(() => SetServer(Str(j, "server"), Str(j, "key")));
                        break;
                    case "removeBot":
                        await Session(() =>
                        {
                            Remove(Str(j, "userId"));
                            return Task.CompletedTask;
                        });
                        break;
                    case "connect":
                        await Session(ConnectAll);
                        break;
                    case "disconnect":
                        await Session(() =>
                        {
                            StopAll();
                            Log("panel", "warn", "all bots disconnected");
                            return Task.CompletedTask;
                        });
                        break;
                    case "leave":
                        await Session(() =>
                        {
                            var b = InRoom(j);
                            foreach (var x in b)
                                x.LeaveRoom();
                            if (b.Count == 0)
                                Warn("Not in an instance");
                            else
                                Log("panel", "warn", $"{Bots(b.Count)} left the instance");
                            return Task.CompletedTask;
                        });
                        break;
                    case "travel":
                        await Session(() => Travel(Str(j, "worldId").Trim(), Str(j, "instanceId").Trim(), false));
                        break;
                    case "joinDirect":
                        await Session(() => Travel(Str(j, "worldId").Trim(), Str(j, "instanceId").Trim(), true));
                        break;
                    case "createInstance":
                        await Session(
                            () => CreateInstance(Str(j, "worldId").Trim(), Str(j, "instanceType"), Str(j, "region")));
                        break;
                    case "rejoin":
                        await Session(Rejoin);
                        break;
                    case "respawn":
                    {
                        var b = Need(j);
                        foreach (var x in b)
                            x.Respawn();
                        if (b.Count > 0)
                            Log("panel", "success", $"respawned {Bots(b.Count)}");
                        break;
                    }

                    case "move":
                        Move(Str(j, "mode"), Int(j, "target"));
                        break;
                    case "chat":
                        Say(Str(j, "text"), j);
                        break;
                    case "sendChatbox":
                        if (j.TryGetProperty("typing", out _) && Str(j, "text") == "")
                            foreach (var b in Need(j))
                                b.Typing(Bool(j, "typing"));
                        else
                            Say(Str(j, "text"), j);
                        break;
                    case "teleportCoords":
                    {
                        var p = new Vec3((float)Dbl(j, "x"), (float)Dbl(j, "y"), (float)Dbl(j, "z"));
                        var b = Need(j);
                        foreach (var x in b)
                            x.Teleport(p);
                        if (b.Count > 0)
                            Log("panel", "success", $"teleported to {p}");
                        break;
                    }

                    case "teleportTo":
                    {
                        int n = Int(j, "actor");
                        var hit = Need(j).Count(b => b.TeleportToActor(n));
                        if (hit > 0)
                            Log("panel", "success", $"teleported {Bots(hit)} to actor {n}");
                        break;
                    }

                    case "randomAvatars":
                    {
                        var all = await AvatarIds(await AnyApi());
                        if (all.Length == 0)
                            Warn("No avatars on this server");
                        else
                            await WearAll(Picked(j, false).Select(a => (a, Names.One(all))).ToList());
                        break;
                    }

                    case "switchAvatar":
                        await WearOne(Str(j, "avatarId"), Picked(j, false));
                        break;
                    case "mixAvatars":
                        await WearMix(j);
                        break;
                    case "favorite":
                    {
                        var id = AvatarId(Str(j, "avatarId"));
                        if (id != null)
                            Keep(l =>
                            {
                                l.favorites.Remove(id);
                                if (Bool(j, "on"))
                                    l.favorites.Insert(0, id);
                            });
                        break;
                    }

                    case "saveSetup":
                        SaveSetup(Str(j, "name"));
                        break;
                    case "useSetup":
                        await UseSetup(Str(j, "name"));
                        break;
                    case "deleteSetup":
                        Keep(l => l.setups.RemoveAll(x => x.name == Str(j, "name")));
                        break;
                    case "repeatChat":
                        Chat(j);
                        break;
                    case "shuffle":
                        Shuffle(j);
                        break;
                    case "autoStart":
                        Keep(l => l.autoStart = Bool(j, "on"));
                        break;
                    case "credentials":
                        Credentials(Str(j, "userId"));
                        break;
                    case "cloneAvatar":
                        await Clone(Int(j, "actor"), Picked(j, false));
                        break;
                    case "setStatus":
                        await SetProfile(j);
                        break;
                    case "rename":
                        await Rename(j);
                        break;
                    case "voice":
                        Voice(j);
                        break;
                    case "show":
                        SetShow(j);
                        break;
                    case "showSeek":
                        ShowSeek(j);
                        break;
                    case "voiceStop":
                        _tunes.Clear();
                        _play++;
                        ShowEnd();
                        _now = null;
                        Push(new { cmd = "voiceDone" }, once: true);
                        Log("panel", "info", "audio stopped");
                        break;
                    case "voiceSync":
                        if (j.TryGetProperty("on", out _))
                        {
                            _set.sync = Bool(j, "on");
                            Write("swarm.json", _set);
                        }
                        else
                            _resync = true;
                        break;
                    case "voiceNext":
                        _skip = true;
                        break;
                    case "voiceLoop":
                        _loop = Bool(j, "on");
                        break;
                    case "saveConfig":
                        SaveConfig(j);
                        break;
                    case "resetConfig":
                        lock (_lock)
                            _cfg = Defaults();
                        Write("config.json", _cfg);
                        Push(ConfigMsg());
                        Log("panel", "warn", "config reset to defaults");
                        Notify("Config reset", "", "success");
                        break;
                    case "generateAccount":
                        await Generate(Sys.Clamp(Int(j, "count"), 1, 20), Bool(j, "autoLogin"));
                        break;
                    case "apiLookupUser":
                        await Tool("api-user-result", api => LookupUser(api, Str(j, "query").Trim()));
                        break;
                    case "apiSendFriend":
                        await Tool("api-friend-result", api => SendFriend(api, Str(j, "userId").Trim()));
                        break;
                    case "apiGetFriends":
                        await Tool("api-friends-result", GetFriends);
                        break;
                    case "apiLookupGroup":
                        await Tool("api-group-result", api => LookupGroup(api, Str(j, "query").Trim()));
                        break;
                    case "apiJoinGroup":
                        await Tool("api-join-group-result", api => JoinGroup(api, Str(j, "groupId").Trim()));
                        break;
                    default:
                        Log("panel", "warn", "unknown command: " + cmd);
                        break;
                }
            }
            catch (Exception e)
            {
                Log("panel", "error", $"{cmd}: {e.Message}");
                Notify("That didn't work", e.Message, "error");
            }
        }

        private async Task Session(Func<Task> f)
        {
            await _session.WaitAsync();
            try
            {
                await f();
            }
            finally
            {
                _session.Release();
            }
        }

        private BotConfig Cfg(string user, string pass)
        {
            lock (_lock)
                return new()
                {
                    Host = Host,
                    ApiPort = ApiPort,
                    ApiUrl = ApiUrl,
                    PhotonHost = PhotonHost,
                    BotKey = _set.botKey,
                    Owner = Owner,
                    PhotonPort = PhotonPort,
                    World = World,
                    Instance = Instance,
                    Region = _cfg["region"],
                    Platform = _cfg["platform"],
                    UnityVersion = Dialect.Speaks == Game.V2018 ? "2017.4.15f1" : _cfg["unityVersion"],
                    ClientVersion = _cfg["clientVersion"],
                    Username = user,
                    Password = pass
                };
        }

        private LocalApi NewApi(string user, string pass)
        {
            var api = new LocalApi(Cfg(user, pass));
            if (!_lean)
                api.OnRequest += r => Push(r, busy: true);
            return api;
        }

        private Acct Find(string id)
        {
            lock (_lock)
                return _accts.FirstOrDefault(
                    a => a.Server == _set.server
                        && (a.UserId == id || a.User.Equals(id, StringComparison.OrdinalIgnoreCase)));
        }

        private List<Acct> Picked(JsonElement j, bool running)
        {
            var all = Mine().Where(a => !running || a.Bot != null).ToList();
            if (
                j.ValueKind != JsonValueKind.Object
                    || !j.TryGetProperty("ids", out var v)
                    || v.ValueKind != JsonValueKind.Array
                    || v.GetArrayLength() == 0)
                return all;
            var ids = v.EnumerateArray().Select(x => x.GetString()).ToHashSet();
            return all.Where(a => ids.Contains(a.Id)).ToList();
        }

        private List<LocalBot> InRoom(JsonElement j = default) => Picked(j, true)
            .Where(a => a.Bot?.InRoom == true)
            .Select(a => a.Bot)
            .ToList();

        public int ActorOf(string userId) => InRoom().SelectMany(b => b.Players)
            .Where(p => p.UserId == userId).Select(p => p.Actor).FirstOrDefault();

        private List<LocalBot> Need(JsonElement j = default)
        {
            var b = InRoom(j);
            if (b.Count == 0)
                Warn("No bot in an instance", "start some first");
            return b;
        }

        private HashSet<int> Ours(LocalBot near) => InRoom()
            .Where(b => b.Room == near.Room)
            .Select(b => b.Actor)
            .ToHashSet();

        private void Keep(string user, string pass, LocalApi api)
        {
            lock (_lock)
            {
                var a = Find(user);
                if (a == null)
                    _accts.Add(a = new Acct { User = user, Server = _set.server });
                a.Pass = pass;
                a.UserId = api.UserId;
                a.Display = api.DisplayName;
                if (a.Bot == null)
                    a.Api = api;
            }

            SaveAccounts();
        }

        private async Task SignIn(string user, string pass, bool register)
        {
            if (user == "" || pass == "")
            {
                Push(new { type = "loginStatus", text = "Enter a username and password." }, once: true);
                return;
            }

            try
            {
                var api = NewApi(user, pass);
                if (register)
                    await api.RegisterAsync();
                else
                    await api.SignInAsync();
                Keep(user, pass, api);
                Push(
                    new {
                        type = "loginStatus",
                        text = (register ? "Created and signed in as " : "Signed in as ") + api.DisplayName
                    },
                    once: true);
                Log(api.DisplayName, "success", register ? "account created" : "signed in");
                Notify(register ? "Account created" : "Signed in", api.DisplayName, "success");
            }
            catch (Exception e)
            {
                Push(new { type = "loginStatus", text = e.Message }, once: true);
                Log(user, "error", e.Message);
                Notify(register ? "Couldn't create the account" : "Couldn't sign in", e.Message, "error");
            }
        }

        private void Remove(string id, bool quiet = false)
        {
            var a = Find(id);
            if (a == null)
            {
                Warn("No such account");
                return;
            }

            Stop(a);
            lock (_lock)
                _accts.Remove(a);
            SaveAccounts();
            Renumber();
            if (!quiet)
                Log("panel", "warn", $"removed account: {a.Name}");
        }

        private async Task<bool> StartAll(List<Acct> bots, string world, string instance, bool exact)
        {
            await FindServer();
            using var gate = new SemaphoreSlim(bots.Count > 20 ? 4 : 10);
            var got = await Task.WhenAll(bots.Select(async a =>
            {
                await gate.WaitAsync();
                try
                {
                    return await Start(a, world, instance, exact);
                }
                finally
                {
                    gate.Release();
                }
            }));
            Renumber();
            ScheduleTrim();
            return got.Any(x => x);
        }

        private int _trimGen;
        public static bool InGame;

        private static void Compact()
        {
            if (InGame)
                return;
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                    System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, Sys.Aggressive, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(2, Sys.Aggressive, true, true);
            }
            catch
            {
            }
        }

        private void ScheduleTrim()
        {
            int g = System.Threading.Interlocked.Increment(ref _trimGen);
            _ = Task.Delay(3000).ContinueWith(_ =>
            {
                if (System.Threading.Volatile.Read(ref _trimGen) == g)
                    Compact();
            });
        }

        private async Task TrimLoop()
        {
            while (true)
            {
                await Task.Delay(45000);
                try
                {
                    long w = Environment.WorkingSet;
                    if (w > 140L << 20 && w > GC.GetTotalMemory(false) * 3)
                        Compact();
                }
                catch
                {
                }
            }
        }

        private async Task<bool> Start(Acct a, string world, string instance, bool exact = false)
        {
            await FindServer();
            if (a.Bot?.InRoom == true)
                return true;
            var bot = a.Bot;
            if (bot == null)
            {
                bot = new LocalBot(Cfg(a.User, a.Pass), a.Api ?? NewApi(a.User, a.Pass));
                bot.OnLog += (lvl, m) =>
                {
                    if (
                        lvl is "chat" or "roster"
                            && (!IsObserver(bot) || lvl == "roster" && Mine().Any(x => m.StartsWith(x.Name + " "))))
                        return;
                    Log(lvl is "roster" or "chat" ? "panel" : a.Name, lvl == "roster" ? "info" : lvl, m);
                };
                if (!_lean)
                    bot.OnTraffic += (dir, code, sender, data) =>
                    {
                        if (Watched)
                            Traffic(bot, dir, code, sender, data);
                    };
                bot.OnRaw += (sender, code, data) => Heard(bot, sender, code, data);
                bot.OnLost += () => _ = Reconnect(a, bot);
                bot.Driver = Drive;
                int[] aud = null;
                long audAt = 0;
                bot.Audience = () =>
                {
                    long n = Sys.TickCount64;
                    if (aud == null || n - audAt > 1000)
                    {
                        var ours = Ours(bot);
                        aud = bot.Players.Select(p => p.Actor).Where(x => !ours.Contains(x)).ToArray();
                        audAt = n;
                    }

                    return aud;
                };
            }

            Interlocked.Increment(ref _joining);
            try
            {
                await bot.JoinAsync(world, instance, exact);
                lock (_lock)
                {
                    a.Bot = bot;
                    a.Api = bot.Api;
                    a.UserId = bot.UserId;
                    a.Display = bot.DisplayName;
                    World = bot.World;
                    Instance = bot.Instance;
                    _exact = true;
                }

                if (a.Pipe == null && !_lean && !_accts.Any(x => x.Pipe != null))
                {
                    a.Pipe = new Pipeline(Cfg(a.User, a.Pass).ApiBase, () => bot.Api.AuthCookie);
                    a.Pipe.OnMessage += (t, c) => Live(a, t, c);
                }

                bot.SetMotion(_motion);
                Renumber();
                return true;
            }
            catch (Exception e)
            {
                Log(a.Name, "error", "could not join: " + e.Message);
                Notify($"{a.Name} couldn't join", e.Message, "error");
                return false;
            }
            finally
            {
                Interlocked.Decrement(ref _joining);
            }
        }

        private void Stop(Acct a)
        {
            Pipeline p;
            LocalBot b;
            lock (_lock)
            {
                p = a.Pipe;
                b = a.Bot;
                a.Pipe = null;
                a.Bot = null;
                a.Api = null;
            }

            p?.Stop();
            b?.Leave();
        }

        public void StopAll()
        {
            List<Acct> l;
            lock (_lock)
                l = _accts.ToList();
            foreach (var a in l)
                Stop(a);
        }

        private async Task ConnectAll()
        {
            List<Acct> l;
            l = Mine().Where(a => a.Bot?.InRoom != true).ToList();
            if (l.Count == 0)
            {
                if (Mine().Count == 0)
                    Warn("No saved accounts", "sign in or create one first");
                return;
            }

            await StartAll(l, World, Instance, _exact);
        }

        private async Task Reconnect(Acct a, LocalBot bot)
        {
            var(w, i) = (bot.World, bot.Instance);
            for (int wait = 1000;; wait = Math.Min(wait * 2, 15000))
            {
                await Task.Delay(wait);
                bool done = false;
                await Session(async () =>
                {
                    if (a.Bot != bot || bot.InRoom)
                    {
                        done = true;
                        return;
                    }

                    try
                    {
                        await bot.JoinAsync(w, i, true);
                        Renumber();
                        done = true;
                        Notify("Reconnected", a.Name, "success");
                    }
                    catch (Exception e)
                    {
                        Log(a.Name, "warn", $"reconnect failed: {e.Message}; trying again");
                    }
                });
                if (done)
                    return;
            }
        }

        private List<Acct> Running()
        {
            lock (_lock)
                return _accts.Where(a => a.Bot != null).ToList();
        }

        private async Task Travel(string world, string instance, bool direct)
        {
            if (world == "" || (direct && instance == ""))
            {
                Warn(
                    direct ? "Enter a World ID and Instance ID" : "Enter a World ID",
                    direct ? "" : "leave Instance ID blank for a new private instance");
                return;
            }

            var run = Running();
            if (run.Count == 0)
            {
                Warn("No bot connected", "start a bot first");
                return;
            }

            int c = world.IndexOf(':');
            if (c > 0)
            {
                if (instance == "")
                    instance = world[(c + 1)..];
                world = world[..c];
            }

            if (instance == "")
                instance = Tagged("invite", run[0], Region);
            await Go(run, world, instance);
        }

        private string Region
        {
            get
            {
                lock (_lock)
                    return _cfg["region"];
            }
        }

        private static string Tagged(string type, Acct owner, string region, string group = null)
        {
            var id = Sys.Random.Next(10000, 99999).ToString();
            var o = owner.UserId;
            string tag = type switch
            {
                "friends+" => $"~hidden({o})",
                "friends" => $"~friends({o})",
                "invite+" => $"~private({o})~canRequestInvite",
                "invite" => $"~private({o})",
                "group" => $"~group({group})~groupAccessType(members)",
                _ => ""
            };
            return $"{id}{tag}~region({region})" + (tag == "" ? "" : $"~nonce({Guid.NewGuid()})");
        }

        private async Task CreateInstance(string world, string type, string region)
        {
            var run = Running();
            if (run.Count == 0)
            {
                Warn("No bot running", "start a bot first");
                return;
            }

            if (!new[] { "us", "use", "usw", "eu", "jp" }.Contains(region))
                region = Region;
            string group = null;
            if (type == "group")
            {
                var(s, b) = await run[0].Api.GetAsync($"/users/{run[0].UserId}/groups");
                if (s != 200)
                    throw new Exception(LocalApi.ErrorOf(s, b));
                using var d = JsonDocument.Parse(b);
                if (d.RootElement.GetArrayLength() == 0)
                {
                    Warn("No group yet", $"{run[0].Name} has to join one first (People tab)");
                    return;
                }

                group = Str(d.RootElement[0], "id");
            }

            var inst = Tagged(type, run[0], region, group);
            if (await Go(run, world, inst))
            {
                Log("panel", "success", $"instance created: {World}:{Instance}");
                Notify("Instance opened", "", "success");
            }
        }

        private async Task<bool> Go(List<Acct> run, string world, string instance)
        {
            if (world != "home")
            {
                var(s, b) = await run[0].Bot.Api.GetAsync($"/worlds/{Uri.EscapeDataString(world)}");
                if (s == 404)
                {
                    Warn("World not on this server", world);
                    return false;
                }

                if (s != 200)
                    throw new Exception(LocalApi.ErrorOf(s, b));
            }

            foreach (var a in run)
                a.Bot.LeaveRoom();
            _exact = false;
            bool any = await StartAll(run, world, instance, false);
            return any;
        }

        private async Task Rejoin()
        {
            var run = Running();
            if (run.Count == 0)
            {
                Warn("No bot running", "start a bot first");
                return;
            }

            var(w, i) = (World, Instance);
            foreach (var a in run)
                a.Bot.LeaveRoom();
            await Task.Delay(500);
            await StartAll(run, w, i, _exact);
        }

        private void Say(string text, JsonElement j)
        {
            text = text.Trim();
            if (text != "")
                foreach (var b in Need(j))
                    b.Say(text);
        }

        private void Move(string mode, int target)
        {
            var style = mode switch
            {
                "idle" => "hold",
                "circle" => "spawnring",
                "follow" => "follow",
                "orbit" => "ring",
                _ => null
            };
            if (style == null)
            {
                Warn("Unknown movement", mode);
                return;
            }

            Apply(new Motion { Style = style, Target = target > 0 ? target.ToString() : "" }, InRoom(), true);
        }

        private void Pattern(JsonElement j)
        {
            double N(string k, double d, double lo, double hi) => j.TryGetProperty(k, out var v)
                && v.ValueKind == JsonValueKind.Number
                && Sys.IsFinite(v.GetDouble())
                ? Sys.Clamp(v.GetDouble(), lo, hi)
                : d;
            var m = new Motion
            {
                Style = Str(j, "style"),
                Target = Str(j, "target"),
                Radius = N("radius", 3, 0.3, 30),
                Rpm = N("rpm", 4, -60, 60),
                Height = N("height", 0, -5, 30),
                Spacing = N("spacing", 0, 0, 360),
                Step = N("step", 0, -3, 3),
                Copy = Bool(j, "copy"),
                At = j.TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Object
                    ? new Vec3(
                        (float)Sys.Clamp(Dbl(at, "x"), -5000, 5000), (float)Sys.Clamp(Dbl(at, "y"), -5000, 5000),
                        (float)Sys.Clamp(Dbl(at, "z"), -5000, 5000))
                    : null,
                Face = Str(j, "face")is "in" or "out" or "same" or "ahead" ? Str(j, "face") : "in"
            };
            if (!Patterns.Known(m.Style))
            {
                Warn("Unknown pattern", m.Style);
                return;
            }

            _shuffle = null;
            Apply(m, InRoom(j), !j.TryGetProperty("ids", out var ids) || ids.GetArrayLength() == 0);
        }

        private void Apply(Motion m, List<LocalBot> bots, bool everyone, bool quiet = false)
        {
            m.Group = ++_groups;
            if (everyone)
                _motion = m;
            if (bots.Count == 0)
            {
                if (!quiet)
                    Warn("No bot in an instance", "start some first");
                return;
            }

            for (int i = 0; i < bots.Count; i++)
                bots[i].SetMotion(m.For(i, bots.Count));
            Renumber();
            Log("panel", "info", $"{Bots(bots.Count)}: {m.Style}" + (m.Copy ? ", copying movement" : ""));
            if (m.Copy && !bots.Any(b => b.Players.Any(p => p.LastUpdate > 0)))
                Warn("Haven't read your movement yet", "it starts as soon as you move around in game");
        }

        private readonly object _numbering = new();

        private void Renumber()
        {
            SetRates();
            foreach (var b in InRoom())
                b.Trailing = _copying.Body && _copying.Trail;
            lock (_numbering)
                foreach (var g in InRoom().GroupBy(b => (b.Motion.Group, b.Room)))
                {
                    var l = g.ToList();
                    for (int i = 0; i < l.Count; i++)
                        if (l[i].Motion.Index != i || l[i].Motion.Count != l.Count)
                            l[i].SetMotion(l[i].Motion.For(i, l.Count));
                }
        }

        private bool Center(LocalBot b, string t, out Vec3 at, out float yaw, out int actor)
        {
            at = default;
            yaw = 0;
            actor = 0;
            var players = b.Players;
            var bots = InRoom().Where(x => x.Room == b.Room).ToList();
            var ours = bots.ToDictionary(x => x.Actor);
            var p = t != ""
                ? players.FirstOrDefault(x => x.UserId == t || x.Actor.ToString() == t)
                : players.FirstOrDefault(x => _set.meId != "" && x.UserId == _set.meId)
                    ?? players.FirstOrDefault(x => !ours.ContainsKey(x.Actor));
            if (p != null && !ours.ContainsKey(p.Actor))
            {
                at = p.Position;
                yaw = Patterns.YawOf(p.Rotation);
                actor = p.Actor;
                return true;
            }

            var o = p != null
                ? ours[p.Actor]
                : t != ""
                ? bots.FirstOrDefault(x => x.Actor.ToString() == t || x.UserId == t)
                : bots.FirstOrDefault();
            if (o == null)
                return false;
            actor = o.Actor;
            at = o.Position;
            return o != b;
        }

        private (Vec3, Quat) Drive(LocalBot b)
        {
            var m = b.Motion;
            var home = new Vec3(0, 1, 0);
            bool show = ShowPose(b, 0) != null;
            if (m.Style == "hold" && !show)
                return (b.Position, Quat.Identity);
            Vec3 c;
            float yaw = 0;
            int actor = 0;
            if (show)
            {
                var s = _show;
                bool there = s.Spot != null;
                c = s.Spot ?? home;
                if (!there && s.Around != "spawn")
                {
                    there = Center(b, s.Around, out var at, out var turn, out var who)
                        && !InRoom().Any(x => x.Room == b.Room && x.Actor == who);
                    if (there)
                    {
                        c = at;
                        yaw = turn;
                    }
                }

                if (ShowPose(b, yaw)is { } pose)
                {
                    double g = Sys.Clamp((LocalBot.Now - b.Changed) / 1.2, 0, 1);
                    g = g * g * (3 - 2 * g);
                    return (b.From + (c + pose.off - b.From) * (float)g, Quat.Yaw(pose.yaw));
                }
            }

            bool ok = m.At != null;
            if (ok)
                c = m.At.Value;
            else
                ok = Center(b, m.Target, out c, out yaw, out actor);
            double now = LocalBot.Now;
            if (m.Style == "spawnring" || !ok)
            {
                if (actor != 0 && actor == b.Actor && m.Target != "")
                    return (b.Position, Quat.Identity);
                c = home;
                yaw = 0;
            }

            if (m.Style == "follow" && ok)
            {
                var d = c - b.Position;
                return (d.Magnitude() > 1.5f ? b.Position + d * 0.08f : b.Position, Quat.Yaw(Patterns.Facing(d)));
            }

            bool beside = Patterns.Beside.Contains(m.Style);
            Vec3 Off(double t)
            {
                var o = Patterns.Offset(m, t);
                return beside ? Patterns.Turn(o, yaw) : o;
            }

            var off = Off(now);
            var to = c + off;
            float face = beside && m.Face == "in" || m.Face == "same"
                ? yaw
                : m.Face == "ahead"
                ? Patterns.Facing(Off(now + 0.05) - off)
                : m.Face == "out"
                ? Patterns.Facing(off)
                : Patterns.Facing(off * -1);
            double k = Sys.Clamp((now - b.Changed) / 1.2, 0, 1);
            k = k * k * (3 - 2 * k);
            return (b.From + (to - b.From) * (float)k, Quat.Yaw(face));
        }

        private void Heard(LocalBot bot, int sender, byte code, PV data)
        {
            if (sender <= 0 || !IsObserver(bot) || Ours(bot).Contains(sender))
                return;
            Capture(bot, sender, code, data);
            if (code == 6 && data?.Kind == "byte[]")
                WatchPortals(Rpc.Read(data.Bytes));
            CopyEvent(bot, sender, code, data);
            var p = Mirror.Observe(sender, code, data);
            if (p == null)
                return;
            if (p.PoseAt < 0 && p.Part == 1)
                return;
            foreach (var b in InRoom())
                if (
                    b.Motion.Copy
                        && b.Room == bot.Room
                        && Center(b, b.Motion.Target, out _, out _, out var a)
                        && a == sender)
                    b.MirrorNow(p, Drive(b).Item1);
        }

        private async Task JoinMe(string who, List<Acct> bots, bool say)
        {
            if (bots.Count == 0)
            {
                Warn("No bots yet", "generate some first");
                return;
            }

            var api = await AnyApi();
            if (who != "" && who != _set.meName)
            {
                var u = await UserBy(api, who);
                _set.meId = Str(u, "id");
                _set.meName = Str(u, "displayName");
                Write("swarm.json", _set);
            }

            if (_set.meId == "")
            {
                Warn("Who are you?", "type your in-game name first");
                return;
            }

            var at = Str(Json(Ok(await api.GetAsync($"/users/{_set.meId}"))), "location");
            if (!at.StartsWith("wrld_") && !at.StartsWith("wld_"))
            {
                if (say)
                    Warn(
                        $"{_set.meName} isn't in a world",
                        at == "offline" ? "they're offline" : "sign in to the game and load into a world first");
                return;
            }

            _lastSeenAt = at;
            int c = at.IndexOf(':');
            string world = at[..c];
            string inst = at[(c + 1)..];
            string bare = System.Text.RegularExpressions.Regex.Replace(inst, @"~region\([^)]*\)", "");
            var scout = bots.FirstOrDefault(a => a.Bot?.InRoom == true && a.Bot.Players.Any(p => p.UserId == _set.meId))
                ?? bots[0];
            string found = scout.Bot?.InRoom == true && scout.Bot.Players.Any(p => p.UserId == _set.meId)
                ? scout.Bot.Instance
                : null;
            foreach (var name in new[] { inst, bare, LocalBot.WithRegion(bare, "us") }.Distinct())
            {
                if (found != null)
                    break;
                scout.Bot?.LeaveRoom();
                if (!await Start(scout, world, name, true))
                    return;
                for (int i = 0; i < 3 && found == null; i++)
                {
                    if (scout.Bot.Players.Any(p => p.UserId == _set.meId))
                        found = name;
                    else
                        await Task.Delay(200);
                }
            }

            if (found == null)
            {
                Warn($"Couldn't find {_set.meName} in that instance", "they may have just left; try again");
                return;
            }

            var rest = bots.Where(a => a != scout && a.Bot?.Room != $"{world}:{found}").ToList();
            foreach (var a in rest)
                a.Bot?.LeaveRoom();
            await StartAll(rest, world, found, true);
            World = world;
            Instance = found;
            _exact = true;
            Renumber();
            Notify("Bots are with you", $"{bots.Count(a => a.Bot?.InRoom == true)} in your instance", "success");
        }

        private async Task FollowLoop()
        {
            while (true)
            {
                await Task.Delay(4000);
                try
                {
                    var run = Running();
                    if (!_set.follow || _set.meId == "" || run.Count == 0)
                        continue;
                    var at = Str(Json(Ok(await (await AnyApi()).GetAsync($"/users/{_set.meId}"))), "location");
                    if ((at.StartsWith("wrld_") || at.StartsWith("wld_")) && at != _lastSeenAt)
                        await Session(() => JoinMe("", Running(), false));
                }
                catch
                {
                }
            }
        }

        private sealed class Tune
        {
            public string Name;
            public List<byte[]> Frames;
            public HashSet<string> Ids;
            public bool Show, Silent;
            public int From;
        }

        private readonly System.Collections.Concurrent.ConcurrentQueue<Tune> _tunes = new();
        private volatile int _play;
        private volatile bool _loop, _skip;
        private Tune _now;
        private volatile int _frame;

        private void Voice(JsonElement j)
        {
            var raw = Convert.FromBase64String(Str(j, "frames"));
            var frames = new List<byte[]>();
            for (int o = 0; o + 2 <= raw.Length;)
            {
                int n = BitConverter.ToUInt16(raw, o);
                o += 2;
                if (n == 0 || n > 640 || o + n > raw.Length)
                    throw new Exception("bad audio data");
                frames.Add(raw[o..(o + n)]);
                o += n;
            }

            Play(j, frames);
        }

        public void PlayFrames(string name, List<byte[]> frames, bool queue, bool loop) =>
            Play(JsonSerializer.SerializeToElement(new { name, queue, loop }), frames);

        private void Play(JsonElement j, List<byte[]> frames)
        {
            var ids = Picked(j, false).Select(a => a.Id).ToHashSet();
            if (Need(j).Count == 0 || frames.Count == 0)
            {
                Push(new { cmd = "voiceDone" }, once: true);
                return;
            }

            if (j.TryGetProperty("loop", out _))
                _loop = Bool(j, "loop");
            bool queue = Bool(j, "queue") && _now != null;
            if (!queue)
                _tunes.Clear();
            bool show = Bool(j, "show");
            if (show && j.TryGetProperty("keys", out var keys))
                SetShow(keys);
            _tunes.Enqueue(
                new Tune {
                    Name = Str(j, "name"), Frames = frames, Ids = ids, Show = show, Silent = show && Bool(j, "silent"),
                    From = show ? Sys.Clamp((int)(Dbl(j, "from") * 50), 0, frames.Count - 1) / 2 * 2 : 0
                });
            Notify(queue ? "Queued" : "Playing", $"{Str(j, "name")} ({frames.Count * 0.02:0}s)", "success");
            if (queue)
                return;
            _speech = null;
            int run = ++_play;
            new Thread(() =>
            {
                try
                {
                    PlayAll(run);
                }
                catch (Exception e)
                {
                    Log("panel", "error", "playing stopped: " + e.Message);
                }
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        }


        private const int Lead = 120;
        private const int Rest = 32;

        private const int Every = 1000, Turn = 40;
        private volatile bool _resync;
        private long _voiceEnd;

        internal static bool Resting(int i, int bot, int bots, bool auto)
        {
            if (!auto || bots < 2 || i < Every)
                return false;
            int at = i % Every, groups = Math.Min(4, bots);
            return at < groups * Turn && at / Turn == bot % groups && at % Turn < Rest;
        }

        private void PlayAll(int run)
        {
            int number = 0;
            long quiet = Interlocked.Read(ref _voiceEnd) + Rest * 20 - Sys.TickCount64;
            if (quiet > 0)
                Thread.Sleep((int)Math.Min(quiet, Rest * 20));
            while (_play == run && _tunes.TryDequeue(out var t))
            {
                do
                {
                    _now = t;
                    _skip = false;
                    var clock = Stopwatch.StartNew();
                    int from = t.From, i = from, all = 0, turn = 0;
                    t.From = 0;
                    long Played() => clock.ElapsedMilliseconds + from * 20L;
                    if (t.Show)
                    {
                        LineUp(InRoom().Where(b => t.Ids.Contains(b.UserId)));
                        ShowStart(from / 50.0, clock);
                    }
                    else
                        ShowEnd();
                    List<LocalBot> bots = null;
                    int on = InRoom().Count(b => t.Ids.Contains(b.UserId));
                    Log(
                        "panel", "info",
                        $"playing {t.Name} on {Bots(on)}");
                    var times = InRoom()
                        .Where(b => t.Ids.Contains(b.UserId))
                        .Select(b => b.ServerTime)
                        .OrderBy(x => x)
                        .ToList();
                    int zero = unchecked((times.Count > 0 ? times[times.Count / 2] : 0) + Lead - from * 20);
                    var hush = Hush(t.Frames);
                    while (i < t.Frames.Count && _play == run && !_skip)
                    {
                        while (i < t.Frames.Count && i * 20L <= Played())
                        {
                            if (Played() - i * 20L > 400)
                            {
                                int skip = (int)(Played() / 20) - i;
                                i += skip;
                                number += skip;
                                bots = null;
                                _resync = true;
                                if (i >= t.Frames.Count)
                                    break;
                            }

                            if (t.Show)
                            {
                                if (bots == null || i % 24 == 0)
                                {
                                    var here = InRoom().Where(b => t.Ids.Contains(b.UserId)).ToList();
                                    if (here.Count != _line.Count || here.Any(b => !_line.ContainsKey(b)))
                                    {
                                        LineUp(here);
                                        Glide();
                                    }
                                }

                                Cues(i / 50.0);
                            }

                            if (bots == null || i % 24 == 0)
                            {
                                bots = InRoom()
                                    .Where(b => t.Ids.Contains(b.UserId))
                                    .OrderBy(b => b.UserId, StringComparer.Ordinal)
                                    .ToList();
                            }

                            if (_resync)
                            {
                                _resync = false;
                                all = i + Rest;
                            }

                            var pair = t.Frames.GetRange(i, Math.Min(2, t.Frames.Count - i));
                            int time = unchecked(zero + i * 20);
                            turn++;
                            if (i >= all && !hush[i] && !t.Silent)
                                for (int k = 0; k < bots.Count; k++)
                                {
                                    int n = (k + turn) % bots.Count;
                                    if (!Resting(i, n, bots.Count, _set.sync))
                                        try
                                        {
                                            bots[n].SendVoice(pair, number, time);
                                        }
                                        catch
                                        {
                                        }
                                }

                            i += pair.Count;
                            number += pair.Count;
                            _frame = i;
                            Interlocked.Exchange(ref _voiceEnd, Sys.TickCount64);
                        }

                        Thread.Sleep(4);
                    }

                    if (_play == run && (_loop || !_tunes.IsEmpty))
                        Thread.Sleep(Rest * 20);
                }
                while (_loop && _play == run && !_skip && _tunes.IsEmpty);
            }

            if (_play != run)
                return;
            ShowEnd();
            _now = null;
            _play++;
            Log("panel", "info", "voice clip finished");
            Push(new { cmd = "voiceDone" }, once: true);
        }

        internal static bool[] Hush(List<byte[]> frames)
        {
            var h = new bool[frames.Count];
            for (int i = 0; i < frames.Count;)
            {
                int j = i;
                while (j < frames.Count && frames[j].Length <= 8)
                    j++;
                if (j - i >= Rest + 6)
                    for (int k = i + 2; k < j - 4; k++)
                        h[k] = true;
                i = Math.Max(j, i + 1);
            }

            return h;
        }

        private readonly Dictionary<LocalBot, List<int>> _portals = new();
        private const string Spawner = ":2/";
        private const int PortalSeconds = 30;

        private async Task Portal(JsonElement j)
        {
            var bots = Need(j);
            if (bots.Count == 0)
                return;
            var(world, inst, name) = await Destination(bots[0].Api, Str(j, "to").Trim());
            int n = 0;
            foreach (var b in bots)
            {
                Center(b, b.Motion.Target, out var c, out var yaw, out _);
                var at = b.Position;
                if (Str(j, "where") != "bots")
                    at = c + Patterns.Turn(new Vec3(0, 0, 2), yaw + 360f * n / bots.Count);
                else if (c.Magnitude() > 0 && Math.Abs(at.y - c.y) < 1)
                    at.y = c.y;
                var away = at - c;
                int id = b.NextObject();
                n++;
                b.Call(
                    new Rpc(
                        Spawner, "_InstantiateObject", 4, 0, "Portals/PortalInternalDynamic", at,
                        Quat.Yaw(Patterns.Facing(away)), id));
                b.Call(new Rpc(Spawner, "_SendOnSpawn", 0, 4, id));
                b.Call(new Rpc(Rpc.View(id), "ConfigurePortal", 7, 7, world, inst, 0));
                lock (_portals)
                {
                    if (!_portals.TryGetValue(b, out var mine))
                        _portals[b] = mine = new();
                    mine.Add(id);
                }

                _ = KeepOpen(b, id);
            }

            Log("panel", "success", $"{n} portal(s) to {name}, open for {PortalSeconds} seconds");
        }

        private async Task KeepOpen(LocalBot b, int id)
        {
            var clock = Stopwatch.StartNew();
            int actor = b.Actor;
            while (clock.Elapsed.TotalSeconds < PortalSeconds)
            {
                bool open;
                lock (_portals)
                    open = _portals.TryGetValue(b, out var mine) && mine.Contains(id);
                if (!open || !b.InRoom || b.Actor != actor)
                    return;
                b.Call(new Rpc(Rpc.View(id), "SetTimerRPC", 7, 7, (float)clock.Elapsed.TotalSeconds));
                await Task.Delay(1000);
            }

            Close(b, id, actor);
        }

        private Rpc _closing = new(Spawner, "_DestroyObject", 0, 4);

        private void WatchPortals(Rpc c)
        {
            if (
                c != null
                    && c.Name.Contains("Destroy")
                    && c.Args.Length == 1
                    && c.Args[0] is int
                    && c.Name + c.For + c.Kind + c.Path != _closing.Name + _closing.For + _closing.Kind + _closing.Path)
            {
                _closing = c;
                Log("panel", "info", "saw how your game closes a portal: " + c.Name);
            }
        }

        private bool Close(LocalBot b, int id, int actor)
        {
            lock (_portals)
                if (!_portals.TryGetValue(b, out var mine) || !mine.Remove(id))
                    return false;
            if (b.InRoom && b.Actor == actor)
                b.Call(new Rpc(_closing.Path, _closing.Name, _closing.For, _closing.Kind, id));
            return true;
        }

        private void ClearPortals(List<Acct> l)
        {
            int n = 0;
            foreach (var b in l.Where(a => a.Bot != null).Select(a => a.Bot))
            {
                List<int> mine;
                lock (_portals)
                    mine = _portals.TryGetValue(b, out var m) ? m.ToList() : new();
                foreach (var id in mine)
                    if (Close(b, id, b.Actor))
                        n++;
            }

            Log("panel", "info", $"{n} portal(s) closed");
        }

        private static async Task<(string world, string inst, string name)> Destination(LocalApi api, string to)
        {
            int c = to.IndexOf(':');
            string inst = c > 0 ? to[(c + 1)..] : Sys.Random.Next(10000, 99999).ToString();
            string world = c > 0 ? to[..c] : to;
            if (world == "")
                world = await api.HomeWorldAsync();
            if (world.StartsWith("wrld_") || world.StartsWith("wld_"))
            {
                var w = Json(Ok(await api.GetAsync($"/worlds/{Uri.EscapeDataString(world)}")));
                return (world, inst, Str(w, "name"));
            }

            var hits = Json(Ok(await api.GetAsync($"/worlds?n=5&search={Uri.EscapeDataString(world)}")))
                .EnumerateArray()
                .ToList();
            var hit = hits.FirstOrDefault(h => Str(h, "name").Equals(world, StringComparison.OrdinalIgnoreCase));
            if (hit.ValueKind != JsonValueKind.Object && hits.Count == 1)
                hit = hits[0];
            if (hit.ValueKind != JsonValueKind.Object)
                throw new Exception(
                    hits.Count == 0
                        ? $"no world called \"{world}\" on this server"
                        : "which one: " + string.Join(", ", hits.Select(h => Str(h, "name"))));
            return (Str(hit, "id"), inst, Str(hit, "name"));
        }

        private string Captures => Path.Combine(_dir, "recordings");

        private StreamWriter _rec;
        private long _recAt;
        private readonly object _recLock = new();

        private void Record(bool on)
        {
            lock (_recLock)
            {
                if (_rec != null)
                {
                    _rec.Dispose();
                    _rec = null;
                    Notify("Recording saved", Captures, "success");
                    if (on)
                        return;
                }

                if (!on)
                    return;
                if (Need().Count == 0)
                    return;
                Directory.CreateDirectory(Captures);
                _rec = new StreamWriter(Path.Combine(Captures, $"game-{DateTime.Now:yyyyMMdd-HHmmss}.jsonl"));
                _recAt = Sys.TickCount64;
                foreach (var b in InRoom())
                    _rec.WriteLine(JsonSerializer.Serialize(new { bot = b.Actor }));
                Notify("Recording for 60 seconds", "walk, look around, wave your hands, talk, drop a portal");
            }

            _ = Task.Delay(60000).ContinueWith(_ =>
            {
                bool still;
                lock (_recLock)
                    still = _rec != null && Sys.TickCount64 - _recAt >= 59000;
                if (still)
                    Record(false);
            });
        }

        private void Capture(LocalBot b, int sender, byte code, PV d)
        {
            lock (_recLock)
                _rec?.WriteLine(
                    JsonSerializer.Serialize(
                        new {
                            t = Sys.TickCount64 - _recAt, sender, code, kind = d?.Kind,
                            hex = d?.Raw == null ? "" : Sys.ToHexString(d.Raw)
                        }));
        }

        private object Swarm()
        {
            var t = _now;
            bool rec;
            lock (_recLock)
                rec = _rec != null;
            return new
            {
                cmd = "swarm",
                server = _set.server,
                found = _found || _set.server == "",
                hasKey = _set.botKey != "",
                me = _set.meName,
                meHere = InRoom().Any(b => b.Players.Any(p => p.UserId == _set.meId && _set.meId != "")),
                follow = _set.follow,
                fast = _fast,
                mimic = CopyingMsg(),
                speech = SpeechMsg(),
                act = _acting?.What ?? "",
                recording = rec,
                tune = t == null ? null : new
                {
                    name = t.Name,
                    at = _frame / 50,
                    of = t.Frames.Count / 50,
                    queued = _tunes.Count,
                    show = t.Show,
                    pos = t.Show ? Math.Round(SongAt(), 2) : 0
                },
                loop = _loop,
                sync = _set.sync
            };
        }

        private async Task Clone(int actor, List<Acct> bots)
        {
            var id = InRoom()
                .SelectMany(b => b.Players)
                .FirstOrDefault(p => p.Actor == actor && p.AvatarId != "")?.AvatarId ?? InRoom()
                .FirstOrDefault(b => b.Actor == actor)?.AvatarId;
            if (string.IsNullOrEmpty(id))
                Warn("Their avatar isn't known yet", "try again in a moment");
            else
                await WearOne(id, bots);
        }

        private void SaveConfig(JsonElement j)
        {
            lock (_lock)
                foreach (var k in _cfg.Keys.ToList())
                {
                    var v = Str(j, k).Trim();
                    if (v != "")
                        _cfg[k] = v;
                }

            Write("config.json", _cfg);
            Push(ConfigMsg());
            Notify("Config saved", "used the next time a bot starts", "success");
        }

        private async Task<LocalApi> AnyApi()
        {
            await FindServer();
            var l = Mine();
            var a = l.FirstOrDefault(x => x.Bot != null)
                ?? l.FirstOrDefault()
                ?? throw new Exception("Generate or sign in to an account first.");
            var api = a.Bot?.Api ?? a.Api;
            if (api == null)
                lock (_lock)
                    a.Api = api = NewApi(a.User, a.Pass);
            if (api.AuthCookie == null || !await api.SessionAliveAsync())
                await api.SignInAsync();
            return api;
        }

        private async Task Tool(string target, Func<LocalApi, Task<string>> f)
        {
            try
            {
                ApiResult(target, await f(await AnyApi()));
            }
            catch (Exception e)
            {
                ApiResult(target, e.Message);
            }
        }

        private static string Ok((int s, string b) r) => r.s == 200
            ? r.b
            : throw new Exception(LocalApi.ErrorOf(r.s, r.b));

        private static async Task<JsonElement> UserBy(LocalApi api, string q)
        {
            if (q.StartsWith("usr_"))
                return Json(Ok(await api.GetAsync($"/users/{Uri.EscapeDataString(q)}")));
            var hits = Json(Ok(await api.GetAsync($"/users?n=5&search={Uri.EscapeDataString(q)}")))
                .EnumerateArray()
                .ToList();
            var exact = hits.Where(h => Str(h, "displayName").Equals(q, StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count > 0)
                return exact[0];
            if (hits.Count == 1)
                return hits[0];
            throw new Exception(
                hits.Count == 0
                    ? $"No user matches \"{q}\"."
                    : "Did you mean: " + string.Join(", ", hits.Select(h => Str(h, "displayName"))));
        }

        private static async Task<string> LookupUser(LocalApi api, string q)
        {
            var u = await UserBy(api, q);
            string Line(string k, string v) => v == "" ? "" : $"\n{k, -9}{v}";
            return Str(u, "displayName") + Line("id", Str(u, "id")) + Line("state", Str(u, "state"))
            + Line("status", Str(u, "status")) + Line("message", Str(u, "statusDescription"))
            + Line("location", Str(u, "location")) + Line("bio", Str(u, "bio")) + Line("joined", Str(u, "date_joined"));
        }

        private static async Task<string> SendFriend(LocalApi api, string q)
        {
            var u = await UserBy(api, q);
            Ok(await api.PostAsync($"/user/{Str(u, "id")}/friendRequest"));
            return $"Friend request sent from {api.DisplayName} to {Str(u, "displayName")}.";
        }

        private static async Task<string> GetFriends(LocalApi api)
        {
            var on = Json(Ok(await api.GetAsync("/auth/user/friends?offline=false")))
                .EnumerateArray()
                .Select(f => "● " + Str(f, "displayName"));
            var off = Json(Ok(await api.GetAsync("/auth/user/friends?offline=true")))
                .EnumerateArray()
                .Select(f => "○ " + Str(f, "displayName") + "  (offline)");
            var all = on.Concat(off).ToList();
            return all.Count == 0
                ? $"{api.DisplayName} has no friends yet."
                : $"{api.DisplayName}: {all.Count} friend(s)\n" + string.Join("\n", all);
        }

        private static async Task<string> LookupGroup(LocalApi api, string q)
        {
            var l = q.StartsWith("grp_") ? new List<JsonElement>
            {
                Json(Ok(await api.GetAsync($"/groups/{Uri.EscapeDataString(q)}")))
            }

            : Json(Ok(await api.GetAsync($"/groups?n=10&query={Uri.EscapeDataString(q)}"))).EnumerateArray().ToList();
            return l.Count == 0
                ? $"No group matches \"{q}\"."
                : string.Join(
                    "\n\n",
                    l.Select(
                        g =>
                            $"{Str(g, "name")} [{Str(g, "shortCode")}]\nid       {Str(g, "id")}\nmembers  {Int(g, "memberCount")}"
                        + (Str(g, "description") == "" ? "" : "\nabout    " + Str(g, "description"))));
        }

        private async Task<string> JoinGroup(LocalApi api, string id)
        {
            var run = Running();
            var apis = run.Count > 0 ? run.Select(a => a.Bot.Api).ToList() : new List<LocalApi> { api };
            var done = new List<string>();
            foreach (var x in apis)
            {
                var r = await x.PostAsync($"/groups/{Uri.EscapeDataString(id)}/join");
                done.Add(
                    r.status == 200
                        ? $"{x.DisplayName}: joined"
                        : $"{x.DisplayName}: {LocalApi.ErrorOf(r.status, r.body)}");
            }

            return string.Join("\n", done);
        }

        private static async Task<string[]> AvatarIds(LocalApi api) => Json(Ok(await api.GetAsync("/avatars?n=100")))
            .EnumerateArray()
            .Where(
                a => !a.TryGetProperty("unityPackages", out var u)
                    || u.ValueKind != JsonValueKind.Array
                    || u.GetArrayLength() == 0
                    || u.EnumerateArray().Any(x => Str(x, "platform") == "standalonewindows"
                        && Dialect.Loads(Str(x, "unityVersion"))))
            .Select(a => Str(a, "id"))
            .ToArray();

        private async Task Generate(int count, bool start)
        {
            await FindServer();
            string[] avatars = null;
            var made = new List<Acct>();
            for (int i = 0; i < count; i++)
            {
                Push(
                    new {
                        cmd = "genUpdate", index = i, status = "working", statusText = "Creating",
                        detail = "picking a name", avatar = "/logo.svg"
                    },
                    once: true);
                try
                {
                    LocalApi api = null;
                    string user = null, pass = Names.Password();
                    for (int k = 0;; k++)
                    {
                        user = Names.Name();
                        api = NewApi(user, pass);
                        try
                        {
                            await api.RegisterAsync();
                            break;
                        }
                        catch (Exception e)when (e.Message.Contains("taken") && k < 5)
                        {
                        }
                    }

                    Keep(user, pass, api);
                    made.Add(Find(user));
                    var(status, text, bio) = Names.Profile();
                    try
                    {
                        await api.SendAsync(
                            "PUT", $"/users/{api.UserId}",
                            JsonSerializer.Serialize(new { status, statusDescription = text, bio }));
                        avatars ??= await AvatarIds(api);
                        if (avatars.Length > 0)
                            await api.SendAsync("PUT", $"/avatars/{Names.One(avatars)}/select");
                    }
                    catch
                    {
                    }

                    Push(
                        new {
                            cmd = "genUpdate", index = i, status = "done", statusText = "Saved", name = user,
                            detail = $"\"{text}\"",
                            creds = new { username = user, password = pass, email = "none needed", userId = api.UserId }
                        },
                        once: true);
                    Log(user, "success", "account created");
                }
                catch (Exception e)
                {
                    bool full = e.Message.Contains("Too many");
                    var why = full ? "the server's hourly sign-up limit; add your bot key" : e.Message;
                    for (int k = i; k < (full ? count : i + 1); k++)
                        Push(
                            new {
                                cmd = "genUpdate", index = k, status = "error", statusText = "Failed",
                                name = "Not created", detail = why
                            },
                            once: true);
                    if (!full)
                        Log("panel", "error", "account not created: " + why);
                    if (full)
                    {
                        Warn("Sign-up limit reached", "add your bot key (nebula-vrc bot-key on the VPS)");
                        break;
                    }
                }
            }

            Push(new { cmd = "genUpdate", allDone = true }, once: true);
            if (made.Count > 0)
                Notify($"{made.Count} account(s) saved", "", "success");
            if (start)
                await Session(() => StartAll(made, World, Instance, _exact));
        }

        private bool IsObserver(LocalBot b)
        {
            lock (_lock)
            {
                var o = _accts.FirstOrDefault(a => a.Bot?.InRoom == true && a.Bot.Room == b.Room);
                return o == null || o.Bot == b;
            }
        }

        private readonly Dictionary<(string, int, byte), long> _shown = new();

        private void Traffic(LocalBot bot, string dir, byte code, int sender, Func<object> data)
        {
            if (dir == "in" && !IsObserver(bot))
                return;
            string detail = null;
            if (code is 8 or 34 or 35)
                return;
            if (code is Ev.PlayerSerialization or Ev.Voice)
            {
                long now = Sys.TickCount64;
                lock (_shown)
                {
                    if (_shown.TryGetValue((dir, sender, code), out var t) && now - t < 500)
                        return;
                    _shown[(dir, sender, code)] = now;
                }

                detail = "sampled, 2 per second";
            }

            string json;
            try
            {
                json = JsonSerializer.Serialize(data());
            }
            catch (Exception e)
            {
                json = JsonSerializer.Serialize(new { undecoded = e.Message });
            }

            Push(
                new {
                    type = "event", time = DateTime.Now.ToString("HH:mm:ss.fff"), code, name = Ev.NameOf(code), sender,
                    dir, json, detail
                },
                busy: true);
        }

        private void Live(Acct a, string type, JsonElement c)
        {
            string who = c.TryGetProperty("user", out var u) ? Str(u, "displayName") : "";
            if (type == "notification")
            {
                Log(a.Name, "info", $"{Str(c, "type")} from {Str(c, "senderUsername")}");
                Notify(
                    Str(c, "type") == "friendRequest" ? "Friend request" : "Notification",
                    $"{Str(c, "senderUsername")} → {a.Name}");
            }
            else if (type == "friend-add")
                Log(a.Name, "success", $"now friends with {who}");
            else if (type == "friend-online")
                Log(a.Name, "info", $"{who} came online");
        }

        private object Status()
        {
            var bots = InRoom();
            var b = bots.FirstOrDefault();
            string kind = "—";
            if (b != null)
                kind = b.Instance.Contains("~hidden(")
                    ? "friends+"
                    : b.Instance.Contains("~friends(")
                    ? "friends"
                    : b.Instance.Contains("~private(")
                    ? (b.Instance.Contains("~canRequestInvite") ? "invite+" : "invite")
                    : b.Instance.Contains("~group(")
                    ? "group"
                    : "public";
            string region = b == null
                ? ""
                : System.Text.RegularExpressions.Regex.Match(b.Instance, @"~region\((\w+)\)").Groups[1].Value;
            bool pipe;
            int run;
            lock (_lock)
            {
                pipe = _accts.Any(a => a.Pipe?.Connected == true);
                run = _accts.Count(a => a.Bot != null);
            }

            return new
            {
                type = "status",
                photon = b != null ? "Connected" : _joining > 0 ? "Connecting" : run > 0 ? "Signed in" : "Idle",
                pipeline = pipe ? "Connected" : "Offline",
                room = b?.Room ?? "None",
                players = b == null ? 0 : b.Players.Count + 1,
                worldName = b?.World ?? "Not connected",
                instanceId = b?.Instance ?? "—",
                region = region == "" ? "—" : region,
                instanceType = kind
            };
        }

        private object Accounts()
        {
            lock (_lock)
                return new
                {
                    type = "accounts",
                    list = _accts.Where(a => a.Server == _set.server)
                        .Select(
                            a => new {
                                userId = a.Id, username = a.User, displayName = a.Name, active = a.Bot != null,
                                inRoom = a.Bot?.InRoom == true, style = a.Bot?.InRoom == true ? a.Bot.Motion.Style : "",
                                avatarId = Wearing(a), actor = a.Bot?.InRoom == true ? a.Bot.Actor : 0
                            })
                        .ToArray()
                };
        }

        private object Players()
        {
            var bots = InRoom();
            bots = bots.Where(b => b.Room == bots[0].Room).ToList();
            var ours = bots.Select(b => b.Actor).ToHashSet();
            object Row(int actor, string name, string uid, string av, bool local, Vec3 p) => new
            {
                actor,
                name,
                userId = uid ?? "",
                avatarId = av ?? "",
                isLocal = local,
                x = Math.Round(p.x, 2),
                y = Math.Round(p.y, 2),
                z = Math.Round(p.z, 2)
            };
            var rows = bots.Select(b => Row(b.Actor, b.DisplayName, b.UserId, b.AvatarId, true, b.Position)).Concat(
                bots.Take(1)
                    .SelectMany(b => b.Players)
                    .Where(p => !ours.Contains(p.Actor))
                    .Select(p => Row(p.Actor, p.Name, p.UserId, p.AvatarId, false, p.Position)));
            return new { type = "players", list = rows.ToArray() };
        }

        private object ConfigMsg()
        {
            lock (_lock)
            {
                var c = new Dictionary<string, object> { ["type"] = "config" };
                foreach (var kv in _cfg)
                    c[kv.Key] = kv.Value;
                return c;
            }
        }

        private static JsonElement Json(string s)
        {
            using var d = JsonDocument.Parse(s);
            return d.RootElement.Clone();
        }

        private static string Str(JsonElement j, string k) => j.TryGetProperty(k, out var v)
            && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : "";

        private static int Int(JsonElement j, string k) => j.TryGetProperty(k, out var v)
            && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt32(out var i)
            ? i
            : 0;

        private static double Dbl(JsonElement j, string k) => j.TryGetProperty(k, out var v)
            && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble()
            : 0;

        private static bool Bool(JsonElement j, string k) => j.TryGetProperty(k, out var v)
            && v.ValueKind == JsonValueKind.True;
    }
}
