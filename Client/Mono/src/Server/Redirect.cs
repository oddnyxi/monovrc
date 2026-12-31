// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using Mono.Cecil;

namespace MonoVRC
{
    static class Redirect
    {
        static PropertyInfo requestUri, absoluteUri;
        static ConstructorInfo newUri;
        static MethodInfo setHeader;
        static bool saidLive;
        static bool saidPhoton, saidHttp;
        static readonly HarmonyLib.Harmony Patcher = new HarmonyLib.Harmony("nebula.redirect");
        internal static string Photon { get; private set; } = "127.0.0.1:5055";

        internal static event Action<object> PhotonConnecting = delegate { };

        internal static event Action<object, Uri> ApiRequest = delegate { };

        internal static bool SetHeader(object request, string name, string value)
        {
            if (setHeader == null)
                return false;
            setHeader.Invoke(request, new object[] { name, value });
            return true;
        }

        internal static bool Install()
        {
            bool failClosed = true;
            try
            {
                var cat = MelonPreferences.CreateCategory("LegacyEndpoint");
                Photon = "127.0.0.1:" + cat.CreateEntry("PhotonPort", 5055).Value;
                Rewriter.ApiRoot = "http://127.0.0.1:" + cat.CreateEntry("ApiPort", 8088).Value;
                Rewriter.BlockOtherHosts = cat.CreateEntry("BlockOtherHosts", true).Value;
                failClosed = cat.CreateEntry("CloseGameIfHookFails", true).Value;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Preferences unavailable, using defaults: " + ex.GetType().Name);
            }

            bool ok = Try("Server address", ReadServer);
            ok &= Try("Photon redirect", HookPhoton);
            ok &= Try("API redirect", HookHttp);
            if (!Try("UnityWebRequest redirect", HookUnity))
                MelonLogger.Warning("That hook is optional; keep the firewall rule from the README.");
            if (ok)
            {
                MelonLogger.Msg(
                    "All required redirects installed for "
                    + (new Uri(Rewriter.ApiRoot).IsLoopback ? "this machine" : "your server") + ".");
                return true;
            }

            if (!failClosed)
            {
                MelonLogger.Error("A REQUIRED REDIRECT IS MISSING. The game may contact the live service.");
                return false;
            }

            MelonLogger.Error(
                "A required redirect is missing. Closing the game so it cannot contact the live service.");
            Process.GetCurrentProcess().Kill();
            return false;
        }

        static void ReadServer()
        {
            var file = Path.Combine(
                Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName), "UserData", "LegacyEndpoint.txt");
            if (!File.Exists(file))
                return;
            string api = null, photon = null;
            foreach (var line in File.ReadAllLines(file))
            {
                int i = line.IndexOf('=');
                if (i < 0 || line.Trim().StartsWith("#"))
                    continue;
                var key = line.Substring(0, i).Trim().ToLowerInvariant();
                if (key == "api")
                    api = Rewriter.CleanApi(line.Substring(i + 1));
                else if (key == "photon")
                    photon = Rewriter.CleanPhoton(line.Substring(i + 1));
            }

            if (api == null || photon == null)
                throw new FormatException("LegacyEndpoint.txt needs an api= and a photon= line");
            Rewriter.ApiRoot = api;
            Photon = photon;
        }

        internal static bool Try(string what, Action hook)
        {
            try
            {
                hook();
                MelonLogger.Msg(what + ": installed.");
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Error(what + ": FAILED. " + ex.Message);
                return false;
            }
        }

        static HarmonyMethod Prefix(string name) =>
            new HarmonyMethod(typeof(Redirect).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));

        static void HookPhoton()
        {
            var peer = Type.GetType("ExitGames.Client.Photon.PhotonPeer, Photon-DotNet", true);
            var connect = peer.GetMethods(BindingFlags.Public | BindingFlags.Instance).Single(
                m => m.Name == "Connect" && m.GetParameters().Length == 5);
            Patcher.Patch(connect, Prefix(nameof(PhotonConnect)));
        }

        static void PhotonConnect(object __instance, ref string serverAddress, ref string proxyServerAddress)
        {
            serverAddress = Photon;
            proxyServerAddress = string.Empty;
            try
            {
                PhotonConnecting(__instance);
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Preparing the connection failed: " + ex.GetType().Name);
            }

            try
            {
                __instance.GetType().GetProperty("CrcEnabled")?.SetValue(__instance, false, null);
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Turning off CRC failed: " + ex.GetType().Name);
            }

            if (!saidPhoton)
            {
                saidPhoton = true;
                MelonLogger.Msg("First Photon connection redirected.");
            }
        }

        static void HookHttp()
        {
            string where;
            var manager = FindHttpManager(out where);
            var sends = manager.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(
                    m => m.Name == "SendRequest"
                        && m.GetParameters().Length >= 1
                        && m.GetParameters()[0].ParameterType.Name == "HTTPRequest")
                .ToList();
            if (sends.Count == 0)
                throw new MissingMethodException("No HTTPManager.SendRequest(HTTPRequest ...) overload found");
            var send = sends[0];
            requestUri = send.GetParameters()[0].ParameterType.GetProperty(
                "Uri", BindingFlags.Public | BindingFlags.Instance);
            if (requestUri == null || requestUri.GetSetMethod(true) == null)
                throw new MissingMemberException("HTTPRequest.Uri has no setter");
            setHeader = requestUri.DeclaringType.GetMethod("SetHeader", new[] { typeof(string), typeof(string) });
            if (setHeader == null)
                MelonLogger.Warning(
                    "HTTPRequest.SetHeader not found: live updates (friends online, invites) will not work.");
            newUri = requestUri.PropertyType.GetConstructor(new[] { typeof(string) });
            absoluteUri = requestUri.PropertyType.GetProperty("AbsoluteUri");
            if (newUri == null || absoluteUri == null)
                throw new MissingMemberException("Unexpected Uri type " + requestUri.PropertyType.FullName);
            foreach (var m in sends)
                Patcher.Patch(m, Prefix(nameof(HttpSend)));
            MelonLogger.Msg("HTTP manager found in " + where + "; hooked " + sends.Count + " SendRequest overload(s).");
        }

        static bool HttpSend(object __0)
        {
            try
            {
                var uri = requestUri.GetValue(__0, null);
                var to = Rewriter.Rewrite((string)absoluteUri.GetValue(uri, null));
                if (to != null)
                {
                    requestUri.GetSetMethod(true).Invoke(__0, new[] { newUri.Invoke(new object[] { to }) });
                    var target = new Uri(to);
                    bool live = target.Scheme == "ws" || target.Scheme == "wss";
                    if (setHeader != null)
                        setHeader.Invoke(
                            __0, new object[] { "Host", target.IsDefaultPort ? target.Host : target.Authority });
                    else if (live)
                        return false;
                    if (!live)
                        ApiRequest(__0, target);
                    if (live && !saidLive)
                    {
                        saidLive = true;
                        MelonLogger.Msg("Live connection redirected.");
                    }
                }

                if (!saidHttp)
                {
                    saidHttp = true;
                    MelonLogger.Msg("First API request handled.");
                }

                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Error("API request stopped, redirect failed: " + ex.GetType().Name);
                return false;
            }
        }

        static Type FindHttpManager(out string where)
        {
            var dir = Path.GetDirectoryName(
                Type.GetType("ExitGames.Client.Photon.PhotonPeer, Photon-DotNet", true).Assembly.Location);
            var hints = new List<string>();
            foreach (var file in Directory.GetFiles(dir, "*.dll").OrderBy(Rank))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (
                    name.StartsWith("System")
                        || name.StartsWith("Il2Cpp")
                        || name.StartsWith("Unity")
                        || name == "mscorlib"
                        || name == "netstandard")
                    continue;
                try
                {
                    using (var asm = AssemblyDefinition.ReadAssembly(file))
                        foreach (var t in asm.MainModule.Types)
                        {
                            if (
                                t.Name == "HTTPRequest"
                                    || t.Name == "HTTPManager"
                                    || (t.Namespace ?? "").EndsWith("BestHTTP") && hints.Count < 12)
                                hints.Add(name + ":" + t.FullName);
                            if (
                                t.Name != "HTTPManager"
                                    || !t.Methods.Any(
                                        m => m.IsStatic
                                            && m.Name == "SendRequest"
                                            && m.Parameters.Count == 1
                                            && m.Parameters[0].ParameterType.Name == "HTTPRequest"))
                                continue;
                            where = name + " (" + t.FullName + ")";
                            return Assembly.Load(new AssemblyName(name)).GetType(t.FullName, true);
                        }
                }
                catch (BadImageFormatException)
                {
                }
            }

            throw new TypeLoadException(
                "No HTTPManager.SendRequest(HTTPRequest) found. Related types: "
                + (hints.Count == 0 ? "none" : string.Join(", ", hints)));
        }

        static int Rank(string file)
        {
            var n = Path.GetFileNameWithoutExtension(file);
            return n.Contains("HTTP")
                ? 0
                : n.StartsWith("VRCCore")
                ? 1
                : n.StartsWith("VRC")
                ? 2
                : n.StartsWith("Assembly-CSharp")
                ? 4
                : 3;
        }

        static void HookUnity()
        {
            var t = Type.GetType("UnityEngine.Networking.UnityWebRequest, UnityEngine.UnityWebRequestModule", true);
            var set = t.GetProperty("url")?.GetSetMethod(true);
            if (set == null)
                throw new MissingMemberException("UnityWebRequest.url setter not present");
            Patcher.Patch(set, Prefix(nameof(UnityUrl)));
        }

        static void UnityUrl(ref string __0)
        {
            __0 = Rewriter.Rewrite(__0) ?? __0;
        }
    }
}
