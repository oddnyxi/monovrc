// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase;

namespace NebulaLoader
{
    static partial class Pages
    {
        internal static Page BotsPage, PersonPage;
        static int about;
        static float radius = 3, turns = 4;
        static string shape = "ring", around = "";

        internal static readonly string[][] Shapes =
        {
            new[] { "ring", "Ring", "ring" },
            new[] { "sides", "Both sides", "people" },
            new[] { "grid", "Crowd behind", "grid" },
            new[] { "train", "Conga line", "list" }
        };

        static string Clip
        {
            get
            {
                return GUIUtility.systemCopyBuffer ?? "";
            }

            set
            {
                GUIUtility.systemCopyBuffer = value;
            }
        }

        internal static void Copy(string s, string what)
        {
            if (string.IsNullOrEmpty(s))
            {
                Toast.Say("There's no " + what + " to copy yet");
                return;
            }

            Clip = s;
            Toast.Say(char.ToUpperInvariant(what[0]) + what.Substring(1) + " copied");
        }

        internal static Page ShapePage;
        internal static Page ManagePage;
        internal static Page OnePage;
        internal static Page MimicPage;
        internal static Page SoundPage;
        internal static Page Hub;
        internal static Page You;
        internal static Page Friends;
        internal static Page FriendPage;
        internal static Page Inbox;
        internal static Page NotePage;
        internal static Page Chat;
        internal static Page StaffPage;
        internal static Page People;
        internal static Page World;
        internal static Page Avatars;
        internal static Page Move;
        internal static Page View;
        internal static Page Guard;
        internal static Page Look;

        internal static void CopyRoom()
        {
            Copy(NebulaLoader.People.Room(), "instance ID");
        }

        internal static void Rejoin()
        {
            var r = NebulaLoader.People.Room();
            if (r == "")
                Toast.Say("You're not in an instance");
            else
                Networking.GoToRoom(r);
        }

        internal static void Build()
        {
            Hub = new Page("Nebula", null, ListHub);
            You = new Page("You", Hub, AboutMe);
            Friends = new Page("Friends", Hub, ListFriends);
            FriendPage = new Page("Friend", Friends, AboutFriend);
            Inbox = new Page("Inbox", Hub, ListInbox);
            NotePage = new Page("Message", Inbox, AboutNote);
            Chat = new Page("Chat", Hub);
            StaffPage = new Page("Staff", Hub, ListStaff);
            People = new Page("People", Hub, ListPeople);
            World = new Page("World", Hub);
            Avatars = new Page("Avatars", Hub, ListAvatars);
            Move = new Page("Movement", Hub);
            View = new Page("View", Hub);
            Guard = new Page("Protection", Hub);
            Look = new Page("Look", Hub);
            BotsPage = new Page("Bots", Hub, BotsFront);
            ManagePage = new Page("Bot list", BotsPage, ListBots);
            OnePage = new Page("Bot", ManagePage, AboutBot);
            MimicPage = new Page("Mimic", BotsPage, ListMimic);
            SoundPage = new Page("Sounds", BotsPage, ListSound);
            var shapes = ShapePage = new Page("Bot shapes", BotsPage);
            PersonPage = new Page("Person", People, About);
            Move.Header("Flying")
                .Switch("Fly", "Ctrl+F. WASD to move, E up, Q down, Shift for fast", () => Moves.Flying, Moves.Fly)
                .Switch("Through walls", "Walls don't stop you while you fly", () => Settings.NoClip.Value, v =>
            {
                Settings.Set(Settings.NoClip, v);
                Moves.Body(NebulaLoader.People.Local);
            })
                .Slider(
                    "Flying speed", 1, 40, Settings.FlySpeed.Value, v => v.ToString("0.#") + " m/s",
                    v => Settings.Set(Settings.FlySpeed, v))
                .Header("On foot")
                .Slider(
                    "Walking speed", 1, 6, 1, v => v.ToString("0.0") + "x", v => Moves.Speed = Mathf.Round(v * 10) / 10)
                .Switch("Jump in the air", "Jump again without landing", () => Moves.AirJump, v => Moves.AirJump = v)
                .Button("Go where I look", "Ctrl+G. Teleports you to that spot", "look", Moves.ToLook)
                .Visible(false);
            World.Header("Instance")
                .Button("Copy instance ID", "Send it to a friend so they can join", "copy", CopyRoom)
                .Button("Join copied ID", "Goes to the instance you copied", "door", () =>
            {
                var r = Text.Room(Clip);
                if (r == null)
                    Toast.Say("Copy an instance ID first");
                else
                    Networking.GoToRoom(r);
            })
                .Button("Rejoin", "Leaves and comes straight back", "again", Rejoin)
                .Button(
                    "Copy world ID", "The ID of this world", "globe",
                    () => Copy(NebulaLoader.People.Room().Split(':')[0], "world ID"))
                .Header("Hide, only for you")
                .Switch(
                    "Pickups", "Things people carry around become invisible", () => Scenery.Pickups, Scenery.SetPickups)
                .Switch("Chairs", "You can't sit down by accident", () => Scenery.Chairs, Scenery.SetChairs)
                .Switch("Mirrors", "Makes many worlds run smoother", () => Scenery.Mirrors, Scenery.SetMirrors)
                .Switch("Video players", "Turns the screens off", () => Scenery.Videos, Scenery.SetVideos)
                .Switch("Glow", "No bloom and other camera effects", () => Scenery.Glow, Scenery.SetGlow)
                .Visible(false);
            View.Header("On the desktop screen")
                .Switch(
                    "Names", "Names and distance, also through walls", () => Settings.Names.Value,
                    v => Settings.Set(Settings.Names, v))
                .Switch(
                    "Player list", "Everyone here, nearest first", () => Settings.PlayerList.Value,
                    v => Settings.Set(Settings.PlayerList, v))
                .Switch("Third person", "Ctrl+T. See yourself from behind", () => Moves.Behind, Moves.Third)
                .Header("Camera")
                .Slider("Field of view", 50, 110, Settings.Fov.Value, v => Mathf.RoundToInt(v) + "\u00b0", v =>
            {
                Settings.Set(Settings.Fov, Mathf.Round(v));
                if (Mathf.Round(v) == 60)
                    Moves.ResetFov();
            }).Header("Frame limit, frames a second");
            foreach (var n in new[] { 60, 90, 144, 240 })
            {
                int f = n;
                View.Word(f.ToString(), () =>
                {
                    Moves.Frames(f);
                    Toast.Say("Limited to " + f + " frames a second");
                });
            }

            View.Visible(false);
            Guard.Status(
                () => Guards.Dropped + (Guards.Dropped == 1 ? " event" : " events") + " ignored, " + Guards.Slimmed
                + (Guards.Slimmed == 1 ? " avatar" : " avatars") + " slimmed down")
                .Header("Limits")
                .Switch(
                    "Event floods", "Ignores someone sending far too much", () => Settings.GuardEvents.Value,
                    v => Settings.Set(Settings.GuardEvents, v))
                .Switch(
                    "World events", "Ignores the same world event set off over and over",
                    () => Settings.GuardUdon.Value, v => Settings.Set(Settings.GuardUdon, v))
                .Switch(
                    "Heavy avatars", "Hides the parts that would slow you down", () => Settings.GuardAvatars.Value, v =>
            {
                Settings.Set(Settings.GuardAvatars, v);
                if (!v)
                    Guards.Off();
            }).Visible(false);
            shapes.Header("Shape");
            foreach (var s in Shapes)
            {
                var id = s[0];
                shapes.Button(s[1], "", s[2], () =>
                {
                    shape = id;
                    Go();
                });
            }

            shapes.Header("Distance and speed").Slider("Distance", .5f, 15, radius, v => v.ToString("0.0") + " m", v =>
            {
                radius = v;
                goAt = Time.unscaledTime + .15f;
            }).Slider("Turns a minute", -30, 30, turns, v => Mathf.RoundToInt(v).ToString(), v =>
            {
                turns = Mathf.Round(v);
                goAt = Time.unscaledTime + .15f;
            }).Visible(false);
            Look.Header("Nameplates")
                .Switch(
                    "Nebula's nameplates", "Off: the game's own", () => Settings.Plates.Value,
                    v => Settings.Set(Settings.Plates, v))
                .Switch(
                    "Pictures", "Profile pictures on the plates", () => Settings.PlateFaces.Value,
                    v => Settings.Set(Settings.PlateFaces, v))
                .Switch(
                    "Stats", "Platform, ping and frames above everyone's name", () => Settings.PlateStats.Value,
                    v => Settings.Set(Settings.PlateStats, v))
                .Switch(
                    "Rank colors", "A ring in the color of their trust rank", () => Settings.PlateRanks.Value,
                    v => Settings.Set(Settings.PlateRanks, v));
            Look.Header("General")
                .Switch(
                    "Joins and leaves", "Says who comes and goes", () => Settings.Toasts.Value,
                    v => Settings.Set(Settings.Toasts, v))
                .Link("Protection", "Limits for floods and heavy avatars", "shield", Guard)
                .Switch(
                    "Side lists", "Who is here and who hears you, beside the menu", () => Settings.SideLists.Value, v =>
            {
                Settings.Set(Settings.SideLists, v);
                Shell.Refresh();
            }).Switch(
                "Hear everyone", "All voices at once instead of a few. Needs a restart",
                () => Settings.HearEveryone.Value, v =>
            {
                Settings.Set(Settings.HearEveryone, v);
                Toast.Say("This takes effect after a restart");
            })
                .Status(
                    () => "Nebula Loader " + Loader.Version + " on " + Endpoint.Server
                    + ". Based on Odium by Nyxi (Subway)")
                .Visible(false);
            Chat.Button("Say copied text", "Shown over your head", "say", () =>
            {
                if (Clip.Trim() == "")
                    Toast.Say("Copy some text first");
                else
                    Extras.Say(Clip);
            })
                .Button(
                    "Type", "Ctrl+Enter on the keyboard", "list", () => Toast.Say("Close the menu and press Ctrl+Enter"))
                .Header("Quick words");
            foreach (var q in new[]
            {
                "Hi!",
                "Follow me",
                "One moment",
                "Back in 5",
                "Thank you",
                "Can't hear you",
                "Nice avatar",
                "Bye!"
            }

            )
            {
                var t = q;
                Chat.Word(t, () => Extras.Say(t));
            }

            Chat.Header("Signals")
                .Button("Wave", "", "smile", () => Call("wave", "You waved"))
                .Button("Come here", "", "here", () => Call("come", "Asked everyone to come over"))
                .Button("Mark a spot", "", "look", Extras.Mark)
                .Header("Settings")
                .Switch(
                    "Show chat", "Words, typing dots and marks from others", () => Settings.Chat.Value,
                    v => Settings.Set(Settings.Chat, v))
                .Visible(false);
            Menu.AddToSelectedUser(g =>
            {
                const float w = 212;
                Ui.Tile(g, "Go to them", "here", 64, 56, w, 124, () => With(ToThem));
                Ui.Tile(g, "Copy ID", "copy", 64 + (w + 16), 56, w, 124, () => With(p => Copy(p.UserId, "user ID")));
                Ui.Tile(g, "Poke", "wave", 64 + 2 * (w + 16), 56, w, 124, () => With(p =>
                {
                    Rpc.Send("poke", null, p.Id);
                    Toast.Say("You poked " + p.Name);
                }));
                Ui.Tile(g, "More", "moon", 64 + 3 * (w + 16), 56, w, 124, () => With(p =>
                {
                    about = p.Id;
                    Menu.Jump(PersonPage);
                }));
            });
        }

        static void Call(string what, string said)
        {
            if (Rpc.Send(what))
                Toast.Say(said);
            else
                Toast.Say("Load into a world first");
        }

        static int seen, staff = -1;
        static string friend = "", note = "";

        static void ListHub(Page page)
        {
            Rpc.Fresh();
            page.Clear();
            int n = Social.Inbox.Count;
            Tab(page, "Here", "people", People);
            Tab(page, "World", "globe", World);
            Tab(page, "Avatars", "shirt", Avatars);
            Tab(page, "Protection", "shield", Guard);
            Tab(page, "Movement", "wing", Move);
            Tab(page, "View", "eye", View);
            Tab(page, "Chat", "say", Chat);
            Tab(page, "Friends", "heart", Friends);
            Tab(page, n == 0 ? "Inbox" : "Inbox (" + n + ")", "mail", Inbox);
            Tab(page, "You", "person", You);
            Tab(page, "Look", "drop", Look);
            if (Bots.Allowed)
                Tab(page, "Bots", "bot", BotsPage);
            if (Rpc.Staff)
                Tab(page, "Staff", "crown", StaffPage);
        }

        static void Tab(Page page, string word, string icon, Page to)
        {
            page.Button(word, "", icon, () => Menu.Show(to), true);
        }

        static void AboutMe(Page page)
        {
            page.Clear();
            var u = APIUser.CurrentUser;
            if (u == null)
            {
                page.Header("You're not signed in");
                return;
            }

            page.Self(u.displayName, Text.OneLine(u.statusDescription ?? ""), () => u.userIcon, null);
            page.Status(
                () => "Your role on this server: " + (Rpc.Known == "user" ? "none" : Rpc.Known)
                + (Rpc.Joined ? "" : ". The game server hasn't answered yet"));
            page.Header("Picture");
            page.Button("Change picture", "Opens your settings on the website", "person", () =>
            {
                Application.OpenURL(Rewriter.ApiRoot + "/settings");
                Toast.Say("The website opened on your desktop");
            });
            page.Danger(
                "Remove picture", "Back to your first letter", "close",
                () => Web.Do("DELETE", "/nebula/picture", null, "Picture removed"));
            page.Header("Your nameplate, for people with Nebula");
            page.Button("Use copied text", "Shown under your name, up to 48 letters", "copy", () =>
            {
                var t = Text.OneLine(Clip, 48);
                if (t == "")
                    Toast.Say("Copy some text first");
                else
                    Line(t);
            });
            page.Button(
                "Clear the line",
                Settings.PlateLine.Value == "" ? "There is none now" : "Now: " + Settings.PlateLine.Value, "close",
                () => Line(""));
            page.Header("Status");
            foreach (var s in new[]
            {
                new[] { "join me", "Join me", "heart" },
                new[] { "active", "Online", "smile" },
                new[] { "ask me", "Ask me", "door" },
                new[] { "busy", "Busy", "stop" }
            }

            )
            {
                var x = s;
                page.Button(
                    x[1], "", x[2],
                    () => Web.Do("PUT", "/users/" + u.id, Json.Object("status", x[0]), "Your status is " + x[1]));
            }
        }

        static void Line(string t)
        {
            Settings.Set(Settings.PlateLine, t);
            Extras.SendPlate();
            Menu.Show(You);
            Toast.Say(t == "" ? "Line cleared" : "Your nameplate says: " + t);
        }

        static void Fresh()
        {
            if (!Menu.Open)
                return;
            if (seen != Social.Version && (Menu.Now == Friends || Menu.Now == Inbox || Menu.Now == FriendPage))
                Menu.Show(Menu.Now);
            if (counted != Bots.Version && (Menu.Now == BotsPage || Menu.Now == ManagePage || Menu.Now == OnePage))
                Menu.Show(Menu.Now);
            int k = (Rpc.Staff ? 1000 : 0) + (Bots.Allowed ? 2000 : 0) + Social.Inbox.Count;
            if (
                !Bots.Allowed
                    && (Menu.Now == BotsPage || Menu.Now == OnePage || Menu.Now != null && Menu.Now.Parent == BotsPage))
                Menu.Show(Hub);
            if (k != staff)
            {
                staff = k;
                if (Menu.Now == Hub)
                    Menu.Show(Hub);
            }
        }

        static float goAt;

        internal static void Tick()
        {
            Fresh();
            if (goAt > 0 && Time.unscaledTime > goAt)
            {
                goAt = 0;
                Go();
            }

            if (copyAt > 0 && Time.unscaledTime > copyAt)
            {
                copyAt = 0;
                Bots.SendCopy();
            }

            if (soundAt > 0 && Time.unscaledTime > soundAt)
            {
                soundAt = 0;
                Bots.SendSound();
            }

            Bots.Watched = Menu.Open
                && (Menu.Now == BotsPage || Menu.Now == OnePage || Menu.Now != null && Menu.Now.Parent == BotsPage);
        }

        static void Go()
        {
            Bots.Send(
                "pattern", "style", shape, "target", around, "radius", radius, "rpm", turns, "face",
                shape == "sides" || shape == "grid" ? "same" : "in");
        }
    }
}
