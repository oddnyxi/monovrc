// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppExitGames.Client.Photon;
using MelonLoader;

namespace Mono2025
{
    static class PhotonTrace
    {
        static readonly Dictionary<string, int> seen = new Dictionary<string, int>();

        internal static void Install(HarmonyLib.Harmony patcher)
        {
            void Hook(MethodInfo m, string before, string after = null) => patcher.Patch(m, before == null ? null : Mine(before), after == null ? null : Mine(after));
            if (Environment.GetCommandLineArgs().Contains("--mono-map"))
                Map();
            var peer = typeof(PeerBase);
            Hook(typeof(PhotonPeer).GetMethods().Single(m => m.Name == "SendOperation" && m.GetParameters()[1].ParameterType == typeof(ParameterDictionary)), null, nameof(Sent));
            Hook(typeof(PhotonPeer).GetMethods().Single(m => m.Name == "SendOperation" && m.GetParameters()[1].ParameterType != typeof(ParameterDictionary)), null, nameof(SentOld));
            Hook(peer.GetMethod("EnqueueStatusCallback"), nameof(Status));
            Hook(peer.GetMethod("EnqueueDebugReturn"), nameof(Debug));
            var connect = typeof(PhotonPeer).GetMethods().Single(m => m.Name == "Connect" && m.GetParameters().Length == 5);
            Hook(connect, nameof(Connecting), nameof(ConnectDone));
            Hook(typeof(EnetPeer).GetMethod("Connect"), null, nameof(EnetDone));
            Hook(typeof(PhotonPeer).GetMethod("Disconnect"), nameof(Leaving));
            Hook(typeof(PhotonPeer).GetMethod("InitPayloadEncryption"), nameof(Payload));
            Hook(typeof(PhotonPeer).GetMethod("InitDatagramEncryption"), nameof(Datagram));
            Hook(typeof(PhotonPeer).GetMethod("EstablishEncryption"), null, nameof(Encrypting));
            Hook(peer.GetMethod("DeriveSharedKey"), null, nameof(Derived));
            Hook(typeof(EnetPeer).GetMethod("SendData"), nameof(Out));
            Hook(typeof(EnetPeer).GetMethod("ReceiveIncomingCommands"), nameof(In));
            Hook(peer.GetMethod("DeserializeMessageAndCallback"), nameof(Message));
        }

        static unsafe void Map()
        {
            long at = System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>().First(m => m.ModuleName == "GameAssembly.dll").BaseAddress.ToInt64();
            var wanted = Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith("--mono-types="))?.Substring(13).Split(',') ?? new string[0];
            var ready = (delegate* unmanaged[Cdecl]<long, void>)(at + 0x80bb80);
            foreach (var w in wanted)
            {
                long slot = at + Convert.ToInt64(w, 16);
                ready(slot);
                var type = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_type(*(IntPtr*)slot);
                MelonLogger.Msg("[Type] " + w + " = " + System.Runtime.InteropServices.Marshal.PtrToStringAnsi(Il2CppInterop.Runtime.IL2CPP.il2cpp_type_get_name(type)));
            }
            var types = typeof(PhotonPeer).Assembly.GetTypes().Concat(new[] { typeof(Il2Cpp.PhotonPeer1PublicObInCoInOb2ByInPrCoUnique), typeof(Il2Cpp.PhotonPeerPublicSePoSe1PaTyUnique) });
            using var to = new System.IO.StreamWriter(System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "map.txt"));
            foreach (var t in types.Where(t => !t.ContainsGenericParameters))
                foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    try
                    {
                        var f = Il2CppInterop.Common.Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
                        var info = f == null ? IntPtr.Zero : (IntPtr)f.GetValue(null);
                        if (info != IntPtr.Zero)
                            to.WriteLine((*(long*)info - at).ToString("x") + " " + t.Name + "." + m.Name);
                    }
                    catch (Exception)
                    {
                    }
        }

        static HarmonyMethod Mine(string name) => new HarmonyMethod(typeof(PhotonTrace).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));

        static void Say(string kind, string text, int most = 40)
        {
            lock (seen)
            {
                seen.TryGetValue(kind, out int n);
                seen[kind] = n + 1;
                if (n < most)
                    MelonLogger.Msg("[Photon] " + kind + " " + text);
            }
        }

        static void Sent(PhotonPeer __instance, byte __0, ParameterDictionary __1, SendOptions __2, bool __result) =>
            Say("sends", __0 + " (" + (__1 == null ? 0 : __1.Count) + " fields" + (__2.Encrypt ? ", encrypted" : "") + ") " + (__result ? "ok" : "NOT SENT") + ", encryption " + __instance.IsEncryptionAvailable + ", state " + __instance.PeerState);

        static void SentOld(PhotonPeer __instance, byte __0, SendOptions __2, bool __result) =>
            Say("sends (old way)", __0 + " channel " + __2.Channel + " of " + __instance.ChannelCount + (__2.Encrypt ? ", encrypted" : "") + " " + (__result ? "ok" : "NOT SENT") + ", encryption " + __instance.IsEncryptionAvailable + ", state " + __instance.PeerState + ", over " + __instance.UsedProtocol);

        static void Connecting(PhotonPeer __instance, string __0, string __1, string __2)
        {
            lock (seen)
                seen.Clear();
            Say("connect", "asked for " + __0 + ", app " + __2 + ", state " + __instance.PeerState + ", over " + __instance.TransportProtocol + ", checksum " + __instance.CrcEnabled + ", socket " + (__instance.SocketImplementation == null ? "none" : __instance.SocketImplementation.Name) + ", encryptor " + (__instance.Encryptor != null));
        }

        static void ConnectDone(bool __result) => Say("connect", "result " + __result);
        static void EnetDone(bool __result) => Say("connect", "udp result " + __result);
        static void Leaving(PhotonPeer __instance) => Say("leaves", __instance.ServerAddress);
        static void Payload(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> __0) => Say("contents scrambled with", (__0?.Length ?? 0) + " byte key");
        static void Datagram(bool __2, bool __3) => Say("packets scrambled", "random " + __2 + ", gcm " + __3);

        static void Status(StatusCode __0) => Say("status", __0.ToString());
        static void Debug(DebugLevel __0, string __1) => Say("says", __0 + ": " + __1);
        static void Encrypting(PhotonPeer __instance, bool __result) => Say("asks for encryption", __result + ", async " + PhotonPeer.AsyncKeyExchange + ", encryptor " + (__instance.PayloadEncryptorType == null ? "none" : __instance.PayloadEncryptorType.Name));
        static void Derived(PeerBase __instance, OperationResponse __0) => Say("key answer", "code " + __0.ReturnCode + ", encryption now " + __instance.isEncryptionAvailable);
        static string Head(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> b, int n) =>
            n + " bytes: " + string.Join(" ", Enumerable.Range(0, Math.Min(16, Math.Min(n, b.Length))).Select(i => b[i].ToString("x2")));

        static void Out(PeerBase __instance, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> __0, int __1) => Say("datagram out", Head(__0, __1) + " | " + __instance.peerConnectionState + (__instance.photonPeer.CrcEnabled ? ", checksum" : ""), 8);
        static void In(PeerBase __instance, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> __0, int __1) => Say("datagram in", Head(__0, __1) + " | " + __instance.peerConnectionState, 8);

        static void Message(StreamBuffer __0)
        {
            var b = __0.GetBuffer();
            Say("message in", __0.Length + " bytes, " + string.Join(" ", Enumerable.Range(0, Math.Min(4, __0.Length)).Select(i => b[i].ToString("x2"))));
        }
    }
}
