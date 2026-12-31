// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using NebulaLocal.Core;
using UnityEngine;

namespace MonoVRC
{
    static partial class Pages
    {
        static string bot = "", kind = "All";
        static bool many;
        static readonly HashSet<string> picked = new HashSet<string>();

        static string[] Ids(Func<Bots.One, bool> which)
        {
            return Bots.List.Where(which).Select(b => b.Id).ToArray();
        }

        static string Many(int n)
        {
            return n == 1 ? "1 bot" : n + " bots";
        }

        static void Tell(string[] ids, string cmd, params object[] more)
        {
            if (ids.Length == 0)
                Toast.Say(Bots.On ? "No bots for that" : Bots.Why);
            else
                Bots.Send(cmd, new object[] { "ids", ids }.Concat(more).ToArray());
        }

        static string MyName()
        {
            var me = People.Me;
            if (me != null)
                return me.UserId ?? me.Name;
            Toast.Say("Load into a world first");
            return null;
        }

        static void Join(string[] ids)
        {
            var me = MyName();
            if (me != null)
                Tell(ids, "joinMe", "who", me);
        }

        static void Come(string[] ids)
        {
            if (MyName() != null)
                Tell(ids, "teleportTo", "actor", People.Me.Id);
        }

        static void Mine(string[] ids)
        {
            var me = People.Me;
            if (me == null || string.IsNullOrEmpty(me.Avatar))
                Toast.Say("Load into a world first");
            else
                Tell(ids, "switchAvatar", "avatarId", me.Avatar);
        }

        static void Copied(int most, Action<string> then)
        {
            var t = Text.OneLine(Clip, most).Trim();
            if (t == "")
                Toast.Say("Copy some text first");
            else
                then(t);
        }

        static bool IsBot(Person p)
        {
            lock (Bots.Mine)
                return Bots.Mine.Contains(p.UserId);
        }

        static void BotsPage()
        {
            Menu.Title("Photon Bots");
            Menu.Line(() => Bots.State);
            Menu.Watch(() => Bots.Version);
            if (!Bots.Allowed)
            {
                Menu.Info("Only moderators and admins of your server can run bots. Sign in with such an account first.");
                return;
            }

            if (Bots.Elsewhere)
            {
                Menu.Info("Your bots are in the Nebula Bots program, which is running outside the game.");
                Menu.Info("Close it, and a few seconds later they run in here, with everything on these pages.");
            }

            var l = Bots.List;
            Func<string[]> all = () => Ids(x => true);
            Menu.Tile("Join me", "join", () => Join(all()));
            Menu.Tile("Start all", "power", () => Bots.Send("startMany"));
            Menu.Tile("Stop all", "unplug", () => Bots.Send("stopMany"));
            Menu.Into("List" + (l.Length == 0 ? "" : " [" + l.Length + "]"), "roster", BotList);
            Menu.Head("What they do");
            Menu.Into("Mimic", "mimic", BotMimic);
#if NET472
            Menu.Into("Bot\ncameras", "orbit", BotCameraTargets);
#endif
            Menu.Into("Orbit", "orbit", BotOrbit);
            Menu.Into("Moves", "dance", BotActs);
            Menu.Into("Animations", "rig", BotClips);
            if (Recordings != null)
                Menu.Into("Recordings", "cassette", Recordings);
            Menu.Into("Music", "vinyl", BotMusic);
            Menu.Into("Sounds", "keys", BotSounds);
            Menu.Into("Words", "words", BotWords);
            Menu.Into("Avatars", "hanger", BotAvatars);
            if (Dialect.Calls)
                Menu.Into("Portals", "portal", BotPortals);
            Menu.Into("Setups", "bookmark", BotSetups);
            Menu.Head("Where they are");
            Menu.Toggle("Follow me", "follow", () => Bots.Follow, v =>
            {
                if (v && MyName() == null)
                    return;
                Bots.Follow = v;
                Bots.Send("follow", "on", v);
            });
            Menu.Tile("Come here", "magnet", () => Come(all()));
            Menu.Tile("Freeze", "freeze", () => Bots.Send("pattern", "style", "hold"));

            Menu.Tile("Respawn", "respawn", () => Bots.Send("respawn"));
            Menu.Tile("Leave the\nworld", "leave", () => Bots.Send("leave"));
            Menu.Tile("Back in", "rejoin", () => Bots.Send("rejoin"));
            Menu.Toggle("Fast\nserialization", "fast", () => Bots.Fast, Bots.SetFast);
            Menu.Head("More or fewer");
            foreach (var n in new[] { 1, 5, 10, 20 })
            {
                int k = n;
                Menu.Tile("Add " + n, "addbot", () =>
                {
                    if (Bots.Send("generateAccount", "count", k, "autoLogin", true))
                        Toast.Say("Making " + Many(k));
                });
            }

            if (l.Length == 0)
                return;
            Menu.Sure("Remove 1", "dropbot", () => Bots.Remove(Bots.Spare(1)));
            if (l.Length > 5)
                Menu.Sure("Remove 5", "dropbot", () => Bots.Remove(Bots.Spare(5)));
            if (l.Any(x => !x.Active))
                Menu.Sure("Remove those\nthat are off", "deadbot", () => Bots.Remove(Ids(x => !x.Active)));
            Menu.Sure("Remove all", "bomb", () => Bots.Remove(all()));
        }

        static readonly KeyValuePair<string, Func<Bots.One, bool>>[] sorts =
        {
            new KeyValuePair<string, Func<Bots.One, bool>>("All", b => true),
            new KeyValuePair<string, Func<Bots.One, bool>>("In a world", b => b.InWorld),
            new KeyValuePair<string, Func<Bots.One, bool>>("Signed in", b => b.Active && !b.InWorld),
            new KeyValuePair<string, Func<Bots.One, bool>>("Off", b => !b.Active)
        };

        static readonly Dictionary<string, string> sortIcons = new Dictionary<string, string>
        {
            { "All", "kindall" }, { "In a world", "kindin" }, { "Signed in", "kindkey" }, { "Off", "kindoff" }
        };

        static void BotList()
        {
            Menu.Title("Bot list");
            Menu.Line(() => Bots.State);
            Menu.Watch(() => Bots.Version);
            var l = Bots.List;
            picked.RemoveWhere(x => !l.Any(b => b.Id == x));
            if (l.Length == 0)
            {
                Menu.Info("No bots yet. Add some on the page before this one.");
                return;
            }

            foreach (var s in sorts)
            {
                var k = s.Key;
                Menu.Pick(k + "\n" + l.Count(s.Value), sortIcons[k], kind == k, () =>
                {
                    kind = k;
                    Menu.Refresh();
                });
            }

            var now = l.Where(sorts.First(x => x.Key == kind).Value).ToArray();
            Menu.Toggle("Pick several", "several", () => many, v =>
            {
                many = v;
                picked.Clear();
            });
            if (many)
            {
                bool whole = now.All(b => picked.Contains(b.Id));
                Menu.Tile(whole ? "Pick none" : "Pick all", whole ? "picknone" : "pickall", () =>
                {
                    if (whole)
                        picked.Clear();
                    else
                        picked.UnionWith(now.Select(b => b.Id));
                    Menu.Refresh();
                });
                Func<string[]> them = () => Ids(b => picked.Contains(b.Id));
                if (picked.Count > 0)
                {
                    Menu.Head(Many(picked.Count) + " picked");
                    Menu.Tile("Start", "power", () => Tell(them(), "startMany"));
                    Menu.Tile("Stop", "unplug", () => Tell(them(), "stopMany"));
                    Menu.Tile("Join me", "join", () => Join(them()));
                    Menu.Tile("Come here", "magnet", () => Come(them()));
                    Menu.Tile("Wear my\navatar", "mask", () => Mine(them()));
                    Menu.Tile("Leave the\nworld", "leave", () => Tell(them(), "leave"));
                    Menu.Sure("Remove", "dropbot", () => Bots.Remove(them()));
                }
            }

            Menu.Head(now.Length == 0 ? "None of them" : many ? "Tick the ones you want" : "Press one for more");
            foreach (var b in now.Take(100))
            {
                var id = b.Id;
                Menu.Row((many && picked.Contains(id) ? "[x]  " : "") + b.Name, b.About,
                    b.InWorld ? Spec.Accent : b.Active ? Spec.Bright : Spec.Dim, () =>
                {
                    if (!many)
                    {
                        bot = id;
                        Menu.Go(BotOne);
                        return;
                    }

                    if (!picked.Remove(id))
                        picked.Add(id);
                    Menu.Refresh();
                });
            }

            if (now.Length > 100)
                Menu.Info(now.Length - 100 + " more");
        }

        static void BotOne()
        {
            Menu.Watch(() => Bots.Version);
            var b = Array.Find(Bots.List, x => x.Id == bot);
            if (b == null)
            {
                Menu.Title("Bot");
                Menu.Info("This bot is gone");
                return;
            }

            var id = b.Id;
            var it = new[] { id };
            Menu.Title(b.Name);
            Menu.Info(b.About);
            if (b.Active)
                Menu.Tile("Stop", "unplug", () => Tell(it, "stopMany"));
            else
                Menu.Tile("Start", "power", () => Tell(it, "startMany"));
            Menu.Tile("Join me", "join", () => Join(it));
            Menu.Tile("Copy ID", "idcard", () => Copy(id, "user ID"));
            Menu.Sure("Remove", "dropbot", () =>
            {
                Bots.Remove(id);
                Menu.Back();
            });
            if (b.InWorld)
            {
                Menu.Head("In the world");
                Menu.Tile("Come here", "magnet", () => Come(it));
                Menu.Tile("Respawn", "respawn", () => Tell(it, "respawn"));
                Menu.Tile("Say copied\ntext", "paste", () => Copied(144, t => Tell(it, "chat", "text", t)));
                Menu.Tile("Leave the\nworld", "leave", () => Tell(it, "leave"));
            }

            Menu.Head("How it looks");
            Menu.Tile("Copied text\nas name", "nametag", () => Copied(32, t => Tell(it, "rename", "name", t)));
            Menu.Tile("Wear my\navatar", "mask", () => Mine(it));
            Menu.Tile("Random\navatar", "dice", () => Tell(it, "randomAvatars"));
            Menu.Tile("Copied text\nas status", "status",
                () => Copied(32, t => Tell(it, "setStatus", "status", "active", "description", t)));
        }

        static void Whom(Person p)
        {
            Bots.Copy.Whose = p.UserId ?? "";
            Bots.Copy.Name = p.Name;
            Soon("mimic", Bots.SendCopy);
        }

        static void Mimics(string label, string icon, Func<bool> get, Action<bool> set)
        {
            Menu.Toggle(label, icon, get, v =>
            {
                set(v);
                Soon("mimic", Bots.SendCopy);
            });
        }

        static void BotMimic()
        {
            Menu.Title("Mimic");
            var c = Bots.Copy;
            if (c.Whose == "" && People.Me != null)
                Whom(People.Me);
            Menu.Line(() => Bots.Copy.Name == "" ? "Load into a world first" : "Copying " + Bots.Copy.Name);
            Mimics("IK", "rig", () => c.Body && !c.Trail, v =>
            {
                c.Body = v;
                c.Trail = false;
            });
            Mimics("Trail", "trail", () => c.Trail, v => c.Body = c.Trail = v);
            Mimics("USpeak", "speak", () => c.Voice, v => c.Voice = v);
            if (Dialect.Calls)
                Mimics("Emojis", "emoji", () => c.Emoji, v => c.Emoji = v);
            Mimics("Chat", "typing", () => c.Chat, v => c.Chat = v);
            Mimics("Avatar", "hanger", () => c.Avatar, v => c.Avatar = v);
            Mimics("They hear\nit too", "ear", () => c.Echo, v => c.Echo = v);
            Menu.Tile("Stop\ncopying", "unlink", () =>
            {
                Bots.Copy = new Bots.Copying { Whose = c.Whose, Name = c.Name };
                Soon("mimic", Bots.SendCopy);
                Menu.Refresh();
            });
            Menu.Info("IK: head, hands and body, each bot at its own spot. Trail: they walk where that person walked.");
            Menu.Slide("Delay", 0, 5, () => c.Delay, Seconds, v =>
            {
                c.Delay = Tenth(v);
                Soon("mimic", Bots.SendCopy);
            });
            Menu.Head("Whom");
            foreach (var p in People.All.Where(x => x.Here && !string.IsNullOrEmpty(x.UserId) && !IsBot(x))
                .OrderBy(x => !x.Me).ThenBy(People.Distance).Take(40).ToList())
            {
                var who = p;
                Menu.Row(p.Name, c.Whose == p.UserId ? "Being copied" : p.Me ? "You" : "", Paint.Rank(p.Rank), () =>
                {
                    Whom(who);
                    Menu.Refresh();
                });
            }
        }

        static readonly NebulaLocal.Core.Motion orbit = new NebulaLocal.Core.Motion();
        static bool orbitCopies;

        static readonly string[][] faces =
        {
            new[] { "in", "Look at them" }, new[] { "out", "Look away" }, new[] { "same", "Look the\nsame way" },
            new[] { "ahead", "Look where\nthey go" }
        };

        static readonly Dictionary<string, string> shapeNames = new Dictionary<string, string>
        {
            { "figure8", "Figure eight" }, { "counter", "Two ways" }, { "sides", "Both sides" }, { "grid", "Crowd" },
            { "train", "Conga line" }, { "swarm", "Swarm" }
        };

        static string ShapeName(string s)
        {
            string n;
            return shapeNames.TryGetValue(s, out n) ? n : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        static void SendOrbit()
        {
            Bots.Send(
                "pattern", "style", orbit.Style, "target", orbit.Target, "radius", (float)orbit.Radius, "rpm",
                (float)orbit.Rpm, "height", (float)orbit.Height, "spacing", (float)orbit.Spacing, "step",
                (float)orbit.Step, "face", orbit.Face, "copy", orbitCopies);
        }

        static void Turns(string name, float min, float max, Func<double> get, Func<float, string> say, Action<float> set)
        {
            Menu.Slide(name, min, max, () => (float)get(), say, v =>
            {
                set(v);
                Soon("orbit", SendOrbit);
            });
        }

        static void BotOrbit()
        {
            Menu.Title("Orbit");
            var who = People.All.Find(p => p.Here && p.UserId != null && p.UserId == orbit.Target);
            Menu.Line(() => ShapeName(orbit.Style) + " around " + (orbit.Target == "" ? "you" : who == null ? "someone who left" : who.Name));
            Menu.Into("Around\nwhom", "target", BotOrbitWho);
            Menu.Tile("Freeze", "freeze", () => Bots.Send("pattern", "style", "hold"));
            Menu.Tile("Other way\nround", "reverse", () =>
            {
                orbit.Rpm = -orbit.Rpm;
                SendOrbit();
                Menu.Refresh();
            });
            Menu.Toggle("Shuffle\nshapes", "shuffle", () => Bots.Shuffling, v =>
            {
                Bots.Shuffling = v;
                Bots.Send("shuffle", "on", v, "every", 15);
            });
            Menu.Toggle("Copy their\nIK too", "rig", () => orbitCopies, v =>
            {
                orbitCopies = v;
                SendOrbit();
            });
            Menu.Head("Going round");
            foreach (var s in Patterns.Around)
                Shape(s);
            Menu.Head("Beside and behind");
            foreach (var s in Patterns.Beside)
                Shape(s);
            Menu.Head("How");
            Turns("Distance", .3f, 30, () => orbit.Radius, v => v.ToString("0.0") + " m", v => orbit.Radius = Tenth(v));
            Turns("Rounds a minute", -60, 60, () => orbit.Rpm, v => v.ToString("0"), v => orbit.Rpm = Mathf.Round(v));
            Turns("Height", -5, 30, () => orbit.Height, v => v.ToString("0.0") + " m", v => orbit.Height = Tenth(v));
            Turns("Each one higher by", -3, 3, () => orbit.Step, v => Mathf.Abs(v) < .05f ? "Off" : v.ToString("0.0") + " m",
                v => orbit.Step = Mathf.Abs(v) < .05f ? 0 : Tenth(v));
            Turns("Between two bots", 0, 180, () => orbit.Spacing, v => v < 1 ? "Even" : Whole(v) + " degrees",
                v => orbit.Spacing = v < 1 ? 0 : Mathf.Round(v));
            Menu.Head("Facing");
            foreach (var f in faces)
            {
                var id = f[0];
                Menu.Pick(f[1], "face_" + id, orbit.Face == id, () =>
                {
                    orbit.Face = id;
                    SendOrbit();
                    Menu.Refresh();
                });
            }
        }

        static void Shape(string s)
        {
            Menu.Pick(ShapeName(s), "shape_" + s, orbit.Style == s, () =>
            {
                orbit.Style = s;
                SendOrbit();
                Menu.Refresh();
            });
        }

        static void BotOrbitWho()
        {
            Menu.Title("Orbit whom");
            Menu.Watch(() => People.All.Count);
            foreach (var p in People.All.Where(x => x.Here && (x.Me || !string.IsNullOrEmpty(x.UserId)) && !IsBot(x))
                .OrderBy(x => !x.Me).ThenBy(People.Distance).Take(60).ToList())
            {
                var id = p.Me ? "" : p.UserId;
                Menu.Row(p.Name, p.Me ? "You" : "", Paint.Rank(p.Rank), () =>
                {
                    orbit.Target = id;
                    SendOrbit();
                    Menu.Back();
                });
            }
        }

        static void BotActs()
        {
            Menu.Title("Moves");
            Menu.Tile("Stand still", "stand", () =>
            {
                Bots.Act = "";
                Bots.SendAct();
                Menu.Refresh();
            });
            Menu.Toggle("All the same", "together", () => Bots.ActTogether, v =>
            {
                Bots.ActTogether = v;
                Bots.SendAct();
            });
            Menu.Slide("Speed", .1f, 4, () => Bots.ActSpeed, v => v.ToString("0.0") + "x", v =>
            {
                Bots.ActSpeed = Tenth(v);
                Soon("act", Bots.SendAct);
            });
            Menu.Slide("How much of it", 0, 1, () => Bots.ActStrength, Percent, v =>
            {
                Bots.ActStrength = v;
                Soon("act", Bots.SendAct);
            });
            Menu.Slide("Surprise: a new one every", 1, 60, () => Bots.ActEvery, v => Whole(v) + " s", v =>
            {
                Bots.ActEvery = Mathf.Round(v);
                Soon("act", Bots.SendAct);
            });
            Menu.Head("Moves");
            foreach (var a in acts)
            {
                var id = a[0];
                Menu.Pick(a[1], "act_" + id, Bots.Act == id, () =>
                {
                    Bots.Act = Bots.Act == id ? "" : id;
                    Bots.SendAct();
                    Menu.Refresh();
                });
            }
        }

        static void SendSong()
        {
            Bots.Send("song", "do", "set", "repeat", Bots.Repeat);
        }

        static void BotMusic()
        {
            Menu.Title("Music through USpeak");
            Menu.Line(() =>
            {
                var s = Bots.Song;
                return s == null ? "Nothing is playing" : s.Name + "   " + (int)s.At / 60 + ":" + ((int)s.At % 60).ToString("00")
                    + " / " + (int)s.Of / 60 + ":" + ((int)s.Of % 60).ToString("00") + (s.Paused ? "   paused" : "");
            });
            Menu.Tile("Previous", "skipback", () => Bots.Send("song", "do", "previous"));
            Menu.Tile("Pause / go on", "playpause",
                () => Bots.Send("song", "do", "pause", "on", Bots.Song != null && !Bots.Song.Paused));
            Menu.Tile("Next", "skip", () => Bots.Send("song", "do", "next"));
            Menu.Tile("Stop", "stop", () => Bots.Send("song", "do", "stop"));
            Menu.Tile("10 s back", "back10", () => Bots.Send("song", "do", "skip", "seconds", -10));
            Menu.Tile("10 s on", "on10", () => Bots.Send("song", "do", "skip", "seconds", 10));
            Menu.Toggle("One song over\nand over", "repeatone", () => Bots.Repeat, v =>
            {
                Bots.Repeat = v;
                SendSong();
            });
            SongList(Bots.Play);
            Menu.Head("Mix");
            MixSlides(Bots.Mix, () => Soon("mix", Bots.SendMix));
        }

        static void BotSounds()
        {
            Menu.Title("Bot sounds");
            Menu.Line(() => Bots.InWorld == 0 ? "Bring a bot into the world to hear it" : Bots.Looping ? "Looping" : "Ready");
            Menu.Toggle("USpeak loop", "soundloop", () => Bots.Looping, v =>
            {
                if (v)
                    Bots.SendSound();
                Bots.Loop(v);
            });
            Menu.Tile("Play once", "play", () =>
            {
                Bots.SendSound();
                Bots.Send("soundOnce");
            });
            SoundSlides(() => Bots.Sound, s =>
            {
                Bots.Sound = s;
                Bots.SendSound();
            });
        }

        static float sayEvery = 30;

        static void BotWords()
        {
            Menu.Title("Words");
            Menu.Info("Copy the text first, then press one of these. It stands over the bots' heads.");
            Menu.Tile("All say it", "megaphone", () => Copied(144, t => Bots.Send("chat", "text", t)));
            Menu.Pick("Say it again\nand again", "sayagain", Bots.Chatting, () =>
            {
                if (Bots.Chatting)
                {
                    Bots.Chatting = false;
                    Bots.Send("repeatChat", "on", false);
                }
                else if (Clip.Trim() == "")
                    Toast.Say("Copy some text first");
                else
                {
                    Bots.Chatting = true;
                    var lines = Clip.Length > 4000 ? Clip.Substring(0, 4000) : Clip;
                    Bots.Send("repeatChat", "on", true, "lines", lines.Replace("\r", ""), "every", Mathf.RoundToInt(sayEvery));
                }

                Menu.Refresh();
            });
            Menu.Tile("As their\nstatus", "status",
                () => Copied(32, t => Bots.Send("setStatus", "status", "active", "description", t)));
            Menu.Slide("Seconds between two lines", 10, 300, () => sayEvery, Whole, v => sayEvery = Mathf.Round(v));
            Menu.Info("With several lines copied, the bots take turns: one line each time.");
            Menu.Head("Quick words");
            foreach (var w in new[] { "Hi!", "Follow me", "Welcome!", "Hahaha", "GG", "Look at this", "Dance!", "Bye!" })
            {
                var t = w;
                Menu.Tile(t, null, () => Bots.Send("chat", "text", t));
            }
        }

        static void BotAvatars()
        {
            Menu.Title("Bot avatars");
            Menu.Info("Bots can only wear public avatars from your server.");
            Menu.Tile("Wear mine", "mask", () => Mine(Ids(x => true)));
            Menu.Tile("All random", "dice", () => Bots.Send("randomAvatars"));
            Menu.Tile("Copied\navatar ID", "tag", () =>
            {
                var id = Text.AvatarId(Clip);
                if (id == null)
                    Toast.Say("Copy an avatar ID first");
                else
                    Bots.Send("switchAvatar", "avatarId", id);
            });
            var kept = Settings.Avatars();
            Menu.Tile("Mix of my\nfavorites", "stars", () =>
            {
                if (kept.Count == 0)
                    Toast.Say("You have no favorites yet");
                else
                    Bots.Send("mixAvatars", "avatarIds", kept.Select(k => k.Key).ToArray());
            });
            if (kept.Count > 0)
                Menu.Head("Your favorites");
            foreach (var k in kept.Take(40))
            {
                var id = k.Key;
                Menu.Tile(k.Value, "avatar", () => Bots.Send("switchAvatar", "avatarId", id));
            }

            Menu.Head("Like someone here");
            foreach (var p in People.All.Where(x => x.Here && !x.Me && !IsBot(x)).OrderBy(People.Distance).Take(30).ToList())
            {
                var id = p.Id;
                Menu.Row(p.Name, "If their avatar is public", Paint.Rank(p.Rank),
                    () => Bots.Send("cloneAvatar", "actor", id));
            }
        }

        static void BotPortals()
        {
            Menu.Title("Portals");
            Menu.Info("One bot drops a portal two metres in front of you. The game closes it after a while.");
            Menu.Tile("To the home\nworld", "home", () => Portal(""));
            Menu.Tile("To this\ninstance", "map", () => Portal(People.Room()));
            Menu.Tile("To the copied\nID", "link", () => Portal(Text.Room(Clip) ?? Text.OneLine(Clip, 120).Trim()));
            Menu.Tile("Close them", "portalshut", () => Bots.Send("portalClear"));
            Menu.Info("Copied: a world ID, a world ID with an instance, or part of a world's name.");
        }

        static void Portal(string to)
        {
            var one = Ids(b => b.InWorld).Take(1).ToArray();
            if (one.Length == 0)
                Toast.Say("Bring a bot into the world first");
            else
                Tell(one, "portal", "to", to, "where", "me");
        }

        static void BotSetups()
        {
            Menu.Title("Setups");
            Menu.Info("A setup is the shape they move in and the avatar each of them wears.");
            Menu.Watch(() => Bots.Version);
            Menu.Tile("Save this\none", "save", () =>
            {
                if (Bots.Send("saveSetup", "name", "Setup " + DateTime.Now.ToString("MMM d HH.mm")))
                    Toast.Say("Setup saved");
            });
            Menu.Tile("Save, named\nas copied", "pen", () => Copied(40, t => Bots.Send("saveSetup", "name", t)));
            Menu.Head(Bots.Setups.Length == 0 ? "None yet" : "Press one to use it");
            foreach (var s in Bots.Setups)
            {
                var name = s;
                Menu.Tile(Text.OneLine(s, 22), "bookmark", () => Bots.Send("useSetup", "name", name));
            }

            if (Bots.Setups.Length == 0)
                return;
            Menu.Head("Delete");
            foreach (var s in Bots.Setups)
            {
                var name = s;
                Menu.Sure("Delete\n" + Text.OneLine(s, 18), "trash", () => Bots.Send("deleteSetup", "name", name));
            }
        }
    }
}
