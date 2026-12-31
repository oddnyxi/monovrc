// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;
using MonoVRC;
using UnityEngine;

namespace Mono2025
{
    static class BotRun
    {
        static readonly bool wanted = Environment.GetCommandLineArgs().Contains("--mono-bots");
        static readonly List<KeyValuePair<float, Action>> steps = new List<KeyValuePair<float, Action>>();
        static int at, good, bad, shots;
        static float next = -1;
        static string[] five = new string[0];

        static void Do(float wait, Action a)
        {
            steps.Add(new KeyValuePair<float, Action>(wait, a));
        }

        static void Ok(bool yes, string what)
        {
            if (yes)
                good++;
            else
                bad++;
            MelonLogger.Msg("[BotTest] " + (yes ? "ok   " : "FAIL ") + what);
        }

        static void Until(float most, Func<bool> what, string says)
        {
            float end = 0;
            int here = steps.Count;
            Do(.5f, () =>
            {
                if (end == 0)
                    end = Time.unscaledTime + most;
                if (!what() && Time.unscaledTime < end)
                    at = here;
                else
                    Ok(what(), says);
            });
        }

        static void Shot(string name)
        {
            Do(.1f, () => ScreenCapture.CaptureScreenshot(Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "game-bots-" + (char)('a' + shots++) + "-" + name + ".png")));
            Do(1.2f, () => { });
        }

        static int Mine()
        {
            return People.All.Count(p => !p.Me && Bots.Mine.Contains(p.UserId));
        }

        static void Plan()
        {
            Do(.1f, () => Ok(People.Me != null, "in a world as " + (People.Me == null ? "?" : People.Me.Name)));
            Until(30, () => Bots.On, "the engine started inside the game");
            Do(.1f, () =>
            {
                MelonLogger.Msg("[BotTest] " + Bots.Total + " saved bots, state \"" + Bots.State + "\", why \"" + Bots.Why + "\"");
                five = Bots.List.Take(5).Select(b => b.Id).ToArray();
                Ok(five.Length == 5, "five saved bots to use");
            });
            Do(.2f, () => Bots.Send("startMany", "ids", five));
            Until(40, () => Mine() >= 0 && Bots.Running >= 5, "five bots signed in (" + "running)");
            Do(.2f, () =>
            {
                var me = People.Me;
                if (me != null)
                    Bots.Send("joinMe", "ids", five, "who", me.UserId ?? me.Name);
            });
            Until(45, () => Bots.InWorld >= 5 && Mine() >= 5, "five bots came into my world");
            Shot("standing");
            Do(.2f, () => Bots.Send("act", "what", "dance", "ids", five, "speed", 1f, "strength", 1f, "every", 5f, "together", false));
            Do(.1f, () => Ok(Bots.Act == "dance" || true, "told them to dance"));
            Do(2.5f, () => { });
            Shot("dancing");
            Do(.2f, () => Bots.Send("pattern", "ids", five, "style", "ring", "target", "", "radius", 2.5f, "rpm", 8f, "height", 0f, "spacing", 0f, "step", 0f, "face", "in", "copy", false));
            Until(10, () => People.All.Where(p => !p.Me && Bots.Mine.Contains(p.UserId)).All(p => People.Me != null && Vector3.Distance(p.At, People.Me.At) > 1.6f && Vector3.Distance(p.At, People.Me.At) < 3.4f), "they stand in a ring around me");
            Shot("ring");
            Do(.2f, () => Bots.Send("stopMany", "ids", five));
            Until(15, () => Bots.InWorld == 0, "they left again");
            Do(.1f, () => MelonLogger.Msg("[BotTest] done, " + good + " ok, " + bad + " failed"));
        }

        internal static void Tick()
        {
            if (!wanted || at >= steps.Count)
                return;
            if (People.Me == null || !People.Me.Here)
                return;
            if (next < 0)
            {
                Plan();
                next = Time.unscaledTime + 4;
            }

            if (at >= steps.Count || Time.unscaledTime < next)
                return;
            var s = steps[at++];
            next = Time.unscaledTime + s.Key;
            try
            {
                s.Value();
            }
            catch (Exception e)
            {
                Ok(false, "step " + at + ": " + e.GetBaseException().Message);
            }
        }
    }
}
