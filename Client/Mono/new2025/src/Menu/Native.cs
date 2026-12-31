// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

namespace MonoVRC
{
    static class Native
    {
        const string QM = "CanvasGroup/Container/Window/QMParent/";
        const string Links = QM + "Menu_Dashboard/ScrollRect/Viewport/VerticalLayoutGroup/Buttons_QuickLinks/";

        static readonly string[] squares =
        {
            Links + "Button_Worlds", Links + "Button_Avatars", Links + "Button_Social", Links + "Button_ViewGroups"
        };

        static GameObject prefab;
        static bool looked;

        static GameObject Prefab()
        {
            if (looked)
                return prefab;
            looked = true;
            foreach (var p in squares)
            {
                var t = Menu.Root.Find(p);
                if (t != null && t.GetComponent<Button>() != null)
                {
                    prefab = t.gameObject;
                    break;
                }
            }

            if (prefab == null)
                MelonLoader.MelonLogger.Warning("MONO: the game's square button wasn't found.");
            return prefab;
        }

        internal static RectTransform Square(
            Transform to, string what, string icon, float x, float y, float w, float h, Action act,
            Color? tint = null, bool opens = false)
        {
            if (Menu.Big)
                return Drawn(to, what, icon, x, y, w, h, act, tint, opens);
            var pf = Prefab();
            if (pf == null)
                return null;
            try
            {
                var o = UnityEngine.Object.Instantiate(pf, to);
                o.name = Art.Mark + (string.IsNullOrEmpty(what) ? icon : what);
                o.layer = Art.Layer;
                o.SetActive(true);
                foreach (var tip in o.GetComponents<UiTip>())
                    UnityEngine.Object.DestroyImmediate(tip);
                var r = o.GetComponent<RectTransform>();
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
                r.anchoredPosition = new Vector2(x, -y);
                r.sizeDelta = new Vector2(w, h);

                var label = Label(o.transform);
                if (label != null)
                {
                    var style = label.GetComponent<Il2CppVRC.UI.Core.Styles.StyleElement>();
                    if (style != null)
                        UnityEngine.Object.DestroyImmediate(style);
                    label.text = what ?? "";
                    label.color = Art.Accent;
                }

                var img = IconOf(o.transform);
                if (img != null && icon != null)
                {
                    img.overrideSprite = Art.Icon(icon);
                    img.sprite = Art.Icon(icon);
                    img.color = tint ?? Art.Accent;
                }
                else if (img != null)
                {
                    img.gameObject.SetActive(false);
                    if (label != null)
                    {
                        Art.Stretch(label.rectTransform);
                        label.alignment = TextAlignmentOptions.Center;
                    }
                }

                foreach (var n in new[] { "Badge_MMJump", "Badge_Close" })
                {
                    var c = o.transform.Find(n);
                    if (c != null)
                        c.gameObject.SetActive(opens && n == "Badge_MMJump");
                }

                var b = o.GetComponent<GameButton>();
                b._sendAnalytics = false;
                b.onClick = new Button.ButtonClickedEvent();
                b.onClick.AddListener(new Action(() => Menu.Guard(what, act)));
                return r;
            }
            catch (Exception e)
            {
                MelonLoader.MelonLogger.Warning("MONO: couldn't dress the game's button (" + what + "): " + e.Message);
                return null;
            }
        }

        static RectTransform Drawn(
            Transform to, string what, string icon, float x, float y, float w, float h, Action act, Color? tint, bool opens)
        {
            var r = Art.Press(to, string.IsNullOrEmpty(what) ? icon : what, new Spot(x, y, w, h), act);
            const float size = 78;
            if (icon != null)
                Art.Picture(r, icon, (w - size) / 2, 24, size, tint ?? Art.Accent);
            float from = icon == null ? 6 : 108;
            var t = Art.Text(r, what ?? "", 6, from, w - 12, h - from - 6, 24, Art.Accent, TextAlignmentOptions.Center, true, true);
            t.enableAutoSizing = true;
            t.fontSizeMin = 14;
            t.fontSizeMax = 24;
            t.lineSpacing = -20;
            if (opens)
                Art.Picture(r, "corner", w - 30, 14, 16, Art.Accent);
            return r;
        }

        static TextMeshProUGUI Label(Transform o)
        {
            var t = o.Find("TextLayoutParent/Text_H4");
            if (t != null)
            {
                var tm = t.GetComponent<TextMeshProUGUI>();
                if (tm != null)
                    return tm;
            }

            return o.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault();
        }

        static Image IconOf(Transform o)
        {
            var t = o.Find("Icons/Icon");
            if (t != null)
            {
                var im = t.GetComponent<Image>();
                if (im != null)
                    return im;
            }

            foreach (var im in o.GetComponentsInChildren<Image>(true))
                if (!im.gameObject.name.StartsWith(Art.Mark) && im.sprite != null
                    && im.gameObject.name.ToLowerInvariant().Contains("icon"))
                    return im;
            return null;
        }
    }
}
