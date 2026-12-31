// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;
using Mono2025;

namespace MonoVRC
{
    static class Theme
    {
        sealed class Item
        {
            internal Graphic G;
            internal Image I;
            internal OldText O;
            internal Selectable S;
            internal string Name;
            internal Color Set, Was;
            internal bool Done, Known, Ours, Hidden, Text, Card;
            internal bool Soft;
            internal bool Matte;
            internal bool Big, Seen, Main, Red, Keep, Held, Frame, Slab;
            internal IntPtr From, Mine;
        }

        sealed class Place
        {
            internal GameObject O;
            internal bool Big, Soft;
            internal float Next;
            internal readonly List<Item> Live = new List<Item>();
        }

        static readonly List<Place> places = new List<Place>();
        static readonly Dictionary<IntPtr, Item> all = new Dictionary<IntPtr, Item>();
        static readonly Dictionary<IntPtr, Sprite> made = new Dictionary<IntPtr, Sprite>();
        static readonly HashSet<IntPtr> alone = new HashSet<IntPtr>(), gone = new HashSet<IntPtr>();
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        static Dictionary<string, Sprite> swap;
        static int half;

        internal static Font Plain;

        internal static void Install(HarmonyLib.Harmony h)
        {
            var mine = typeof(Theme);
            var how = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var after = new HarmonyLib.HarmonyMethod(mine.GetMethod("Appeared", how));
            h.Patch(typeof(Selectable).GetMethod("OnEnable"), postfix: after);
            h.Patch(typeof(Il2CppVRC.UI.Core.Styles.StyleElement).GetMethod("OnEnable"), postfix: after);
            h.Patch(
                typeof(CanvasUpdateRegistry).GetMethod("PerformUpdate"),
                new HarmonyLib.HarmonyMethod(mine.GetMethod("Drawing", how)));
            last = true;
        }

        static bool last, busy;
        static int soon;

        static void Appeared()
        {
            soon = 3;
        }

        static void Drawing()
        {
            if (busy)
                return;
            busy = true;
            try
            {
                Loader.Part("Colours", Everything);
            }
            finally
            {
                busy = false;
            }
        }

        internal static void Soon()
        {
            soon = 3;
        }

        static readonly Queue<Image> ahead = new Queue<Image>();

        static void Ahead()
        {
            clock.Reset();
            clock.Start();
            while (ahead.Count > 0 && clock.ElapsedMilliseconds < 3)
            {
                var i = ahead.Dequeue();
                var s = i == null ? null : i.sprite;
                if (s == null || made.ContainsKey(s.Pointer))
                    continue;
                Sprite now;
                var n = s.name;
                if (n.StartsWith(Art.Mark) || Badge(n))
                    now = null;
                else if (!Swap.TryGetValue(n, out now))
                    now = Repaint(s);
                made[s.Pointer] = now;
            }
        }

        internal static void Watch(GameObject o, bool big = false, bool soft = false)
        {
            if (!big && !soft)
                foreach (var i in o.GetComponentsInChildren<Image>(true))
                    ahead.Enqueue(i);
            places.RemoveAll(p => p.O == null || p.O == o);
            places.Add(new Place { O = o, Big = big, Soft = soft });
        }

        internal static void Leave(Graphic g)
        {
            if (g != null)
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
            if (!last)
                Everything();
        }

        static void Everything()
        {
            half ^= 1;
            if (ahead.Count > 0)
                Ahead();
            bool all = soon > 0;
            if (all)
                soon--;
            foreach (var p in places)
            {
                if (p.O == null || !p.O.activeInHierarchy)
                {
                    p.Next = 0;
                    p.Live.Clear();
                    continue;
                }

                if (all || Time.unscaledTime >= p.Next)
                {
                    p.Next = Time.unscaledTime + .3f;
                    Gather(p);
                }

                clock.Reset();
                clock.Start();
                bool every = all || !p.Big;
                for (int i = every ? 0 : half; i < p.Live.Count; i += every ? 1 : 2)
                    if (p.Live[i].G != null)
                        Do(p.Live[i]);
            }
        }

        static void Gather(Place place)
        {
            if (all.Count > 20000)
                foreach (var old in new List<KeyValuePair<IntPtr, Item>>(all))
                    if (old.Value.G == null)
                        all.Remove(old.Key);
            var live = place.Live;
            live.Clear();
            foreach (var g in place.O.GetComponentsInChildren<Graphic>(false))
            {
                Item x;
                var p = g.Pointer;
                if (!all.TryGetValue(p, out x) || x.G == null)
                    all[p] = x = Meet(g, p, place.Big);
                x.Soft = place.Soft;
                if (x.Hidden)
                {
                    if (g.enabled)
                        g.enabled = false;
                }
                else if (!x.Ours)
                {
                    live.Add(x);
                    if (x.S != null && x.Seen)
                        Colours(x);
                }
            }

            clock.Reset();
            clock.Start();
            foreach (var x in live)
                if (!x.Done)
                    Do(x);
        }

        static Item Meet(Graphic g, IntPtr p, bool big)
        {
            var n = g.gameObject.name;
            var x = new Item
            {
                G = g, Name = n, Big = big, Hidden = gone.Contains(p),
                Ours = n.StartsWith(Art.Mark) || alone.Contains(p), Held = held.ContainsKey(p)
            };
            if (x.Ours || x.Hidden)
                return x;
            x.I = g.TryCast<Image>();
            if (x.I == null)
            {
                x.O = big ? g.TryCast<OldText>() : null;
                x.Text = x.O != null || g.TryCast<Il2CppTMPro.TextMeshProUGUI>() != null;
            }

            if (big)
                MeetBig(x);
            return x;
        }

        static bool Same(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < .004f && Mathf.Abs(a.g - b.g) < .004f && Mathf.Abs(a.b - b.b) < .004f;
        }

        static void Do(Item x)
        {
            if (x.I != null)
            {
                if (x.Big)
                    BigPicture(x);
                else
                    Picture(x);
            }

            if (x.Hidden)
                return;
            var shows = x.G.color;
            Color hold;
            if (x.Held && held.TryGetValue(x.G.Pointer, out hold))
            {
                if (!Same(shows, hold))
                    x.G.color = With(hold, shows.a);
                return;
            }

            if (x.Done && Same(shows, x.Set))
                return;
            x.Done = true;
            var c = x.Known && Same(shows, x.Set) ? With(x.Was, shows.a) : shows;
            var to = c;
            if (x.Card)
                to = new Color(1, 1, 1, c.a);
            else if (x.Main)
                to = With(Art.Accent, c.a);
            else if (x.Red && !Own(c) || x.Big && x.Text && Paint.Yellow(c.r, c.g, c.b))
                to = With(Art.Accent, c.a);
            else if (x.Big && x.S != null && !x.Keep && Paint.Teal(c.r, c.g, c.b))
                to = new Color(1, 1, 1, c.a);
            else if (x.Frame && x.S == null && x.Mine == IntPtr.Zero && !Own(c))
                to = With(Art.Edge, c.a);
            else if (x.Matte && Mathf.Max(c.r, Mathf.Max(c.g, c.b)) - Mathf.Min(c.r, Mathf.Min(c.g, c.b)) < .08f)
            {
                var e = Art.Edge;
                float k = c.r / Mathf.Max(.01f, Mathf.Max(e.r, Mathf.Max(e.g, e.b)));
                to = new Color(e.r * k, e.g * k, e.b * k, c.a);
            }
            else if (x.I != null && Slate(c, out to))
            {
            }
            else if (x.Soft && x.Text && Paint.Teal(c.r, c.g, c.b) && Large(x))
                to = With(Art.Accent, c.a);
            else if (Paint.Teal(c.r, c.g, c.b))
            {
                var n = x.Slab ? Paint.Slab(c.g, c.b) : Paint.Tint(c.g, c.b, x.Text);
                to = new Color(n[0], n[1], n[2], c.a);
            }

            x.Was = c;
            x.Known = true;
            x.Set = to;
            if (!Same(shows, to))
                x.G.color = to;
        }

        static bool Slate(Color c, out Color to)
        {
            to = c;
            if (Near(c, 0x1f, 0x23, 0x2a))
                to = With(Art.Hex(Spec.Back), c.a);
            else if (Near(c, 0x2e, 0x33, 0x3d))
                to = With(Art.Card, c.a);
            else if (Near(c, 0x36, 0x48, 0x5b))
                to = With(Art.Hex(Spec.Edge), c.a);
            else if (Near(c, 0x11, 0x11, 0x11))
                to = With(Art.Hex(Spec.Deep), c.a);
            else
                return false;
            return true;
        }

        static bool Near(Color c, int r, int g, int b)
        {
            return Same(c, new Color(r / 255f, g / 255f, b / 255f));
        }

        static bool Large(Item x)
        {
            var t = x.G.TryCast<Il2CppTMPro.TextMeshProUGUI>();
            return t != null && t.fontSize >= 30;
        }

        static readonly Dictionary<IntPtr, Color> held = new Dictionary<IntPtr, Color>();

        internal static void Hold(Graphic g, Color c)
        {
            Item x;
            held[g.Pointer] = c;
            if (all.TryGetValue(g.Pointer, out x))
                x.Held = true;
        }

        internal static bool Knows(Graphic g)
        {
            Item x;
            return all.TryGetValue(g.Pointer, out x) && x.G != null && !x.Ours && !x.Hidden;
        }

        internal static void Again(Func<Color, Color> now)
        {
            foreach (var x in all.Values)
            {
                x.Done = false;
                x.Was = now(x.Was);
            }

            soon = 3;
        }

        internal static void Mix()
        {
            swap = null;
            calm = Art.Hex(Spec.Edge);
            over = Art.Hex(Spec.Lit);
            down = Art.Hex(Spec.Strong);
            red = Art.Hex(Spec.Icon);
            pale = Art.Hex(Spec.Pale);
        }

        static Color With(Color c, float a)
        {
            c.a = a;
            return c;
        }

        static void Picture(Item x)
        {
            var shown = x.I.overrideSprite;
            if (shown == null)
                return;
            var s = shown.Pointer;
            var under = x.I.sprite;
            var f = under == null ? IntPtr.Zero : under.Pointer;
            if (x.Mine != IntPtr.Zero && s == x.Mine && f == x.From || x.Mine == IntPtr.Zero && s == x.From)
                return;
            if (x.Mine != IntPtr.Zero && s == x.Mine)
            {
                if (under == null)
                    return;
                shown = under;
                s = f;
            }

            Sprite now;
            if (x.Soft && shown.name == "Page_Tab_Backdrop_hover")
                now = null;
            else if (!made.TryGetValue(s, out now))
            {
                var n = shown.name;
                if (n.StartsWith(Art.Mark) || Badge(n))
                    now = null;
                else if (!Swap.TryGetValue(n, out now))
                {
                    if (clock.ElapsedMilliseconds > 40)
                        return;
                    now = Repaint(shown);
                }

                made[s] = now;
            }

            bool matte = shown.name == "Category_Backdrop_Matted";
            if (matte != x.Matte)
                x.Done = false;
            x.Matte = matte;
            Carded(x, now != null && now.name == Art.CardName);
            if (now == null)
            {
                if (x.Mine != IntPtr.Zero && x.I.overrideSprite.Pointer == x.Mine)
                    x.I.overrideSprite = null;
                x.Mine = IntPtr.Zero;
                x.From = s;
                return;
            }

            x.I.overrideSprite = now;
            if (x.Card)
                x.I.type = Image.Type.Sliced;
            x.Mine = now.Pointer;
            x.From = f;
        }

        static bool Badge(string n)
        {
            return n.StartsWith("platform_") || n.ToLowerInvariant().StartsWith("perf_");
        }

        static void Carded(Item x, bool card)
        {
            if (card == x.Card)
                return;
            x.Card = card;
            x.Done = false;
        }

        static Dictionary<string, Sprite> Swap
        {
            get
            {
                if (swap != null)
                    return swap;
                var card = Art.Panel(Spec.Card, Spec.Card, Spec.Edge, 10);
                var over = Art.Panel(Spec.Over, Spec.Over, Spec.Lit, 10);
                var pane = Art.Panel(Spec.Top, Spec.Deep, Spec.Edge, 12);
                return swap = new Dictionary<string, Sprite>
                {
                    { "Button_Default", card }, { "Button_Hover", over }, { "Wing_Item_Backdrop", card },
                    { "Dotted_Panel", pane }, { "tooltip_box", card },
                    { "Background_Layer_01", Art.Panel(Spec.Back, Spec.Back, Spec.Edge, 12) },
                    { "Page_Tab_Backdrop", card }, { "Page_Tab_Backdrop_hover", over },
                    { "Border", card }
                };
            }
        }

        static void MeetBig(Item x)
        {
            var low = x.Name.ToLowerInvariant();
            if (x.Held)
                return;
            var t = x.G.transform;
            for (int i = 0; t != null && i < 4 && x.S == null; t = t.parent, i++)
            {
                var s = t.GetComponent<Selectable>();
                if (s == null)
                    continue;
                if (s.targetGraphic != null && s.targetGraphic.Pointer == x.G.Pointer
                    && s.transition == Selectable.Transition.ColorTint)
                    x.S = s;
                break;
            }

            x.Keep = x.S != null && Own(x.S.colors.normalColor);
            x.Main = !x.Text && x.S == null
                && (x.Name == "Fill" || low.StartsWith("checkmark") || x.I == null && (x.Name == "On" || x.Name == "Select"));
            if (!x.Text)
                return;
            x.Red = Heading(x.G.transform, x.Name) || Label(x.G.transform);
            foreach (var h in x.G.gameObject.GetComponents<Shadow>())
                if (Paint.Teal(h.effectColor.r, h.effectColor.g, h.effectColor.b))
                    h.enabled = false;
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
            return max - min > .15f && !Paint.Teal(c.r, c.g, c.b) && !Paint.Yellow(c.r, c.g, c.b)
                && !Same(c, calm) && !Same(c, red);
        }

        static Color calm, over, down, red, pale;

        static void Colours(Item x)
        {
            if (x.S == null || x.Keep)
                return;
            var c = x.S.colors;
            bool done = x.Mine != IntPtr.Zero;
            bool edge = x.Frame || x.Slab;
            var n = done ? new Color(.86f, .86f, .86f, 1) : edge ? calm : red;
            if (Same(c.normalColor, n) || c.normalColor.a < .5f)
                return;
            c.normalColor = c.selectedColor = n;
            c.highlightedColor = done ? Color.white : edge ? over : pale;
            c.pressedColor = done ? new Color(.7f, .7f, .7f, 1) : down;
            c.disabledColor = new Color(n.r, n.g, n.b, .45f);
            c.colorMultiplier = 1;
            x.S.colors = c;
            var shows = x.G.canvasRenderer.GetColor();
            if (Paint.Teal(shows.r, shows.g, shows.b))
                x.G.CrossFadeColor(n, 0, true, true);
        }

        static readonly HashSet<string> frames = new HashSet<string>
        {
            "UI_Button_Bifrost", "UI_ButtonToggleOn_Bifrost", "GUI_Button_double_White", "GUI_Button_double_White_GlobalMenu",
            "GUI_Button_Dashed_White", "GUI_Background_Dashed_White", "UI_button_Keyboard", "expandbutton", "collapsebutton",
            "bar_empty", "input_background"
        }, slabs = new HashSet<string>
        {
            "", "Background", "GUI_FlatSquare_Button_0", "UI_flatSquare_Bifrost", "UISprite", "Header", "TooltipBackground",
            "UI_RoundedBox_Bifrost", "UI_UIBackDrop_Bifrost", "box_social", "RoomShape", "bnt_plain", "Checkbox"
        };

        static void BigPicture(Item x)
        {
            var shown = x.I.overrideSprite;
            var s = shown == null ? IntPtr.Zero : shown.Pointer;
            var under = x.I.sprite;
            var f = under == null ? IntPtr.Zero : under.Pointer;
            if (x.Mine != IntPtr.Zero && s == x.Mine)
            {
                if (f == x.From)
                    return;
                shown = under;
                s = f;
            }
            else if (x.Seen && x.Mine == IntPtr.Zero && s == x.From)
                return;

            var n = shown == null ? "" : shown.name;
            Sprite now = null;
            if (shown != null && !Badge(n) && !n.StartsWith(Art.Mark) && !made.TryGetValue(s, out now))
            {
                if (clock.ElapsedMilliseconds > 40)
                    return;
                made[s] = now = Repaint(shown);
            }

            x.Seen = true;
            bool frame = frames.Contains(n), slab = slabs.Contains(n);
            if (frame != x.Frame || slab != x.Slab)
                x.Done = false;
            x.Frame = frame;
            x.Slab = slab;
            if (now == null)
            {
                if (x.Mine != IntPtr.Zero)
                    x.I.overrideSprite = null;
                x.Mine = IntPtr.Zero;
                x.From = s;
            }
            else
            {
                x.I.overrideSprite = now;
                x.Mine = now.Pointer;
                x.From = f;
            }

            Colours(x);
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
                if (w < 4 || h < 4 || w * h > 300000)
                    return null;
                t = RenderTexture.GetTemporary(
                    from.width, from.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(from, t);
                RenderTexture.active = t;
                copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
                var raw = Art.Dots(copy);
                var b = (byte[])raw.Clone();
                if (!Paint.Pixels(b))
                {
                    UnityEngine.Object.Destroy(copy);
                    return null;
                }

                Art.Put(copy, b);
                Dye.Keep(copy, () =>
                {
                    var again = (byte[])raw.Clone();
                    Paint.Pixels(again);
                    return again;
                });
                var n = Sprite.Create(
                    copy, new Rect(0, 0, w, h), new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height),
                    s.pixelsPerUnit, 0, SpriteMeshType.FullRect, s.border, false);
                n.name = Art.Mark + "repainted";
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
    }
}
