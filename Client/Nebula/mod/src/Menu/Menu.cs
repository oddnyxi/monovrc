// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NebulaLoader
{
    sealed class Page
    {
        internal const float Left = 64, Width = 896, Gap = 24, Space = 32;
        internal readonly string Title;
        internal readonly Page Parent;
        internal readonly Action<Page> OnShow;
        internal float High = 8;
        readonly List<GameObject> parts = new List<GameObject>();

        readonly List<KeyValuePair<TextMeshProUGUI, Func<string>>> live =
            new List<KeyValuePair<TextMeshProUGUI, Func<string>>>();

        char kind;
        int count;
        float rowAt;
        RectTransform card;
        float cardHigh;

        internal Page(string title, Page parent, Action<Page> onShow = null)
        {
            Title = title;
            Parent = parent;
            OnShow = onShow;
        }

        T Own<T>(T r)
            where T : Component
        {
            parts.Add(r.gameObject);
            return r;
        }

        internal Page Header(string text)
        {
            kind = ' ';
            High += High > 8 ? 20 : 0;
            Own(
                Ui.Accent(
                    Ui.Text(Menu.Body, text, Left, High, Width, 44, 28, Ui.Bright, TextAlignmentOptions.Left, true)));
            High += 56;
            return this;
        }

        internal Page Button(string text, string about, string icon, Action act, bool more = false)
        {
            bool wide = !string.IsNullOrEmpty(about);
            char k = wide ? 'w' : 't';
            int per = wide ? 2 : 4;
            float h = wide ? 104 : 176, gap = wide ? Gap : Space, w = (Width - gap * (per - 1)) / per;
            int col = Next(k, per, h);
            Own(
                wide
                    ? Ui.Wide(Menu.Body, text, about, icon, Left + col * (w + gap), rowAt, w, h, act, more)
                    : Ui.Tile(Menu.Body, text, icon, Left + col * (w + gap), rowAt, w, h, act, more));
            return this;
        }

        internal Page Word(string text, Action act)
        {
            const float w = (Width - Gap * 3) / 4;
            int col = Next('l', 4, 72);
            var r = Own(Ui.Square(Menu.Body, text, Left + col * (w + Gap), rowAt, w, 72, act));
            Ui.Text(r, text, 8, 0, w - 16, 72, 22, Ui.Bright, TextAlignmentOptions.Center, true);
            return this;
        }

        internal Page Choice(string text, bool on, Action act)
        {
            const float w = (Width - Gap * 3) / 4;
            int col = Next('l', 4, 72);
            var r = Own(Ui.Square(Menu.Body, text, Left + col * (w + Gap), rowAt, w, 72, act));
            var t = Ui.Text(r, text, 8, 0, w - 16, 72, 22, Ui.Bright, TextAlignmentOptions.Center, true);
            if (on)
            {
                Ui.Accent(r.GetComponent<Image>());
                Ui.Lit(r.GetComponent<Button>());
                Ui.Ink(t);
            }

            return this;
        }

        int Next(char k, int per, float h)
        {
            if (kind != k)
            {
                Room();
                kind = k;
                count = 0;
            }

            int col = count++ % per;
            if (col == 0)
            {
                rowAt = High;
                High += h + Gap;
            }

            return col;
        }

        void Room()
        {
            if (kind == 'c')
                High += Gap;
        }

        internal Page Link(string text, string about, string icon, Page to)
        {
            return Button(text, about, icon, () => Menu.Show(to), true);
        }

        internal Page Status(Func<string> say)
        {
            Room();
            kind = ' ';
            var r = Own(Ui.Flat(Menu.Body, "Status", Left, High, Width, 72));
            live.Add(
                new KeyValuePair<TextMeshProUGUI,
                Func<string>>(Ui.Text(r, say(), 28, 0, Width - 56, 72, 24, Ui.Bright), say));
            High += 72 + Gap;
            return this;
        }

        RectTransform Grow(float h, out float y)
        {
            if (kind != 'c')
            {
                Room();
                kind = 'c';
                card = Own(Ui.Panel(Menu.Body, "Card", Left, High, Width, 10, 18));
                card.GetComponent<Image>().color = Ui.Thin(Ui.Card);
                cardHigh = 0;
            }

            y = cardHigh;
            cardHigh += h;
            High += h;
            card.sizeDelta = new Vector2(Width, cardHigh);
            return card;
        }

        internal Page Switch(string text, string about, Func<bool> get, Action<bool> set)
        {
            float y;
            var c = Grow(84, out y);
            Menu.Switches.Add(Ui.Row(c, y, Width, text, about, get, set));
            return this;
        }

        internal Page Slider(string text, float min, float max, float now, Func<float, string> say, Action<float> set)
        {
            float y;
            var c = Grow(104, out y);
            Ui.Drag(c, y, Width, text, min, max, now, say, set);
            return this;
        }

        internal Page Self(string text, string about, Func<string> link, Action act, string rank = "Visitor")
        {
            Room();
            kind = ' ';
            var r = act == null
                ? Own(Ui.Flat(Menu.Body, "Self", Left, High, Width, 96))
                : Own(Ui.Square(Menu.Body, text, Left, High, Width, 96, act));
            Ui.Mug(r, 18, 16, 64, text, rank, () => link());
            Ui.Text(r, text, 102, 10, Width - 220, 44, 29, Ui.Bright, TextAlignmentOptions.Left, true);
            Ui.Text(r, about, 102, 50, Width - 220, 34, 20, Ui.Dim);
            if (act != null)
                Ui.Icon(r, "next", Width - 58, 35, 26, Ui.Dim);
            High += 96 + Gap;
            return this;
        }

        internal Page Face(
            string text, string about, Func<string> link, string rank, Action act, Func<bool> picked = null)
        {
            const float w = (Width - Gap) / 2;
            int col = Next('f', 2, 96);
            var r = Own(Ui.Square(Menu.Body, text, Left + col * (w + Gap), rowAt, w, 96, act));
            Ui.Mug(r, 18, 16, 64, text, rank, () => link());
            Ui.Text(r, text, 98, 12, w - 114, 36, 24, Ui.Bright, TextAlignmentOptions.Left, true);
            Ui.Text(r, about, 98, 47, w - 114, 32, 18, Ui.Dim);
            if (picked != null)
            {
                bool on = picked();
                var box = Ui.Fill(Ui.Box(r, "Tick", w - 60, 30, 36, 36), 10, Ui.Edge2);
                if (on)
                {
                    Ui.Accent(box);
                    Ui.Ink(Ui.Icon(box.transform, "check", 6, 6, 24, Ui.Bright));
                }
                else
                    Ui.Ring(box.transform, 36, 36, 10, Ui.Dim, 4);
            }

            return this;
        }

        internal Page Facts(params string[] f)
        {
            Room();
            kind = ' ';
            float h = 12;
            for (int i = 0; i + 1 < f.Length; i += 2)
                if (f[i + 1] != "")
                    h += 34;
            var r = Own(Ui.Box(Menu.Body, "Facts", Left, High, Width, h));
            float y = 0;
            for (int i = 0; i + 1 < f.Length; i += 2)
            {
                if (f[i + 1] == "")
                    continue;
                var t = Ui.Text(
                    r,
                    "<color=#" + Paint.Dim1 + ">" + f[i] + ":</color> <color=#" + Theme.Hex + ">" + f[i + 1]
                    + "</color>",
                    0, y, Width, 34, 22, Ui.Bright, TextAlignmentOptions.Center);
                t.richText = true;
                y += 34;
            }

            High += h + Gap;
            return this;
        }

        internal Page Danger(string text, string about, string icon, Action act)
        {
            return Button(text, about, icon, () => Twice(text, act));
        }

        internal Page Sure(string text, Action act)
        {
            return Word(text, () => Twice(text, act));
        }

        static string armed = "";
        static float armedTill;

        static void Twice(string text, Action act)
        {
            if (armed == text && Time.unscaledTime < armedTill)
            {
                armed = "";
                act();
            }
            else
            {
                armed = text;
                armedTill = Time.unscaledTime + 4;
                Toast.Say("Press again: " + text);
            }
        }

        internal static void Disarm()
        {
            armed = "";
        }

        internal void Clear()
        {
            foreach (var p in parts)
                UnityEngine.Object.Destroy(p);
            parts.Clear();
            live.Clear();
            kind = ' ';
            High = 8;
        }

        internal void Visible(bool on)
        {
            foreach (var p in parts)
                if (p != null)
                    p.SetActive(on);
        }

        internal void Tick()
        {
            foreach (var l in live)
            {
                var t = l.Value();
                if (l.Key.text != t)
                    l.Key.text = t;
            }
        }
    }

    static class Menu
    {
        const string Id = "QuickMenuNebula";
        internal static Transform Root, Body;
        static TextMeshProUGUI title;
        static GameObject back, page, tab;
        internal static readonly List<Switch> Switches = new List<Switch>();
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        internal static Page Now;
        internal static bool Ready;
        static bool gaveUp;
        static float next;

        internal static void Tick()
        {
            if (Ready)
            {
                Tab();
                if (Open)
                {
                    Ui.Mugs();
                    Switches.RemoveAll(s => s.Gone);
                    foreach (var s in Switches)
                        s.Tick();
                    if (Now != null)
                        Now.Tick();
                }

                return;
            }

            if (gaveUp || Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + 1;
            try
            {
                var ui = GameObject.Find("UserInterface");
                if (ui == null)
                    return;
                var q = ui.transform.Find("Canvas_QuickMenu(Clone)");
                if (q == null)
                    return;
                var pages = q.GetComponent<UiPages>();
                if (pages == null)
                    return;
                var known = pages.field_Private_Dictionary_2_String_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0;
                if (known == null || known.Count == 0)
                    return;
                Root = q;
                Build(pages);
                Ready = true;
                Theme.Watch(q.gameObject, false);
                MelonLogger.Msg("Quick menu ready.");
            }
            catch (Exception e)
            {
                gaveUp = true;
                MelonLogger.Error(
                    "The new quick menu could not be made, so this run keeps the game's own. Send this line and the next ones over: "
                    + e);
                Shell.Undo();
                foreach (var o in new[] { tab, page })
                    if (o != null)
                        UnityEngine.Object.Destroy(o);
            }
        }

        internal static bool Open
        {
            get
            {
                return page != null && page.activeInHierarchy;
            }
        }

        internal static Transform Need(string path)
        {
            var t = Root.Find(path);
            if (t == null)
                throw new MissingMemberException("not in the quick menu: " + path);
            return t;
        }

        static void Build(UiPages pages)
        {
            const string All = "Container/Window/QMParent/";
            var tabs = Need("Container/Window/Page_Buttons_QM/HorizontalLayoutGroup");
            var tabFrom = Need("Container/Window/Page_Buttons_QM/HorizontalLayoutGroup/Page_AudioSettings").gameObject;
            var dev = Need(All + "Menu_DevTools").gameObject;
            Ui.Layer = dev.layer;
            Ui.Font = Need(All + "Menu_Dashboard/Header_H1/LeftItemContainer/Text_Title")
                .GetComponent<TextMeshProUGUI>()
                .font;
            page = UnityEngine.Object.Instantiate(dev, dev.transform.parent);
            page.SetActive(false);
            page.name = "Menu_Nebula";
            foreach (var old in page.GetComponents<UiPage>())
                UnityEngine.Object.DestroyImmediate(old);
            var p = page.AddComponent<UiPage>();
            p.field_Public_String_0 = Id;
            p.field_Private_Boolean_1 = true;
            p.field_Protected_MonoBehaviourPublicObTrBoDiOb2StInBoObUnique_0 = pages;
            var stack = new Il2CppSystem.Collections.Generic.List<UiPage>();
            stack.Add(p);
            p.field_Private_List_1_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0 = stack;
            UnityEngine.Object.DestroyImmediate(page.transform.Find("Header_DevTools").gameObject);
            title = Ui.Accent(
                Ui.Text(page.transform, "", 64, 28, 800, 72, 46, Ui.Bright, TextAlignmentOptions.Left, true));
            var b = Ui.Square(page.transform, "Back", 64, 36, 56, 56, () =>
            {
                if (Now != null && Now.Parent != null)
                    Show(Now.Parent);
            }, 14);
            Ui.Accent(Ui.Icon(b, "back", 14, 14, 28, Ui.Bright));
            back = b.gameObject;
            var scroll = page.transform.Find("Scrollrect").GetComponent<ScrollRect>();
            scroll.enabled = true;
            scroll.vertical = true;
            scroll.horizontal = false;
            var bar = page.transform.Find("Scrollrect/Scrollbar");
            if (bar != null)
            {
                scroll.verticalScrollbar = null;
                bar.gameObject.SetActive(false);
            }

            Body = page.transform.Find("Scrollrect/Viewport/VerticalLayoutGroup");
            for (int i = Body.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(Body.GetChild(i).gameObject);
            foreach (var g in new Component[]
            {
                Body.GetComponent<ContentSizeFitter>(),
                Body.GetComponent<VerticalLayoutGroup>()
            }

            )
                if (g != null)
                    UnityEngine.Object.DestroyImmediate(g);
            Pages.Build();
            Show(Pages.Hub);
            pages.field_Private_Dictionary_2_String_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0.Add(Id, p);
            var list = pages.field_Public_ArrayOf_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0.ToList();
            list.Add(p);
            pages.field_Public_ArrayOf_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0 = list.ToArray();
            tab = UnityEngine.Object.Instantiate(tabFrom, tabs);
            tab.name = "Page_Nebula";
            tab.transform.SetAsFirstSibling();
            var t = tab.GetComponent<UiTab>();
            t.field_Public_String_0 = Id;
            t.field_Private_MonoBehaviourPublicObTrBoDiOb2StInBoObUnique_0 = pages;
            tab.SetActive(true);
            tab.GetComponent<Button>().onClick.AddListener(new Action(() =>
            {
                if (!jumping)
                    Show(Pages.Hub);
            }));
            var ti = tab.transform.Find("Icon");
            tabIcon = ti == null ? null : ti.GetComponent<Image>();
            if (tabIcon != null)
                Theme.Leave(tabIcon);
            Shell.Build(Root);
        }

        internal static void Show(Page p)
        {
            bool same = Now == p;
            if (!same)
                Page.Disarm();
            if (Now != null)
                Now.Visible(false);
            Now = p;
            if (p.OnShow != null)
                Guard(p.Title, () => p.OnShow(p));
            p.Visible(true);
            p.Tick();
            bool sub = p.Parent != null;
            back.SetActive(sub);
            title.text = p.Title;
            title.GetComponent<RectTransform>().anchoredPosition = new Vector2(sub ? 140 : 64, -28);
            var r = Body.GetComponent<RectTransform>();
            r.sizeDelta = new Vector2(r.sizeDelta.x, p.High + 24);
            if (!same)
                r.anchoredPosition = new Vector2(r.anchoredPosition.x, 0);
        }

        internal static void Jump(Page p)
        {
            jumping = true;
            try
            {
                tab.GetComponent<Button>().onClick.Invoke();
            }
            finally
            {
                jumping = false;
            }

            Show(p);
        }

        static bool jumping;
        static Image tabIcon;

        static void Tab()
        {
            if (tabIcon == null)
                return;
            var s = Icon("moon");
            if (tabIcon.overrideSprite != s)
            {
                tabIcon.overrideSprite = s;
                tabIcon.type = Image.Type.Simple;
            }

            var c = Open ? Ui.OnAccent : Theme.Colour;
            if (tabIcon.color != c)
                tabIcon.color = c;
        }

        internal static void Guard(string what, Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                MelonLogger.Error(what + ": " + e);
                Toast.Say(what + " didn't work. The log says why.");
            }
        }

        internal static Sprite Icon(string name)
        {
            Sprite s;
            if (sprites.TryGetValue(name, out s) && s != null)
                return s;
            const int n = 128;
            var a = Icons.Draw(name, n);
            var b = new byte[a.Length * 4];
            for (int i = 0; i < a.Length; i++)
            {
                b[i * 4] = b[i * 4 + 1] = b[i * 4 + 2] = 255;
                b[i * 4 + 3] = (byte)(a[i] * 255);
            }

            s = Theme.Picture(b, n, n);
            s.name = "Nebula icon";
            return sprites[name] = s;
        }

        static bool added;
        static Transform who;

        internal static void AddToSelectedUser(Action<Transform> fill)
        {
            if (added)
                return;
            added = true;
            who = Need("Container/Window/QMParent/Menu_SelectedUser_Local");
            var r = Ui.Box(who.Find("ScrollRect/Viewport/VerticalLayoutGroup"), "Selected", 0, 0, 1024, 210);
            var l = r.gameObject.AddComponent<LayoutElement>();
            l.minHeight = l.preferredHeight = 210;
            l.minWidth = l.preferredWidth = 1024;
            Ui.Text(r, "Nebula", 68, 8, 600, 40, 22, Ui.Dim, TextAlignmentOptions.Left, true);
            fill(r);
        }

        internal static string SelectedName()
        {
            foreach (var n in new[] { "Text_Username_Friend", "Text_Username_NonFriend" })
            {
                var t = who.Find("ScrollRect/Viewport/VerticalLayoutGroup/UserProfile_Compact/PanelBG/Info/" + n);
                if (t != null && t.gameObject.activeSelf)
                    return t.GetComponent<TextMeshProUGUI>().text;
            }

            return null;
        }
    }
}
