// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib.Public.Patching;
using MelonLoader;
using UnhollowerBaseLib;
using UnhollowerBaseLib.Runtime;
using UnhollowerRuntimeLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Nebula
{
    static class Native
    {
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void Log(string s);

        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern int Attach(IntPtr target, IntPtr detour);

        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void Detach(IntPtr target, IntPtr detour);

        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern string Folder();
    }

    static class Host
    {
        internal static MelonMod Mod;
        static bool quit;

        static readonly System.Collections.Generic.HashSet<string> said =
            new System.Collections.Generic.HashSet<string>();

        static void Boot()
        {
            CultureInfo.DefaultThreadCurrentCulture =
                CultureInfo.DefaultThreadCurrentUICulture =
                    Thread.CurrentThread.CurrentCulture =
                        Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => MelonLogger.Error(e.ExceptionObject + "");
            Environment.SetEnvironmentVariable("MONO_TLS_PROVIDER", "default");
            ServicePointManager.SecurityProtocol =
                SecurityProtocolType.Tls | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls12;
            Trust.Install();
            MelonLogger.Msg("Mono " + Environment.Version + " is running.");
        }

        static void TlsReady()
        {
            Environment.SetEnvironmentVariable("MONO_TLS_PROVIDER", "unitytls");
            var t = typeof(Uri).Assembly.GetType("Mono.Net.Security.MonoTlsProviderFactory");
            if (t == null)
                return;
            foreach (var n in new[] { "providerRegistration", "providerCache" })
            {
                var f = t.GetField(n, BindingFlags.NonPublic | BindingFlags.Static);
                if (f != null)
                    f.SetValue(null, null);
            }
        }

        static void Start()
        {
            var v = Application.unityVersion.Split('.');
            int last = int.Parse(new string (v[2].TakeWhile(char.IsDigit).ToArray()));
            MelonLogger.Msg(
                "Unity " + Application.unityVersion + ", " + Application.productName + " " + Application.version);
            LogSupport.RemoveAllHandlers();
            LogSupport.WarningHandler += MelonLogger.Warning;
            LogSupport.ErrorHandler += MelonLogger.Error;
            ClassInjector.Detour = new Detours();
            UnityVersionHandler.Initialize(int.Parse(v[0]), int.Parse(v[1]), last);
            PatchManager.ResolvePatcher += Patcher.Resolve;
            var a = Assembly.Load("Nebula");
            var info = a.GetCustomAttribute<MelonInfoAttribute>();
            Mod = (MelonMod)Activator.CreateInstance(info.SystemType);
            Mod.Info = info;
            MelonHandler.Mods.Add(Mod);
            MelonLogger.Msg(Mod.Info.Name + " " + Mod.Info.Version);
            var loaded = new Action<Scene, LoadSceneMode>(
                (s, m) => Do("Scene", () => Mod.OnSceneWasLoaded(s.buildIndex, s.name)));
            try
            {
                var was = SceneManager.sceneLoaded;
                SceneManager.sceneLoaded = ReferenceEquals(was, null)
                    ? loaded
                    : Il2CppSystem.Delegate.Combine(
                        was, (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)loaded)
                        .Cast<UnityEngine.Events.UnityAction<Scene, LoadSceneMode>>();
            }
            catch (Exception e)
            {
                MelonLogger.Error("New scenes won't be noticed: " + e);
            }

            ClassInjector.RegisterTypeInIl2Cpp<Heart>();
            Heart.Make();
            Do("Start", Mod.OnApplicationStart);
        }

        internal static void Do(string what, Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                var s = what + ": " + e;
                if (said.Count < 200 && said.Add(s))
                    MelonLogger.Error(s);
            }
        }

        internal static void Quit()
        {
            if (quit)
                return;
            quit = true;
            Do("Quit", Mod.OnApplicationQuit);
            MelonPreferences.Save();
        }
    }

    class Heart : MonoBehaviour
    {
        static bool leaving, late;

        public Heart(IntPtr p) : base(p)
        {
        }

        internal static void Make()
        {
            var o = new GameObject("Nebula");
            DontDestroyOnLoad(o);
            o.hideFlags = HideFlags.DontSave;
            o.AddComponent(UnhollowerRuntimeLib.Il2CppType.Of<Heart>());
        }

        void Update()
        {
            if (!late)
            {
                late = true;
                Host.Do("Late start", Host.Mod.OnApplicationLateStart);
            }

            Host.Do("Update", Host.Mod.OnUpdate);
        }

        void LateUpdate()
        {
            Host.Do("Late update", Host.Mod.OnLateUpdate);
        }

        void OnGUI()
        {
            Host.Do("Overlay", Host.Mod.OnGUI);
        }

        void OnApplicationQuit()
        {
            leaving = true;
            Host.Quit();
        }

        void OnDestroy()
        {
            if (!leaving)
                Make();
        }
    }

    sealed class Detours : IManagedDetour
    {
        static readonly System.Collections.Generic.List<object> kept = new System.Collections.Generic.List<object>();

        public unsafe T Detour<T>(IntPtr from, T to)
            where T : Delegate
        {
            kept.Add(to);
            IntPtr at = from;
            Native.Attach((IntPtr)(&at), System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(to));
            return (T)System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer(at, typeof(T));
        }
    }
}
