// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NebulaLocal.Core;
using UnityEngine;
using VRC.SDKBase;
using Destination = VRC.SDKBase.RPC.Destination;
using Broadcast = VRC.SDKBase.VRC_EventHandler.VrcBroadcastType;
using UnhollowerBaseLib;

namespace MonoVRC
{
    static partial class Pages
    {
        static string OtherSongs
        {
            get { return Tune.Folder; }
        }

        static readonly Action Recordings = BotTapes;

        static void Photon()
        {
            Menu.Title("Photon");
            Menu.Line(() => "In " + Wire.In.Rate + " a second   -   out " + Wire.Out.Rate + " a second   -   "
                + Guards.Dropped + " ignored");
            Menu.Into("Bots", "bot", BotsPage);
            Menu.Into("Protections", "firewall", PhotonGuards);
            Menu.Into("Tools", "toolbox", PhotonTools);
            Menu.Into("Fun", "party", PhotonFun);
            Menu.Head("Right now");
            Menu.Line(() => "Bots:   " + Bots.State);
            Menu.Line(() => "Your voice:   " + Voice.Says);
            Menu.Line(() => "Recordings:   " + Tapes.Says);

            Menu.Head("Exploit Tests");

            Menu.Tile("Floordrop ROT", "respawn", () => {
                string here = People.Room();
                if (string.IsNullOrEmpty(here) || !here.Contains(":")) return;
                int split = here.IndexOf(':');
                var worldId = here.Substring(0, split);
                var instanceId = here.Substring(split + 1);
                var playerCount = 0;
                var portalTime = 15f;
                var me = People.Me;
                var rotation = Quaternion.Euler(222222399999, 222222399999, 222222399999);
                var position = me.At + rotation * Vector3.forward * 2f;
                var portalObj = Networking.Instantiate(Broadcast.Always, "Portals/PortalInternalDynamic", position, rotation);

                var args = new Il2CppReferenceArray<Il2CppSystem.Object>(3);
                args[0] = (Il2CppSystem.String)worldId;
                args[1] = (Il2CppSystem.String)instanceId;
                args[2] = new Il2CppSystem.Int32 { m_value = playerCount }.BoxIl2CppObject();
                Networking.RPC(Destination.AllBufferOne, portalObj, "ConfigurePortal", args);

                var timer = new Il2CppReferenceArray<Il2CppSystem.Object>(1);
                timer[0] = new Il2CppSystem.Single { m_value = 30f - portalTime }.BoxIl2CppObject();
                Networking.RPC(Destination.AllBufferOne, portalObj, "SetTimerRPC", timer);
            });

            Menu.Tile("Floordrop ROT & POS", "respawn", () => {
                string here = People.Room();
                if (string.IsNullOrEmpty(here) || !here.Contains(":")) return;
                int split = here.IndexOf(':');
                var worldId = here.Substring(0, split);
                var instanceId = here.Substring(split + 1);
                var playerCount = 0;
                var portalTime = 15f;
                var position = new Vector3(222222399999, 222222399999, 222222399999);
                var rotation = Quaternion.Euler(222222399999, 0, 0);
                var portalObj = Networking.Instantiate(Broadcast.Always, "Portals/PortalInternalDynamic", position, rotation);

                var args = new Il2CppReferenceArray<Il2CppSystem.Object>(3);
                args[0] = (Il2CppSystem.String)worldId;
                args[1] = (Il2CppSystem.String)instanceId;
                args[2] = new Il2CppSystem.Int32 { m_value = playerCount }.BoxIl2CppObject();
                Networking.RPC(Destination.AllBufferOne, portalObj, "ConfigurePortal", args);

                var timer = new Il2CppReferenceArray<Il2CppSystem.Object>(1);
                timer[0] = new Il2CppSystem.Single { m_value = 30f - portalTime }.BoxIl2CppObject();
                Networking.RPC(Destination.AllBufferOne, portalObj, "SetTimerRPC", timer);
            });

            Menu.Tile("Floordrop 2", "respawn", () => {
                string here = People.Room();
                if (string.IsNullOrEmpty(here) || !here.Contains(":")) return;
                int split = here.IndexOf(':');
                var worldId = here.Substring(0, split);
                var instanceId = here.Substring(split + 1);
                var playerCount = 0;
                var portalTime = 15f;
                var me = People.Me;
                var rotation = Quaternion.Euler(0f, me.Game.transform.eulerAngles.y, 0f);
                var position = me.At + rotation * Vector3.forward * 2f;
                var portalObj = Networking.Instantiate(Broadcast.Always, "Portals/PortalInternalDynamic", position, rotation);

                var args = new Il2CppReferenceArray<Il2CppSystem.Object>(3);
                args[0] = (Il2CppSystem.String)worldId;
                args[1] = (Il2CppSystem.String)instanceId;
                args[2] = new Il2CppSystem.Int32 { m_value = playerCount }.BoxIl2CppObject();
                Networking.RPC(Destination.AllBufferOne, portalObj, "ConfigurePortal", args);

                var timer = new Il2CppReferenceArray<Il2CppSystem.Object>(1);
                timer[0] = new Il2CppSystem.Single { m_value = 30f - portalTime }.BoxIl2CppObject();
                Networking.RPC(Destination.AllBufferOne, portalObj, "SetTimerRPC", timer);
            });
        }

        static void PhotonGuards()
        {
            Menu.Title("Photon Protections");
            Menu.Line(() => Guards.Checked + " packets looked into, " + Guards.Dropped + " ignored, " + Guards.Hushed
                + " from people you shut out");
            Guard("Broken\nvoice packets", "badvoice", Settings.GuardVoice);
            Guard("Loud voices", "loud", Settings.GuardLoud);
            Guard("Broken\nmovement", "badmoves", Settings.GuardMoves);
            Guard("Emoji and\nportal floods", "emojiflood", Settings.GuardCalls);
            Guard("Event\nfloods", "flood", Settings.GuardEvents);
            Guard("Udon\nfloods", "code", Settings.GuardUdon);
            Guard("My bots\nmay pass", "botpass", Settings.GuardMyBots);
            Menu.Into("People", "people", PhotonPeople);
            Menu.Slide("A voice is too loud from", .2f, .9f, () => Settings.LoudAt.Value, Percent,
                v => Settings.Set(Settings.LoudAt, Mathf.Round(v * 20) / 20));
            Menu.Slide("Events let through", .25f, 2, () => Settings.Strict.Value,
                v => v.ToString("0.00") + "x" + (Mathf.Abs(v - 1) < .03f ? ", normal" : ""),
                v => Settings.Set(Settings.Strict, Mathf.Round(v * 20) / 20));
            Menu.Head("How voice is checked");
            Menu.Info("Each USpeak packet: its sender, clock, size, every 20 ms piece, and sound per second");
            Menu.Line(() => Wire.VoiceKnown
                ? "On: your own voice showed how a real packet looks here"
                : Settings.VoiceLayout.Value == 2
                ? "Only size and loudness: voice here is packed in a way MONO doesn't know"
                : "Only size and loudness until you have talked for a moment, to learn how a real one looks");
            Menu.Info("A voice that stays too loud is cut off for 10 seconds, then for longer each time");
            Menu.Head("Ignored lately");
            Menu.Watch(() => Guards.Cut.Count == 0 ? 0 : Guards.Cut[Guards.Cut.Count - 1].GetHashCode());
            if (Guards.Cut.Count == 0)
                Menu.Info("Nothing yet");
            foreach (var s in Guards.Cut.AsEnumerable().Reverse().Take(10))
                Menu.Info(s);
        }

        static void Guard(string label, string icon, MelonLoader.MelonPreferences_Entry<bool> e)
        {
            Menu.Toggle(label, icon, () => e.Value, v => Settings.Set(e, v));
        }

        static int shutting;

        static void PhotonPeople()
        {
            Menu.Title("Shut someone out");
            Menu.Info("Only in your own game, and until you leave this world. Nobody is told.");
            Menu.Watch(() => People.All.Count);
            var them = People.All.Where(p => p.Here && !p.Me).OrderBy(People.Distance).Take(60).ToList();
            var one = them.Find(p => p.Id == shutting);
            if (one != null)
            {
                Menu.Head(one.Name);
                Shutter("No voice", "novoice", one.Id, Guards.NoVoice);
                Shutter("No emojis\nand calls", "noemoji", one.Id, Guards.NoCalls);
                Shutter("No movement", "nomoves", one.Id, Guards.NoMoves);
                int id = one.Id;
                Menu.Line(() =>
                {
                    Wire.Tally t;
                    float l;
                    Guards.Level.TryGetValue(id, out l);
                    return !Wire.Who.TryGetValue(id, out t) ? "Nothing came from them yet"
                        : t.Rate + " events a second, " + Wire.Size(t.Bytes) + " so far, voice at " + Percent(l);
                });
            }

            Menu.Head(them.Count == 0 ? "Nobody else is here" : "Who is here");
            foreach (var p in them)
            {
                var q = p;
                Wire.Tally t;
                Wire.Who.TryGetValue(p.Id, out t);
                bool shut = Guards.Has(p.Id, 7);
                Menu.Row(p.Name, shut ? "Shut out in part" : (t == null ? 0 : t.Rate) + " events a second",
                    Paint.Rank(p.Rank), () =>
                {
                    shutting = q.Id;
                    Menu.Refresh();
                });
            }
        }

        static void Shutter(string label, string icon, int id, int what)
        {
            Menu.Toggle(label, icon, () => Guards.Has(id, what), v => Guards.Shut(id, what, v));
        }

        static void PhotonTools()
        {
            Menu.Title("Photon Tools");
            Menu.Into("Event monitor", "monitor", PhotonMonitor);
            Menu.Into("Counters", "tally", PhotonCounters);
            Menu.Into("Connection", "tower", PhotonLine);
            Menu.Into("Who sends\nwhat", "podium", PhotonTop);
            Menu.Head("To a file");
            Menu.Toggle("Log events", "journal", () => Wire.Writing, Wire.Write);
            Menu.Tile("Open the\nlog folder", "folder", () => OpenFolder(Wire.Folder));
            Menu.Tile("Copy last\nevents", "copy", () => Copy(Wire.Last(100), "events"));
            Menu.Info("With Going out enabled, the log includes full outgoing byte data for events 6 to 9.");
            Menu.Toggle("Log RPCs", "journal", () => Wire.WritingRpc, Wire.WriteRpc);
            Menu.Tile("Open the\\nRPC folder", "folder", () => OpenFolder(Wire.RpcFolder));
            Menu.Info("RPC logs include outgoing paths, names and raw bytes. Keep logs private.");
            Menu.Head("Raw capture");
            Menu.Tile("Capture 60 s\nby a bot", "capture", () => Bots.Send("record", "on", true));
            Menu.Tile("Stop capture", "stop", () => Bots.Send("record", "on", false));
            Menu.Tile("Open the\ncaptures", "folder", () => Bots.Send("openFolder"));
            Menu.Info("Every byte a bot in this world receives, for working out how the game packs things");
        }

        static readonly byte[] kinds = { 1, 6, 7, 9, 12, 33, 42, 43, 60, 177, 202, 209, 210, 253, 254, 255 };

        static void PhotonMonitor()
        {
            Menu.Title("Event monitor");
            Menu.Toggle("Watch", "binoculars", () => Wire.Live, v => Wire.Live = v);
            Menu.Toggle("First bytes", "binary", () => Wire.Detail, v => Wire.Detail = v);
            Menu.Tile("Copy", "copy", () => Copy(Wire.Last(200), "events"));
            Menu.Tile("Clear", "broom", Wire.Clear);
            var t = Menu.Lines(16);
            Menu.Live(t, () => Wire.Last(16) == "" ? (Wire.Live ? "Waiting for events" : "Press Watch to start")
                : Wire.Last(16));
            Menu.Head("Which ones");
            Menu.Toggle("Coming in", "incoming", () => Wire.ShowIn, v => Wire.ShowIn = v);
            Menu.Toggle("Going out", "outgoing", () => Wire.ShowOut, v => Wire.ShowOut = v);
            foreach (var c in kinds)
            {
                byte k = c;
                Menu.Toggle(Wire.Name(k) + "\n" + k, "funnel", () => !Wire.Hidden.Contains(k), v =>
                {
                    if (v)
                        Wire.Hidden.Remove(k);
                    else
                        Wire.Hidden.Add(k);
                });
            }
        }

        static void PhotonCounters()
        {
            Menu.Title("Counters");
            Menu.Tile("Start over", "stopwatch", () =>
            {
                Wire.Reset();
                Menu.Refresh();
            });
            Menu.Head("Everything");
            Menu.Line(() => "In:   " + Wire.In.Events + " events, " + Wire.In.Rate + " a second");
            Menu.Line(() => "Out:   " + Wire.Out.Events + " events, " + Wire.Out.Rate + " a second");
            Menu.Head("By kind");
            Menu.Watch(() => Wire.Codes.Count);
            foreach (var c in Wire.Codes.OrderByDescending(x => x.Value.Events).Take(24).ToList())
            {
                int k = c.Key;
                var t = c.Value;
                Menu.Line(() => (k >= 1000 ? "Out" : "In") + "   " + Wire.Name((byte)(k % 1000)) + " (" + k % 1000 + "):   "
                    + t.Events + ", " + t.Rate + " a second" + (t.Bytes > 0 ? ", " + Wire.Size(t.Bytes) : ""));
            }

            Menu.Info("Sizes are only known for voice, movement, calls and synced data");
        }

        static void PhotonTop()
        {
            Menu.Title("Who sends what");
            Menu.Watch(() => People.All.Count);
            Menu.Info("Press someone to shut out their voice, calls or movement");
            foreach (var p in People.All.Where(x => x.Here).OrderByDescending(x =>
            {
                Wire.Tally t;
                return Wire.Who.TryGetValue(x.Id, out t) ? t.Events : 0;
            }).Take(40).ToList())
            {
                Wire.Tally t;
                Wire.Who.TryGetValue(p.Id, out t);
                var q = p;
                Menu.Row(
                    "#" + p.Id + "  " + p.Name,
                    t == null ? "Nothing yet" : t.Rate + " a second, " + t.Events + " in all, " + Wire.Size(t.Bytes),
                    Paint.Rank(p.Rank), () =>
                {
                    if (q.Me)
                        return;
                    shutting = q.Id;
                    Menu.Go(PhotonPeople);
                });
            }
        }

        static void PhotonLine()
        {
            Menu.Title("Connection");
            Func<Func<ExitGames.Client.Photon.PhotonPeer, string>, Func<string>> say = f =>
                () => Rpc.Line == null ? "Not connected yet" : f(Rpc.Line);
            Menu.Line(say(p => "Server:   " + p.ServerAddress + "   " + p.PeerState));
            Menu.Line(say(p => "There and back:   " + p.RoundTripTime + " ms, give or take " + p.RoundTripTimeVariance));
            Menu.Line(say(p => "Waiting to go out:   " + p.QueuedOutgoingCommands));
            Menu.Line(say(p => "Came in:   " + Wire.Size(p.BytesIn) + "      went out:   " + Wire.Size(p.BytesOut)));
            Menu.Line(say(p => "The server's clock:   " + p.ServerTimeInMilliSeconds));
            Menu.Line(() => "You are number " + (People.Me == null ? "?" : People.Me.Id.ToString()) + " here, master: "
                + (People.All.Where(x => x.Master).Select(x => x.Name).FirstOrDefault() ?? "unknown"));
            Menu.Line(() => "Verified with the server:   " + Verified());
            Menu.Line(() => "MONO's hook on what you send:   " + (Wire.Hooked ? "in place" : "missing, see the log"));
            Menu.Tile("Copy\ninstance ID", "barcode", () => Copy(People.Room(), "instance ID"));
            Menu.Tile("Rejoin", "rejoin", () =>
            {
                var r = People.Room();
                if (r == "")
                    Toast.Say("You're not in an instance");
                else
                    VRC.SDKBase.Networking.GoToRoom(r);
            });
        }

        static string Verified()
        {
            switch (Verification.State)
            {
                case Verification.Status.Verified:
                    return "yes";
                case Verification.Status.Working:
                    return "in progress";
                case Verification.Status.Failed:
                    return "no, see the log";
                default:
                    return "this server didn't ask";
            }
        }

        static void PhotonFun()
        {
            Menu.Title("Photon Fun");
            Menu.Line(() => Voice.Says);
            Menu.Into("Music through\nmy voice", "singmic", SelfMusic);
            Menu.Into("Sounds through\nmy voice", "soundwave", SelfSound);
            Menu.Into("My body", "selfbody", SelfBody);
            Menu.Into("Recordings", "cassette", BotTapes);
            Menu.Head("Quick");
            Menu.Pick("IK randomizer", "act_glitch", Puppet.Act == "glitch", () => Dress("glitch"));
            Menu.Pick("Wiggle", "act_wiggle", Puppet.Act == "wiggle", () => Dress("wiggle"));
            Menu.Pick("Spin", "act_spin", Puppet.Turn, () =>
            {
                Puppet.Turn = !Puppet.Turn;
                Menu.Refresh();
            });
            Menu.Tile("Stop all\nof it", "halt", () =>
            {
                Puppet.Stop();
                Voice.Stop();
                Tapes.Stop();
                Menu.Refresh();
            });
            Menu.Info("The others see and hear this, not you. Your own view stays as it is.");
        }

        static void Dress(string act)
        {
            if (!Wire.Hooked)
                Toast.Say("This needs the Photon hook, which isn't there. The log says why");
            else
                Puppet.Do(Puppet.Act == act ? "" : act);
            Menu.Refresh();
        }

        static void SelfBody()
        {
            Menu.Title("My body");
            Menu.Info("What the others see you do. You don't move in your own view.");
            Menu.Pick("Freeze", "freeze", Puppet.Freeze, () =>
            {
                Puppet.Freeze = !Puppet.Freeze;
                Menu.Refresh();
            });
            Menu.Pick("Keep turning", "act_spin", Puppet.Turn, () =>
            {
                Puppet.Turn = !Puppet.Turn;
                Menu.Refresh();
            });
            Menu.Tile("Be myself", "myself", () =>
            {
                Puppet.Stop();
                Menu.Refresh();
            });
            Menu.Into("Recordings", "cassette", BotTapes);
            Menu.Slide("Speed", .25f, 4, () => Puppet.Speed, v => v.ToString("0.0") + "x", v => Puppet.Speed = Tenth(v));
            Menu.Slide("How much of it", 0, 1, () => Puppet.Strength, Percent, v => Puppet.Strength = v);
            Menu.Slide("Float above the ground", -1, 3, () => Puppet.Lift,
                v => Mathf.Abs(v) < .05f ? "Off" : v.ToString("0.0") + " m", v => Puppet.Lift = Mathf.Abs(v) < .05f ? 0 : Tenth(v));
            Menu.Head("Moves");
            foreach (var a in acts)
            {
                var id = a[0];
                Menu.Pick(a[1], "act_" + id, Puppet.Act == id, () => Dress(id));
            }
        }

        static void SelfMusic()
        {
            Menu.Title("Music through my voice");
            Menu.Line(() => Voice.Says);
            Menu.Watch(() => Voice.Busy ? 1 : 0);
            Menu.Tile("Previous", "skipback", () => Voice.Skip(-1));
            Menu.Tile("Pause / go on", "playpause", () => Voice.Paused = !Voice.Paused);
            Menu.Tile("Next", "skip", () => Voice.Skip(1));
            Menu.Tile("Stop", "stop", Voice.Stop);
            Menu.Tile("10 s back", "back10", () => Voice.Forward(-10));
            Menu.Tile("10 s on", "on10", () => Voice.Forward(10));
            Menu.Toggle("One song over\nand over", "repeatone", () => Voice.Repeat, v => Voice.Repeat = v);
            Menu.Toggle("I hear it too", "headphones", () => Voice.Hear, v =>
            {
                Voice.Hear = v;
                if (!v)
                    Voice.Silence();
            });
            Menu.Info("Your microphone is off for the others while something plays");
            SongList(Voice.Play);
            Menu.Head("Mix");
            MixSlides(Voice.Mix, () => { });
        }

        static void SelfSound()
        {
            Menu.Title("Sounds through my voice");
            Menu.Line(() => Voice.Says);
            Menu.Watch(() => Voice.Looping ? 1 : 0);
            Menu.Pick("USpeak loop", "soundloop", Voice.Looping, () =>
            {
                if (Voice.Looping)
                    Voice.Stop();
                else
                    Voice.Say(true);
                Menu.Refresh();
            });
            Menu.Tile("Play once", "play", () => Voice.Say(false));
            SoundSlides(() => Voice.Sound, s =>
            {
                Voice.Sound = s;
                Voice.SetSound();
            });
        }

        static int recording;

        static void BotTapes()
        {
            Menu.Title("Recordings");
            Menu.Line(() => Tapes.Says);
            Menu.Watch(() => Tapes.Version * 8 + (Tapes.Making ? 1 : 0) + (Tapes.Mine ? 2 : 0) + (Bots.Playback != null ? 4 : 0));
            var who = People.All.Find(p => p.Here && p.Id == recording) ?? People.Me;
            if (Tapes.Making)
                Menu.Tile("Stop and\nsave", "save", Tapes.Finish);
            else
                Menu.Tile("Record", "record", () => Tapes.Start(who));
            Menu.Toggle("With voice", "mic", () => Tapes.WithVoice, v => Tapes.WithVoice = v);
            Menu.Into(who == null || who.Me ? "Whom:\nme" : "Whom:\n" + Text.OneLine(who.Name, 14), "target", BotTapeWho);
            Menu.Tile("Stop playing", "stop", () =>
            {
                Tapes.Stop();
                Menu.Refresh();
            });
            var l = Tapes.Files();
            if (l.Length > 0 && !l.Contains(Tapes.Picked))
                Tapes.Picked = l[0];
            if (l.Length > 0)
            {
                Menu.Head("Play: " + Text.OneLine(Path.GetFileNameWithoutExtension(Tapes.Picked), 40));
                Menu.Tile("By the bots", "bot", () => Tapes.ByBots(Tapes.Picked));
                Menu.Tile("By me", "byme", () => Tapes.ByMe(Tapes.Picked));
                Menu.Toggle("Over and over", "loop", () => Tapes.Way.Loop, v => Tapes.Way.Loop = v);
                Menu.Toggle("In formation", "formation", () => Tapes.Way.Formation, v => Tapes.Way.Formation = v);
                Menu.Toggle("Bots speak", "botspeak", () => Tapes.Way.Voice, v => Tapes.Way.Voice = v);
                Menu.Tile("Open folder", "folder", () => OpenFolder(Tapes.Folder));
                Menu.Sure("Delete it", "trash", () => Tapes.Delete(Tapes.Picked));
                Menu.Slide("Speed", .25f, 4, () => (float)Tapes.Way.Speed, v => v.ToString("0.00") + "x",
                    v => Tapes.Way.Speed = Mathf.Round(v * 20) / 20);
                Menu.Slide("From one bot to the next", 0, 3, () => (float)Tapes.Way.Gap, Seconds,
                    v => Tapes.Way.Gap = Tenth(v));
                Menu.Info("In formation they keep their spots around you, otherwise they walk where it was recorded.");
                Menu.Info("Voice only sounds at normal speed.");
            }

            Menu.Head(l.Length == 0 ? "Nothing recorded yet" : "All of them");
            foreach (var f in l.Take(60))
            {
                var file = f;
                Menu.Row(Text.OneLine(Path.GetFileNameWithoutExtension(f), 26),
                    (f == Tapes.Picked ? "Picked, " : "") + Wire.Size(new FileInfo(f).Length),
                    f == Tapes.Picked ? Spec.Accent : Spec.Bright, () =>
                {
                    Tapes.Picked = file;
                    Menu.Refresh();
                });
            }
        }

        static void BotTapeWho()
        {
            Menu.Title("Record whom");
            Menu.Watch(() => People.All.Count);
            foreach (var p in People.All.Where(x => x.Here).OrderBy(x => !x.Me).ThenBy(People.Distance).Take(60).ToList())
            {
                var id = p.Id;
                Menu.Row(p.Name, p.Me ? "You" : "", Paint.Rank(p.Rank), () =>
                {
                    recording = id;
                    Menu.Back();
                });
            }
        }
    }
}
