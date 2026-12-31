// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using TMPro;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase;

namespace MonoVRC
{
    static partial class Pages
    {
        internal static void Hub()
        {
            Menu.Title("MONO Menus");
            Menu.Down(Spec.HubY);
            Menu.Into("Player", "player", Player);
            Menu.Into("Room", "people", Room);
            Menu.Into("Avatars", "book", Avatars);
            Menu.Into("Protections", "shield", Protections);
            Menu.Into("Movements", "wing", Movements);
            Menu.Into("History", "history", History);
            Menu.Into("Music", "note", Music);
            Menu.Into("Logs", "logs", Logs);
            Menu.Into("Photon", "photon", Photon);
            Menu.Into("UI", "palette", Interface);
            Menu.Into("Settings", "gear", Options);
        }

        internal static readonly Entry[] Menus =
        {
            new Entry("Player", "player", Player), new Entry("Room", "people", Room),
            new Entry("Avatar", "book", Avatars), new Entry("Protections", "shield", Protections),
            new Entry("Movements", "wing", Movements), new Entry("Music", "note", Music),
            new Entry("History", "history", History), new Entry("Logs", "logs", Logs),
            new Entry("Photon", "photon", Photon),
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

        internal static void Poke(Person p)
        {
            if (Rpc.Send("poke", null, p.Id))
                Toast.Say("You poked " + p.Name);
            else
                Toast.Say("Load into a world first");
        }

        static void Signal(string what, string said)
        {
            Toast.Say(Rpc.Send(what) ? said : "Load into a world first");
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
            Menu.Tile(Shell.InteractWord(), "touchoff", () =>
            {
                Shell.Interact();
                Menu.Refresh();
            });
            Menu.Toggle("Third person\nCTRL + T", "behind", () => Moves.Behind, Moves.Third);
            Menu.Tile("Wave", "wave", () => Signal("wave", "You waved"));
            Menu.Tile("Come here", "gather", () => Signal("come", "Asked everyone to come over"));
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
            Menu.Tile("Go where I\nlook  CTRL + G", "gaze", Moves.ToLook);
            Menu.Slide(
                "Fly speed", 1, 40, () => Settings.FlySpeed.Value, v => v.ToString("0.#"),
                v => Settings.Set(Settings.FlySpeed, v));
            Menu.Slide(
                "Walk speed", 1, 6, () => Moves.Speed, v => v.ToString("0.0") + "x",
                v => Moves.Speed = Mathf.Round(v * 10) / 10);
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
            Menu.Into("Chatbox", "chat", Chat);
            Menu.Tile("Join ID", "ticket", () =>
            {
                var r = Text.Room(Clip);
                if (r == null)
                    Toast.Say("Copy an instance ID first");
                else
                    Social.Join(r);
            });
            Menu.Tile("Rejoin\nInstance", "rejoin", () =>
            {
                var r = People.Room();
                if (r == "")
                    Toast.Say("You're not in an instance");
                else
                    Networking.GoToRoom(r);
            });
            Menu.Tile("Copy\ninstance ID", "barcode", () => Copy(People.Room(), "instance ID"));
            Menu.Tile("Copy\nworld ID", "globe", () => Copy(People.Room().Split(':')[0], "world ID"));
            Menu.Tile("Mark a spot\nCTRL + M", "flag", Extras.Mark);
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
                Menu.Tile("Poke", "poke", () => Poke(p));
                if (!p.Friend && p.UserId != null)
                    Menu.Tile("Add friend", "addfriend", () => Social.Befriend(p.UserId, p.Name));
                Menu.Toggle("Always show\nall of avatar", "unveil", () => Guards.Allowed(p.UserId), v => Guards.Allow(p, v));
            }

            CameraEntry(p);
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
            Menu.Tile("Change Avatar\nBy ID", "hanger", () =>
            {
                var id = Text.AvatarId(Clip);
                if (id == null)
                    Toast.Say("Copy an avatar ID first. It looks like avtr_ and a long code");
                else
                    Wear(id);
            });
            Menu.Tile("Copy my\nAvatarID", "tag", () => Copy(People.Me == null ? "" : People.Me.Avatar, "avatar ID"));
            Menu.Tile("Favorite\nmine", "star", () => Keep(People.Me));
            var kept = Settings.Avatars();
            if (kept.Count > 0)
                Menu.Toggle("Remove\nfavorites", "unstar", () => dropping, v => dropping = v);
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
                        Wear(id);
                        return;
                    }

                    Settings.DropAvatar(id);
                    Menu.Refresh();
                });
            }
        }

        static void Wear(string id)
        {
            var ui = GameObject.Find("UserInterface");
            var t = ui == null ? null : ui.transform.Find("MenuContent/Screens/Avatar");
            var page = t == null ? null : t.GetComponent<AvatarPage>();
            if (page == null)
                throw new MissingMemberException("the avatar page isn't there");
            page.field_Public_MonoBehaviourPublicSiGaRuGaAcRu4StAvObUnique_0.field_Internal_ApiAvatar_0 =
                new ApiAvatar { id = id };
            page.ChangeToSelectedAvatar();
            Toast.Say("Changing avatar");
        }

        static void Protections()
        {
            Menu.Title("Protections");
            Menu.Line(() => Guards.Dropped + " events ignored, " + Guards.Slimmed + " avatars slimmed down");
            Menu.Toggle(
                "Event\nfloods", "flood", () => Settings.GuardEvents.Value, v => Settings.Set(Settings.GuardEvents, v));
            Menu.Toggle("Udon\nfloods", "code", () => Settings.GuardUdon.Value, v => Settings.Set(Settings.GuardUdon, v));
            Menu.Toggle("Heavy\navatars", "weight", () => Settings.GuardAvatars.Value, v =>
            {
                Settings.Set(Settings.GuardAvatars, v);
                if (!v)
                    Guards.Off();
            });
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
            Menu.Head("While a world loads");
            Menu.Toggle("Loading\nmusic", "loadnote", () => Settings.LoadingMusic.Value, v => Settings.Set(Settings.LoadingMusic, v));
            var mine = Tune.Files();
            Song("MONO's own", "mono", "");
            if (mine.Length > 1)
                Song("Any of\nmine", "shuffle", Tune.Any);
            foreach (var f in mine)
                Song(Text.OneLine(System.IO.Path.GetFileNameWithoutExtension(f), 24), "tune", System.IO.Path.GetFileName(f));
            Menu.Info("Your own MP3 or WAV files go in UserData \\ MonoVRC \\ Loading music");
            Menu.Slide("Loading music volume", 0, 1, () => Settings.LoadingLoud.Value,
                v => Mathf.RoundToInt(v * 100) + "%", v => Settings.Set(Settings.LoadingLoud, v));
        }

        static void Song(string name, string icon, string pick)
        {
            Menu.Pick(name, icon, Settings.LoadingSong.Value == pick, () =>
            {
                Settings.Set(Settings.LoadingSong, pick);
                Menu.Refresh();
            });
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

        static void Chat()
        {
            Menu.Title("Chatbox");
            Menu.Info("CTRL + Enter opens a line to type. Enter sends it, Escape closes it.");
            Menu.Toggle("Show chat", "typing", () => Settings.Chat.Value, v => Settings.Set(Settings.Chat, v));
            Menu.Tile("Say copied\ntext", "paste", () =>
            {
                if (Clip.Trim() == "")
                    Toast.Say("Copy some text first");
                else
                    Extras.Say(Clip);
            });
            Menu.Head("Quick words");
            foreach (var w in new[]
            {
                "Hi!", "Follow me", "One moment", "Back in 5", "Thank you", "Can't hear you", "Nice avatar", "Bye!"
            })
            {
                var t = w;
                Menu.Tile(t, null, () => Extras.Say(t));
            }
        }

        static void Interface()
        {
            Menu.Title("UI");
            Menu.Toggle(
                "Side panels", "panels", () => Settings.SideLists.Value, v => Settings.Set(Settings.SideLists, v));
            Menu.Toggle("Main menu and\nloading screen", "window", () => Settings.BigLook.Value, v =>
            {
                Settings.Set(Settings.BigLook, v);
                Toast.Say("This takes effect after a restart");
            });
            Menu.Toggle(
                "Animations", "animations", () => Settings.Animate.Value, v => Settings.Set(Settings.Animate, v));
            Menu.Toggle("Console\nwindow", "prompt", () => Settings.OwnConsole.Value, v =>
            {
                Settings.Set(Settings.OwnConsole, v);
                Terminal.Show(v);
            });
            Menu.Into("Colors", "colors", Colors);
            Menu.Into("Nameplates", "nameplate", Nameplates);
            Menu.Into("Notifications", "bell", Notifications);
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

        static void Colors()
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

        static void Notifications()
        {
            Menu.Title("Notifications");
            Menu.Toggle("Messages\non top", "hudtop", () => Settings.HudTop.Value, v => Settings.Set(Settings.HudTop, v));
            Menu.Toggle("Who joins\nand leaves", "comet", () => Settings.Toasts.Value, v => Settings.Set(Settings.Toasts, v));
            Menu.Toggle("Only when\nit's a friend", "friendsonly", () => Settings.HudFriends.Value,
                v => Settings.Set(Settings.HudFriends, v));
            Menu.Tile("Try it", "hudtry", Hud.Try);
            Menu.Head("Sound");
            foreach (var s in Chime.Sets)
            {
                var it = s;
                Menu.Pick(it[1], it[2], Settings.HudSound.Value == it[0], () =>
                {
                    Settings.Set(Settings.HudSound, it[0]);
                    Chime.Play("join");
                    Menu.Refresh();
                });
            }

            Func<float, string> part = v => Mathf.RoundToInt(v * 100) + "%";
            Menu.Slide("Volume", 0, 1, () => Settings.HudLoud.Value, part, v => Settings.Set(Settings.HudLoud, v));
            Menu.Head("Look");
            Menu.Slide("Size", .6f, 1.6f, () => Settings.HudSize.Value, part, v => Settings.Set(Settings.HudSize, v));
            Menu.Slide("Time on screen", 2, 10, () => Settings.HudStay.Value, v => v.ToString("0.0") + " s",
                v => Settings.Set(Settings.HudStay, v));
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

        static void Nameplates()
        {
            Menu.Title("Nameplates");
            Menu.Toggle("MONO\nnameplates", "nameplate", () => Settings.Plates.Value, v => Settings.Set(Settings.Plates, v));
            Menu.Toggle("Rank\ncolors", "medal", () => Settings.PlateRanks.Value, v => Settings.Set(Settings.PlateRanks, v));
            Menu.Toggle("Voice\nbars", "bars", () => Settings.PlateVoice.Value, v => Settings.Set(Settings.PlateVoice, v));
            Menu.Toggle("Ping and\nframes", "signal", () => Settings.PlateStats.Value, v => Settings.Set(Settings.PlateStats, v));
            Menu.Toggle("Platform", "devices", () => Settings.PlatePlatform.Value, v => Settings.Set(Settings.PlatePlatform, v));
            Menu.Toggle("Player\nnumber", "hash", () => Settings.PlateNumber.Value, v => Settings.Set(Settings.PlateNumber, v));
            Menu.Toggle("Public or\nprivate avatar", "lock", () => Settings.PlateAvatar.Value,
                v => Settings.Set(Settings.PlateAvatar, v));
            Menu.Toggle("Lagging and\ncrashed", "hourglass", () => Settings.PlateLag.Value, v => Settings.Set(Settings.PlateLag, v));
            Menu.Slide("Nameplate size", .6f, 3, () => Settings.PlateSize.Value,
                v => Mathf.RoundToInt(v / 1.4f * 100) + "%", v => Settings.Set(Settings.PlateSize, v));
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

            Menu.Head("Signing in");
            Menu.Toggle(
                "Sign in\ninvisible", "incognito", () => Settings.Invisible.Value, v => Settings.Set(Settings.Invisible, v));
            Menu.Toggle(
                "Ask which\naccount", "accounts", () => Settings.AskAccount.Value, v => Settings.Set(Settings.AskAccount, v));
            Menu.Head("Sound");
            Menu.Toggle("Hear\neveryone", "everyone", () => Settings.HearEveryone.Value, v =>
            {
                Settings.Set(Settings.HearEveryone, v);
                Toast.Say("This takes effect after a restart");
            });
            Menu.Head("About");
            Menu.Info("MONO " + Loader.Version + " on " + Endpoint.Server);
        }
    }
}
