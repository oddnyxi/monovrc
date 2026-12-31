// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Mono2018
{
    static partial class Pages
    {
        internal static bool AtBots;
        static bool loop = true, withSong = true, repeat;
        static float speed = 1, strength = 1, far = 2.5f, rounds = 4, high, volume = .8f;
        static string act = "", shape = "", face = "in", playing = "";

        static void BotPage(string title)
        {
            Kit.Title(title);
            AtBots = true;
            Bots.Want();
        }

        static void Say(UnityEngine.UI.Text t, Func<string> what)
        {
            Kit.Live(() => t.text = what());
        }

        static void Pick(int col, int row, string label, string picture, string tip, Func<bool> on, Action a)
        {
            var t = Kit.Tile(col, row, label, picture, tip, a);
            var ring = Kit.Dots(t, 0, 55, 108, 24, 9, Color.white);
            Kit.Spin(ring, 30);
            Kit.Live(() => ring.gameObject.SetActive(on()));
        }

        static IEnumerable<T> Part<T>(IList<T> all, int each, out int pages)
        {
            pages = Mathf.Max(1, (all.Count + each - 1) / each);
            page = Mathf.Clamp(page, 0, pages - 1);
            return all.Skip(page * each).Take(each);
        }

        static void Turn(int pages)
        {
            Kit.Arrows(page, pages, to => { page = to; Kit.Again(); });
        }

        static string Short(string s, int most)
        {
            return s.Length <= most ? s : s.Substring(0, most - 1).TrimEnd() + ".";
        }

        internal static void BotsFront()
        {
            BotPage("Bots");
            Kit.Tile(0, 0, "Join me", "InviteIcon", "All bots come into your world", () => JoinMe());
            Kit.Tile(1, 0, "Come here", "ui-mode-look-at", "They come to where you stand", () => Bots.Come());
            Kit.Tile(2, 0, "Leave", "go", "They leave the world and stay signed in", () => Bots.Send("leave"));
            Kit.Tile(3, 0, "List", "friend_icon_v2", "Every bot by itself", () => Open(BotList));
            Kit.Tile(0, 1, "Moves", "tpose", "Wave, dance, squat and more", () => Open(BotMoves));
            Kit.Tile(1, 1, "Shapes", "MOD_Animation", "Stand and circle around you", () => Open(BotShapes));
            Kit.Tile(2, 1, "Animations", "ui-mode-stable", ".anim files, with their songs", () => Open(BotClips));
            Kit.Tile(3, 1, "Music", "music", "They play your songs with their voices", () => Open(BotMusic));
            Kit.Tile(0, 2, "More", "Icon_Information", "Add bots, avatars, follow me", () => Kit.Go(BotMore));
            Say(Kit.Info(1, 2, 2, 1, "", 58), () => "<b>" + Bots.Says + "</b>"
                + (Bots.Clip != "" ? "\nPlaying " + Short(Bots.Clip, 24) : Bots.Song != "" ? "\nPlaying " + Short(Bots.Song, 24) : ""));
        }

        static void JoinMe(params string[] ids)
        {
            if (People.Room == "" || VRC.Core.APIUser.CurrentUser == null)
                Kit.Say("Load into a world first");
            else if (Bots.Ready && Bots.List.Length == 0)
                Kit.Say("You have no bots yet. Add some under More");
            else if (Bots.Send("joinMe", "who", VRC.Core.APIUser.CurrentUser.id, "ids", ids))
                Kit.Say("They're on their way");
        }

        static void BotMore()
        {
            BotPage("More");
            Kit.Tile(0, 0, "Add 1", "FavoriteStar-yellow-outline-512", "A new bot with an account of its own", () => Add(1));
            Kit.Tile(1, 0, "Add 5", "FavoriteStar-yellow-outline-512", "Five new bots", () => Add(5));
            Kit.Switch(2, 0, "Follow me", "They come along when you change worlds", () => Bots.Follow, v => Bots.Send("follow", "on", v));
            Kit.Fader(3, "Voices", "How loud the bots are", 0, 1, () => volume, v => Mathf.RoundToInt(v * 100) + "%", v =>
            {
                volume = v;
                Later(SendMix);
            });
            Kit.Tile(0, 1, "Start all", "Perf_Great", "Sign them in and send them to their world", () => Bots.Send("startMany"));
            Kit.Tile(1, 1, "Stop all", "Icon_Close_X", "Sign them all out", () => Bots.Send("stopMany"));
            Kit.Tile(2, 1, "Respawn", "Skull", "Back to the start of the world", () => Bots.Send("respawn"));
            Kit.Tile(0, 2, "Wear mine", "Icon_Safety_Avatar_Shape", "Your avatar, if it is public", () => WearMine());
            Kit.Tile(1, 2, "Random\navatars", "question", "Something else for each of them", () => Bots.Send("randomAvatars"));
            Kit.Tile(2, 2, "Back in", "InviteRequestIcon", "Into the world they were in last", () => Bots.Send("rejoin"));
        }

        static void Add(int n)
        {
            if (Bots.Send("generateAccount", "count", n, "autoLogin", true))
                Kit.Say(n == 1 ? "Making a bot" : "Making " + n + " bots");
        }

        static void WearMine(params string[] ids)
        {
            if (Mine() == null)
                Kit.Say("Load into a world first");
            else
                Bots.Send("switchAvatar", "avatarId", Mine().id, "ids", ids);
        }

        static void BotList()
        {
            BotPage("Your bots");
            Kit.Watch(() => Bots.Version);
            var l = Bots.List.OrderBy(b => -b.State).ToList();
            int pages, k = 0;
            foreach (var b in Part(l, 9, out pages))
            {
                var id = b.Id;
                var t = Kit.Tile(k % 3, k / 3, Short(b.Name, 16), "friend_icon_v2", "More about this one", () => Kit.Go(() => BotOne(id)));
                var face1 = t.Find("Icon").GetComponent<UnityEngine.UI.Image>();
                face1.color = b.State == 2 ? Color.green : b.State == 1 ? Color.yellow : Color.gray;
                face1.rectTransform.anchoredPosition = new Vector2(0, 90);
                Kit.Words(t, b.Says, 0, -22, 380, 60, 44).color = Paint.Pale;
                k++;
            }

            if (l.Count == 0)
                Kit.Info(0, 0, 3, 1, Bots.Ready ? "You have no bots yet.\nAdd some under More." : Bots.Says, 64);
            Turn(pages);
        }

        static void BotOne(string id)
        {
            var b = Bots.List.FirstOrDefault(x => x.Id == id);
            BotPage(b == null ? "Bot" : b.Name);
            Kit.Watch(() => Bots.Version);
            if (b == null)
            {
                Kit.Info(0, 0, 4, 1, "This bot is gone", 72);
                return;
            }

            if (b.State == 0)
                Kit.Tile(0, 0, "Start", "Perf_Great", "Sign it in", () => Bots.Send("startMany", "ids", new[] { id }));
            else
                Kit.Tile(0, 0, "Stop", "Icon_Close_X", "Sign it out", () => Bots.Send("stopMany", "ids", new[] { id }));
            Kit.Tile(1, 0, "Join me", "InviteIcon", "Into your world", () => JoinMe(id));
            Kit.Tile(2, 0, "Come here", "ui-mode-look-at", "To where you stand", () => Bots.Come(id));
            Kit.Tile(3, 0, "Leave", "go", "Out of the world", () => Bots.Send("leave", "ids", new[] { id }));
            Kit.Tile(0, 1, "Wear mine", "Icon_Safety_Avatar_Shape", "Your avatar, if it is public", () => WearMine(id));
            Kit.Tile(1, 1, "Random\navatar", "question", "Something else", () => Bots.Send("randomAvatars", "ids", new[] { id }));
            Kit.Tile(2, 1, "Respawn", "Skull", "Back to the start of the world", () => Bots.Send("respawn", "ids", new[] { id }));
            Kit.Tile(3, 1, "Copy\nuser ID", "friend_icon_v2", "Its user ID", () => Copy(id, "user ID"));
            float sure = 0;
            Kit.Tile(0, 2, "Remove", "Icon_Close_X", "Press twice. Its account stays on the server", () =>
            {
                if (Time.unscaledTime > sure)
                {
                    sure = Time.unscaledTime + 4;
                    Kit.Say("Press again to take " + b.Name + " off your list");
                    return;
                }

                Bots.Send("removeMany", "ids", new[] { id });
                Kit.Back();
            });
            Kit.Info(1, 2, 2, 1, b.Name + "\n" + b.Says, 64);
        }

        static readonly string[][] acts =
        {
            new[] { "random", "Surprise" }, new[] { "wave", "Wave" }, new[] { "dance", "Dance" }, new[] { "jacks", "Jumping\njacks" },
            new[] { "squat", "Squats" }, new[] { "march", "March" }, new[] { "kick", "Kicks" }, new[] { "flail", "Flail" },
            new[] { "headbang", "Headbang" }, new[] { "nod", "Nod" }, new[] { "no", "Shake head" }, new[] { "look", "Look around" },
            new[] { "stretch", "Stretch" }, new[] { "bow", "Bow" }, new[] { "twist", "Twist" }, new[] { "robot", "Robot" },
            new[] { "zombie", "Zombie" }, new[] { "spin", "Spin" }, new[] { "tpose", "T-pose" }, new[] { "wiggle", "Wiggle" },
            new[] { "glitch", "Glitch" }, new[] { "noodle", "Noodle" }, new[] { "helicopter", "Helicopter" }, new[] { "backwards", "Backwards" }
        };

        static void BotMoves()
        {
            BotPage("Moves");
            int pages, k = 0;
            foreach (var x in Part(acts, 9, out pages))
            {
                var id = x[0];
                Pick(k % 3, k / 3, x[1], "tpose", "Press again to stop", () => act == id, () =>
                {
                    act = act == id ? "" : id;
                    playing = "";
                    Bots.Send("act", "what", act, "speed", 1f, "strength", 1f, "every", 5f, "together", false);
                });
                k++;
            }

            Turn(pages);
        }

        static readonly string[][] shapes =
        {
            new[] { "ring", "Ring" }, new[] { "counter", "Two ways" }, new[] { "halo", "Halo" }, new[] { "wheel", "Wheel" }, new[] { "helix", "Helix" },
            new[] { "atom", "Atom" }, new[] { "figure8", "Figure eight" }, new[] { "star", "Star" }, new[] { "heart", "Heart" },
            new[] { "sides", "Both sides" }, new[] { "wings", "Wings" }, new[] { "wall", "Wall" }, new[] { "train", "Conga line" },
            new[] { "tower", "Tower" }, new[] { "grid", "Crowd" }, new[] { "arc", "Arc" }
        };

        static void SendShape()
        {
            if (shape != "")
                Bots.Send("pattern", "style", shape, "target", "", "radius", far, "rpm", rounds, "height", high, "spacing", 0f, "step", 0f, "face", face, "copy", false);
        }

        static void BotShapes()
        {
            BotPage("Shapes");
            Kit.Tile(0, 0, "How", "Timer", "How far, how fast, how high", () => Kit.Go(BotHow));
            Kit.Tile(1, 0, "Freeze", "Pin", "They stay where they are", () =>
            {
                shape = "";
                Bots.Send("pattern", "style", "hold");
            });
            int pages, k = 2;
            foreach (var x in Part(shapes, 7, out pages))
            {
                var id = x[0];
                Pick(k % 3, k / 3, x[1], "MOD_Animation", "Around you", () => shape == id, () =>
                {
                    shape = id;
                    SendShape();
                });
                k++;
            }

            Turn(pages);
        }

        static void BotHow()
        {
            BotPage("How they stand");
            Kit.Fader(0, "Distance", "Metres from you", .5f, 15, () => far, v => v.ToString("0.0") + " m", v => { far = v; Later(SendShape); });
            Kit.Fader(1, "Rounds", "A minute. Below zero is the other way round", -40, 40, () => rounds, v => v.ToString("0"), v => { rounds = Mathf.Round(v); Later(SendShape); });
            Kit.Fader(2, "Height", "Above you, or below", -3, 15, () => high, v => v.ToString("0.0") + " m", v => { high = v; Later(SendShape); });
            var faces = new[] { "in", "out", "same", "ahead" };
            var names = new[] { "At you", "Away", "Like you", "Ahead" };
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                Pick(i, 2, names[i], "ui-mode-look-at", "Where they look", () => face == faces[n], () => { face = faces[n]; SendShape(); });
            }

            Pick(3, 0, names[3], "go", "Where they are going", () => face == faces[3], () => { face = faces[3]; SendShape(); });
        }

        static string[] Files(string folder, params string[] kinds)
        {
            var dir = Path.Combine(Bots.Folder, folder);
            try
            {
                Directory.CreateDirectory(dir);
                return kinds.SelectMany(k => Directory.GetFiles(dir, k, SearchOption.AllDirectories)).OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        static void Dance()
        {
            act = "";
            SendMix();
            Bots.Play(playing, withSong, loop, speed, strength);
        }

        static void BotClips()
        {
            BotPage("Animations");
            Kit.Tile(0, 0, "Stop", "Icon_Close_X", "They stand still again", () =>
            {
                playing = "";
                Bots.Play("", false, false, 1, 1);
            });
            Kit.Switch(1, 0, "Song", "The song next to the file, in time with it", () => withSong, v =>
            {
                withSong = v;
                if (playing != "")
                    Dance();
            });
            Kit.Switch(2, 0, "Again", "Over and over, or once", () => loop, v =>
            {
                loop = v;
                if (playing != "")
                    Dance();
            });
            var l = Files("Animations", "*.anim");
            int pages, k = 3;
            foreach (var f in Part(l, 6, out pages))
            {
                var file = f;
                Pick(k % 3, k / 3, Short(Path.GetFileNameWithoutExtension(f), 26), "ui-mode-stable", "Your bots play it", () => playing == file, () =>
                {
                    playing = file;
                    Dance();
                });
                k++;
            }

            if (l.Length == 0)
                Kit.Info(0, 1, 3, 1, "Put .anim files into UserData / MonoVRC / Animations.\nA .wav or .mp3 of the same name is the song.", 54);
            Turn(pages);
        }

        static void SendMix()
        {
            Bots.Send("mix", "volume", volume, "speed", 1f, "pitch", 0f, "bass", 0f, "echo", 0f, "grit", 0f);
        }

        static void BotMusic()
        {
            BotPage("Bot music");
            Kit.Tile(0, 0, "Stop", "Icon_Close_X", "Quiet again", () => Bots.Send("song", "do", "stop"));
            Kit.Tile(1, 0, "Pause /\ngo on", "music", "And from there again", () => Bots.Send("song", "do", "pause", "on", !Bots.Paused));
            Kit.Tile(2, 0, "Next", "Icon_Next_Arrow", "The next song", () => Bots.Send("song", "do", "next"));
            var l = Files("Music", "*.mp3");
            int pages, k = 3;
            foreach (var f in Part(l, 6, out pages))
            {
                var file = f;
                var name = Path.GetFileNameWithoutExtension(f);
                Pick(k % 3, k / 3, Short(name, 26), "music", "Your bots play it", () => Bots.Song != "" && name.StartsWith(Bots.Song), () =>
                {
                    if (Bots.InWorld == 0)
                    {
                        Kit.Say("Bring a bot into the world first");
                        return;
                    }

                    SendMix();
                    Bots.Send("song", "do", "play", "files", l, "file", file, "repeat", repeat);
                });
                k++;
            }

            if (l.Length == 0)
                Kit.Info(0, 1, 3, 1, "Put .mp3 files into UserData / MonoVRC / Music.", 58);
            Turn(pages);
        }

        static Action rest;
        static float restAt;

        static void Later(Action a)
        {
            rest = a;
            restAt = Time.unscaledTime + .2f;
        }

        internal static void BotsTick()
        {
            if (rest == null || Time.unscaledTime < restAt)
                return;
            var a = rest;
            rest = null;
            a();
        }
    }
}
