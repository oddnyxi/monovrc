// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Runtime.InteropServices;
using MelonLoader;
using MelonLoader.NativeUtils;

namespace Mono2025
{
    static unsafe class Fence
    {
        const int NotFound = 11001;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int Look(IntPtr name, IntPtr service, IntPtr hints, IntPtr result);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int LookEx(IntPtr name, IntPtr service, int space, IntPtr provider, IntPtr hints, IntPtr result,
            IntPtr timeout, IntPtr overlapped, IntPtr done, IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate IntPtr Old(IntPtr name);

        static NativeHook<Look> narrow, wide;
        static NativeHook<LookEx> wideEx;
        static NativeHook<Old> old;
        static readonly ConcurrentDictionary<string, bool> said = new ConcurrentDictionary<string, bool>();
        static readonly ConcurrentQueue<string> news = new ConcurrentQueue<string>();

        internal static void Install()
        {
            var lib = System.Runtime.InteropServices.NativeLibrary.Load("ws2_32.dll");
            narrow = Hook<Look>(lib, "getaddrinfo", Narrow);
            wide = Hook<Look>(lib, "GetAddrInfoW", Wide);
            wideEx = Hook<LookEx>(lib, "GetAddrInfoExW", WideEx);
            old = Hook<Old>(lib, "gethostbyname", ByName);

            if (Works("api.vrchat.cloud") || Works("example.com"))
                throw new InvalidOperationException("other servers can still be reached");
            if (!Works("localhost"))
                throw new InvalidOperationException("the fence blocks this computer too");
        }

        static bool Works(string host)
        {
            try
            {
                return Dns.GetHostAddresses(host).Length > 0;
            }
            catch (System.Net.Sockets.SocketException)
            {
                return false;
            }
        }

        static NativeHook<T> Hook<T>(IntPtr lib, string name, T with) where T : Delegate
        {
            GCHandle.Alloc(with);
            var hook = new NativeHook<T>(System.Runtime.InteropServices.NativeLibrary.GetExport(lib, name), Marshal.GetFunctionPointerForDelegate(with));
            hook.Attach();
            return hook;
        }

        static bool Open(string host)
        {
            if (host != null && IPAddress.TryParse(host, out _))
                return true;
            bool ok = Address.Allowed(host);
            if (!ok && said.TryAdd(host, true))
                news.Enqueue(host);
            return ok;
        }

        static int Narrow(IntPtr name, IntPtr service, IntPtr hints, IntPtr result) =>
            Open(Marshal.PtrToStringAnsi(name)) ? narrow.Trampoline(name, service, hints, result) : NotFound;

        static int Wide(IntPtr name, IntPtr service, IntPtr hints, IntPtr result) =>
            Open(Marshal.PtrToStringUni(name)) ? wide.Trampoline(name, service, hints, result) : NotFound;

        static int WideEx(IntPtr name, IntPtr service, int space, IntPtr provider, IntPtr hints, IntPtr result,
            IntPtr timeout, IntPtr overlapped, IntPtr done, IntPtr handle) =>
            Open(Marshal.PtrToStringUni(name))
                ? wideEx.Trampoline(name, service, space, provider, hints, result, timeout, overlapped, done, handle)
                : NotFound;

        static IntPtr ByName(IntPtr name) =>
            Open(Marshal.PtrToStringAnsi(name)) ? old.Trampoline(name) : IntPtr.Zero;

        internal static void Tick()
        {
            while (news.TryDequeue(out var host))
                if (Loader.Trace)
                    MelonLogger.Msg("[Fence] kept out: " + host);
        }
    }
}
