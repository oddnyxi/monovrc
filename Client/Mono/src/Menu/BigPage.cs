// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace MonoVRC
{
    static class BigPage
    {
        const string Tab = "Backdrop/Header/Tabs/ViewPort/Content/SettingsPageTab/Button", Under = "Screens/Settings";
        const float Left = 430, Top = 226, High = 770;

        static readonly List<KeyValuePair<Action, GameObject>> lit = new List<KeyValuePair<Action, GameObject>>();
        static Menu.Host host;
        static GameObject page, under, safety;
        static CanvasGroup veil;
        static RectTransform note;
        static TextMeshProUGUI said;
        static Image face;
        static OldText word;
        static bool seen;
        static float since;

        internal static bool Up { get; private set; }

        internal static void Build(Transform root)
        {
            under = BigMenu.Need(Under).gameObject;
            BigMenu.Need(Tab);
            var other = root.Find("Screens/Settings_Safety");
            safety = other == null ? null : other.gameObject;
            var g = under.GetComponent<CanvasGroup>();
            veil = g != null ? g : under.AddComponent<CanvasGroup>();

            var all = Art.Box(BigMenu.Need("Screens"), "Page", 0, 0, BigMenu.Width, BigMenu.Height);
            all.anchorMin = all.anchorMax = all.pivot = new Vector2(.5f, .5f);
            all.anchoredPosition = Vector2.zero;
            page = all.gameObject;
            page.SetActive(false);

            var side = Art.Box(all, "Side", 30, 122, 350, 878);
            Art.Pane(side, true);
            Art.Picture(side, "mono", 26, 14, 88, Art.Accent);
            Art.Text(side, Spec.Name, 128, 20, 210, 76, 40, Art.Accent, TextAlignmentOptions.Left, true);
            int i = 0;
            foreach (var m in Pages.Menus)
            {
                var to = m.Page;
                var s = new Spot(16, 112 + i++ * 68, 318, 60);
                var r = Art.Press(side, m.Name, s, () => Menu.Begin(host, to));
                var on = Art.Box(r, "Lit", 0, 0, s.W, s.H);
                on.SetSiblingIndex(0);
                Art.Fill(on, 10, Art.Hex(Spec.Lit));
                on.gameObject.SetActive(false);
                Art.Picture(r, m.Icon, 20, 11, 38, Art.Accent);
                Art.Text(r, m.Name, 80, 0, s.W - 90, s.H, 26, Art.Accent, TextAlignmentOptions.Left, true);
                lit.Add(new KeyValuePair<Action, GameObject>(to, on.gameObject));
            }

            host = new Menu.Host { Page = page, Big = true, Layer = root.gameObject.layer };
            Art.Bare(all, "Back", "goback", new Spot(Left + Spec.Left - 6, 126, 76, 76), 66, Menu.Back);
            host.Title = Art.Text(all, "", Left + 150, 127, 800, 74, 50, Art.Accent, TextAlignmentOptions.Left, true);
            var view = Art.Box(all, "View", Left, Top, Spec.Size, High);
            Art.Fill(view, 0, new Color(0, 0, 0, 0), true);
            view.gameObject.AddComponent<RectMask2D>();
            var body = Art.Box(view, "Body", 0, 0, Spec.Size, High);
            host.Body = body;
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = body;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 60;
            scroll.verticalScrollbar = Bar(all, new Spot(Left + Spec.Size + 14, Top, 14, High));
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            var n = new Spot(Left + Spec.Left, 926, Spec.Wide, 70);
            note = Art.Box(all, "Notice", n);
            Art.Fill(note, 12, Art.Hex(Spec.Lit));
            said = Art.Text(note, "", 20, 0, n.W - 40, n.H, 24, Color.white, TextAlignmentOptions.Center, true, true);
            note.gameObject.SetActive(false);

            Menu.Begin(host, Pages.Menus[0].Page, true);
            Key();
        }

        static Scrollbar Bar(Transform to, Spot s)
        {
            var r = Art.Box(to, "Bar", s);
            Art.Fill(r, s.W / 2, Art.Edge, true);
            var h = Art.Box(r, "Grip", 0, 0, 0, 0);
            Art.Stretch(h);
            var face = Art.Fill(h, s.W / 2, Art.Low, true);
            var b = r.gameObject.AddComponent<Scrollbar>();
            b.handleRect = h;
            b.targetGraphic = face;
            b.direction = Scrollbar.Direction.BottomToTop;
            return b;
        }

        static void Key()
        {
            var row = BigMenu.Need("Backdrop/Header/Tabs/ViewPort/Content");
            const float w = 210, h = 105, gap = 10;
            var r = Art.Box(row, "Tab", 0, 0, w, h);
            r.SetAsLastSibling();
            var l = r.gameObject.AddComponent<LayoutElement>();
            l.minWidth = l.preferredWidth = w;
            l.minHeight = l.preferredHeight = h;
            var other = BigMenu.Need(Tab);
            var theirs = other.parent.GetComponent<Image>();
            face = r.gameObject.AddComponent<Image>();
            face.sprite = theirs.sprite;
            face.type = theirs.type;
            face.pixelsPerUnitMultiplier = theirs.pixelsPerUnitMultiplier;
            face.raycastTarget = false;
            var hit = Art.Box(r, "Button", gap, gap, w - 2 * gap, h - 2 * gap);
            var b = hit.gameObject.AddComponent<Button>();
            b.targetGraphic = Art.Fill(hit, 0, new Color(0, 0, 0, 0), true);
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(new Action(() => Menu.Guard("MONO tab", Open)));
            var like = BigMenu.Need(Tab + "/Text").GetComponent<OldText>();
            word = Art.Box(hit, "Word", 0, 0, w - 2 * gap, h - 2 * gap).gameObject.AddComponent<OldText>();
            word.font = like.font;
            word.fontSize = like.fontSize;
            word.fontStyle = like.fontStyle;
            word.alignment = TextAnchor.MiddleCenter;
            word.horizontalOverflow = HorizontalWrapMode.Overflow;
            word.verticalOverflow = VerticalWrapMode.Overflow;
            word.raycastTarget = false;
            word.supportRichText = false;
            word.text = Spec.Name;
            Colour();
        }

        internal static void Open()
        {
            if (Up)
                return;
            if (!under.activeInHierarchy || safety != null && safety.activeInHierarchy)
                BigMenu.Need(Tab).GetComponent<Button>().onClick.Invoke();
            Up = true;
            seen = false;
            since = Time.unscaledTime;
            page.transform.SetAsLastSibling();
            page.SetActive(true);
            Menu.Refresh();
            Tick();
        }

        internal static void Close()
        {
            if (!Up)
                return;
            Up = false;
            page.SetActive(false);
            Veil(1);
            Colour();
        }

        static void Veil(float a)
        {
            if (veil == null)
                return;
            veil.alpha = a;
            veil.blocksRaycasts = veil.interactable = a > 0;
        }

        static void Colour()
        {
            face.color = Up ? Art.Accent : Art.Edge;
            word.color = Art.Accent;
        }

        internal static void Tick()
        {
            if (!Up)
                return;
            bool there = under.activeInHierarchy;
            seen |= there;
            if (!there && (seen || Time.unscaledTime > since + 2))
            {
                if (!seen)
                    MelonLogger.Warning("The game didn't open the page ours lies on, so ours is closed again.");
                Close();
                return;
            }

            Veil(0);
            Colour();
            var on = host.First;
            foreach (var l in lit)
                if (l.Value.activeSelf != (l.Key == on))
                    l.Value.SetActive(l.Key == on);
            bool say = Toast.Shown.Count > 0 && !Hud.TopOn;
            if (note.gameObject.activeSelf != say)
                note.gameObject.SetActive(say);
            if (say && said.text != Toast.Last)
                said.text = Toast.Last;
        }
    }
}
