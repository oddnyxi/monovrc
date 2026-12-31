// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase;

namespace MonoVRC
{
    sealed class Person
    {
        internal VRCPlayerApi Api;
        internal GamePlayer Game;
        internal int Id;
        internal string Name;
        internal bool Me;
        internal string UserId;
        internal string Rank = "";
        internal string Avatar = "";
        internal string Release = "";
        internal string Icon = "";
        internal string Status = "";
        internal bool Vr, Mobile, Master, Friend;
        internal bool Renamed;
        internal int Fps, Ping;

        internal bool Here
        {
            get
            {
                return Api != null && Game != null;
            }
        }

        internal Vector3 At
        {
            get
            {
                return Game.transform.position;
            }
        }
    }

    static class People
    {
        internal static readonly List<Person> All = new List<Person>();
        internal static Person Me;
        static float next;
        static string room = "";

        internal static VRCPlayerApi Local
        {
            get
            {
                try
                {
                    return Networking.LocalPlayer;
                }
                catch
                {
                    return null;
                }
            }
        }

        internal static void Tick()
        {
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + .5f;
            var now = new List<Person>();
            var list = VRCPlayerApi.AllPlayers;
            int n = list == null ? 0 : list.Count;
            for (int i = 0; i < n; i++)
            {
                try
                {
                    var api = list[i];
                    if (api == null || !api.IsValid())
                        continue;
                    int id = api.playerId;
                    var p = All.Find(x => x.Id == id && x.Game != null);
                    if (p == null)
                    {
                        var g = api.gameObject;
                        if (g == null)
                            continue;
                        p = new Person
                        {
                            Api = api,
                            Game = g.GetComponent<GamePlayer>(),
                            Id = id,
                            Name = Text.OneLine(api.displayName),
                            Me = api.isLocal
                        };
                        if (p.Game == null)
                            continue;
                    }

                    if (p.UserId == null)
                    {
                        var u = p.Game.prop_APIUser_0;
                        if (u != null && !string.IsNullOrEmpty(u.id))
                        {
                            p.UserId = u.id;
                            p.Rank = RankOf(u);
                            p.Mobile = u.IsOnMobile;
                            p.Friend = !p.Me && APIUser.IsFriendsWith(u.id);
                        }
                    }

                    {
                        var u = p.Game.prop_APIUser_0;
                        if (u != null)
                        {
                            p.Icon = u.userIcon ?? "";
                            p.Status = Text.OneLine(u.statusDescription ?? "", 40);
                        }

                        Card card;
                        if (Rpc.Cards.TryGetValue(id, out card) && card.Name != "" && card.Name != p.Name)
                        {
                            Journal.Add("Name", p.Name + " is now called " + card.Name);
                            p.Name = card.Name;
                            p.Renamed = true;
                        }

                        if (p.Renamed && u != null && u.displayName != p.Name)
                            u.displayName = p.Name;
                    }

                    p.Vr = api.IsUserInVR();
                    p.Master = api.isMaster;
                    var a = p.Game.prop_ApiAvatar_0;
                    var wears = a == null ? "" : a.id ?? "";
                    p.Release = a == null ? "" : a.releaseStatus ?? "";
                    if (wears != p.Avatar)
                    {
                        p.Avatar = wears;
                        if (wears != "")
                            Journal.Add(
                                "Avatar",
                                p.Name + Paint.Wears + Text.OneLine(a.name) + (
                                    string.IsNullOrEmpty(a.releaseStatus) ? "" : " (" + a.releaseStatus + ")"));
                    }

                    var net = p.Game._playerNet;
                    if (net != null)
                    {
                        int ms = net.prop_Byte_0;
                        p.Fps = ms > 0 ? 1000 / ms : 0;
                        p.Ping = net.field_Private_Int16_0;
                    }

                    now.Add(p);
                }
                catch (Exception)
                {
                }
            }

            var old = All.ToArray();
            All.Clear();
            All.AddRange(now);
            Me = now.Find(x => x.Me);
            bool moved = Room() != room;
            if (moved)
            {
                room = Room();
                if (room != "")
                    Journal.Add("World", WorldName());
            }

            foreach (var p in now)
                if (Array.IndexOf(old, p) < 0)
                    Tell(p, true, moved);
            foreach (var p in old)
                if (!now.Contains(p))
                    Tell(p, false, moved || Me == null);
        }

        static float quietUntil;

        static void Tell(Person p, bool came, bool moved)
        {
            if (moved || p.Me)
                quietUntil = Time.unscaledTime + 5;
            if (!p.Me)
                Journal.Add(came ? "Join" : "Leave", p.Name);
            if (!p.Me && Settings.Toasts.Value && (p.Friend || !Settings.HudFriends.Value) && Time.unscaledTime > quietUntil)
            {
                if (Notes.On)
                    Notes.Show(
                        came ? "join" : "leave", p.Name, came ? p.Friend ? "Your friend joined" : "Joined" : "Left",
                        p.Icon, p.Rank == "" ? "Visitor" : p.Rank, 5);
                Toast.Person(Text.OneLine(p.Name, 40), came);
            }
        }

        static string RankOf(APIUser u)
        {
            return u.hasVeteranTrustLevel
                ? "Trusted"
                : u.hasTrustedTrustLevel
                ? "Known"
                : u.hasKnownTrustLevel
                ? "User"
                : u.hasBasicTrustLevel
                ? "New user"
                : "Visitor";
        }

        internal static Person ByName(string name)
        {
            name = Text.OneLine(name);
            return All.Find(x => x.Name == name);
        }

        internal static float Distance(Person p)
        {
            return Me == null || !Me.Here || !p.Here ? 0 : Vector3.Distance(Me.At, p.At);
        }

        internal static string WorldName()
        {
            try
            {
                var w = GameRoom.field_Internal_Static_ApiWorld_0;
                return w == null || string.IsNullOrEmpty(w.name) ? "Loading" : Text.OneLine(w.name, 34);
            }
            catch
            {
                return "Loading";
            }
        }

        internal static int Capacity()
        {
            try
            {
                var w = GameRoom.field_Internal_Static_ApiWorld_0;
                return w == null ? 0 : w.capacity;
            }
            catch
            {
                return 0;
            }
        }

        internal static string Room()
        {
            try
            {
                var i = GameRoom.field_Internal_Static_ApiWorldInstance_0;
                if (i == null)
                    return "";
                var id = i.id;
                return !string.IsNullOrEmpty(id) && id.Contains(":")
                    ? id
                    : string.IsNullOrEmpty(i.worldId) || string.IsNullOrEmpty(i.instanceId)
                    ? ""
                    : i.worldId + ":" + i.instanceId;
            }
            catch
            {
                return "";
            }
        }
    }
}
