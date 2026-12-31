// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using MelonLoader;
using Mono.Cecil;

namespace NebulaLoader
{
    public static class Rewriter
    {
        public static string ApiRoot = "http://127.0.0.1:8088";
        public static bool BlockOtherHosts = true;

        public static string Guest;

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
            if (Guest != null && url.StartsWith(Guest + "/", StringComparison.OrdinalIgnoreCase))
                return null;
            if (u.IsLoopback || !ws && u.Scheme == api.Scheme && u.Authority == api.Authority)
                return null;
            string root = ws ? (api.Scheme == "https" ? "wss" : "ws") + ApiRoot.Substring(api.Scheme.Length) : ApiRoot;
            if (Under(u.Host, "vrchat.cloud") || Under(u.Host, "vrchat.com") || Under(u.Host, "vrchat.net"))
                return root + (ws ? "/_pipeline" : "") + u.PathAndQuery;
            return BlockOtherHosts ? root + "/_blocked" : null;
        }
    }

    static class Voices
    {
        const string Game = "GameAssembly";
        const int Static = 0x10;

        [DllImport(Game)]
        static extern void il2cpp_runtime_class_init(IntPtr klass);

        [DllImport(Game)]
        static extern IntPtr il2cpp_class_get_fields(IntPtr klass, ref IntPtr iter);

        [DllImport(Game)]
        static extern int il2cpp_field_get_flags(IntPtr field);

        [DllImport(Game)]
        static extern IntPtr il2cpp_field_get_type(IntPtr field);

        [DllImport(Game)]
        static extern IntPtr il2cpp_type_get_name(IntPtr type);

        [DllImport(Game)]
        static extern void il2cpp_free(IntPtr p);

        [DllImport(Game)]
        static extern void il2cpp_field_static_get_value(IntPtr field, IntPtr value);

        [DllImport(Game)]
        static extern void il2cpp_field_static_set_value(IntPtr field, IntPtr value);

        internal static void LiftLimit()
        {
            foreach (var x in typeof(Speaker).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
            {
                x.GetValue(null);
                break;
            }

            var speaker = UnhollowerBaseLib.Il2CppClassPointerStore<Speaker>.NativeClassPtr;
            if (speaker == IntPtr.Zero)
                throw new TypeLoadException("the game's voice class isn't there");
            il2cpp_runtime_class_init(speaker);
            var found = new List<IntPtr>();
            var iter = IntPtr.Zero;
            IntPtr f;
            while ((f = il2cpp_class_get_fields(speaker, ref iter)) != IntPtr.Zero)
            {
                if ((il2cpp_field_get_flags(f) & Static) == 0)
                    continue;
                var s = il2cpp_type_get_name(il2cpp_field_get_type(f));
                var name = Marshal.PtrToStringAnsi(s) ?? "";
                il2cpp_free(s);
                if (name.StartsWith("System.Nullable") && name.Contains("System.Int32"))
                    found.Add(f);
            }

            if (found.Count != 1)
                throw new MissingFieldException("expected one limit, found " + found.Count);
            int was;
            if (!Read(found[0], out was))
            {
                MelonLogger.Msg("The game has no voice limit here.");
                return;
            }

            if (was < 1 || was > 1000)
                throw new InvalidDataException("unexpected value " + was);
            var none = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.WriteInt64(none, 0, 0);
                Marshal.WriteInt64(none, 8, 0);
                il2cpp_field_static_set_value(found[0], none);
            }
            finally
            {
                Marshal.FreeHGlobal(none);
            }

            int now;
            if (Read(found[0], out now))
                throw new InvalidOperationException("the limit is still " + now);
            MelonLogger.Msg("The game would play " + was + " voices at once; now it plays everyone.");
        }

        static bool Read(IntPtr field, out int value)
        {
            var b = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.WriteInt64(b, 0, 0);
                Marshal.WriteInt64(b, 8, 0);
                il2cpp_field_static_get_value(field, b);
                value = Marshal.ReadInt32(b, 0);
                return Marshal.ReadByte(b, 4) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(b);
            }
        }

        internal static void MoreChannels()
        {
            var t = Type.GetType("UnityEngine.AudioSettings, UnityEngine.AudioModule", true);
            var get = t.GetMethod("GetConfiguration", Type.EmptyTypes);
            var reset = t.GetMethods().FirstOrDefault(
                m => m.Name == "Reset" && m.IsStatic && m.GetParameters().Length == 1);
            if (get == null || reset == null)
                throw new MissingMethodException("AudioSettings.Reset not present");
            var cfg = get.Invoke(null, null);
            int real = Number(cfg, "numRealVoices", null);
            if (real >= 128)
                return;
            Number(cfg, "numRealVoices", 128);
            if (Number(cfg, "numVirtualVoices", null) < 512)
                Number(cfg, "numVirtualVoices", 512);
            if (!(bool)reset.Invoke(null, new[] { cfg }))
                throw new InvalidOperationException("the sound system said no");
            MelonLogger.Msg("Sounds mixed at once: " + real + " before, 128 now.");
        }

        static int Number(object o, string name, int? set)
        {
            var f = o.GetType().GetField(name);
            if (f != null)
            {
                if (set != null)
                    f.SetValue(o, set.Value);
                return (int)f.GetValue(o);
            }

            var p = o.GetType().GetProperty(name);
            if (p == null)
                throw new MissingMemberException(name);
            if (set != null)
                p.SetValue(o, set.Value, null);
            return (int)p.GetValue(o, null);
        }
    }

    static class Endpoint
    {
        static string photonAddress = "127.0.0.1:5055";
        static PropertyInfo requestUri, absoluteUri;
        static ConstructorInfo newUri;
        static Type uriType;
        static MethodInfo setHeader;
        static bool saidLive;
        static bool saidPhoton, saidHttp;
        static readonly HarmonyLib.Harmony Patcher = new HarmonyLib.Harmony("nebula.loader.endpoint");
        static bool voicesDone;

        internal static void OnScene()
        {
            if (voicesDone)
                return;
            voicesDone = true;
            if (!Settings.HearEveryone.Value)
                return;
            Try("Voice limit", Voices.LiftLimit);
            Try("Audio channels", Voices.MoreChannels);
        }

        internal static string Photon
        {
            get
            {
                return photonAddress;
            }
        }

        internal static void Use(string api, string photon)
        {
            api = Rewriter.CleanApi(api);
            photon = Rewriter.CleanPhoton(photon);
            Rewriter.ApiRoot = api;
            photonAddress = photon;
            File.WriteAllLines(
                Path.Combine(
                    Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName), "UserData",
                    "LegacyEndpoint.txt"),
                new[] { "api=" + api, "photon=" + photon });
        }

        internal static string[] SignIn;
        internal static bool Asked;
        static bool shownList;

        static void Asking(object request, Uri to)
        {
            if (to.AbsolutePath != "/api/1/auth/user" || setHeader == null)
                return;
            var s = SignIn;
            if (s != null)
                Asked = true;
            if (s != null)
                setHeader.Invoke(
                    request,
                    new object[] {
                        "Authorization",
                        "Basic " + Convert.ToBase64String(
                            System.Text.Encoding.UTF8.GetBytes(
                                Uri.EscapeDataString(s[0]) + ":" + Uri.EscapeDataString(s[1])))
                    });
            else if (!shownList && Settings.AskAccount.Value && Accounts.Here.Any())
                setHeader.Invoke(request, new object[] { "x-nebula-out", "1" });
            shownList = true;
        }

        internal static string Server
        {
            get
            {
                return new Uri(Rewriter.ApiRoot).Authority;
            }
        }

        internal static bool Install()
        {
            bool failClosed = true;
            try
            {
                var cat = MelonPreferences.CreateCategory("LegacyEndpoint");
                photonAddress = "127.0.0.1:" + cat.CreateEntry("PhotonPort", 5055).Value;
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
            photonAddress = photon;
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
            new HarmonyMethod(typeof(Endpoint).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));

        static void HookPhoton()
        {
            var peer = Type.GetType("ExitGames.Client.Photon.PhotonPeer, Photon-DotNet", true);
            var connect = peer.GetMethods(BindingFlags.Public | BindingFlags.Instance).Single(
                m => m.Name == "Connect" && m.GetParameters().Length == 5);
            Patcher.Patch(connect, Prefix(nameof(PhotonConnect)));
        }

        static void PhotonConnect(object __instance, ref string serverAddress, ref string proxyServerAddress)
        {
            serverAddress = photonAddress;
            try
            {
                Rpc.Connected(__instance);
            }
            catch (Exception)
            {
            }

            proxyServerAddress = string.Empty;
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
            uriType = requestUri.PropertyType;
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
                        Asking(__0, target);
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
