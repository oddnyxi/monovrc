// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MelonLoader;

[assembly: MelonInfo(typeof(NebulaRedirect.Mod), "Nebula Redirect", "1.2.0", "Owner")]
[assembly: MelonGame("VRChat", "VRChat")]
namespace NebulaRedirect
{
    public static class Rewriter
    {
        public static string ApiRoot = "http://127.0.0.1:8088";
        public static bool BlockOtherHosts = true;

        static bool Under(string host, string domain) => host.Equals(domain, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

        public static string CleanApi(string s)
        {
            Uri u;
            if (
                !Uri.TryCreate((s ?? "").Trim(), UriKind.Absolute, out u)
                    || u.Scheme != "https" && !(u.Scheme == "http" && u.IsLoopback))
                throw new FormatException("api must start with https://");
            if (Under(u.Host, "vrchat.cloud") || Under(u.Host, "vrchat.com") || Under(u.Host, "vrchat.net"))
                throw new FormatException("api must be your own server");
            return u.GetLeftPart(UriPartial.Authority);
        }

        public static string CleanPhoton(string s)
        {
            s = (s ?? "").Trim();
            int i = s.LastIndexOf(':');
            int port;
            if (
                i < 1
                    || !int.TryParse(s.Substring(i + 1), out port)
                    || port < 1
                    || port > 65535
                    || Uri.CheckHostName(s.Substring(0, i)) == UriHostNameType.Unknown)
                throw new FormatException("photon must look like host:port");
            return s;
        }

        public static string Rewrite(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url))
                return null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u))
                return null;
            bool ws = u.Scheme == "ws" || u.Scheme == "wss";
            if (!ws && u.Scheme != "http" && u.Scheme != "https")
                return null;
            var api = new Uri(ApiRoot);
            if (u.IsLoopback || !ws && u.Scheme == api.Scheme && u.Authority == api.Authority)
                return null;
            string root = ws ? (api.Scheme == "https" ? "wss" : "ws") + ApiRoot.Substring(api.Scheme.Length) : ApiRoot;
            if (Under(u.Host, "vrchat.cloud") || Under(u.Host, "vrchat.com") || Under(u.Host, "vrchat.net"))
                return root + (ws ? "/_pipeline" : "") + u.PathAndQuery;
            return BlockOtherHosts ? root + "/_blocked" : null;
        }
    }

    public class Mod : MelonMod
    {
        static string photonAddress = "127.0.0.1:5055";
        static PropertyInfo requestUri, absoluteUri;
        static ConstructorInfo newUri;
        static MethodInfo setHeader;
        static bool saidLive, saidPhoton, saidHttp;
        static HarmonyLib.Harmony harmony;

        public override void OnInitializeMelon()
        {
            harmony = HarmonyInstance;
            bool failClosed = true;
            try
            {
                var cat = MelonPreferences.CreateCategory("LegacyEndpoint");
                photonAddress = "127.0.0.1:"
                + (int)cat.CreateEntry("PhotonPort", 5055, "Photon Port", false).BoxedValue;
                Rewriter.ApiRoot = "http://127.0.0.1:"
                + (int)cat.CreateEntry("ApiPort", 8088, "API Port", false).BoxedValue;
                Rewriter.BlockOtherHosts = (bool)cat.CreateEntry(
                    "BlockOtherHosts", true, "Block Other Hosts", false).BoxedValue;
                failClosed = (bool)cat.CreateEntry(
                    "CloseGameIfHookFails", true, "Close Game If Hook Fails", false).BoxedValue;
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
                return;
            }

            if (!failClosed)
            {
                MelonLogger.Error("A REQUIRED REDIRECT IS MISSING. The game may contact the live service.");
                return;
            }

            MelonLogger.Error(
                "A required redirect is missing. Closing the game so it cannot contact the live service.");
            Process.GetCurrentProcess().Kill();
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
            new HarmonyMethod(typeof(Mod).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));

        static Type Find(string simpleName, Func<Type, bool> ok)
        {
            var hints = new List<string>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies().OrderBy(Rank))
            {
                Type[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }
                catch
                {
                    continue;
                }

                foreach (var t in types)
                {
                    if (t == null || t.Name != simpleName)
                        continue;
                    if (ok == null || Safe(ok, t))
                        return t;
                    if (hints.Count < 8)
                        hints.Add(t.FullName);
                }
            }

            if (hints.Count > 0)
                throw new TypeLoadException(
                    simpleName + " found but not the expected shape: " + string.Join(", ", hints));
            return null;
        }

        static int Rank(Assembly a)
        {
            var n = a.GetName().Name ?? "";
            return n.Contains("Photon") || n.Contains("HTTP")
                ? 0
                : n.Contains("VRC")
                ? 1
                : n.Contains("Assembly-CSharp")
                ? 2
                : n.StartsWith("System")
                    || n.StartsWith("Microsoft")
                    || n.StartsWith("Il2CppSystem")
                    || n.StartsWith("Il2Cppmscorlib")
                ? 9
                : 5;
        }

        static bool Safe(Func<Type, bool> f, Type t)
        {
            try
            {
                return f(t);
            }
            catch
            {
                return false;
            }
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
            photonAddress = photon;
        }

        static void HookPhoton()
        {
            var peer = Find(
                "PhotonPeer",
                t => (t.Namespace ?? "")
                    .Contains("Photon") && t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Any(m => m.Name == "Connect" && m.GetParameters().Length == 5));
            if (peer == null)
                throw new TypeLoadException("Photon's PhotonPeer (with Connect taking 5 arguments) is not loaded");
            var connect = peer.GetMethods(BindingFlags.Public | BindingFlags.Instance).First(
                m => m.Name == "Connect" && m.GetParameters().Length == 5);
            harmony.Patch(connect, Prefix(nameof(PhotonConnect)));
        }

        static void PhotonConnect(object __instance, ref string serverAddress, ref string proxyServerAddress)
        {
            ForceUdp(__instance);
            serverAddress = photonAddress;
            proxyServerAddress = string.Empty;
            if (!DisableCrc(__instance) && !crcWarned)
            {
                crcWarned = true;
                MelonLogger.Error("Could not turn off Photon CRC; the connection may not hold.");
            }

            if (!saidPhoton)
            {
                saidPhoton = true;
                MelonLogger.Msg("First Photon connection redirected (UDP).");
            }
        }

        static bool crcWarned, udpWarned;

        static void ForceUdp(object peer)
        {
            var t = peer.GetType();
            foreach (var name in new[] { "TransportProtocol", "UsedProtocol" })
            {
                try
                {
                    var p = t.GetProperty(name);
                    if (p == null || !p.CanWrite)
                        continue;
                    object udp;
                    try
                    {
                        udp = Enum.ToObject(p.PropertyType, 0);
                    }
                    catch
                    {
                        udp = 0;
                    }

                    var set = p.GetSetMethod();
                    if (set != null)
                        set.Invoke(peer, new[] { udp });
                    else
                        p.SetValue(peer, udp);
                    return;
                }
                catch
                {
                }
            }

            if (!udpWarned)
            {
                udpWarned = true;
                MelonLogger.Warning("Could not force UDP transport; a WebSocket client may not connect.");
            }
        }

        static bool DisableCrc(object peer)
        {
            var t = peer.GetType();
            try
            {
                var set = t.GetProperty("CrcEnabled")?.GetSetMethod();
                if (set != null)
                {
                    set.Invoke(peer, new object[] { false });
                    return true;
                }
            }
            catch
            {
            }

            foreach (var name in new[] { "CrcEnabled", "crcEnabled", "m_CrcEnabled" })
                try
                {
                    var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (f != null)
                    {
                        f.SetValue(peer, false);
                        return true;
                    }
                }
                catch
                {
                }

            try
            {
                t.GetProperty("CrcEnabled")?.SetValue(peer, false);
                return true;
            }
            catch
            {
            }

            return false;
        }

        static void HookHttp()
        {
            var manager = Find(
                "HTTPManager",
                t => t.GetMethods(BindingFlags.Public | BindingFlags.Static).Any(
                    m => m.Name == "SendRequest"
                        && m.GetParameters().Length >= 1
                        && m.GetParameters()[0].ParameterType.Name == "HTTPRequest"));
            if (manager == null)
                throw new TypeLoadException("BestHTTP's HTTPManager.SendRequest(HTTPRequest) is not loaded");
            var sends = manager.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(
                    m => m.Name == "SendRequest"
                        && m.GetParameters().Length >= 1
                        && m.GetParameters()[0].ParameterType.Name == "HTTPRequest")
                .ToList();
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
                harmony.Patch(m, Prefix(nameof(HttpSend)));
            MelonLogger.Msg("HTTP manager hooked (" + sends.Count + " SendRequest overload(s)).");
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

        static void HookUnity()
        {
            var t = Find(
                "UnityWebRequest", x => x.GetProperty("url") != null && (x.Namespace ?? "").Contains("Networking"));
            var set = t?.GetProperty("url")?.GetSetMethod(true);
            if (set == null)
                throw new MissingMemberException("UnityWebRequest.url setter not present");
            harmony.Patch(set, Prefix(nameof(UnityUrl)));
        }

        static void UnityUrl(ref string __0)
        {
            __0 = Rewriter.Rewrite(__0) ?? __0;
        }
    }
}
