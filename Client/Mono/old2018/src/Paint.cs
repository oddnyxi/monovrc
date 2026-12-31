// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mono2018
{
    static class Paint
    {
        internal sealed class Theme
        {
            internal readonly string Name, Main, Second;

            internal Theme(string name, string main, string second)
            {
                Name = name;
                Main = main;
                Second = second;
            }
        }

        internal static readonly Theme[] Themes =
        {
            new Theme("MONO", "ff0047", "1a1a35"), new Theme("2018", "0ea6ad", ""), new Theme("Violet", "8a5cff", "1a1433"),
            new Theme("Ocean", "2f8bff", "0f1d33"), new Theme("Mint", "1fe0a0", "0d2a22"), new Theme("Gold", "ffb52e", "2a200c"),
            new Theme("Rose", "ff7ab8", "2e1424"), new Theme("Ice", "d8e4ff", "1c2230")
        };

        internal static Color Main, Line, Pale, Back;
        internal static bool Old, Rainbow;

        enum Part { Line, Main, Pale, Back }

        sealed class Spot
        {
            internal Graphic On;
            internal Selectable Button;
            internal Outline Edge;
            internal Part What;
            internal Color Was;
            internal Sprite Picture;
            internal ColorBlock Block;
            internal bool Wide;
            internal float Strong;
            internal bool Dot;
        }

        static readonly List<Spot> spots = new List<Spot>();
        static readonly HashSet<int> known = new HashSet<int>();

        internal static Color Hex(string s)
        {
            int v = int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new Color((v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        }

        internal static bool Valid(string s)
        {
            int v;
            return s != null && s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v);
        }

        internal static void Choose(string name)
        {
            Settings.Set(Settings.Theme, name);
            Load();
        }

        internal static int Round;

        internal static void Load()
        {
            Round++;
            var name = Settings.Theme.Value;
            var t = Themes.FirstOrDefault(x => x.Name == name);
            Rainbow = name == "Rainbow";
            Old = t != null && t.Second == "";
            var main = Hex(t != null ? t.Main : Valid(name) ? name : Themes[0].Main);
            Mix(main, t == null || Old ? Dim(main, .17f) : Hex(t.Second));
        }

        static Color Dim(Color c, float k)
        {
            return new Color(c.r * k, c.g * k, c.b * k);
        }

        static void Mix(Color main, Color second)
        {
            Main = main;
            Line = Dim(main, .56f);
            Pale = Color.Lerp(main, Color.white, .5f);
            Back = Dim(second, .5f);
            Apply();
        }

        static float hue, next;

        internal static void Tick()
        {
            if (!Rainbow || Time.unscaledTime < next || !Kit.AnyMenu)
                return;
            next = Time.unscaledTime + .06f;
            hue = Mathf.Repeat(hue + .004f, 1);
            var c = Color.HSVToRGB(hue, .8f, 1);
            Mix(c, Dim(c, .17f));
        }

        static bool Same(Color a, string b)
        {
            var c = Hex(b);
            return Mathf.Abs(a.r - c.r) + Mathf.Abs(a.g - c.g) + Mathf.Abs(a.b - c.b) < .03f;
        }

        static bool Find(Color c, out Part p)
        {
            p = Same(c, "086064") || Same(c, "016c6d") ? Part.Line : Same(c, "0ea6ad") || Same(c, "008687") ? Part.Main : Part.Pale;
            return p != Part.Pale || Same(c, "eabd40") || Same(c, "fbff00");
        }

        sealed class Copy
        {
            internal Sprite Look;
            internal float Strong;
        }

        static readonly Dictionary<Sprite, Copy> copies = new Dictionary<Sprite, Copy>();
        static readonly HashSet<string> teal = new HashSet<string>
        {
            "GUI_BG_Panel", "GUI_DecorationArrows", "GUI_LoadingBar", "GUI_LoadingBar_darkBackground", "popup-ring_glow", "popup-inner_dash_ring",
            "popup-arrows_left", "popup-arrows_right", "bnt_menu", "bnt_plain", "box_social", "Checkbox", "checkbox", "popup-rectangle"
        };

        internal static Color[] Read(Texture from, Rect r, int w, int h)
        {
            var on = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(from, on, new Vector2(r.width / from.width, r.height / from.height), new Vector2(r.x / from.width, r.y / from.height));
            var was = RenderTexture.active;
            RenderTexture.active = on;
            var t = new Texture2D(w, h, TextureFormat.ARGB32, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply();
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(on);
            var p = t.GetPixels();
            UnityEngine.Object.Destroy(t);
            return p;
        }

        static Copy Plain(Sprite s)
        {
            Copy c;
            if (copies.TryGetValue(s, out c))
                return c;
            var r = s.textureRect;
            int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
            var p = Read(s.texture, r, w, h);
            float most = Mathf.Max(.01f, p.Max(x => x.a < .05f ? 0 : Mathf.Max(x.r, x.g, x.b)));
            for (int i = 0; i < p.Length; i++)
            {
                float v = Mathf.Min(1, Mathf.Max(p[i].r, p[i].g, p[i].b) / most);
                p[i] = new Color(v, v, v, p[i].a);
            }

            var t = new Texture2D(w, h, TextureFormat.ARGB32, false) { wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(p);
            t.Apply();
            var look = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height), s.pixelsPerUnit, 0, SpriteMeshType.FullRect, s.border);
            look.name = s.name + " plain";
            return copies[s] = new Copy { Look = look, Strong = most };
        }

        static bool Teal(Color c)
        {
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            return h > .44f && h < .57f && s > .45f && v > .12f;
        }

        internal static void Add(Transform root, bool wide = false)
        {
            var fresh = new List<Spot>();
            spots.RemoveAll(s => s.On == null && s.Button == null);
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            {
                Part p;
                if (g.name == "Swatch")
                    continue;
                var i = g as Image;
                if (i != null && i.sprite != null && i.sprite.name == "Icon_Information" && i.transform.parent.name.Contains("ToolTip") && known.Add(i.GetInstanceID()))
                {
                    fresh.Add(new Spot { On = i, What = Part.Main, Was = Hex("0ea6ad"), Picture = i.sprite, Dot = true });
                    continue;
                }

                if (wide && i != null && i.sprite != null && teal.Contains(i.sprite.name) || wide && Teal(g.color))
                {
                    var edge = g.GetComponent<Outline>();
                    if (edge != null && Teal(edge.effectColor) && known.Add(edge.GetInstanceID()))
                        fresh.Add(new Spot { On = g, Edge = edge, Was = edge.effectColor, Wide = true });
                    if (known.Add(g.GetInstanceID()))
                        fresh.Add(new Spot
                        {
                            On = g, Was = g.color, Wide = true, Picture = i == null ? null : i.sprite,
                            Strong = i != null && i.sprite != null && teal.Contains(i.sprite.name) ? Plain(i.sprite).Strong : 0
                        });
                    continue;
                }

                bool back = i != null && i.sprite != null && i.sprite.name == "GUI_QuickMenuBackdrop";
                if (!back && !Find(g.color, out p) || !known.Add(g.GetInstanceID()))
                    continue;
                Find(g.color, out p);
                fresh.Add(new Spot { On = g, What = back ? Part.Back : p, Was = g.color, Picture = i == null ? null : i.sprite });
            }

            foreach (var b in root.GetComponentsInChildren<Selectable>(true))
            {
                Part p;
                if (b.transition == Selectable.Transition.ColorTint && Find(b.colors.normalColor, out p) && known.Add(b.GetInstanceID()))
                    fresh.Add(new Spot { Button = b, Block = b.colors });
            }

            spots.AddRange(fresh);
            foreach (var s in fresh)
                Put(s);
        }

        static void Apply()
        {
            spots.RemoveAll(s => s.On == null && s.Button == null);
            foreach (var s in spots)
                Put(s);
        }

        static Color Of(Part p)
        {
            return p == Part.Line ? Line : p == Part.Main ? Main : p == Part.Pale ? Pale : Back;
        }

        static Color Turn(Color was)
        {
            Part p;
            if (Old || !Find(was, out p))
                return was;
            var c = Of(p);
            c.a = was.a;
            return c;
        }

        static void Put(Spot s)
        {
            if (s.Button != null)
            {
                var b = s.Block;
                b.normalColor = Turn(b.normalColor);
                b.highlightedColor = Turn(b.highlightedColor);
                b.pressedColor = Turn(b.pressedColor);
                s.Button.colors = b;
                return;
            }

            var i = s.On as Image;
            if (s.What == Part.Back && i != null)
            {
                i.sprite = Old ? s.Picture : Kit.Picture("UISprite") ?? s.Picture;
                var c = Back;
                c.a = .9f;
                i.color = Old ? s.Was : c;
                return;
            }

            if (s.Wide)
            {
                if (s.Strong > 0)
                    i.sprite = Old ? s.Picture : Plain(s.Picture).Look;
                float v = Mathf.Max(s.Was.r, s.Was.g, s.Was.b) * (s.Strong > 0 ? s.Strong : 1);
                var c = v < .36f ? Back * 1.5f : Dim(Main, v);
                c.a = s.Was.a;
                if (s.Edge != null)
                    s.Edge.effectColor = Old ? s.Was : c;
                else
                    s.On.color = Old ? s.Was : c;
                return;
            }

            if (s.Dot && i != null)
            {
                i.sprite = Old ? s.Picture : Kit.Picture("Icon_UserStatusDot") ?? s.Picture;
                i.color = Old ? Color.white : Main;
                return;
            }

            s.On.color = Turn(s.Was);
        }

        internal static string Shine(string s, float speed)
        {
            float at = Mathf.Repeat(Time.unscaledTime * speed, s.Length + 14) - 4;
            var b = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == ' ')
                {
                    b.Append(' ');
                    continue;
                }

                var c = Color.Lerp(Color.white, Main, Mathf.Clamp01(Mathf.Abs(i - at) / 4));
                b.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(s[i]).Append("</color>");
            }

            return b.ToString();
        }
    }
}
