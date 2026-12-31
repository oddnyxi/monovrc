// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace NebulaLoader
{
    static class Panels
    {
        sealed class Ask
        {
            internal Transform Page, Bar;
            internal OldText Title, Body;
            internal readonly List<Button> Keys = new List<Button>();
            internal RectTransform Box;
            internal string Was = "";
            internal readonly List<CanvasGroup> Under = new List<CanvasGroup>();
            internal Image Fill;
        }

        static readonly List<Ask> asks = new List<Ask>();

        static OldText T(Transform t, string path)
        {
            var f = t.Find(path);
            return f == null ? null : f.GetComponent<OldText>();
        }

        static CanvasGroup Veil(Transform t)
        {
            var g = t.GetComponent<CanvasGroup>();
            if (g == null)
                g = t.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0;
            g.blocksRaycasts = false;
            return g;
        }

        internal static void Build(Transform root)
        {
            foreach (var n in new[]
            {
                "StandardPopup|TitleText|BodyText|ButtonLeft,ButtonMiddle,ButtonRight|ProgressLine",
                "StandardPopupV2|Popup/TitleText|Popup/InfoText|Popup/Buttons/LeftButton,Popup/Buttons/MiddleButton,Popup/Buttons/RightButton,Popup/ExitButton|",
                "AlertPopup|TitleText|BodyText|Button|",
                "InformationPopup|TitleText|BodyText|Button|"
            }

            )
            {
                var f = n.Split('|');
                var p = root.Find("Popups/" + f[0]);
                if (p == null || T(p, f[2]) == null)
                    continue;
                var a = new Ask
                {
                    Page = p,
                    Title = T(p, f[1]),
                    Body = T(p, f[2]),
                    Bar = f[4] == "" ? null : p.Find(f[4])
                };
                foreach (var k in f[3].Split(','))
                {
                    var b = p.Find(k);
                    if (b != null && b.GetComponent<Button>() != null)
                        a.Keys.Add(b.GetComponent<Button>());
                }

                if (a.Keys.Count == 0)
                    continue;
                for (int i = 0; i < p.childCount; i++)
                    a.Under.Add(Veil(p.GetChild(i)));
                asks.Add(a);
            }

            var l = root.Find("Popups/LoadingPopup");
            if (l != null)
                Loader.Try("Loading screen", () => Loading(l));
        }

        static void Draw(Ask a, string title, string body, List<KeyValuePair<string, Button>> keys)
        {
            if (a.Box != null)
            {
                a.Box.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(a.Box.gameObject);
            }

            int layer = Ui.Layer;
            Ui.Layer = a.Page.gameObject.layer;
            const float w = 720;
            var dark = Ui.Box(a.Page, "Shade", 0, 0, 1526, 1024);
            a.Box = dark;
            var di = Ui.Fill(dark, 16, new Color(0, 0, 0, BigMenu.Open ? .8f : 0), false, true);
            var r = Ui.Box(dark, "Panel", (1526 - w) / 2, 300, w, 300);
            var face = Ui.Fill(r, 16, Ui.Back, false, true);
            var top = Ui.Box(r, "Bar", 0, 0, w, 76);
            Ui.Fill(top, 16, Ui.Bar);
            var low = Ui.Box(top, "Fill", 0, 56, w, 20).gameObject.AddComponent<Image>();
            low.color = Ui.Bar;
            low.raycastTarget = false;
            Ui.Line(top, title, 28, 0, w - 56, 76, 26, Ui.Bright, TextAnchor.MiddleLeft, true);
            float y = 100;
            y += Ui.Lines(r, body, 28, y, w - 56, 360, 21, Ui.Bright) + 24;
            a.Fill = null;
            if (a.Bar != null && a.Bar.gameObject.activeSelf)
            {
                Ui.Fill(Ui.Box(r, "Way", 28, y, w - 56, 10), 5, Ui.Card);
                var f = Ui.Box(r, "Done", 28, y, w - 56, 10);
                a.Fill = Ui.Accent(Ui.Fill(f, 5, Ui.Bright));
                y += 34;
            }

            y += 6;
            float x = 28, kw = (w - 56 - 12 * (keys.Count - 1)) / Math.Max(1, keys.Count);
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                var b = Ui.Press(r, k.Key, x, y, kw, 66, () => k.Value.onClick.Invoke());
                if (i == keys.Count - 1)
                    Ui.Main(b, k.Key, kw, 66, 21);
                else
                    Ui.Line(b, k.Key, 10, 0, kw - 20, 66, 21, Ui.Bright, TextAnchor.MiddleCenter, true);
                x += kw + 12;
            }

            if (keys.Count > 0)
                y += 66;
            y += 28;
            r.sizeDelta = new Vector2(w, y);
            r.anchoredPosition = new Vector2((1526 - w) / 2, -(1024 - y) / 2);
            Ui.Layer = layer;
        }

        static void Questions()
        {
            foreach (var a in asks)
            {
                if (a.Page == null || !a.Page.gameObject.activeInHierarchy)
                {
                    a.Was = "";
                    continue;
                }

                foreach (var g in a.Under)
                    if (g != null && (g.alpha != 0 || g.blocksRaycasts))
                    {
                        g.alpha = 0;
                        g.blocksRaycasts = false;
                    }

                var keys = a.Keys.Where(k => k != null && k.gameObject.activeInHierarchy).Select(k =>
                {
                    var t = k.gameObject.name == "ExitButton" ? null : T(k.transform, "Text");
                    return new KeyValuePair<string, Button>(
                        t == null || string.IsNullOrEmpty(t.text) ? "Close" : Calm(t.text), k);
                }).ToList();
                string title = a.Title == null ? "" : Calm(a.Title.text), body = a.Body.text ?? "";
                var now = title + "|" + body + "|" + string.Join(",", keys.Select(k => k.Key).ToArray())
                + (a.Bar != null && a.Bar.gameObject.activeSelf);
                if (now != a.Was)
                {
                    a.Was = now;
                    Draw(a, title, body, keys);
                }

                if (a.Fill != null)
                {
                    var b = a.Bar.GetComponent<Image>();
                    Fill(a.Fill, b == null ? 0 : b.fillAmount, 664);
                }
            }
        }

        internal static string Calm(string s)
        {
            s = Text.OneLine(s ?? "", 80);
            return s.Length > 2 && s == s.ToUpperInvariant()
                ? s.Substring(0, 1) + s.Substring(1).ToLowerInvariant()
                : s;
        }

        static void Fill(Image i, float v, float w)
        {
            var r = i.rectTransform;
            float x = Math.Max(10, w * Math.Min(1, Math.Max(0, v)));
            if (Math.Abs(r.sizeDelta.x - x) > .5f)
                r.sizeDelta = new Vector2(x, r.sizeDelta.y);
        }

        static Transform Need(Transform t, string path)
        {
            var f = t.Find(path);
            if (f == null)
                throw new MissingMemberException("not on the loading screen: " + path);
            return f;
        }

        static void Hide(Transform t, params string[] names)
        {
            foreach (var n in names)
            {
                var f = t.Find(n);
                if (f != null)
                    Theme.Hide(f.GetComponent<Graphic>());
            }
        }

        static void Put(Transform t, float x, float y, float w, float h)
        {
            var r = t.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
            r.localScale = Vector3.one;
        }

        static void Size(Transform t, int size, TextAnchor how)
        {
            var x = t.GetComponent<OldText>();
            if (x == null)
                return;
            Theme.Leave(x);
            if (Theme.Plain != null)
                x.font = Theme.Plain;
            x.color = Ui.Bright;
            x.resizeTextForBestFit = false;
            x.fontSize = size;
            x.alignment = how;
            x.verticalOverflow = VerticalWrapMode.Overflow;
        }

        static void Loading(Transform l)
        {
            foreach (var n in new[] { "ProgressPanel", "MirroredElements/ProgressPanel (1)" })
            {
                var p = l.Find(n + "/Parent_Loading_Progress");
                if (p == null)
                    continue;
                Hide(p, "Decoration_Left", "Decoration_Right");
                var back = Need(p, "Panel_Backdrop");
                Put(back, 0, 0, 960, 176);
                var bi = back.GetComponent<Image>();
                if (bi != null)
                {
                    Theme.Leave(bi);
                    bi.overrideSprite = Ui.Shape(16, false);
                    bi.type = Image.Type.Sliced;
                    bi.color = new Color(9 / 255f, 9 / 255f, 11 / 255f, .6f);
                }

                var e = Need(p, "Loading Elements");
                foreach (var b in new[] { "LOADING_BAR_BG", "LOADING_BAR" })
                {
                    var t = Need(e, b);
                    Put(t, 0, -38, 860, 14);
                    var i = t.GetComponent<Image>();
                    Theme.Leave(i);
                    i.overrideSprite = Theme.Picture(Paint.Pill(1720, 28), 1720, 28);
                    i.color = b == "LOADING_BAR" ? Ui.Bright : Ui.C("26262b");
                }

                Put(Need(e, "txt_Percent"), -215, 24, 430, 72);
                Size(e.Find("txt_Percent"), 41, TextAnchor.MiddleLeft);
                Put(Need(e, "txt_LOADING_Size"), 215, 24, 430, 72);
                Size(e.Find("txt_LOADING_Size"), 26, TextAnchor.MiddleRight);
                var go = p.Find("GoButton");
                if (go != null)
                    White(go);
            }

            foreach (var r in l.GetComponentsInChildren<MeshRenderer>(true))
                if (r.gameObject.name.EndsWith("Frame"))
                {
                    var m = r.material;
                    if (m != null && m.HasProperty("_SpecColor"))
                        m.SetColor("_SpecColor", new Color(.09f, .09f, .1f, 1));
                    if (m != null && m.HasProperty("_Color"))
                        m.SetColor("_Color", new Color(.05f, .05f, .055f, 1));
                }
        }

        static void White(Transform button)
        {
            var r = button.GetComponent<RectTransform>();
            r.sizeDelta = new Vector2(r.sizeDelta.x - 26, r.sizeDelta.y - 26);
            var i = button.GetComponent<Image>();
            if (i != null)
            {
                Theme.Leave(i);
                i.overrideSprite = Ui.Shape(12, false);
                i.type = Image.Type.Sliced;
                i.color = Ui.Bright;
            }

            var b = button.GetComponent<Button>();
            if (b != null)
            {
                var c = b.colors;
                c.normalColor = c.selectedColor = new Color(.86f, .86f, .86f, 1);
                c.highlightedColor = Color.white;
                c.pressedColor = new Color(.65f, .65f, .65f, 1);
                c.colorMultiplier = 1;
                b.colors = c;
            }

            var t = button.Find("Text");
            var x = t == null ? null : t.GetComponent<OldText>();
            if (x == null)
                return;
            Theme.Leave(x);
            if (Theme.Plain != null)
                x.font = Theme.Plain;
            x.color = Ui.Back;
        }

        internal static void Tick()
        {
            Questions();
        }
    }
}
