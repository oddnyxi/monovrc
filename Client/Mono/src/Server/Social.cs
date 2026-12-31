// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader.TinyJSON;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase;

namespace MonoVRC
{
    static class Social
    {
        internal sealed class Friend
        {
            internal string Id, Name, Icon, Rank, Status, State, Where;

            internal bool CanJoin
            {
                get
                {
                    return Text.Room(Where) != null;
                }
            }
        }

        internal sealed class Note
        {
            internal string Id, Kind, From, Name, Room, World, Text;
        }

        internal static List<Friend> Friends = new List<Friend>();
        internal static readonly List<Note> Inbox = new List<Note>();
        static readonly Dictionary<string, string> worlds = new Dictionary<string, string>();
        internal static int Version;
        static float again = -1;
        static string me = "";
        static int unknown;

        internal static void Start()
        {
            Web.Event += Live;
        }

        internal static void Tick()
        {
            var id = Web.SignedIn ? APIUser.CurrentUser.id : "";
            if (id != me)
            {
                me = id;
                Friends.Clear();
                Inbox.Clear();
                Version++;
                if (id != "")
                    Load();
            }

            if (again > 0 && Time.unscaledTime > again)
            {
                again = -1;
                Load();
            }
        }

        internal static void Load()
        {
            if (!Web.SignedIn)
                return;
            Web.Get("/auth/user/friends?offline=false&n=100", (s, v) =>
            {
                if (s != 200)
                    return;
                Friends = Json.Items(v)
                    .Select(Read)
                    .OrderBy(f => !f.CanJoin)
                    .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                Version++;
            });
            Web.Get("/auth/user/notifications?n=60", (s, v) =>
            {
                if (s != 200)
                    return;
                Inbox.Clear();
                foreach (var n in Json.Items(v))
                    Put(n);
                Version++;
            });
        }

        internal static Friend Read(Variant v)
        {
            var tags = new HashSet<string>(
                Json.Items(Json.At(v, "tags")).Select(
                    t => t.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            return new Friend
            {
                Id = Json.Get(v, "id"),
                Name = Text.OneLine(Json.Get(v, "displayName"), 24),
                Icon = Json.Get(v, "userIcon"),
                Status = Text.OneLine(Json.Get(v, "statusDescription"), 34),
                State = Json.Get(v, "status"),
                Where = Json.Get(v, "location"),
                Rank = tags.Contains("system_trust_veteran")
                    ? "Trusted"
                    : tags.Contains("system_trust_trusted")
                    ? "Known"
                    : tags.Contains("system_trust_known")
                    ? "User"
                    : tags.Contains("system_trust_basic")
                    ? "New user"
                    : "Visitor"
            };
        }

        static Note Put(Variant v)
        {
            var d = Json.At(v, "details");
            if (!(d is ProxyObject))
                d = Json.Read(Json.Get(v, "details"));
            var kind = Json.Get(v, "type");
            if (kind != "invite" && kind != "requestInvite" && kind != "friendRequest")
                return null;
            var n = new Note
            {
                Id = Json.Get(v, "id"),
                Kind = kind,
                From = Json.Get(v, "senderUserId"),
                Name = Text.OneLine(Json.Get(v, "senderUsername"), 24),
                Room = Json.Get(d, "worldId"),
                World = Text.OneLine(Json.Get(d, "worldName"), 30),
                Text = Text.OneLine(Json.Get(d, "inviteMessage") + Json.Get(d, "requestMessage"), 60)
            };
            Inbox.RemoveAll(x => x.Id == n.Id);
            Inbox.Insert(0, n);
            return n;
        }

        static void Live(string type, Variant v)
        {
            if (type == "notification")
            {
                var n = Put(v);
                if (n != null)
                {
                    Version++;
                    if (Notes.On && !Busy)
                        Notes.Show(
                            n.Kind == "friendRequest" ? "friend" : n.Kind == "invite" ? "invite" : "ask", n.Name,
                            About(n) + (Keys.Vr ? "" : ". Ctrl+Y says yes"), Face(n.From), "Visitor", 12, n);
                    Toast.Say(Say(n) + (n.Kind == "friendRequest" ? "" : ". It's in your inbox"), "Friends");
                }
            }
            else if (type == "nebula-notice")
                Extras.Announce(Json.Get(v, "by"), Json.Get(v, "text"), true);
            else if (type.StartsWith("friend-") || type == "hide-notification" || type == "clear-notification")
                again = Time.unscaledTime + 1.5f;
        }

        static bool Busy
        {
            get
            {
                var u = APIUser.CurrentUser;
                return u != null && u.status == "busy";
            }
        }

        static string About(Note n)
        {
            return (
                n.Kind == "invite"
                    ? "Invites you to " + (n.World == "" ? "their world" : n.World)
                    : n.Kind == "requestInvite"
                    ? "Wants to join you"
                    : "Wants to be friends") + (n.Text == "" ? "" : ": " + n.Text);
        }

        static string Face(string id)
        {
            var f = Friends.Find(x => x.Id == id);
            if (f != null)
                return f.Icon;
            var p = People.All.Find(x => x.UserId == id);
            return p == null ? "" : p.Icon;
        }

        internal static string Say(Note n)
        {
            return n.Kind == "invite"
                ? n.Name + " invites you to " + (n.World == "" ? "their world" : n.World)
                : n.Kind == "requestInvite"
                ? n.Name + " wants to join you"
                : n.Name + " wants to be friends";
        }

        internal static string Place(Friend f)
        {
            var id = (f.Where ?? "").Split(':')[0];
            if (!f.CanJoin)
                return f.Status != "" ? f.Status : "Somewhere private";
            string n;
            if (worlds.TryGetValue(id, out n))
                return n == "" ? "In a world" : "In " + n;
            worlds[id] = "";
            if (unknown++ < 60)
                Web.Get("/worlds/" + id, (s, v) =>
                {
                    if (s == 200)
                    {
                        worlds[id] = Text.OneLine(Json.Get(v, "name"), 26);
                        Version++;
                    }
                });
            return "In a world";
        }

        internal static void Join(string room)
        {
            room = Text.Room(room);
            if (room == null)
                Toast.Say("That place can't be joined");
            else if (room == People.Room())
                Toast.Say("You're already there");
            else
                Networking.GoToRoom(room);
        }

        internal static void Invite(string id, string name)
        {
            var r = People.Room();
            if (r == "")
                Toast.Say("Load into a world first");
            else
                Web.Do("POST", "/invite/" + id, Json.Object("instanceId", r), "Invited " + name);
        }

        internal static void AskIn(string id, string name)
        {
            Web.Do("POST", "/requestInvite/" + id, "{}", "Asked " + name + " for an invite");
        }

        internal static void Befriend(string id, string name)
        {
            Web.Do("POST", "/user/" + id + "/friendRequest", "{}", "Friend request sent to " + name);
        }

        internal static void Drop(Note n)
        {
            Inbox.Remove(n);
            Version++;
            Web.Send("PUT", "/auth/user/notifications/" + n.Id + "/hide", "{}", null);
        }

        internal static void Accept(Note n)
        {
            if (n.Kind == "friendRequest")
            {
                Web.Do(
                    "PUT", "/auth/user/notifications/" + n.Id + "/accept", "{}",
                    "You and " + n.Name + " are friends now", () =>
                {
                    Inbox.Remove(n);
                    Version++;
                    again = Time.unscaledTime + .5f;
                });
                return;
            }

            if (n.Kind == "requestInvite")
                Invite(n.From, n.Name);
            else
                Join(n.Room);
            if (n.Kind == "invite" || People.Room() != "")
                Drop(n);
        }

        internal static void Staff(string what, string id, string text, Action then = null)
        {
            Web.Do("POST", "/nebula/staff", Json.Object("do", what, "user", id, "text", text), "", then);
        }
    }
}
