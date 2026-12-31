// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using MelonLoader;
using UnityEngine;

namespace MonoVRC
{
    static class Chime
    {
        internal static readonly string[][] Sets =
        {
            new[] { "moonlight", "Moonlight", "chime" }, new[] { "wood", "Wood", "woodblock" },
            new[] { "drop", "Drop", "droplet" }, new[] { "breath", "Breath", "breath" }, new[] { "", "No sound", "soundoff" }
        };

        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource source;

        internal static void Play(string what, float loud = 1)
        {
            var set = Settings.HudSound.Value;
            if (string.IsNullOrEmpty(set) || Settings.HudLoud.Value <= 0)
                return;
            var c = Clip(set + "-" + what);
            if (c == null)
                return;
            if (source == null)
            {
                var o = new GameObject("MONO notification sounds");
                UnityEngine.Object.DontDestroyOnLoad(o);
                source = o.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0;
                source.bypassEffects = source.bypassReverbZones = source.bypassListenerEffects = true;
            }

            source.PlayOneShot(c, loud * Settings.HudLoud.Value);
        }

        static AudioClip Clip(string name)
        {
            AudioClip c;
            if (clips.TryGetValue(name, out c))
                return c;
            clips[name] = null;
            try
            {
                int channels, rate;
                float[] wave;
                using (var r = typeof(Chime).Assembly.GetManifestResourceStream("sound." + name))
                    wave = Wave.Read(r, out channels, out rate);
                var all = new UnhollowerBaseLib.Il2CppStructArray<float>(wave.Length);
                Marshal.Copy(wave, 0, all.Pointer + 4 * IntPtr.Size, wave.Length);
                c = AudioClip.Create("MONO " + name, wave.Length / channels, channels, rate, false);
                c.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                c.SetData(all, 0);
                clips[name] = c;
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Notification sound " + name + ": " + e.Message);
            }

            return c;
        }
    }
}
