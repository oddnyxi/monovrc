// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

namespace MonoVRC
{
    static class Art
    {
        internal const string Mark = "MonoVRC ";
        internal const string CardName = "MonoVRC card";

        internal static readonly Color Bright = Hex(Spec.Bright), Dim = Hex(Spec.Dim);
        internal static Color Accent = Hex(Spec.Accent), Low = Hex(Spec.Low), Card = Hex(Spec.Card), Edge = Hex(Spec.Edge);

        internal static void Mix()
        {
            Accent = Hex(Spec.Accent);
            Low = Hex(Spec.Low);
            Card = Hex(Spec.Card);
            Edge = Hex(Spec.Edge);
        }

        internal static TMP_FontAsset Font;
        internal static int Layer;

        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        internal static Color Hex(string h)
        {
            var c = Paint.Hex(h);
            return new Color(c[0], c[1], c[2], 1);
        }

        static Sprite Made(string key, Func<Sprite> make)
        {
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null)
                return s;
            return cache[key] = make();
        }

        static readonly Dictionary<string, string> spare = new Dictionary<string, string>
        {
            { "avatar", "shirt" }, { "history", "clock" }, { "logs", "say" }
        };

        internal static Sprite Asset(string name)
        {
            Sprite had;
            var key = "asset " + name;
            if (cache.TryGetValue(key, out had) && (had != null || missing.Contains(name)))
                return had;
            Sprite s = null;
            try
            {
                using (var r = typeof(Art).Assembly.GetManifestResourceStream("art." + name))
                    if (r != null)
                    {
                        var b = new byte[r.Length];
                        int at = 0, n;
                        while (at < b.Length && (n = r.Read(b, at, b.Length - at)) > 0)
                            at += n;
                        var t = new Texture2D(2, 2, TextureFormat.RGBA32, name == "ring");
                        if (!ImageConversion.LoadImage(t, b))
                            throw new InvalidOperationException("the game can't read it");
                        t.wrapMode = TextureWrapMode.Clamp;
                        t.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                        if (name == "frame" || name == "logo")
                            Coloured(t, name == "logo");
                        s = Sprite.Create(
                            t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect,
                            Vector4.zero, false);
                        s.name = Mark + "asset " + name;
                        s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                    }
            }
            catch (Exception e)
            {
                s = null;
                MelonLoader.MelonLogger.Warning("Picture " + name + " wasn't loaded, so a drawn one is used: " + e.Message);
            }

            if (s == null)
                missing.Add(name);
            return cache[key] = s;
        }

        static void Coloured(Texture2D t, bool sign)
        {
            var from = Dots(t);
            Func<byte[]> make = () => sign ? Palette.Sign(from) : Palette.Frame(from);
            if (!Palette.Usual)
                Put(t, make());
            Dye.Keep(t, make);
        }

        internal static byte[] Dots(Texture2D t)
        {
            Color32[] px = t.GetPixels32();
            var b = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++)
            {
                b[i * 4] = px[i].r;
                b[i * 4 + 1] = px[i].g;
                b[i * 4 + 2] = px[i].b;
                b[i * 4 + 3] = px[i].a;
            }

            return b;
        }

        static readonly HashSet<string> missing = new HashSet<string>();

        internal static Sprite Icon(string name)
        {
            var had = Asset(name);
            if (had != null)
                return had;
            string other;
            if (spare.TryGetValue(name, out other))
                name = other;
            return Made("icon " + name, () =>
            {
                const int n = 128;
                var a = Icons.Draw(name, n);
                var b = new byte[a.Length * 4];
                for (int i = 0; i < a.Length; i++)
                {
                    b[i * 4] = b[i * 4 + 1] = b[i * 4 + 2] = 255;
                    b[i * 4 + 3] = (byte)(a[i] * 255);
                }

                return Picture(b, n, 0, Mark + "icon " + name);
            });
        }

        internal static Sprite Shape(float radius, int ring)
        {
            return Made("shape " + radius + "/" + ring, () =>
            {
                int n = (int)(radius * 4) + 8;
                return Picture(Paint.Rounded(n, radius * 2, ring), n, radius * 2 + 1, Mark + "shape");
            });
        }

        static Sprite Hanging(float radius)
        {
            return Made("hanging " + radius, () =>
            {
                int n = (int)(radius * 4) + 72;
                return Picture(Paint.Hanging(n, radius * 2), n, radius * 2 + 1, Mark + "shape");
            });
        }

        internal static Sprite Panel(string top, string bottom, string edge, float radius)
        {
            return Made(top + bottom + edge + radius, () =>
            {
                int n = (int)(radius * 4) + 32;
                var p = new Coat { Top = top, Bottom = bottom, Edge = edge, Radius = radius };
                Func<byte[]> make = () => Paint.Panel(n, radius * 2, 7, p.Top, p.Bottom, p.Edge);
                var s = Picture(make(), n, radius * 2 + 3, CardName);
                coats.Add(p);
                Dye.Keep(s.texture, make);
                return s;
            });
        }

        sealed class Coat
        {
            internal string Top, Bottom, Edge;
            internal float Radius;

            internal string Key
            {
                get { return Top + Bottom + Edge + Radius; }
            }
        }

        static readonly List<Coat> coats = new List<Coat>();

        internal static void Renamed(Dictionary<string, string> names)
        {
            Func<string, string> now = h => names.ContainsKey(h) ? names[h] : h;
            var moved = new Dictionary<string, Sprite>();
            foreach (var p in coats)
            {
                Sprite s;
                var was = p.Key;
                p.Top = now(p.Top);
                p.Bottom = now(p.Bottom);
                p.Edge = now(p.Edge);
                if (!cache.TryGetValue(was, out s))
                    continue;
                cache.Remove(was);
                moved[p.Key] = s;
            }

            foreach (var m in moved)
                cache[m.Key] = m.Value;
        }

        static Sprite Backdrop()
        {
            return Made("backdrop", () =>
            {
                const int n = 1024;
                bool curls = Asset("ornament") == null;
                Func<byte[]> make = () => Paint.Backdrop(n, curls);
                var s = Picture(make(), n, 0, Mark + "backdrop");
                Dye.Keep(s.texture, make);
                return s;
            });
        }

        internal static void Put(Texture2D t, byte[] b)
        {
            var px = new Color32[b.Length / 4];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32(b[i * 4], b[i * 4 + 1], b[i * 4 + 2], b[i * 4 + 3]);
            t.SetPixels32(px);
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            t.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        }

        static Sprite Picture(byte[] b, int n, float border, string name)
        {
            return Drawn(b, n, n, border, name);
        }

        internal static Sprite Pill(int w, int h)
        {
            return Made("pill " + w + "/" + h, () => Drawn(Paint.Pill(w, h), w, h, 0, Mark + "pill"));
        }

        internal static Sprite Drawn(byte[] b, int n, int m, float border, string name)
        {
            var t = new Texture2D(n, m, TextureFormat.RGBA32, false);
            Put(t, b);
            var s = Sprite.Create(
                t, new Rect(0, 0, n, m), new Vector2(.5f, .5f), border > 0 ? 200 : 100, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border), false);
            s.name = name;
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return s;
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

        internal static RectTransform Box(Transform to, string name, Spot s)
        {
            return Box(to, name, s.X, s.Y, s.W, s.H);
        }

        internal static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = Vector2.zero;
        }

        static Image Face(RectTransform r, Sprite s, Color c, bool hit, bool sliced = true)
        {
            var i = r.gameObject.AddComponent<Image>();
            i.sprite = s;
            i.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            i.color = c;
            i.raycastTarget = hit;
            return i;
        }

        internal static void Ring(RectTransform r, float radius, Color c)
        {
            Face(r, Shape(radius, 7), c, false);
        }

        internal static Image Still(RectTransform r)
        {
            var i = Face(r, null, Color.white, false, false);
            i.enabled = false;
            return i;
        }

        internal static Image Fill(RectTransform r, float radius, Color c, bool hit = false)
        {
            return Face(r, Shape(radius, 0), c, hit);
        }

        internal static Image Hang(RectTransform r, float radius, Color c)
        {
            return Face(r, Hanging(radius), c, false);
        }

        static Sprite Halves(string name, float high, Func<Texture2D> make)
        {
            return Made("halves " + name + high, () =>
            {
                var t = make();
                var s = Sprite.Create(
                    t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 100 * t.height / high, 0,
                    SpriteMeshType.FullRect, new Vector4(t.width / 2f, 0, t.width / 2f, 0), false);
                s.name = Mark + name;
                s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                return s;
            });
        }

        static Image Around(Transform after, string name, float over, Sprite s, Color c)
        {
            var r = Box(after.parent, name, 0, 0, 0, 0);
            Stretch(r);
            r.sizeDelta = new Vector2(2 * over, 2 * over);
            r.SetSiblingIndex(after.GetSiblingIndex() + 1);
            return Face(r, s, c, false);
        }

        internal static Image Ring(Transform after, float high)
        {
            const float whole = 484, hole = 410;
            float all = (high - 2) * whole / hole;
            return Around(after, "Ring", (all - high) / 2, Halves("ring", all, () =>
            {
                var had = Asset("ring");
                return had != null ? had.texture : Plain(Paint.Rounded(256, 128, 15), 256);
            }), Color.white);
        }

        internal static Image Ground(Transform after, float high)
        {
            return Around(after, "Ground", 0, Halves("ground", high, () => Plain(Paint.Rounded(128, 64, 0), 128)),
                Color.white);
        }

        internal static Image Rise(Transform after, float high)
        {
            return Around(after, "Rise", 0, Halves("rise", high, () => Plain(Paint.Rise(128), 128)), Color.white);
        }

        static Texture2D Plain(byte[] b, int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
            Put(t, b);
            return t;
        }

        internal static Image Pane(RectTransform r, bool hit = false)
        {
            return Face(r, Panel(Spec.Top, Spec.Deep, Spec.Edge, 12), Color.white, hit);
        }

        internal static void Back(RectTransform r)
        {
            Face(r, Backdrop(), Color.white, true, false);
        }

        internal static void Curls(RectTransform r)
        {
            var s = Asset("ornament");
            if (s == null)
                return;
            const float edge = 5;
            var o = Spec.Ornament;
            var clip = Box(r, "Clip", edge, edge, Spec.Size - 2 * edge, o.H);
            clip.gameObject.AddComponent<RectMask2D>();
            Face(Box(clip, "Ornament", o.X - edge, o.Y, o.W, o.H), s, Hex(Spec.Curl), false, false);
        }

        internal static Image Loose(Image i)
        {
            i.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return i;
        }

        internal static Image Picture(Transform to, string icon, float x, float y, float size, Color c)
        {
            return Face(Box(to, "Icon", x, y, size, size), Icon(icon), c, false, false);
        }

        internal static TextMeshProUGUI Text(Transform to, string s, float x, float y, float w, float h, float size,
            Color c, TextAlignmentOptions how = TextAlignmentOptions.Left, bool bold = false, bool wrap = false)
        {
            float line = size * 1.5f;
            if (!wrap && h < line)
            {
                if (how != TextAlignmentOptions.TopLeft)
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

        internal static TextMeshProUGUI Lines(Transform to, float x, float y, float w, float h, float size, Color c,
            TextAlignmentOptions how = TextAlignmentOptions.TopLeft)
        {
            var t = Text(to, "", x, y, w, h, size, c, how, false, true);
            t.richText = true;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        static void Click(RectTransform r, Image face, string what, Action act, Color calm, Color over)
        {
            var b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = face;
            face.raycastTarget = true;
            var c = b.colors;
            c.normalColor = c.selectedColor = calm;
            c.highlightedColor = over;
            c.pressedColor = Hex(Spec.Lit);
            c.colorMultiplier = 1;
            c.fadeDuration = .06f;
            b.colors = c;
            b.onClick.AddListener(new Action(() => Menu.Guard(what, act)));
        }

        internal static RectTransform Press(Transform to, string what, Spot s, Action act, float radius = 10)
        {
            var r = Box(to, what, s);
            Click(r, Fill(r, radius, Color.white), what, act, Card, Hex(Spec.Over));
            Face(Box(r, "Ring", 0, 0, s.W, s.H), Shape(radius, 7), Edge, false);
            return r;
        }

        internal static RectTransform Bare(Transform to, string what, string icon, Spot s, float size, Action act)
        {
            var r = Box(to, what, s);
            var none = Hex(Spec.Over);
            none.a = 0;
            Click(r, Fill(r, 12, Color.white), what, act, none, Hex(Spec.Over));
            if (icon != null)
                Picture(r, icon, (s.W - size) / 2, (s.H - size) / 2, size, Accent);
            return r;
        }

        internal static TextMeshProUGUI Word(Transform to, string what, Spot s, Action act, float size = 30)
        {
            var r = Press(to, what, s, act);
            var t = Text(r, what, 8, 4, s.W - 16, s.H - 8, size, Accent, TextAlignmentOptions.Center, true, true);
            t.enableAutoSizing = true;
            t.fontSizeMin = 14;
            t.fontSizeMax = size;
            t.lineSpacing = -20;
            return t;
        }

        internal static void Slide(Transform to, float x, float y, float w, float min, float max, float now,
            Action<float> set)
        {
            const float h = 44, grip = 14;
            var r = Box(to, "Slider", x, y, w, h);
            Fill(r, 12, Edge, true);
            var area = Box(r, "Area", 0, 0, w, h);
            var fill = Box(area, "Filled", 0, 0, 0, 0);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0, 1);
            fill.sizeDelta = Vector2.zero;
            Fill(fill, 12, Hex(Spec.Strong));
            var way = Box(r, "Way", grip / 2, 0, w - grip, h);
            var knob = Box(way, "Grip", 0, 0, 0, 0);
            knob.pivot = new Vector2(.5f, .5f);
            knob.anchorMin = Vector2.zero;
            knob.anchorMax = new Vector2(0, 1);
            knob.anchoredPosition = Vector2.zero;
            knob.sizeDelta = new Vector2(grip, 0);
            var face = Fill(knob, 7, Color.white, true);
            var s = r.gameObject.AddComponent<Slider>();
            s.fillRect = fill;
            s.handleRect = knob;
            s.targetGraphic = face;
            s.wholeNumbers = false;
            s.minValue = min;
            s.maxValue = max;
            s.value = now;
            s.onValueChanged.AddListener(new Action<float>(set));
        }
    }
}
