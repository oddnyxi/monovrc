// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppBestHTTP;
using Il2CppExitGames.Client.Photon;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppTransmtn;
using Il2CppVRC.Core;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine.Networking;
using RoomPeer = Il2Cpp.PhotonPeerPublicSePoSe1PaTyUnique;
using RoomPlayer = Il2Cpp.ObjectPublicObInBoObStBoHaStInHaUnique;
using GamePeer = Il2Cpp.PhotonPeer1PublicObInCoInOb2ByInPrCoUnique;
using RoomClient = Il2Cpp.ObjectPublicIPhotonPeerListenerObStNuStOb1CoObBoDiUnique;
using SignInMode = Il2Cpp.EnumPublicSealedvaAu4vAuAuUnique;
using ScrambleMode = Il2Cpp.EnumPublicSealedvaPaDa3vUnique;
using LiveSocket = Il2CppWebSocketSharp.WebSocket;
using Certificate2 = Il2CppSystem.Security.Cryptography.X509Certificates.X509Certificate;
using Chain = Il2CppSystem.Security.Cryptography.X509Certificates.X509Chain;
using Structure = Il2CppBestHTTP.SecureProtocol.Org.BouncyCastle.Asn1.X509.X509CertificateStructure;

namespace Mono2025
{
    static class Server
    {
        static void Told(ApiModel __instance, ref string __1, bool __result)
        {
            if (!__result || !string.IsNullOrEmpty(__1))
                MelonLogger.Msg("[Answer] " + __instance.GetIl2CppType().Name + ": " + __result + " " + __1);
        }

        static void LiveClosing(Il2CppWebSocketSharp.CloseEventArgs __0, bool __1, bool __2, bool __3) =>
            MelonLogger.Msg("[Live] closing: code " + __0?._code + " \"" + __0?._reason + "\", send " + __1 + ", wait " + __2 + ", from the server " + __3);

        static void LiveAnswer(Il2CppWebSocketSharp.HttpResponse __0) => MelonLogger.Msg("[Live] answered " + __0?._code + " " + __0?._reason);

        static void LiveShut(MethodBase __originalMethod) =>
            MelonLogger.Msg("[Live] the game calls " + __originalMethod.Name);

        static void LiveTrouble(string __0, Il2CppSystem.Exception __1)
        {
            MelonLogger.Msg("[Live] trouble: " + __0 + " " + __1?.ToString().Split('\n')[0]);
        }

        static bool saidWeb, saidPhoton, saidCertificate, saidLive;

        internal static void Install(HarmonyLib.Harmony patcher)
        {
            Read(Path.Combine(MelonEnvironment.UserDataDirectory, "LegacyEndpoint.txt"));
            Fence.Install();
            Local.Start();
            var one = new[] { typeof(HTTPRequest) };
            Before(patcher, typeof(HTTPManager).GetMethod("SendRequest", one), nameof(Web));
            Before(patcher, typeof(HTTPManager).GetMethod("SendRequestImpl", one), nameof(Web));
            Before(patcher, typeof(UnityWebRequest).GetProperty("url").GetSetMethod(), nameof(UnityWeb));
            Before(patcher, typeof(PhotonPeer).GetMethods().Single(m => m.Name == "Connect" && m.GetParameters().Length == 5), nameof(Photon));
            Before(patcher, typeof(ApiCertificateVerifier).GetMethod("IsValid"), nameof(Good));
            Before(patcher, typeof(Router).GetMethod("ProcessItem"), nameof(Live));
            Before(patcher, typeof(LiveSocket).GetMethod("connect"), nameof(LiveConnect));
            var signIns = typeof(RoomPeer).GetMethods().Where(m => m.ReturnType == typeof(bool) && m.GetParameters().Length == 6
                && m.GetParameters()[5].ParameterType == typeof(ConnectionProtocol)).ToList();
            foreach (var m in signIns)
                patcher.Patch(m, new HarmonyMethod(typeof(Server).GetMethod(nameof(SignIn), BindingFlags.NonPublic | BindingFlags.Static)),
                    new HarmonyMethod(typeof(Server).GetMethod(nameof(SignedIn), BindingFlags.NonPublic | BindingFlags.Static)));
            if (signIns.Count == 0)
                throw new MissingMethodException("Photon's sign-in");
            Before(patcher, typeof(GamePeer).GetMethod("Method_Public_Void_Object_PDM_0"), nameof(Limits));
            Before(patcher, typeof(RoomPlayer).GetMethod("Method_Internal_Boolean_0"), nameof(NickName));
            var sends = typeof(GamePeer).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.ReturnType == typeof(bool) && m.GetParameters().LastOrDefault()?.ParameterType == typeof(SendOptions)).ToList();
            foreach (var m in sends)
                Before(patcher, m, nameof(Connected));
            if (Loader.Trace)
                Loader.Part("Photon trace", () => PhotonTrace.Install(patcher));
            if (Loader.Trace)
                Before(patcher, typeof(LiveSocket).GetMethods().First(m => m.Name == "close" && m.GetParameters().Length == 4), nameof(LiveClosing));
                Before(patcher, typeof(LiveSocket).GetMethod("checkHandshakeResponse"), nameof(LiveAnswer));
                foreach (var m in typeof(LiveSocket).GetMethods().Where(m => m.Name == "Close" || m.Name == "CloseAsync"))
                    Before(patcher, m, nameof(LiveShut));
                foreach (var m in typeof(LiveSocket).GetMethods().Where(m => (m.Name == "error" || m.Name == "fatal") && m.GetParameters()[1].ParameterType == typeof(Il2CppSystem.Exception)))
                    Before(patcher, m, nameof(LiveTrouble));
            if (Loader.Trace)
                foreach (var m in typeof(ApiModel).GetMethods().Where(m => m.Name == "SetApiFieldsFromJson" && m.GetParameters().Length == 2))
                    patcher.Patch(m, null, new HarmonyMethod(typeof(Server).GetMethod(nameof(Told), BindingFlags.NonPublic | BindingFlags.Static)));
            MelonLogger.Msg("Only your own server: " + new Uri(Address.Api).Host);
        }

        static void Before(HarmonyLib.Harmony patcher, MethodInfo method, string with)
        {
            if (method == null)
                throw new MissingMethodException("nothing to hook for " + with);
            patcher.Patch(method, new HarmonyMethod(typeof(Server).GetMethod(with, BindingFlags.NonPublic | BindingFlags.Static)));
        }

        static void Read(string file)
        {
            string api = null, photon = null;
            foreach (var line in File.ReadAllLines(file))
            {
                int i = line.IndexOf('=');
                if (i < 0 || line.TrimStart().StartsWith("#"))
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

        static bool Web(HTTPRequest __0)
        {
            try
            {
                string from = __0.Uri.AbsoluteUri, to = Address.Turn(from);
                if (__0.MethodType == HTTPMethods.Post && new Uri(to).AbsolutePath == "/api/1/instances")
                    to = NewInstance(__0) ?? to;
                to = Local.For(__0.MethodType.ToString().ToUpperInvariant(), to) ?? to;
                if (Local.IsHere(to))
                {
                    Local.Key = ApiCredentials.GetAuthToken();
                    Local.Me = APIUser.CurrentUser?.id;
                }

                if (to != from)
                {
                    __0.Uri = new Il2CppSystem.Uri(to);
                    var uri = new Uri(to);
                    __0.SetHeader("Host", uri.IsDefaultPort ? uri.Host : uri.Authority);
                }

                if (!saidWeb)
                    MelonLogger.Msg("First web request goes to your server.");
                saidWeb = true;
                return true;
            }
            catch (Exception e)
            {
                MelonLogger.Error("A web request was stopped: " + e.GetType().Name);
                return false;
            }
        }

        static string NewInstance(HTTPRequest request)
        {
            byte[] body = request.RawData;
            if (body == null)
                return null;
            using var all = System.Text.Json.JsonDocument.Parse(body);
            string Get(string key) => all.RootElement.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
            if (Loader.Trace)
                MelonLogger.Msg("[Room] make one: " + string.Join(" ", all.RootElement.EnumerateObject().Select(x => x.Name)) + ", type " + Get("type"));
            string world = Get("worldId"), type = Get("type"), owner = Get("ownerId");
            if (world == null)
                return null;
            var name = new Random().Next(10000, 100000).ToString();
            if (owner != null && (type == "hidden" || type == "friends" || type == "private"))
                name += "~" + type + "(" + owner + ")";
            if (all.RootElement.TryGetProperty("canRequestInvite", out var ask) && ask.ValueKind == System.Text.Json.JsonValueKind.True)
                name += "~canRequestInvite";
            name += "~region(" + (Get("region") ?? "us") + ")";
            request.MethodType = HTTPMethods.Get;
            request.RawData = null;
            return Local.Instance(world + ":" + name);
        }

        static bool LiveConnect(LiveSocket __instance, ref bool __result)
        {
            var uri = __instance._uri;
            string from = uri.AbsoluteUri, to = Address.Turn(from);
            if (Loader.Trace)
                MelonLogger.Msg("[Live] " + from.Split('?')[0] + " becomes " + to.Split('?')[0]);
            if (to == Address.Nowhere)
                return __result = false;
            if (__instance._secure && string.IsNullOrEmpty(new Uri(to).Query) && !string.IsNullOrEmpty(Local.Key))
                to += "?authToken=" + Local.Key;
            if (to != from)
                __instance._uri = new Il2CppSystem.Uri(to);
            if (__instance._secure)
                __instance.SslConfiguration._host = new Uri(to).Host;
            if (__instance._secure)
                __instance.SslConfiguration.ServerCertificateValidationCallback = check ??=
                    (Il2CppSystem.Net.Security.RemoteCertificateValidationCallback)(Func<Il2CppSystem.Object, Certificate2, Chain, Il2CppSystem.Net.Security.SslPolicyErrors, bool>)LiveGood;
            return true;
        }

        static Il2CppSystem.Net.Security.RemoteCertificateValidationCallback check;

        static bool LiveGood(Il2CppSystem.Object sender, Certificate2 certificate, Chain chain, Il2CppSystem.Net.Security.SslPolicyErrors errors)
        {
            try
            {
                var all = new System.Collections.Generic.List<byte[]> { certificate.GetRawCertData() };
                if (chain != null)
                    for (int i = 0; i < chain.ChainElements.Count; i++)
                        all.Add(chain.ChainElements[i].Certificate.GetRawCertData());
                int wrong = Certificate.Check(new Uri(Address.Api).Host, all.ToArray());
                if (wrong != 0 || Loader.Trace)
                    MelonLogger.Msg("[Live] certificate " + (wrong == 0 ? "is good" : "is refused: 0x" + wrong.ToString("X8")) + ", " + all.Count + " parts");
                return wrong == 0;
            }
            catch (Exception e)
            {
                MelonLogger.Error("The live connection's certificate couldn't be checked: " + e.Message);
                return false;
            }
        }

        static void UnityWeb(ref string __0)
        {
            __0 = Address.Turn(__0);
        }

        static void Photon(PhotonPeer __instance, ref string __0, ref string __1)
        {
            __instance.TransportProtocol = ConnectionProtocol.Udp;
            __instance.crcEnabled = false;
            var client = __instance.Listener?.TryCast<RoomClient>();
            if (client != null)
                client.field_Public_EnumPublicSealedvaAu4vAuAuUnique_0 = SignInMode.Auth;
            else if (!saidPhoton)
                MelonLogger.Warning("The game's Photon client isn't where it should be; joining rooms may not work.");
            __0 = Address.Photon;
            __1 = "";
            if (!saidPhoton)
                MelonLogger.Msg("First Photon connection goes to your server.");
            saidPhoton = true;
        }

        static void SignIn(ref ScrambleMode __4, ref ConnectionProtocol __5)
        {
            if (Loader.Trace)
                MelonLogger.Msg("[Photon] sign-in wanted mode " + (int)__4 + " over " + __5);
            __4 = 0;
            __5 = ConnectionProtocol.Udp;
        }

        static void Connected(GamePeer __instance)
        {
            if (__instance.field_Internal_StatusCode_0 == StatusCode.EncryptionEstablished)
                __instance.field_Internal_StatusCode_0 = StatusCode.Connect;
        }

        static bool Limits(GamePeer __instance, Il2CppSystem.Object __0)
        {
            var plain = __0?.TryCast<Il2CppSystem.Collections.Generic.Dictionary<byte, int>>();
            if (plain == null)
                return true;
            var kept = __instance.field_Public_ConcurrentDictionary_2_Byte_Int32_0;
            Step("limits: " + plain.Count + " sent, " + kept.Count + " known, on " + __instance.field_Private_Boolean_0);
            for (int code = 0; code < 256; code++)
                if (plain.ContainsKey((byte)code))
                    kept[(byte)code] = plain[(byte)code];
            __instance.field_Private_Boolean_0 = true;
            Step("limits: " + kept.Count + " kept");
            return false;
        }

        static bool NickName(ref bool __result)
        {
            __result = true;
            return false;
        }

        static void Step(string what)
        {
            if (Loader.Trace)
                MelonLogger.Msg("[Photon] " + what);
        }

        static void SignedIn(bool __result)
        {
            if (Loader.Trace || !__result)
                MelonLogger.Msg("[Photon] sign-in " + (__result ? "sent" : "NOT sent"));
        }

        static bool Good(Il2CppSystem.Uri __0, Il2CppReferenceArray<Structure> __1, ref bool __result)
        {
            __result = false;
            try
            {
                string host = __0.Host;
                if (!string.Equals(host, new Uri(Address.Api).Host, StringComparison.OrdinalIgnoreCase))
                {
                    MelonLogger.Error("A certificate for another server was refused.");
                    return false;
                }

                var all = new byte[__1.Length][];
                for (int i = 0; i < all.Length; i++)
                    all[i] = __1[i].GetDerEncoded();
                int wrong = Certificate.Check(host, all);
                __result = wrong == 0;
                if (!saidCertificate || !__result)
                    MelonLogger.Msg(__result ? "Your server's certificate is good." : "Windows refuses the server's certificate: 0x" + wrong.ToString("X8"));
                saidCertificate = true;
            }
            catch (Exception e)
            {
                MelonLogger.Error("The server's certificate couldn't be checked: " + e.Message);
            }

            return false;
        }

        static bool Live(string __0)
        {
            string type = null, content = null;
            try
            {
                using var all = System.Text.Json.JsonDocument.Parse(__0);
                if (all.RootElement.TryGetProperty("type", out var t))
                    type = t.GetString();
                if (all.RootElement.TryGetProperty("content", out var c))
                    content = c.ValueKind == System.Text.Json.JsonValueKind.String ? c.GetString() : c.GetRawText();
                if (Loader.Trace)
                    MelonLogger.Msg("[Live] " + (type ?? "no type") + ", fields: "
                        + string.Join(" ", all.RootElement.EnumerateObject().Select(x => x.Name))
                        + (all.RootElement.TryGetProperty("err", out var err) ? ", error: " + err : ""));
            }
            catch (Exception e)
            {
                MelonLogger.Warning("A live message can't be read: " + e.GetType().Name);
            }

            if (!saidLive && type != null)
                MelonLogger.Msg("The live connection works.");
            saidLive |= type != null;
            return type != null && content != null;
        }
    }
}
