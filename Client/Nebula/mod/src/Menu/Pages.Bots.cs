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
        static int counted;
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
            {
                Toast.Say("No bots for that");
                return;
            }

            Bots.Send(cmd, new object[] { "ids", ids }.Concat(more).ToArray());
        }

        static void Join(string[] ids)
        {
            var me = Me();
            if (me != null)
                Tell(ids, "joinMe", "who", me);
        }

        static void Come(string[] ids)
        {
            var me = NebulaLoader.People.Me;
            if (me == null)
                Toast.Say("Load into a world first");
            else
                Tell(ids, "teleportTo", "actor", me.Id);
        }

        static void Mine(string[] ids)
        {
            var me = NebulaLoader.People.Me;
            if (me == null || me.Avatar == "")
                Toast.Say("Load into a world first");
            else
                Tell(ids, "switchAvatar", "avatarId", me.Avatar);
        }

        static void Speak(string[] ids)
        {
            var t = Text.OneLine(Clip, 144);
            if (t == "")
                Toast.Say("Copy some text first");
            else
                Tell(ids, "chat", "text", t);
        }

        static void Status(string[] ids)
        {
            var t = Text.OneLine(Clip, 32);
            if (t == "")
                Toast.Say("Copy some text first");
            else
                Tell(ids, "setStatus", "status", "active", "description", t);
        }

        static void BotsFront(Page b)
        {
            b.Clear();
            counted = Bots.Version;
            var l = Bots.List;
            int off = l.Count(x => !x.Active);
            Func<string[]> all = () => Ids(x => true);
            b.Status(() => Bots.State);
            b.Button("Join me", "", "here", () =>
            {
                around = "";
                Join(all());
            })
                .Button("Start all", "", "play", () => Bots.Send("startMany"))
                .Button("Stop all", "", "stop", () => Bots.Send("stopMany"))
                .Button(l.Length == 0 ? "Bot list" : "List (" + l.Length + ")", "", "list", () =>
            {
                kind = "All";
                many = false;
                Menu.Show(ManagePage);
            }, true);
            b.Header("Add bots");
            foreach (var n in new[] { 1, 5, 10, 20 })
            {
                int k = n;
                b.Word("Add " + n, () =>
                {
                    Bots.Send("generateAccount", "count", k, "autoLogin", true);
                    Toast.Say("Making " + Many(k));
                });
            }

            if (l.Length > 0)
            {
                b.Header("Remove bots");
                foreach (var n in new[] { 1, 5, 10 })
                {
                    int k = n;
                    if (l.Length > n)
                        b.Sure("Remove " + n, () => Bots.Remove(Bots.Spare(k)));
                }

                b.Sure("Remove all", () => Bots.Remove(all()));
                if (off > 0 && off < l.Length)
                    b.Danger(
                        "Remove " + off + " that are off", "The others stay", "trash",
                        () => Bots.Remove(Ids(x => !x.Active)));
                b.Button("Pick which ones", "Tick bots in the list, then remove them", "check", () =>
                {
                    kind = "All";
                    many = true;
                    picked.Clear();
                    Menu.Show(ManagePage);
                }, true);
            }

            b.Header("Mimic and sounds")
                .Link("Mimic", "They copy someone's moves, voice, emojis, chat", "copy", MimicPage)
                .Link("Sounds", "Make a strange sound and loop it", "sound", SoundPage);
            b.Header("Move")
                .Switch(
                    "Fast serialization", "Moves go out up to 20 times a second instead of 4", () => Bots.Fast,
                    Bots.SetFast)
                .Switch("Follow me", "They come along when you change worlds", () => Bots.Follow, v =>
            {
                var me = Me();
                if (v && me == null)
                    return;
                Bots.Send("follow", "on", v);
            })
                .Link("Shapes", "How they stand and move around you", "ring", ShapePage)
                .Button("Come here", "All of them, to where you stand", "pin", () => Come(all()))
                .Button(
                    "Freeze", "They stay exactly where they are", "pause", () => Bots.Send("pattern", "style", "hold"))
                .Button("Respawn", "Back to where the world starts", "again", () => Bots.Send("respawn"))
                .Button("Leave the world", "They stay signed in", "door", () => Bots.Send("leave"));
            b.Header("Avatars and words")
                .Button("Wear my avatar", "All of them change into yours, if it's public", "shirt", () => Mine(all()))
                .Button("Random avatars", "Every bot gets a different one", "again", () => Bots.Send("randomAvatars"))
                .Button("Say copied text", "Over their heads, for everyone", "say", () => Speak(all()))
                .Button("Set copied status", "The line under their names", "person", () => Status(all()));
        }

        static void ListBots(Page page)
        {
            page.Clear();
            counted = Bots.Version;
            var l = Bots.List;
            page.Status(() => Bots.State);
            picked.RemoveWhere(x => !l.Any(b => b.Id == x));
            if (l.Length == 0)
            {
                page.Header("No bots yet. Add some on the page before this one");
                return;
            }

            var sorts = new Dictionary<string, Func<Bots.One, bool>>
            { { "All", b => true }, { "In a world", b => b.InWorld }, { "Signed in", b => b.Active && !b.InWorld },
                {
                    "Off",
                    b => !b.Active
                }
            };
            var now = sorts[kind];
            foreach (var s in sorts)
            {
                var k = s.Key;
                page.Choice(k + " (" + l.Count(s.Value) + ")", kind == k, () =>
                {
                    kind = k;
                    Menu.Show(ManagePage);
                });
            }

            page.Switch("Pick several", "Tick bots, then choose what they do", () => many, v =>
            {
                many = v;
                picked.Clear();
                Menu.Show(ManagePage);
            });
            if (many)
            {
                Func<string[]> them = () => Ids(b => picked.Contains(b.Id));
                page.Header(picked.Count == 0 ? "None picked" : Many(picked.Count) + " picked").Word(
                    l.Where(now).All(b => picked.Contains(b.Id)) ? "Pick none" : "Pick all", () =>
                {
                    Page.Disarm();
                    var shown = Ids(now);
                    if (shown.All(picked.Contains))
                        picked.ExceptWith(shown);
                    else
                        picked.UnionWith(shown);
                    Menu.Show(ManagePage);
                });
                if (picked.Count > 0)
                    page.Word("Start", () => Tell(them(), "startMany"))
                        .Word("Stop", () => Tell(them(), "stopMany"))
                        .Word("Join me", () => Join(them()))
                        .Word("Come here", () => Come(them()))
                        .Word("My avatar", () => Mine(them()))
                        .Word("Leave world", () => Tell(them(), "leave"))
                        .Sure("Remove", () => Bots.Remove(them()));
            }

            var some = l.Where(now).ToArray();
            page.Header(some.Length == 0 ? "None of them" : many ? "Tick the ones you want" : "Press one for more");
            foreach (var b in some.Take(100))
            {
                var id = b.Id;
                page.Face(b.Name, b.About, () => "", b.InWorld ? "Known" : b.Active ? "New" : "Visitor", () =>
                {
                    if (many)
                    {
                        if (!picked.Remove(id))
                            picked.Add(id);
                        Page.Disarm();
                        Menu.Show(ManagePage);
                    }
                    else
                    {
                        bot = id;
                        Menu.Show(OnePage);
                    }
                }, many ? () => picked.Contains(id) : (Func<bool>)null);
            }

            if (some.Length > 100)
                page.Header((some.Length - 100) + " more");
        }

        static void AboutBot(Page page)
        {
            page.Clear();
            counted = Bots.Version;
            var b = Array.Find(Bots.List, x => x.Id == bot);
            if (b == null)
            {
                page.Header("This bot is gone");
                return;
            }

            var id = b.Id;
            var it = new[] { id };
            page.Self(b.Name, b.About, () => "", null);
            if (b.Active)
                page.Button("Stop", "", "stop", () => Tell(it, "stopMany"));
            else
                page.Button("Start", "", "play", () => Tell(it, "startMany"));
            page.Button("Join me", "", "here", () => Join(it));
            page.Button("Copy ID", "", "copy", () => Copy(id, "user ID"));
            page.Danger("Remove", "", "trash", () =>
            {
                Bots.Remove(id);
                Menu.Show(ManagePage);
            });
            if (b.InWorld)
                page.Header("In the world")
                    .Button("Come here", "To where you stand", "pin", () => Come(it))
                    .Button("Respawn", "Back to where the world starts", "again", () => Tell(it, "respawn"))
                    .Button("Say copied text", "Over its head", "say", () => Speak(it))
                    .Button("Leave the world", "It stays signed in", "door", () => Tell(it, "leave"));
            page.Header("How it looks")
                .Button("Wear my avatar", "Only works with public ones", "shirt", () => Mine(it))
                .Button("Random avatar", "Any from your server", "again", () => Tell(it, "randomAvatars"))
                .Button("Set copied status", "The line under its name", "person", () => Status(it));
        }
    }
}
