// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Reflection;
using ExitGames.Client.Photon;
using MelonLoader;
using UnhollowerBaseLib;

namespace MonoVRC
{
    static class PhotonLine
    {
        const byte RaiseEvent = 253, EventCode = 244, EventData = 245;

        static IntPtr send;
        static bool looked;

        internal static PhotonPeer Peer { get; private set; }

        internal static event Action Opened = delegate { };

        internal static void Connecting(object peer)
        {
            Peer = peer as PhotonPeer;
            Opened();
        }

        internal static bool Send(byte code, string text)
        {
            return Raise(code, (Il2CppSystem.String)text, SendOptions.SendReliable);
        }

        internal static bool Send(byte code, byte[] data, bool reliable)
        {
            var array = (Il2CppStructArray<byte>)data;
            bool sent = Raise(
                code, new Il2CppSystem.Object(array.Pointer),
                reliable ? SendOptions.SendReliable : SendOptions.SendUnreliable);
            GC.KeepAlive(array);
            return sent;
        }

        static bool Raise(byte code, Il2CppSystem.Object data, SendOptions options)
        {
            if (Peer == null)
                return false;
            var parameters = new ParameterDictionary();
            parameters.Add(EventCode, code);
            parameters.Add(EventData, data);
            return Operation(parameters, options);
        }

        static unsafe bool Operation(ParameterDictionary parameters, SendOptions options)
        {
            if (!looked)
            {
                looked = true;
                var field = typeof(PhotonPeer).GetField(
                    "NativeMethodInfoPtr_SendOperation_Public_Virtual_New_Boolean_Byte_ParameterDictionary_SendOptions_0",
                    BindingFlags.NonPublic | BindingFlags.Static);
                if (field != null)
                    send = (IntPtr)field.GetValue(null);
                if (send == IntPtr.Zero)
                    MelonLogger.Warning("Photon's own send wasn't found, so calls to the server may not arrive.");
            }

            if (send == IntPtr.Zero)
                return Peer.SendOperation(RaiseEvent, parameters, options);
            byte operation = RaiseEvent;
            var arguments = stackalloc void*[3];
            arguments[0] = &operation;
            arguments[1] = (void*)parameters.Pointer;
            arguments[2] = &options;
            var exception = IntPtr.Zero;
            var result = IL2CPP.il2cpp_runtime_invoke(send, Peer.Pointer, arguments, ref exception);
            Il2CppException.RaiseExceptionIfNecessary(exception);
            return *(bool*)IL2CPP.il2cpp_object_unbox(result);
        }
    }
}
