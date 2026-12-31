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
        static void With(Action<Person> a)
        {
            var n = Menu.SelectedName();
            var p = n == null ? null : NebulaLoader.People.ByName(n);
            if (p == null)
                Toast.Say("They aren't in this instance");
            else
                a(p);
        }

        static void ToThem(Person p)
        {
            var me = NebulaLoader.People.Local;
            if (me != null && p.Here)
                me.TeleportTo(p.At, me.GetRotation());
        }

        static void BotsTo(Person p)
        {
            around = p.Me ? "" : p.UserId ?? p.Id.ToString();
            Bots.Send("pattern", "style", shape, "target", around, "radius", radius, "rpm", turns, "face", "in");
        }

        static void BotsWear(Person p)
        {
            if (p.Avatar == "")
                Toast.Say("Their avatar hasn't loaded yet");
            else
                Bots.Send("switchAvatar", "avatarId", p.Avatar);
        }

        static void ListPeople(Page page)
        {
            page.Clear();
            var l = NebulaLoader.People.All.Where(p => p.Here)
                .OrderBy(p => !p.Me)
                .ThenBy(NebulaLoader.People.Distance)
                .Take(80)
                .ToList();
            HashSet<string> bots;
            lock (Bots.Mine)
                bots = new HashSet<string>(Bots.Mine);
            page.Header(l.Count == 0 ? "Nobody here yet" : l.Count == 1 ? "1 person here" : l.Count + " people here");
            foreach (var p in l)
            {
                int id = p.Id;
                var q = p;
                bool bot = p.UserId != null && bots.Contains(p.UserId);
                page.Face(
                    p.Name,
                    p.Rank + (
                        p.Me ? ", you" : ", " + Mathf.RoundToInt(NebulaLoader.People.Distance(p)) + " m away")
                        + (bot ? ", your bot" : ""),
                    () => Icon(q), p.Rank, () =>
                {
                    about = id;
                    Menu.Show(PersonPage);
                });
            }
        }

        static void About(Page page)
        {
            page.Clear();
            var p = NebulaLoader.People.All.Find(x => x.Id == about && x.Here);
            if (p == null)
            {
                page.Header("They left");
                return;
            }

            page.Self(
                p.Name,
                p.Rank + (p.Mobile ? ", on Quest" : p.Vr ? ", in VR" : ", on desktop")
                + (p.Master ? ", instance master" : ""),
                () => Icon(p), null, p.Rank);
            page.Header("Information");
            page.Word("Copy avatar ID", () => Copy(p.Avatar, "avatar ID"));
            page.Word("Copy user ID", () => Copy(p.UserId, "user ID"));
            page.Word("Copy name", () => Copy(p.Name, "name"));
            {
                Card k;
                Rpc.Cards.TryGetValue(p.Id, out k);
                page.Facts(
                    "Name", p.Name, "Status", p.Status, "Trust rank", p.Rank, "Actor ID", p.Id.ToString(), "User ID",
                    p.UserId ?? "", "Role", k == null || k.Role == "user" ? "" : k.Role, "Nebula",
                    k == null || k.Version == "" ? "No" : "Version " + k.Version, "World",
                    NebulaLoader.People.WorldName());
            }

            page.Header("Actions");
            if (!p.Me)
                page.Button("Go to them", "Teleports you to them", "here", () => ToThem(p));
            page.Button("Keep avatar", "Adds it to your list", "star", () =>
            {
                if (Text.AvatarId(p.Avatar) == null)
                {
                    Toast.Say("Their avatar hasn't loaded yet");
                    return;
                }

                var a = p.Game.prop_ApiAvatar_0;
                Settings.KeepAvatar(p.Avatar, a == null ? "" : a.name);
                Toast.Say("Avatar kept");
            });
            if (!p.Me && !p.Friend && p.UserId != null)
                page.Button("Add friend", "Sends a friend request", "heart", () => Social.Befriend(p.UserId, p.Name));
            Card card;
            if (!p.Me && Rpc.Cards.TryGetValue(p.Id, out card) && card.Version != "")
                page.Button("Poke", "Only they see it", "wave", () =>
                {
                    Rpc.Send("poke", null, p.Id);
                    Toast.Say("You poked " + p.Name);
                });
            if (Rpc.Staff && !p.Me)
                StaffOn(page, p);
            if (Bots.Allowed)
                page.Header("Bots");
            if (Bots.Allowed)
                page.Button(
                    p.Me ? "Bots around me" : "Bots around them", "Your bots circle this person", "bot", () => BotsTo(p));
            if (Bots.Allowed)
                page.Button(
                    p.Me ? "Bots wear mine" : "Bots wear theirs", "Your bots change into this avatar, if it's public",
                    "shirt", () => BotsWear(p));
            if (Bots.Allowed)
                page.Button(
                    p.Me ? "Bots mimic me" : "Bots mimic them", "Choose what they copy: moves, voice, emojis", "copy",
                    () =>
                {
                    Whom(p);
                    Menu.Jump(MimicPage);
                });
            if (!p.Me)
            {
                page.Header("Protection");
                page.Switch(
                    "Show it all", "Never hide parts of this person's avatar", () => Guards.Allowed(p.UserId),
                    v => Guards.Allow(p, v));
            }
        }
    }
}
