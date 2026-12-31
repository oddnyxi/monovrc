// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using MelonLoader;
using MelonLoader.TinyJSON;
using UnityEngine;

namespace MonoVRC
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
        internal string Name = "";
        internal bool Bot;
    }

    static class Rpc
    {
        internal const byte Code = 177;
        const int MaxLength = 4000;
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

        internal static void On(string what, Action<Call> then)
        {
            handlers[what] = then;
        }

        internal static bool Send(string what, string data = null, params int[] to)
        {
            if (People.Me == null)
                return false;
            var s = "{\"n\":" + Json.Quote(what) + ",\"d\":" + (data ?? "null") + (
                to.Length > 0 ? ",\"to\":[" + string.Join(",", Array.ConvertAll(to, x => x.ToString())) + "]" : "")
                + "}";
            return s.Length <= MaxLength && PhotonLine.Send(Code, s);
        }

        internal static int Seen;

        internal static bool Raw(byte code, byte[] data, bool reliable)
        {
            return People.Me != null && PhotonLine.Send(code, data, reliable);
        }

        internal static PhotonPeer Line => PhotonLine.Peer;

        internal static int ServerTime => Line == null ? 0 : Line.ServerTimeInMilliSeconds;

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
            On("nb.reply", c => Toast.Say(c.Get("text"), "Server"));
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
                Name = Text.OneLine(Json.Get(v, "name")),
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
                Bots.Photon(Redirect.Photon);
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
                    "The game server doesn't answer MONO's calls: chat and staff commands are off here. " + left + " of " + tries + " calls left this game, and " + Seen + " events arrived. " + (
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
            Rpc.On("wave", c => Toast.Say(c.Name + " waves at you", "Hello"));
            Rpc.On("poke", c => Toast.Say(c.Name + " pokes you", "Hello"));
            Rpc.On("come", c => Toast.Say(c.Name + " wants you to come over", "Hello"));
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
                Toast.Say(c.Get("by") + " stopped you from moving", "Staff");
            });
            Rpc.On("nb.thaw", c =>
            {
                Hold(false);
                Toast.Say("You can move again", "Staff");
            });
            Rpc.On("nb.respawn", c =>
            {
                var me = People.Local;
                if (me != null)
                {
                    me.Respawn();
                    Toast.Say(c.Get("by") + " sent you to the spawn", "Staff");
                }
            });
            Rpc.On("nb.bring", c =>
            {
                var me = People.Local;
                var p = c.Who;
                if (me != null && p != null && p.Here)
                {
                    me.TeleportTo(p.At, me.GetRotation());
                    Toast.Say(c.Get("by") + " brought you over", "Staff");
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
            Toast.Say(
                Text.OneLine(by, 24) + (all ? " to everyone: " : ": ") + Text.OneLine(text, 160), all ? "Announcement" : "Staff");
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
        internal static void Show(string name, Vector3 at)
        {
        }

        internal static void Tick()
        {
        }

        internal static void Clear()
        {
        }
    }
}
