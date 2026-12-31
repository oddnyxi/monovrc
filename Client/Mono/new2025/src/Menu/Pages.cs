// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using Il2CppTMPro;
using UnityEngine;
using Il2CppVRC.Core;
using Il2CppVRC.SDKBase;
using Mono2025;

namespace MonoVRC
{
    static partial class Pages
    {
        internal static void Hub()
        {
            Menu.Title("MONO Menus");
            Menu.Into("Player", "player", Player);
            Menu.Into("Room", "people", Room);
            Menu.Into("Avatars", "book", Avatars);
            Menu.Into("Movements", "wing", Movements);
            Menu.Into("Photon Bots", "bots", BotsPage);
            Menu.Into("History", "history", History);
            Menu.Into("Music", "note", Music);
            Menu.Into("Logs", "logs", Logs);
            Menu.Into("UI", "palette", Interface);
            Menu.Into("Settings", "gear", Options);
            Menu.Head("Quick switches");
            Menu.Switch("Fly\nCTRL + F", () => Moves.Flying, Moves.Fly);
            Menu.Switch("Third person\nCTRL + T", () => Moves.Behind, Moves.Third);
            Menu.Switch("Jump in\nthe air", () => Moves.AirJump, v => Moves.AirJump = v);
            Menu.Switch("Side panels", () => Settings.SideLists.Value, v => Settings.Set(Settings.SideLists, v));
            Speeds();
        }

        static void Speeds()
        {
            Menu.Slide(
                "Fly speed", 1, 40, () => Settings.FlySpeed.Value, v => v.ToString("0.#"),
                v => Settings.Set(Settings.FlySpeed, v));
            Menu.Slide(
                "Walk speed", 1, 6, () => Moves.Speed, v => v.ToString("0.0") + "x",
                v => Moves.Speed = Mathf.Round(v * 10) / 10);
        }

        internal static readonly Entry[] Menus =
        {
            new Entry("Player", "player", Player), new Entry("Room", "people", Room),
            new Entry("Avatar", "book", Avatars),
            new Entry("Movements", "wing", Movements), new Entry("Music", "note", Music),
            new Entry("Photon Bots", "bots", BotsPage),
            new Entry("History", "history", History), new Entry("Logs", "logs", Logs),
            new Entry("UI", "palette", Interface), new Entry("Settings", "gear", Options)
        };

        internal sealed class Entry
        {
            internal readonly string Name, Icon;
            internal readonly Action Page;

            internal Entry(string name, string icon, Action page)
            {
                Name = name;
                Icon = icon;
                Page = page;
            }
        }

        static string OtherSongs => MusicFolder;
        static readonly Action Recordings = null;

        static string Clip
        {
            get
            {
                return GUIUtility.systemCopyBuffer ?? "";
            }
        }

        internal static void Copy(string s, string what)
        {
            if (string.IsNullOrEmpty(s))
            {
                Toast.Say("There's no " + what + " to copy yet");
                return;
            }

            GUIUtility.systemCopyBuffer = s;
            Toast.Say(char.ToUpperInvariant(what[0]) + what.Substring(1) + " copied");
        }

        internal static void ToThem(Person p)
        {
            var me = People.Local;
            if (me != null && p.Here && !p.Me)
                me.TeleportTo(p.At, me.GetRotation());
        }



        static void Respawn()
        {
            var me = People.Local;
            if (me == null)
                Toast.Say("Load into a world first");
            else
                me.Respawn();
        }

        static void Player()
        {
            Menu.Title("Player General");
            Menu.Line(() => People.Me == null
                ? "Not in a world yet"
                : People.Me.Name + "   -   " + (People.Me.Rank == "" ? "Visitor" : People.Me.Rank));
            Menu.Tile("Respawn", "respawn", Respawn);
            Menu.Tile(Shell.SitStandWord(), "sit", Shell.SitStand);
            Menu.Toggle("Third person\nCTRL + T", "behind", () => Moves.Behind, Moves.Third);
            Menu.Tile("Copy user ID", "idcard", () => Copy(People.Me == null ? "" : People.Me.UserId, "user ID"));
            Menu.Head("Camera");
            Menu.Slide(
                "Field of view", 50, 110, () => Settings.Fov.Value, v => Mathf.RoundToInt(v).ToString(), v =>
            {
                Settings.Set(Settings.Fov, Mathf.Round(v));
                if (Mathf.Round(v) == 60)
                    Moves.ResetFov();
            });
        }

        static void Movements()
        {
            Menu.Title("Movements");
            Menu.Toggle("Fly\nCTRL + F", "jet", () => Moves.Flying, Moves.Fly);
            Menu.Toggle("Fly through\nwalls", "ghost", () => Settings.NoClip.Value, v =>
            {
                Settings.Set(Settings.NoClip, v);
                Moves.Body(People.Local);
            });
            Menu.Toggle("Jump in\nthe air", "jump", () => Moves.AirJump, v => Moves.AirJump = v);
            Menu.Tile("Go where\nI look", "gaze", Moves.ToLook);
            Menu.Info("CTRL + F flies and lands, CTRL + G takes you where you look, CTRL + T is third person");
            Speeds();
        }

        internal static void Room()
        {
            Menu.Title("Room General");
            Menu.Line(() => People.Room() == ""
                ? "Not in a world yet"
                : People.WorldName() + "   -   " + Text.Access(People.Room()) + "   -   "
                    + People.All.Count(p => p.Here) + (People.Capacity() > 0 ? " of " + People.Capacity() : "")
                    + " here");
            Menu.Into("Players", "players", Players);
            Menu.Tile("Copy\ninstance ID", "barcode", () => Copy(People.Room(), "instance ID"));
            Menu.Tile("Copy\nworld ID", "globe", () => Copy(People.Room().Split(':')[0], "world ID"));
            Menu.Head("Hide, only for you");
            Menu.Toggle("Hide\npickups", "pickups", () => Scenery.Pickups, Scenery.SetPickups);
            Menu.Toggle("Chairs off", "chair", () => Scenery.Chairs, Scenery.SetChairs);
            Menu.Toggle("Mirrors off", "mirror", () => Scenery.Mirrors, Scenery.SetMirrors);
            Menu.Toggle("Video\nplayers off", "film", () => Scenery.Videos, Scenery.SetVideos);
            Menu.Toggle("Glow off", "glow", () => Scenery.Glow, Scenery.SetGlow);
        }

        internal static void Players()
        {
            Menu.Title("Players");
            Menu.Watch(() => People.All.Count);
            var l = People.All.Where(p => p.Here).OrderBy(p => !p.Me).ThenBy(People.Distance).Take(80).ToList();
            Menu.Head(l.Count == 1 ? "1 person here" : l.Count + " people here");
            foreach (var p in l)
            {
                var q = p;
                Menu.Row(
                    p.Name,
                    (p.Rank == "" ? "Visitor" : p.Rank)
                    + (p.Me ? ", you" : ", " + Mathf.RoundToInt(People.Distance(p)) + " m away"),
                    Paint.Rank(p.Rank), () => Open(q));
            }
        }

        static int about;

        internal static void Open(Person p)
        {
            about = p.Id;
            if (Menu.Open)
                Menu.Go(One);
            else
                Menu.Jump(One);
        }

        static void One()
        {
            var p = People.All.Find(x => x.Id == about && x.Here);
            Menu.Watch(() => People.All.Any(x => x.Id == about) ? 1 : 0);
            if (p == null)
            {
                Menu.Title("Player Interact");
                Menu.Line(() => "They left");
                return;
            }

            Menu.Title(p.Name);
            Menu.Line(() => (p.Rank == "" ? "Visitor" : p.Rank) + "   -   "
                + (p.Mobile ? "Quest" : p.Vr ? "VR" : "Desktop") + (p.Master ? "   -   instance master" : "")
                + (p.Status == "" ? "" : "   -   " + p.Status));
            if (!p.Me)
            {
                Menu.Tile("Teleport to", "teleport", () => ToThem(p));
            }

            Menu.Head("Information");
            Menu.Tile("Copy\nUserID", "idcard", () => Copy(p.UserId, "user ID"));
            Menu.Tile("Copy\nAvatarID", "tag", () => Copy(p.Avatar, "avatar ID"));
            Menu.Tile("Copy Name", "nametag", () => Copy(p.Name, "name"));
            Menu.Tile("Favorite\navatar", "star", () => Keep(p));
        }

        static void Keep(Person p)
        {
            if (p == null || Text.AvatarId(p.Avatar) == null)
            {
                Toast.Say("That avatar hasn't loaded yet");
                return;
            }

            var a = p.Game.prop_ApiAvatar_0;
            Settings.KeepAvatar(p.Avatar, a == null ? "" : a.name);
            Toast.Say("Avatar added to your favorites");
            Menu.Refresh();
        }

        static bool dropping;

        static void Avatars()
        {
            Menu.Title("Avatars");
            Menu.Tile("Copy my\nAvatarID", "tag", () => Copy(People.Me == null ? "" : People.Me.Avatar, "avatar ID"));
            Menu.Tile("Favorite\nmine", "star", () => Keep(People.Me));
            var kept = Settings.Avatars();
            if (kept.Count > 0)
                Menu.Toggle("Remove\nfavorites", "unstar", () => dropping, v =>
                {
                    dropping = v;
                    Menu.Refresh();
                });
            else
                dropping = false;
            Menu.Head(kept.Count == 0
                ? "Your favorites will be here"
                : dropping ? "Press one to remove it" : "Favorites [" + kept.Count + "]");
            foreach (var k in kept)
            {
                var id = k.Key;
                Menu.Tile(k.Value, dropping ? "unstar" : "avatar", () =>
                {
                    if (!dropping)
                    {
                        Copy(id, "avatar ID");
                        return;
                    }

                    Settings.DropAvatar(id);
                    Menu.Refresh();
                });
            }
        }



        internal static void Music()
        {
            Menu.Title("Music");
            Menu.Line(() => "Controls whatever plays on this computer, like your media keys");
            Menu.Tile("Previous", "skipback", () => Shell.Key(Shell.Before));
            Menu.Tile("Play / Pause", "playpause", () => Shell.Key(Shell.Pause));
            Menu.Tile("Next", "skip", () => Shell.Key(Shell.Skip));
            Menu.Tile("Mute PC", "silent", () => Shell.Key(Shell.Mute));
            Menu.Tile("PC volume\ndown", "quieter", () => Shell.Key(Shell.Quieter));
            Menu.Tile("PC volume\nup", "louder", () => Shell.Key(Shell.Louder));
        }


        static void History()
        {
            Menu.Title("History");
            Menu.Watch(() => Journal.Version);
            Menu.Tile("Clear", "broom", Journal.Clear);
            Section("Worlds", "World");
            Section("Players", "Join", "Leave");
            Section("Avatars", "Avatar");
        }

        static void Logs()
        {
            Menu.Title("Logs");
            Menu.Watch(() => Journal.Version);
            Menu.Tile("Clear", "broom", Journal.Clear);
            Menu.Head("This session");
            var s = Journal.Show(60, false);
            Menu.Block(s == "" ? "Nothing has happened yet" : s, s.Split('\n').Length);
        }

        static void Section(string title, params string[] kinds)
        {
            Menu.Head(title);
            var l = Journal.Last(8, kinds);
            if (l.Count == 0)
                Menu.Info("Nothing yet this session");
            foreach (var x in l)
                Menu.Info(x[0] + "   " + (x[1] == "Join" ? "joined: " : x[1] == "Leave" ? "left: " : "") + x[2]);
        }


        static void Interface()
        {
            Menu.Title("UI");
            Menu.Toggle(
                "Side panels", "panels", () => Settings.SideLists.Value, v => Settings.Set(Settings.SideLists, v));
            Menu.Toggle("Main menu\ncolors", "window", () => Settings.BigLook.Value, v =>
            {
                Settings.Set(Settings.BigLook, v);
                Toast.Say("This takes effect after a restart");
            });
            Menu.Toggle(
                "Animations", "animations", () => Settings.Animate.Value, v => Settings.Set(Settings.Animate, v));
            Menu.Toggle("Console\nwindow", "prompt", () => Settings.OwnConsole.Value, v =>
            {
                Settings.Set(Settings.OwnConsole, v);
                if (Loader.TheirConsole)
                    Toast.Say("This takes effect after a restart");
                else
                    Terminal.Show(v);
            });
            Menu.Into("Colors", "colors", Colors);
            Menu.Head("Backgrounds");
            foreach (var p in Backgrounds.All)
            {
                var it = p;
                Menu.Into(p.Name, p.Icon, () => Background(it));
            }
        }

        static readonly int[][] mixing = new int[2][];

        static int[] Parts(string h)
        {
            var c = Paint.Hex(h);
            return new[] { Mathf.RoundToInt(c[0] * 255), Mathf.RoundToInt(c[1] * 255), Mathf.RoundToInt(c[2] * 255) };
        }

        static string Mixed(int i)
        {
            return Palette.Hex(mixing[i][0], mixing[i][1], mixing[i][2]);
        }

        static void Dyed()
        {
            Dye.Apply(Mixed(0), Mixed(1));
            Menu.Refresh();
        }

        internal static void Colors()
        {
            for (int i = 0; i < 2; i++)
                if (mixing[i] == null)
                    mixing[i] = Parts(i == 0 ? Palette.Main : Palette.Second);
            Menu.Title("Colors");
            Menu.Tile("Apply\ncolors", "applycolors", Dyed);
            Menu.Tile("Reset\ncolors", "startover", () =>
            {
                mixing[0] = Parts(Palette.UsualMain);
                mixing[1] = Parts(Palette.UsualSecond);
                Dyed();
            });

            const float w = 716, h = 116;
            var box = Menu.Space(w, h);
            var ground = Art.Fill(box, 14, Color.black);
            var line = Art.Fill(Art.Box(box, "Line", 0, h - 6, w, 6), 3, Color.black);
            var sign = Art.Picture(box, "mono", 24, 17, 76, Color.black);
            var words = Art.Text(box, Spec.Name, 120, 14, 270, 80, 44, Color.black, TextAlignmentOptions.Left, true);
            var key = Art.Fill(Art.Box(box, "Key", 410, 30, 130, 50), 10, Color.black);
            var bar = Art.Fill(Art.Box(box, "Bar", 562, 46, 130, 18), 9, Color.black);
            Action show = () =>
            {
                var c = Palette.Look(Mixed(0), Mixed(1));
                sign.color = words.color = bar.color = Art.Hex(c[0]);
                key.color = Art.Hex(c[1]);
                line.color = Art.Hex(c[2]);
                ground.color = Art.Hex(c[3]);
            };
            show();

            for (int i = 0; i < 2; i++)
            {
                int which = i;
                Menu.Head(i == 0 ? "Main color" : "Secondary color");
                for (int k = 0; k < 3; k++)
                {
                    int part = k;
                    Menu.Slide((i == 0 ? "Main - " : "Secondary - ") + new[] { "Red", "Green", "Blue" }[k], 0, 255,
                        () => mixing[which][part], v => Mathf.RoundToInt(v).ToString(), v =>
                    {
                        mixing[which][part] = Mathf.RoundToInt(v);
                        show();
                    });
                }
            }

            Menu.Info("Main is for words, icons and what is lit. Secondary is for panels, buttons and their edges.");
        }


        static Backing lookedAt;

        static void Background(Backing p)
        {
            if (lookedAt != p || Backgrounds.Files.Count == 0)
                Backgrounds.Look();
            lookedAt = p;
            Menu.Title(p.Name);
            if (p != Backgrounds.Quick)
            {
                float h = Mathf.Min(420, p.H * 700 / p.W), k = h / p.H, line = p.Line * k;
                var r = Menu.Space(p.W * k, h);
                Art.Pane(r);
                Backgrounds.Show(p, Art.Box(r, "Background", line, line, p.W * k - 2 * line, h - 2 * line));
            }

            Menu.Head("Picture");
            Menu.Pick("None", "picnone", p.File.Value == "", () =>
            {
                Backgrounds.Choose(p, "");
                Menu.Refresh();
            });
            foreach (var f in Backgrounds.Files)
            {
                var file = f;
                Menu.Photo(Text.OneLine(System.IO.Path.GetFileNameWithoutExtension(f), 14), f, p.File.Value == f, () =>
                {
                    Backgrounds.Choose(p, file);
                    Menu.Refresh();
                });
            }

            Menu.Tile("Open folder", "folder", Backgrounds.Open);
            Menu.Tile("Reload", "refresh", () =>
            {
                Backgrounds.Again();
                Menu.Refresh();
                Toast.Say(Backgrounds.Files.Count + (Backgrounds.Files.Count == 1 ? " picture" : " pictures") + " found");
            });
            if (Backgrounds.Files.Count == 0)
                Menu.Info("Put PNG or JPG pictures in that folder, then press Reload");
            Menu.Head("Look");
            Func<float, string> part = v => Mathf.RoundToInt(v * 100) + "%";
            Slider(p, "Opacity", p.Solid, 0, 1, part, false);
            Slider(p, "Dim", p.Dim, 0, 1, part, false);
            Slider(p, "Blur", p.Blur, 0, 40, v => v < .5f ? "Off" : Mathf.RoundToInt(v).ToString(), true);
            Slider(p, "Zoom", p.Zoom, 1, 4, part, true);
            Slider(p, "Left to right", p.X, 0, 1, part, true);
            Slider(p, "Down to up", p.Y, 0, 1, part, true);
            if (p == Backgrounds.Quick)
                Menu.Slide("Console opacity", 0, 1, () => Settings.ConsoleSolid.Value, part, v =>
                {
                    Settings.Set(Settings.ConsoleSolid, v);
                    Shell.Through();
                });
            Menu.Tile("Use on\nall panels", "piceverywhere", () =>
            {
                Backgrounds.Everywhere(p);
                Toast.Say("The other panels look the same now");
            });
            Menu.Tile("Start over", "startover", () =>
            {
                Backgrounds.Reset(p);
                Menu.Refresh();
            });
        }

        static void Slider(Backing p, string name, MelonLoader.MelonPreferences_Entry<float> to, float least, float most,
            Func<float, string> say, bool again)
        {
            Menu.Slide(name, least, most, () => to.Value, say, v =>
            {
                Settings.Set(to, v);
                if (again)
                    Backgrounds.Changed(p);
                else
                    Backgrounds.Tinted(p);
            });
        }


        static void Options()
        {
            Menu.Title("Settings");
            Menu.Head("Frame limit");
            foreach (var n in new[] { 60, 90, 144, 240 })
            {
                int f = n;
                Menu.Pick(f + " FPS", "fps" + f, Settings.Frames.Value == f, () =>
                {
                    Moves.Frames(f);
                    Menu.Refresh();
                });
            }

            Menu.Head("About");
            Menu.Info("MONO " + Loader.Version + " on " + new Uri(Address.Api).Host);
        }
    }
}
