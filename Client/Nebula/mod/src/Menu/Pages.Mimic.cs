// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using NebulaLocal.Core;
using UnityEngine;

namespace NebulaLoader
{
    static partial class Pages
    {
        const float Settle = .15f;
        static float copyAt, soundAt;

        static void Whom(Person p)
        {
            Bots.Copy.Whose = p.UserId ?? "";
            Bots.Copy.Name = p.Name;
            copyAt = Time.unscaledTime + Settle;
        }

        static void ListMimic(Page page)
        {
            page.Clear();
            var c = Bots.Copy;
            var me = NebulaLoader.People.Me;
            if (c.Whose == "" && me != null)
                Whom(me);
            Action<string, string, Func<bool>, Action<bool>> put = (name, about, get, set) =>
                page.Switch(name, about, get, v =>
            {
                set(v);
                copyAt = Time.unscaledTime + Settle;
            });
            page.Status(() => Bots.Copy.Name == "" ? "Load into a world first" : "Copying " + Bots.Copy.Name);
            page.Header("What they copy");
            put("Moves", "Head, hands and body, each bot at its own spot", () => c.Body, v => c.Body = v);
            put("Trail", "They walk where that person walked, one after the other", () => c.Trail, v => c.Trail = v);
            put("Voice", "They repeat what is said", () => c.Voice, v => c.Voice = v);
            put("Emojis and emotes", "The same ones, at the same moment", () => c.Emoji, v => c.Emoji = v);
            put("Chat", "Whatever they write, over the bots' heads", () => c.Chat, v => c.Chat = v);
            put("Avatar", "They change along, if the avatar is public", () => c.Avatar, v => c.Avatar = v);
            page.Button("Stop copying", "", "stop", () =>
            {
                Bots.Copy = new Bots.Copying { Whose = c.Whose, Name = c.Name };
                copyAt = Time.unscaledTime + Settle;
                Menu.Show(MimicPage);
            });
            page.Header("How").Slider("Delay", 0, 5, c.Delay, v => v.ToString("0.0") + " s", v =>
            {
                c.Delay = Mathf.Round(v * 10) / 10;
                copyAt = Time.unscaledTime + Settle;
            }).Slider("Bots that repeat the voice", 1, 8, c.Voices, v => Mathf.RoundToInt(v).ToString(), v =>
            {
                c.Voices = Mathf.RoundToInt(v);
                copyAt = Time.unscaledTime + Settle;
            });
            put(
                "They hear it too", "Off: the bots don't play it back to whoever speaks", () => c.Echo, v => c.Echo = v);
            page.Header("Whom");
            foreach (var p in NebulaLoader.People.All.Where(x => x.Here && !string.IsNullOrEmpty(x.UserId) && !IsBot(x)).OrderBy(x => !x.Me).ThenBy(NebulaLoader.People.Distance).Take(40))
            {
                var who = p;
                page.Face(p.Name, p.Me ? "You" : "", () => "", p.Rank, () =>
                {
                    Whom(who);
                    Menu.Show(MimicPage);
                }, () => Bots.Copy.Whose == who.UserId);
            }
        }

        static bool IsBot(Person p)
        {
            lock (Bots.Mine)
                return Bots.Mine.Contains(p.UserId);
        }

        static readonly string[][] SoundShapes =
        {
            new[] { "sine", "Soft" },
            new[] { "triangle", "Flute" },
            new[] { "square", "Game" },
            new[] { "saw", "Buzz" },
            new[] { "voice", "Mouth" },
            new[] { "noise", "Noise" }
        };

        static void ListSound(Page page)
        {
            page.Clear();
            var s = Bots.Sound;
            page.Status(
                () => Bots.InWorld == 0
                    ? "Bring a bot into the world to hear it"
                    : Bots.Looping
                    ? "Looping, a packet every 50 ms"
                    : "Ready");
            page.Switch("USpeak Loop", "Bots say the sound over and over until you stop it", () => Bots.Looping, v =>
            {
                if (v)
                    Bots.SendSound();
                Bots.Loop(v);
            });
            page.Button("Play once", "", "play", () =>
            {
                Bots.SendSound();
                Bots.Send("soundOnce");
            })
                .Button("Surprise me", "", "again", () => Use(Sound.Random(new System.Random(), s.Volume)))
                .Button("Start over", "", "close", () => Use(new Sound { Volume = s.Volume }));
            page.Header("Sound");
            foreach (var x in SoundShapes)
            {
                var id = x[0];
                page.Choice(x[1], s.Shape == id, () =>
                {
                    s.Shape = id;
                    Use(s);
                });
            }

            Action<string, float, float, double, Func<float, string>, Action<float>> put = (
                name, min, max, now, say, set) =>
                page.Slider(name, min, max, (float)now, say, v =>
            {
                set(v);
                soundAt = Time.unscaledTime + Settle;
            });
            Func<float, string> part = v => v < .01f ? "Off" : Mathf.RoundToInt(v * 100) + "%";
            put("Volume", 0, 1, s.Volume, v => Mathf.RoundToInt(v * 100) + "%", v => s.Volume = v);
            put(
                "Pitch", 0, 6, Math.Log(s.Pitch / LowestPitch, 2), v => Mathf.RoundToInt(PitchAt(v)) + " Hz",
                v => s.Pitch = PitchAt(v));
            put("Length", .1f, 5, s.Seconds, v => v.ToString("0.0") + " s", v => s.Seconds = v);
            page.Header("Make it weird");
            put(
                "Slide", -36, 36, s.Slide,
                v => Mathf.RoundToInt(v) == 0 ? "Off" : Mathf.RoundToInt(v).ToString("+0;-0") + " notes",
                v => s.Slide = Mathf.Round(v));
            put(
                "Wobble", 0, 24, s.Wobble, v => v < .1f ? "Off" : v.ToString("0.0") + " notes",
                v => s.Wobble = v < .1f ? 0 : v);
            put("Wobble speed", .5f, 40, s.WobbleRate, v => v.ToString("0.0") + " a second", v => s.WobbleRate = v);
            put(
                "Robot", 0, 1000, s.Robot, v => v < 5 ? "Off" : Mathf.RoundToInt(v) + " Hz",
                v => s.Robot = v < 5 ? 0 : v);
            put("Crush", 0, 1, s.Crush, part, v => s.Crush = v < .01f ? 0 : v);
            put("Distortion", 0, 1, s.Grit, part, v => s.Grit = v < .01f ? 0 : v);
            put("Echo", 0, 1, s.Echo, part, v => s.Echo = v < .01f ? 0 : v);
            put(
                "Chop", 0, 25, s.Chop, v => v < .3f ? "Off" : v.ToString("0.0") + " a second",
                v => s.Chop = v < .3f ? 0 : v);
            page.Header("Who").Slider("Bots that speak", 1, 8, Bots.Speakers, v => Mathf.RoundToInt(v).ToString(), v =>
            {
                Bots.Speakers = Mathf.RoundToInt(v);
                if (Bots.Looping)
                    Bots.Loop(true);
            });
        }

        const float LowestPitch = 40;

        static float PitchAt(float octaves)
        {
            return LowestPitch * (float)Math.Pow(2, octaves);
        }

        static void Use(Sound s)
        {
            Bots.Sound = s;
            Bots.SendSound();
            Menu.Show(SoundPage);
        }
    }
}
