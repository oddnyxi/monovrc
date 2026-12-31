// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExitGames.Client.Photon;
using MelonLoader;

namespace Mono2018
{
    static class Room
    {
        const byte Sender = 254, Target = 253, Content = 245;
        const byte Message = 2, Nearby = 8, Moderation = 33, Limits = 34, Second = 35, Properties = 253;

        internal static MethodInfo Receiver()
        {
            var all = Type.GetType("PhotonHandler, Assembly-CSharp", true).Assembly.GetTypes().Where(
                t => t.IsClass && !t.IsAbstract && typeof(IPhotonPeerListener).IsAssignableFrom(t) && typeof(PhotonPeer).IsAssignableFrom(t)).ToList();
            var last = all.Where(t => !all.Any(x => x != t && t.IsAssignableFrom(x))).ToList();
            if (last.Count != 1)
                throw new MissingMethodException("the receiver: " + last.Count + " found");
            return last[0].GetMethod("OnEvent", new[] { typeof(EventData) });
        }

        internal static void Install(Action<MethodBase, Type, string> before)
        {
            before(Receiver(), typeof(Room), "Received");
        }

        static bool Received(EventData __0)
        {
            object who, about;
            if (__0.Parameters == null || __0.Parameters.TryGetValue(Sender, out who) && !0.Equals(who))
                return true;
            switch (__0.Code)
            {
                case Properties:
                    if (__0.Parameters.TryGetValue(Target, out about) && about is int && (int)about > 0)
                        __0.Parameters[Sender] = about;
                    return true;
                case Message:
                    object text;
                    __0.Parameters.TryGetValue(Content, out text);
                    MelonLogger.Warning("[Server] " + text);
                    return false;
                case Nearby:
                case Moderation:
                case Limits:
                case Second:
                    return false;
                default:
                    return true;
            }
        }

        internal static void Profiles(Action<MethodBase, Type, string> before)
        {
            before(typeof(VRC.Core.ApiModel).GetMethod("SetApiFieldsFromJson", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(Dictionary<string, object>), typeof(string).MakeByRefType() }, null), typeof(Room), "Complete");
        }

        static void Complete(object __instance, ref Dictionary<string, object> __0)
        {
            object name, had;
            if (!(__instance is VRC.Core.APIUser) || __0 == null || !__0.TryGetValue("displayName", out name) || !(name is string)
                || __0.TryGetValue("username", out had) && had != null)
                return;
            __0 = new Dictionary<string, object>(__0);
            __0["username"] = name;
        }

        internal static void Voice(Action<MethodBase, Type, string> before)
        {
            var steam = Type.GetType("SteamNetworkingAPI, Assembly-CSharp", true);
            var all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            before(steam.GetMethod("SendP2PPacket", all), typeof(Room), "NotSent");
            before(steam.GetMethod("Start", all), typeof(Room), "Not");
        }

        static bool NotSent(ref bool __result)
        {
            __result = false;
            return false;
        }

        static bool Not()
        {
            return false;
        }
    }
}
