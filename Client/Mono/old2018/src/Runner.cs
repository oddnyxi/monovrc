// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Reflection;
using MelonLoader;
using UnityEngine;

namespace Mono2018
{
    public sealed class Runner : MonoBehaviour
    {
        static bool made;

        internal static void Install(Action<MethodBase, Type, string> before)
        {
            Settings.Load();
            before(typeof(QuickMenu).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), typeof(Runner), "Started");
            Notes.Install(before);
        }

        static void Started()
        {
            if (made)
                return;
            made = true;
            var g = new GameObject("MONO");
            DontDestroyOnLoad(g);
            g.AddComponent<Runner>();
        }

        float slow, save;
        bool broken;

        void Update()
        {
            Run("menu", Build);
            Run("moving", Moves.Tick);
            Run("page", Kit.Tick);
            Run("colors", Paint.Tick);
            Run("name tags", Plates.Tick);
            Run("bots", Bots.Tick);
            Run("bots page", Pages.BotsTick);
            Run("messages", Notes.Tick);
            Run("loading screen", Loading.Tick);
            if (Time.unscaledTime > slow)
            {
                slow = Time.unscaledTime + .5f;
                Run("people", People.Tick);
            }

            if (Time.unscaledTime > save)
            {
                save = Time.unscaledTime + 3;
                Run("settings", Settings.Save);
            }

            if (Trace.On)
                Run("test", Walk.Tick);
        }

        void LateUpdate()
        {
            Run("camera", Moves.LateTick);
            Run("panel", Kit.LateTick);
        }

        void Build()
        {
            if (broken || Kit.Built || QuickMenu.GFADDOGKAOC == null || Time.unscaledTime < 3)
                return;
            broken = true;
            Kit.Build(QuickMenu.GFADDOGKAOC);
            broken = false;
            Moves.Frames();
            MelonLogger.Msg("Menu: ready.");
        }

        static string last;

        static void Run(string what, Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                if (last == e.Message)
                    return;
                last = e.Message;
                MelonLogger.Error(what + ": " + e);
            }
        }
    }
}
