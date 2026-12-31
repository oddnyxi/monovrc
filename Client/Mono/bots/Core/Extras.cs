// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public sealed partial class BotManager
    {
        private sealed class Setup
        {
            public string name { get; set; }
            public string style { get; set; } = "ring";
            public string face { get; set; } = "in";
            public bool copy { get; set; }
            public double radius { get; set; } = 3;
            public double rpm { get; set; } = 4;
            public double height { get; set; }
            public double spacing { get; set; }
            public double step { get; set; }
            public Dictionary<string, string> avatars { get; set; } = new();
        }

        private sealed class Library
        {
            public List<string> favorites { get; set; } = new();
            public List<string> recent { get; set; } = new();
            public List<Setup> setups { get; set; } = new();
            public List<string> lines { get; set; } = new();
            public int linesEvery { get; set; } = 60;
            public bool autoStart { get; set; }
        }

        private Library _lib = new();
        private readonly object _libLock = new();

        private void Keep(Action<Library> change)
        {
            lock (_libLock)
            {
                change(_lib);
                Write("library.json", _lib);
            }
        }

        private object LibraryMsg()
        {
            lock (_libLock)
                return new
                {
                    cmd = "library",
                    _lib.favorites,
                    _lib.recent,
                    _lib.lines,
                    _lib.linesEvery,
                    _lib.autoStart,
                    setups = _lib.setups.Select(s => new { s.name, s.style, avatars = s.avatars.Count }).ToArray(),
                    chatting = _chat != null,
                    shuffling = _shuffle != null
                };
        }

        private static string AvatarId(string text)
        {
            var m = Regex.Match(text ?? "", @"avtr_[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        private async Task<LocalApi> ApiFor(Acct a)
        {
            await FindServer();
            var api = a.Bot?.Api ?? a.Api;
            if (api == null)
                lock (_lock)
                    a.Api = api = NewApi(a.User, a.Pass);
            if (api.AuthCookie == null || !await api.SessionAliveAsync())
                await api.SignInAsync();
            return api;
        }

        private static async Task Each<T>(IEnumerable<T> items, Func<T, Task> f)
        {
            using var gate = new SemaphoreSlim(6);
            await Task.WhenAll(items.Select(async x =>
            {
                await gate.WaitAsync();
                try
                {
                    await f(x);
                }
                finally
                {
                    gate.Release();
                }
            }));
        }

        private async Task WearAll(List<(Acct a, string id)> plan)
        {
            if (plan.Count == 0)
            {
                Warn("No bots yet", "make some first");
                return;
            }

            string name = null, why = null;
            int ok = 0;
            var used = new HashSet<string>();
            await Each(plan, async p =>
            {
                try
                {
                    string n;
                    if (p.a.Bot?.InRoom == true)
                        n = await p.a.Bot.WearAsync(p.id);
                    else
                        n = await (await ApiFor(p.a)).WearAsync(p.id);
                    lock (used)
                    {
                        p.a.Avatar = p.id;
                        name = n;
                        ok++;
                        used.Add(p.id);
                    }
                }
                catch (Exception e)
                {
                    lock (used)
                        why = e.Message;
                }
            });
            if (used.Count > 0)
            {
                Keep(l =>
                {
                    l.recent.RemoveAll(used.Contains);
                    l.recent.InsertRange(0, used);
                    if (l.recent.Count > 24)
                        l.recent.RemoveRange(24, l.recent.Count - 24);
                });
                SaveAccounts();
            }

            if (ok > 0)
            {
                var what = used.Count == 1 ? name : $"{used.Count} different avatars";
                Log("panel", "success", $"{Bots(ok)} now wearing {what}");
                Notify("Avatar changed", $"{Bots(ok)}: {what}", "success");
            }

            if (why != null)
                Warn($"{Bots(plan.Count - ok)} couldn't change avatar", why);
        }

        private Task WearOne(string text, List<Acct> bots)
        {
            var id = AvatarId(text);
            if (id == null)
            {
                Warn("That isn't an avatar ID", "it looks like avtr_ followed by a long code");
                return Task.CompletedTask;
            }

            return WearAll(bots.Select(a => (a, id)).ToList());
        }

        private Task WearMix(JsonElement j)
        {
            var ids = j.TryGetProperty("avatarIds", out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray()
                .Select(x => AvatarId(x.GetString()))
                .Where(x => x != null)
                .Distinct()
                .OrderBy(_ => Sys.Random.Next())
                .ToList() : new();
            if (ids.Count == 0)
            {
                Warn("No avatars to pick from");
                return Task.CompletedTask;
            }

            return WearAll(Picked(j, false).Select((a, i) => (a, ids[i % ids.Count])).ToList());
        }

        private readonly Dictionary<string, (long at, string json)> _lists = new();

        public async Task<string> ListAsync(string kind, string id = null)
        {
            var key = $"{_set.server}/{kind}/{id}";
            lock (_lists)
                if (_lists.TryGetValue(key, out var hit) && Sys.TickCount64 - hit.at < 5000)
                    return hit.json;
            var api = await AnyApi();
            object o;
            if (kind == "avatar")
            {
                var(s, b) = await api.GetAsync(
                    $"/avatars/{AvatarId(id) ?? throw new Exception("That isn't an avatar ID.")}");
                if (s == 404)
                    throw new Exception(
                        "No bot can wear this one: it isn't on your server, or it's set to private. If it's yours, let anyone wear it on its page on the website.");
                o = AvatarRow(Json(Ok((s, b))));
            }
            else if (kind == "avatars")
                o = (await Pages(api, "/avatars")).Select(AvatarRow).ToArray();
            else if (kind == "worlds")
                o = (await Pages(api, "/worlds"))
                    .Select(
                        w => new {
                            id = Str(w, "id"), name = Str(w, "name"), author = Str(w, "authorName"),
                            people = Int(w, "occupants"), capacity = Int(w, "capacity"), image = Image(w)
                        })
                    .ToArray();
            else if (kind == "world")
            {
                if (!Regex.IsMatch(id ?? "", @"^wr?ld_[0-9a-f-]{36}$"))
                    throw new Exception("That isn't a world ID.");
                var w = Json(Ok(await api.GetAsync($"/worlds/{id}")));
                o = new
                {
                    id,
                    name = Str(w, "name"),
                    author = Str(w, "authorName"),
                    about = Str(w, "description"),
                    capacity = Int(w, "capacity"),
                    image = Image(w),
                    instances = w.TryGetProperty("instances", out var l) ? l.EnumerateArray()
                        .Select(x => new { id = x[0].GetString(), people = x[1].GetInt32() })
                        .ToArray() : null
                };
            }
            else
                throw new Exception("no such list");
            var json = JsonSerializer.Serialize(o);
            lock (_lists)
            {
                if (_lists.Count > 200)
                    _lists.Clear();
                _lists[key] = (Sys.TickCount64, json);
            }

            return json;
        }

        private static async Task<List<JsonElement>> Pages(LocalApi api, string path)
        {
            var all = new List<JsonElement>();
            for (int o = 0; o < 2000; o += 100)
            {
                var l = Json(Ok(await api.GetAsync($"{path}?n=100&offset={o}"))).EnumerateArray().ToList();
                all.AddRange(l);
                if (l.Count < 100)
                    break;
            }

            return all;
        }

        private static object AvatarRow(JsonElement a) => new
        {
            id = Str(a, "id"),
            name = Str(a, "name"),
            author = Str(a, "authorName"),
            open = Str(a, "releaseStatus") != "private",
            image = Image(a),
            on = a.TryGetProperty("unityPackages", out var p) ? p.EnumerateArray()
                .Select(x => Str(x, "platform"))
                .ToArray() : Array.Empty<string>()
        };

        private static string Image(JsonElement c)
        {
            var m = Regex.Match(Str(c, "imageUrl"), @"/file/(file_[0-9a-f-]{36})/(\d+)/file$");
            return m.Success ? m.Groups[1].Value + "/" + m.Groups[2].Value : null;
        }

        public string ServerUrl => Cfg("", "").ApiBase;

        private void SaveSetup(string name)
        {
            name = name.Trim();
            if (name == "" || name.Length > 40)
            {
                Warn("Give the setup a name", "up to 40 letters");
                return;
            }

            var b = InRoom().FirstOrDefault();
            var m = b?.Motion ?? _motion;
            var s = new Setup
            {
                name = name,
                style = m.Style,
                face = m.Face,
                copy = m.Copy,
                radius = m.Radius,
                rpm = m.Rpm,
                height = m.Height,
                spacing = m.Spacing,
                step = m.Step
            };
            foreach (var a in Mine())
                if (Wearing(a)is { Length: > 0 } id)
                    s.avatars[a.Id] = id;
            Keep(l =>
            {
                l.setups.RemoveAll(x => x.name.Equals(name, StringComparison.OrdinalIgnoreCase));
                l.setups.Insert(0, s);
                if (l.setups.Count > 50)
                    l.setups.RemoveAt(50);
            });
            Log("panel", "success", $"setup saved: {name}");
        }

        private async Task UseSetup(string name)
        {
            Setup s;
            lock (_libLock)
                s = _lib.setups.FirstOrDefault(x => x.name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (s == null)
            {
                Warn("No setup called " + name);
                return;
            }

            _shuffle = null;
            Apply(
                new Motion {
                    Style = s.style, Face = s.face, Copy = s.copy, Radius = s.radius, Rpm = s.rpm, Height = s.height,
                    Spacing = s.spacing, Step = s.step
                },
                InRoom(), true, true);
            var change = Mine()
                .Where(a => s.avatars.TryGetValue(a.Id, out var id) && Wearing(a) != id)
                .Select(a => (a, s.avatars[a.Id]))
                .ToList();
            if (change.Count > 0)
                await WearAll(change);
            Notify("Setup loaded", s.name, "success");
        }

        private static string Wearing(Acct a) => a.Bot?.AvatarId is { Length: > 0 } x
            ? x
            : a.Api?.AvatarId ?? a.Bot?.Api.AvatarId ?? a.Avatar ?? "";

        private sealed class Repeat
        {
            public int Every, At;
            public long Next;
            public List<string> Lines;
            public JsonElement For;
        }

        private volatile Repeat _chat, _shuffle;

        private void Chat(JsonElement j)
        {
            if (!Bool(j, "on"))
            {
                _chat = null;
                Log("panel", "info", "repeating messages stopped");
                return;
            }

            var lines = Str(j, "lines")
                .Split('\n')
                .Select(x => x.Trim())
                .Where(x => x != "")
                .Select(x => x.Length > 144 ? x[..144] : x)
                .Take(50)
                .ToList();
            if (lines.Count == 0)
            {
                Warn("Write at least one line first");
                return;
            }

            int every = Sys.Clamp(Int(j, "every"), 10, 3600);
            Keep(l =>
            {
                l.lines = lines;
                l.linesEvery = every;
            });
            _chat = new Repeat { Every = every, Lines = lines, For = j, Next = Sys.TickCount64 };
            Log(
                "panel", "info",
                $"repeating {(lines.Count == 1 ? "a message" : lines.Count + " messages")}, one every {every} seconds");
        }

        private void Shuffle(JsonElement j)
        {
            if (!Bool(j, "on"))
            {
                _shuffle = null;
                return;
            }

            int every = Sys.Clamp(Int(j, "every"), 5, 600);
            _shuffle = new Repeat { Every = every, For = j, Next = Sys.TickCount64 };
            Log("panel", "info", $"changing movement every {every} seconds");
        }

        private async Task AutoLoop()
        {
            while (true)
            {
                await Task.Delay(500);
                try
                {
                    long now = Sys.TickCount64;
                    var c = _chat;
                    if (c != null && now >= c.Next)
                    {
                        c.Next = now + c.Every * 1000L;
                        var b = InRoom(c.For);
                        if (b.Count > 0)
                        {
                            b[c.At % b.Count].Say(c.Lines[c.At % c.Lines.Count]);
                            c.At++;
                        }
                    }

                    var s = _shuffle;
                    if (s != null && now >= s.Next)
                    {
                        s.Next = now + s.Every * 1000L;
                        var bots = InRoom(s.For);
                        if (bots.Count == 0)
                            continue;
                        var m = bots[0].Motion.For(0, 1);
                        var other = Patterns.Around.Where(x => x != m.Style).ToArray();
                        m.Style = other[Sys.Random.Next(other.Length)];
                        m.Copy = false;
                        if (m.Rpm == 0)
                            m.Rpm = 6;
                        Apply(m, bots, Picked(s.For, true).Count == Running().Count, true);
                    }
                }
                catch (Exception e)
                {
                    Log("panel", "warn", e.Message);
                }
            }
        }

        private async Task SetProfile(JsonElement j)
        {
            var bots = Picked(j, false);
            if (bots.Count == 0)
            {
                Warn("No bots yet", "make some first");
                return;
            }

            string why = null;
            int ok = 0;
            string status = Str(j, "status"), text = Str(j, "description");
            bool bio = j.TryGetProperty("bio", out var b) && b.ValueKind == JsonValueKind.String && b.GetString() != "";
            await Each(bots, async a =>
            {
                try
                {
                    if (a.Bot?.InRoom == true)
                        await a.Bot.SetStatusAsync(status, text);
                    else
                    {
                        var api = await ApiFor(a);
                        Ok(
                            await api.SendAsync(
                                "PUT", $"/users/{api.UserId}",
                                JsonSerializer.Serialize(new { status, statusDescription = text })));
                    }

                    if (bio)
                    {
                        var api = await ApiFor(a);
                        Ok(
                            await api.SendAsync(
                                "PUT", $"/users/{api.UserId}", JsonSerializer.Serialize(new { bio = b.GetString() })));
                    }

                    Interlocked.Increment(ref ok);
                }
                catch (Exception e)
                {
                    why = e.Message;
                }
            });
            if (ok > 0)
            {
                Log("panel", "success", $"{Bots(ok)} set to {status}" + (text == "" ? "" : $": {text}"));
                Notify("Status updated", $"{Bots(ok)}", "success");
            }

            if (why != null)
                Warn($"{Bots(bots.Count - ok)} couldn't be updated", why);
        }

        private async Task Rename(JsonElement j)
        {
            var bots = Picked(j, false);
            string name = Str(j, "name").Trim();
            if (name == "" || bots.Count == 0)
            {
                Warn(name == "" ? "No name given" : "No bots yet", name == "" ? "type one first" : "make some first");
                return;
            }

            string why = null;
            int ok = 0;
            await Each(bots.Select((a, i) => (a, i)), async x =>
            {
                try
                {
                    string end = bots.Count == 1 ? "" : " " + (x.i + 1);
                    string full = (name.Length + end.Length > 32 ? name.Substring(0, 32 - end.Length).TrimEnd() : name) + end;
                    var api = await ApiFor(x.a);
                    if (x.a.Bot?.InRoom == true)
                        await x.a.Bot.RenameAsync(full);
                    else
                        await api.RenameAsync(full);
                    string was = x.a.Name;
                    lock (_lock)
                        x.a.Display = (x.a.Bot?.Api ?? api).DisplayName;
                    Log("panel", "success", $"{was} is now called {x.a.Name}");
                    Interlocked.Increment(ref ok);
                }
                catch (Exception e)
                {
                    why = e.Message;
                }
            });
            if (ok > 0)
            {
                SaveAccounts();
                Notify("Renamed", bots.Count == 1 ? bots[0].Name : Bots(ok), "success");
            }

            if (why != null)
                Warn(bots.Count == 1 ? $"{bots[0].Name} couldn't be renamed" : $"{Bots(bots.Count - ok)} couldn't be renamed", why);
        }

        private void Credentials(string id)
        {
            var a = Find(id);
            if (a != null)
                Push(new { cmd = "credentials", name = a.Name, username = a.User, password = a.Pass }, once: true);
        }
    }
}
