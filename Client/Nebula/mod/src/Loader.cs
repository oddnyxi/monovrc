// SPDX-License-Identifier: GPL-3.0-only
// Based on Odium by Nyxi (Subway), MIT with attribution; written anew for this older game.
using System;
using System.Collections.Generic;
using MelonLoader;

[assembly: MelonInfo(typeof(NebulaLoader.Loader), "Nebula Loader", NebulaLoader.Loader.Version, "Owner")]
[assembly: MelonGame("VRChat", "VRChat")]
namespace NebulaLoader
{
    public sealed class Loader : MelonMod
    {
        public const string Version = "6.1.0";
        const int MostFailures = 5;

        const int WorldScene = -1;
        static readonly HarmonyLib.Harmony patcher = new HarmonyLib.Harmony("nebula.loader");
        static readonly Dictionary<string, int> failures = new Dictionary<string, int>();
        static bool on;

        public override void OnApplicationStart()
        {
            Settings.Load();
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

        static void Begin()
        {
            Bots.Tell = Toast.Say;
            Bots.Through = Web.Outside;
            Guards.Install(patcher);
            Try("Accounts", Accounts.Load);
            Try("Calls", Rpc.Start);
            Try("Friends", Social.Start);
            Try("Frame limit", Moves.Apply);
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
            Plates.NewWorld();
            Extras.NewWorld();
            Moves.Apply();
        }

        public override void OnUpdate()
        {
            if (!on)
                return;
            Part("Server line", Web.Tick);
            Part("Accounts", Accounts.Tick);
            Part("Verification", Verification.Tick);
            Part("Sign-in page", Login.Tick);
            Part("People", People.Tick);
            Part("Calls", Rpc.Tick);
            Part("Chat", Extras.Tick);
            Part("Friends", Social.Tick);
            Part("Movement", Moves.Tick);
            Part("Protection", Guards.Tick);
            Part("Big menu", BigMenu.Tick);
            Part("Typing", Keys.Tick);
            Part("Questions", Panels.Tick);
            Part("Menu", Menu.Tick);
            Part("Pages", Pages.Tick);
            Part("Notices", Toast.Tick);
            Part("Cards", Notes.Tick);
            Part("Answers", Notes.Answer);
            Part("Quick menu", Shell.Tick);
            Part("Nameplates", Plates.Tick);
            Settings.Tick();
        }

        public override void OnLateUpdate()
        {
            if (!on)
                return;
            Part("Camera", Moves.LateTick);
            Part("Sign-in, late", Login.LateTick);
            Part("Colors", Theme.LateTick);
            Part("Cards, late", Notes.LateTick);
        }

        public override void OnGUI()
        {
            if (on)
                Part("Overlay", Overlay.Draw);
        }

        public override void OnApplicationQuit()
        {
            Bots.Stop();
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

        static void Part(string name, Action run)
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
