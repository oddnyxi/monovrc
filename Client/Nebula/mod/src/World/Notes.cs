// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NebulaLoader
{
    static class Notes
    {
        sealed class Note
        {
            internal string Kind, Title, Text, Icon, Rank;
            internal float Stay;
            internal Social.Note About;
        }

        sealed class Slip
        {
            internal Note N;
            internal RectTransform R, Left;
            internal Image Rail;
            internal TextMeshProUGUI Title, Text;
            internal float Born, Until, Out, Y = -1, High;
            internal bool Leaving;
            internal readonly List<string> Names = new List<string>();
        }

        internal const float Wide = 420, Gap = 12, Edge = 28;
        const int Most = 5;
        static readonly ConcurrentQueue<Note> coming = new ConcurrentQueue<Note>();
        static readonly List<Slip> all = new List<Slip>();
        static readonly List<Note> waiting = new List<Note>();
        static GameObject top;
        static RectTransform root;
        static bool vr, wasOn;

        internal static bool On
        {
            get
            {
                return Ui.Font != null;
            }
        }

        internal static void Show(
            string kind, string title, string text, string icon = "", string rank = "", float stay = 6,
            Social.Note about = null)
        {
            coming.Enqueue(
                new Note {
                    Kind = kind, Title = Text_(title, 40), Text = Text_(text, 200), Icon = icon ?? "",
                    Rank = rank ?? "", Stay = stay, About = about
                });
        }

        static string Text_(string s, int most)
        {
            return NebulaLoader.Text.OneLine(s, most);
        }

        internal static string Colour(string kind)
        {
            switch (kind)
            {
                case "join":
                    return "4ade80";
                case "leave":
                    return "8b8b97";
                case "friend":
                    return "ff6bb5";
                case "invite":
                    return "42a5ff";
                case "ask":
                    return "ffb347";
                case "warn":
                    return "ff4d4d";
                default:
                    return "";
            }
        }

        static string Picture(string kind)
        {
            switch (kind)
            {
                case "join":
                    return "door";
                case "leave":
                    return "door";
                case "friend":
                    return "heart";
                case "invite":
                    return "mail";
                case "ask":
                    return "person";
                case "warn":
                    return "shield";
                case "notice":
                    return "bell";
                default:
                    return "moon";
            }
        }

        internal static void Tick()
        {
            Note n;
            while (coming.TryDequeue(out n))
                if (On)
                    waiting.Add(n);
            bool on = On;
            if (!on)
            {
                if (top != null && top.activeSelf)
                    top.SetActive(false);
                if (wasOn)
                {
                    Clear();
                    wasOn = false;
                }

                return;
            }

            wasOn = true;
            if (waiting.Count == 0 && all.Count == 0)
            {
                if (top != null && top.activeSelf)
                    top.SetActive(false);
                return;
            }

            if (top != null && vr != Keys.Vr)
            {
                UnityEngine.Object.Destroy(top);
                top = null;
                all.Clear();
            }

            if (top == null)
                Build();
            if (!top.activeSelf)
                top.SetActive(true);
            while (waiting.Count > 0)
            {
                n = waiting[0];
                if (Joined(n))
                {
                    waiting.RemoveAt(0);
                    continue;
                }

                if (all.Count(s => !s.Leaving) >= Most)
                {
                    var old = all.FirstOrDefault(s => !s.Leaving && s.N.Kind != "warn");
                    if (old == null)
                        break;
                    old.Leaving = true;
                }

                waiting.RemoveAt(0);
                Add(n);
            }

            Ui.Mugs();
            Move();
        }

        internal static void Clear()
        {
            Note n;
            while (coming.TryDequeue(out n))
            {
            }

            waiting.Clear();
            foreach (var s in all)
                if (s.R != null)
                    UnityEngine.Object.Destroy(s.R.gameObject);
            all.Clear();
        }

        static void Build()
        {
            vr = Keys.Vr;
            top = new GameObject("Nebula Notes");
            top.layer = BigMenu.Root == null ? 5 : BigMenu.Root.gameObject.layer;
            UnityEngine.Object.DontDestroyOnLoad(top);
            root = top.AddComponent<RectTransform>();
            var c = top.AddComponent<Canvas>();
            c.sortingOrder = 31000;
            var g = top.AddComponent<CanvasGroup>();
            g.blocksRaycasts = g.interactable = false;
            if (vr)
            {
                c.renderMode = RenderMode.WorldSpace;
                root.sizeDelta = new Vector2(1200, 760);
                top.transform.localScale = Vector3.one * .00095f;
            }
            else
            {
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                var s = top.AddComponent<CanvasScaler>();
                s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                s.referenceResolution = new Vector2(1920, 1080);
                s.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }
        }

        static bool Joined(Note n)
        {
            if (n.Kind != "join" && n.Kind != "leave")
                return false;
            var s = all.FirstOrDefault(x => !x.Leaving && x.N.Kind == n.Kind && Time.unscaledTime - x.Born < 12);
            if (s == null)
                return false;
            s.Names.Remove(n.Title);
            s.Names.Insert(0, n.Title);
            int k = s.Names.Count;
            if (k > 1)
            {
                s.Title.text = k + (n.Kind == "join" ? " people joined" : " people left");
                s.Text.text = string.Join(", ", s.Names.Take(3).ToArray()) + (k > 3 ? " and " + (k - 3) + " more" : "");
            }

            s.Until = Time.unscaledTime + n.Stay;
            s.Born = Math.Max(s.Born, Time.unscaledTime - 4);
            return true;
        }

        static void Add(Note n)
        {
            int layer = Ui.Layer;
            Ui.Layer = top.layer;
            try
            {
                var s = new Slip { N = n, Born = Time.unscaledTime, Until = Time.unscaledTime + n.Stay };
                s.Names.Add(n.Title);
                bool strong = n.Kind == "warn" || n.Kind == "notice";
                var hex = Colour(n.Kind);
                var tint = hex == "" ? Theme.Colour : Ui.C(hex);
                s.R = Ui.Box(root, "Card", 0, 0, Wide, 88);
                var back = Ui.Fill(
                    Ui.Box(s.R, "Back", 0, 0, Wide, 88), 18,
                    strong
                        ? new Color(
                            Ui.Card.r * .6f + tint.r * .28f, Ui.Card.g * .6f + tint.g * .28f,
                            Ui.Card.b * .6f + tint.b * .28f, .97f)
                        : Ui.Thin(Ui.Edge2, .96f));
                var line = Ui.Ring(s.R, Wide, 88, 18, strong ? tint : Ui.Edge2, 4);
                var tile = Ui.Box(s.R, "Tile", 16, 16, 56, 56);
                if (n.Icon != "" || n.Rank != "")
                {
                    Ui.Mug(tile, 0, 0, 56, n.Title, n.Rank == "" ? "Visitor" : n.Rank, () => n.Icon);
                    var spot = Ui.Box(tile, "Spot", 34, 34, 28, 28);
                    Ui.Fill(spot, 14, Ui.Back);
                    var badge = Ui.Box(spot, "Badge", 3, 3, 22, 22);
                    Ui.Fill(badge, 11, tint);
                    Ui.Icon(badge, Picture(n.Kind), 4, 4, 14, Ui.C("101014"));
                }
                else
                {
                    Ui.Fill(tile, 14, new Color(tint.r, tint.g, tint.b, .2f));
                    Ui.Icon(tile, Picture(n.Kind), 12, 12, 32, tint);
                }

                s.Title = Ui.Text(
                    s.R, n.Title, 88, n.Text == "" ? 26 : 13, Wide - 108, 36, 23, Ui.Bright, TextAlignmentOptions.Left,
                    true);
                float high = 88;
                s.Text = Ui.Text(
                    s.R, n.Text, 88, 45, Wide - 108, 30, 18, strong ? Ui.C("e8e8ee") : Ui.Dim,
                    TextAlignmentOptions.TopLeft, false, true);
                if (n.Text != "")
                {
                    float t = Mathf.Min(s.Text.GetPreferredValues(n.Text, Wide - 108, 0).y, 104);
                    if (t > 34)
                    {
                        high = 45 + t + 18;
                        foreach (var r in new[] { back.rectTransform, line.rectTransform })
                            r.sizeDelta = new Vector2(Wide, high);
                        s.R.sizeDelta = new Vector2(Wide, high);
                    }

                    s.Text.rectTransform.sizeDelta = new Vector2(Wide - 108, Mathf.Max(t + 6, 30));
                }

                s.High = high;
                s.Left = Ui.Box(s.R, "Time", 18, high - 6, Wide - 36, 3);
                s.Rail = s.Left.gameObject.AddComponent<Image>();
                s.Rail.raycastTarget = false;
                s.Rail.color = new Color(tint.r, tint.g, tint.b, .85f);
                s.Out = 1;
                all.Add(s);
            }
            finally
            {
                Ui.Layer = layer;
            }
        }

        static void Move()
        {
            float now = Time.unscaledTime, dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
            float y = Edge;
            var a = Vector2.one;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var s = all[i];
                if (s.R == null)
                {
                    all.RemoveAt(i);
                    continue;
                }

                if (now > s.Until)
                    s.Leaving = true;
                s.Out = Mathf.Clamp01(s.Out + (s.Leaving ? 1 : -1) * dt * 3.6f);
                if (s.Leaving && s.Out >= 1)
                {
                    UnityEngine.Object.Destroy(s.R.gameObject);
                    all.RemoveAt(i);
                    continue;
                }

                float k = 1 - s.Out;
                k = 1 - (1 - k) * (1 - k) * (1 - k);
                s.Y = s.Y < 0 ? y : Mathf.Lerp(s.Y, y, Mathf.Min(1, dt * 12));
                s.R.anchorMin = s.R.anchorMax = a;
                s.R.pivot = new Vector2(a.x, a.y);
                float x = Edge - (1 - k) * (Wide + Edge * 2);
                s.R.anchoredPosition = new Vector2(-x, -s.Y);
                y += (s.High + Gap) * (s.Leaving ? k : 1);
                float rest = Mathf.Clamp01((s.Until - now) / s.N.Stay);
                s.Left.sizeDelta = new Vector2((Wide - 36) * rest, 3);
            }
        }

        internal static void LateTick()
        {
            if (!vr || top == null || !top.activeSelf)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;
            var t = cam.transform;
            var at = top.transform;
            var to = t.position + t.forward * 1.25f;
            float far = Vector3.Distance(at.position, to);
            float k = far > 1.5f ? 1 : Mathf.Min(1, Time.unscaledDeltaTime * 7);
            at.position = Vector3.Lerp(at.position, to, k);
            at.rotation = Quaternion.LookRotation(at.position - t.position);
        }

        internal static void Answer()
        {
            if (all.Count == 0 || !Input.GetKey(KeyCode.LeftControl) || !Input.GetKeyDown(KeyCode.Y))
                return;
            var s = all.LastOrDefault(x => !x.Leaving && x.N.About != null);
            if (s == null)
                return;
            s.Leaving = true;
            if (Social.Inbox.Contains(s.N.About))
                Social.Accept(s.N.About);
        }
    }
}
