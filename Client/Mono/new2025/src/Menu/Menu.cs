// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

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
            internal UiPages Pages;
            internal Kit Kit;
            internal float Left = Spec.Left, Wide = Spec.Wide;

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
            get { return Up(here); }
        }

        static UiPages all;

        static bool Up(Host h)
        {
            if (h == null || h.Page == null || h.Pages == null || !h.Page.activeInHierarchy)
                return false;
            var p = h.Pages.field_Private_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
            return p != null && p.gameObject.Pointer == h.Page.Pointer;
        }

        internal static UiPage Now
        {
            get { return all == null ? null : all.field_Private_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0; }
        }

        internal static bool Shows(string name)
        {
            var p = Now;
            return p != null && p.gameObject.name == name;
        }

        internal static void Turn(string id)
        {
            all.Method_Public_Void_String_Boolean_Boolean_PDM_0(id, false, false);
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
                var known = pages.field_Private_Dictionary_2_String_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
                if (known == null || known.Count == 0)
                    return;
                Root = q;
                all = pages;
                if (!Environment.CommandLine.Contains("--mono-nopage"))
                    Build(pages);
                Ready = true;
                MelonLogger.Msg("MONO menu ready.");
                if (!Environment.CommandLine.Contains("--mono-noshell"))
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

        static bool bigFound;

        static void Large()
        {
            var o = Root.parent.Find("Canvas_MainMenu(Clone)");
            if (o == null)
                return;
            var pages = o.GetComponent<UiPages>();
            var known = pages == null ? null : pages.field_Private_Dictionary_2_String_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
            if (known == null || known.Count == 0)
                return;
            bigFound = true;
            if (Settings.BigLook.Value)
            {
                Theme.Watch(o.gameObject, false, true);
                try
                {
                    BigPage.Ground(o);
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("The big menu keeps its background: " + e.Message);
                }
            }

            try
            {
                BigPage.Build(o);
            }
            catch (Exception e)
            {
                MelonLogger.Error("The big menu goes without a MONO tab. Send this over: " + e);
            }
        }

        static void Keep()
        {
            if (!bigFound && Time.unscaledTime > next)
            {
                next = Time.unscaledTime + 1;
                Large();
            }

            Shell.Tick();
            Kit.Tick();
            BigPage.Tick();
            if (Up(big))
                Use(big);
            else if (Up(quick))
                Use(quick);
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

        static Transform Deep(Transform from, string name)
        {
            foreach (var t in from.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t;
            throw new MissingMemberException("not in " + from.name + ": " + name);
        }

        static void Build(UiPages pages)
        {
            const string All = "CanvasGroup/Container/Window/QMParent/";
            var tabs = Need("CanvasGroup/Container/Window/Page_Buttons_QM/HorizontalLayoutGroup");
            var tabFrom = Need("CanvasGroup/Container/Window/Page_Buttons_QM/HorizontalLayoutGroup/Page_AudioSettings").gameObject;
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
            foreach (var x in page.GetComponentsInChildren<Canvas>(true))
                x.enabled = true;
            foreach (var x in page.GetComponentsInChildren<GraphicRaycaster>(true))
                x.enabled = true;
            foreach (var x in page.GetComponentsInChildren<RectMask2D>(true))
                x.enabled = true;
            var p = page.AddComponent<UiPage>();
            p.field_Public_String_0 = Id;
            p.field_Private_Boolean_1 = true;
            p.field_Protected_MonoBehaviourPublicObTrBoLiOb1Di2StObUnique_0 = pages;
            var one = new Il2CppSystem.Collections.Generic.List<UiPage>();
            one.Add(p);
            p.field_Private_List_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0 = one;
            UnityEngine.Object.DestroyImmediate(page.transform.Find("Header_DevTools").gameObject);

            quick.Layer = Art.Layer;
            quick.Pages = pages;
            try
            {
                var set = Need(All + "Menu_QM_GeneralSettings");
                var kit = new Kit(54, 916);
                kit.Take(page.transform, Deep(set, "ShowGroupBanner"), Deep(set, "LookSensitivity"),
                    Deep(set, "UIElements").Find("QM_Foldout"), null);
                quick.Kit = kit;
            }
            catch (Exception e)
            {
                MelonLogger.Warning("The game's switches and sliders weren't where they should be, so MONO draws its own: " + e.Message);
            }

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

            var view = page.transform.Find("Scrollrect/Viewport").gameObject;
            foreach (var old in view.GetComponents<RectMask2D>())
                UnityEngine.Object.DestroyImmediate(old);
            view.AddComponent<RectMask2D>();

            quick.Body = page.transform.Find("Scrollrect/Viewport/VerticalLayoutGroup");
            for (int i = Body.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(Body.GetChild(i).gameObject);
            foreach (var g in new Component[]
            {
                Body.GetComponent<ContentSizeFitter>(), Body.GetComponent<VerticalLayoutGroup>()
            })
                if (g != null)
                    UnityEngine.Object.DestroyImmediate(g);

            pages.field_Private_Dictionary_2_String_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0.Add(Id, p);
            var list = pages.field_Public_Il2CppReferenceArray_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0.ToList();
            list.Add(p);
            pages.field_Public_Il2CppReferenceArray_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0 = list.ToArray();

            tab = UnityEngine.Object.Instantiate(tabFrom, tabs);
            tab.name = TabName;
            tab.transform.SetAsFirstSibling();
            var t = tab.GetComponent<UiTab>();
            t._controlName = Id;
            t._sendAnalytics = false;
            foreach (var tip in tab.GetComponents<UiTip>())
                UnityEngine.Object.DestroyImmediate(tip);
            t.field_Private_MonoBehaviourPublicObTrBoLiOb1Di2StObUnique_0 = pages;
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
            Turn(Id);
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
            to = Body;
            later.Clear();
            int layer = Art.Layer;
            Art.Layer = here.Layer;
            Guard("screen", stack.Peek());
            Guard("screen", Close);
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

        static Transform to;
        static float below, rowsFrom;
        static RectTransform pane;
        static readonly HashSet<string> folded = new HashSet<string>();
        static readonly List<Action> later = new List<Action>();

        static void Fresh(char k)
        {
            if (k != 't' && k != 'b' && later.Count > 0)
            {
                var l = later.ToArray();
                later.Clear();
                foreach (var a in l)
                    a();
            }

            if (kind == k)
                return;
            if (kind == 's' || kind == 'b')
                high += 16;
            kind = k;
            count = 0;
        }

        static void Close()
        {
            Fresh(' ');
            if (to == Body)
                return;
            to = Body;
            high = below;
        }

        internal static void Head(string s)
        {
            Close();
            high += high > 8 ? 12 : 0;
            if (here.Kit == null)
            {
                Art.Text(to, s, here.Left, high, here.Wide, 40, 28, Art.Accent, TextAlignmentOptions.Left, true);
                high += 54;
                return;
            }

            var id = here.Title.text + "/" + new string(s.Where(c => !char.IsDigit(c)).ToArray());
            bool open = !folded.Contains(id);
            here.Kit.Fold(to, high, s, open, () =>
            {
                if (!folded.Remove(id))
                    folded.Add(id);
                Refresh();
            });
            high += Kit.FoldH + 12;
            if (open)
                return;
            below = high;
            to = Art.Box(Body, "Folded", 0, 0, 10, 10);
            to.gameObject.SetActive(false);
        }

        static float Next()
        {
            bool after = kind == ' ';
            Fresh('s');
            if (count++ == 0)
            {
                high += after ? 6 : 0;
                pane = here.Kit.Panel(to, high);
                rowsFrom = high;
            }
            else
                here.Kit.Line(to, high - 4);
            float y = high;
            high += Kit.Step;
            pane.sizeDelta = new Vector2(here.Kit.W, high - rowsFrom - 4);
            return y;
        }

        static string Flat(string s)
        {
            s = s.Replace('\n', ' ');
            int k = s.IndexOf("CTRL", StringComparison.Ordinal);
            return k < 0 ? s : s.Substring(0, k).TrimEnd() + "   <size=80%><color=#" + Spec.Dim + ">" + s.Substring(k) + "</color></size>";
        }

        internal static void Switch(string label, Func<bool> get, Action<bool> set)
        {
            if (here.Kit == null)
                Toggle(label, "gear", get, set);
            else
                here.Kit.Switch(to, Next(), Flat(label), get, set);
        }

        internal static TextMeshProUGUI Info(string s)
        {
            Fresh(' ');
            var t = Art.Text(to, s, here.Left, high, here.Wide, 34, 22, Art.Dim);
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

            return here.Left + col * Spec.TileStep;
        }

        internal static void Tile(string label, string icon, Action act)
        {
            if (Wide(label, icon, act))
                return;
            Native.Square(to, label, icon, Place(), rowAt, Spec.TileW, Spec.TileH, act);
        }

        internal static void Into(string label, string icon, Action screen)
        {
            if (Wide(label, icon, () => Go(screen), null, true))
                return;
            Native.Square(
                to, label, icon, Place(), rowAt, Spec.TileW, Spec.TileH, () => Go(screen), null, true);
        }

        static bool Wide(string label, string icon, Action act, Color? tint = null, bool opens = false, bool on = false)
        {
            if (!here.Big || here.Kit == null)
                return false;
            const float gap = 16, h = 84;
            float w = (here.Wide - 2 * gap) / 3;
            Fresh('b');
            int col = count++ % 3;
            if (col == 0)
            {
                rowAt = high;
                high += h + gap;
            }

            var r = here.Kit.Press(to, here.Left + col * (w + gap), rowAt, w, h, label.Replace('\n', ' '), icon, act, tint, opens);
            if (on)
                Art.Loose(Art.Picture(r, "tick", w - 52, (h - 36) / 2, 36, Art.Accent));
            return true;
        }

        internal static void Down(float y)
        {
            if (here.Big)
                return;
            var c = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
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
            var t = Art.Lines(to, here.Left, high, here.Wide, h, 19, Art.Hex(Spec.Said));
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
            if (here.Big && here.Kit != null)
            {
                later.Add(() => Switch(label, get, set));
                return;
            }

            Pick(label, icon, get(), () =>
            {
                set(!get());
                Refresh();
            });
        }

        internal static void Pick(string label, string icon, bool on, Action act)
        {
            if (Wide(label, icon, act, on ? Art.Accent : Art.Low, false, on))
                return;
            var r = Native.Square(
                to, label, icon, Place(), rowAt, Spec.TileW, Spec.TileH, act, on ? Art.Accent : Art.Low);
            if (on && r != null)
                Art.Loose(Art.Picture(r, "tick", Spec.TileW - 46, 12, 34, Art.Accent));
        }

        internal static void Photo(string label, string file, bool on, Action act)
        {
            var r = Native.Square(to, label, "picture", Place(), rowAt, Spec.TileW, Spec.TileH, act, Art.Edge);
            if (r == null)
                return;
            Backgrounds.Small(file, Art.Loose(Art.Still(Art.Box(r, "Photo", 12, 12, Spec.TileW - 24, 102))));
            if (!on)
                return;
            Art.Loose(Art.Fill(Art.Box(r, "Spot", Spec.TileW - 52, 6, 46, 46), 23, Art.Hex(Spec.Back)));
            Art.Loose(Art.Picture(r, "tick", Spec.TileW - 46, 12, 34, Art.Accent));
        }

        internal static RectTransform Space(float w, float h)
        {
            Fresh(' ');
            var r = Art.Box(to, "Space", here.Left + (here.Wide - w) / 2, high, w, h);
            high += h + 20;
            return r;
        }

        static string armed;
        static float until;

        internal static void Sure(string label, string icon, Action act)
        {
            bool now = armed == label && Time.unscaledTime < until;
            Tile(now ? "Press again\nto be sure" : label, icon, () =>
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
            const float gap = 20, h = 92;
            float w = (here.Wide - gap) / 2;
            Fresh('r');
            int col = count++ % 2;
            if (col == 0)
            {
                rowAt = high;
                high += h + gap;
            }

            var r = Art.Press(to, name, new Spot(here.Left + col * (w + gap), rowAt, w, h), act);
            Art.Text(r, name, 24, 12, w - 48, 40, 27, Art.Hex(colour), TextAlignmentOptions.Left, true);
            Art.Text(r, about, 24, 50, w - 48, 30, 19, Art.Dim);
        }

        internal static void Slide(
            string label, float min, float max, Func<float> now, Func<float, string> say, Action<float> set)
        {
            if (here.Kit != null)
            {
                here.Kit.Slide(to, Next(), label, min, max, now, say, set);
                return;
            }

            const float x = 154, w = 716;
            Fresh(' ');
            Art.Text(to, label, x, high, 500, 36, 24, Art.Accent, TextAlignmentOptions.Left, true);
            var n = Art.Text(
                to, say(now()), x + w - 200, high, 200, 36, 24, Art.Accent, TextAlignmentOptions.Right, true);
            Art.Slide(to, x, high + 40, w, min, max, now(), v =>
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
