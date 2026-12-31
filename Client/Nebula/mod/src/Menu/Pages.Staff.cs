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
        static List<string[]> banned = new List<string[]>();
        static float askedBans = -99;

        static void ListStaff(Page page)
        {
            page.Clear();
            if (!Rpc.Staff)
            {
                page.Header("This page is for staff");
                return;
            }

            page.Header("Say copied text");
            page.Button("In this world", "Everyone here who runs Nebula", "bell", () =>
            {
                var t = Text.OneLine(Clip, 200);
                if (t == "")
                    Toast.Say("Copy some text first");
                else
                    Rpc.Command("notice", 0, t);
            });
            if (Rpc.Known == "admin")
                page.Danger("On the whole server", "Everyone, in every world", "globe", () =>
                {
                    var t = Text.OneLine(Clip, 200);
                    if (t == "")
                        Toast.Say("Copy some text first");
                    else
                        Social.Staff("announce", "", t);
                });
            page.Header("People here");
            foreach (var p in NebulaLoader.People.All.Where(x => x.Here && !x.Me).Take(40))
            {
                int id = p.Id;
                var q = p;
                page.Face(
                    p.Name, p.Rank + (Rpc.Cards.ContainsKey(id) && Rpc.Cards[id].Version != "" ? ", with Nebula" : ""),
                    () => Icon(q), p.Rank, () =>
                {
                    about = id;
                    Menu.Show(PersonPage);
                });
            }

            page.Header(banned.Count == 0 ? "Nobody is banned" : "Banned");
            foreach (var b in banned.Take(40))
            {
                var x = b;
                page.Danger(
                    "Unban " + x[1], x[2] == "" ? "No reason given" : x[2], "again",
                    () => Social.Staff("unban", x[0], "", () =>
                {
                    askedBans = -99;
                    Menu.Show(StaffPage);
                }));
            }

            if (Time.unscaledTime > askedBans + 20)
            {
                askedBans = Time.unscaledTime;
                Web.Get("/nebula/bans", (s, v) =>
                {
                    if (s != 200)
                        return;
                    banned = Json.Items(v)
                        .Select(
                            b => new[] {
                                Json.Get(b, "id"), Text.OneLine(Json.Get(b, "displayName"), 24),
                                Text.OneLine(Json.Get(b, "reason"), 40)
                            })
                        .ToList();
                    if (Menu.Now == StaffPage)
                        Menu.Show(StaffPage);
                });
            }
        }

        static string Icon(Person p)
        {
            Card c;
            return Rpc.Cards.TryGetValue(p.Id, out c) && c.Icon != null ? c.Icon : p.Icon;
        }

        static void StaffOn(Page page, Person p)
        {
            int id = p.Id;
            page.Header("Staff");
            page.Button("Freeze", "", "pause", () => Rpc.Command("freeze", id));
            page.Button("Let go", "", "play", () => Rpc.Command("thaw", id));
            page.Button("Bring here", "", "here", () => Rpc.Command("bring", id));
            page.Button("To spawn", "", "again", () => Rpc.Command("respawn", id));
            page.Button("Mute", "Nobody here hears them any more", "mute", () => Rpc.Command("mute", id));
            page.Button("Unmute", "They can be heard again", "sound", () => Rpc.Command("unmute", id));
            page.Button("Warn", "With the text you copied, if any", "bell", () => Rpc.Command("warn", id, Reason()));
            page.Danger(
                "Kick", "Out of this world. They can come back", "door", () => Rpc.Command("kick", id, Reason()));
            page.Danger(
                "Ban", "Off the whole server, until you lift it", "stop",
                () => Social.Staff("ban", p.UserId, Reason(), () => askedBans = -99));
        }

        static string Reason()
        {
            var t = Text.OneLine(Clip, 200);
            return t.Contains("://") || System.Text.RegularExpressions.Regex.IsMatch(t, "^(usr|avtr|wrld|nbk)_")
                ? ""
                : t;
        }

        static string Me()
        {
            var u = APIUser.CurrentUser;
            if (u == null || string.IsNullOrEmpty(u.displayName))
            {
                Toast.Say("Sign in first");
                return null;
            }

            return u.displayName;
        }
    }
}
