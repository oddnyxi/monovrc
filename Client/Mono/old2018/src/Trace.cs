// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExitGames.Client.Photon;
using MelonLoader;

namespace Mono2018
{
    static class Trace
    {
        internal static readonly bool On = Environment.GetCommandLineArgs().Contains("--mono-trace");
        static readonly SortedDictionary<string, int> sent = new SortedDictionary<string, int>(), got = new SortedDictionary<string, int>();
        static int next = Environment.TickCount + 10000;

        internal static void Install(Action<MethodBase, Type, string> before)
        {
            foreach (var m in typeof(PhotonPeer).GetMethods().Where(x => x.Name == "OpCustom" && x.DeclaringType == typeof(PhotonPeer)))
            {
                var p = m.GetParameters();
                if (p[0].ParameterType == typeof(OperationRequest))
                    before(m, typeof(Trace), "Request");
                else if (p.Length == 5)
                    before(m, typeof(Trace), "Sent");
            }

            before(Room.Receiver(), typeof(Trace), "Got");

            before(Type.GetType("PhotonHandler, Assembly-CSharp", true).GetMethod("Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), typeof(Trace), "Look");

            var loading = Type.GetType("VRCUiPageLoading, Assembly-CSharp", true);
            pressed = loading.GetField("HasGoButtonBeenPressed");
            before(loading.GetMethod("Update", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), typeof(Trace), "Press");
        }

        static void Avatar(EventData e)
        {
            object all, avatar;
            if (e.Code != 255 || !e.Parameters.TryGetValue(249, out all) || !(all is Hashtable) || !((Hashtable)all).TryGetValue("avatarDict", out avatar))
                return;
            System.IO.File.WriteAllText(System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "trace-avatar.json"), Json(avatar));
        }

        static string Json(object x)
        {
            if (x == null)
                return "null";
            if (x is bool)
                return (bool)x ? "true" : "false";
            if (x is string)
                return "\"" + ((string)x).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") + "\"";
            if (x is System.Collections.IDictionary)
            {
                var d = (System.Collections.IDictionary)x;
                return "{" + string.Join(",", d.Keys.Cast<object>().Select(k => Json(k.ToString()) + ":" + Json(d[k])).ToArray()) + "}";
            }
            if (x is System.Collections.IEnumerable)
                return "[" + string.Join(",", ((System.Collections.IEnumerable)x).Cast<object>().Select(y => Json(y)).ToArray()) + "]";
            return Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture);
        }

        static int look = Environment.TickCount, say, said = -1;
        static List<byte[]> tone;

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static object Call(object o, string method, params object[] with)
        {
            var m = o.GetType().GetMethod(method, Any, null, with.Select(x => x.GetType()).ToArray(), null);
            if (m == null)
                throw new MissingMethodException(o.GetType().Name, method);
            return m.Invoke(o, with);
        }

        static void Look()
        {
            int now = Environment.TickCount;
            if (said >= 0 && tone != null && said + 1 < tone.Count && now - say >= 40)
                Speak(now);
            if (now - look < 3000)
                return;
            look = now;
            try
            {
                var player = Type.GetType("VRCPlayer, Assembly-CSharp", true);
                var speaker = Type.GetType("USpeaker, Assembly-CSharp", true);
                var all = UnityEngine.Object.FindObjectsOfType(player).Cast<UnityEngine.Component>().ToList();
                foreach (var p in all)
                {
                    var api = Call(p, "get_ApiAvatar");
                    var u = p.GetComponentInChildren(speaker);
                    MelonLogger.Msg("[Seen] " + p.name + " \"" + Call(p, "get_PlayerName") + "\" at " + p.transform.position
                        + ", avatar " + (api == null ? "none" : Call(api, "get_name")) + ", "
                        + p.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>().Length + " body parts, size "
                        + string.Join(" ", p.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>().Select(r => r.name + r.bounds.size + " middle " + r.bounds.center + (r.isVisible ? "" : " unseen")).ToArray())
                        + (u == null ? ", no voice" : ", voice playing " + Call(u, "IsVoicePlaying") + ", heard " + Call(u, "get_TotalTimeHearingSpeech") + " s"));
                }

                if (all.Count == 2 && said < 0 && ++waited == 4)
                {
                    said = 0;
                    var file = System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "trace-tone.bin");
                    if (!System.IO.File.Exists(file))
                        return;
                    var b = System.IO.File.ReadAllBytes(file);
                    tone = new List<byte[]>();
                    for (int o = 0; o < b.Length; o += 2 + BitConverter.ToUInt16(b, o))
                        tone.Add(b.Skip(o + 2).Take(BitConverter.ToUInt16(b, o)).ToArray());
                    MelonLogger.Msg("[Seen] speaking for 2 s");
                }
            }
            catch (Exception e)
            {
                MelonLogger.Error("looking: " + e);
            }
        }

        static int waited;

        static void Speak(int now)
        {
            say = now;
            var sender = Type.GetType("USpeakPhotonSender3D, Assembly-CSharp", true);
            var me = Type.GetType("VRCPlayer, Assembly-CSharp", true).GetField("Instance", Any).GetValue(null) as UnityEngine.Component;
            if (me == null)
                return;
            var peer = Type.GetType("PhotonHandler, Assembly-CSharp", true).Assembly.GetTypes().SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                .Where(f => typeof(PhotonPeer).IsAssignableFrom(f.FieldType) && !f.DeclaringType.IsSubclassOf(typeof(PhotonPeer))).Select(f => f.GetValue(null) as PhotonPeer).First(x => x != null);
            var packet = new List<byte>(BitConverter.GetBytes(peer.ServerTimeInMilliSeconds));
            for (int k = 0; k < 2; k++, said++)
            {
                packet.AddRange(BitConverter.GetBytes((ushort)said));
                packet.AddRange(BitConverter.GetBytes(tone[said].Length));
                packet.AddRange(tone[said]);
            }

            Call(me.GetComponentInChildren(sender), "USpeakOnSerializeAudio", packet.ToArray(), packet.Count);
        }

        static FieldInfo pressed;

        static void Press()
        {
            pressed.SetValue(null, true);
        }

        static void Request(OperationRequest __0)
        {
            Sent(__0.OperationCode, __0.Parameters);
        }

        static void Sent(byte __0, Dictionary<byte, object> __1)
        {
            object code;
            Count(sent, __0 == 253 && __1 != null && __1.TryGetValue(244, out code) ? "event " + code : "op " + __0);
        }

        static void Got(EventData __0)
        {
            object who;
            Avatar(__0);
            __0.Parameters.TryGetValue(254, out who);
            Count(got, "event " + __0.Code + " from " + (who == null || who.Equals(0) ? "server" : "player " + who));
        }

        static void Count(SortedDictionary<string, int> where, string what)
        {
            lock (sent)
            {
                int n;
                where.TryGetValue(what, out n);
                where[what] = n + 1;
                if (Environment.TickCount - next < 0)
                    return;
                next = Environment.TickCount + 10000;
                MelonLogger.Msg("[Room] sent: " + Text(sent));
                MelonLogger.Msg("[Room] got: " + Text(got));
                sent.Clear();
                got.Clear();
            }
        }

        static string Text(SortedDictionary<string, int> d)
        {
            return string.Join(", ", d.Select(x => x.Value + "x " + x.Key).ToArray());
        }
    }
}
