// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MonoVRC
{
    static class Hud
    {
        struct Said
        {
            internal string Title, Text;
        }

        struct Went
        {
            internal string Name;
            internal bool Came;
        }

        const int Most = 4;
        static readonly Queue<Said> said = new Queue<Said>();
        static readonly Queue<Went> went = new Queue<Went>();
        static readonly List<Bubble> bubbles = new List<Bubble>(), free = new List<Bubble>();
        static GameObject root;
        static RectTransform top, low;
        static Material front;
        static bool vr;
        static float nextBubble;

        internal static bool TopOn
        {
            get { return Settings.HudTop.Value && Up; }
        }

        internal static Transform Root
        {
            get { return root == null ? null : root.transform; }
        }

        static float ticked = -9;

        internal static bool Up
        {
            get { return root != null && Time.unscaledTime - ticked < 2; }
        }

        internal static void Say(string title, string text)
        {
            if (!Settings.HudTop.Value)
                return;
            if (showing && !closing && now.Text == text)
            {
                until = Mathf.Max(until, Time.unscaledTime + 1.5f);
                return;
            }

            foreach (var s in said)
                if (s.Text == text)
                    return;
            if (said.Count > 5)
                said.Dequeue();
            said.Enqueue(new Said { Title = title, Text = text });
        }

        internal static void Person(string name, bool came)
        {
            went.Enqueue(new Went { Name = name, Came = came });
        }

        internal static void Try()
        {
            var me = VRC.Core.APIUser.CurrentUser;
            Say("Server", "Welcome back" + (me == null ? "" : " " + Text.OneLine(me.displayName, 28)));
            Person("Luna", true);
            Person("Kepler", false);
        }

        internal static void Tick()
        {
            if (!Menu.Ready || Art.Font == null)
                return;
            if (root == null)
            {
                if (Keys.Vr && Camera.main == null)
                    return;
                Build();
            }

            ticked = Time.unscaledTime;
            bool busy = Loading.Up;
            if (!busy)
            {
                Next();
                More();
            }

            bool any = showing || bubbles.Count > 0;
            if (root.activeSelf != (any && !busy))
                root.SetActive(any && !busy);
            if (!any && vr != Keys.Vr)
            {
                UnityEngine.Object.Destroy(root);
                root = null;
            }

            if (!any || busy)
                return;
            float size = Settings.HudSize.Value;
            top.localScale = low.localScale = new Vector3(size, size, 1);
            Top();
            for (int i = bubbles.Count - 1; i >= 0; i--)
                if (!bubbles[i].Move(bubbles.Count - 1 - i))
                {
                    bubbles[i].Whole.gameObject.SetActive(false);
                    free.Add(bubbles[i]);
                    bubbles.RemoveAt(i);
                }
        }

        static void Build()
        {
            bubbles.Clear();
            free.Clear();
            showing = false;
            vr = Keys.Vr;
            int layer = Art.Layer;
            root = new GameObject(Art.Mark + "HUD");
            try
            {
                var c = root.AddComponent<Canvas>();
                if (vr)
                {
                    var eye = Camera.main;
                    if (eye == null)
                        throw new InvalidOperationException("no camera yet");
                    var ui = GameObject.Find("UserInterface");
                    var hud = ui == null ? null : ui.transform.Find("UnscaledUI/HudContent/HUD_UI 2");
                    Art.Layer = hud != null ? hud.gameObject.layer : 5;
                    c.renderMode = RenderMode.WorldSpace;
                    var r = root.GetComponent<RectTransform>();
                    r.SetParent(eye.transform, false);
                    r.sizeDelta = new Vector2(1400, 900);
                    const float far = 1.4f, unit = .00105f;
                    float scale = Mathf.Max(.0001f, eye.transform.lossyScale.x);
                    r.localPosition = new Vector3(0, 0, far / scale);
                    r.localScale = Vector3.one * (unit / scale);
                    front = new Material(Canvas.GetDefaultCanvasMaterial());
                    front.SetInt("unity_GUIZTestMode", 8);
                    front.renderQueue = 4000;
                    front.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                }
                else
                {
                    Art.Layer = 5;
                    UnityEngine.Object.DontDestroyOnLoad(root);
                    c.renderMode = RenderMode.ScreenSpaceOverlay;
                    var s = root.AddComponent<CanvasScaler>();
                    s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    s.referenceResolution = new Vector2(1920, 1080);
                    s.matchWidthOrHeight = .5f;
                }

                c.sortingOrder = 30000;
                root.layer = Art.Layer;
                top = Spot("Top", 1, vr ? -40 : -24);
                low = Spot("Bottom", 0, vr ? 110 : 96);
                BuildTop();
                Front(top);
                root.SetActive(false);
            }
            catch (Exception)
            {
                UnityEngine.Object.Destroy(root);
                root = null;
                throw;
            }
            finally
            {
                Art.Layer = layer;
            }
        }

        static RectTransform Spot(string name, float edge, float y)
        {
            var r = Art.Box(root.transform, name, 0, 0, 0, 0);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, edge);
            r.anchoredPosition = new Vector2(0, y);
            return r;
        }

        static RectTransform Middle(Transform to, string name, float x, float y, float w, float h)
        {
            var r = Art.Box(to, name, 0, 0, w, h);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x, y);
            return r;
        }

        static Image Face(RectTransform r, Sprite s, Color c, bool sliced)
        {
            var i = Art.Still(r);
            i.sprite = s;
            i.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            i.color = c;
            i.enabled = true;
            return i;
        }

        static void Front(Transform t)
        {
            if (!vr)
                return;
            foreach (var i in t.GetComponentsInChildren<Image>(true))
                i.material = front;
            foreach (var x in t.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                var m = x.fontMaterial;
                m.SetInt("unity_GUIZTestMode", 8);
                m.renderQueue = 4001;
            }
        }

        static float Smooth(float t)
        {
            t = 1 - Mathf.Clamp01(t);
            return 1 - t * t * t * t;
        }

        const float Opens = .5f, Closes = .3f, Swaps = .16f;
        static RectTransform frame;
        static CanvasGroup whole, words;
        static TextMeshProUGUI title, text;
        static Said now;
        static bool showing, closing, swapping, swapped;
        static float since, until, swap;

        static void BuildTop()
        {
            var f = Spec.HudFrame;
            frame = Middle(top, "Frame", 0, -f.H / 2, f.W, f.H);
            whole = frame.gameObject.AddComponent<CanvasGroup>();
            whole.interactable = whole.blocksRaycasts = false;
            var s = Art.Asset("frame");
            if (s != null)
                Face(frame, s, Color.white, false);
            else
                Art.Pane(Middle(frame, "Plain", 0, Spec.HudText.Y, Spec.HudText.W + 60, 130));
            var w = Middle(frame, "Words", 0, 0, f.W, f.H);
            words = w.gameObject.AddComponent<CanvasGroup>();
            title = Words(w, Spec.HudTitle, 22, false);
            text = Words(w, Spec.HudText, 27, true);
        }

        static TextMeshProUGUI Words(Transform to, Spot at, float size, bool wrap)
        {
            var r = Middle(to, "Line", at.X, at.Y, at.W, at.H);
            var t = Art.Text(r, "", 0, 0, at.W, at.H, size, Art.Hex(Spec.HudRed), TextAlignmentOptions.Center, false, wrap);
            t.enableAutoSizing = true;
            t.fontSizeMin = 13;
            t.fontSizeMax = size;
            return t;
        }

        static void Next()
        {
            if (said.Count == 0)
                return;
            float t = Time.unscaledTime;
            if (showing && !closing)
            {
                if (swapping || t < since + Opens + .7f)
                    return;
                swapping = true;
                swapped = false;
                swap = t;
                return;
            }

            if (showing)
                return;
            Put(said.Dequeue());
            showing = true;
            closing = swapping = false;
            since = t;
        }

        static void Put(Said s)
        {
            now = s;
            title.text = s.Title;
            text.text = s.Text;
            until = Time.unscaledTime + Settings.HudStay.Value + Mathf.Max(0, s.Text.Length - 40) * .04f;
            if (s.Title != "MONO")
                Chime.Play("note");
        }

        static void Top()
        {
            if (!showing)
            {
                whole.alpha = 0;
                return;
            }

            float t = Time.unscaledTime;
            if (swapping)
            {
                float k = (t - swap) / Swaps;
                if (k >= 1 && !swapped)
                {
                    swapped = true;
                    if (said.Count > 0)
                        Put(said.Dequeue());
                }

                if (k >= 2)
                {
                    swapping = false;
                    since = t - Opens;
                }

                whole.alpha = 1;
                frame.localScale = Vector3.one;
                words.alpha = k < 1 ? 1 - k : Mathf.Clamp01(k - 1);
                return;
            }

            if (!closing && t > until)
            {
                closing = true;
                since = t;
            }

            float a = (t - since) / (closing ? Closes : Opens);
            if (closing)
            {
                if (a >= 1)
                {
                    showing = false;
                    whole.alpha = 0;
                    return;
                }

                whole.alpha = 1 - a;
                frame.localScale = new Vector3(1 - .12f * a * a, 1 - .06f * a * a, 1);
                return;
            }

            float o = Smooth(a);
            whole.alpha = Mathf.Clamp01(a * 2.5f);
            frame.localScale = new Vector3(.55f + .45f * o, .8f + .2f * o, 1);
            words.alpha = Mathf.Clamp01((t - since - .16f) / .25f);
        }

        static void More()
        {
            float t = Time.unscaledTime;
            if (went.Count == 0 || t < nextBubble || bubbles.Count >= Most && went.Count <= Most)
                return;
            Went w;
            if (went.Count > Most)
            {
                int came = 0, left = 0;
                foreach (var x in went)
                    if (x.Came)
                        came++;
                    else
                        left++;
                bool more = came >= left;
                int rest = more ? left : came;
                w = Many(more ? came : left, more);
                went.Clear();
                if (rest > 0)
                    went.Enqueue(Many(rest, !more));
            }
            else
                w = went.Dequeue();

            nextBubble = t + .35f;
            Bubble b;
            if (free.Count > 0)
            {
                b = free[free.Count - 1];
                free.RemoveAt(free.Count - 1);
            }
            else
            {
                int layer = Art.Layer;
                Art.Layer = root.layer;
                try
                {
                    b = new Bubble();
                    Front(b.Whole);
                }
                finally
                {
                    Art.Layer = layer;
                }
            }

            root.SetActive(true);
            b.Start(w.Name, w.Came);
            Chime.Play(w.Came ? "join" : "leave", bubbles.Count == 0 ? 1 : .5f);
            bubbles.Add(b);
            if (bubbles.Count > Most)
                bubbles[0].Hurry();
        }

        static Went Many(int n, bool came)
        {
            return new Went { Name = n + (n == 1 ? " person" : " people"), Came = came };
        }

        static Sprite soft;

        static Sprite Soft()
        {
            if (soft != null)
                return soft;
            const int n = 64;
            var b = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + .5f) / n * 2 - 1, dy = (y + .5f) / n * 2 - 1;
                float a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy));
                int i = (y * n + x) * 4;
                b[i] = b[i + 1] = b[i + 2] = 255;
                b[i + 3] = (byte)(a * a * 255);
            }

            return soft = Art.Drawn(b, n, n, 0, Art.Mark + "light");
        }

        sealed class Bubble
        {
            const float High = Spec.BubbleH, Apart = 12, Open = .45f, Shut = .32f, Lap = 1.9f;
            const string EdgeOut = "33334a";
            internal readonly RectTransform Whole;
            readonly CanvasGroup all, inner;
            readonly Image pane, sign, glow, core;
            readonly TextMeshProUGUI name, what;
            readonly RectTransform[] tail = new RectTransform[Comet.Pieces];
            readonly Image[] lights = new Image[Comet.Pieces];
            readonly RectTransform signAt, inside;
            float wide, born, since, until, y;
            bool came, closing, placed;

            internal Bubble()
            {
                Whole = Middle(low, "Bubble", 0, 0, High, High);
                all = Whole.gameObject.AddComponent<CanvasGroup>();
                all.interactable = all.blocksRaycasts = false;
                pane = Face(Whole, null, new Color(1, 1, 1, .93f), true);
                glow = Face(Middle(Whole, "Glow", 0, 0, 44, 44), Soft(), Color.white, false);
                var bar = Art.Shape(2, 0);
                for (int i = Comet.Pieces - 1; i >= 0; i--)
                {
                    tail[i] = Middle(Whole, "Tail", 0, 0, 8, 4);
                    lights[i] = Face(tail[i], bar, Color.white, true);
                }

                core = Face(Middle(Whole, "Core", 0, 0, 13, 13), Soft(), Color.white, false);
                inside = Middle(Whole, "Inside", 0, 0, High, High);
                inner = inside.gameObject.AddComponent<CanvasGroup>();
                signAt = Middle(inside, "Sign", 0, 0, 38, 38);
                sign = Face(signAt, Art.Icon("mono"), Art.Accent, false);
                name = Art.Text(inside, "", 0, 0, 10, High, 21, Color.white, TextAlignmentOptions.Left, true);
                what = Art.Text(inside, "", 0, 0, 10, High, 18, Color.white);
            }

            internal void Start(string who, bool here)
            {
                came = here;
                closing = placed = false;
                born = since = Time.unscaledTime;
                until = since + Settings.HudStay.Value;
                Whole.gameObject.SetActive(true);
                pane.sprite = Art.Panel(Spec.PillTop, Spec.PillLow, came ? Spec.Rim : EdgeOut, High / 2);
                sign.color = came ? Art.Accent : Art.Hex("6c6c7c");
                name.text = Text.OneLine(who, 28);
                what.text = came ? "joined" : "left";
                what.color = came ? Art.Hex(Spec.Soft) : Art.Hex("9a9aa8");
                float a = Mathf.Ceil(name.preferredWidth) + 2, b = Mathf.Ceil(what.preferredWidth) + 2;
                const float left = 16, sign_ = 38, gap = 11, right = 26;
                wide = left + sign_ + gap + a + gap + b + right;
                inside.sizeDelta = new Vector2(wide, High);
                signAt.anchoredPosition = new Vector2(left + sign_ / 2 - wide / 2, 0);
                Side(name.rectTransform, left + sign_ + gap, a);
                Side(what.rectTransform, left + sign_ + gap + a + gap, b);
                var c = new float[3];
                var edge = Paint.Hex(came ? Spec.Rim : EdgeOut);
                for (int i = 0; i < tail.Length; i++)
                {
                    float thick;
                    Comet.Piece(i, came, edge, out thick, c);
                    lights[i].color = new Color(c[0], c[1], c[2], 1);
                    tail[i].sizeDelta = new Vector2(Comet.Step + 2.4f, thick);
                }

                glow.color = came ? new Color(Art.Accent.r, Art.Accent.g, Art.Accent.b, .9f) : new Color(.7f, .7f, .8f, .5f);
                Fly(0, High);
            }

            static void Side(RectTransform r, float x, float w)
            {
                r.anchoredPosition = new Vector2(x, r.anchoredPosition.y);
                r.sizeDelta = new Vector2(w, r.sizeDelta.y);
            }

            internal void Hurry()
            {
                until = Mathf.Min(until, Time.unscaledTime);
            }

            void Fly(float t, float w)
            {
                float high = High - Comet.Rim;
                w -= Comet.Rim;
                float way = came ? 1 : -1, round = Comet.Around(w, high), head = round * t / Lap;
                for (int i = 0; i < tail.Length; i++)
                {
                    float x, h, turn;
                    bool fits = (i + 4) * Comet.Step < round;
                    if (lights[i].enabled != fits)
                        lights[i].enabled = fits;
                    if (!fits)
                        continue;
                    Comet.At(way * (head - i * Comet.Step), w, high, out x, out h, out turn);
                    tail[i].anchoredPosition = new Vector2(x, h);
                    tail[i].localEulerAngles = new Vector3(0, 0, turn);
                    if (i == 0)
                        glow.rectTransform.anchoredPosition = core.rectTransform.anchoredPosition = new Vector2(x, h);
                }
            }

            internal bool Move(int place)
            {
                float t = Time.unscaledTime, to = High / 2 + place * (High + Apart);
                y = placed ? Mathf.Lerp(y, to, 1 - Mathf.Exp(-12 * Time.unscaledDeltaTime)) : to;
                placed = true;
                Whole.anchoredPosition = new Vector2(0, y);
                if (!closing && t > until)
                {
                    closing = true;
                    since = t;
                }

                float a = (t - since) / (closing ? Shut : Open);
                if (closing && a >= 1)
                    return false;
                float open = closing ? 1 - a * a : Smooth(a), w = Mathf.Lerp(High, wide, open);
                Whole.sizeDelta = new Vector2(w, High);
                all.alpha = closing ? Mathf.Clamp01(2 * (1 - a)) : Mathf.Clamp01(a * 3);
                inner.alpha = closing ? Mathf.Clamp01(1 - a * 3) : Mathf.Clamp01((t - since - .18f) / .22f);
                Fly(t - born, w);
                float s = closing ? 1 : Smooth((t - born - .12f) / .4f);
                signAt.localEulerAngles = new Vector3(0, 0, (came ? 90 : -90) * (1 - s));
                signAt.localScale = new Vector3(s, s, 1);
                return true;
            }
        }
    }
}
