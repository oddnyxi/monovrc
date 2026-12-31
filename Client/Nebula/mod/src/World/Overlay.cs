// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NebulaLoader
{
    static class Toast
    {
        internal static string Last
        {
            get
            {
                return Shown.Count == 0 ? "" : Shown[Shown.Count - 1].Value;
            }
        }

        internal static void Quiet(string s)
        {
            quiet.Enqueue(s);
            Say(s);
        }

        static readonly ConcurrentQueue<string> quiet = new ConcurrentQueue<string>();
        static readonly ConcurrentQueue<string> coming = new ConcurrentQueue<string>();
        internal static readonly List<KeyValuePair<float, string>> Shown = new List<KeyValuePair<float, string>>();

        internal static void Say(string s)
        {
            coming.Enqueue(Text.OneLine(s, 120));
            if (!s.EndsWith(" joined") && !s.EndsWith(" left"))
                Journal.Add("Nebula", s);
        }

        internal static void Tick()
        {
            string s;
            while (coming.TryDequeue(out s))
            {
                Shown.Add(new KeyValuePair<float, string>(Time.unscaledTime + 5, s));
                MelonLoader.MelonLogger.Msg(s);
                string q;
                if (quiet.TryPeek(out q) && Text.OneLine(q, 120) == s)
                    quiet.TryDequeue(out q);
                else if (!Menu.Open && !BigMenu.Open)
                    Notes.Show("info", "Nebula", s);
            }

            Shown.RemoveAll(x => x.Key < Time.unscaledTime);
            while (Shown.Count > 6)
                Shown.RemoveAt(0);
        }
    }

    static class Overlay
    {
        static GUIStyle text, small, big;
        static Texture2D white;

        internal static void Draw()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint)
                return;
            bool cards = Notes.On;
            bool any = !cards && Toast.Shown.Count > 0
                || Settings.PlayerList.Value
                || Settings.Names.Value
                || Extras.Typing != null
                || !cards && Extras.NoticeUntil > Time.unscaledTime;
            if (!any)
                return;
            if (text == null)
            {
                text = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    richText = false,
                    wordWrap = false,
                    alignment = TextAnchor.MiddleLeft
                };
                small = new GUIStyle(text) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
                white = Texture2D.whiteTexture;
                big = new GUIStyle(small) { fontSize = 24, fontStyle = FontStyle.Bold, wordWrap = true };
            }

            if (Settings.Names.Value)
                Through();
            if (Settings.PlayerList.Value)
                List();
            if (!cards && Extras.NoticeUntil > Time.unscaledTime)
            {
                float w = Mathf.Min(760, Screen.width - 80);
                float h = big.CalcHeight(new GUIContent(Extras.Notice), w - 60);
                float x = (Screen.width - w) / 2;
                Box(x, 70, w, h + 62);
                GUI.color = new Color(.65f, .65f, .7f);
                GUI.Label(new Rect(x, 78, w, 24), Extras.NoticeBy, small);
                GUI.color = Color.white;
                GUI.Label(new Rect(x + 30, 106, w - 60, h), Extras.Notice, big);
            }

            if (Extras.Typing != null)
            {
                float w = Mathf.Min(640, Screen.width - 80);
                float x = (Screen.width - w) / 2;
                float b = Screen.height - 120;
                Box(x, b, w, 44);
                var s = Extras.Typing;
                bool none = s == "";
                GUI.color = none ? new Color(.6f, .6f, .65f) : Color.white;
                GUI.Label(
                    new Rect(x + 18, b + 10, w - 36, 24),
                    none
                        ? "Say something. Enter sends it, Escape closes this"
                        : (s.Length > 64 ? "\u2026" + s.Substring(s.Length - 63) : s)
                        + (Time.unscaledTime % 1 < .5f ? "|" : ""),
                    text);
            }

            if (!cards)
            {
                float y = Screen.height - 40;
                for (int i = Toast.Shown.Count - 1; i >= 0; i--, y -= 26)
                    Line(24, y, Toast.Shown[i].Value, text, Color.white);
            }

            GUI.color = Color.white;
        }

        static void Box(float x, float y, float w, float h)
        {
            GUI.color = new Color(.035f, .035f, .043f, .94f);
            GUI.DrawTexture(new Rect(x, y, w, h), white);
        }

        static void Line(float x, float y, string s, GUIStyle st, Color c)
        {
            GUI.color = new Color(0, 0, 0, .85f);
            GUI.Label(new Rect(x + 1, y + 1, 700, 24), s, st);
            GUI.color = c;
            GUI.Label(new Rect(x, y, 700, 24), s, st);
        }

        static void List()
        {
            float y = 90;
            Line(
                24, y, People.All.Count + (People.All.Count == 1 ? " person here" : " people here"), text, Color.white);
            y += 26;
            foreach (var p in People.All.OrderBy(People.Distance).Take(40))
            {
                if (!p.Here)
                    continue;
                Line(
                    24, y,
                    p.Name + "   " + p.Rank + (p.Mobile ? ", Quest" : p.Vr ? ", VR" : ", desktop")
                    + (p.Me ? "" : ", " + Mathf.RoundToInt(People.Distance(p)) + " m") + (p.Master ? ", master" : ""),
                    text, p.Me ? new Color(.62f, .62f, .66f) : Color.white);
                y += 21;
            }
        }

        static void Through()
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            foreach (var p in People.All)
            {
                if (p.Me || !p.Here)
                    continue;
                var feet = p.At;
                var head = feet + Vector3.up * 1.8f;
                try
                {
                    var b = p.Api.GetBonePosition(HumanBodyBones.Head);
                    if (b != Vector3.zero)
                        head = b + Vector3.up * .2f;
                }
                catch
                {
                }

                var z = cam.WorldToScreenPoint(head);
                if (z.z < .3f)
                    continue;
                float top = Screen.height - z.y;
                Line(
                    z.x - 350, top - 24, p.Name + "  " + Mathf.RoundToInt(People.Distance(p)) + " m", small, Color.white);
            }
        }
    }
}
