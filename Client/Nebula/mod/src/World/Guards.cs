// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace NebulaLoader
{
    static class Guards
    {
        static readonly Meter perKind = new Meter();
        static readonly Meter perPerson = new Meter();
        static readonly Meter perWorldEvent = new Meter();
        internal static int Dropped, Slimmed;

        internal static void Install(HarmonyLib.Harmony h)
        {
            Endpoint.Try(
                "Event limit",
                () => h.Patch(
                    typeof(GameEvents).GetMethod("OnEvent", new[] { typeof(EventData) }),
                    new HarmonyMethod(typeof(Guards).GetMethod(nameof(Incoming), AccessTools.all))));
            Endpoint.Try(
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
                if (!Settings.GuardEvents.Value)
                    return true;
                byte code = __0.Code;
                if (code == 253 || code == 254 || code == 255)
                    return true;
                if (perKind.Ok((long)from << 8 | code, Limit(code), now) && perPerson.Ok(from, 900, now))
                    return true;
                Drop(from, "event " + code);
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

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
                Drop(id, "a world event");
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
            Toast.Say(
                "Too much at once from " + (p == null ? "player " + from : p.Name) + " (" + what
                + "), so the rest is ignored");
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
        }

        internal static void Tick()
        {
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
            Toast.Say(p.Name + "'s avatar is very heavy, so parts of it are hidden");
        }
    }
}
