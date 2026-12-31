// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace MonoVRC
{
    static class Guards
    {
        static readonly Meter perKind = new Meter();
        static readonly Meter perPerson = new Meter();
        static readonly Meter perWorldEvent = new Meter();
        internal static int Dropped, Slimmed;

        internal static void Install(HarmonyLib.Harmony h)
        {
            Redirect.Try(
                "Event limit",
                () => h.Patch(
                    typeof(GameEvents).GetMethod("OnEvent", new[] { typeof(EventData) }),
                    new HarmonyMethod(typeof(Guards).GetMethod(nameof(Incoming), AccessTools.all))));
            Redirect.Try(
                "World event limit",
                () => h.Patch(
                    typeof(UdonNet).GetMethod("UdonSyncRunProgramAsRPC"),
                    new HarmonyMethod(typeof(Guards).GetMethod(nameof(WorldEvent), AccessTools.all))));
        }

        internal static int Limit(byte code)
        {
            switch (code)
            {
                case 1:
                    return 100;
                case 6:
                    return 80;
                case 43:
                    return 15;
                case 44:
                    return 30;
                case 202:
                    return 60;
                case 209:
                case 210:
                    return 200;
                default:
                    return 400;
            }
        }

        static bool Incoming(EventData __0)
        {
            try
            {
                if (__0 == null)
                    return true;
                Rpc.Seen++;
                if (Rpc.Take(__0))
                    return false;
                int from = __0.Sender;
                if (from <= 0)
                    return true;
                int now = Environment.TickCount & int.MaxValue;
                heard[from] = Time.unscaledTime;
                byte code = __0.Code;
                byte[] b = code == 1 || code == 6 || code == 7 || code == 9 || Wire.Watching || Tapes.Wants(false)
                    ? Wire.Bytes(__0.CustomData)
                    : null;
                Wire.Came(__0, from, b);
                if (code == 253 || code == 254 || code == 255)
                    return true;
                if (Shut(from, code))
                {
                    Hushed++;
                    return false;
                }

                if (Settings.GuardEvents.Value)
                {
                    float k = Settings.Strict.Value;
                    if (!perKind.Ok((long)from << 8 | code, (int)(Limit(code) * k), now)
                        || !perPerson.Ok(from, (int)(900 * k), now))
                    {
                        Drop(from, "too many events (" + Wire.Name(code) + ")");
                        return false;
                    }
                }

                var wrong = Trusted(from) ? null : Look(from, code, b, now);
                if (wrong != null)
                {
                    Drop(from, wrong);
                    return false;
                }

                Tapes.Heard(from, code, b);
                return true;
            }
            catch (Exception)
            {
                return true;
            }
        }

        static readonly Meter perCall = new Meter();
        static readonly Dictionary<int, int[]> sound = new Dictionary<int, int[]>();
        const int MostFrames = 150;
        const int LargestMove = 4096, LargestCall = 32768;
        const float Furthest = 1000000;
        internal static int Checked, Hushed;

        static string Look(int from, byte code, byte[] b, int now)
        {
            switch (code)
            {
                case 1 when Settings.GuardVoice.Value:
                {
                    Checked++;
                    if (b == null)
                        return Wire.VoiceKnown ? "voice that isn't voice" : null;
                    if (b.Length > NebulaLocal.Core.VoicePacket.Largest)
                        return "an oversized voice packet";
                    int frames;
                    var wrong = NebulaLocal.Core.VoicePacket.Wrong(b, from, Rpc.ServerTime, out frames);
                    if (!Wire.VoiceKnown)
                        return null;
                    if (wrong != null)
                        return wrong;
                    int[] s;
                    if (!sound.TryGetValue(from, out s))
                        sound[from] = s = new int[2];
                    if (s[0] != now / 1000)
                    {
                        s[0] = now / 1000;
                        s[1] = 0;
                    }

                    s[1] += frames;
                    return s[1] > MostFrames ? "more voice than fits in the time" : null;
                }

                case 7 when Settings.GuardMoves.Value && b != null:
                {
                    Checked++;
                    if (b.Length > LargestMove)
                        return "an oversized movement packet";
                    int part;
                    if (!Wire.MoveKnown || b.Length < 60
                        || !NebulaLocal.Core.PoseReader.ViewId(b, from, out part) || part != 1)
                        return null;
                    for (int i = 0; i < 3; i++)
                    {
                        float f = BitConverter.ToSingle(b, 21 + 4 * i);
                        if (float.IsNaN(f) || float.IsInfinity(f) || Math.Abs(f) > Furthest)
                            return "a movement packet from nowhere";
                    }

                    return null;
                }

                case 6 when Settings.GuardCalls.Value && b != null:
                {
                    Checked++;
                    if (b.Length > LargestCall)
                        return "an oversized call";
                    var c = NebulaLocal.Core.Rpc.Read(b);
                    if (c == null)
                        return null;
                    bool emoji = c.Name.Contains("Emoji") || c.Name.Contains("Emote");
                    if (emoji && !perCall.Ok((long)from << 1, 6, now))
                        return "an emoji flood";
                    if (c.Name == "ConfigurePortal" && !perCall.Ok((long)from << 1 | 1, 3, now))
                        return "a portal flood";
                    return null;
                }

                default:
                    return null;
            }
        }

        static bool Trusted(int from)
        {
            if (!Settings.GuardMyBots.Value)
                return false;
            var p = People.All.Find(x => x.Id == from);
            if (p == null || p.UserId == null)
                return false;
            lock (Bots.Mine)
                return Bots.Mine.Contains(p.UserId);
        }

        internal const int NoVoice = 1, NoCalls = 2, NoMoves = 4;
        static readonly Dictionary<int, int> shut = new Dictionary<int, int>();

        internal static bool Has(int id, int what)
        {
            int v;
            return shut.TryGetValue(id, out v) && (v & what) != 0;
        }

        internal static void Shut(int id, int what, bool on)
        {
            int v;
            shut.TryGetValue(id, out v);
            shut[id] = on ? v | what : v & ~what;
        }

        static bool Shut(int from, byte code)
        {
            float until;
            if (code == 1 && quiet.TryGetValue(from, out until) && Time.unscaledTime < until)
                return true;
            return shut.Count > 0 && Has(from, code == 1 ? NoVoice : code == 6 ? NoCalls
                : code == 7 || code == 12 || code == 13 ? NoMoves : 0);
        }

        const float ListenEvery = .1f, LoudFor = 1.2f, FirstQuiet = 10, LongestQuiet = 160;
        static readonly Dictionary<int, float> quiet = new Dictionary<int, float>();
        static readonly Dictionary<int, float> loud = new Dictionary<int, float>();
        static readonly Dictionary<int, int> times = new Dictionary<int, int>();
        internal static readonly Dictionary<int, float> Level = new Dictionary<int, float>();
        static UnhollowerBaseLib.Il2CppStructArray<float> wave;
        static readonly float[] heardNow = new float[256];
        static float listen;

        static void Listen()
        {
            if (!Settings.GuardLoud.Value || Time.unscaledTime < listen)
                return;
            listen = Time.unscaledTime + ListenEvery;
            if (wave == null)
                wave = new UnhollowerBaseLib.Il2CppStructArray<float>(heardNow.Length);
            foreach (var p in People.All)
            {
                if (p.Me || !p.Here || Trusted(p.Id))
                    continue;
                var u = p.Game._USpeaker;
                var a = u == null ? null : u.field_Private_AudioSource_0;
                float rms = 0;
                if (a != null && a.isPlaying)
                {
                    a.GetOutputData(wave, 0);
                    System.Runtime.InteropServices.Marshal.Copy(
                        wave.Pointer + 4 * IntPtr.Size, heardNow, 0, heardNow.Length);
                    double sum = 0;
                    foreach (var v in heardNow)
                        sum += v * v;
                    rms = (float)Math.Sqrt(sum / heardNow.Length);
                }

                Level[p.Id] = rms;
                float l;
                loud.TryGetValue(p.Id, out l);
                l = rms > Settings.LoudAt.Value ? l + ListenEvery : Math.Max(0, l - ListenEvery / 2);
                loud[p.Id] = l;
                if (l < LoudFor)
                    continue;
                loud[p.Id] = 0;
                int n;
                times.TryGetValue(p.Id, out n);
                times[p.Id] = n + 1;
                float rest = Math.Min(LongestQuiet, FirstQuiet * (1 << Math.Min(n, 4)));
                quiet[p.Id] = Time.unscaledTime + rest;
                last.Remove(p.Id);
                Drop(p.Id, "a voice that is far too loud, quiet for " + rest + " s");
            }
        }

        internal static readonly List<string> Cut = new List<string>();

        static bool WorldEvent(string __0, GamePlayer __1)
        {
            try
            {
                if (!Settings.GuardUdon.Value || __1 == null)
                    return true;
                var api = __1.prop_VRCPlayerApi_0;
                if (api == null || api.isLocal)
                    return true;
                int id = api.playerId;
                if (
                    perWorldEvent.Ok(
                        (long)id << 32 | (uint)(__0 ?? "").GetHashCode(), 40, Environment.TickCount & int.MaxValue))
                    return true;
                Drop(id, "too many world events");
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        static readonly Dictionary<int, float> heard = new Dictionary<int, float>();

        internal static float Quiet(int id)
        {
            float t;
            return heard.TryGetValue(id, out t) ? Time.unscaledTime - t : -1;
        }

        static readonly Dictionary<int, int> last = new Dictionary<int, int>();

        static void Drop(int from, string what)
        {
            Dropped++;
            int now = Environment.TickCount, t;
            if (last.TryGetValue(from, out t) && unchecked(now - t) < 30000)
                return;
            last[from] = now;
            var p = People.All.Find(x => x.Id == from);
            var name = p == null ? "Player " + from : p.Name;
            Cut.Add(DateTime.Now.ToString("HH:mm:ss") + "   " + name + ": " + what);
            if (Cut.Count > 40)
                Cut.RemoveAt(0);
            Toast.Say("Ignored from " + name + ": " + what, "Protection");
        }

        sealed class Looked
        {
            internal int Avatar;
            internal float Due;
            internal List<Action> Back = new List<Action>();
            internal string What;
        }

        static readonly Dictionary<int, Looked> looked = new Dictionary<int, Looked>();
        static readonly HashSet<string> allowed = new HashSet<string>();
        static float next;
        const int MaxTriangles = 1500000;
        const int MaxMaterials = 250;
        const int MaxParticles = 60000;
        const int MaxLights = 12;
        const int MaxSounds = 30;
        const int MaxCloth = 60000;

        internal static bool Allowed(string id)
        {
            return id != null && allowed.Contains(id);
        }

        internal static void Allow(Person p, bool on)
        {
            if (p.UserId == null)
                return;
            if (on)
                allowed.Add(p.UserId);
            else
                allowed.Remove(p.UserId);
            Forget(p.Id);
        }

        static void Forget(int id)
        {
            Looked l;
            if (!looked.TryGetValue(id, out l))
                return;
            foreach (var a in l.Back)
                try
                {
                    a();
                }
                catch (Exception)
                {
                }

            looked.Remove(id);
        }

        internal static string Note(Person p)
        {
            Looked l;
            return looked.TryGetValue(p.Id, out l) ? l.What : null;
        }

        internal static void Off()
        {
            foreach (var id in new List<int>(looked.Keys))
                Forget(id);
        }

        internal static void NewWorld()
        {
            looked.Clear();
            last.Clear();
            heard.Clear();
            shut.Clear();
            quiet.Clear();
            loud.Clear();
            times.Clear();
            Level.Clear();
            sound.Clear();
        }

        internal static void Tick()
        {
            Listen();
            if (!Settings.GuardAvatars.Value || Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + .25f;
            foreach (var p in People.All)
            {
                if (p.Me || !p.Here || Allowed(p.UserId))
                    continue;
                Transform a;
                try
                {
                    a = p.Game.transform.Find("ForwardDirection/Avatar");
                }
                catch (Exception)
                {
                    continue;
                }

                if (a == null)
                    continue;
                int id = a.gameObject.GetInstanceID();
                Looked l;
                if (!looked.TryGetValue(p.Id, out l) || l.Avatar != id)
                {
                    looked[p.Id] = new Looked { Avatar = id, Due = Time.unscaledTime };
                    continue;
                }

                if (l.Due < 0 || Time.unscaledTime < l.Due)
                    continue;
                l.Due = -1;
                try
                {
                    Slim(p, a, l);
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("Looking at " + p.Name + "'s avatar: " + e.Message);
                }

                return;
            }
        }

        static void Hide(Renderer r, Looked l)
        {
            r.enabled = false;
            l.Back.Add(() =>
            {
                if (r != null)
                    r.enabled = true;
            });
        }

        static void Slim(Person p, Transform a, Looked l)
        {
            long tris = 0;
            int mats = 0, parts = 0, lights = 0, sounds = 0, cloth = 0;
            bool heavy = false;
            foreach (var r in a.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled)
                    continue;
                long t = 0;
                var skin = r.TryCast<SkinnedMeshRenderer>();
                Mesh m = null;
                if (skin != null)
                    m = skin.sharedMesh;
                else
                {
                    var f = r.GetComponent<MeshFilter>();
                    if (f != null)
                        m = f.sharedMesh;
                }

                if (m != null)
                    for (int i = 0; i < m.subMeshCount && i < 64; i++)
                        t += m.GetIndexCount(i) / 3;
                int n = r.sharedMaterials.Length;
                if (tris + t > MaxTriangles || mats + n > MaxMaterials)
                {
                    Hide(r, l);
                    heavy = true;
                }
                else
                {
                    tris += t;
                    mats += n;
                }
            }

            foreach (var s in a.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = s.main;
                int n = main.maxParticles;
                if (parts + n > MaxParticles)
                {
                    var x = s;
                    var g = s.gameObject;
                    bool was = g.activeSelf;
                    int old = n;
                    main.maxParticles = Math.Max(0, MaxParticles - parts);
                    parts = MaxParticles;
                    heavy = true;
                    l.Back.Add(() =>
                    {
                        if (x != null)
                        {
                            var mm = x.main;
                            mm.maxParticles = old;
                        }
                    });
                }
                else
                    parts += n;
            }

            foreach (var x in a.GetComponentsInChildren<Light>(true))
                if (++lights > MaxLights && x.enabled)
                {
                    var y = x;
                    y.enabled = false;
                    heavy = true;
                    l.Back.Add(() =>
                    {
                        if (y != null)
                            y.enabled = true;
                    });
                }

            foreach (var x in a.GetComponentsInChildren<AudioSource>(true))
                if (++sounds > MaxSounds && x.enabled)
                {
                    var y = x;
                    y.enabled = false;
                    heavy = true;
                    l.Back.Add(() =>
                    {
                        if (y != null)
                            y.enabled = true;
                    });
                }

            foreach (var x in a.GetComponentsInChildren<Cloth>(true))
            {
                cloth += x.vertices.Length;
                if (cloth > MaxCloth && x.enabled)
                {
                    var y = x;
                    y.enabled = false;
                    heavy = true;
                    l.Back.Add(() =>
                    {
                        if (y != null)
                            y.enabled = true;
                    });
                }
            }

            if (!heavy)
                return;
            Slimmed++;
            l.What = "slimmed down";
            Toast.Say(p.Name + "'s avatar is very heavy, so parts of it are hidden", "Protection");
        }
    }
}
