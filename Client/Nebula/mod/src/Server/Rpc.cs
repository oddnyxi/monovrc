// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using MelonLoader;
using MelonLoader.TinyJSON;
using UnhollowerBaseLib;
using UnityEngine;

namespace NebulaLoader
{
    sealed class Call
    {
        internal string What, Role;
        internal int From;
        internal Variant Data;

        internal Person Who
        {
            get
            {
                return People.All.Find(p => p.Id == From);
            }
        }

        internal string Name
        {
            get
            {
                var p = Who;
                return p == null ? "Someone" : p.Name;
            }
        }

        internal string Get(string k)
        {
            return Json.Get(Data, k);
        }
    }

    sealed class Card
    {
        internal string Version = "";
        internal string Role = "user";
        internal string Line = "";
        internal string Icon;
        internal bool Bot;
    }

    static class Rpc
    {
        internal const byte Code = 177;
        static PhotonPeer peer;
        static readonly Dictionary<string, Action<Call>> handlers = new Dictionary<string, Action<Call>>();
        internal static readonly Dictionary<int, Card> Cards = new Dictionary<int, Card>();
        internal static string Role = "user", Known = "user";
        internal static bool Joined;

        internal static bool Staff
        {
            get
            {
                return Known != "user";
            }
        }

        static string room = "";
        static float next, told;
        static int tries, left;

        internal static event Action Opened = delegate { };

        internal static void Connected(object p)
        {
            peer = p as PhotonPeer;
            Opened();
        }

        internal static void On(string what, Action<Call> then)
        {
            handlers[what] = then;
        }

        internal static bool Send(string what, string data = null, params int[] to)
        {
            if (peer == null || People.Me == null)
                return false;
            var s = "{\"n\":" + Json.Quote(what) + ",\"d\":" + (data ?? "null") + (
                to.Length > 0 ? ",\"to\":[" + string.Join(",", Array.ConvertAll(to, x => x.ToString())) + "]" : "")
                + "}";
            if (s.Length > 4000)
                return false;
            var p = new ParameterDictionary();
            p.Add(244, Code);
            p.Add(245, (Il2CppSystem.String)s);
            return Ship(p, SendOptions.SendReliable);
        }

        static IntPtr straight;
        static bool looked;
        internal static int Seen;

        static unsafe bool Ship(ParameterDictionary p, SendOptions how)
        {
            if (!looked)
            {
                looked = true;
                var f = typeof(PhotonPeer).GetField(
                    "NativeMethodInfoPtr_SendOperation_Public_Virtual_New_Boolean_Byte_ParameterDictionary_SendOptions_0",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (f != null)
                    straight = (IntPtr)f.GetValue(null);
                if (straight == IntPtr.Zero)
                    MelonLogger.Warning("Photon's own send wasn't found: chat and staff commands may stay off.");
            }

            if (straight == IntPtr.Zero)
                return peer.SendOperation(253, p, how);
            byte what = 253;
            var a = stackalloc void*[3];
            a[0] = &what;
            a[1] = (void*)p.Pointer;
            a[2] = &how;
            var wrong = IntPtr.Zero;
            var r = IL2CPP.il2cpp_runtime_invoke(straight, peer.Pointer, a, ref wrong);
            Il2CppException.RaiseExceptionIfNecessary(wrong);
            return *(bool*)IL2CPP.il2cpp_object_unbox(r);
        }

        static bool Hello()
        {
            return Send("hello", Json.Object("v", Loader.Version));
        }

        internal static bool Take(EventData e)
        {
            if (e.Code != Code)
                return false;
            var o = e.CustomData;
            if (o == null)
                return true;
            var v = Json.Read(o.ToString());
            var c = new Call
            {
                What = Json.Get(v, "n"),
                Data = Json.At(v, "d"),
                From = Json.Num(v, "from"),
                Role = Json.Get(v, "role")
            };
            Action<Call> h;
            if (handlers.TryGetValue(c.What, out h))
                try
                {
                    h(c);
                }
                catch (Exception x)
                {
                    MelonLogger.Error("Call " + c.What + ": " + x);
                }

            return true;
        }

        internal static void Start()
        {
            On("nb.room", c =>
            {
                Joined = true;
                Role = Known = c.Get("you");
                Cards.Clear();
                foreach (var p in Json.Items(Json.At(c.Data, "people")))
                    Meet(p);
                Extras.SendPlate();
            });
            On("nb.here", c => Meet(c.Data));
            On("nb.auth", c => Verification.Challenged(c.Data));
            On("nb.auth.ok", c => Verification.Confirmed(c.Data));
            Verification.Send = (name, data) => Send(name, data);
            Verification.Failed += why => Toast.Say(why);
            Verification.Start();
            On("nb.reply", c => Toast.Say(c.Get("text")));
            On("nb.notice", c => Extras.Announce(c.Get("by"), c.Get("text"), Json.Yes(c.Data, "all")));
            Extras.Start();
        }

        static void Meet(Variant v)
        {
            var p = Json.At(v, "plate");
            Cards[Json.Num(v, "nr")] = new Card
            {
                Version = Json.Get(v, "v"),
                Role = Json.Get(v, "role"),
                Line = Text.OneLine(Json.Get(p, "line"), 48),
                Icon = Json.Has(v, "icon") ? Json.Get(v, "icon") : null,
                Bot = Json.Num(v, "bot") > 0
            };
        }

        static float asked = -99;

        internal static void Ask()
        {
            if (!Web.SignedIn)
                return;
            asked = Time.unscaledTime;
            Web.Get("/auth/user", (s, v) =>
            {
                if (s != 200)
                    return;
                var d = Json.Get(v, "developerType");
                var is_ = d == "internal" ? "admin" : d == "moderator" ? "moderator" : "user";
                if (is_ != Known)
                    MelonLogger.Msg("Your role on this server: " + is_);
                Known = is_;
            });
        }

        internal static void Fresh()
        {
            if (Time.unscaledTime > asked + 5)
                Ask();
        }

        internal static void Tick()
        {
            if (Time.unscaledTime > told)
            {
                told = Time.unscaledTime + 1;
                if (!Web.SignedIn)
                {
                    Known = "user";
                    asked = -99;
                }
                else if (Time.unscaledTime > asked + 60)
                    Ask();
                Bots.Photon(Endpoint.Photon);
                Bots.Me(Known != "user", Web.Key, Rewriter.ApiRoot);
            }

            var now = People.Me == null ? "" : People.Room();
            if (now != room)
            {
                room = now;
                Joined = false;
                Role = "user";
                tries = left = 0;
                next = Time.unscaledTime + 1;
                Cards.Clear();
            }

            if (Joined || now == "" || Time.unscaledTime < next)
                return;
            tries++;
            next = Time.unscaledTime + (tries < 6 ? 4 : 30);
            if (Hello())
                left++;
            if (tries == 6)
                MelonLogger.Warning(
                    "The game server doesn't answer Nebula's calls: chat and staff commands are off here. " + left + " of " + tries + " calls left this game, and " + Seen + " events arrived. " + (
                        left == 0
                            ? "The game's connection didn't take them."
                            : "The server may need the newest Nebulaware."));
        }

        internal static void Command(string what, int target = 0, string text = "")
        {
            if (!Send("staff", Json.Object("do", what, "target", target, "text", text)))
                Toast.Say("Load into a world first");
            else if (!Joined)
                Toast.Say("The game server doesn't answer. It may need the newest Nebulaware");
        }
    }

    static class Extras
    {
        internal sealed class Said
        {
            internal string Text;
            internal float Until;
        }

        internal static readonly Dictionary<int, Said> Bubbles = new Dictionary<int, Said>();
        internal static bool Frozen;
        static bool typing;
        static string line = "";
        static float dots;

        internal static string Typing
        {
            get
            {
                return typing ? line : null;
            }
        }

        internal static void Start()
        {
            Rpc.On("chat", c =>
            {
                var t = Text.OneLine(c.Get("text"), 140);
                if (t == "" || !Settings.Chat.Value)
                    return;
                Bubbles[c.From] = new Said { Text = t, Until = Time.unscaledTime + 5 + t.Length * .06f };
                Journal.Chat(c.Name, t);
            });
            Rpc.On("typing", c =>
            {
                Said s;
                if (Settings.Chat.Value && (!Bubbles.TryGetValue(c.From, out s) || s.Text == "..."))
                    Bubbles[c.From] = new Said { Text = "...", Until = Time.unscaledTime + 3 };
            });
            Rpc.On("wave", c => Toast.Say(c.Name + " waves at you"));
            Rpc.On("poke", c => Toast.Say(c.Name + " pokes you"));
            Rpc.On("come", c => Toast.Say(c.Name + " wants you to come over"));
            Rpc.On("marker", c =>
            {
                if (Settings.Chat.Value)
                    Marker.Show(c.Name, new Vector3(Float(c, "x"), Float(c, "y"), Float(c, "z")));
            });
            Rpc.On(
                "nb.warn",
                c => Announce(
                    c.Get("by"), c.Get("text") == "" ? "This is a warning" : "Warning: " + c.Get("text"), false));
            Rpc.On("nb.freeze", c =>
            {
                Hold(true);
                Toast.Say(c.Get("by") + " stopped you from moving");
            });
            Rpc.On("nb.thaw", c =>
            {
                Hold(false);
                Toast.Say("You can move again");
            });
            Rpc.On("nb.respawn", c =>
            {
                var me = People.Local;
                if (me != null)
                {
                    me.Respawn();
                    Toast.Say(c.Get("by") + " sent you to the spawn");
                }
            });
            Rpc.On("nb.bring", c =>
            {
                var me = People.Local;
                var p = c.Who;
                if (me != null && p != null && p.Here)
                {
                    me.TeleportTo(p.At, me.GetRotation());
                    Toast.Say(c.Get("by") + " brought you over");
                }
            });
        }

        static float Float(Call c, string k)
        {
            float f;
            return float.TryParse(
                c.Get(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                out f)
                && Mathf.Abs(f) < 100000
                ? f
                : 0;
        }

        static void Hold(bool on)
        {
            Frozen = on;
            var me = People.Local;
            if (me != null)
                me.Immobilize(on || typing);
        }

        internal static void Announce(string by, string text, bool all)
        {
            if (Notes.On)
                Notes.Show(
                    all ? "notice" : "warn", Text.OneLine(by, 24) + (all ? " to everyone" : ""), text, "", "", 12);
            Toast.Quiet(Text.OneLine(by, 24) + (all ? " to everyone: " : ": ") + Text.OneLine(text, 200));
            Notice = Text.OneLine(text, 200);
            NoticeBy = Text.OneLine(by, 24);
            NoticeUntil = Time.unscaledTime + 8;
        }

        internal static string Notice, NoticeBy;
        internal static float NoticeUntil;

        internal static void Say(string text)
        {
            text = Text.OneLine(text, 140);
            if (text == "")
                return;
            if (!Rpc.Send("chat", Json.Object("text", text)))
            {
                Toast.Say("Load into a world first");
                return;
            }

            Journal.Chat("You", text);
            if (!Rpc.Joined)
                Toast.Say("Nobody here can see chat yet");
        }

        internal static void SendPlate()
        {
            Rpc.Send("plate", Json.Object("line", Settings.PlateLine.Value));
        }

        internal static void Mark()
        {
            RaycastHit hit;
            var cam = Camera.main;
            if (cam == null)
                return;
            if (
                !Physics.Raycast(
                    cam.transform.position + cam.transform.forward * .5f, cam.transform.forward, out hit, 500))
            {
                Toast.Say("There's nothing to mark there");
                return;
            }

            var p = hit.point;
            Rpc.Send("marker", Json.Object("x", p.x, "y", p.y, "z", p.z));
            Marker.Show("You", p);
        }

        internal static void Tick()
        {
            if (People.Local == null)
            {
                typing = false;
                Frozen = false;
                return;
            }

            if (!typing)
            {
                if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.Return))
                    Open(true);
                else if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.M))
                    Mark();
                Marker.Tick();
                return;
            }

            Marker.Tick();
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Open(false);
                return;
            }

            foreach (var c in Input.inputString ?? "")
                if (c == '\b')
                {
                    if (line.Length > 0)
                        line = line.Substring(0, line.Length - 1);
                }
                else if (c == '\n' || c == '\r')
                {
                    if (line.Trim() == "")
                        continue;
                    Say(line);
                    Open(false);
                    return;
                }
                else if (!char.IsControl(c) && line.Length < 140)
                    line += c;
            if (Time.unscaledTime > dots && line != "")
            {
                dots = Time.unscaledTime + 2;
                Rpc.Send("typing");
            }
        }

        static void Open(bool on)
        {
            typing = on;
            line = "";
            var me = People.Local;
            if (me != null)
                me.Immobilize(on || Frozen);
        }

        internal static void NewWorld()
        {
            Bubbles.Clear();
            Frozen = false;
            typing = false;
            Marker.Clear();
        }
    }

    static class Marker
    {
        sealed class Pin
        {
            internal GameObject O;
            internal float Until;
        }

        static readonly List<Pin> pins = new List<Pin>();

        internal static void Show(string name, Vector3 at)
        {
            if (pins.Count > 12)
            {
                UnityEngine.Object.Destroy(pins[0].O);
                pins.RemoveAt(0);
            }

            var o = new GameObject("Nebula Marker");
            var c = o.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            var r = o.GetComponent<RectTransform>();
            r.sizeDelta = new Vector2(300, 160);
            r.pivot = new Vector2(.5f, 0);
            o.transform.position = at;
            o.transform.localScale = Vector3.one * .004f;
            int layer = Ui.Layer;
            Ui.Layer = 0;
            try
            {
                Ui.Accent(Ui.Icon(r, "here", 110, 74, 80, Ui.Bright));
                var p = Ui.Box(r, "Name", 40, 20, 220, 46);
                Ui.Fill(p, 10, Ui.Back);
                if (Ui.Font != null)
                    Ui.Text(p, name, 0, 0, 220, 46, 24, Ui.Bright, TMPro.TextAlignmentOptions.Center, true);
            }
            finally
            {
                Ui.Layer = layer;
            }

            pins.Add(new Pin { O = o, Until = Time.unscaledTime + 10 });
        }

        internal static void Tick()
        {
            var cam = Camera.main;
            for (int i = pins.Count - 1; i >= 0; i--)
            {
                var p = pins[i];
                if (p.O == null || Time.unscaledTime > p.Until)
                {
                    if (p.O != null)
                        UnityEngine.Object.Destroy(p.O);
                    pins.RemoveAt(i);
                    continue;
                }

                if (cam == null)
                    continue;
                var d = p.O.transform.position - cam.transform.position;
                p.O.transform.rotation = Quaternion.LookRotation(d);
                p.O.transform.localScale = Vector3.one * Mathf.Clamp(d.magnitude * .0011f, .002f, .03f);
            }
        }

        internal static void Clear()
        {
            pins.Clear();
        }
    }
}
