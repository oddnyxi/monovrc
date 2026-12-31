// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace MonoVRC
{
    static class Journal
    {
        static readonly List<string[]> lines = new List<string[]>(), said = new List<string[]>();
        internal static int Version;

        internal static void Add(string kind, string text)
        {
            Put(lines, kind, text);
        }

        internal static void Chat(string who, string text)
        {
            Put(said, who, text);
            Put(lines, "Chat", who + ": " + text);
        }

        static void Put(List<string[]> to, string kind, string text)
        {
            lock (lines)
            {
                to.Add(new[] { DateTime.Now.ToString("HH:mm:ss"), Text.OneLine(kind, 20), Text.OneLine(text, 80) });
                if (to.Count > 60)
                    to.RemoveAt(0);
                Version++;
            }
        }

        internal static string Show(int rows, bool chat)
        {
            var b = new System.Text.StringBuilder();
            lock (lines)
            {
                var l = chat ? said : lines;
                for (int i = Math.Max(0, l.Count - rows); i < l.Count; i++)
                {
                    var x = l[i];
                    b.Append(b.Length > 0 ? "\n" : "")
                        .Append(Paint.Log(x[0], chat ? "Chat" : x[1], chat ? x[1] + ": " + x[2] : x[2], 88));
                }
            }

            return b.ToString();
        }

        internal static List<string[]> Last(int most, params string[] kinds)
        {
            var r = new List<string[]>();
            lock (lines)
                for (int i = lines.Count - 1; i >= 0 && r.Count < most; i--)
                    if (Array.IndexOf(kinds, lines[i][1]) >= 0)
                        r.Add(lines[i]);
            return r;
        }

        internal static void Clear()
        {
            lock (lines)
            {
                lines.Clear();
                said.Clear();
                Version++;
            }
        }
    }

    static class Toast
    {
        static readonly ConcurrentQueue<KeyValuePair<string, string>> coming =
            new ConcurrentQueue<KeyValuePair<string, string>>();
        internal static readonly List<KeyValuePair<float, string>> Shown = new List<KeyValuePair<float, string>>();

        internal static string Last
        {
            get { return Shown.Count == 0 ? "" : Shown[Shown.Count - 1].Value; }
        }

        internal static void Person(string name, bool came)
        {
            if (!Hud.Up)
            {
                Say(name + (came ? " joined" : " left"));
                return;
            }

            Hud.Person(name, came);
            MelonLoader.MelonLogger.Msg(name + (came ? " joined" : " left"));
        }

        internal static void Say(string s)
        {
            Say(s, "MONO");
        }

        internal static void Say(string s, string title)
        {
            coming.Enqueue(new KeyValuePair<string, string>(title, Text.OneLine(s, 200)));
            if (!s.EndsWith(" joined") && !s.EndsWith(" left"))
                Journal.Add("MONO", s);
        }

        internal static void Tick()
        {
            KeyValuePair<string, string> got;
            while (coming.TryDequeue(out got))
            {
                var s = got.Value;
                if (!s.EndsWith(" joined") && !s.EndsWith(" left"))
                    Hud.Say(got.Key, s);
                Shown.Add(new KeyValuePair<float, string>(Time.unscaledTime + 5, s));
                MelonLoader.MelonLogger.Msg(s);
            }

            Shown.RemoveAll(x => x.Key < Time.unscaledTime);
            while (Shown.Count > 6)
                Shown.RemoveAt(0);
        }
    }

    static class Notes
    {
        internal static bool On
        {
            get { return false; }
        }

        internal static void Show(
            string kind, string title, string text, string icon = "", string rank = "", float stay = 6,
            Social.Note about = null)
        {
        }
    }

    static class Login
    {
        internal static void In()
        {
            var u = VRC.Core.APIUser.CurrentUser;
            if (u != null)
                Toast.Say("Welcome back " + Text.OneLine(u.displayName, 28), "Server");
            if (u != null && Settings.Invisible.Value != (u.status == "offline"))
                Web.Send(
                    "PUT", "/users/" + u.id, Json.Object("status", Settings.Invisible.Value ? "offline" : "active"),
                    null);
        }
    }

    static class Keys
    {
        internal static bool Vr
        {
            get
            {
                try
                {
                    return UnityEngine.XR.XRSettings.isDeviceActive;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }
    }
}
