// SPDX-License-Identifier: GPL-3.0-only
// Based on Odium by Nyxi (Subway), MIT with attribution; written anew for this older game.
using System;
using System.Collections.Generic;
using MelonLoader;

[assembly: MelonInfo(typeof(MonoVRC.Loader), "MONO", MonoVRC.Loader.Version, "Owner")]
[assembly: MelonGame("VRChat", "VRChat")]
namespace MonoVRC
{
    public sealed class Loader : MelonMod
    {
        public const string Version = "7.12.0";
        const int MostFailures = 5;

        const int WorldScene = -1;
        static readonly HarmonyLib.Harmony patcher = new HarmonyLib.Harmony("nebula.loader");
        static readonly Dictionary<string, int> failures = new Dictionary<string, int>();
        static bool on;

        public override void OnApplicationStart()
        {
            Settings.Load();
            Try("Your colors", Dye.Load);
            Try("Console", Console);
            if (!Endpoint.Install())
                return;
            try
            {
                Begin();
                on = true;
            }
            catch (Exception e)
            {
                MelonLogger.Error(
                    "The client menu is off, but the server patch works. This isn't one of the game versions "
                    + "it was made for (build 1201 or 1207): " + e.Message);
            }
        }

        static void Console()
        {
            Dye.With(() => Terminal.Colour(Prints.Colours()));
            Terminal.Show(
                Settings.OwnConsole.Value, System.IO.Path.Combine(MelonUtils.BaseDirectory, "MelonLoader", "Latest.log"),
                Spec.Name, Prints.Head(Version));
        }

        static void ConsoleTick()
        {
            var why = Terminal.Trouble;
            if (why == null)
                return;
            Terminal.Trouble = null;
            MelonLogger.Warning("There is no console window: " + why);
        }

        static void Begin()
        {
            Bots.Tell = s => Toast.Say(s, "Bots");
            Bots.Through = Web.Outside;
            Guards.Install(patcher);
            Try("Colours", () => Theme.Install(patcher));
            Try("Photon", () => Wire.Install(patcher));
            Try("Accounts", Accounts.Load);
            Try("Verification", StartVerification);
            Try("Calls", Rpc.Start);
            Try("Friends", Social.Start);
            Try("Frame limit", Moves.Apply);
        }

        static void StartVerification()
        {
            Accounts.SignedIn += Login.In;
            Verification.Send = (name, data) => Rpc.Send(name, data);
            Verification.Failed += why => Toast.Say(why, "Server");
            Verification.Start();
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            Endpoint.OnScene();
            if (on && buildIndex == WorldScene)
                Part("New world", NewWorld);
        }

        static void NewWorld()
        {
            Moves.NewWorld();
            Scenery.NewWorld();
            Guards.NewWorld();
            Extras.NewWorld();
            Plates.NewWorld();
            Wire.NewWorld();
            Puppet.NewWorld();
            Tapes.NewWorld();
            Moves.Apply();
        }

        public override void OnUpdate()
        {
            if (!on)
                return;
            Part("Server line", Web.Tick);
            Part("Accounts", Accounts.Tick);
            Part("Verification", Verification.Tick);
            Part("People", People.Tick);
            Part("Calls", Rpc.Tick);
            Part("Chat", Extras.Tick);
            Part("Photon", Wire.Tick);
            Part("Your voice", Voice.Tick);
            Part("Recordings", Tapes.Tick);
            Part("Animations", Clips.Tick);
            Part("Photon pages", Pages.PhotonTick);
            Part("Friends", Social.Tick);
            Part("Movement", Moves.Tick);
            Part("Protection", Guards.Tick);
            Part("Nameplates", Plates.Tick);
            Part("Notices", Toast.Tick);
            Part("Menu", Menu.Tick);
            Part("Notifications", Hud.Tick);
            Part("New colours", Dye.Tick);
            Part("Console", ConsoleTick);
            Part("Big menu", BigMenu.Tick);
            Part("Loading screen", Loading.Tick);
            Part("Backgrounds", Backgrounds.Tick);
            Settings.Tick();
        }

        public override void OnLateUpdate()
        {
            if (!on)
                return;
            Part("Camera", Moves.LateTick);
            Part("Colours", Theme.LateTick);
            Part("MONO tab", BigPage.Tick);
        }

        public override void OnApplicationQuit()
        {
            Bots.Stop();
            Tune.Stop();
            Wire.WriteRpc(false);
            Wire.Write(false);
            Settings.Flush();
        }

        internal static void Try(string name, Action start)
        {
            try
            {
                start();
            }
            catch (Exception e)
            {
                MelonLogger.Error(name + " is off: " + e);
            }
        }

        internal static void Part(string name, Action run)
        {
            int failed;
            failures.TryGetValue(name, out failed);
            if (failed >= MostFailures)
                return;
            try
            {
                run();
                if (failed > 0)
                    failures[name] = 0;
            }
            catch (Exception e)
            {
                failures[name] = ++failed;
                bool last = failed == MostFailures;
                MelonLogger.Error(name + (last ? " keeps failing and is off until you restart the game: " : ": ") + e);
            }
        }
    }
}
