// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;

namespace MonoVRC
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
        internal static MelonPreferences_Entry<bool> GuardVoice;
        internal static MelonPreferences_Entry<bool> GuardLoud;
        internal static MelonPreferences_Entry<float> LoudAt;
        internal static MelonPreferences_Entry<bool> GuardMoves;
        internal static MelonPreferences_Entry<bool> GuardCalls;
        internal static MelonPreferences_Entry<bool> GuardMyBots;
        internal static MelonPreferences_Entry<float> Strict;
        internal static MelonPreferences_Entry<int> VoiceLayout;
        internal static MelonPreferences_Entry<bool> NoClip;
        internal static MelonPreferences_Entry<bool> SideLists;
        internal static MelonPreferences_Entry<bool> Animate;
        internal static MelonPreferences_Entry<bool> OwnConsole;
        internal static MelonPreferences_Entry<bool> PlateStats;
        internal static MelonPreferences_Entry<bool> PlateRanks;
        internal static MelonPreferences_Entry<bool> PlateVoice;
        internal static MelonPreferences_Entry<bool> PlatePlatform;
        internal static MelonPreferences_Entry<bool> PlateNumber;
        internal static MelonPreferences_Entry<bool> PlateAvatar;
        internal static MelonPreferences_Entry<bool> PlateLag;
        internal static MelonPreferences_Entry<float> PlateSize;
        internal static MelonPreferences_Entry<bool> Plates;
        internal static MelonPreferences_Entry<bool> Chat;
        internal static MelonPreferences_Entry<bool> AskAccount;
        internal static MelonPreferences_Entry<bool> Invisible;
        internal static MelonPreferences_Entry<string> PlateLine;
        internal static MelonPreferences_Entry<float> FlySpeed;
        internal static MelonPreferences_Entry<float> Fov;
        internal static MelonPreferences_Entry<int> Frames;
        internal static MelonPreferences_Entry<bool> BigLook;
        internal static MelonPreferences_Entry<bool> LoadingMusic;
        internal static MelonPreferences_Entry<float> LoadingLoud;
        internal static MelonPreferences_Entry<bool> DanceSong, DanceBeat;
        internal static MelonPreferences_Entry<float> DanceWait;
        internal static MelonPreferences_Entry<string> LoadingSong;
        internal static MelonPreferences_Entry<float> ConsoleSolid;
        internal static MelonPreferences_Entry<string> MainColor;
        internal static MelonPreferences_Entry<string> SecondColor;
        internal static MelonPreferences_Entry<bool> HudTop;
        internal static MelonPreferences_Entry<bool> HudFriends;
        internal static MelonPreferences_Entry<string> HudSound;
        internal static MelonPreferences_Entry<float> HudLoud;
        internal static MelonPreferences_Entry<float> HudSize;
        internal static MelonPreferences_Entry<float> HudStay;
        static bool dirty;
        static DateTime since;

        internal static void Load()
        {
            var c = MelonPreferences.CreateCategory("NebulaLoader", "MONO");
            HearEveryone = c.CreateEntry("HearEveryone", true);
            Toasts = c.CreateEntry("JoinNotices", true);
            PlayerList = c.CreateEntry("PlayerList", false);
            Names = c.CreateEntry("NamesThroughWalls", false);
            GuardEvents = c.CreateEntry("LimitEvents", true);
            GuardUdon = c.CreateEntry("LimitWorldEvents", true);
            GuardAvatars = c.CreateEntry("LimitAvatars", true);
            GuardVoice = c.CreateEntry("CheckVoicePackets", true);
            GuardLoud = c.CreateEntry("QuietLoudVoices", true);
            LoudAt = c.CreateEntry("LoudVoiceFrom", .45f);
            GuardMoves = c.CreateEntry("CheckMovementPackets", true);
            GuardCalls = c.CreateEntry("LimitEmojisAndPortals", true);
            GuardMyBots = c.CreateEntry("LetMyBotsPass", true);
            Strict = c.CreateEntry("EventLimitScale", 1f);
            VoiceLayout = c.CreateEntry("VoiceLayoutSeen", 0);
            NoClip = c.CreateEntry("FlyThroughWalls", true);
            SideLists = c.CreateEntry("SideLists", true);
            Animate = c.CreateEntry("MenuAnimations", true);
            OwnConsole = c.CreateEntry("OwnConsole", true);
            PlateStats = c.CreateEntry("NameplateStats", true);
            Plates = c.CreateEntry("HornedNameplates", true);
            PlateRanks = c.CreateEntry("HornedNameplateRanks", true);
            PlateVoice = c.CreateEntry("NameplateVoice", true);
            PlatePlatform = c.CreateEntry("NameplatePlatform", true);
            PlateNumber = c.CreateEntry("NameplateNumber", false);
            PlateAvatar = c.CreateEntry("NameplateAvatar", true);
            PlateLag = c.CreateEntry("NameplateLag", true);
            PlateSize = c.CreateEntry("NameplateSize", 1.4f);
            PlateLine = c.CreateEntry("NameplateLine", "");
            Chat = c.CreateEntry("Chat", true);
            AskAccount = c.CreateEntry("AskWhichAccount", true);
            Invisible = c.CreateEntry("SignInInvisible", false);
            FlySpeed = c.CreateEntry("FlySpeed", 5f);
            Fov = c.CreateEntry("FieldOfView", 60f);
            Frames = c.CreateEntry("FrameLimit", 0);
            BigLook = c.CreateEntry("BigMenuLook", true);
            LoadingMusic = c.CreateEntry("LoadingMusic", true);
            LoadingLoud = c.CreateEntry("LoadingMusicVolume", .6f);
            DanceSong = c.CreateEntry("AnimationSongs", true);
            DanceBeat = c.CreateEntry("AnimationsOnTheBeat", true);
            DanceWait = c.CreateEntry("AnimationsWaitForSound", .25f);
            LoadingSong = c.CreateEntry("LoadingSong", "");
            ConsoleSolid = c.CreateEntry("ConsoleOpacity", 1f);
            MainColor = c.CreateEntry("MainColor", Palette.UsualMain);
            SecondColor = c.CreateEntry("SecondaryColor", Palette.UsualSecond);
            HudTop = c.CreateEntry("NotificationsOnTop", true);
            HudFriends = c.CreateEntry("JoinNoticesFriendsOnly", false);
            HudSound = c.CreateEntry("NotificationSound", "moonlight");
            HudLoud = c.CreateEntry("NotificationVolume", .7f);
            HudSize = c.CreateEntry("NotificationSize", 1f);
            HudStay = c.CreateEntry("NotificationSeconds", 4f);
            Backgrounds.Load(c);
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

        static List<KeyValuePair<string, string>> kept;
        static DateTime keptAt;

        internal static List<KeyValuePair<string, string>> Avatars()
        {
            try
            {
                if (!File.Exists(AvatarFile))
                    return new List<KeyValuePair<string, string>>();
                var at = File.GetLastWriteTimeUtc(AvatarFile);
                if (kept == null || at != keptAt)
                {
                    kept = Read();
                    keptAt = at;
                }

                return kept.ToList();
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Saved avatars can't be read: " + e.Message);
                return new List<KeyValuePair<string, string>>();
            }
        }

        static List<KeyValuePair<string, string>> Read()
        {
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
            kept = null;
            File.WriteAllLines(AvatarFile, l.Select(x => x.Key + " " + x.Value).ToArray());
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
