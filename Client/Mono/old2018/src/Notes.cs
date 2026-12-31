// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace Mono2018
{
    static class Notes
    {
        sealed class Comet
        {
            internal string Text;
            internal Color Rank;
            internal int Name;
            internal bool Came;
        }

        static readonly List<string> top = new List<string>();
        static readonly List<Comet> low = new List<Comet>();
        static Transform root, panel, ring, tail;
        static Text panelText, cometText;
        static Image bar, line, star;
        static Image[] trail;
        static CanvasGroup panelFade, cometFade;
        static float topAt = -1, topFor, lowAt = -1, lowFor;
        static Comet now;
        static AudioSource sound;

        internal static bool Ready { get { return root != null; } }
        internal static bool Showing { get { return topAt >= 0; } }
        internal static bool Flying { get { return lowAt >= 0; } }

        internal static void Install(Action<MethodBase, Type, string> before)
        {
            before(typeof(VRCUiManager).GetMethod("QueueHudMessage"), typeof(Notes), "Queued");
        }

        static bool Queued(string __0)
        {
            if (!Settings.Notes.Value || root == null)
                return true;
            Say(__0);
            return false;
        }

        internal static void Say(string s)
        {
            if (!Settings.Notes.Value || !Kit.Built)
                VRCUiManager.GFADDOGKAOC.QueueHudMessage(s);
            else if (top.Count < 12 && !top.Contains(s))
                top.Add(s);
        }

        internal static void Fly(Person p, bool came)
        {
            if (Trace.On)
                MelonLoader.MelonLogger.Msg("[Test] somebody " + (came ? "joined" : "left"));
            if (!Settings.Notes.Value || !Kit.Built)
                VRCUiManager.GFADDOGKAOC.QueueHudMessage(p.Name + (came ? " joined" : " left"));
            else if (low.Count < 40)
                low.Add(new Comet { Text = p.Name + (came ? " joined" : " left"), Name = p.Name.Length, Rank = p.Rank, Came = came });
        }

        static void Build(Transform hud)
        {
            root = Kit.Empty(hud, "MONO notes", 0, 0, 10, 10);

            panel = Kit.Empty(root, "Panel", 0, 300, 10, 10);
            panelFade = panel.gameObject.AddComponent<CanvasGroup>();
            Kit.Box(panel, "ToolTip_QuickMenu", 0, 0, 740, 132, Color.white);
            Kit.Icon(panel, "Icon_UserStatusDot", -368, 0, 176, new Color(.03f, .03f, .06f));
            Kit.Moon(panel, -368, 0, .44f);
            ring = Kit.Dots(panel, -368, 0, 92, 24, 6, Paint.Hex("0ea6ad"));
            panelText = Kit.Words(panel, "", 40, 6, 600, 104, 46);
            bar = Kit.Box(panel, "RightAngles1px", 40, -54, 600, 5, Paint.Hex("0ea6ad"));

            var c = Kit.Empty(root, "Comet", 0, -250, 10, 10);
            cometFade = c.gameObject.AddComponent<CanvasGroup>();
            line = Kit.Box(c, "RightAngles1px", 0, -46, 640, 3, Paint.Hex("0ea6ad"));
            cometText = Kit.Words(c, "", 0, 6, 900, 90, 58);
            cometText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f);
            tail = Kit.Empty(c, "Tail", 0, 0, 10, 10);
            trail = new Image[16];
            for (int i = trail.Length - 1; i >= 0; i--)
            {
                float k = 1 - i / (float)trail.Length;
                trail[i] = Kit.Icon(tail, "Icon_UserStatusDot", 0, 0, 6 + 26 * k, Color.white);
            }

            star = Kit.Icon(tail, "FavoriteStar-yellow-outline-512", 0, 0, 62, Color.white);
            Paint.Add(root);
            panelFade.alpha = cometFade.alpha = 0;

            sound = root.gameObject.AddComponent<AudioSource>();
            sound.spatialBlend = 0;
            sound.playOnAwake = false;
            var ui = Resources.FindObjectsOfTypeAll<AudioSource>().FirstOrDefault(x => x.name == "LoadingSound");
            if (ui != null)
                sound.outputAudioMixerGroup = ui.outputAudioMixerGroup;
        }

        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        static void Play(string clip, float volume)
        {
            if (!Settings.Sounds.Value)
                return;
            AudioClip c;
            if (!clips.TryGetValue(clip, out c) || c == null)
                clips[clip] = c = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(x => x.name == clip);
            if (c != null)
                sound.PlayOneShot(c, volume);
        }

        internal static void Tick()
        {
            var m = VRCUiManager.GFADDOGKAOC;
            if (!Kit.Built || m == null || m.hudMessageText == null)
                return;
            if (root == null)
                Build(m.hudMessageText.transform.parent.parent);
            if (!Settings.Notes.Value)
            {
                top.Clear();
                low.Clear();
            }

            if (!root.gameObject.activeInHierarchy)
                return;
            Panel();
            Star();
        }

        static void Panel()
        {
            if (topAt < 0)
            {
                if (top.Count == 0)
                    return;
                panelText.text = top[0];
                topFor = Mathf.Clamp(2 + top[0].Length * .055f, 3, 8) * (top.Count > 3 ? .6f : 1);
                top.RemoveAt(0);
                topAt = Time.unscaledTime;
                Play("Tap Monolith B", .5f);
            }

            float t = Time.unscaledTime - topAt, into = Mathf.Clamp01(t / .3f), outof = Mathf.Clamp01((topFor - t) / .3f);
            float k = Mathf.Min(into, outof);
            k = 1 - (1 - k) * (1 - k);
            panelFade.alpha = k;
            panel.localScale = new Vector3(Mathf.Lerp(.55f, 1, k), Mathf.Lerp(.8f, 1, k), 1);
            ((RectTransform)panel).anchoredPosition = new Vector2(0, Mathf.Lerp(360, 300, k));
            bar.rectTransform.localScale = new Vector3(Mathf.Clamp01(1 - t / topFor), 1, 1);
            ring.Rotate(0, 0, -60 * Time.unscaledDeltaTime);
            if (t < topFor)
                return;
            topAt = -1;
            panelFade.alpha = 0;
        }

        static void Star()
        {
            if (lowAt < 0)
            {
                if (low.Count == 0)
                    return;
                now = low[0];
                low.RemoveAt(0);
                lowFor = low.Count > 3 ? 1.7f : 3.6f;
                lowAt = Time.unscaledTime;
                Play("Xylo_13", now.Came ? .3f : .16f);
            }

            const float flight = .8f;
            float t = Time.unscaledTime - lowAt, k = Mathf.Clamp01(t / flight);
            k = k * k * (3 - 2 * k);
            float wide = Mathf.Clamp(now.Text.Length * 27, 260, 860) / 2 + 60;
            float way = now.Came ? 1 : -1;
            cometFade.alpha = Mathf.Clamp01((lowFor - t) / .5f);

            for (int i = -1; i < trail.Length; i++)
            {
                float at = Mathf.Clamp01((t - Mathf.Max(0, i) * .016f) / flight);
                at = at * at * (3 - 2 * at);
                float x = Mathf.Lerp(-wide, wide, at) * way, y = Mathf.Sin(at * Mathf.PI) * 34 + 4;
                var g = i < 0 ? star : trail[i];
                g.rectTransform.anchoredPosition = new Vector2(x, y);
                var c = i < 0 ? Color.white : Color.Lerp(Color.white, Paint.Main, i / 6f);
                c.a = (i < 0 ? 1 : .85f - i * .05f) * (1 - Mathf.Clamp01((t - flight - .05f) / .35f));
                g.color = c;
            }

            star.transform.localEulerAngles = new Vector3(0, 0, -way * t * 420);
            line.rectTransform.localScale = new Vector3(k * wide / 320, 1, 1);

            float seen = (now.Came ? k : 1 - k) * (now.Text.Length + 3) - 1.5f;
            var b = new System.Text.StringBuilder();
            var rank = Color.Lerp(now.Rank, Color.white, .2f);
            for (int i = 0; i < now.Text.Length; i++)
            {
                var c = i < now.Name ? rank : new Color(1, 1, 1, .85f);
                c.a *= Mathf.Clamp01(now.Came ? seen - i : i - seen);
                b.Append("<color=#").Append(ColorUtility.ToHtmlStringRGBA(c)).Append('>').Append(now.Text[i]).Append("</color>");
            }

            cometText.text = b.ToString();
            if (t < lowFor)
                return;
            lowAt = -1;
            cometFade.alpha = 0;
        }
    }
}
