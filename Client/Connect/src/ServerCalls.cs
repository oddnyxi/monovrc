// SPDX-License-Identifier: GPL-3.0-only
using System;
using ExitGames.Client.Photon;
using HarmonyLib;
using MelonLoader;
using MonoVRC;
using UnityEngine;
using VRC.SDKBase;

namespace MonoConnect
{
    static class ServerCalls
    {
        const byte Code = 177;
        const int MaxTries = 6;
        const float RetrySeconds = 4;

        static bool answered;
        static int tries;
        static float next;

        internal static void Install(HarmonyLib.Harmony patcher)
        {
            var target = typeof(GameEvents).GetMethod("OnEvent", new[] { typeof(EventData) });
            if (target == null)
                throw new MissingMethodException("The game's event handler wasn't found");
            patcher.Patch(target, new HarmonyMethod(typeof(ServerCalls).GetMethod(nameof(Received), AccessTools.all)));
            PhotonLine.Opened += () =>
            {
                answered = false;
                tries = 0;
                next = 0;
            };
        }

        internal static bool Send(string name, string data)
        {
            return InRoom && PhotonLine.Send(Code, "{\"n\":" + Json.Quote(name) + ",\"d\":" + data + "}");
        }

        static bool InRoom
        {
            get
            {
                try
                {
                    return Networking.LocalPlayer != null;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        internal static void Tick()
        {
            if (answered || tries >= MaxTries || Time.unscaledTime < next || !InRoom)
                return;
            next = Time.unscaledTime + RetrySeconds;
            if (Send("hello", Json.Object("v", "connect " + Connector.Version)))
                tries++;
        }

        static bool Received(EventData __0)
        {
            try
            {
                if (__0 == null || __0.Code != Code)
                    return true;
                var call = Json.Read(__0.CustomData?.ToString());
                if (Json.Num(call, "from") != 0)
                    return false;
                answered = true;
                var data = Json.At(call, "d");
                switch (Json.Get(call, "n"))
                {
                    case "nb.auth":
                        Verification.Challenged(data);
                        break;
                    case "nb.auth.ok":
                        Verification.Confirmed(data);
                        break;
                    case "nb.notice":
                    case "nb.reply":
                        MelonLogger.Msg("Server: " + Text.OneLine(Json.Get(data, "text"), 200));
                        break;
                }

                return false;
            }
            catch (Exception e)
            {
                MelonLogger.Error("A call from the server failed: " + e.GetType().Name);
                return false;
            }
        }
    }
}
