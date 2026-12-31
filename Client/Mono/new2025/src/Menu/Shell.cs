// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using MelonLoader;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

namespace MonoVRC
{
    static class Shell
    {
        const string W = "CanvasGroup/Container/Window/", M = W + "QMParent/";
        const string D = M + "Menu_Dashboard/ScrollRect/Viewport/VerticalLayoutGroup/";
        const string Info = W + "Panel_QM_Widget/Panel_QM_DebugInfo";
        const string Actions = D + "Buttons_QuickActions/";
        const float Bar = 96;
        const string Tabs = W + "Page_Buttons_QM/HorizontalLayoutGroup";

        static readonly List<Action> undo = new List<Action>();
        static readonly List<CanvasGroup> hidden = new List<CanvasGroup>();
        static readonly HashSet<string> off = new HashSet<string>();
        static readonly List<KeyValuePair<TextMeshProUGUI, Func<string>>> live =
            new List<KeyValuePair<TextMeshProUGUI, Func<string>>>();

        static Transform root;
        static RectTransform listPane, statPane, music, note;
        static TextMeshProUGUI console, list, count, stats, noteText, logs, chat;
        static readonly List<GameObject> wings = new List<GameObject>(), banners = new List<GameObject>();
        static bool chatting;
        static float next, slow;

        internal static void Build()
        {
            root = Menu.Root;
            try
            {
                var window = Menu.Need(W.TrimEnd('/'));
                var pages = Menu.Need(M.TrimEnd('/'));
                var frame = Mine(Art.Box(window, "Frame", 0, Bar, Spec.Size, Spec.Size));
                frame.SetSiblingIndex(pages.GetSiblingIndex());
                Art.Back(frame);
                var names = Mine(Art.Box(window, "Name bar", 0, 0, Spec.Size, Bar - 8));
                names.SetSiblingIndex(pages.GetSiblingIndex());
                Art.Pane(names);
                Backgrounds.Put(Backgrounds.Quick, frame);
                foreach (var n in new[]
                {
                    M + "BackgroundLayer01", M + "Menu_QM_SocialIdentity/HeaderBackground",
                    M + "Menu_QM_SocialIdentity/Panel_MM_Wallet", Info, W + "NewFeatureCallouts",
                    M + "Menu_Dashboard/Header_H1", M + "Menu_Dashboard/ScrollRect"
                })
                    Vanish(Menu.Need(n).gameObject);
                Home();
                Side(window);
                note = Mine(Art.Box(window, "Notice", Spec.Notice.X, Bar + Spec.Notice.Y, Spec.Notice.W, Spec.Notice.H));
                Art.Fill(note, 12, Art.Hex(Spec.Lit));
                noteText = Art.Text(
                    note, "", 24, 0, Spec.Notice.W - 48, Spec.Notice.H, 24, Color.white, TextAlignmentOptions.Center,
                    true, true);
                note.gameObject.SetActive(false);
                note.SetAsLastSibling();
            }
            catch (Exception e)
            {
                MelonLogger.Error("The launchpad couldn't be made, so the game keeps its own. Send this over: " + e);
                Undo();
                return;
            }

            Part("Media bar", () => Music(Menu.Need(W.TrimEnd('/'))));
            Part("Tabs", TabRow);
            Part("Wings", Wings);
            Part("Selected user", Selected);
        }

        static RectTransform Mine(RectTransform r)
        {
            undo.Add(() =>
            {
                if (r != null)
                    UnityEngine.Object.Destroy(r.gameObject);
            });
            return r;
        }

        static void Undo()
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
            hidden.Clear();
            root = null;
        }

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
                MelonLogger.Error(what + " in the quick menu stopped working and is off until you restart: " + e);
            }
        }

        static void Vanish(GameObject o)
        {
            var had = o.GetComponent<CanvasGroup>();
            var g = had == null ? o.AddComponent<CanvasGroup>() : had;
            Gone(g);
            hidden.Add(g);
            undo.Add(() =>
            {
                if (g == null)
                    return;
                g.alpha = 1;
                g.blocksRaycasts = g.interactable = true;
            });
        }

        static void Gone(CanvasGroup g)
        {
            g.alpha = 0;
            g.blocksRaycasts = g.interactable = false;
        }

        static void Put(TextMeshProUGUI t, string s)
        {
            if (t.text != s)
                t.text = s;
        }

        static Transform Actual(Transform t)
        {
            if (t.GetComponent<Button>() != null)
                return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var k = t.GetChild(i);
                if (k.gameObject.activeSelf && k.GetComponent<Button>() != null)
                    return k;
            }

            return t;
        }

        static void Click(string path)
        {
            var b = Actual(Menu.Need(path)).GetComponent<Button>();
            if (b == null)
                throw new MissingMemberException("no button at " + path);
            b.onClick.Invoke();
        }

        internal static void Interact()
        {
            Click(Actions + "Button_InteractionPauseWithState");
        }

        internal static string InteractWord()
        {
            return Label(Actions + "Button_InteractionPauseWithState", "Allow/Pause\nInteractions");
        }

        internal static void Launchpad()
        {
            Menu.Turn("QuickMenuDashboard");
        }

        static string Label(string path, string or)
        {
            var t = Actual(Menu.Need(path)).Find("TextLayoutParent/Text_H4");
            var m = t == null ? null : t.GetComponent<TextMeshProUGUI>();
            return m == null || string.IsNullOrEmpty(m.text) ? or : m.text;
        }

        internal static void BigMenu()
        {
            Click(M + "Menu_Dashboard/Header_H1/RightItemContainer/Button_QM_Expand");
        }

        internal static void SitStand()
        {
            Click(Actions + "SitStandCalibrateButton");
        }

        internal static string SitStandWord()
        {
            return Label(Actions + "SitStandCalibrateButton", "Sit / Stand");
        }

        internal static void Emojis()
        {
            Click(Actions + "Button_Emojis");
        }

        static void Home()
        {
            var h = Mine(Art.Box(Menu.Need(M + "Menu_Dashboard"), "Home", 0, 0, Spec.Size, Spec.Size));
            Art.Curls(h);
            Small(h, 0, "Player list", "people", () =>
            {
                Settings.Set(Settings.SideLists, !Settings.SideLists.Value);
                slow = 0;
            });
            Small(h, 1, "Music", "headset", () => Menu.Jump(Pages.Music));
            Small(h, 2, "Room", "info", () => Menu.Jump(Pages.Room));
            var sign = Art.Bare(h, "MONO", null, Spec.Logo, 0, () => Menu.Jump(null));
            Alive.Sign(sign, "mono", Spec.Logo.W, Spec.Logo.H, Spec.Logo.W);
            Art.Bare(h, "Big menu", "bigmenu", Spec.Expand, Spec.Expand.W, BigMenu);
            var links = new[] { "Worlds", "Avatars", "Social", "ViewGroups" };
            for (int i = 0; i < links.Length; i++)
            {
                var path = D + "Buttons_QuickLinks/Button_" + links[i];
                Menu.Need(path);
                Art.Word(h, i == 3 ? "Groups" : links[i], Spec.Link(i), () => Click(path));
            }

            var c = Art.Box(h, "Console", Spec.Console);
            consolePane = Art.Pane(c, true);
            Through();
            c.gameObject.AddComponent<RectMask2D>();
            console = Art.Lines(
                c, 20, 16, Spec.Console.W - 40, Spec.Console.H - 32, 18, Art.Hex(Spec.Said),
                TextAlignmentOptions.BottomLeft);
            logs = Flap(h, 0, "Logs", false);
            chat = Flap(h, 1, "People", true);

            var acts = new[]
            {
                new[] { "Button_GoHome", "Go Home" }, new[] { "Button_Respawn", "Respawn" },
                new[] { "Button_SelectUser", "Select User" }, new[] { "Button_Safety", "Safety" }
            };
            for (int i = 0; i < acts.Length; i++)
            {
                string path = Actions + acts[i][0], or = acts[i][1];
                var t = Art.Word(h, Label(path, or), Spec.Action(i), () => Click(path));
                live.Add(new KeyValuePair<TextMeshProUGUI, Func<string>>(t, () => Label(path, or)));
            }

            Alive.Name(h, Spec.Word, 56);
        }

        static Image consolePane;

        internal static void Through()
        {
            if (consolePane != null)
                consolePane.color = new Color(1, 1, 1, Mathf.Clamp01(Settings.ConsoleSolid.Value));
        }

        static void Small(RectTransform h, int i, string what, string icon, Action act)
        {
            var s = Spec.Small(i);
            const float size = 54;
            Art.Picture(Art.Press(h, what, s, act), icon, (s.W - size) / 2, (s.H - size) / 2, size, Art.Accent);
        }

        static TextMeshProUGUI Flap(RectTransform h, int i, string what, bool says)
        {
            var s = Spec.Flap(i);
            var r = Art.Press(h, what, s, () =>
            {
                chatting = says;
                slow = 0;
            });
            var t = Art.Text(r, what, 0, 0, s.H, s.W, 22, Art.Low, TextAlignmentOptions.Center, true);
            var q = t.rectTransform;
            q.anchorMin = q.anchorMax = q.pivot = new Vector2(.5f, .5f);
            q.anchoredPosition = Vector2.zero;
            q.localEulerAngles = new Vector3(0, 0, -90);
            return t;
        }

        static void Console()
        {
            logs.color = chatting ? Art.Low : Art.Accent;
            chat.color = chatting ? Art.Accent : Art.Low;
            var s = Journal.Show(18, chatting);
            Put(console, s != "" ? s : chatting ? "Nobody came or left yet" : "Nothing has happened yet");
        }

        [DllImport("user32.dll")]
        static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        internal const byte Mute = 0xAD, Quieter = 0xAE, Louder = 0xAF, Skip = 0xB0, Before = 0xB1, Pause = 0xB3;

        internal static void Key(byte k)
        {
            const uint extended = 1, up = 2;
            keybd_event(k, 0, extended, UIntPtr.Zero);
            keybd_event(k, 0, extended | up, UIntPtr.Zero);
        }

        static TextMeshProUGUI song, artist;

        static RectTransform Box(float x, float y, float w, float h)
        {
            return Art.Box(music, "Track", x, y, w, h);
        }

        static void Playing()
        {
            if (song == null)
                return;
            Song.Tick(Time.unscaledTime);
            var s = Song.Now;
            int cut = s.IndexOf(" - ", StringComparison.Ordinal);
            Put(song, cut > 0 ? s.Substring(cut + 3) : "");
            Put(artist, cut > 0 ? s.Substring(0, cut) : "");
        }

        static void Music(Transform window)
        {
            music = Mine(Art.Box(window, "Media", Spec.MusicX, Spec.MusicY, Spec.MusicW, Spec.MusicH));
            Art.Pane(music, true);
            float x = Spec.MusicW / 2, y = Spec.MusicH / 2;
            Art.Bare(music, "Previous song", "skipback", new Spot(x - 124, y - 36, 72, 72), 50, () => Key(Before));
            Art.Bare(music, "Play or pause", "playpause", new Spot(x - 38, y - 38, 76, 76), 62, () => Key(Pause));
            Art.Bare(music, "Next song", "skip", new Spot(x + 52, y - 36, 72, 72), 50, () => Key(Skip));
            Art.Fill(Box(x - 198, 111, 396, 10), 5, Art.Edge);
            song = Art.Text(music, "", 26, y - 38, 270, 34, 22, Art.Accent, TextAlignmentOptions.Left, true);
            artist = Art.Text(music, "", 26, y, 270, 28, 17, Art.Low, TextAlignmentOptions.Left, true);
            foreach (var n in new[] { "Header_SafeMode", "Header_StreamerMode" })
            {
                var b = root.Find(W + "Panel_QM_Widget/" + n + "/Header");
                if (b != null)
                    banners.Add(b.gameObject);
            }
        }

        sealed class Tab
        {
            internal UiPage Page;
            internal Image Fill, Icon;
            internal bool Ours, Home;
            internal RectTransform Shape;
            internal Button Press;
        }

        static readonly List<Tab> tabs = new List<Tab>();

        static void TabRow()
        {
            var pages =
                root.GetComponent<UiPages>().field_Public_Il2CppReferenceArray_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
            var row = Menu.Need(Tabs);
            for (int i = 0; i < row.childCount; i++)
            {
                var k = row.GetChild(i);
                var t = k.GetComponent<UiTab>();
                if (t == null)
                    continue;
                var was = k.Find("Background");
                if (was != null)
                    Vanish(was.gameObject);
                var r = Mine(Art.Box(k, "Lit", 0, 0, 0, 0));
                r.SetSiblingIndex(was == null ? 0 : was.GetSiblingIndex());
                Art.Stretch(r);
                r.sizeDelta = new Vector2(-2, 0);
                var ic = k.Find("Icon");
                var icon = ic == null ? null : ic.GetComponent<Image>();
                if (icon != null)
                    Theme.Leave(icon);
                UiPage page = null;
                var id = t._controlName;
                foreach (var x in pages)
                    if (x != null && !string.IsNullOrEmpty(id) && x.field_Public_String_0 == id)
                        page = x;
                tabs.Add(new Tab
                {
                    Page = page, Fill = Art.Hang(r, 8, Art.Card), Icon = icon, Shape = r,
                    Ours = k.gameObject.name == Menu.TabName, Press = k.GetComponent<Button>(),
                    Home = page != null && page.gameObject.name == "Menu_Dashboard"
                });
            }
        }

        static void Light()
        {
            var page = Menu.Now;
            var now = page == null ? IntPtr.Zero : page.Pointer;
            foreach (var t in tabs)
            {
                if (t.Fill == null)
                    continue;
                bool on = t.Page != null && now == t.Page.Pointer;
                t.Fill.color = on ? Art.Hex(Spec.Lit) : Art.Card;
                t.Shape.sizeDelta = new Vector2(-2, on ? 13 : 0);
                t.Shape.anchoredPosition = new Vector2(0, on ? -6.5f : 0);
                if (t.Icon == null)
                    continue;
                t.Icon.color = on ? Art.Accent : Art.Low;
                if (t.Ours && t.Icon.overrideSprite != Art.Icon("mono"))
                    t.Icon.overrideSprite = Art.Icon("mono");
            }
        }

        static void Wings()
        {
            foreach (var side in new[] { "Wing_Left", "Wing_Right" })
            {
                var menu = root.Find(W + side + "/Container/InnerContainer/WingMenu");
                var l = menu == null ? null : menu.Find("ScrollRect/Viewport/VerticalLayoutGroup");
                var from = l == null ? null : l.Find("Button_Avatars");
                if (from != null)
                    Wing(menu, l, from.gameObject);
            }
        }

        static void Wing(Transform menu, Transform l, GameObject from)
        {
            var header = menu.Find("WngHeader_H1/LeftItemContainer");
            var tt = header == null ? null : header.Find("Text_Title");
            var title = tt == null ? null : tt.GetComponent<TextMeshProUGUI>();
            var ours = new List<GameObject>();
            var theirs = new List<GameObject>();
            GameObject door = null, burger = null;
            string was = null;
            Action<bool> show = open =>
            {
                if (open)
                {
                    theirs.Clear();
                    for (int i = 0; i < l.childCount; i++)
                    {
                        var o = l.GetChild(i).gameObject;
                        if (o.activeSelf)
                        {
                            theirs.Add(o);
                            o.SetActive(false);
                        }
                    }
                }

                foreach (var o in ours)
                    o.SetActive(open);
                if (!open)
                    foreach (var o in theirs)
                        if (o != null)
                            o.SetActive(true);
                if (burger != null)
                    burger.SetActive(open);
                if (title == null)
                    return;
                if (open)
                    was = title.text;
                title.text = open ? "Menus" : was;
            };

            door = WingButton(l, from, Spec.Name, "mono", true, () => show(true));
            door.transform.SetAsFirstSibling();
            door.SetActive(true);
            foreach (var m in Pages.Menus)
            {
                var page = m.Page;
                var o = WingButton(l, from, m.Name, m.Icon, false, () => Menu.Jump(page));
                o.SetActive(false);
                ours.Add(o);
            }

            if (header == null)
            {
                var o = WingButton(l, from, "Back", "goback", false, () => show(false));
                o.SetActive(false);
                ours.Insert(0, o);
                return;
            }

            var b = Art.Bare(header, "Wing back", "burger", new Spot(0, 0, 64, 64), 50, () => show(false));
            var e = b.gameObject.AddComponent<LayoutElement>();
            e.minWidth = e.preferredWidth = e.minHeight = e.preferredHeight = 64;
            b.SetAsFirstSibling();
            burger = b.gameObject;
            burger.SetActive(false);
        }

        static GameObject WingButton(Transform l, GameObject from, string what, string icon, bool line, Action act)
        {
            var o = UnityEngine.Object.Instantiate(from, l);
            o.name = "Button_MonoVRC_" + what;
            foreach (var t in o.GetComponents<UiTip>())
                UnityEngine.Object.DestroyImmediate(t);
            var b = o.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(new Action(() => Menu.Guard(what, act)));
            o.transform.Find("Container/Text_QM_H3").GetComponent<TextMeshProUGUI>().text = what;
            o.transform.Find("Container/Icon").GetComponent<Image>().overrideSprite = Art.Icon(icon);
            var s = o.transform.Find("Separator");
            if (s != null)
                s.gameObject.SetActive(line);
            return o;
        }

        static Transform who;

        static void Selected()
        {
            who = Menu.Need(M + "Menu_SelectedUser_Local");
            var r = Mine(Art.Box(Menu.Need(
                M + "Menu_SelectedUser_Local/ScrollRect/Viewport/VerticalLayoutGroup"), "Selected", 0, 0, 1024, 260));
            var l = r.gameObject.AddComponent<LayoutElement>();
            l.minHeight = l.preferredHeight = 260;
            l.minWidth = l.preferredWidth = 1024;
            Art.Text(r, Spec.Name, Spec.Left, 10, 600, 40, 26, Art.Accent, TextAlignmentOptions.Left, true);
            Pick(r, 0, "Teleport to", "teleport", Pages.ToThem);
            Pick(r, 1, "Copy ID", "idcard", p => Pages.Copy(p.UserId, "user ID"));
            Pick(r, 2, "Copy name", "nametag", p => Pages.Copy(p.Name, "name"));
            Pick(r, 3, "More", "mono", Pages.Open);
        }

        static void Pick(RectTransform r, int i, string what, string icon, Action<Person> act)
        {
            Native.Square(
                r, what, icon, Spec.Left + i * Spec.TileStep, 64, Spec.TileW, Spec.TileH, () =>
            {
                var p = People.ByName(Name() ?? "");
                if (p == null)
                    Toast.Say("They aren't in this instance");
                else
                    act(p);
            });
        }

        static string Name()
        {
            foreach (var n in new[] { "Text_Username_Friend", "Text_Username_NonFriend" })
            {
                var t = who.Find("ScrollRect/Viewport/VerticalLayoutGroup/UserProfile_Compact/PanelBG/Info/" + n);
                if (t != null && t.gameObject.activeSelf)
                    return t.GetComponent<TextMeshProUGUI>().text;
            }

            return null;
        }

        static void Side(Transform window)
        {
            listPane = Mine(Art.Box(window, "Players", 0, 0, Spec.ListW, Spec.ListH));
            Art.Pane(listPane);
            Backgrounds.Put(Backgrounds.List, listPane);
            listPane.gameObject.AddComponent<RectMask2D>();
            Art.Text(listPane, "Player list", 0, 24, Spec.ListW, 42, 28, Art.Accent, TextAlignmentOptions.Center, true);
            count = Art.Text(
                listPane, "", 0, 64, Spec.ListW, 38, 26, Art.Hex("d900ff"), TextAlignmentOptions.Center, true);
            list = Art.Lines(listPane, 22, 128, Spec.ListW - 44, Spec.ListH - 150, 19, Art.Bright);
            list.lineSpacing = 10;
            statPane = Mine(Art.Box(window, "Numbers", 0, 0, Spec.StatW, Spec.StatH));
            Art.Pane(statPane);
            Backgrounds.Put(Backgrounds.Stats, statPane);
            stats = Art.Lines(statPane, 30, 34, Spec.StatW - 44, Spec.StatH - 60, 28, Art.Accent);
            stats.lineSpacing = 96;
            wings.Clear();
            foreach (var s in new[] { "Wing_Left", "Wing_Right" })
                wings.Add(Menu.Need(W + s + "/Container/InnerContainer").gameObject);
        }

        static float asked = -99;
        static int online = -1, answer;

        static void Ask()
        {
            if (Time.unscaledTime < asked + 20)
                return;
            asked = Time.unscaledTime;
            Online.Ask(n =>
            {
                answer = n >= 0 ? 200 : 404;
                online = Math.Max(n, 0);
            });
        }

        static string Number(string which)
        {
            var t = root.Find(Info + "/Panel/" + which);
            var s = t == null ? "" : t.GetComponent<TextMeshProUGUI>().text ?? "";
            var d = new string(s.Where(char.IsDigit).ToArray());
            return d == "" ? "0" : d;
        }

        static float Away(int side)
        {
            return wings[side].activeInHierarchy ? Spec.Wing : Spec.Gap;
        }

        static void Sides()
        {
            bool v = Settings.SideLists.Value;
            if (listPane.gameObject.activeSelf != v)
            {
                listPane.gameObject.SetActive(v);
                statPane.gameObject.SetActive(v);
            }

            if (!v)
                return;
            Ask();
            listPane.anchoredPosition = new Vector2(-Away(0) - Spec.ListW, -Bar - Spec.ListY);
            statPane.anchoredPosition = new Vector2(Spec.Size + Away(1), -Bar - Spec.StatY);
            const int most = 31;
            var l = People.All.Where(p => p.Here).OrderBy(p => p.Id).ToList();
            int room = People.Capacity();
            Put(count, "[" + l.Count + (room > 0 ? "/" + room : "") + "]");
            var b = new StringBuilder();
            foreach (var p in l.Take(most))
                b.Append(b.Length > 0 ? "\n" : "")
                    .Append(Paint.Entry(
                        p.Id, Text.OneLine(p.Name, 20), p.Rank, p.Master, p.Friend, p.Mobile, p.Vr, p.Fps, p.Ping));
            if (l.Count > most)
                b.Append("\nand " + (l.Count - most) + " more");
            Put(list, b.ToString());
            Put(stats, string.Join("\n", new[]
            {
                "Time: " + DateTime.Now.ToString("HH:mm:ss"), "FPS: " + Number("Text_FPS"),
                "PING: " + Number("Text_Ping"),
                "Server: " + (answer == 200 ? "Online" : answer == 0 && online < 0 ? "..." : "Offline"),
                "Users: " + (online < 0 ? "..." : online.ToString()),
                "Avatars: " + Settings.Avatars().Count,
                "Rank: " + (People.Me == null || People.Me.Rank == "" ? "Visitor" : People.Me.Rank),
                "Version: " + Loader.Version
            }));
        }

        internal static void Tick()
        {
            if (root == null || !root.gameObject.activeInHierarchy)
                return;
            bool say = Toast.Shown.Count > 0 && !Hud.TopOn;
            if (note.gameObject.activeSelf != say)
                note.gameObject.SetActive(say);
            if (say)
                Put(noteText, Toast.Last);
            Part("What moves", Alive.Tick);
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + .1f;
            foreach (var g in hidden)
                if (g != null && g.alpha != 0)
                    Gone(g);
            Part("Tab colours", Light);
            if (music != null)
                music.anchoredPosition = new Vector2(
                    Spec.MusicX, -Spec.MusicY + (banners.Any(x => x != null && x.activeInHierarchy) ? Spec.Banner : 0));
            if (Time.unscaledTime < slow)
                return;
            slow = Time.unscaledTime + .5f;
            Part("Labels", () =>
            {
                foreach (var x in live)
                    Put(x.Key, x.Value());
            });
            Part("Console", Console);
            Part("Side panels", Sides);
            Part("Song", Playing);
        }
    }
}
