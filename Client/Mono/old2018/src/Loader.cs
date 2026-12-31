// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using MelonLoader;

[assembly: MelonInfo(typeof(Mono2018.Loader), "MONO 2018", Mono2018.Loader.Version, "Owner")]
[assembly: MelonGame]

namespace Mono2018
{
    public sealed class Loader : MelonPlugin
    {
        public const string Version = "0.5.0";

        public override void OnEarlyInitializeMelon()
        {
            if (Server.Install(HarmonyInstance))
                MelonLogger.Msg("The game only talks to " + new System.Uri(Address.Api).Host + ".");
            else
                Stop();
        }

        internal static void Stop()
        {
            MelonLogger.Error("Something is missing, so the game is closed to be safe.");
            Process.GetCurrentProcess().Kill();
        }
    }
}
