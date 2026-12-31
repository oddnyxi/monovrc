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
        static void ListFriends(Page page)
        {
            page.Clear();
            seen = Social.Version;
            var l = Social.Friends;
            page.Header(
                l.Count == 0
                    ? "None of your friends are playing"
                    : l.Count == 1
                    ? "1 friend playing"
                    : l.Count + " friends playing");
            foreach (var f in l.Take(80))
            {
                var id = f.Id;
                var icon = f.Icon;
                page.Face(f.Name, Social.Place(f), () => icon, f.Rank, () =>
                {
                    friend = id;
                    Menu.Show(FriendPage);
                });
            }
        }

        static void AboutFriend(Page page)
        {
            page.Clear();
            seen = Social.Version;
            var f = Social.Friends.Find(x => x.Id == friend);
            if (f == null)
            {
                page.Header("They went offline");
                return;
            }

            page.Self(f.Name, Social.Place(f), () => f.Icon, null, f.Rank);
            page.Header("Together");
            if (f.CanJoin)
                page.Button("Join them", "Goes to their world", "door", () => Social.Join(f.Where));
            else
                page.Button("Ask to join", "They get a request", "door", () => Social.AskIn(f.Id, f.Name));
            page.Button("Invite here", "They get an invite to this world", "mail", () => Social.Invite(f.Id, f.Name));
        }

        static void ListInbox(Page page)
        {
            page.Clear();
            seen = Social.Version;
            var l = Social.Inbox;
            page.Header(
                l.Count == 0
                    ? "Invites and friend requests appear here"
                    : l.Count == 1
                    ? "1 message"
                    : l.Count + " messages");
            foreach (var n in l.Take(40))
            {
                var id = n.Id;
                var f = Social.Friends.Find(x => x.Id == n.From);
                page.Face(
                    n.Name,
                    n.Kind == "invite"
                        ? "Invites you to " + (n.World == "" ? "a world" : n.World)
                        : n.Kind == "requestInvite"
                        ? "Wants to join you"
                        : "Wants to be friends",
                    () => f == null ? "" : f.Icon, f == null ? "Visitor" : f.Rank, () =>
                {
                    note = id;
                    Menu.Show(NotePage);
                });
            }
        }

        static void AboutNote(Page page)
        {
            page.Clear();
            var n = Social.Inbox.Find(x => x.Id == note);
            if (n == null)
            {
                page.Header("That's taken care of");
                return;
            }

            page.Header(Social.Say(n));
            if (n.Text != "")
                page.Status(() => n.Text);
            page.Button(
                n.Kind == "invite" ? "Join" : n.Kind == "requestInvite" ? "Invite them" : "Accept",
                n.Kind == "invite"
                    ? "Goes to " + (n.World == "" ? "their world" : n.World)
                    : n.Kind == "requestInvite"
                    ? "Sends an invite to this world"
                    : "You'll see each other online",
                n.Kind == "friendRequest" ? "heart" : "door", () =>
            {
                Social.Accept(n);
                Menu.Show(Inbox);
            });
            page.Button("Not now", "Takes this off the list", "close", () =>
            {
                Social.Drop(n);
                Menu.Show(Inbox);
            });
        }
    }
}
