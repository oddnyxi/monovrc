// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;

namespace NebulaLoader
{
    static class Settings
    {
        internal static MelonPreferences_Entry<bool> HearEveryone;
        internal static MelonPreferences_Entry<bool> Toasts;
        internal static MelonPreferences_Entry<bool> PlayerList;
        internal static MelonPreferences_Entry<bool> Names;
        internal static MelonPreferences_Entry<bool> GuardEvents;
        internal static MelonPreferences_Entry<bool> GuardUdon;
        internal static MelonPreferences_Entry<bool> GuardAvatars;
        internal static MelonPreferences_Entry<bool> NoClip;
        internal static MelonPreferences_Entry<bool> SideLists;
        internal static MelonPreferences_Entry<bool> PlateStats;
        internal static MelonPreferences_Entry<bool> PlateRanks;
        internal static MelonPreferences_Entry<bool> PlateFaces;
        internal static MelonPreferences_Entry<bool> Plates;
        internal static MelonPreferences_Entry<bool> Chat;
        internal static MelonPreferences_Entry<bool> AskAccount;
        internal static MelonPreferences_Entry<bool> Invisible;
        internal static MelonPreferences_Entry<string> PlateLine;
        internal static MelonPreferences_Entry<float> FlySpeed;
        internal static MelonPreferences_Entry<float> Fov;
        internal static MelonPreferences_Entry<int> Frames;
        static bool dirty;
        static DateTime since;

        internal static void Load()
        {
            var c = MelonPreferences.CreateCategory("NebulaLoader", "Nebula Loader");
            HearEveryone = c.CreateEntry("HearEveryone", true);
            Toasts = c.CreateEntry("JoinNotices", true);
            PlayerList = c.CreateEntry("PlayerList", false);
            Names = c.CreateEntry("NamesThroughWalls", false);
            GuardEvents = c.CreateEntry("LimitEvents", true);
            GuardUdon = c.CreateEntry("LimitWorldEvents", true);
            GuardAvatars = c.CreateEntry("LimitAvatars", true);
            NoClip = c.CreateEntry("FlyThroughWalls", true);
            SideLists = c.CreateEntry("SideLists", true);
            PlateStats = c.CreateEntry("NameplateStats", true);
            PlateRanks = c.CreateEntry("NameplateRankColors", true);
            PlateFaces = c.CreateEntry("NameplatePictures", true);
            Plates = c.CreateEntry("NebulaNameplates", true);
            PlateLine = c.CreateEntry("NameplateLine", "");
            Chat = c.CreateEntry("Chat", true);
            AskAccount = c.CreateEntry("AskWhichAccount", true);
            Invisible = c.CreateEntry("SignInInvisible", false);
            FlySpeed = c.CreateEntry("FlySpeed", 5f);
            Fov = c.CreateEntry("FieldOfView", 60f);
            Frames = c.CreateEntry("FrameLimit", 0);
        }

        internal static void Set<T>(MelonPreferences_Entry<T> e, T v)
        {
            if (EqualityComparer<T>.Default.Equals(e.Value, v))
                return;
            e.Value = v;
            dirty = true;
            since = DateTime.UtcNow;
        }

        internal static void Tick()
        {
            if (dirty && (DateTime.UtcNow - since).TotalSeconds > 2)
                Flush();
        }

        internal static void Flush()
        {
            if (!dirty)
                return;
            dirty = false;
            try
            {
                MelonPreferences.Save();
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Settings not saved: " + e.Message);
            }
        }

        static string AvatarFile
        {
            get
            {
                return Path.Combine(MelonUtils.UserDataDirectory, "NebulaAvatars.txt");
            }
        }

        internal static List<KeyValuePair<string, string>> Avatars()
        {
            try
            {
                if (!File.Exists(AvatarFile))
                    return new List<KeyValuePair<string, string>>();
                return File.ReadAllLines(AvatarFile)
                    .Select(l => l.Trim())
                    .Where(l => Text.AvatarId(l) != null)
                    .Select(l =>
                {
                    var id = Text.AvatarId(l);
                    var n = l.Replace(id, "").Trim();
                    return new KeyValuePair<string, string>(id, n == "" ? id.Substring(5, 8) : n);
                }).Take(60).ToList();
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Saved avatars can't be read: " + e.Message);
                return new List<KeyValuePair<string, string>>();
            }
        }

        internal static void KeepAvatar(string id, string name)
        {
            var l = Avatars();
            l.RemoveAll(x => x.Key == id);
            l.Insert(0, new KeyValuePair<string, string>(id, Text.OneLine(name)));
            Write(l);
        }

        internal static void DropAvatar(string id)
        {
            var l = Avatars();
            l.RemoveAll(x => x.Key == id);
            Write(l);
        }

        static void Write(List<KeyValuePair<string, string>> l)
        {
            File.WriteAllLines(AvatarFile, l.Select(x => x.Key + " " + x.Value).ToArray());
        }
    }

    public static class Text
    {
        const string Hex = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";

        public static string AvatarId(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match(s ?? "", "avtr_" + Hex);
            return m.Success ? m.Value : null;
        }

        public static string Room(string s)
        {
            s = Uri.UnescapeDataString((s ?? "").Trim());
            var m = System.Text.RegularExpressions.Regex.Match(
                s,
                "(wrld_" + Hex
                + ")(?::|&instanceId=|.*?[?&]instanceId=)([A-Za-z0-9]+(?:~[A-Za-z]+(?:\\([A-Za-z0-9_-]*\\))?)*)");
            return m.Success ? m.Groups[1].Value + ":" + m.Groups[2].Value : null;
        }

        public static string Access(string room)
        {
            room = room ?? "";
            return room.Contains("~private(")
                ? room.Contains("~canRequestInvite")
                ? "invite+"
                : "invite only"
                : room.Contains("~hidden(")
                ? "friends of guests"
                : room.Contains("~friends(")
                ? "friends only"
                : "public";
        }

        public static string OneLine(string s, int max = 40)
        {
            var b = new System.Text.StringBuilder();
            foreach (var c in s ?? "")
                b.Append(char.IsControl(c) ? ' ' : c == '<' ? '\u2039' : c == '>' ? '\u203a' : c);
            var r = b.ToString().Trim();
            return r.Length > max ? r.Substring(0, max - 1) + "\u2026" : r;
        }
    }

    public sealed class Meter
    {
        readonly Dictionary<long, int[]> seen = new Dictionary<long, int[]>();
        int second = -1;

        public bool Ok(long key, int limit, int nowMs)
        {
            int s = nowMs / 1000;
            if (s != second)
            {
                second = s;
                seen.Clear();
            }

            int[] n;
            if (!seen.TryGetValue(key, out n))
                seen[key] = n = new int[1];
            return ++n[0] <= limit;
        }
    }
}
