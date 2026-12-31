// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MelonLoader;
using MonoVRC;

[assembly: MelonInfo(typeof(Mono2025.Loader), "MONO 2025", Mono2025.Loader.Version, "Owner")]
[assembly: MelonGame("VRChat", "VRChat")]
namespace Mono2025
{
    public sealed class Loader : MelonMod
    {
        public const string Version = "0.2.0";
        const int MostFailures = 5;
        static readonly Dictionary<string, int> failures = new Dictionary<string, int>();

        internal static readonly bool Trace = Environment.GetCommandLineArgs().Contains("--mono-trace");

        public override void OnInitializeMelon()
        {
            try
            {
                Server.Install(HarmonyInstance);
            }
            catch (Exception e)
            {
                MelonLogger.Error("The game can't be kept on your server, so it closes: " + e);
                Process.GetCurrentProcess().Kill();
            }

            Settings.Load();
            Try("Bots", () =>
            {
                NebulaLocal.Core.Dialect.Speaks = NebulaLocal.Core.Game.V2025;
                Bots.Tell = s => Saying.Enqueue(s);
            });
            Try("Your colors", Dye.Load);
            Try("Console", Console);
            Try("Colours", () => Theme.Install(HarmonyInstance));
            Try("Frame limit", Moves.Apply);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern IntPtr GetConsoleWindow();

        internal static bool TheirConsole;

        static void Console()
        {
            TheirConsole = GetConsoleWindow() != IntPtr.Zero;
            Dye.With(() => Terminal.Colour(Prints.Colours()));
            if (TheirConsole)
            {
                var file = System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "Loader.cfg");
                var was = System.IO.File.ReadAllText(file);
                var now = was.Replace("hide_console = false", "hide_console = true");
                if (now != was)
                    System.IO.File.WriteAllText(file, now);
                MelonLogger.Msg("From the next start on, MONO's own console opens instead of this one.");
                return;
            }

            Terminal.Show(
                Settings.OwnConsole.Value,
                System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.MelonBaseDirectory, "MelonLoader", "Latest.log"),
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

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (buildIndex != -1)
                return;
            Part("New world", () =>
            {
                Moves.NewWorld();
                Scenery.NewWorld();
                Moves.Apply();
            });
        }

        public override void OnUpdate()
        {
            Part("Fence", Fence.Tick);
            Part("People", People.Tick);
            Part("Movement", Moves.Tick);
            Part("Your role", Staff.Tick);
            Part("Animations", Clips.Tick);
            Part("Bots", Pages.PhotonTick);
            while (Saying.TryDequeue(out var line))
                Toast.Say(line);
            Part("Notices", Toast.Tick);
            Part("Menu", MonoVRC.Menu.Tick);
            Part("New colours", Dye.Tick);
            Part("Console", ConsoleTick);
            Part("Backgrounds", Backgrounds.Tick);
            Settings.Tick();
            Part("Tree", Tree.Tick);
            Part("Show", Show.Tick);
            Part("Bot test", BotRun.Tick);
            while (Local.News.TryDequeue(out var said))
                if (Trace)
                    MelonLogger.Msg(said);
        }

        public override void OnLateUpdate()
        {
            Part("Camera", Moves.LateTick);
            Part("Colours", Theme.LateTick);
        }

        static readonly System.Collections.Concurrent.ConcurrentQueue<string> Saying = new System.Collections.Concurrent.ConcurrentQueue<string>();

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

        static readonly Dictionary<string, double[]> times = new Dictionary<string, double[]>();
        static long told = Stopwatch.GetTimestamp();

        static void Took(string name, double ms)
        {
            if (!times.TryGetValue(name, out var t))
                times[name] = t = new double[3];
            t[0] += ms;
            t[1]++;
            t[2] = Math.Max(t[2], ms);
            if (Stopwatch.GetTimestamp() - told < 10 * Stopwatch.Frequency)
                return;
            told = Stopwatch.GetTimestamp();
            MelonLogger.Msg("[Time] " + string.Join(", ", times.Where(x => x.Value[2] > .3).Select(x =>
                x.Key + " " + (x.Value[0] / x.Value[1]).ToString("0.00") + " most " + x.Value[2].ToString("0.0"))));
            times.Clear();
        }

        internal static void Part(string name, Action run)
        {
            failures.TryGetValue(name, out int failed);
            if (failed >= MostFailures)
                return;
            long began = Stopwatch.GetTimestamp();
            try
            {
                run();
                failures[name] = 0;
                if (Trace)
                    Took(name, (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency);
            }
            catch (Exception e)
            {
                failures[name] = ++failed;
                MelonLogger.Error(name + (failed == MostFailures ? " is off until you restart the game: " : ": ") + e);
            }
        }
    }
}
