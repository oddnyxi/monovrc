// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NebulaLoader
{
    static class Journal
    {
        static readonly List<string[]> lines = new List<string[]>(), said = new List<string[]>();
        internal static int Version;

        internal static void Add(string kind, string text)
        {
            Put(lines, kind, text);
        }

        internal static void Chat(string who, string text)
        {
            Put(said, who, text);
            Put(lines, "Chat", who + ": " + text);
        }

        static void Put(List<string[]> to, string kind, string text)
        {
            lock (lines)
            {
                to.Add(new[] { DateTime.Now.ToString("HH:mm:ss"), Text.OneLine(kind, 20), Text.OneLine(text, 80) });
                if (to.Count > 60)
                    to.RemoveAt(0);
                Version++;
            }
        }

        internal enum Part { All, Chat, People }

        internal static void Clear()
        {
            lock (lines)
            {
                lines.Clear();
                said.Clear();
                Version++;
            }
        }

        internal static string Show(int rows, string accent, Part part, int wide = 80)
        {
            var b = new StringBuilder();
            lock (lines)
            {
                var l = part == Part.Chat
                    ? said
                    : part == Part.People
                    ? lines.Where(x => x[1] == "Join" || x[1] == "Leave").ToList()
                    : lines;
                foreach (var x in l.Skip(Math.Max(0, l.Count - rows)))
                    b.Append(b.Length > 0 ? "\n" : "")
                        .Append("<color=#")
                        .Append(Paint.Dim1)
                        .Append('>')
                        .Append(x[0])
                        .Append("</color>  <color=#")
                        .Append(accent)
                        .Append('>')
                        .Append(x[1])
                        .Append("</color>  ")
                        .Append(Text.OneLine(x[2], wide));
            }

            return b.ToString();
        }
    }

    static class Shell
    {
        const string W = "Container/Window/";
        const string M = W + "QMParent/";
        const string D = M + "Menu_Dashboard/ScrollRect/Viewport/VerticalLayoutGroup/";
        const string T = W + "Page_Buttons_QM/HorizontalLayoutGroup/";
        static readonly List<Action> undo = new List<Action>();

        static readonly List<KeyValuePair<TextMeshProUGUI, Func<string>>> live =
            new List<KeyValuePair<TextMeshProUGUI, Func<string>>>();

        static readonly List<CanvasGroup> hiddenGroups = new List<CanvasGroup>();
        static Transform root;
        static RectTransform note;
        static TextMeshProUGUI noteText, here, near, hereCount, nearCount, stats, console;
        static GameObject lists, wing;
        static RectTransform hereCard, statCard, nearCard;
        static float next, slow;
        static Journal.Part shown;

        internal static void Build(Transform r)
        {
            root = r;
            var window = Menu.Need(W.TrimEnd('/'));
            var pages = Menu.Need(M.TrimEnd('/')).GetComponent<RectTransform>();
            wing = Menu.Need(W + "Wing_Left/Container/InnerContainer").gameObject;
            var f = Ui.Box(window, "Frame", 0, 0, 1024, 1024);
            undo.Add(() => UnityEngine.Object.Destroy(f.gameObject));
            f.SetSiblingIndex(pages.GetSiblingIndex());
            Pane(f, 1024, 1024, true);
            foreach (var n in new[]
            {
                M + "BackgroundLayer01",
                M + "BackgroundLayer02",
                W + "QMNotificationsArea/DebugInfoPanel",
                M + "Menu_Dashboard/Header_H1",
                M + "Menu_Dashboard/ScrollRect"
            }

            )
                Vanish(Menu.Need(n).gameObject);
            note = Ui.Box(window, "Notice", 162, 908, 700, 84);
            undo.Add(() => UnityEngine.Object.Destroy(note.gameObject));
            Ui.Fill(note, 12, Ui.Bright);
            noteText = Ui.Text(note, "", 28, 0, 644, 84, 22, Ui.Back, TextAlignmentOptions.Center, true, true);
            noteText.lineSpacing = -14;
            note.gameObject.SetActive(false);
            off.Clear();
            Home();
            Side(window);
            Part("Tab colors", Tabs);
            Part("Wings", Wings);
            Tick();
        }

        static readonly HashSet<string> off = new HashSet<string>();

        static void Part(string what, Action a)
        {
            if (off.Contains(what))
                return;
            try
            {
                a();
            }
            catch (Exception e)
            {
                off.Add(what);
                MelonLoader.MelonLogger.Error(
                    what + " in the quick menu stopped working and is off until you restart: " + e);
            }
        }

        internal static void Undo()
        {
            foreach (var a in Enumerable.Reverse(undo))
                try
                {
                    a();
                }
                catch (Exception)
                {
                }

            undo.Clear();
            live.Clear();
            lit.Clear();
            hiddenGroups.Clear();
            root = null;
        }

        static void Vanish(GameObject o)
        {
            var had = o.GetComponent<CanvasGroup>();
            var g = had ?? o.AddComponent<CanvasGroup>();
            g.alpha = 0;
            g.blocksRaycasts = false;
            g.interactable = false;
            hiddenGroups.Add(g);
            undo.Add(() =>
            {
                if (g != null)
                {
                    g.alpha = 1;
                    g.blocksRaycasts = true;
                    g.interactable = true;
                }
            });
        }

        static void Say(TextMeshProUGUI t, Func<string> f)
        {
            live.Add(new KeyValuePair<TextMeshProUGUI, Func<string>>(t, f));
        }

        static string Number(string which)
        {
            var t = root.Find(W + "QMNotificationsArea/DebugInfoPanel/Panel/" + which);
            var s = t == null ? "" : t.GetComponent<TextMeshProUGUI>().text;
            var d = new string (s.Where(char.IsDigit).ToArray());
            return d == "" ? "0" : d;
        }

        static void Click(string path)
        {
            var b = Menu.Need(path).GetComponent<Button>();
            if (b == null)
                throw new MissingMemberException("no button at " + path);
            b.onClick.Invoke();
        }

        static void Expand()
        {
            Click(M + "Menu_Dashboard/Header_H1/RightItemContainer/Button_QM_Expand");
        }

        internal static void Pane(RectTransform r, float w, float h, bool hit = false, float round = 16)
        {
            Ui.Fill(r, round, Ui.Thin(Ui.Back, Ui.Pane), false, hit);
            Edge(r, w, h, round);
        }

        internal static void Edge(RectTransform r, float w, float h, float round)
        {
            Ui.Ring(r, w, h, round, Ui.Edge2, 4);
        }

        const float Left = 64, Wide = 212, Step = Wide + 16;

        static void Home()
        {
            var h = Ui.Box(Menu.Need(M + "Menu_Dashboard"), "Home", 0, 0, 1024, 1024);
            undo.Add(() => UnityEngine.Object.Destroy(h.gameObject));
            Crown(h);
            World(h);
            var q = new[] { "Worlds", "Avatars", "Social", "Safety" };
            for (int i = 0; i < 4; i++)
            {
                var n = q[i];
                Slab(
                    h, n, i, 208, () => n,
                    () => BigMenu.Show(n, () => Click(Actual(D + "Buttons_QuickLinks/Button_" + n)), Expand));
            }

            Log(h);
            Flip(h, "Fly", 0, () => Moves.Flying, Moves.Fly);
            Flip(h, "3rd person", 1, () => Moves.Behind, Moves.Third);
            Flip(h, "Names", 2, () => Settings.Names.Value, v => Settings.Set(Settings.Names, v));
            Flip(h, "No mirrors", 3, () => Scenery.Mirrors, Scenery.SetMirrors);
            const float actions = 756, row = 92;
            int at = 0;
            foreach (var x in new[]
            {
                "Button_GoHome",
                "Button_Respawn",
                "Button_SelectUser",
                " Button_InteractionPauseWithState",
                "SitStandCalibrateButton",
                "Button_Emojis"
            }

            )
            {
                var path = D + "Buttons_QuickActions/" + x;
                if (root.Find(path) == null)
                    continue;
                Slab(
                    h, path.Substring(path.LastIndexOf('/') + 1), at % 4, actions + at / 4 * row,
                    () => Word(Actual(path)), () => Click(Actual(path)));
                at++;
            }

            Slab(h, "Mark a spot", at % 4, actions + at / 4 * row, () => "Mark a spot", Extras.Mark);
            at++;
            Slab(h, "Rejoin", at % 4, actions + at / 4 * row, () => "Rejoin", Pages.Rejoin);
        }

        static void Crown(RectTransform h)
        {
            Small(h, "People here", "people", 64, () => Menu.Jump(Pages.People));
            Small(h, "Friends", "heart", 148, () => Menu.Jump(Pages.Friends));
            Small(h, "World", "globe", 232, () => Menu.Jump(Pages.World));
            Small(h, "Movement", "wing", 316, () => Menu.Jump(Pages.Move));
            var moon = Ui.Square(h, "Nebula", 462, 16, 100, 100, () => Menu.Jump(Pages.Hub), 50);
            Ui.Glow(moon, "moon", 20, 20, 60);
            var staff = Small(
                h, "Bots or protection", "", 636, () => Menu.Jump(Bots.Allowed ? Pages.BotsPage : Pages.Guard));
            var bots = Ui.Glow(staff, "bot", 18, 18, 36);
            var guard = Ui.Glow(staff, "shield", 18, 18, 36);
            Small(h, "Chat", "say", 720, () => Menu.Jump(Pages.Chat));
            var mail = Small(h, "Inbox", "mail", 804, () => Menu.Jump(Pages.Inbox));
            var count = Ui.Box(mail, "Count", 46, -8, 34, 34);
            Ui.Accent(Ui.Fill(count, 17, Ui.Bright));
            var number = Ui.Ink(Ui.Text(count, "", 0, 0, 34, 34, 20, Ui.Bright, TextAlignmentOptions.Center, true));
            Say(number, () =>
            {
                int n = Social.Inbox.Count;
                Show(count.gameObject, n > 0);
                Show(bots.gameObject, Bots.Allowed);
                Show(guard.gameObject, !Bots.Allowed);
                return n > 9 ? "9+" : n.ToString();
            });
            Small(h, "Big menu", "expand", 888, Expand);
        }

        static void Show(GameObject o, bool on)
        {
            if (o.activeSelf != on)
                o.SetActive(on);
        }

        static void World(RectTransform h)
        {
            var r = Ui.Square(h, "This world", Left, 136, 896, 56, () => Menu.Jump(Pages.World), 12);
            Ui.Glow(r, "globe", 18, 15, 26);
            Say(
                Ui.Text(r, "", 58, 0, 430, 56, 22, Ui.Bright, TextAlignmentOptions.Left, true),
                () => People.Room() == "" ? "Not in a world" : Text.OneLine(People.WorldName(), 32));
            var how = Ui.Text(r, "", 488, 0, 390, 56, 20, Ui.Dim, TextAlignmentOptions.Right);
            how.richText = true;
            Say(how, () =>
            {
                int n = People.All.Count(p => p.Here), room = People.Capacity();
                return (n == 0 ? "" : n + (room > 0 ? " of " + room : "") + " here     ") + Number("Text_FPS")
                + " fps     " + Number("Text_Ping") + " ms     " + DateTime.Now.ToString("HH:mm");
            });
        }

        static void Log(RectTransform h)
        {
            const float high = 360;
            var c = Ui.Box(h, "Console", Left, 300, 896, high);
            Ui.Fill(c, 10, Ui.Thin(Ui.Card), false, true);
            Edge(c, 896, high, 10);
            console = Ui.Text(c, "", 24, 68, 852, high - 84, 20, Ui.Bright, TextAlignmentOptions.TopLeft);
            console.richText = true;
            console.overflowMode = TextOverflowModes.Overflow;
            console.lineSpacing = 6;
            View(c, "Log", 16, Journal.Part.All);
            View(c, "Chat", 124, Journal.Part.Chat);
            View(c, "People", 232, Journal.Part.People);
            var clear = Ui.Raise(Ui.Square(c, "Clear", 648, 12, 112, 44, () =>
            {
                Journal.Clear();
                Refresh();
            }, 12));
            Ui.Text(clear, "Clear", 0, 0, 112, 44, 21, Ui.Dim, TextAlignmentOptions.Center, true);
            var say = Ui.Raise(Ui.Square(c, "Say", 768, 12, 112, 44, () => Menu.Jump(Pages.Chat), 12));
            Ui.Text(say, "Say", 0, 0, 112, 44, 21, Ui.Bright, TextAlignmentOptions.Center, true);
        }

        static void Flip(RectTransform h, string what, int col, Func<bool> get, Action<bool> set)
        {
            var r = Ui.Square(h, what, Left + col * Step, 676, Wide, 64, () =>
            {
                set(!get());
                Refresh();
            });
            Ui.Text(r, what, 18, 0, Wide - 70, 64, 21, Ui.Bright, TextAlignmentOptions.Left, true);
            var on = Ui.Text(r, "", Wide - 66, 0, 48, 64, 20, Ui.Dim, TextAlignmentOptions.Right, true);
            Say(on, () => get() ? "On" : "Off");
            lit.Add(new KeyValuePair<TextMeshProUGUI, Func<bool>>(on, get));
        }

        static RectTransform Small(RectTransform h, string what, string icon, float x, Action act)
        {
            var r = Ui.Square(h, what, x, 32, 72, 72, act, 14);
            if (icon != "")
                Ui.Glow(r, icon, 18, 18, 36);
            return r;
        }

        static void Slab(RectTransform h, string what, int col, float y, Func<string> word, Action act)
        {
            var r = Ui.Square(h, what, Left + col * Step, y, Wide, 76, act);
            Say(Ui.Text(r, word(), 6, 0, Wide - 12, 76, 24, Ui.Bright, TextAlignmentOptions.Center, true), word);
        }

        static readonly List<KeyValuePair<TextMeshProUGUI, Func<bool>>> lit =
            new List<KeyValuePair<TextMeshProUGUI, Func<bool>>>();

        static void View(RectTransform c, string word, float x, Journal.Part part)
        {
            var r = Ui.Box(c, "View", x, 12, 100, 44);
            Ui.Click(r, Ui.Fill(r, 8, Ui.Over), word, () =>
            {
                shown = part;
                Refresh();
            }, true);
            lit.Add(
                new KeyValuePair<TextMeshProUGUI,
                Func<bool>>(
                    Ui.Text(r, word, 0, 0, 100, 44, 22, Ui.Dim, TextAlignmentOptions.Center, true), () => shown == part));
        }

        static void Console()
        {
            foreach (var l in lit)
            {
                if (l.Key == null)
                    continue;
                var c = l.Value() ? Theme.Colour : Ui.Dim;
                if (l.Key.color != c)
                    l.Key.color = c;
            }

            var s = Journal.Show(9, Theme.Hex, shown, 62);
            Put(
                console,
                s != ""
                    ? s
                    : "<color=#" + Paint.Dim1 + ">" + (
                        shown == Journal.Part.Chat
                            ? "Nobody has said anything yet"
                            : shown == Journal.Part.People
                            ? "Nobody has come or gone yet"
                            : "Nothing has happened yet") + "</color>");
        }

        sealed class Tabbed
        {
            internal UiTab T;
            internal UiPage Page;
            internal Image Fill, Icon;
        }

        static readonly List<Tabbed> tabbed = new List<Tabbed>();

        static void Tabs()
        {
            var pages =
                root.GetComponent<UiPages>().field_Public_ArrayOf_MonoBehaviourPublicStBoScBo_pLi1ObSiObUnique_0;
            var row = Menu.Need(T.TrimEnd('/'));
            tabbed.Clear();
            for (int i = 0; i < row.childCount; i++)
            {
                var k = row.GetChild(i);
                var t = k.GetComponent<UiTab>();
                if (t == null)
                    continue;
                var was = k.Find("Background");
                if (was != null)
                    Vanish(was.gameObject);
                var r = Ui.Box(k, "Lit", 0, 0, 0, 0);
                r.SetSiblingIndex(was == null ? 0 : was.GetSiblingIndex());
                Ui.Stretch(r);
                r.sizeDelta = new Vector2(2, 4);
                r.anchoredPosition = new Vector2(0, 2);
                var f = Ui.Hang(r, 8, Ui.Bar);
                var e = Ui.Box(r, "Ring", 0, 0, 0, 0);
                Ui.Stretch(e);
                Ui.Hang(e, 8, Ui.Edge2, true);
                var ic = k.Find("Icon");
                var icon = ic == null ? null : ic.GetComponent<Image>();
                if (icon != null)
                {
                    var had = icon.color;
                    Theme.Leave(icon);
                    undo.Add(() =>
                    {
                        if (icon != null)
                            icon.color = had;
                    });
                }

                UiPage page = null;
                var id = t.field_Public_String_0;
                if (!string.IsNullOrEmpty(id))
                    foreach (var x in pages)
                        if (x != null && x.field_Public_String_0 == id)
                            page = x;
                tabbed.Add(new Tabbed { T = t, Page = page, Fill = f, Icon = icon });
                undo.Add(() =>
                {
                    if (r != null)
                        UnityEngine.Object.Destroy(r.gameObject);
                });
            }
        }

        static void Light()
        {
            foreach (var t in tabbed)
            {
                if (t.T == null || t.Fill == null)
                    continue;
                bool on = t.Page != null && t.Page.gameObject.activeInHierarchy;
                var a = Theme.Colour;
                bool light = Paint.Bright(Theme.Accent);
                float k = light ? 1 : .72f;
                var c = on ? new Color(a.r * k, a.g * k, a.b * k, .92f) : Ui.Thin(Ui.Over, .8f);
                if (t.Fill.color != c)
                    t.Fill.color = c;
                var w = on ? Ui.OnAccent : a;
                if (t.Icon != null && t.Icon.color != w)
                    t.Icon.color = w;
            }
        }

        static void Wings()
        {
            foreach (var side in new[] { "Left", "Right" })
                try
                {
                    var l = root.Find(
                        W + "Wing_" + side
                        + "/Container/InnerContainer/WingMenu/ScrollRect/Viewport/VerticalLayoutGroup");
                    var from = l == null ? null : l.Find("Button_Avatars");
                    if (from == null)
                        continue;
                    var o = UnityEngine.Object.Instantiate(from.gameObject, l);
                    o.name = "Button_Nebula";
                    undo.Add(() =>
                    {
                        if (o != null)
                            UnityEngine.Object.Destroy(o);
                    });
                    foreach (var t in o.GetComponents<UiTip>())
                        UnityEngine.Object.DestroyImmediate(t);
                    var b = o.GetComponent<Button>();
                    b.onClick = new Button.ButtonClickedEvent();
                    b.onClick.AddListener(new Action(() => Menu.Guard("Nebula", () => Menu.Jump(Pages.Hub))));
                    var w = o.transform.Find("Container/Text_QM_H3").GetComponent<TextMeshProUGUI>();
                    w.text = "Nebula";
                    var i = o.transform.Find("Container/Icon").GetComponent<Image>();
                    i.overrideSprite = Menu.Icon("moon");
                    o.transform.SetAsFirstSibling();
                    o.SetActive(true);
                    for (int n = 0; n < l.childCount; n++)
                        Dress(l.GetChild(n));
                    var inner = root.Find(W + "Wing_" + side + "/Container/InnerContainer");
                    var bg = inner.Find("Background");
                    if (bg != null)
                    {
                        Vanish(bg.gameObject);
                        var sp = Ui.Box(inner, "Space", 0, 0, 0, 0);
                        sp.SetSiblingIndex(bg.GetSiblingIndex());
                        Ui.Stretch(sp);
                        sp.sizeDelta = new Vector2(24, 0);
                        sp.anchoredPosition = new Vector2(side == "Left" ? 12 : -12, 0);
                        Ui.Fill(sp, 16, Ui.Thin(Ui.Back, Ui.Pane));
                        undo.Add(() =>
                        {
                            if (sp != null)
                                UnityEngine.Object.Destroy(sp.gameObject);
                        });
                    }

                    var strip = root.Find(W + "Wing_" + side + "/Button/Icon");
                    if (strip != null)
                        Red(strip.GetComponent<Image>());
                    var head = root.Find(
                        W + "Wing_" + side
                        + "/Container/InnerContainer/WingMenu/WngHeader_H1/LeftItemContainer/Text_Title");
                    if (head != null)
                        Red(head.GetComponent<TextMeshProUGUI>());
                }
                catch (Exception e)
                {
                    MelonLoader.MelonLogger.Warning(
                        "No Nebula button in the " + side.ToLowerInvariant() + " wing: " + e.Message);
                }
        }

        static Transform Actual(Transform t)
        {
            if (t.GetComponent<Button>() != null)
                return t;
            for (int i = 0; i < t.childCount; i++)
                if (t.GetChild(i).gameObject.activeSelf && t.GetChild(i).GetComponent<Button>() != null)
                    return t.GetChild(i);
            return t;
        }

        static string Actual(string path)
        {
            var t = root.Find(path);
            var a = Actual(t);
            return a.Pointer == t.Pointer ? path : path + "/" + a.gameObject.name;
        }

        static string Word(string path)
        {
            var t = root.Find(path + "/Text_H4");
            return t == null ? "" : t.GetComponent<TextMeshProUGUI>()
                .text.Replace("\n", " ")
                .Replace("Allow/Pause Interactions", "Interactions");
        }

        static void Dress(Transform b)
        {
            var c = b.Find("Container");
            if (c == null)
                return;
            var was = c.Find("Background");
            if (was != null)
                Vanish(was.gameObject);
            var r = Ui.Box(c, "Card", 0, 0, 0, 0);
            r.SetAsFirstSibling();
            Ui.Stretch(r);
            r.sizeDelta = new Vector2(0, -28);
            Ui.Fill(r, 10, Ui.Thin(Ui.Card));
            var e = Ui.Box(r, "Ring", 0, 0, 0, 0);
            Ui.Stretch(e);
            Ui.Fill(e, 10, Ui.Edge2, true);
            undo.Add(() =>
            {
                if (r != null)
                    UnityEngine.Object.Destroy(r.gameObject);
            });
            var a = c.Find("Icon_Arrow");
            if (a != null)
            {
                Vanish(a.gameObject);
                var n = Ui.Accent(Ui.Icon(c, "chevron", 0, 0, 26, Ui.Bright));
                var nr = n.GetComponent<RectTransform>();
                nr.anchorMin = nr.anchorMax = new Vector2(1, .5f);
                nr.pivot = new Vector2(1, .5f);
                nr.anchoredPosition = new Vector2(-18, 0);
                undo.Add(() =>
                {
                    if (n != null)
                        UnityEngine.Object.Destroy(n.gameObject);
                });
            }

            var i = c.Find("Icon");
            if (i != null)
                Red(i.GetComponent<Image>());
            var t = c.Find("Text_QM_H3");
            if (t != null)
                Red(t.GetComponent<TextMeshProUGUI>());
        }

        static void Red<T>(T g)
            where T : Graphic
        {
            if (g == null)
                return;
            var had = g.color;
            Theme.Leave(g);
            Ui.Accent(g);
            undo.Add(() =>
            {
                if (g != null)
                    g.color = had;
            });
        }

        const float ListWide = 540, StatWide = 380;

        static void Side(Transform window)
        {
            var o = Ui.Box(window, "Lists", 0, 0, 0, 0);
            lists = o.gameObject;
            undo.Add(() => UnityEngine.Object.Destroy(lists));
            hereCard = Ui.Box(o, "Here", 0, 0, ListWide, 1024);
            Pane(hereCard, ListWide, 1024);
            here = Column(hereCard, "Players", ListWide, out hereCount);
            statCard = Ui.Box(o, "Stats", 0, 0, StatWide, 408);
            Pane(statCard, StatWide, 408);
            stats = Lines(statCard, 28, StatWide);
            stats.lineSpacing = 16;
            nearCard = Ui.Box(o, "Near", 0, 0, StatWide, 600);
            Pane(nearCard, StatWide, 600);
            near = Column(nearCard, "Hears you", StatWide, out nearCount);
        }

        static TextMeshProUGUI Column(RectTransform c, string title, float w, out TextMeshProUGUI count)
        {
            Ui.Accent(Ui.Text(c, title, 0, 20, w, 40, 26, Ui.Bright, TextAlignmentOptions.Center, true));
            count = Ui.Text(c, "", 0, 58, w, 32, 21, Ui.Dim, TextAlignmentOptions.Center);
            return Lines(c, 112, w);
        }

        static TextMeshProUGUI Lines(RectTransform c, float y, float w)
        {
            var t = Ui.Text(c, "", 28, y, w - 48, 900, 22, Ui.Bright, TextAlignmentOptions.TopLeft);
            t.richText = true;
            t.overflowMode = TextOverflowModes.Overflow;
            t.lineSpacing = 6;
            return t;
        }

        static float asked = -99;
        static int online = -1, answer;

        static void Ask()
        {
            if (Time.unscaledTime < asked + 20)
                return;
            asked = Time.unscaledTime;
            Web.Get("/nebula/info", (s, v) =>
            {
                answer = s;
                if (s == 200)
                    online = Json.Num(v, "players");
            });
        }

        static void Lists()
        {
            bool v = Settings.SideLists.Value;
            if (lists.activeSelf != v)
                lists.SetActive(v);
            if (!v)
                return;
            Ask();
            float gap = wing.activeInHierarchy ? 484 : 130;
            hereCard.anchoredPosition = new Vector2(-gap - ListWide, 0);
            statCard.anchoredPosition = new Vector2(1024 + gap, 0);
            nearCard.anchoredPosition = new Vector2(1024 + gap, -424);
            var d = "<color=#" + Paint.Dim1 + ">";
            var l = People.All.Where(p => p.Here).OrderBy(p => p.Id).ToList();
            int room = People.Capacity();
            Put(hereCount, l.Count + (room > 0 ? " / " + room : ""));
            var b = new StringBuilder();
            foreach (var p in l.Take(28))
                b.Append(b.Length > 0 ? "\n" : "").Append(
                    Paint.Entry(p.Name, p.Rank, p.Master, p.Friend, p.Mobile, p.Vr, p.Fps, p.Ping));
            if (l.Count > 28)
                b.Append("\n" + d + "and " + (l.Count - 28) + " more</color>");
            Put(here, b.ToString());
            var h = l.Where(p => !p.Me && People.Distance(p) <= 25).OrderBy(People.Distance).ToList();
            Put(nearCount, h.Count == 0 ? "Nobody is close enough" : h.Count + (h.Count == 1 ? " person" : " people"));
            b = new StringBuilder();
            foreach (var p in h.Take(12))
                b.Append(b.Length > 0 ? "\n" : "")
                    .Append("<color=#")
                    .Append(Paint.Rank(p.Rank))
                    .Append('>')
                    .Append(p.Name)
                    .Append("</color>");
            if (h.Count > 12)
                b.Append("\n" + d + "and " + (h.Count - 12) + " more</color>");
            Put(near, b.ToString());
            b = new StringBuilder();
            Stat(b, "Time", DateTime.Now.ToString("HH:mm:ss"));
            Stat(b, "FPS", Number("Text_FPS"));
            Stat(b, "Ping", Number("Text_Ping"));
            Stat(b, "Server", answer == 200 ? "Online" : answer == 0 && online < 0 ? "..." : "Offline");
            Stat(b, "Nebula", Rpc.Joined ? "Connected" : "Waiting");
            Stat(b, "Players online", online < 0 ? "..." : online.ToString());
            Stat(b, "World", Text.OneLine(People.WorldName(), 17));
            Stat(b, "Access", Text.Access(People.Room()));
            Stat(b, "Role", Rpc.Known == "admin" ? "Admin" : Rpc.Known == "moderator" ? "Moderator" : "User");
            Stat(b, "Version", Loader.Version);
            Put(stats, b.ToString());
        }

        static void Stat(StringBuilder b, string what, string value)
        {
            b.Append(b.Length > 0 ? "\n" : "")
                .Append("<color=#")
                .Append(Theme.Hex)
                .Append('>')
                .Append(what)
                .Append(":</color> ")
                .Append(value);
        }

        static void Put(TextMeshProUGUI t, string s)
        {
            if (t.text != s)
                t.text = s;
        }

        internal static void Tick()
        {
            if (root == null || !root.gameObject.activeInHierarchy)
                return;
            bool say = Toast.Shown.Count > 0;
            if (note.gameObject.activeSelf != say)
            {
                note.gameObject.SetActive(say);
                note.SetAsLastSibling();
            }

            if (say)
                Put(noteText, Toast.Last);
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + .1f;
            foreach (var g in hiddenGroups)
                if (g != null && g.alpha != 0)
                {
                    g.alpha = 0;
                    g.blocksRaycasts = false;
                }

            if (Time.unscaledTime < slow)
                return;
            slow = Time.unscaledTime + .5f;
            foreach (var l in live)
                Put(l.Key, l.Value());
            Part("Tab colors", Light);
            Part("Log", Console);
            Part("Side lists", Lists);
        }

        internal static void Refresh()
        {
            next = slow = 0;
        }
    }
}
