// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using VRC.Core;
using OldText = UnityEngine.UI.Text;

namespace NebulaLoader
{
    static class Login
    {
        const float W = 1180, H = 760, X = (1526 - W) / 2, Y = (1024 - H) / 2, FW = 580, FH = 720;
        const int Rows = 4;

        static readonly string[] first =
        {
            "LoginPrompt",
            "StoreLoginPrompt",
            "ViveportStoreLoginPrompt",
            "OculusStoreLoginPrompt"
        };

        static Transform auth;
        static readonly List<CanvasGroup> veiled = new List<CanvasGroup>();
        static RectTransform box, page, drop;
        static OldText about, said;
        static readonly List<Switch> switches = new List<Switch>();

        static readonly List<KeyValuePair<OldText, Func<string>>> live =
            new List<KeyValuePair<OldText, Func<string>>>();

        static bool dirty = true, was;
        static int from;
        static float asked = -99;
        static string state = "", wrong = "", busy = "", form = "";
        static float saidUntil;
        static readonly Color Glass = new Color(9 / 255f, 9 / 255f, 11 / 255f, .8f);

        internal static void Build(Transform a)
        {
            auth = a;
            foreach (var n in first.Concat(new[] { "LoginUserPass", "LoginCreateFindVS", "LoginCreateAccount" }))
            {
                var p = a.Find(n);
                if (p == null)
                    continue;
                var g = p.GetComponent<CanvasGroup>();
                veiled.Add(g != null ? g : p.gameObject.AddComponent<CanvasGroup>());
            }

            box = Ui.Box(a, "Sheet", 0, 0, 1526, 1024);
            box.gameObject.SetActive(false);
            Theme.Watch(a.gameObject, true);
        }

        static void Go(string to)
        {
            form = to;
            Say("");
            Keys.Drop();
            dirty = true;
        }

        static void Draw()
        {
            dirty = false;
            int layer = Ui.Layer;
            Ui.Layer = auth.gameObject.layer;
            if (page != null)
            {
                page.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(page.gameObject);
            }

            page = Ui.Box(box, "Page", 0, 0, 1526, 1024);
            drop = null;
            said = about = null;
            switches.Clear();
            live.Clear();
            if (busy != "")
                Busy();
            else if (form == "sign")
                SignForm();
            else if (form == "make")
                MakeForm();
            else if (form == "server")
                ServerForm();
            else
                List();
            Ui.Layer = layer;
        }

        static void Say(string s)
        {
            wrong = s;
            saidUntil = Time.unscaledTime + 10;
            if (said != null)
                said.text = s;
        }

        static RectTransform Sheet(float x, float y, float w, float h)
        {
            var b = Ui.Box(page, "Glass", x, y, w, h);
            Ui.Fill(b, 20, Glass, false, true);
            Ui.Fill(Ui.Box(b, "Edge", 0, 0, w, h), 20, Ui.Rule1, true);
            return b;
        }

        static void List()
        {
            var b = Sheet(X, Y, W, H);
            Ui.Accent(Ui.Icon(b, "moon", 48, 44, 56, Ui.Bright));
            Ui.Line(
                b, Accounts.Now == null ? "Nebulaware" : Accounts.Now.Name, 124, 34, 520, 46, 38, Ui.Bright,
                TextAnchor.MiddleLeft, true);
            about = Ui.Words(b, "", 124, 78, 520, 30, 20, Ui.Dim);
            var side = Ui.Box(b, "Side", 684, 20, W - 704, H - 40);
            Ui.Fill(side, 14, Ui.Bar);
            const float w = W - 704 - 64;
            Head(side, "Server", 24, w);
            var server = Field(side, 60, w - 76, () => Accounts.Now == null ? Endpoint.Server : Accounts.Now.Name);
            server.GetComponent<Button>().onClick.AddListener(
                new Action(() => Menu.Guard("Servers", () => Open(side, 60, Servers()))));
            Small(side, "plus", 32 + w - 64, 60, "Add a server", () => Go("server"));
            Flip(
                side, 160, w, "Ask which account", "Off: straight in with the last one",
                () => Settings.AskAccount.Value, v => Settings.Set(Settings.AskAccount, v));
            Flip(
                side, 248, w, "Sign in as offline", "Your status says offline to others",
                () => Settings.Invisible.Value, v => Settings.Set(Settings.Invisible, v));
            var l = Prompt();
            var p = l == null ? null : l.Find("LanguagePanel");
            var t = p == null ? null : p.Find("Language");
            var says = t == null ? null : t.GetComponent<OldText>();
            if (says != null)
            {
                Head(side, "Language", 356, w);
                Small(side, "back", 32, 392, "Language", () => Push(p, "SelectPrevLang"));
                Small(side, "next", 32 + w - 64, 392, "Language", () => Push(p, "SelectNextLang"));
                live.Add(
                    new KeyValuePair<OldText,
                    Func<string>>(
                        Ui.Words(side, "", 104, 392, w - 144, 64, 23, Ui.Bright, TextAnchor.MiddleCenter, true),
                        () => says.text ?? ""));
            }

            Ui.Words(side, "Nebula Loader " + Loader.Version, 32, 662, w, 30, 18, Ui.Dim);
            People(Ui.Box(b, "Accounts", 48, 148, 588, H - 148));
        }

        static void Head(RectTransform to, string s, float y, float w)
        {
            Ui.Words(to, s, 32, y, w, 30, 20, Ui.Dim, TextAnchor.MiddleLeft, true);
        }

        static RectTransform Field(RectTransform to, float y, float w, Func<string> say)
        {
            var r = Ui.Raise(Ui.Press(to, "List", 32, y, w, 64, () =>
            {
            }));
            var t = Ui.Words(r, "", 22, 0, w - 76, 64, 23, Ui.Bright, TextAnchor.MiddleLeft, true);
            string had = null;
            live.Add(new KeyValuePair<OldText, Func<string>>(t, () =>
            {
                var s = say();
                if (s != had)
                {
                    had = s;
                    t.text = s;
                    Ui.Cut(t, w - 76);
                }

                return t.text;
            }));
            Ui.Icon(r, "down", w - 44, 20, 24, Ui.Dim);
            return r;
        }

        static void Small(RectTransform to, string icon, float x, float y, string what, Action act)
        {
            var r = Ui.Raise(Ui.Press(to, what, x, y, 64, 64, act));
            Ui.Icon(r, icon, 18, 18, 28, Ui.Bright);
        }

        static void Flip(RectTransform to, float y, float w, string text, string more, Func<bool> get, Action<bool> set)
        {
            var r = Ui.Box(to, "Row", 16, y, w + 32, 80);
            var face = Ui.Fill(r, 12, Ui.C("1f1f23"));
            Ui.Words(r, text, 16, 12, w - 90, 30, 23, Ui.Bright, TextAnchor.MiddleLeft, true);
            Ui.Words(r, more, 16, 43, w - 90, 24, 17, Ui.Dim);
            var s = Ui.Knob(r, w - 60, 20, get);
            Ui.Click(r, face, text, () =>
            {
                set(!get());
                s.Tick();
            }, true);
            switches.Add(s);
        }

        static void Push(Transform p, string name)
        {
            var t = p.Find(name);
            if (t != null)
                t.GetComponent<Button>().onClick.Invoke();
        }

        static Transform Prompt()
        {
            foreach (var n in first)
            {
                var t = auth.Find(n);
                if (t != null && t.gameObject.activeInHierarchy)
                    return t;
            }

            return null;
        }

        static void People(RectTransform l)
        {
            var all = Accounts.Here.ToList();
            if (from >= all.Count)
                from = 0;
            if (all.Count == 0)
            {
                Ui.Words(
                    l, "Sign in once and your account is kept here,", 0, 96, 588, 34, 23, Ui.Dim,
                    TextAnchor.MiddleCenter);
                Ui.Words(
                    l, "so next time you only have to pick it.", 0, 130, 588, 34, 23, Ui.Dim, TextAnchor.MiddleCenter);
                var go = Ui.Press(l, "Sign in", 94, 214, 400, 84, () => Go("sign"));
                Ui.Main(go, "Sign in", 400, 84, 27);
                Key(l, "Create an account", 94, 316, 400, 76, () => Go("make"));
            }
            else
            {
                Ui.Words(l, "Choose an account", 0, 0, 400, 34, 22, Ui.Dim, TextAnchor.MiddleLeft, true);
                if (all.Count > Rows)
                    Key(l, (from / Rows + 1) + " of " + ((all.Count + Rows - 1) / Rows), 448, -8, 140, 48, () =>
                    {
                        from = from + Rows >= all.Count ? 0 : from + Rows;
                        dirty = true;
                    });
                float y = 52;
                foreach (var a in all.Skip(from).Take(Rows))
                {
                    var x = a;
                    float armed = 0;
                    var r = Ui.Press(l, "Sign in as " + a.Name, 0, y, 508, 92, () => Pick(x));
                    Ui.Portrait(r, 16, 14, 64, a.Name, a.Icon);
                    Ui.Line(r, a.Name, 100, 16, 390, 34, 26, Ui.Bright, TextAnchor.MiddleLeft, true);
                    Ui.Words(r, Ago(a.Used), 100, 50, 390, 26, 18, Ui.Dim);
                    var d = Ui.Press(l, "Forget " + a.Name, 520, y, 68, 92, () =>
                    {
                        if (Time.unscaledTime < armed)
                        {
                            Accounts.Drop(x);
                            dirty = true;
                            return;
                        }

                        armed = Time.unscaledTime + 4;
                        Say("Press the cross again to take " + x.Name + " off this PC");
                    });
                    Ui.Icon(d, "close", 23, 35, 22, Ui.Dim);
                    y += 104;
                }

                Key(l, "Another account", 0, 484, 288, 72, () => Go("sign"));
                Key(l, "Create an account", 300, 484, 288, 72, () => Go("make"));
            }

            said = Ui.Words(l, wrong, 0, 564, 588, 30, 19, Ui.C("ff9b9b"));
        }

        static void Key(RectTransform to, string s, float x, float y, float w, float h, Action act)
        {
            var r = Ui.Press(to, s, x, y, w, h, act);
            Ui.Words(r, s, 0, 0, w, h, 22, Ui.Bright, TextAnchor.MiddleCenter, true);
        }

        internal static string Ago(DateTime t)
        {
            var d = DateTime.UtcNow - t;
            return d.TotalMinutes < 5
                ? "Used just now"
                : d.TotalHours < 1
                ? "Used " + (int)d.TotalMinutes + " minutes ago"
                : d.TotalHours < 24
                ? "Used " + (int)d.TotalHours + ((int)d.TotalHours == 1 ? " hour ago" : " hours ago")
                : d.TotalDays < 2
                ? "Used yesterday"
                : "Used " + (int)d.TotalDays + " days ago";
        }

        sealed class Choice
        {
            internal string Text;
            internal bool Now;
            internal Action Do, Drop;
        }

        static void Shut()
        {
            if (drop != null)
            {
                drop.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(drop.gameObject);
            }

            drop = null;
        }

        static float under = -1;

        static void Open(RectTransform side, float y0, List<Choice> all, int start = 0)
        {
            bool again = drop != null && start == 0 && under == y0;
            Shut();
            if (again)
                return;
            under = y0;
            int layer = Ui.Layer;
            Ui.Layer = auth.gameObject.layer;
            const int most = 6;
            var show = all.Skip(start).Take(most).ToList();
            bool more = all.Count > most;
            const float w = 412;
            float high = show.Count * 56 + (more ? 56 : 0) + 16;
            var d = drop = Ui.Box(side, "Open list", 32, y0 + 70, w, high);
            d.SetAsLastSibling();
            Ui.Fill(d, 12, Ui.C("1c1c20"), false, true);
            Ui.Fill(Ui.Box(d, "Edge", 0, 0, w, high), 12, Ui.Edge2, true);
            float y = 8;
            foreach (var c in show)
            {
                var x = c;
                float cw = w - 16 - (c.Drop == null ? 0 : 56);
                Quiet(d, 8, y, cw, () =>
                {
                    Shut();
                    x.Do();
                    dirty = true;
                }, r =>
                {
                    Ui.Line(
                        r, x.Text, 16, 0, cw - (x.Now ? 70 : 32), 56, 21, x.Now ? Ui.Bright : Ui.Dim,
                        TextAnchor.MiddleLeft, x.Now);
                    if (x.Now)
                        Ui.Accent(Ui.Fill(Ui.Box(r, "Dot", cw - 32, 23, 10, 10), 5, Ui.Bright));
                });
                if (c.Drop != null)
                    Quiet(d, w - 64, y, 56, () =>
                    {
                        Shut();
                        x.Drop();
                        dirty = true;
                    }, r => Ui.Icon(r, "close", 18, 18, 20, Ui.Dim));
                y += 56;
            }

            if (more)
            {
                int then = start + most >= all.Count ? 0 : start + most;
                Quiet(d, 8, y, w - 16, () =>
                {
                    Shut();
                    under = -1;
                    Open(side, y0, all, then);
                }, r => Ui.Words(r, then == 0 ? "Back to the start" : "More (" + (all.Count - start - most) + ")", 16, 0, w - 40, 56, 21, Ui.Bright, TextAnchor.MiddleLeft, true));
            }

            Ui.Layer = layer;
        }

        static void Quiet(RectTransform to, float x, float y, float w, Action act, Action<RectTransform> fill)
        {
            var r = Ui.Box(to, "Choice", x, y, w, 56);
            var f = Ui.Fill(r, 8, Ui.Over);
            Ui.Click(r, f, "Choice", act, true);
            fill(r);
        }

        static List<Choice> Servers()
        {
            return Accounts.Servers.Select(
                v => new Choice {
                    Text = v.Name, Now = v.Api == Rewriter.ApiRoot, Do = () => Use(v),
                    Drop = v.Api == Rewriter.ApiRoot ? (Action)null : () =>
            {
                Accounts.Servers.Remove(v);
                Accounts.SaveServers();
            } }).ToList();
        }

        static RectTransform Card(string words)
        {
            var c = Sheet((1526 - FW) / 2, (1024 - FH) / 2, FW, FH);
            Ui.Accent(Ui.Icon(c, "moon", FW / 2 - 36, 40, 72, Ui.Bright));
            Ui.Words(c, words, 0, 124, FW, 60, 40, Ui.Bright, TextAnchor.MiddleCenter, true);
            Ui.Words(c, Endpoint.Server, 0, 182, FW, 34, 21, Ui.Dim, TextAnchor.MiddleCenter);
            return c;
        }

        static string typed = "", secret = "", again = "";

        static Field Line(RectTransform c, float y, string hint, string value, bool hidden, Action<string> changed)
        {
            return Keys.Make(c, 60, y, FW - 120, 72, hint, value, changed, null, hidden ? 128 : 200, hidden);
        }

        static void End(RectTransform c, float y, string word, Field last, Action act)
        {
            last.Enter = act;
            var b = Ui.Press(c, word, 60, y, FW - 120, 76, act);
            Ui.Main(b, word, FW - 120, 76, 26);
            Key(c, "Back", 60, y + 90, FW - 120, 68, () => Go(""));
            said = Ui.Words(c, wrong, 30, y + 168, FW - 60, 30, 18, Ui.C("ff9b9b"), TextAnchor.MiddleCenter);
        }

        static void SignForm()
        {
            var c = Card("Sign in");
            secret = "";
            var a = Line(c, 250, "Name", typed, false, v => typed = v);
            var b = Line(c, 338, "Password", "", true, v => secret = v);
            a.Next = b;
            End(c, 450, "Sign in", b, () => Enter(typed.Trim(), secret));
        }

        static void MakeForm()
        {
            var c = Card("Create an account");
            secret = again = "";
            var a = Line(c, 240, "Name", typed, false, v => typed = v);
            var b = Line(c, 324, "Password, at least 8 characters", "", true, v => secret = v);
            var d = Line(c, 408, "Password again", "", true, v => again = v);
            a.Next = b;
            b.Next = d;
            End(c, 506, "Create an account", d, Make);
        }

        static void ServerForm()
        {
            var c = Card("Add a server");
            Field f = null;
            f = Line(c, 290, "Its web address", "", false, v =>
            {
            });
            End(c, 400, "Add", f, () => Meet(f.Value.Trim()));
        }

        static void Busy()
        {
            var c = Sheet((1526 - FW) / 2, (1024 - FH) / 2, FW, FH);
            Ui.Accent(Ui.Icon(c, "moon", 250, 260, 80, Ui.Bright));
            Ui.Line(c, busy, 30, 370, 520, 50, 28, Ui.Bright, TextAnchor.MiddleCenter, true);
        }

        static void Use(Server v)
        {
            if (v.Api == Rewriter.ApiRoot)
                return;
            Endpoint.Use(v.Api, v.Photon);
            ApiCredentials.Clear();
            Web.Forget();
            asked = -99;
            state = "";
            Say("");
            dirty = true;
        }

        static void Meet(string c)
        {
            string to;
            try
            {
                if (c.Length > 0 && !c.Contains("://"))
                    c = "https://" + c;
                to = Rewriter.CleanApi(c);
            }
            catch (FormatException)
            {
                Say("It looks like vrc.example.com");
                return;
            }

            Say("Asking " + new Uri(to).Authority);
            Web.Meet(to, (code, v) =>
            {
                string photon = Json.Get(v, "photon"), name = Text.OneLine(Json.Get(v, "name"), 24);
                if (code != 200 || Json.Num(v, "nebula") < 1)
                {
                    Say(code == 0 ? "That server isn't answering" : "There's no Nebulaware server there");
                    return;
                }

                try
                {
                    photon = Rewriter.CleanPhoton(photon);
                }
                catch (FormatException)
                {
                    Say("It doesn't say where its game server is");
                    return;
                }

                var had = Accounts.Servers.Find(x => x.Api == to);
                if (had == null)
                    Accounts.Servers.Add(had = new Server { Api = to });
                had.Name = name == "" ? new Uri(to).Host : name;
                had.Photon = photon;
                Accounts.SaveServers();
                Go("");
                Use(had);
            });
        }

        static void Ask()
        {
            asked = Time.unscaledTime;
            var to = Rewriter.ApiRoot;
            Web.Meet(to, (code, v) =>
            {
                if (to != Rewriter.ApiRoot)
                    return;
                int n = Json.Num(v, "players");
                state = code == 0
                    ? "not answering"
                    : code != 200
                    ? "online"
                    : n == 0
                    ? "online, nobody playing"
                    : n == 1
                    ? "1 person playing"
                    : n + " people playing";
            });
        }

        static void Start(string name, string key)
        {
            var flow = Flow.field_Private_Static_MonoBehaviourPublicStObBoObInStAcObGaStUnique_0;
            if (flow == null)
                flow = UnityEngine.Object.FindObjectOfType<Flow>();
            if (flow == null)
            {
                Say("The game isn't ready yet. Try again in a moment");
                dirty = true;
                return;
            }

            Keys.Drop();
            Say("");
            Endpoint.SignIn = new[] { name, key };
            Endpoint.Asked = false;
            busy = "Signing in as " + name;
            signing = true;
            asking = false;
            since = Time.unscaledTime;
            Draw();
            MelonLogger.Msg("Signing in as " + name + ".");
            flow.StartCoroutine(flow.Method_Public_IEnumerator_String_String_PDM_1(name, key));
        }

        static bool signing, asking;
        static float since, quietSince;

        static void Watch()
        {
            if (!signing)
                return;
            var p = BigMenu.Root.Find("Popups/StandardPopup");
            var q = BigMenu.Root.Find("Popups/StandardPopupV2");
            bool says = p != null && p.gameObject.activeInHierarchy || q != null && q.gameObject.activeInHierarchy;
            float now = Time.unscaledTime;
            if (says)
            {
                asking = true;
                quietSince = now;
                return;
            }

            if (APIUser.IsLoggedIn)
            {
                if (now > since + 40)
                    Stop("You're signed in, but the game doesn't go on. Restart it and it goes straight in");
                return;
            }

            if (asking && now > quietSince + 1.5f)
                Stop(Endpoint.Asked ? "" : "The game didn't ask the server. The log may say why");
            else if (!asking && now > since + 25)
                Stop("The server didn't answer. Try once more");
        }

        static void Stop(string why)
        {
            MelonLogger.Msg("Sign-in ended" + (why == "" ? "." : ": " + why));
            Endpoint.SignIn = null;
            signing = false;
            busy = "";
            if (why != "")
                Say(why);
            dirty = true;
        }

        static void Pick(Account a)
        {
            Start(a.Name, a.Key);
        }

        static void Enter(string name, string pass)
        {
            if (name == "" || pass == "")
                Say("Type your name and your password");
            else
                Start(name, pass);
        }

        static void Make()
        {
            var name = typed.Trim();
            if (name.Length < 3)
            {
                Say("A name has at least 3 characters");
                return;
            }

            if (secret.Length < 8)
            {
                Say("A password has at least 8 characters");
                return;
            }

            if (secret != again)
            {
                Say("The two passwords aren't the same");
                return;
            }

            var pass = secret;
            Say("");
            busy = "Making your account";
            Draw();
            Web.Send("POST", "/auth/register", Json.Object("username", name, "password", pass), (code, v) =>
            {
                busy = "";
                if (code != 200)
                {
                    Say(Web.Wrong(code, v));
                    dirty = true;
                    return;
                }

                Start(name, pass);
            });
        }

        internal static void In()
        {
            if (signing)
                MelonLogger.Msg("Signed in.");
            Endpoint.SignIn = null;
            signing = false;
            busy = secret = again = form = "";
            dirty = true;
            Say("");
            var u = APIUser.CurrentUser;
            if (u != null && Settings.Invisible.Value != (u.status == "offline"))
                Web.Send(
                    "PUT", "/users/" + u.id, Json.Object("status", Settings.Invisible.Value ? "offline" : "active"),
                    null);
        }

        internal static void LateTick()
        {
            if (box != null && was)
                foreach (var g in veiled)
                    if (g != null && (g.alpha != 0 || g.blocksRaycasts))
                    {
                        g.alpha = 0;
                        g.blocksRaycasts = false;
                    }
        }

        internal static void Tick()
        {
            if (box == null)
                return;
            bool on = auth.gameObject.activeInHierarchy && veiled.Any(g => g != null && g.gameObject.activeInHierarchy);
            if (on != was)
            {
                was = on;
                box.gameObject.SetActive(on);
                if (on)
                {
                    box.SetAsLastSibling();
                    form = "";
                    dirty = true;
                }
                else
                    Keys.Drop();
            }

            LateTick();
            Watch();
            Ui.Mugs();
            if (wrong != "" && Time.unscaledTime > saidUntil)
                Say("");
            if (!on)
                return;
            if (dirty && (Keys.Now == null || busy != ""))
                Draw();
            foreach (var x in switches)
                x.Tick();
            foreach (var x in live)
            {
                var t = x.Value();
                if (x.Key.text != t)
                    x.Key.text = t;
            }

            if (about != null)
            {
                var t = Endpoint.Server + (state == "" ? "" : ", " + state);
                if (about.text != t)
                    about.text = t;
            }

            if (Time.unscaledTime > asked + 20)
                Ask();
        }
    }
}
