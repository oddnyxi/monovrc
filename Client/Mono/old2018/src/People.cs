// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using VRC.Core;

namespace Mono2018
{
    sealed class Person
    {
        internal VRC.Player Game;
        internal string Id, Name;
        internal bool Me, Friend, Greeted;
        internal Color Rank;

        internal bool Here { get { return Game != null && Game.vrcPlayer != null; } }
        internal Vector3 At { get { return Game.transform.position; } }
        internal bool Talking { get { return Here && Game.GMJFFGBCAKJ; } }
        internal APIUser User { get { return Game.EPDMELLBIKI; } }
        internal ApiAvatar Avatar { get { return Here ? Game.vrcPlayer.IODODBCCGFB : null; } }

        internal int Away()
        {
            return People.Me == null || !Here ? 0 : Mathf.RoundToInt(Vector3.Distance(At, People.Me.transform.position));
        }
    }

    static class People
    {
        internal static readonly List<Person> All = new List<Person>();
        internal static readonly List<string> Journal = new List<string>();
        internal static int Version;
        static string room = "";
        static float quiet;

        internal static VRCPlayer Me { get { return VRCPlayer.Instance; } }

        internal static string World
        {
            get { return RoomManagerBase.currentRoom == null || Me == null ? "" : RoomManagerBase.currentRoom.name; }
        }

        internal static string Room
        {
            get
            {
                var i = RoomManagerBase.currentWorldInstance;
                return RoomManagerBase.currentRoom == null || i == null || Me == null ? "" : RoomManagerBase.currentRoom.id + ":" + i.idWithTags;
            }
        }

        internal static void Note(string s)
        {
            Journal.Add(DateTime.Now.ToString("HH:mm") + "  " + s);
            if (Journal.Count > 300)
                Journal.RemoveAt(0);
            Version++;
        }

        internal static void Tick()
        {
            if (Me == null)
            {
                if (All.Count > 0)
                    Version++;
                All.Clear();
                room = "";
                return;
            }

            if (Room != room)
            {
                room = Room;
                All.Clear();
                quiet = Time.unscaledTime + 6;
                if (room != "")
                    Note("World: " + World);
            }

            foreach (var g in VRC.PlayerManager.GetAllPlayers())
            {
                if (g == null || g.vrcPlayer == null || g.EPDMELLBIKI == null || All.Any(x => x.Game == g))
                    continue;
                var u = g.EPDMELLBIKI;
                var p = new Person
                {
                    Game = g, Id = u.id, Name = u.displayName, Me = g.CALFNDDFIBA, Friend = APIUser.IsFriendsWith(u.id), Rank = VRCPlayer.GetColorForSocialRank(u)
                };
                All.Add(p);
                Version++;
                if (!p.Me)
                    Came(p, "joined", Time.unscaledTime > quiet);
            }

            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i].Game == null)
                {
                    Came(All[i], "left", true);
                    All.RemoveAt(i);
                }
        }

        static void Came(Person p, string how, bool say)
        {
            Note(p.Name + " " + how);
            if (say && Settings.JoinNotes.Value && (p.Friend || !Settings.FriendsOnly.Value))
                Notes.Fly(p, how == "joined");
        }

        internal static string RoomIn(string s)
        {
            var m = Regex.Match(s ?? "", @"(wrld_[0-9a-fA-F-]{36})(?::|&instanceId=)([^\s&?#]{1,200})");
            return m.Success ? m.Groups[1].Value + ":" + m.Groups[2].Value : null;
        }

        internal static string AvatarIn(string s)
        {
            var m = Regex.Match(s ?? "", @"avtr_[0-9a-fA-F-]{36}");
            return m.Success ? m.Value : null;
        }

        internal static void Wear(string id, Action<string> said)
        {
            new ApiAvatar { id = id }.Get(c =>
            {
                var a = c.Model as ApiAvatar;
                var page = Resources.FindObjectsOfTypeAll<VRC.UI.PageAvatar>().FirstOrDefault(x => x.avatar != null);
                if (a == null || page == null)
                {
                    said("That avatar can't be opened");
                    return;
                }

                page.avatar.apiAvatar = a;
                page.ChangeToSelectedAvatar();
                Note("Avatar: " + a.name);
                said("Changing to " + a.name);
            }, c => said("Your server doesn't have that avatar"), null, false);
        }
    }
}
