// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using ExitGames.Client.Photon;
using HarmonyLib;
using MelonLoader;

namespace Mono2018
{
    static class Server
    {
        static HarmonyLib.Harmony patcher;

        internal static bool Install(HarmonyLib.Harmony with)
        {
            patcher = with;
            bool ok = Try("Your server's address", Read);
            ok &= Try("Names of other servers", Names);
            ok &= Try("API", Web);
            ok &= Try("Photon", Realtime);
            ok &= Try("Pictures and files", Unity);
            ok &= Try("Other programs", Programs);
            ok &= Try("Block and mute list", Lists);
            return ok;
        }

        static bool late;

        static void InstallLate()
        {
            if (late)
                return;
            late = true;
            bool ok = Try("Worlds and avatars", Opened);
            ok &= Try("Home world of 2018", Home);
            ok &= Try("Videos", Videos);
            ok &= Try("Voice only through your server", () => Room.Voice(BeforeIn));
            Try("Players' names", () => Room.Profiles(BeforeIn));
            Try("What the server says", () => Room.Install(BeforeIn));
            Try("Menu hooks", () => Runner.Install(BeforeIn));
            if (Trace.On)
                Try("Counting messages", () => Trace.Install(BeforeIn));
            if (!ok)
                Loader.Stop();
        }

        static bool Try(string what, Action a)
        {
            try
            {
                a();
                MelonLogger.Msg(what + ": ready.");
                return true;
            }
            catch (Exception e)
            {
                MelonLogger.Error(what + ": FAILED. " + e);
                return false;
            }
        }

        static void Read()
        {
            string file = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "LegacyEndpoint.txt");
            string api = null, photon = null;
            foreach (var line in File.ReadAllLines(file))
            {
                int i = line.IndexOf('=');
                if (i < 0)
                    continue;
                var key = line.Substring(0, i).Trim().ToLowerInvariant();
                if (key == "api")
                    api = Address.CleanApi(line.Substring(i + 1));
                else if (key == "photon")
                    photon = Address.CleanPhoton(line.Substring(i + 1));
            }

            if (api == null || photon == null)
                throw new FormatException("LegacyEndpoint.txt needs an api= and a photon= line");
            Address.Api = api;
            Address.Photon = photon;
        }

        static void Before(MethodBase m, string mine)
        {
            BeforeIn(m, typeof(Server), mine);
        }

        static void BeforeIn(MethodBase m, Type where, string mine)
        {
            if (m == null)
                throw new MissingMethodException("for " + mine);
            patcher.Patch(m, new HarmonyMethod(where.GetMethod(mine, BindingFlags.NonPublic | BindingFlags.Static)));
        }

        static void Names()
        {
            foreach (var n in new[] { "GetHostAddresses", "GetHostEntry", "GetHostByName", "Resolve" })
                Before(typeof(Dns).GetMethod(n, new[] { typeof(string) }), "Look");
        }

        static void Look(string __0)
        {
            IPAddress number;
            if (Address.Allowed(__0) || IPAddress.TryParse(__0, out number) && (IPAddress.IsLoopback(number) || Yours(number)))
                return;
            Said("blocked " + __0);
            throw new SocketException(11001);
        }

        static bool Yours(IPAddress number)
        {
            try
            {
                return Dns.GetHostAddresses(Address.Photon.Substring(0, Address.Photon.LastIndexOf(':'))).Contains(number);
            }
            catch (SocketException)
            {
                return false;
            }
        }

        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        sealed class Library
        {
            internal Type Request;
            internal PropertyInfo Uri;

            internal Library(string space, string file)
            {
                Request = Type.GetType(space + ".HTTPRequest, " + file, true);
                Uri = Request.GetProperty("Uri", Any);
            }

            internal ConstructorInfo Made
            {
                get
                {
                    var c = Request.GetConstructors(Any).OrderByDescending(x => x.GetParameters().Length).First();
                    if (c.GetParameters()[0].ParameterType != typeof(Uri))
                        throw new MissingMethodException("web requests are made differently");
                    return c;
                }
            }

            internal MethodInfo Moved
            {
                get { return Request.GetMethod("set_RedirectUri", Any); }
            }
        }

        static Library api, other;
        static PropertyInfo method, response, state, failure, status;

        static void Web()
        {
            api = new Library("VRC.Core.BestHTTP", "VRCCore-Standalone");
            method = api.Request.GetProperty("MethodType", Any);
            response = api.Request.GetProperty("Response", Any);
            state = api.Request.GetProperty("State", Any);
            failure = api.Request.GetProperty("Exception", Any);
            status = response.PropertyType.GetProperty("StatusCode", Any);
            if (method == null || state == null || failure == null || status == null)
                throw new MissingMemberException("the web library looks different");

            var always = Type.GetType("Org.BouncyCastle.Crypto.Tls.AlwaysValidVerifyer, VRCCore-Standalone", true);
            Before(always.GetMethod("IsValid", Any), "Valid");
            Before(api.Request.GetMethod("get_CustomCertificateVerifyer", Any), "NoOther");
            Before(api.Request.GetMethod("get_UseAlternateSSL", Any), "OwnEncryption");
            Before(api.Request.GetMethod("CallCallback", Any), "Answer");
            Before(api.Made, "Send");
            Before(api.Moved, "Send");

            other = new Library("BestHTTP", "Assembly-CSharp");
            var verifier = other.Request.GetProperty("CustomCertificateVerifyer", Any).PropertyType;
            var checks = other.Request.Assembly.GetTypes().Where(t => t.IsClass && verifier.IsAssignableFrom(t))
                .SelectMany(t => t.GetMethods(Any | BindingFlags.DeclaredOnly)).Where(m => m.ReturnType == typeof(bool)
                    && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(Uri)).ToArray();
            if (checks.Length == 0)
                throw new MissingMethodException("the second library's certificate check");
            foreach (var m in checks)
                Before(m, "Valid");
            Before(other.Request.GetMethod("get_CustomCertificateVerifyer", Any), "NoOther");
            Before(other.Request.GetMethod("get_UseAlternateSSL", Any), "OwnEncryption");
            Before(other.Made, "Send");
            Before(other.Moved, "Send");
        }

        static byte[] Bytes(object certificate)
        {
            foreach (var m in certificate.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(
                m => m.ReturnType == typeof(byte[]) && m.GetParameters().Length == 0))
            {
                try
                {
                    var b = (byte[])m.Invoke(certificate, null);
                    if (b != null && b.Length > 0 && new System.Security.Cryptography.X509Certificates.X509Certificate(b).GetRawCertData().Length > 0)
                        return b;
                }
                catch (Exception)
                {
                }
            }

            throw new FormatException("unreadable");
        }

        static bool Valid(Uri __0, object __1, ref bool __result)
        {
            int bad = -1;
            try
            {
                var certs = ((Array)__1).Cast<object>().Select(
                    c => Bytes(c)).ToArray();
                bad = Certificate.Check(__0.Host, certs);
            }
            catch (Exception e)
            {
                MelonLogger.Error("The certificate couldn't be checked: " + e.Message);
            }

            __result = bad == 0;
            if (bad != 0)
                MelonLogger.Error("The certificate of " + __0.Host + " isn't good (" + bad.ToString("x8") + "). Nothing was sent.");
            return false;
        }

        static bool NoOther(ref object __result)
        {
            __result = null;
            return false;
        }

        static bool OwnEncryption(ref bool __result)
        {
            __result = true;
            return false;
        }

        static void Send(ref Uri __0)
        {
            InstallLate();
            if (__0 == null || __0.IsFile)
                return;
            var to = Address.Turn(__0.AbsoluteUri);
            if (to == __0.AbsoluteUri)
                return;
            if (to == Address.Nowhere)
                Said("blocked " + __0.Host);
            __0 = new Uri(to);
        }

        static void Answer(object __instance)
        {
            var r = response.GetValue(__instance, null);
            var e = (Exception)failure.GetValue(__instance, null);
            var how = r != null ? status.GetValue(r, null).ToString()
                : state.GetValue(__instance, null) + (e == null ? "" : ", " + e.Message);
            MelonLogger.Msg("[API] " + method.GetValue(__instance, null) + " "
                + ((Uri)api.Uri.GetValue(__instance, null)).AbsolutePath + " -> " + how);
        }

        static void Realtime()
        {
            foreach (var m in typeof(PhotonPeer).GetMethods().Where(x => x.Name == "Connect"))
                Before(m, "Connect");
        }

        static void Connect(ref string __0)
        {
            if (__0 != Address.Photon)
                MelonLogger.Msg("[Photon] " + __0 + " -> your server");
            __0 = Address.Photon;
        }

        static void Unity()
        {
            Before(typeof(UnityEngine.Networking.UnityWebRequest).Assembly.GetType("UnityEngineInternal.WebRequestUtils", true).GetMethod(
                "MakeInitialUrl", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static), "Fetch");
        }

        static void Fetch(ref string __0)
        {
            var to = Address.Turn(__0);
            if (to == Address.Nowhere)
                Said("blocked " + new Uri(__0).Host);
            __0 = to;
        }

        static void Programs()
        {
            Before(typeof(System.Diagnostics.Process).GetMethod("Start", Type.EmptyTypes), "Start");
            Before(typeof(System.Diagnostics.Process).GetMethod("Start", new[] { typeof(System.Diagnostics.ProcessStartInfo) }), "StartWith");
        }

        static void Start(System.Diagnostics.Process __instance)
        {
            StartWith(__instance.StartInfo);
        }

        static void StartWith(System.Diagnostics.ProcessStartInfo __0)
        {
            if (__0 == null || __0.FileName == null || __0.FileName.IndexOf("youtube-dl", StringComparison.OrdinalIgnoreCase) < 0)
                return;
            Said("blocked a video, it would have asked another website");
            __0.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            __0.Arguments = "/c exit 1";
        }

        static void Videos()
        {
            var player = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("RenderHeads.Media.AVProVideo.MediaPlayer")).First(t => t != null);
            Before(player.GetMethods(Any).Single(m => m.Name == "OpenVideoFromFile" && m.GetParameters().Length == 3
                && m.GetParameters()[1].ParameterType == typeof(string)), "Play");
        }

        static void Play(ref string __1)
        {
            if (string.IsNullOrEmpty(__1) || __1.IndexOf("://", StringComparison.Ordinal) < 0)
                return;
            __1 = Address.Turn(__1);
            if (__1 == Address.Nowhere)
                Said("blocked a video from another website");
        }

        const string OfficialHome = "wrld_4432ea9b-729c-46e3-8eaf-846aa0a37fdd";
        const string IncludedHome = "wrld_a0ad5ad3-2b2c-4a77-8220-d372d299b412";
        const string HomeFile = "Worlds/" + IncludedHome + "_v19_u2017.4.15f1.vrcw";

        static void Home()
        {
            if (!File.Exists(Path.Combine(MelonLoader.Utils.MelonEnvironment.UnityGameDataDirectory, "StreamingAssets/" + HomeFile)))
                throw new FileNotFoundException(HomeFile);
            var type = Type.GetType("AssetBundleDownloadManager, Assembly-CSharp", true);
            Before(type.GetMethods(Any).Single(m => m.Name == "DownloadAssetBundle"
                && m.GetParameters()[0].ParameterType == typeof(VRC.Core.ApiWorld)), "Load");
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Named;
        }

        static void Named(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var p in root.GetComponentsInChildren<VRC.Core.PipelineManager>(true))
                    if (p.blueprintId == IncludedHome)
                        p.blueprintId = OfficialHome;
        }

        static void Load(VRC.Core.ApiWorld __0)
        {
            if (__0 == null || __0.id != OfficialHome)
                return;
            __0.assetUrl = "streaming:///" + HomeFile;
            Said("the home world comes from the game's own files");
        }

        static void Lists()
        {
            Before(typeof(VRC.Core.ApiPlayerModeration).GetMethod("WriteField", Any), "Entry");
        }

        static void Entry(string __0, ref object __1)
        {
            var kind = __1 as string;
            if (kind == null || __0 == null || !__0.EndsWith("type", StringComparison.OrdinalIgnoreCase)
                || Enum.GetNames(typeof(VRC.Core.ApiPlayerModeration.ModerationType)).Any(n => n.Equals(kind, StringComparison.OrdinalIgnoreCase)))
                return;
            Said("skipped a moderation of the unknown kind " + kind);
            __1 = "None";
        }

        static void Opened()
        {
            Before(typeof(UnityEngine.AssetBundle).GetMethod("LoadFromMemoryAsync", new[] { typeof(byte[]) }), "Open");
        }

        static void Open(ref byte[] __0)
        {
            var version = Bundles.MadeWith(__0);
            if (!Bundles.TooNew(version))
            {
                MelonLogger.Msg("[Files] opening one made with Unity " + (version ?? "(unknown)"));
                return;
            }

            MelonLogger.Warning("[Files] turned one away: it was made with Unity " + version
                + ", and this game only opens those from Unity 2017 or older.");
            __0 = new byte[64];
        }

        static readonly System.Collections.Generic.Dictionary<string, bool> told = new System.Collections.Generic.Dictionary<string, bool>();

        static void Said(string s)
        {
            lock (told)
            {
                if (told.ContainsKey(s) || told.Count > 500)
                    return;
                told[s] = true;
            }

            MelonLogger.Msg("[Net] " + s);
        }
    }
}
