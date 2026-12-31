// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;
using NebulaLocal.Core;
using UnityEngine;

namespace MonoVRC
{
    static partial class Pages
    {
        const float Settle = .15f;
        static readonly Dictionary<string, KeyValuePair<float, Action>> later =
            new Dictionary<string, KeyValuePair<float, Action>>();

        static void Soon(string what, Action send)
        {
            later[what] = new KeyValuePair<float, Action>(Time.unscaledTime + Settle, send);
        }

        internal static void PhotonTick()
        {
            var on = Menu.Open && Menu.Current != null && Menu.Current.Method.Name.StartsWith("Bot");
            if (Bots.Watched != on)
                Bots.Watched = on;
            if (later.Count == 0)
                return;
            foreach (var k in later.Where(x => Time.unscaledTime >= x.Value.Key).Select(x => x.Key).ToList())
            {
                var send = later[k].Value;
                later.Remove(k);
                send();
            }
        }

        static string Percent(float v)
        {
            return Mathf.RoundToInt(v * 100) + "%";
        }

        static string Part(float v)
        {
            return v < .01f ? "Off" : Percent(v);
        }

        static string Whole(float v)
        {
            return Mathf.RoundToInt(v).ToString();
        }

        static string Seconds(float v)
        {
            return v.ToString("0.0") + " s";
        }

        static float Tenth(float v)
        {
            return Mathf.Round(v * 10) / 10;
        }

        static float None(float v, float below)
        {
            return v < below ? 0 : v;
        }

        static void OpenFolder(string path)
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
        }

        static readonly string[][] acts =
        {
            new[] { "random", "Surprise" }, new[] { "wave", "Wave" }, new[] { "dance", "Dance" },
            new[] { "jacks", "Jumping\njacks" }, new[] { "squat", "Squats" }, new[] { "march", "March" },
            new[] { "kick", "Kicks" }, new[] { "flail", "Flail" }, new[] { "headbang", "Headbang" },
            new[] { "nod", "Nod" }, new[] { "no", "Shake head" }, new[] { "look", "Look around" },
            new[] { "stretch", "Stretch" }, new[] { "bow", "Bow" }, new[] { "twist", "Twist" },
            new[] { "robot", "Robot" }, new[] { "zombie", "Zombie" }, new[] { "spin", "Spin" },
            new[] { "tpose", "T-pose" }, new[] { "wiggle", "Wiggle" }, new[] { "glitch", "IK\nrandomizer" },
            new[] { "noodle", "Noodle" }, new[] { "helicopter", "Helicopter" }, new[] { "mirror", "Mirrored" },
            new[] { "backwards", "Backwards" }
        };

        static string[] songs = new string[0];

        internal static string MusicFolder
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "MonoVRC", "Music"); }
        }

        static string[] Songs()
        {
            try
            {
                Directory.CreateDirectory(MusicFolder);
                songs = new[]
                {
                    MusicFolder, Path.Combine(MelonUtils.UserDataDirectory, "NebulaMusic"), OtherSongs
                }.Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.mp3"))
                    .OrderBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase).Take(200).ToArray();
            }
            catch (Exception e)
            {
                MelonLoader.MelonLogger.Warning("Songs: " + e.Message);
            }

            return songs;
        }

        static void SongList(Action<string[], string> play)
        {
            var l = Songs();
            Menu.Head(l.Length == 0 ? "No songs yet" : "Songs [" + l.Length + "]");
            foreach (var f in l)
            {
                var file = f;
                Menu.Row(Text.OneLine(Path.GetFileNameWithoutExtension(f), 26), Wire.Size(new FileInfo(f).Length),
                    Spec.Accent, () =>
                {
                    play(l, file);
                    Menu.Refresh();
                });
            }

            Menu.Info("MP3 files from UserData \\ MonoVRC \\ Music, and your NebulaMusic folder");
            Menu.Tile("Open folder", "folder", () => OpenFolder(MusicFolder));
            Menu.Tile("Look again", "refresh", Menu.Refresh);
        }

        static void MixSlides(Mix m, Action changed)
        {
            Menu.Slide("Volume", 0, 1, () => (float)m.Volume, Percent, v => Mixed(() => m.Volume = v, changed));
            Menu.Slide("Speed", .25f, 4, () => (float)m.Speed, v => v.ToString("0.00") + "x",
                v => Mixed(() => m.Speed = Mathf.Round(v * 20) / 20, changed));
            Menu.Slide("Pitch", -24, 24, () => (float)m.Pitch, Notes,
                v => Mixed(() => m.Pitch = Mathf.Round(v), changed));
            Menu.Slide("Bass", 0, 1, () => (float)m.Bass, Part, v => Mixed(() => m.Bass = None(v, .01f), changed));
            Menu.Slide("Echo", 0, 1, () => (float)m.Echo, Part, v => Mixed(() => m.Echo = None(v, .01f), changed));
            Menu.Slide("Distortion", 0, 1, () => (float)m.Grit, Part, v => Mixed(() => m.Grit = None(v, .01f), changed));
        }

        static void Mixed(Action set, Action changed)
        {
            set();
            changed();
        }

        static string Notes(float v)
        {
            int n = Mathf.RoundToInt(v);
            return n == 0 ? "Off" : n.ToString("+0;-0") + " notes";
        }

        static readonly string[][] shapes =
        {
            new[] { "sine", "Soft" }, new[] { "triangle", "Flute" }, new[] { "square", "Game" },
            new[] { "saw", "Buzz" }, new[] { "voice", "Mouth" }, new[] { "noise", "Noise" }
        };

        const float LowestPitch = 40;

        static float PitchAt(float octaves)
        {
            return LowestPitch * Mathf.Pow(2, octaves);
        }

        static void SoundSlides(Func<Sound> now, Action<Sound> use)
        {
            Menu.Tile("Surprise me", "wand", () =>
            {
                use(Sound.Random(new System.Random(), now().Volume));
                Menu.Refresh();
            });
            Menu.Tile("Plain again", "eraser", () =>
            {
                use(new Sound { Volume = now().Volume });
                Menu.Refresh();
            });
            Menu.Head("Sound");
            foreach (var x in shapes)
            {
                var id = x[0];
                Menu.Pick(x[1], "tone_" + id, now().Shape == id, () =>
                {
                    now().Shape = id;
                    use(now());
                    Menu.Refresh();
                });
            }

            Action<string, float, float, Func<Sound, double>, Func<float, string>, Action<Sound, float>> put =
                (name, min, max, get, say, set) => Menu.Slide(name, min, max, () => (float)get(now()), say, v =>
            {
                set(now(), v);
                Soon("sound", () => use(now()));
            });
            put("Volume", 0, 1, s => s.Volume, Percent, (s, v) => s.Volume = v);
            put("Pitch", 0, 6, s => Math.Log(s.Pitch / LowestPitch, 2), v => Whole(PitchAt(v)) + " Hz",
                (s, v) => s.Pitch = PitchAt(v));
            put("Length", .1f, 5, s => s.Seconds, Seconds, (s, v) => s.Seconds = v);
            Menu.Head("Make it weird");
            put("Slide", -36, 36, s => s.Slide, Notes, (s, v) => s.Slide = Mathf.Round(v));
            put("Wobble", 0, 24, s => s.Wobble, v => v < .1f ? "Off" : v.ToString("0.0") + " notes",
                (s, v) => s.Wobble = None(v, .1f));
            put("Wobble speed", .5f, 40, s => s.WobbleRate, v => v.ToString("0.0") + " a second",
                (s, v) => s.WobbleRate = v);
            put("Robot", 0, 1000, s => s.Robot, v => v < 5 ? "Off" : Whole(v) + " Hz", (s, v) => s.Robot = None(v, 5));
            put("Crush", 0, 1, s => s.Crush, Part, (s, v) => s.Crush = None(v, .01f));
            put("Distortion", 0, 1, s => s.Grit, Part, (s, v) => s.Grit = None(v, .01f));
            put("Echo", 0, 1, s => s.Echo, Part, (s, v) => s.Echo = None(v, .01f));
            put("Chop", 0, 25, s => s.Chop, v => v < .3f ? "Off" : v.ToString("0.0") + " a second",
                (s, v) => s.Chop = None(v, .3f));
        }
    }
}
