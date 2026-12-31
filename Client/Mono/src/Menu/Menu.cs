// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MonoVRC
{
    static class Menu
    {
        const string Id = "QuickMenuMonoVRC";
        internal const string TabName = "Page_MonoVRC";
        internal static Transform Root;
        static GameObject tab;

        internal sealed class Host
        {
            internal Transform Body;
            internal GameObject Page;
            internal TextMeshProUGUI Title;
            internal int Layer;
            internal bool Big;

            internal readonly Stack<Action> Stack = new Stack<Action>();

            internal Action First
            {
                get { return Stack.Count == 0 ? null : Stack.Last(); }
            }
        }

        static readonly Host quick = new Host();
        static Host here = quick, big;

        internal static Transform Body
        {
            get { return here.Body; }
        }

        internal static bool Big
        {
            get { return here.Big; }
        }

        static GameObject page
        {
            get { return here.Page; }
        }

        static Stack<Action> stack
        {
            get { return here.Stack; }
        }

        static void Use(Host h)
        {
            if (here == h)
                return;
            here = h;
            stale = true;
        }

        internal static void Begin(Host h, Action screen, bool quietly = false)
        {
            if (h.Big)
                big = h;
            h.Stack.Clear();
            h.Stack.Push(screen);
            if (quietly)
                return;
            Use(h);
            stale = top = true;
        }

        internal static bool Ready;
        static bool gaveUp;
        static float next;

        static float high, rowAt;
        static int count;
        static char kind;

        static bool stale, top;
        static float slow;
        static Func<int> watch;
        static int watched;
        static readonly List<KeyValuePair<TextMeshProUGUI, Func<string>>> live =
            new List<KeyValuePair<TextMeshProUGUI, Func<string>>>();

        internal static bool Open
        {
            get { return page != null && page.activeInHierarchy; }
        }

        internal static void Tick()
        {
            if (Ready)
            {
                Keep();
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
                MelonLogger.Msg("MONO menu ready.");
                Shell.Build();
                Theme.Watch(q.gameObject);
                Journal.Add("MONO", "MONO " + Loader.Version + " is ready");
            }
            catch (Exception e)
            {
                gaveUp = true;
                MelonLogger.Error(
                    "MONO's menu couldn't be made, so this run keeps the game's own. Send this over: " + e);
                foreach (var o in new[] { tab, page })
                    if (o != null)
                        UnityEngine.Object.Destroy(o);
            }
        }

        static void Keep()
        {
            Shell.Tick();
            if (quick.Page.activeInHierarchy)
                Use(quick);
            else if (big != null && big.Page.activeInHierarchy)
                Use(big);
            if (stale)
                Render();
            if (!Open || Time.unscaledTime < slow)
                return;
            slow = Time.unscaledTime + .5f;
            foreach (var l in live)
            {
                var s = l.Value();
                if (l.Key.text != s)
                    l.Key.text = s;
            }

            if (watch != null && watch() != watched)
                Refresh();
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
            Art.Layer = dev.layer;
            Art.Font = Need(All + "Menu_Dashboard/Header_H1/LeftItemContainer/Text_Title")
                .GetComponent<TextMeshProUGUI>()
                .font;

            var page = quick.Page = UnityEngine.Object.Instantiate(dev, dev.transform.parent);
            page.SetActive(false);
            page.name = "Menu_MonoVRC";
            foreach (var old in page.GetComponents<UiPage>())
                UnityEngine.Object.DestroyImmediate(old);
            var p = page.AddComponent<UiPage>();
            p.field_Public_String_0 = Id;
            p.field_Private_Boolean_1 = true;
            p.field_Protected_MonoBehaviourPublicObTrBoDiOb2StInBoObUnique_0 = pages;
            var one = new Il2CppSystem.Collections.Generic.List<UiPage>();
            one.Add(p);
            p.field_Private_List_1_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0 = one;
            UnityEngine.Object.DestroyImmediate(page.transform.Find("Header_DevTools").gameObject);

            quick.Layer = Art.Layer;
            quick.Title = Art.Text(
                page.transform, "", 150, 26, 700, 74, 50, Art.Accent, TextAlignmentOptions.Left, true);
            Art.Bare(page.transform, "Back", "goback", new Spot(Spec.Left - 6, 25, 76, 76), 66, Back);
            Art.Bare(page.transform, "Big menu", "bigmenu", Spec.Expand, Spec.Expand.W, Shell.BigMenu);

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

            quick.Body = page.transform.Find("Scrollrect/Viewport/VerticalLayoutGroup");
            for (int i = Body.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(Body.GetChild(i).gameObject);
            foreach (var g in new Component[]
            {
                Body.GetComponent<ContentSizeFitter>(), Body.GetComponent<VerticalLayoutGroup>()
            })
                if (g != null)
                    UnityEngine.Object.DestroyImmediate(g);

            pages.field_Private_Dictionary_2_String_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0.Add(Id, p);
            var list = pages.field_Public_ArrayOf_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0.ToList();
            list.Add(p);
            pages.field_Public_ArrayOf_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0 = list.ToArray();

            tab = UnityEngine.Object.Instantiate(tabFrom, tabs);
            tab.name = TabName;
            tab.transform.SetAsFirstSibling();
            var t = tab.GetComponent<UiTab>();
            t.field_Public_String_0 = Id;
            t.field_Private_MonoBehaviourPublicObTrBoDiOb2StInBoObUnique_0 = pages;
            tab.SetActive(true);
            tab.GetComponent<Button>().onClick.AddListener(new Action(Reset));
            var ti = tab.transform.Find("Icon");
            var icon = ti == null ? null : ti.GetComponent<Image>();
            if (icon != null)
            {
                icon.overrideSprite = Art.Icon("mono");
                icon.sprite = Art.Icon("mono");
                icon.color = Art.Accent;
            }

            Reset();
            Render();
        }

        internal static void Reset()
        {
            Use(quick);
            stack.Clear();
            Open_(Pages.Hub);
        }

        internal static Action Current
        {
            get { return stack.Count == 0 ? null : stack.Peek(); }
        }

        internal static void Go(Action screen)
        {
            Open_(screen);
        }

        static void Open_(Action screen)
        {
            stack.Push(screen);
            stale = top = true;
        }

        internal static void Jump(Action screen)
        {
            tab.GetComponent<Button>().onClick.Invoke();
            Reset();
            if (screen != null)
                Go(screen);
        }

        internal static void Back()
        {
            if (stack.Count > 1)
                stack.Pop();
            else if (!here.Big)
                Shell.Launchpad();
            stale = top = true;
        }

        internal static void Refresh()
        {
            stale = true;
        }

        static void Render()
        {
            stale = false;
            if (Body == null || stack.Count == 0)
                return;
            live.Clear();
            watch = null;
            for (int i = Body.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(Body.GetChild(i).gameObject);
            high = 8;
            count = 0;
            kind = ' ';
            int layer = Art.Layer;
            Art.Layer = here.Layer;
            Guard("screen", stack.Peek());
            Art.Layer = layer;
            var r = Body.GetComponent<RectTransform>();
            r.sizeDelta = new Vector2(r.sizeDelta.x, high + 24);
            Theme.Soon();
            if (top)
                r.anchoredPosition = new Vector2(r.anchoredPosition.x, 0);
            top = false;
        }

        internal static void Title(string s)
        {
            here.Title.text = s;
        }

        static void Fresh(char k)
        {
            if (kind == k)
                return;
            kind = k;
            count = 0;
        }

        internal static void Head(string s)
        {
            Fresh(' ');
            high += high > 8 ? 12 : 0;
            Art.Text(Body, s, Spec.Left, high, Spec.Wide, 40, 28, Art.Accent, TextAlignmentOptions.Left, true);
            high += 54;
        }

        internal static TextMeshProUGUI Info(string s)
        {
            Fresh(' ');
            var t = Art.Text(Body, s, Spec.Left, high, Spec.Wide, 34, 22, Art.Dim);
            high += 40;
            return t;
        }

        internal static void Line(Func<string> say)
        {
            live.Add(new KeyValuePair<TextMeshProUGUI, Func<string>>(Info(say()), say));
            high += 14;
        }

        internal static void Watch(Func<int> what)
        {
            watch = what;
            watched = what();
        }

        static float Place()
        {
            Fresh('t');
            int col = count++ % Spec.Row;
            if (col == 0)
            {
                rowAt = high;
                high += Spec.TileDown;
            }

            return Spec.Left + col * Spec.TileStep;
        }

        internal static void Tile(string label, string icon, Action act)
        {
            Native.Square(Body, label, icon, Place(), rowAt, Spec.TileW, Spec.TileH, act);
        }

        internal static void Into(string label, string icon, Action screen)
        {
            Native.Square(
                Body, label, icon, Place(), rowAt, Spec.TileW, Spec.TileH, () => Go(screen), null, true);
        }

        internal static void Down(float y)
        {
            if (here.Big)
                return;
            var c = new UnhollowerBaseLib.Il2CppStructArray<Vector3>(4);
            Body.parent.GetComponent<RectTransform>().GetWorldCorners(c);
            float from = page.GetComponent<RectTransform>().rect.yMax - page.transform.InverseTransformPoint(c[1]).y;
            if (from >= 0 && from < y)
                high = y - from;
        }

        internal static void Block(string s, int lines)
        {
            Lines(lines).text = s;
        }

        internal static TextMeshProUGUI Lines(int lines)
        {
            Fresh(' ');
            float h = lines * 26 + 10;
            var t = Art.Lines(Body, Spec.Left, high, Spec.Wide, h, 19, Art.Hex(Spec.Said));
            high += h;
            return t;
        }

        internal static void Live(TextMeshProUGUI t, Func<string> say)
        {
            t.text = say();
            live.Add(new KeyValuePair<TextMeshProUGUI, Func<string>>(t, say));
        }

        internal static void Toggle(string label, string icon, Func<bool> get, Action<bool> set)
        {
            Pick(label, icon, get(), () =>
            {
                set(!get());
                Refresh();
            });
        }

        internal static void Pick(string label, string icon, bool on, Action act)
        {
            var r = Native.Square(
                Body, label, icon, Place(), rowAt, Spec.TileW, Spec.TileH, act, on ? Art.Accent : Art.Low);
            if (on && r != null)
                Art.Picture(r, "tick", Spec.TileW - 46, 12, 34, Art.Accent);
        }

        internal static void Photo(string label, string file, bool on, Action act)
        {
            var r = Native.Square(Body, label, "picture", Place(), rowAt, Spec.TileW, Spec.TileH, act, Art.Edge);
            if (r == null)
                return;
            Backgrounds.Small(file, Art.Still(Art.Box(r, "Photo", 12, 12, Spec.TileW - 24, 102)));
            if (!on)
                return;
            Art.Fill(Art.Box(r, "Spot", Spec.TileW - 52, 6, 46, 46), 23, Art.Hex(Spec.Back));
            Art.Picture(r, "tick", Spec.TileW - 46, 12, 34, Art.Accent);
        }

        internal static RectTransform Space(float w, float h)
        {
            Fresh(' ');
            var r = Art.Box(Body, "Space", Spec.Left + (Spec.Wide - w) / 2, high, w, h);
            high += h + 20;
            return r;
        }

        static string armed;
        static float until;

        internal static void Sure(string label, string icon, Action act)
        {
            bool now = armed == label && Time.unscaledTime < until;
            Native.Square(
                Body, now ? "Press again\nto be sure" : label, icon, Place(), rowAt, Spec.TileW, Spec.TileH, () =>
            {
                if (armed == label && Time.unscaledTime < until)
                {
                    armed = null;
                    act();
                }
                else
                {
                    armed = label;
                    until = Time.unscaledTime + 4;
                }

                Refresh();
            });
        }

        internal static void Row(string name, string about, string colour, Action act)
        {
            const float gap = 20, w = (Spec.Wide - gap) / 2, h = 92;
            Fresh('r');
            int col = count++ % 2;
            if (col == 0)
            {
                rowAt = high;
                high += h + gap;
            }

            var r = Art.Press(Body, name, new Spot(Spec.Left + col * (w + gap), rowAt, w, h), act);
            Art.Text(r, name, 24, 12, w - 48, 40, 27, Art.Hex(colour), TextAlignmentOptions.Left, true);
            Art.Text(r, about, 24, 50, w - 48, 30, 19, Art.Dim);
        }

        internal static void Slide(
            string label, float min, float max, Func<float> now, Func<float, string> say, Action<float> set)
        {
            const float x = 154, w = 716;
            Fresh(' ');
            Art.Text(Body, label, x, high, 500, 36, 24, Art.Accent, TextAlignmentOptions.Left, true);
            var n = Art.Text(
                Body, say(now()), x + w - 200, high, 200, 36, 24, Art.Accent, TextAlignmentOptions.Right, true);
            Art.Slide(Body, x, high + 40, w, min, max, now(), v =>
            {
                n.text = say(v);
                Guard(label, () => set(v));
            });
            high += 108;
        }

        internal static void Guard(string what, Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                MelonLogger.Error((what ?? "menu") + ": " + e);
                Toast.Say((what ?? "That") + " didn't work. The log says why.");
            }
        }
    }
}
