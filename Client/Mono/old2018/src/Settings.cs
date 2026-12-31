// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using MelonLoader;

namespace Mono2018
{
    static class Settings
    {
        internal static MelonPreferences_Entry<float> FlySpeed, Fov;
        internal static MelonPreferences_Entry<bool> Walls, JoinNotes, FriendsOnly, Clock24, Moving, Strip, AirJump, Tags, Notes, Sounds, OwnLoading;
        internal static MelonPreferences_Entry<string> Theme, Avatars;
        internal static MelonPreferences_Entry<int> Frames;

        internal static void Load()
        {
            var c = MelonPreferences.CreateCategory("MONO2018");
            FlySpeed = c.CreateEntry("FlySpeed", 5f);
            Fov = c.CreateEntry("FieldOfView", 60f);
            Walls = c.CreateEntry("FlyThroughWalls", true);
            AirJump = c.CreateEntry("JumpInTheAir", false);
            JoinNotes = c.CreateEntry("JoinNotices", true);
            FriendsOnly = c.CreateEntry("JoinNoticesFriendsOnly", false);
            Clock24 = c.CreateEntry("Clock24Hours", true);
            Moving = c.CreateEntry("MenuAnimations", true);
            Strip = c.CreateEntry("QuickSwitches", true);
            Tags = c.CreateEntry("NameTags", true);
            Notes = c.CreateEntry("Notices", true);
            Sounds = c.CreateEntry("NoticeSounds", true);
            OwnLoading = c.CreateEntry("LoadingScreen", true);
            Theme = c.CreateEntry("Theme", "MONO");
            Avatars = c.CreateEntry("FavoriteAvatars", "");
            Frames = c.CreateEntry("FrameLimit", 0);
        }

        internal static void Set<T>(MelonPreferences_Entry<T> e, T v)
        {
            e.Value = v;
            dirty = true;
        }

        static bool dirty;

        internal static void Save()
        {
            if (!dirty)
                return;
            dirty = false;
            MelonPreferences.Save();
        }

        internal static List<KeyValuePair<string, string>> Kept()
        {
            return Avatars.Value.Split(new[] { '\n', ';' }, System.StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('|')).Where(x => x.Length == 2)
                .Select(x => new KeyValuePair<string, string>(x[0], x[1])).ToList();
        }

        internal static void Keep(string id, string name)
        {
            var l = Kept().Where(x => x.Key != id).ToList();
            l.Insert(0, new KeyValuePair<string, string>(id, (name ?? "").Replace("|", " ").Replace(";", " ").Replace("\n", " ")));
            Write(l);
        }

        internal static void Drop(string id)
        {
            Write(Kept().Where(x => x.Key != id));
        }

        static void Write(IEnumerable<KeyValuePair<string, string>> l)
        {
            Set(Avatars, string.Join(";", l.Select(x => x.Key + "|" + x.Value).ToArray()));
        }
    }
}
