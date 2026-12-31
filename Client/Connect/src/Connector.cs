// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using MelonLoader;
using MonoVRC;

[assembly: MelonInfo(typeof(MonoConnect.Connector), "MONO Connect", MonoConnect.Connector.Version, "Owner")]
[assembly: MelonGame("VRChat", "VRChat")]

namespace MonoConnect
{
    public sealed class Connector : MelonMod
    {
        public const string Version = "1.0.0";
        const string FullMod = "MonoVRC.dll";

        static readonly HarmonyLib.Harmony patcher = new HarmonyLib.Harmony("nebula.connect");
        static bool running;

        public override void OnApplicationStart()
        {
            if (File.Exists(Path.Combine(MelonUtils.BaseDirectory, "Mods", FullMod)))
            {
                MelonLogger.Msg(FullMod + " is installed and does the same, so this mod stays off.");
                return;
            }

            Redirect.PhotonConnecting += PhotonLine.Connecting;
            if (!Redirect.Install())
                return;
            running = Redirect.Try("Verification", () =>
            {
                Accounts.Load();
                ServerCalls.Install(patcher);
                Verification.Send = ServerCalls.Send;
                Verification.Start();
            });
        }

        public override void OnUpdate()
        {
            if (!running)
                return;
            try
            {
                Web.Tick();
                Accounts.Tick();
                ServerCalls.Tick();
                Verification.Tick();
            }
            catch (Exception e)
            {
                running = false;
                MelonLogger.Error("Verification stopped until the next start: " + e);
            }
        }
    }
}
