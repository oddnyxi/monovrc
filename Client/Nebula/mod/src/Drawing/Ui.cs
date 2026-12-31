// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace NebulaLoader
{
    static class Ui
    {
        internal const string Mark = "Nebula ";
        internal static TMP_FontAsset Font;
        internal static int Layer;
        static readonly Dictionary<string, Sprite> shapes = new Dictionary<string, Sprite>();

        internal static Color C(string hex, float a = 1)
        {
            var c = Paint.Hex(hex);
            return new Color(c[0], c[1], c[2], a);
        }

        internal static readonly Color Back = C(Paint.Window);
        internal static readonly Color Bar = C(Paint.Bar);
        internal static readonly Color Card = C(Paint.Card);
        internal static readonly Color Over = C(Paint.Over);
        internal static readonly Color Rule1 = C(Paint.Line);
        internal static readonly Color Edge2 = C(Paint.Edge);
        internal static readonly Color Dim = C(Paint.Dim1);
        internal static readonly Color Bright = Color.white;

        static bool Same(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < .003f && Mathf.Abs(a.g - b.g) < .003f && Mathf.Abs(a.b - b.b) < .003f;
        }

        internal const float Pane = .93f, Part = .5f;

        internal static Color Thin(Color c, float a = Part)
        {
            return new Color(c.r, c.g, c.b, a);
        }

        static void Rest(Button b)
        {
            bool up = b.targetGraphic != null && Same(b.targetGraphic.color, Edge2);
            Color lit = up ? Edge2 : Over, calm = up ? Over : Card;
            var r = Paint.Ratio(new[] { lit.r, lit.g, lit.b }, new[] { calm.r, calm.g, calm.b });
            var c = b.colors;
            c.normalColor = c.selectedColor = new Color(r[0], r[1], r[2], 1);
            b.colors = c;
        }

        internal static RectTransform Box(Transform to, string name, float x, float y, float w, float h)
        {
            var o = new GameObject(Mark + name);
            o.layer = Layer;
            var r = o.AddComponent<RectTransform>();
            r.SetParent(to, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        internal static Sprite Shape(float radius, bool ring)
        {
            return Shape(radius, ring ? 3 : 0);
        }

        internal static Sprite Shape(float radius, int ring)
        {
            string k = radius + "o" + ring;
            Sprite s;
            if (shapes.TryGetValue(k, out s) && s != null)
                return s;
            int n = (int)(radius * 4) + 8;
            var b = Paint.Rounded(n, radius * 2, ring);
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            Theme.Put(t, b);
            float e = radius * 2 + 1;
            s = Sprite.CreateSprite(
                t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 200, 0, SpriteMeshType.FullRect,
                new Vector4(e, e, e, e), false);
            s.name = "Nebula shape";
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return shapes[k] = s;
        }

        internal static Image Hang(RectTransform r, float radius, Color c, bool line = false)
        {
            string k = radius + "h" + line;
            Sprite s;
            if (!shapes.TryGetValue(k, out s) || s == null)
            {
                int n = (int)(radius * 4) + 72;
                var b = Paint.Hanging(n, radius * 2, line ? 4 : 0);
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                Theme.Put(t, b);
                float e = radius * 2 + 1;
                s = Sprite.CreateSprite(
                    t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 200, 0, SpriteMeshType.FullRect,
                    new Vector4(e, e, e, e), false);
                s.name = "Nebula shape";
                s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                shapes[k] = s;
            }

            var i = r.gameObject.AddComponent<Image>();
            i.sprite = s;
            i.type = Image.Type.Sliced;
            i.color = c;
            i.raycastTarget = false;
            return i;
        }

        internal static void Stretch(RectTransform r, float grow = 0)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = new Vector2(2 * grow, 2 * grow);
        }

        static Sprite Disc()
        {
            Sprite s;
            if (shapes.TryGetValue("disc", out s) && s != null)
                return s;
            const int n = 128;
            s = Theme.Picture(Paint.Rounded(n, n / 2f, 0), n, n);
            s.name = "Nebula shape";
            return shapes["disc"] = s;
        }

        internal static Image Fill(RectTransform r, float radius, Color c, bool ring = false, bool hit = false)
        {
            var i = r.gameObject.AddComponent<Image>();
            bool disc = !ring && r.sizeDelta.x == r.sizeDelta.y && r.sizeDelta.x == radius * 2;
            i.sprite = disc ? Disc() : Shape(radius, ring);
            i.type = disc ? Image.Type.Simple : Image.Type.Sliced;
            i.color = c;
            i.raycastTarget = hit;
            return i;
        }

        internal static Image Ring(Transform to, float w, float h, float radius, Color c, int thick = 6)
        {
            var i = Fill(Box(to, "Ring", 0, 0, w, h), radius, c);
            i.sprite = Shape(radius, thick);
            return i;
        }

        internal static RectTransform Panel(
            Transform to, string name, float x, float y, float w, float h, float radius = 10, bool hit = false)
        {
            var r = Box(to, name, x, y, w, h);
            Fill(r, radius, Card, false, hit);
            return r;
        }

        internal static TextMeshProUGUI Text(
            Transform to, string s, float x, float y, float w, float h, float size, Color c,
            TextAlignmentOptions how = TextAlignmentOptions.Left, bool bold = false, bool wrap = false)
        {
            float line = size * 1.5f;
            if (!wrap && h < line)
            {
                if (how != TextAlignmentOptions.TopLeft && how != TextAlignmentOptions.TopRight)
                    y -= (line - h) / 2;
                h = line;
            }

            var r = Box(to, "Text", x, y, w, h);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            if (Font != null)
                t.font = Font;
            t.richText = false;
            t.raycastTarget = false;
            t.enableWordWrapping = wrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.fontSize = size;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.alignment = how;
            t.color = c;
            t.text = s;
            return t;
        }

        internal static OldText Words(
            Transform to, string s, float x, float y, float w, float h, int size, Color c,
            TextAnchor how = TextAnchor.MiddleLeft, bool bold = false)
        {
            var r = Box(to, "Words", x, y, w, h);
            var t = r.gameObject.AddComponent<OldText>();
            if (Theme.Plain != null)
                t.font = Theme.Plain;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.fontSize = size;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = how;
            t.color = c;
            t.text = s;
            return t;
        }

        internal static OldText Cut(OldText t, float w)
        {
            var s = t.text ?? "";
            if (s == "" || t.preferredWidth <= w)
                return t;
            int lo = 0, hi = s.Length;
            while (lo < hi)
            {
                int m = (lo + hi + 1) / 2;
                t.text = s.Substring(0, m).TrimEnd() + "\u2026";
                if (t.preferredWidth <= w)
                    lo = m;
                else
                    hi = m - 1;
            }

            t.text = s.Substring(0, lo).TrimEnd() + "\u2026";
            return t;
        }

        internal static OldText Line(
            Transform to, string s, float x, float y, float w, float h, int size, Color c,
            TextAnchor how = TextAnchor.MiddleLeft, bool bold = false)
        {
            return Cut(Words(to, s, x, y, w, h, size, c, how, bold), w);
        }

        internal static float Lines(Transform to, string s, float x, float y, float w, float most, int size, Color c)
        {
            var t = Words(to, s, x, y, w, most, size, c, TextAnchor.UpperLeft);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            float h = Math.Min(most, t.preferredHeight + 2);
            t.GetComponent<RectTransform>().sizeDelta = new Vector2(w, h);
            return h;
        }

        internal static Image Icon(Transform to, string name, float x, float y, float size, Color c)
        {
            var r = Box(to, "Icon", x, y, size, size);
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = Menu.Icon(name);
            i.color = c;
            i.raycastTarget = false;
            return i;
        }

        internal static void Portrait(Transform to, float x, float y, float size, string name, string link)
        {
            var r = Box(to, "Face", x, y, size, size);
            var i = Fill(r, size / 2, Edge2);
            var t = Words(
                r, string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant(), 0, 0, size, size,
                (int)(size * .42f), Bright, TextAnchor.MiddleCenter, true);
            Follow(i, t, () => link);
        }

        static void Follow(Image picture, Graphic letter, Func<string> link)
        {
            var m = new Mugged { I = picture, T = letter, Link = link };
            if (!Dress(m))
                mugs.Add(m);
        }

        sealed class Mugged
        {
            internal Image I;
            internal Graphic T;
            internal Func<string> Link;
        }

        static readonly List<Mugged> mugs = new List<Mugged>();

        internal static void Mug(
            Transform to, float x, float y, float size, string name, string rank, Func<string> link)
        {
            var r = Box(to, "Face", x, y, size, size);
            var c = C(Paint.Rank(rank));
            var i = Fill(r, size / 2, new Color(c.r * .45f, c.g * .45f, c.b * .45f, 1));
            var t = Text(
                r, string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant(), 0, 0, size, size,
                size * .44f, Bright, TextAlignmentOptions.Center, true);
            Follow(i, t, link);
        }

        static bool Dress(Mugged m)
        {
            var l = m.Link();
            if (string.IsNullOrEmpty(l))
                return false;
            var s = Faces.Of(l);
            if (s == null)
                return false;
            m.I.sprite = s;
            m.I.type = Image.Type.Simple;
            m.I.color = Color.white;
            m.T.gameObject.SetActive(false);
            return true;
        }

        internal static void Mugs()
        {
            for (int i = mugs.Count - 1; i >= 0; i--)
                if (mugs[i].I == null || Dress(mugs[i]))
                    mugs.RemoveAt(i);
        }

        internal static T Accent<T>(T g, float a = 1)
            where T : Graphic
        {
            var c = Theme.Colour;
            c.a = a;
            g.color = c;
            return g;
        }

        internal static Color OnAccent
        {
            get
            {
                return Paint.Bright(Theme.Accent) ? Back : Color.white;
            }
        }

        internal static T Ink<T>(T g)
            where T : Graphic
        {
            g.color = OnAccent;
            return g;
        }

        internal static void Lit(Button b)
        {
            var c = b.colors;
            c.normalColor = c.selectedColor = new Color(.9f, .9f, .9f, 1);
            b.colors = c;
        }

        internal static void Main(RectTransform button, string words, float w, float h, int size)
        {
            Accent(button.GetComponent<Image>());
            var b = button.GetComponent<Button>();
            var c = b.colors;
            c.normalColor = c.selectedColor = new Color(.9f, .9f, .9f, 1);
            b.colors = c;
            Ink(Words(button, words, 0, 0, w, h, size, Bright, TextAnchor.MiddleCenter, true));
        }

        internal static Button Click(RectTransform r, Image face, string what, Action act, bool quiet = false)
        {
            var b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = face;
            face.raycastTarget = true;
            try
            {
                var c = b.colors;
                c.highlightedColor = Color.white;
                c.normalColor = c.selectedColor = quiet ? new Color(1, 1, 1, 0) : new Color(.7f, .7f, .7f, 1);
                c.pressedColor = new Color(.7f, .7f, .7f, 1);
                c.colorMultiplier = 1;
                c.fadeDuration = .06f;
                b.colors = c;
            }
            catch (Exception)
            {
            }

            if (!quiet && Same(face.color, Over))
                Rest(b);
            b.onClick.AddListener(new Action(() => Menu.Guard(what, act)));
            return b;
        }

        internal static RectTransform Press(
            Transform to, string what, float x, float y, float w, float h, Action act, float radius = 10)
        {
            var r = Box(to, "Button", x, y, w, h);
            var f = Fill(r, radius, Over);
            Click(r, f, what, act);
            return r;
        }

        internal static RectTransform Raise(RectTransform r)
        {
            r.GetComponent<Image>().color = Edge2;
            var b = r.GetComponent<Button>();
            var c = b.colors;
            c.normalColor = c.selectedColor = new Color(.82f, .82f, .82f, 1);
            b.colors = c;
            return r;
        }

        internal static RectTransform Square(
            Transform to, string what, float x, float y, float w, float h, Action act, float radius = 18)
        {
            var r = Press(to, what, x, y, w, h, act, radius);
            r.GetComponent<Image>().color = Thin(Edge2);
            Rest(r.GetComponent<Button>());
            Ring(r, w, h, radius, Edge2, 4);
            return r;
        }

        internal static RectTransform Flat(Transform to, string name, float x, float y, float w, float h)
        {
            var r = Box(to, name, x, y, w, h);
            Fill(r, 18, Thin(Card));
            return r;
        }

        internal static Image Glow(Transform to, string name, float x, float y, float size)
        {
            return Accent(Icon(to, name, x, y, size, Bright));
        }

        internal static RectTransform Tile(
            Transform to, string text, string icon, float x, float y, float w, float h, Action act, bool more = false)
        {
            var r = Square(to, text, x, y, w, h, act);
            if (more)
                Corner(r, w - 36, 14, 22);
            Glow(r, icon, w / 2 - 34, h / 2 - 54, 68);
            Accent(Text(r, text, 6, h - 54, w - 12, 36, 23, Bright, TextAlignmentOptions.Center, true));
            return r;
        }

        static void Corner(Transform to, float x, float y, float size)
        {
            Sprite s;
            const int n = 48;
            if (!shapes.TryGetValue("corner", out s) || s == null)
            {
                var b = new byte[n * n * 4];
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        int k = (j * n + i) * 4;
                        b[k] = b[k + 1] = b[k + 2] = 255;
                        b[k + 3] = (byte)(255 * Mathf.Min(1, Mathf.Max(0, i + j - n + 1.5f)));
                    }

                s = Theme.Picture(b, n, n);
                s.name = "Nebula shape";
                shapes["corner"] = s;
            }

            var g = Box(to, "Corner", x, y, size, size).gameObject.AddComponent<Image>();
            g.sprite = s;
            g.raycastTarget = false;
            Accent(g);
        }

        internal static RectTransform Wide(
            Transform to, string text, string about, string icon, float x, float y, float w, float h, Action act,
            bool more = false)
        {
            var r = Square(to, text, x, y, w, h, act);
            if (more)
                Corner(r, w - 32, 12, 18);
            Glow(r, icon, 24, h / 2 - 21, 42);
            if (string.IsNullOrEmpty(about))
                Text(r, text, 88, 0, w - 104, h, 24, Bright, TextAlignmentOptions.Left, true);
            else
            {
                Text(r, text, 88, h / 2 - 37, w - 104, 34, 24, Bright, TextAlignmentOptions.Left, true);
                var t = Text(r, about, 88, h / 2, w - 104, 42, 17, Dim, TextAlignmentOptions.TopLeft, false, true);
                t.lineSpacing = -12;
                t.overflowMode = TextOverflowModes.Overflow;
            }

            return r;
        }

        internal static Switch Row(
            RectTransform card, float y, float w, string text, string about, Func<bool> get, Action<bool> set)
        {
            if (y > 0)
                Rule(card, y, w);
            var r = Box(card, "Row", 0, y, w, 84);
            var face = Fill(Box(r, "Glow", 8, 6, w - 16, 72), 14, Over);
            Text(r, text, 28, 10, w - 170, 36, 25, Bright);
            Text(r, about, 28, 43, w - 170, 30, 18, Dim);
            var s = Knob(r, w - 104, 22, get);
            Click(r, face, text, () =>
            {
                set(!get());
                s.Tick();
            }, true);
            return s;
        }

        internal static Switch Knob(RectTransform r, float x, float y, Func<bool> get)
        {
            var track = Box(r, "Track", x, y, 72, 40);
            var ti = Fill(track, 20, Edge2);
            var knob = Box(track, "Knob", 5, 5, 30, 30);
            var s = new Switch { Get = get, Track = ti, Knob = knob, Dot = Fill(knob, 15, Bright) };
            s.Show(get());
            return s;
        }

        internal static void Rule(RectTransform card, float y, float w)
        {
            var i = Box(card, "Rule", 28, y, w - 56, 1.5f).gameObject.AddComponent<Image>();
            i.color = Rule1;
            i.raycastTarget = false;
        }

        internal static Slider Drag(
            RectTransform card, float y, float w, string text, float min, float max, float now, Func<float, string> say,
            Action<float> set)
        {
            if (y > 0)
                Rule(card, y, w);
            Text(card, text, 28, y + 14, 500, 36, 25, Bright);
            var value = Accent(
                Text(card, say(now), w - 328, y + 14, 300, 36, 24, Bright, TextAlignmentOptions.Right, true));
            return Groove(card, 28, y + 56, w - 56, min, max, now, Card, v =>
            {
                value.text = say(v);
                Menu.Guard(text, () => set(v));
            });
        }

        internal static Slider Groove(
            RectTransform to, float x, float y, float w, float min, float max, float now, Color under, Action<float> set)
        {
            var r = Box(to, "Slider", x, y, w, 32);
            Fill(r, 16, new Color(0, 0, 0, 0), false, true);
            var line = Box(r, "Groove", 0, 12, w, 8);
            Fill(line, 4, Edge2);
            var area = Box(r, "Area", 0, 12, w, 8);
            var fill = Box(area, "Filled", 0, 0, 0, 0);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0, 1);
            fill.sizeDelta = new Vector2(10, 0);
            Accent(Fill(fill, 4, Bright));
            var way = Box(r, "Way", 16, 0, w - 32, 32);
            var knob = Box(way, "Knob", 0, 0, 28, 0);
            knob.pivot = new Vector2(.5f, .5f);
            knob.anchorMin = Vector2.zero;
            knob.anchorMax = new Vector2(0, 1);
            knob.anchoredPosition = Vector2.zero;
            knob.sizeDelta = new Vector2(32, 0);
            Fill(knob, 16, under);
            var core = Box(knob, "Core", 4, 4, 24, 24);
            var ki = Fill(core, 12, Bright, false, true);
            var s = r.gameObject.AddComponent<Slider>();
            s.fillRect = fill;
            s.handleRect = knob;
            s.targetGraphic = ki;
            s.wholeNumbers = false;
            s.minValue = min;
            s.maxValue = max;
            s.value = now;
            s.onValueChanged.AddListener(new Action<float>(set));
            return s;
        }
    }

    sealed class Switch
    {
        internal Func<bool> Get;
        internal Image Track, Dot;
        internal RectTransform Knob;
        int shown = -1;
        Color was;

        internal bool Gone
        {
            get
            {
                return Track == null;
            }
        }

        internal void Tick()
        {
            bool v = Get();
            if (shown != (v ? 1 : 0) || v && was != Theme.Colour)
                Show(v);
        }

        internal void Show(bool v)
        {
            shown = v ? 1 : 0;
            was = Theme.Colour;
            Track.color = v ? was : Ui.Edge2;
            Knob.anchoredPosition = new Vector2(v ? 37 : 5, -5);
            Dot.color = v ? Ui.OnAccent : Ui.Dim;
        }
    }
}
