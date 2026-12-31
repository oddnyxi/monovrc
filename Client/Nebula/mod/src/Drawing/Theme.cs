// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace NebulaLoader
{
    static class Theme
    {
        sealed class Item
        {
            internal Graphic G;
            internal Image I;
            internal OldText O;
            internal Color Was, Set;
            internal bool Painted, Ours, Text, Main, Card, Big, Keep, Popup, Hidden, Plain, Red;
            internal int Size, Kind;
            internal float Scale;
            internal string Name;
            internal IntPtr From, Mine;
        }

        sealed class Place
        {
            internal GameObject O;
            internal bool Big;
            internal Func<int> Stamp;
            internal int Last;
            internal float Next;
            internal readonly List<Item> Live = new List<Item>();
        }

        static readonly List<Place> places = new List<Place>();
        static readonly Dictionary<IntPtr, Item> all = new Dictionary<IntPtr, Item>();

        static readonly Dictionary<IntPtr, Sprite>[] made =
        {
            new Dictionary<IntPtr, Sprite>(),
            new Dictionary<IntPtr, Sprite>(),
            new Dictionary<IntPtr, Sprite>(),
            new Dictionary<IntPtr, Sprite>()
        };

        static readonly HashSet<IntPtr> alone = new HashSet<IntPtr>();
        static readonly HashSet<IntPtr> gone = new HashSet<IntPtr>();
        static readonly float[] accent = Paint.Hex(Paint.Accent);
        static int half;
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        internal static Font Plain;

        internal static float[] Accent
        {
            get
            {
                return accent;
            }
        }

        internal const string Hex = Paint.Accent;

        internal static Color Colour
        {
            get
            {
                var a = Accent;
                return new Color(a[0], a[1], a[2], 1);
            }
        }

        static bool Same(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < .004f && Mathf.Abs(a.g - b.g) < .004f && Mathf.Abs(a.b - b.b) < .004f;
        }

        internal static void Watch(GameObject o, bool big, Func<int> stamp = null)
        {
            places.RemoveAll(p => p.O == null || p.O == o);
            places.Add(new Place { O = o, Big = big, Stamp = stamp });
        }

        internal static void Leave(Graphic g)
        {
            alone.Add(g.Pointer);
        }

        internal static void Hide(Graphic g)
        {
            if (g == null)
                return;
            gone.Add(g.Pointer);
            g.enabled = false;
        }

        internal static void LateTick()
        {
            half ^= 1;
            foreach (var p in places)
            {
                if (p.O == null || !p.O.activeInHierarchy)
                {
                    p.Next = 0;
                    p.Live.Clear();
                    continue;
                }

                int stamp = p.Stamp == null ? 0 : p.Stamp();
                if (Time.unscaledTime >= p.Next || stamp != p.Last)
                {
                    p.Last = stamp;
                    p.Next = Time.unscaledTime + .3f;
                    Gather(p);
                }

                clock.Reset();
                clock.Start();
                for (int i = half; i < p.Live.Count; i += 2)
                {
                    var x = p.Live[i];
                    if (x.G != null)
                        Do(x);
                }
            }
        }

        static void Gather(Place place)
        {
            var live = place.Live;
            live.Clear();
            if (place.Big)
                foreach (var s in place.O.GetComponentsInChildren<Selectable>(false))
                    Calm(s);
            foreach (var g in place.O.GetComponentsInChildren<Graphic>(false))
            {
                Item x;
                var p = g.Pointer;
                if (!all.TryGetValue(p, out x) || x.G == null)
                    all[p] = x = Meet(g, p, place.Big);
                if (x.Hidden)
                {
                    if (g.enabled)
                        g.enabled = false;
                }
                else if (!x.Ours)
                    live.Add(x);
            }

            clock.Reset();
            clock.Start();
            foreach (var x in live)
                if (!x.Painted)
                    Do(x);
            if (all.Count > 20000)
                all.Clear();
        }

        static Item Meet(Graphic g, IntPtr p, bool big)
        {
            var n = g.gameObject.name;
            var x = new Item
            {
                G = g,
                Name = n,
                Ours = n.StartsWith(Ui.Mark) || alone.Contains(p),
                Hidden = gone.Contains(p),
                Big = big
            };
            if (x.Ours || x.Hidden)
                return x;
            x.I = g.TryCast<Image>();
            if (x.I == null)
            {
                x.O = big ? g.TryCast<OldText>() : null;
                x.Text = x.O != null || g.TryCast<TMPro.TextMeshProUGUI>() != null;
            }

            x.Main = x.I != null
                ? n == "Fill" || big && n.ToLowerInvariant().StartsWith("checkmark")
                : !x.Text
                    && (
                        n == "Select"
                            || !big && n.StartsWith("Fill")
                            || big && (n == "On" || n.ToLowerInvariant().StartsWith("checkmark")));
            if (!big)
            {
                return x;
            }

            var s = g.GetComponent<Selectable>();
            x.Kind = s == null ? 0 : s.TryCast<Button>() != null || s.TryCast<Toggle>() != null ? 1 : 2;
            if (x.Kind == 1 && n.StartsWith("InputField"))
                x.Kind = 2;
            x.Keep = s != null && Own(s.colors.normalColor);
            for (var t = g.transform.parent; t != null && !x.Popup; t = t.parent)
                if (t.gameObject.name == "Popups")
                    x.Popup = true;
            if (x.Text && Page(g.transform))
                x.Red = Heading(g.transform, n) || Label(g.transform);
            if (x.Text)
                foreach (var h in g.gameObject.GetComponents<Shadow>())
                    if (Paint.Teal(h.effectColor.r, h.effectColor.g, h.effectColor.b))
                        h.enabled = false;
            if (x.O != null && Plain != null && x.O.font != null && x.O.font.name != Plain.name)
            {
                var was = x.O.font.name;
                x.Size = 1;
                x.Scale = was.StartsWith("Dosis") ? .82f : .93f;
                if (was.Contains("Bold") && n != "BodyText" && x.O.fontStyle == FontStyle.Normal)
                    x.O.fontStyle = FontStyle.Bold;
                x.O.font = Plain;
            }

            return x;
        }

        static bool Page(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                var n = t.gameObject.name;
                if (n == "Authentication" || n == "Popups")
                    return false;
                if (n == "Screens" || n == "Backdrop")
                    return true;
            }

            return false;
        }

        static bool Heading(Transform t, string n)
        {
            var up = t.parent;
            if (up == null)
                return false;
            if (n == "Text")
                return up.Find("TitlePanel") != null;
            if (!n.StartsWith("TitleText"))
                return false;
            up = up.parent;
            for (int i = 0; up != null && i < 2; up = up.parent, i++)
                if (up.GetComponent<Button>() != null)
                    return false;
            return true;
        }

        static bool Label(Transform t)
        {
            if (t.parent != null && t.parent.gameObject.name.StartsWith("InputField"))
                return false;
            bool on = false;
            for (int i = 0; t != null && i < 12; t = t.parent, i++)
            {
                if (i < 3 && t.GetComponent<Button>() != null)
                    on = true;
                if (t.GetComponent<ScrollRect>() != null)
                    return false;
            }

            return on;
        }

        static bool Own(Color c)
        {
            float max = Math.Max(c.r, Math.Max(c.g, c.b)), min = Math.Min(c.r, Math.Min(c.g, c.b));
            return max - min > .15f && !Paint.Teal(c.r, c.g, c.b) && !Paint.Yellow(c.r, c.g, c.b);
        }

        static readonly Color rest = new Color(.68f, .68f, .68f, 1);

        internal static void Calm(Selectable s)
        {
            var c = s.colors;
            var n = c.normalColor;
            if (Same(n, rest) || s.gameObject.name.StartsWith(Ui.Mark) || Own(n) || n.a < .5f)
                return;
            if (s.targetGraphic != null && alone.Contains(s.targetGraphic.Pointer))
                return;
            c.normalColor = rest;
            c.selectedColor = rest;
            c.highlightedColor = Color.white;
            c.pressedColor = new Color(.5f, .5f, .5f, 1);
            c.disabledColor = new Color(.45f, .45f, .45f, .5f);
            c.colorMultiplier = 1;
            s.colors = c;
        }

        static void Do(Item x)
        {
            if (x.Size > 0)
                Letters(x);
            if (x.I != null)
                Picture(x);
            var c = x.G.color;
            if (x.Painted && Same(c, x.Set) && !(x.Card && c.a < 1 && x.Big))
                return;
            if (!x.Painted && (x.Main || x.Red) && x.Set.a > 0)
                c = new Color(x.Was.r, x.Was.g, x.Was.b, c.a);
            x.Painted = true;
            x.Was = c;
            float r = c.r, g = c.g, b = c.b, a = c.a;
            if (x.Card)
            {
                r = g = b = 1;
                if (x.Big)
                    a = 1;
            }
            else if (x.Main)
            {
                var m = Accent;
                r = m[0];
                g = m[1];
                b = m[2];
            }
            else if (x.Red && !Own(c))
            {
                var m = Accent;
                r = m[0];
                g = m[1];
                b = m[2];
            }
            else if (x.Big && x.Text && (Paint.Yellow(r, g, b) || x.Name == "TitleText"))
            {
                r = Ui.Bright.r;
                g = Ui.Bright.g;
                b = Ui.Bright.b;
            }
            else if (x.Plain)
                Flat(x, ref r, ref g, ref b, ref a);
            else if (Paint.Teal(r, g, b))
                Paint.Tint(ref r, ref g, ref b, x.Text);
            x.Set = new Color(r, g, b, 1);
            var to = new Color(r, g, b, a);
            if (!Same(c, to) || a != c.a)
                x.G.color = to;
        }

        static void Letters(Item x)
        {
            int s = x.O.fontSize;
            if (s == x.Size)
                return;
            x.Size = Math.Max(8, Mathf.RoundToInt(s * x.Scale));
            x.O.fontSize = x.Size;
            if (!x.O.resizeTextForBestFit && x.G.rectTransform.rect.height < x.Size * 2.5f)
                x.O.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (x.O.resizeTextForBestFit)
            {
                x.O.resizeTextMaxSize = Mathf.RoundToInt(x.O.resizeTextMaxSize * x.Scale);
                x.O.resizeTextMinSize = Math.Min(x.O.resizeTextMinSize, x.O.resizeTextMaxSize);
            }
        }

        static void Flat(Item x, ref float r, ref float g, ref float b, ref float a)
        {
            var q = x.G.rectTransform.rect;
            if (x.Name.StartsWith("Darkness") || x.Name.StartsWith("DepthOverlay"))
                return;
            if (x.Name.StartsWith("RowBackdrop") || x.Name.StartsWith("test_Panel") || x.Name == "TitlePanel")
            {
                a = 0;
                return;
            }

            switch (Paint.Plain(r, g, b, a, q.width, q.height, x.Popup))
            {
                case Paint.Block.Gone:
                    a = 0;
                    break;
                case Paint.Block.Line:
                    r = Ui.Edge2.r;
                    g = Ui.Edge2.g;
                    b = Ui.Edge2.b;
                    break;
                case Paint.Block.Field:
                {
                    var s = Ui.Shape(14, false);
                    x.I.overrideSprite = s;
                    x.I.type = Image.Type.Sliced;
                    x.Mine = s.Pointer;
                    r = Ui.Edge2.r * .5f;
                    g = Ui.Edge2.g * .5f;
                    b = Ui.Edge2.b * .5f;
                    a = 1;
                    break;
                }

                case Paint.Block.Dark:
                    r = Ui.Back.r;
                    g = Ui.Back.g;
                    b = Ui.Back.b;
                    break;
                case Paint.Block.Card:
                {
                    var s = Ui.Shape(18, false);
                    if (q.height >= 40)
                    {
                        x.I.overrideSprite = s;
                        x.I.type = Image.Type.Sliced;
                        x.Mine = s.Pointer;
                    }

                    r = Ui.Card.r;
                    g = Ui.Card.g;
                    b = Ui.Card.b;
                    a = 1;
                    break;
                }
            }
        }

        static void Picture(Item x)
        {
            var shown = x.I.overrideSprite;
            if (shown == null)
            {
                if (x.Big && !x.Plain)
                {
                    x.Plain = true;
                    x.Painted = false;
                }

                return;
            }

            var s = shown.Pointer;
            if (x.Plain && s == x.Mine)
                return;
            var n = shown.name;
            if (x.Big && (n == "GUI_FlatSquare_Button_0" || n == "UI_flatSquare_Bifrost"))
            {
                if (!x.Plain)
                {
                    x.Plain = true;
                    x.Painted = false;
                }

                return;
            }

            if (x.Plain)
            {
                x.Plain = false;
                x.Mine = IntPtr.Zero;
                x.Painted = false;
            }

            var under = x.I.sprite;
            var f = under == null ? IntPtr.Zero : under.Pointer;
            if (x.Mine != IntPtr.Zero && s == x.Mine && f == x.From)
                return;
            if (x.Mine == IntPtr.Zero && s == x.From)
                return;
            if (x.Mine != IntPtr.Zero && s == x.Mine)
            {
                shown = under;
                if (shown == null)
                    return;
                s = f;
                n = shown.name;
            }

            var known = made[x.Kind];
            Sprite now;
            if (x.Big && n == "checkbox" && x.G.rectTransform.rect.height > 100)
            {
                n = "UI_UIBackDrop_Bifrost";
                known = made[3];
            }

            if (x.Big && Gone(n))
            {
                x.Hidden = true;
                x.I.enabled = false;
                return;
            }

            if (n == "expandbutton")
                Expand(x.I.transform);
            Behind(x, n);
            if (
                x.Big
                    && (x.Keep || x.Main)
                    && (x.Main ? n == "UISprite" || n == "Background" || n == "bar_empty" : Shaped(n, 1, out now)))
            {
                now = Ui.Shape(x.Main ? 6 : 18, false);
                x.I.type = x.I.type == Image.Type.Filled ? Image.Type.Filled : Image.Type.Sliced;
                x.I.overrideSprite = now;
                x.Mine = now.Pointer;
                x.From = f;
                return;
            }

            if (!known.TryGetValue(s, out now))
            {
                if (x.Main || n.StartsWith("platform_") || n.StartsWith("Perf_") || n.StartsWith("perf_"))
                    now = null;
                else if (Swap.TryGetValue(n, out now) || x.Big && Shaped(n, x.Kind, out now))
                {
                }
                else if (clock.ElapsedMilliseconds > 12)
                    return;
                else
                    now = Repaint(shown);
                known[s] = now;
            }

            bool card = now != null && now.name == "Nebula card";
            if (card != x.Card)
            {
                x.Card = card;
                x.Painted = false;
            }

            if (now == null)
            {
                if (x.Mine != IntPtr.Zero && x.I.overrideSprite.Pointer == x.Mine)
                    x.I.overrideSprite = null;
                x.Mine = IntPtr.Zero;
                x.From = s;
            }
            else
            {
                x.I.overrideSprite = now;
                if (card && !now.name.EndsWith("whole"))
                    x.I.type = now.border.x > 0 ? Image.Type.Sliced : Image.Type.Simple;
                x.Mine = now.Pointer;
                x.From = f;
            }
        }

        static bool Gone(string n)
        {
            return n.StartsWith("popup-")
                || n == "GUI_DecorationArrows"
                || n == "EarlyAccess"
                || n == "ellipse-01"
                || n == "vrchatlogo"
                || n == "Header"
                || n == "Icon_New"
                || n == "icon_new"
                || n == "NEW";
        }

        static void Behind(Item x, string n)
        {
            if (x.Kind != 0 || n != "GUI_Button_double_White" && n != "UI_Button_Bifrost")
                return;
            var t = x.G.transform;
            if (t.parent != null && t.parent.GetComponent<Button>() != null && t.GetSiblingIndex() > 0)
                t.SetAsFirstSibling();
        }

        static Dictionary<string, Sprite> swap, flat, press, field;

        static Dictionary<string, Sprite> Swap
        {
            get
            {
                if (swap != null)
                    return swap;
                Sprite card = Card(() => Paint.Card, null, 36, 0, .6f);
                Sprite over = Card(() => Paint.Over, null, 36, 0, .7f);
                Sprite back = Card(() => Paint.Window);
                return swap = new Dictionary<string, Sprite>
                { { "Button_Default", card }, { "Button_Hover", over }, { "Wing_Item_Backdrop", card },
                    {
                        "Dotted_Panel",
                        card
                    }, { "tooltip_box", Card(() => Paint.Over) },
                    {
                        "Background_Layer_01",
                        back
                    }, { "Page_Tab_Backdrop", card }, { "Page_Tab_Backdrop_hover", over }
                };
            }
        }

        static bool Shaped(string name, int kind, out Sprite s)
        {
            if (flat == null)
            {
                flat = new Dictionary<string, Sprite>();
                press = new Dictionary<string, Sprite>();
                field = new Dictionary<string, Sprite>();
                var room = new Dictionary<string, float>
                { { "UI_Button_Bifrost", 13 }, { "UI_ButtonToggleOn_Bifrost", 13 }, { "GUI_Button_double_White", 6 },
                    {
                        "GUI_Button_double_White_GlobalMenu",
                        6
                    }, { "GUI_Button_Dashed_White", 6 }, { "GUI_Background_Dashed_White", 6 }, { "bnt_menu", 27 },
                    {
                        "bnt_plain",
                        1
                    }, { "expandbutton", 4 }
                };
                var one = new Dictionary<string, Sprite>();
                Func<string, string, float, float, Sprite> card = (fill, line, radius, m) =>
                {
                    Sprite x;
                    var k = fill + line + radius + "/" + m;
                    if (!one.TryGetValue(k, out x))
                        one[k] = x = Card(Named(fill), Named(line), radius, m);
                    return x;
                };
                foreach (var n in room)
                {
                    flat[n.Key] = card("card", "line", 28, n.Value);
                    press[n.Key] = card("over", "edge", 28, n.Value);
                    field[n.Key] = card("card", "edge", 28, n.Value);
                }

                flat["Background"] = card("card", "line", 32, 0);
                press["Background"] = card("over", "edge", 20, 0);
                flat["RoomShape"] = card("card", "line", 36, 13);
                flat["RoomShapeMask"] = card("card", "card", 32, 2);
                flat["UI_button_Keyboard"] = press["UI_button_Keyboard"] = card("over", "edge", 14, 3);
                press["UISprite"] = press["Background"];
                foreach (var n in new[] { "UISprite", "input_background", "bar_empty", "Background" })
                {
                    field[n] = card("card", "edge", 20, 0);
                    if (!flat.ContainsKey(n))
                        flat[n] = card("card", "line", 20, 0);
                }

                flat["checkbox"] = field["checkbox"] = card("card", "edge", 14, 0);
                foreach (var n in new[]
                {
                    "GUI_BG_Panel",
                    "UI_UIBackDrop_Bifrost",
                    "UI_RoundedBox_Bifrost",
                    "UI_ToolTipTeal_Bifrost",
                    "UI_ToolTipGrey_Bifrost",
                    "TooltipBackground"
                }

                )
                    flat[n] = card("window", "edge", 40, n == "GUI_BG_Panel" ? 8 : 0);
                flat["box_social"] = card("window", "edge", 40, 22);
            }

            var set = kind == 1 ? press : kind == 2 ? field : flat;
            return set.TryGetValue(name, out s) || flat.TryGetValue(name, out s);
        }

        static Func<string> Named(string n)
        {
            switch (n)
            {
                case "card":
                    return () => Paint.Card;
                case "over":
                    return () => Paint.Over;
                case "line":
                    return () => Paint.Line;
                case "edge":
                    return () => Paint.Edge;
                default:
                    return () => Paint.Window;
            }
        }

        static Sprite Card(
            Func<string> fill, Func<string> line = null, float radius = 36, float room = 0, float see = 1)
        {
            if (line == null)
                line = () => Paint.Line;
            int m = (int)(room * 2), i = (int)radius * 2 + 12, n = i + m * 2;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            Put(t, Paint.See(Paint.Pad(Paint.CardPicture(i, radius, fill(), line()), i, m), see));
            float e = radius + 2 + m;
            var s = Sprite.CreateSprite(
                t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 200, 0, SpriteMeshType.FullRect,
                new Vector4(e, e, e, e), false);
            s.name = "Nebula card";
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return s;
        }

        static void Expand(Transform t)
        {
            if (t.Find(Ui.Mark + "Words") != null)
                return;
            int layer = Ui.Layer;
            Ui.Layer = t.gameObject.layer;
            Ui.Words(t, "Expand", 26, 0, 120, 58, 19, Ui.Bright);
            Ui.Icon(t, "expand", 170, 17, 24, Ui.Bright);
            Ui.Layer = layer;
        }

        static Sprite Repaint(Sprite s)
        {
            RenderTexture t = null;
            var before = RenderTexture.active;
            Texture2D copy = null;
            try
            {
                var from = s.texture;
                if (from == null || from.width > 2048 || from.height > 2048)
                    return null;
                var r = s.textureRect;
                int w = (int)r.width, h = (int)r.height;
                if (w < 4 || h < 4 || w * h > 900000)
                    return null;
                t = RenderTexture.GetTemporary(
                    from.width, from.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(from, t);
                RenderTexture.active = t;
                copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
                Color32[] px = copy.GetPixels32();
                var b = new byte[px.Length * 4];
                for (int i = 0; i < px.Length; i++)
                {
                    b[i * 4] = px[i].r;
                    b[i * 4 + 1] = px[i].g;
                    b[i * 4 + 2] = px[i].b;
                    b[i * 4 + 3] = px[i].a;
                }

                if (!Paint.Pixels(b))
                {
                    UnityEngine.Object.Destroy(copy);
                    return null;
                }

                Put(copy, b);
                var c = r.width > 0
                    ? new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height)
                    : new Vector2(.5f, .5f);
                var n = Sprite.CreateSprite(
                    copy, new Rect(0, 0, w, h), c, s.pixelsPerUnit, 0, SpriteMeshType.FullRect, s.border, false);
                n.name = s.name;
                n.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                return n;
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Not repainted: " + e.Message);
                if (copy != null)
                    UnityEngine.Object.Destroy(copy);
                return null;
            }
            finally
            {
                RenderTexture.active = before;
                if (t != null)
                    RenderTexture.ReleaseTemporary(t);
            }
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

        internal static Sprite Picture(byte[] b, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Put(t, b);
            var s = Sprite.CreateSprite(
                t, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, Vector4.zero, false);
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return s;
        }
    }
}
