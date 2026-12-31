// SPDX-License-Identifier: GPL-3.0-only
using System;
using MelonLoader;
using UnityEngine;
using UnhollowerBaseLib;
using VRC.SDKBase;
using Destination = VRC.SDKBase.RPC.Destination;
using Broadcast = VRC.SDKBase.VRC_EventHandler.VrcBroadcastType;

namespace MonoVRC
{
    public static class LocalPortal
    {
        const string Prefab = "Portals/PortalInternalDynamic";
        const float Lifetime = 30f;
        static GameObject active;
        static string room;
        static int actor;
        static float started, nextSync;

        public static bool Spawn() => DropSelected() == "Requested";

        internal static string DropSelected()
        {
            bool created = false;
            try
            {
                var page = BigMenu.Need("Screens/WorldInfo");
                if (!page.gameObject.activeInHierarchy) return "Open World Info";
                var info = page.GetComponent<WorldInfoPage>();
                if (info == null || info.field_Private_ApiWorld_0 == null) return "Choose a world";
                string world = info.field_Private_ApiWorld_0.id;
                var selected = info.field_Public_ApiWorldInstance_0;
                if (string.IsNullOrEmpty(world) || selected == null) return "Pick instance";
                if (!string.IsNullOrEmpty(selected.worldId) && selected.worldId != world)
                    return "Pick instance";

                string instance = selected.id;
                if (string.IsNullOrEmpty(instance) || !instance.Contains(":"))
                    instance = string.IsNullOrEmpty(selected.instanceId) ? instance : selected.instanceId;
                if (string.IsNullOrWhiteSpace(instance)) return "Pick instance";
                if (instance.Contains(":"))
                {
                    if (!instance.StartsWith(world + ":", StringComparison.Ordinal)) return "Pick instance";
                    instance = instance.Substring(world.Length + 1);
                }
                if (string.IsNullOrWhiteSpace(instance) || instance.Contains(":")) return "Pick instance";

                Tick();
                if (active != null) return "Already open";
                var me = People.Me;
                string here = People.Room();
                if (me == null || !me.Here || me.Id <= 0 || string.IsNullOrEmpty(here)
                    || Rpc.Line == null || !Networking.IsNetworkSettled) return "Join a room";

                var rotation = Quaternion.Euler(0f, me.Game.transform.eulerAngles.y, 0f);
                var position = me.At + rotation * Vector3.forward * 2f;
                active = Networking.Instantiate(Broadcast.Always, Prefab, position, rotation);
                if (active == null) return "Spawn failed";
                created = true;
                room = here;
                actor = me.Id;
                started = Time.unscaledTime;
                var args = new Il2CppReferenceArray<Il2CppSystem.Object>(3);
                args[0] = (Il2CppSystem.String)world;
                args[1] = (Il2CppSystem.String)instance;
                args[2] = new Il2CppSystem.Int32 { m_value = 0 }.BoxIl2CppObject();
                Networking.RPC(Destination.AllBufferOne, active, "ConfigurePortal", args);
                Sync(0f);
                return "Requested";
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Photon portal: " + ex.Message);
                if (created && active != null && room == People.Room() && People.Me?.Id == actor) Close();
                return "Unavailable";
            }
        }

        static void Sync(float seconds)
        {
            var args = new Il2CppReferenceArray<Il2CppSystem.Object>(1);
            args[0] = new Il2CppSystem.Single { m_value = seconds }.BoxIl2CppObject();
            Networking.RPC(Destination.AllBufferOne, active, "SetTimerRPC", args);
            nextSync = seconds + 1f;
        }

        internal static void Tick()
        {
            if (active == null) return;
            if (People.Me?.Id != actor || Rpc.Line == null || People.Room() != room)
            {
                active = null;
                return;
            }
            float elapsed = Time.unscaledTime - started;
            if (elapsed < nextSync && elapsed < Lifetime) return;
            try
            {
                if (!Networking.IsOwner(active)) active = null;
                else if (elapsed >= Lifetime) Close();
                else Sync(elapsed);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Portal sync: " + ex.Message);
                Close();
            }
        }

        static void Close()
        {
            var portal = active;
            active = null;
            try
            {
                if (portal != null && Networking.IsOwner(portal)) Networking.Destroy(portal);
            }
            catch (Exception ex) { MelonLogger.Warning("Portal cleanup: " + ex.Message); }
        }
    }
}
