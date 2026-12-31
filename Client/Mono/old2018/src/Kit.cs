// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace Mono2018
{
    static class Kit
    {
        const float Cell = 420;
        static QuickMenu menu;
        static Transform page, body;
        static GameObject bar;
        static Text hint;
        static QuickMenuContextualDisplay above;
        static Transform tile, toggle, back, arrow, slider, panel, words;
        static FieldInfo current, index;
        static readonly Dictionary<string, Sprite> pictures = new Dictionary<string, Sprite>();
        static readonly List<Action> live = new List<Action>();
        static readonly List<Action> moving = new List<Action>();
        static readonly List<Action> refresh = new List<Action>();
        static Action show;
        static Func<int> watch;
        static int watched, made;
        static float nextLive, born, saidUntil;
        static string title = "", said = "";
        static readonly List<Action> trail = new List<Action>();

        internal static bool Built { get { return page != null; } }
        internal static bool Open { get { return page != null && page.gameObject.activeInHierarchy; } }

        internal static bool AnyMenu
        {
            get { return menu != null && menu.IJJELIJOMIN || VRCUiManager.GFADDOGKAOC != null && VRCUiManager.GFADDOGKAOC.IsActive(); }
        }

        internal static Transform Page { get { return page; } }
        internal static QuickMenu Game { get { return menu; } }

        internal static Sprite Picture(string name)
        {
            Sprite s;
            if (pictures.TryGetValue(name, out s) && s != null)
                return s;
            foreach (var x in Resources.FindObjectsOfTypeAll<Sprite>())
                pictures[x.name.Trim()] = x;
            return pictures.TryGetValue(name, out s) ? s : null;
        }

        static Transform Part(string path)
        {
            var t = menu.transform.Find(path);
            if (t == null)
                throw new MissingMemberException("the old menu has no " + path);
            return t;
        }

        internal static void Build(QuickMenu q)
        {
            menu = q;
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            current = typeof(QuickMenu).GetField("BBBKLPGMLGE", any);
            index = typeof(QuickMenu).GetField("GCIFHMEANFJ", any);
            if (current == null || index == null)
                throw new MissingFieldException("the page that is showing");

            var store = new GameObject("MONO parts").transform;
            store.gameObject.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(store.gameObject);
            tile = UnityEngine.Object.Instantiate(Part("EmoteMenu/EmoteButton0"), store, false);
            toggle = UnityEngine.Object.Instantiate(Part("UIElementsMenu/ToggleNameplatesButton"), store, false);
            back = UnityEngine.Object.Instantiate(Part("CameraMenu/BackButton"), store, false);
            arrow = UnityEngine.Object.Instantiate(Part("EmojiMenu/PageUp"), store, false);
            slider = UnityEngine.Object.Instantiate(Part("MicControls/VolSlider"), store, false);
            panel = UnityEngine.Object.Instantiate(Part("QuickMenu_NewElements/_CONTEXT/QM_Context_ToolTip/_ToolTipPanel"), store, false);
            words = UnityEngine.Object.Instantiate(Part("EmoteMenu/EmoteButton0/Text"), store, false);
            foreach (Transform t in panel.Cast<Transform>().ToArray())
                UnityEngine.Object.DestroyImmediate(t.gameObject);
            hint = Part("QuickMenu_NewElements/_CONTEXT/QM_Context_ToolTip/_ToolTipPanel").GetComponentInChildren<Text>(true);
            above = Part("QuickMenu_NewElements/_CONTEXT").GetComponent<QuickMenuContextualDisplay>();
            bar = Part("QuickMenu_NewElements/_InfoBar").gameObject;

            page = UnityEngine.Object.Instantiate(Part("EmoteMenu"), q.transform, false);
            page.name = "MONO";
            foreach (Transform t in page.Cast<Transform>().ToArray())
                UnityEngine.Object.DestroyImmediate(t.gameObject);
            page.gameObject.SetActive(false);

            Paint.Load();
            Paint.Add(q.transform);

            body = Part("ShortcutMenu");
            var t1 = Button(-210, -208, Cell, Cell, "MONO", null, "Open MONO", () => Go(Pages.Hub, true));
            t1.name = "MonoButton";
            var m = Moon(t1, 0, 55, .62f);
            m.SetAsLastSibling();
            Lower(t1);
            var person = Part("UserInteractMenu");
            body = person;
            Button(-210, -1050, Cell, Cell, "MONO", "tpose", "Go to them, copy their IDs, keep their avatar", () =>
            {
                var u = menu.JNHFNLNEPLC;
                if (u != null)
                    Go(() => Pages.One(u.id), true);
            }).name = "MonoButton";
            Paint.Add(Part("ShortcutMenu"));
            Paint.Add(person);
            Loading.Build();
        }

        internal static void Go(Action to, bool first = false)
        {
            if (first)
            {
                trail.Clear();
                menu.SetMenuIndex(1);
                ((GameObject)current.GetValue(menu)).SetActive(false);
                current.SetValue(menu, page.gameObject);
                index.SetValue(menu, -1);
                page.gameObject.SetActive(true);
                bar.SetActive(true);
                if (to != (Action)Pages.Hub)
                    trail.Add(Pages.Hub);
            }

            trail.Add(to);
            Draw(to, true);
        }

        internal static void Back()
        {
            if (trail.Count > 0)
                trail.RemoveAt(trail.Count - 1);
            if (trail.Count == 0)
                menu.SetMenuIndex(0);
            else
                Draw(trail[trail.Count - 1], true);
        }

        internal static void Again()
        {
            if (Open && show != null)
                Draw(show, false);
        }

        static void Draw(Action to, bool pop)
        {
            foreach (Transform t in page.Cast<Transform>().ToArray())
            {
                t.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(t.gameObject);
            }

            live.Clear();
            moving.Clear();
            refresh.Clear();
            watch = null;
            made = 0;
            body = page;
            show = to;
            born = pop && Settings.Moving.Value ? Time.unscaledTime : -9;
            Pages.AtBots = false;
            to();
            Frame();
            Paint.Add(page);
            foreach (var a in live)
                a();
            if (watch != null)
                watched = watch();
        }

        internal static void Tick()
        {
            if (!Open)
                return;
            if (bar != null && !bar.activeSelf)
                bar.SetActive(true);
            foreach (var a in moving.ToArray())
                a();
            if (Time.unscaledTime < nextLive)
                return;
            nextLive = Time.unscaledTime + .2f;
            foreach (var a in live)
                a();
            foreach (var a in refresh)
                a();
            if (watch != null && watch() != watched)
                Again();
        }

        static bool held;

        internal static void LateTick()
        {
            if (above == null)
                return;
            if (Open)
            {
                held = true;
                foreach (Transform t in above.transform)
                    if (t.gameObject.activeSelf != (t.name == "QM_Context_ToolTip"))
                        t.gameObject.SetActive(t.name == "QM_Context_ToolTip");
                if (hint.text.EndsWith("for social actions") || hint.text.EndsWith("interact with this user"))
                    hint.text = "Point at a tile to see what it does";
            }
            else if (held)
            {
                held = false;
                if ((int)index.GetValue(menu) != 3)
                    above.SetContext((QuickMenuContextualDisplay.BDNJDFPFBNP)0, VRC.Core.APIUser.CurrentUser, null);
            }
        }

        internal static void Close()
        {
            if (menu != null && menu.IJJELIJOMIN)
                menu.CloseMenu();
        }

        internal static void Watch(Func<int> f)
        {
            watch = f;
        }

        internal static void Live(Action a)
        {
            live.Add(a);
        }

        internal static void Title(string s)
        {
            title = s;
        }

        internal static void Say(string s)
        {
            said = s;
            saidUntil = Time.unscaledTime + 4;
            if (!Open)
                Notes.Say(s);
        }

        static float X(float col) { return 210 + Cell * col; }
        static float Y(float row) { return -630 - Cell * row; }

        static RectTransform Place(Transform t, float x, float y, float w, float h)
        {
            var r = (RectTransform)t;
            r.anchorMin = r.anchorMax = new Vector2(0, 1);
            r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
            r.localScale = Vector3.one;
            return r;
        }

        static RectTransform Inside(Transform t, float x, float y, float w, float h)
        {
            var r = (RectTransform)t;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static void Pop(Transform t)
        {
            float at = born + made++ * .018f;
            if (born < 0 || body != page)
                return;
            t.localScale = Vector3.one * .01f;
            Action step = null;
            step = () =>
            {
                if (t == null)
                    return;
                float k = Mathf.Clamp01((Time.unscaledTime - at) / .16f);
                t.localScale = Vector3.one * Mathf.Max(.01f, k * (1 + .35f * Mathf.Sin(k * Mathf.PI)));
                if (k >= 1)
                {
                    t.localScale = Vector3.one;
                    moving.Remove(step);
                }
            };
            moving.Add(step);
        }

        internal static Image Icon(Transform on, string picture, float x, float y, float size, Color? color = null)
        {
            var i = Empty(on, "Icon", x, y, size, size).gameObject.AddComponent<Image>();
            i.sprite = Picture(picture);
            i.preserveAspect = true;
            i.raycastTarget = false;
            i.color = i.sprite == null ? Color.clear : color ?? Color.white;
            i.material = tile.GetComponent<Image>().material;
            return i;
        }

        internal static Transform Empty(Transform on, string name, float x, float y, float w, float h)
        {
            var g = new GameObject(name, typeof(RectTransform));
            g.layer = on.gameObject.layer;
            g.transform.SetParent(on, false);
            return Inside(g.transform, x, y, w, h);
        }

        internal static Image Box(Transform on, string picture, float x, float y, float w, float h, Color color)
        {
            var i = Icon(on, picture, x, y, w, color);
            i.name = "Box";
            i.rectTransform.sizeDelta = new Vector2(w, h);
            i.preserveAspect = false;
            i.type = Image.Type.Sliced;
            return i;
        }

        internal static Text Words(Transform on, string s, float x, float y, float w, float h, int size, TextAnchor side = TextAnchor.MiddleCenter)
        {
            var t = UnityEngine.Object.Instantiate(words, on, false);
            Inside(t, x, y, w, h);
            var v = t.GetComponent<Text>();
            v.text = s;
            v.fontSize = size;
            v.alignment = side;
            v.raycastTarget = false;
            v.supportRichText = true;
            v.horizontalOverflow = HorizontalWrapMode.Wrap;
            v.resizeTextForBestFit = true;
            v.resizeTextMaxSize = size;
            v.resizeTextMinSize = 24;
            return v;
        }

        static void Press(Transform t, string tip, Action a)
        {
            var b = t.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(() =>
            {
                try
                {
                    a();
                }
                catch (Exception e)
                {
                    MelonLogger.Error("menu: " + e);
                    Say("That didn't work, see the log");
                }
            });
            var u = t.GetComponent<UiTooltip>();
            if (u != null)
            {
                u.text = tip;
                u.alternateText = "";
            }
        }

        static void Lower(Transform t)
        {
            var v = t.Find("Text").GetComponent<Text>();
            Inside(v.transform, 0, -108, 372, 136);
            v.lineSpacing = .85f;
            v.fontSize = 60;
            v.resizeTextForBestFit = true;
            v.resizeTextMaxSize = 60;
            v.resizeTextMinSize = 24;
        }

        static Transform Button(float x, float y, float w, float h, string label, string picture, string tip, Action a)
        {
            var t = UnityEngine.Object.Instantiate(tile, body, false);
            Place(t, x, y, w, h);
            t.name = "Tile " + label.Replace("\n", " ");
            t.Find("Text").GetComponent<Text>().text = label;
            if (picture != null)
            {
                Lower(t);
                Icon(t, picture, 0, 68, 160);
            }

            Press(t, tip, a);
            Pop(t);
            return t;
        }

        internal static Transform Tile(int col, int row, string label, string picture, string tip, Action a)
        {
            return Button(X(col), Y(row), Cell, Cell, label, picture, tip, a);
        }

        internal static Transform Switch(int col, int row, string label, string tip, Func<bool> get, Action<bool> set)
        {
            var t = UnityEngine.Object.Instantiate(toggle, body, false);
            Place(t, X(col), Y(row), Cell, Cell);
            t.name = "Switch " + label.Replace("\n", " ");
            var s = t.GetComponentInChildren<UiToggleButton>(true);
            foreach (var v in t.GetComponentsInChildren<Text>(true))
                if (v.name == "Text")
                    v.gameObject.SetActive(false);
                else
                {
                    v.text = label + (v.name.EndsWith("On") ? "\nOn" : "\nOff");
                    v.resizeTextForBestFit = true;
                    v.resizeTextMaxSize = 58;
                    v.resizeTextMinSize = 24;
                }

            bool was = get();
            s.SetToggleToOn(was, false);
            Press(t, tip, () => set(!get()));
            refresh.Add(() =>
            {
                if (get() == was)
                    return;
                was = !was;
                s.SetToggleToOn(was, false);
            });
            Pop(t);
            return t;
        }

        internal static Slider Fader(int col, string label, string tip, float least, float most, Func<float> get, Func<float, string> read, Action<float> set)
        {
            var box = UnityEngine.Object.Instantiate(tile, body, false);
            Place(box, X(col), Y(.5f), Cell, Cell * 2);
            box.name = "Fader " + label;
            Press(box, tip, () => { });
            box.GetComponent<Button>().interactable = true;
            var name = box.Find("Text").GetComponent<Text>();
            Inside(name.transform, 0, 330, 384, 130);
            name.text = label;
            name.fontSize = 60;
            var number = Words(box, "", 0, -335, 384, 110, 72);
            var t = UnityEngine.Object.Instantiate(slider, box, false);
            t.gameObject.SetActive(true);
            Inside(t, 0, -10, 102, 500);
            var s = t.GetComponent<Slider>();
            s.onValueChanged = new Slider.SliderEvent();
            s.wholeNumbers = false;
            s.minValue = least;
            s.maxValue = most;
            s.value = get();
            number.text = read(get());
            s.onValueChanged.AddListener(v =>
            {
                set(v);
                number.text = read(get());
            });
            refresh.Add(() =>
            {
                if (Mathf.Abs(s.value - get()) > .06f)
                    s.value = get();
            });
            Pop(box);
            return s;
        }

        internal static Text Info(float col, float row, float w, float h, string s, int size, TextAnchor side = TextAnchor.MiddleCenter)
        {
            var t = UnityEngine.Object.Instantiate(panel, body, false);
            Place(t, X(col) + Cell * (w - 1) / 2, Y(row) - Cell * (h - 1) / 2, Cell * w - 24, Cell * h - 24);
            t.name = "Info";
            t.gameObject.SetActive(true);
            Pop(t);
            return Words(t, s, 0, 0, Cell * w - 100, Cell * h - 90, size, side);
        }

        internal static void Arrows(int at, int pages, Action<int> go)
        {
            if (pages < 2)
                return;
            for (int k = 0; k < 2; k++)
            {
                int to = at + (k == 0 ? -1 : 1);
                var t = UnityEngine.Object.Instantiate(arrow, body, false);
                Place(t, X(3), Y(k), 330, 330);
                t.name = k == 0 ? "Arrow up" : "Arrow down";
                t.GetComponent<Image>().sprite = Picture(k == 0 ? "Icon_Up_Arrow" : "Icon_Down_Arrow");
                bool can = to >= 0 && to < pages;
                t.GetComponent<Button>().interactable = can;
                Press(t, "Page " + (at + 1) + " of " + pages, () =>
                {
                    if (can)
                        go(to);
                });
                Pop(t);
            }
        }

        internal static Transform Moon(Transform on, float x, float y, float size)
        {
            var g = Empty(on, "Moon", x, y, 300, 300);
            g.transform.localScale = Vector3.one * size;
            var full = Icon(g.transform, "Icon_UserStatusDot", 0, 0, 230, Paint.Hex("0ea6ad"));
            Icon(g.transform, "Icon_UserStatusDot", 52, 34, 196, new Color(.03f, .03f, .06f)).name = "Bite";
            Icon(g.transform, "FavoriteStar-yellow-outline-512", 74, 56, 74, Color.white).transform.localEulerAngles = new Vector3(0, 0, 12);
            var orbit = new GameObject("Orbit", typeof(RectTransform)).transform;
            orbit.gameObject.layer = on.gameObject.layer;
            orbit.SetParent(g.transform, false);
            orbit.localEulerAngles = new Vector3(0, 0, 24);
            orbit.localScale = new Vector3(1, .3f, 1);
            Icon(orbit, "popup-mid_ring", 0, 0, 390, Paint.Hex("0ea6ad"));
            return g;
        }

        internal static void Spin(Transform t, float speed)
        {
            moving.Add(() =>
            {
                if (t != null && Settings.Moving.Value)
                    t.Rotate(0, 0, speed * Time.unscaledDeltaTime);
            });
        }

        internal static Transform Dots(Transform on, float x, float y, float radius, int count, float size, Color color)
        {
            var g = Empty(on, "Dots", x, y, 10, 10);
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2 / count;
                Icon(g, "Icon_UserStatusDot", Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, i % 3 == 0 ? size * 1.7f : size, color);
            }

            return g;
        }

        internal static Transform Room(int col, int row, int w, int h)
        {
            var g = new GameObject("Room", typeof(RectTransform));
            g.layer = page.gameObject.layer;
            g.transform.SetParent(body, false);
            Place(g.transform, X(col) + Cell * (w - 1) / 2, Y(row) - Cell * (h - 1) / 2, Cell * w, Cell * h);
            return g.transform;
        }

        static float frames = 60;

        static void Frame()
        {
            var b = UnityEngine.Object.Instantiate(back, body, false);
            Place(b, X(3), Y(2), Cell, Cell);
            b.name = "Back";
            Press(b, "Go back", Back);
            Pop(b);

            var top = Words(page, "", 0, 0, 1080, 100, 78, TextAnchor.MiddleLeft);
            Place(top.transform, 600, -1735, 1110, 100);
            var clock = Words(page, "", 0, 0, 400, 100, 78, TextAnchor.MiddleRight);
            Place(clock.transform, 1420, -1735, 430, 100);
            var low = Words(page, "", 0, 0, 1080, 80, 54, TextAnchor.MiddleLeft);
            Place(low.transform, 600, -1850, 1110, 90);
            var right = Words(page, "", 0, 0, 500, 80, 54, TextAnchor.MiddleRight);
            Place(right.transform, 1420, -1850, 430, 90);
            string name = title == "" ? "M O N O" : "M O N O   /   " + title;
            moving.Add(() =>
            {
                frames = Mathf.Lerp(frames, 1 / Mathf.Max(Time.unscaledDeltaTime, .001f), .05f);
                if (top != null)
                    top.text = Settings.Moving.Value ? Paint.Shine(name, 9) : name;
            });
            var ping = menu.transform.Find("ShortcutMenu/PingText");
            live.Add(() =>
            {
                clock.text = DateTime.Now.ToString(Settings.Clock24.Value ? "HH:mm" : "h:mm tt");
                bool news = Time.unscaledTime < saidUntil;
                low.text = news ? said : People.World == "" ? "Not in a world yet"
                    : People.World + "   -   " + (People.All.Count == 1 ? "only you here" : People.All.Count + " people here");
                low.color = news ? Paint.Pale : Color.white;
                right.text = Mathf.RoundToInt(frames) + " FPS" + (ping == null ? "" : "   " + ping.GetComponent<Text>().text.Replace("Png: ", "") + " ms");
            });
            if (Settings.Strip.Value)
                Strip();
        }

        static void Strip()
        {
            string[] names = { "Fly", "Fly through walls", "Third person", "Name tags", "Mirrors off", "Pickups off" };
            string[] icons = { "cloud 1", "Ghost", "follow cam mode", "InviteRequestIcon", "lens mode", "handwave" };
            Func<bool>[] get =
            {
                () => Moves.Flying, () => Settings.Walls.Value, () => Moves.Behind, () => VRCPlayer.GlobalNameplateVisibility(),
                () => Scenery.Off("mirrors"), () => Scenery.Off("pickups")
            };
            Action<bool>[] set =
            {
                Moves.Fly, Pages.SetWalls, Moves.Third, v => VRCPlayer.ToggleGlobalNameplateVisibility(), v => Pages.Hide("mirrors", v), v => Pages.Hide("pickups", v)
            };
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var t = Button(1680 + 112, -525 - 210 * i, 210, 210, "", null, names[i], () => set[k](!get[k]()));
                t.name = "Strip " + names[i];
                var p = Icon(t, icons[i], 0, 0, 120);
                Action look = () =>
                {
                    if (p != null)
                        p.color = p.sprite == null ? Color.clear : get[k]() ? Color.white : new Color(1, 1, 1, .28f);
                };
                live.Add(look);
                var lit = Icon(t, "Icon_UserStatusDot", 70, 70, 34, Paint.Hex("0ea6ad"));
                live.Add(() =>
                {
                    if (lit != null)
                        lit.enabled = get[k]();
                });
            }
        }
    }
}
