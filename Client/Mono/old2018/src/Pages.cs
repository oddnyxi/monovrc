// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using VRC.Core;

namespace Mono2018
{
    static partial class Pages
    {
        internal static void Hub()
        {
            Kit.Title("");
            Kit.Tile(0, 0, "Player", "friend_icon_v2", "Respawn, third person, field of view", () => Kit.Go(Player));
            Kit.Tile(1, 0, "People", "InviteRequestIcon", "Who is here with you", () => Open(Here));
            Kit.Tile(2, 0, "Room", "world cam mode", "Join by ID, copy IDs, switch things off", () => Kit.Go(Room));
            Kit.Tile(3, 0, "Avatars", "Icon_Safety_Avatar_Shape", "Your favorites, and changing by ID", () => Open(Avatars));
            Kit.Tile(0, 1, "Movement", "go", "Fly, jump in the air, walk faster", () => Kit.Go(Movement));
            Kit.Tile(3, 1, "Look", "Filters", "Colors, name tags, HUD, frame limit", () => Kit.Go(Look));
            Kit.Tile(0, 2, "Music", "music", "Control whatever plays on this computer", () => Kit.Go(Music));
            if (Bots.Staff)
                Kit.Tile(1, 2, "Bots", "tpose", "Your photon bots: bring them, let them dance", () => Kit.Go(BotsFront));
            else
                Past(1, 2);
            Kit.Tile(2, 2, "Settings", "Icon_Shield_Custom", "Messages, clock, animations", () => Kit.Go(Options));

            var r = Kit.Room(1, 1, 2, 1);
            Kit.Spin(Kit.Dots(r, -210, 0, 182, 36, 9, Paint.Hex("0ea6ad")), 14);
            Kit.Spin(Kit.Dots(r, -210, 0, 160, 12, 6, Color.white), -22);
            Kit.Moon(r, -210, 0, .72f);
            Kit.Words(r, "M O N O", 205, 66, 400, 130, 104);
            var time = Kit.Words(r, "", 205, -40, 400, 90, 70);
            var date = Kit.Words(r, "", 205, -112, 400, 60, 44);
            Kit.Live(() =>
            {
                time.text = DateTime.Now.ToString(Settings.Clock24.Value ? "HH:mm:ss" : "h:mm:ss tt");
                date.text = DateTime.Now.ToString("dddd, MMMM d", System.Globalization.CultureInfo.InvariantCulture);
                date.color = Paint.Pale;
            });
        }

        static void Past(int col, int row)
        {
            Kit.Tile(col, row, "History", "Timer", "Who came and went, and where you've been", () => { page = int.MaxValue; Kit.Go(History); });
        }

        static int page;

        static void Open(Action a)
        {
            page = 0;
            Kit.Go(a);
        }

        static string Clip { get { return GUIUtility.systemCopyBuffer ?? ""; } }

        internal static void Copy(string s, string what)
        {
            if (string.IsNullOrEmpty(s))
            {
                Kit.Say("There's no " + what + " to copy yet");
                return;
            }

            GUIUtility.systemCopyBuffer = s;
            Kit.Say(char.ToUpperInvariant(what[0]) + what.Substring(1) + " copied");
        }

        internal static void Player()
        {
            Kit.Title("Player");
            Kit.Tile(0, 0, "Respawn", "Skull", "Back to the start of this world", () => Kit.Game.Respawn());
            if (VRCTrackingManager.IsInVRMode())
                Kit.Switch(1, 0, "Sitting", "Play while sitting down", () => VRCTrackingManager.GetSeatedPlayMode(), v => VRCTrackingManager.ToggleSeatedPlay());
            else
                Kit.Tile(1, 0, "Photo", "ui-mode-normal-cam", "Two seconds later, so that you can close the menu", Moves.Photo);
            Kit.Switch(2, 0, "Third person", "See yourself from behind. CTRL + T", () => Moves.Behind, Moves.Third);
            Kit.Fader(3, "Field of view", "How wide you see. 60 is the game's own", 50, 110, () => Settings.Fov.Value, v => Mathf.RoundToInt(v).ToString(), v =>
            {
                Settings.Set(Settings.Fov, Mathf.Round(v));
                if (Settings.Fov.Value == 60)
                    Moves.ResetFov();
            });
            Kit.Tile(0, 1, "Mark\nthis spot", "Pin", "Remember where you stand", Moves.Mark);
            Kit.Tile(1, 1, "Go to\nmy spot", "ui-mode-stable", "Back to the place you marked in this world", Moves.Back);
            Kit.Tile(2, 1, "Reload\navatars", "tpose", "Load everybody's avatar again", () =>
            {
                if (People.Me != null)
                    People.Me.ReloadAllAvatars(false);
                Kit.Say("Loading all avatars again");
            });
            Kit.Tile(0, 2, "Copy\nuser ID", "friend_icon_v2", "Your user ID", () => Copy(APIUser.CurrentUser == null ? "" : APIUser.CurrentUser.id, "user ID"));
            Kit.Tile(1, 2, "Copy\navatar ID", "Icon_Safety_Avatar_Shape", "The ID of what you're wearing", () => Copy(Mine() == null ? "" : Mine().id, "avatar ID"));
            Kit.Tile(2, 2, "Avatar\nstats", "Perf_Great", "How heavy your avatar is", () => Kit.Game.ShowAvatarStats());
        }

        static ApiAvatar Mine()
        {
            return People.Me == null ? null : People.Me.IODODBCCGFB;
        }

        internal static void SetWalls(bool v)
        {
            Settings.Set(Settings.Walls, v);
            Moves.Walls();
        }

        internal static void Movement()
        {
            Kit.Title("Movement");
            Kit.Switch(0, 0, "Fly", "CTRL + F. E goes up, Q goes down, SHIFT is faster", () => Moves.Flying, Moves.Fly);
            Kit.Switch(1, 0, "No walls", "While flying, walls don't stop you", () => Settings.Walls.Value, SetWalls);
            Kit.Fader(2, "Fly speed", "Meters a second, three times that with SHIFT", 1, 40, () => Settings.FlySpeed.Value, v => v.ToString("0"),
                v => Settings.Set(Settings.FlySpeed, Mathf.Round(v)));
            Kit.Fader(3, "Walk speed", "Times the world's own speed", 1, 6, () => Moves.Speed, v => v.ToString("0.0") + "x", v => Moves.Speed = Mathf.Round(v * 10) / 10);
            Kit.Switch(0, 1, "Air jump", "Jump again while you're in the air", () => Settings.AirJump.Value, v => Settings.Set(Settings.AirJump, v));
            Kit.Tile(1, 1, "Go where\nI look", "ui-mode-look-at", "CTRL + G works without the menu", Moves.ToLook);
            Kit.Tile(0, 2, "Normal\nspeeds", "Timer", "Fly at 5, walk at the world's own speed", () =>
            {
                Settings.Set(Settings.FlySpeed, 5);
                Moves.Speed = 1;
                Kit.Say("Speeds are back to normal");
            });
            Kit.Info(1, 2, 2, 1, "<b>CTRL + F</b>  fly\n<b>E / Q</b>  up and down\n<b>SHIFT</b>  faster", 58);
        }

        internal static void Hide(string what, bool v)
        {
            int n = Scenery.Set(what, v);
            if (v && n == 0)
            {
                Scenery.Set(what, false);
                Kit.Say("This world has none of those");
            }
        }

        internal static void Room()
        {
            Kit.Title("Room");
            Kit.Tile(0, 0, "Join\ncopied ID", "InviteIcon", "Copy an instance ID or link first", () =>
            {
                var r = People.RoomIn(Clip);
                if (r == null)
                    Kit.Say("Copy an instance ID first");
                else
                    Join(r);
            });
            Kit.Tile(1, 0, "Rejoin", "MOD_Animation", "Leave and come back", () => Join(People.Room));
            Kit.Tile(2, 0, "Copy\ninstance ID", "InviteRequestIcon", "For a friend to join you", () => Copy(People.Room, "instance ID"));
            Kit.Tile(3, 0, "Copy\nworld ID", "world cam mode", "The ID of this world", () => Copy(People.Room.Split(':')[0], "world ID"));
            Thing(0, 1, "Pickups", "pickups", "Hide things people can hold, only for you");
            Thing(1, 1, "Chairs", "chairs", "No more sitting down by accident");
            Thing(2, 1, "Mirrors", "mirrors", "Often worth many frames a second");
            Thing(3, 1, "Videos", "videos", "Switch off video screens, only for you");
            Thing(0, 2, "Glow", "glow", "The world's camera effects");
            var t = Kit.Info(1, 2, 2, 1, "", 54);
            Kit.Live(() => t.text = People.World == "" ? "Not in a world yet"
                : "<b>" + People.World + "</b>\nby " + RoomManagerBase.currentRoom.authorName + "\n" + People.All.Count + " of " + RoomManagerBase.currentRoom.capacity + " here");
        }

        static void Thing(int col, int row, string label, string what, string tip)
        {
            Kit.Switch(col, row, label, tip, () => !Scenery.Off(what), v => Hide(what, !v));
        }

        static void Join(string r)
        {
            if (string.IsNullOrEmpty(r))
                Kit.Say("You're not in an instance");
            else
            {
                int i = r.IndexOf(':');
                VRCFlowManager.GFADDOGKAOC.EnterWorld(r.Substring(0, i), r.Substring(i + 1), null, e => Kit.Say("Couldn't join: " + e), false);
            }
        }

        internal static void Here()
        {
            Kit.Title("People");
            Kit.Watch(() => People.Version);
            var l = People.All.Where(p => p.Here).OrderBy(p => !p.Me).ThenBy(p => p.Away()).ToList();
            int pages = Mathf.Max(1, (l.Count + 8) / 9);
            page = Mathf.Clamp(page, 0, pages - 1);
            int k = 0;
            foreach (var p in l.Skip(page * 9).Take(9))
            {
                var q = p;
                var t = Kit.Tile(k % 3, k / 3, p.Name, "friend_icon_v2", p.Me ? "You" : p.Friend ? "A friend of yours" : "Go to them, copy their IDs, keep their avatar",
                    () => Kit.Go(() => One(q.Id)));
                var face = t.Find("Icon").GetComponent<UnityEngine.UI.Image>();
                face.color = p.Rank;
                face.rectTransform.anchoredPosition = new Vector2(0, 90);
                var far = Kit.Words(t, "", 0, -22, 380, 60, 44);
                Kit.Live(() =>
                {
                    far.text = q.Me ? "you" : q.Talking ? "talking, " + q.Away() + " m" : q.Away() + " m away";
                    far.color = Paint.Pale;
                });
                k++;
            }

            if (l.Count == 0)
                Kit.Info(0, 0, 3, 1, "Not in a world yet", 64);
            Kit.Arrows(page, pages, to => { page = to; Kit.Again(); });
        }

        internal static void One(string id)
        {
            var p = People.All.FirstOrDefault(x => x.Id == id && x.Here);
            Kit.Watch(() => People.All.Any(x => x.Id == id) ? 1 : 0);
            Kit.Title(p == null ? "Somebody" : p.Name);
            if (p == null)
            {
                Kit.Info(0, 0, 4, 1, "They aren't here any more", 72);
                return;
            }

            var face = VRCPlayer.GetUserThumbnailImage(p.User);
            var t = Kit.Info(0, 0, 2, 1, "", 60, face == null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            if (face != null)
            {
                var i = Kit.Icon(t.transform.parent, "UISprite", -230, 0, 290);
                i.sprite = Sprite.Create(face, new Rect(0, 0, face.width, face.height), new Vector2(.5f, .5f));
                t.rectTransform.anchoredPosition = new Vector2(150, 0);
                t.rectTransform.sizeDelta = new Vector2(440, 330);
            }

            Kit.Live(() =>
            {
                if (p.Here)
                    t.text = "<b><color=#" + ColorUtility.ToHtmlStringRGB(p.Rank) + ">" + p.Name.Replace("<", "") + "</color></b>\n"
                        + (p.Me ? "you" : p.Away() + " m away" + (p.Talking ? ", talking" : "")) + "\n" + (p.Avatar == null ? "" : p.Avatar.name);
            });
            if (!p.Me)
            {
                Kit.Tile(2, 0, "Go to\nthem", "go", "Teleport next to them", () =>
                {
                    if (p.Here)
                        Moves.Go(p.At + Vector3.up * .1f);
                });
                Kit.Tile(3, 0, "Game's\npage", "Icon_Information", "Mute, block, friend: the game's own page for them", () =>
                {
                    Kit.Game.SetSelectedUser(p.User);
                    Kit.Game.SetMenuIndex(3);
                });
            }

            Kit.Tile(0, 1, "Copy\nname", "InviteRequestIcon", "Their name", () => Copy(p.Name, "name"));
            Kit.Tile(1, 1, "Copy\nuser ID", "friend_icon_v2", "Their user ID", () => Copy(p.Id, "user ID"));
            Kit.Tile(2, 1, "Copy\navatar ID", "Icon_Safety_Avatar_Shape", "The ID of what they're wearing", () => Copy(p.Avatar == null ? "" : p.Avatar.id, "avatar ID"));
            Kit.Tile(3, 1, "Keep\navatar", "FavoriteStar-yellow-outline-512", "Add it to your favorites", () => Keep(p.Avatar));
        }

        static bool dropping;

        static void Keep(ApiAvatar a)
        {
            if (a == null || People.AvatarIn(a.id) == null)
            {
                Kit.Say("That avatar hasn't loaded yet");
                return;
            }

            if (a.releaseStatus == "private" && a.authorId != (APIUser.CurrentUser == null ? "" : APIUser.CurrentUser.id))
            {
                Kit.Say("That avatar is private");
                return;
            }

            Settings.Keep(a.id, a.name);
            Kit.Say(a.name + " is in your favorites");
            Kit.Again();
        }

        internal static void Avatars()
        {
            Kit.Title("Avatars");
            var l = Settings.Kept();
            if (l.Count == 0)
                dropping = false;
            Kit.Tile(0, 0, "Wear\ncopied ID", "preview-full-Icon_AddTag_Unused", "Copy an avatar ID first. It starts with avtr_", () =>
            {
                var id = People.AvatarIn(Clip);
                if (id == null)
                    Kit.Say("Copy an avatar ID first");
                else
                    People.Wear(id, Kit.Say);
            });
            Kit.Tile(1, 0, "Keep\nmine", "FavoriteStar-yellow-outline-512", "Add what you're wearing to your favorites", () => Keep(Mine()));
            Kit.Switch(2, 0, "Remove", "While this is on, pressing a favorite removes it", () => dropping, v =>
            {
                dropping = v && Settings.Kept().Count > 0;
                Kit.Again();
            });
            int pages = Mathf.Max(1, (l.Count + 5) / 6);
            page = Mathf.Clamp(page, 0, pages - 1);
            int k = 3;
            foreach (var a in l.Skip(page * 6).Take(6))
            {
                var id = a.Key;
                Kit.Tile(k % 3, k / 3, a.Value, dropping ? "Icon_Close_X" : "Icon_Safety_Avatar_Shape", dropping ? "Remove it" : "Wear it", () =>
                {
                    if (!dropping)
                    {
                        People.Wear(id, Kit.Say);
                        return;
                    }

                    Settings.Drop(id);
                    Kit.Again();
                });
                k++;
            }

            if (l.Count == 0)
                Kit.Info(0, 1, 3, 1, "Your favorites will be here.\nKeep yours, or somebody else's from their page.", 58);
            Kit.Arrows(page, pages, to => { page = to; Kit.Again(); });
        }

        internal static void Look()
        {
            Kit.Title("Look");
            Kit.Tile(0, 0, "Colors", "Candy", "For the whole quick menu", () => Kit.Go(Colors));
            Kit.Switch(1, 0, "HUD", "The microphone and messages in front of you", () => VRCUiManager.GFADDOGKAOC.GetHUDVisibility(), v => VRCUiManager.GFADDOGKAOC.ToggleHUDVisibility());
            Kit.Switch(2, 0, "Name tags", "Above everybody's head", () => VRCPlayer.GlobalNameplateVisibility(), v => VRCPlayer.ToggleGlobalNameplateVisibility());
            Kit.Switch(3, 0, "Tooltips", "The words above this page", () => VRCInputManager.HJGBAJKCJPL, v => VRCInputManager.HJGBAJKCJPL = v);
            Kit.Switch(0, 1, "Animations", "Turning rings, jumping tiles, the shine below", () => Settings.Moving.Value, v => Settings.Set(Settings.Moving, v));
            Kit.Switch(1, 1, "Side strip", "The strip on the right", () => Settings.Strip.Value, v =>
            {
                Settings.Set(Settings.Strip, v);
                Kit.Again();
            });
            Kit.Switch(2, 1, "24 hours", "How the clock counts", () => Settings.Clock24.Value, v => Settings.Set(Settings.Clock24, v));
            Kit.Switch(0, 2, "MONO tags", "Name tags with the moon, the rank and the distance", () => Settings.Tags.Value, v => Settings.Set(Settings.Tags, v));
            Kit.Switch(1, 2, "MONO notes", "The panel and the comet in front of you", () => Settings.Notes.Value, v => Settings.Set(Settings.Notes, v));
            Kit.Switch(2, 2, "MONO loading", "The moon and your colors while worlds load", () => Settings.OwnLoading.Value, v => Settings.Set(Settings.OwnLoading, v));
            int[] limits = { 0, 60, 90, 144 };
            Kit.Tile(3, 1, "Frame limit\n" + (Settings.Frames.Value == 0 ? "none" : Settings.Frames.Value.ToString()), "Timer", "Fewer frames keep the computer cooler", () =>
            {
                Settings.Set(Settings.Frames, limits[(Array.IndexOf(limits, Settings.Frames.Value) + 1) % limits.Length]);
                Moves.Frames();
                Kit.Again();
            });
        }

        internal static void Colors()
        {
            Kit.Title("Colors");
            for (int i = 0; i < Paint.Themes.Length; i++)
            {
                var c = Paint.Themes[i];
                Swatch(i % 4, i / 4, c.Name, Paint.Hex(c.Main), c.Name == "2018" ? "The game's own colors" : "Use " + c.Name, () => Paint.Choose(c.Name));
            }

            Swatch(0, 2, "Rainbow", Color.white, "All of them, slowly", () => Paint.Choose("Rainbow"));
            Swatch(1, 2, "Copied", Color.gray, "Copy six letters of a color first, like ff8800", () =>
            {
                var s = Clip.Trim().TrimStart('#').ToLowerInvariant();
                if (Paint.Valid(s))
                    Paint.Choose(s);
                else
                    Kit.Say("Copy a color first, like ff8800");
            });
            Kit.Tile(2, 2, "Surprise\nme", "question", "Any color", () =>
                Paint.Choose(ColorUtility.ToHtmlStringRGB(Color.HSVToRGB(UnityEngine.Random.value, UnityEngine.Random.Range(.55f, 1), 1)).ToLowerInvariant()));
        }

        static void Swatch(int col, int row, string name, Color c, string tip, Action a)
        {
            var t = Kit.Tile(col, row, name, null, tip, a);
            Kit.Icon(t, "Icon_UserStatusDot", 0, 55, 150, c).name = "Swatch";
            var ring = Kit.Dots(t, 0, 55, 108, 24, 11, Color.white);
            Kit.Spin(ring, 30);
            var words = t.Find("Text").GetComponent<UnityEngine.UI.Text>();
            words.rectTransform.anchorMin = words.rectTransform.anchorMax = new Vector2(.5f, .5f);
            words.rectTransform.anchoredPosition = new Vector2(0, -130);
            words.rectTransform.sizeDelta = new Vector2(384, 100);
            words.fontSize = 60;
            Kit.Live(() => ring.gameObject.SetActive(Settings.Theme.Value == name || name == "Copied" && Paint.Valid(Settings.Theme.Value)));
        }

        [DllImport("user32.dll")]
        static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        static void Key(byte k)
        {
            keybd_event(k, 0, 1, UIntPtr.Zero);
            keybd_event(k, 0, 3, UIntPtr.Zero);
        }

        internal static void Music()
        {
            Kit.Title("Music");
            Kit.Tile(0, 0, "Previous", "Icon_Next_Arrow", "The song before", () => Key(0xB1)).Find("Icon").localEulerAngles = new Vector3(0, 0, 180);
            Kit.Tile(1, 0, "Play / Pause", "music", "Like the key on your keyboard", () => Key(0xB3));
            Kit.Tile(2, 0, "Next", "Icon_Next_Arrow", "The next song", () => Key(0xB0));
            Kit.Tile(3, 0, "Louder", "Icon_Up_Arrow", "The whole computer", () => Key(0xAF));
            Kit.Tile(3, 1, "Quieter", "Icon_Down_Arrow", "The whole computer", () => Key(0xAE));
            Kit.Tile(2, 1, "Mute PC", "ear_mute", "Everything off, and on again", () => Key(0xAD));
            Kit.Info(0, 1, 2, 1, "Controls whatever plays on this computer, like your media keys.", 56);
        }

        internal static void History()
        {
            Kit.Title("History");
            Kit.Watch(() => People.Version);
            const int lines = 14;
            var l = People.Journal;
            int pages = Mathf.Max(1, (l.Count + lines - 1) / lines);
            page = Mathf.Clamp(page, 0, pages - 1);
            var text = l.Count == 0 ? "Nothing yet" : string.Join("\n", l.Skip(page * lines).Take(lines).Select(x => x.Replace("<", "")).ToArray());
            Kit.Info(0, 0, 3, 3, text, 62, l.Count == 0 ? TextAnchor.MiddleCenter : TextAnchor.UpperLeft);
            if (pages > 1)
                Kit.Arrows(page, pages, to => { page = to; Kit.Again(); });
            else
                Kit.Tile(3, 1, "Clear", "Icon_Close_X", "Forget this list", () =>
                {
                    People.Journal.Clear();
                    People.Version++;
                });
        }

        internal static void Options()
        {
            Kit.Title("Settings");
            Kit.Switch(0, 0, "Join notes", "Tells you who joins and who leaves", () => Settings.JoinNotes.Value, v => Settings.Set(Settings.JoinNotes, v));
            Kit.Switch(1, 0, "Friends only", "Only tell me about friends", () => Settings.FriendsOnly.Value, v => Settings.Set(Settings.FriendsOnly, v));
            Kit.Switch(2, 0, "Skip GO", "Worlds open without pressing GO", () => VRCInputManager.BHPGCMDBKKG, v => VRCInputManager.BHPGCMDBKKG = v);
            Kit.Switch(3, 0, "Own space", "People fade when they come too close", () => VRCInputManager.FKPHPCANECA, v => VRCInputManager.FKPHPCANECA = v);
            Kit.Tile(0, 1, "Try a\nmessage", "Speechbubble_1", "One of each kind, look past the menu", () =>
            {
                Notes.Say("Hello from MONO");
                var me = People.All.FirstOrDefault(x => x.Me);
                if (me != null)
                    Notes.Fly(me, true);
            });
            Kit.Switch(0, 2, "Sounds", "Quiet ones, with each message", () => Settings.Sounds.Value, v => Settings.Set(Settings.Sounds, v));
            if (Bots.Staff)
                Past(1, 2);
            Kit.Info(1, 1, 3, 1, "<b>MONO " + Loader.Version + "</b> for VRChat 2018.4.4\nThe game only talks to " + new Uri(Address.Api).Host + ".", 58);
        }
    }
}
