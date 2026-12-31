// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Security;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using MelonLoader;

namespace Nebula
{
    static class Trust
    {
        const uint Der = 1;
        static readonly HashSet<string> said = new HashSet<string>();

        [StructLayout(LayoutKind.Sequential)]
        struct Usage
        {
            public uint count;
            public IntPtr names;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ChainAsk
        {
            public uint size, type;
            public Usage usage;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Ssl
        {
            public uint size, side, ignore;
            public IntPtr host;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Ask
        {
            public uint size, flags;
            public IntPtr extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Answer
        {
            public uint size, error;
            public int chain, element;
            public IntPtr extra;
        }

        [DllImport("crypt32.dll")]
        static extern IntPtr CertOpenStore(IntPtr kind, uint coding, IntPtr zero, uint flags, IntPtr more);

        [DllImport("crypt32.dll")]
        static extern bool CertCloseStore(IntPtr store, uint flags);

        [DllImport("crypt32.dll")]
        static extern bool CertAddEncodedCertificateToStore(
            IntPtr store, uint coding, byte[] cert, int size, uint how, IntPtr none);

        [DllImport("crypt32.dll")]
        static extern IntPtr CertCreateCertificateContext(uint coding, byte[] cert, int size);

        [DllImport("crypt32.dll")]
        static extern bool CertFreeCertificateContext(IntPtr cert);

        [DllImport("crypt32.dll")]
        static extern bool CertGetCertificateChain(
            IntPtr engine, IntPtr cert, IntPtr time, IntPtr store, ref ChainAsk ask, uint flags, IntPtr zero,
            out IntPtr chain);

        [DllImport("crypt32.dll")]
        static extern void CertFreeCertificateChain(IntPtr chain);

        [DllImport("crypt32.dll")]
        static extern bool CertVerifyCertificateChainPolicy(
            IntPtr policy, IntPtr chain, ref Ask ask, ref Answer answer);

        internal static void Install()
        {
            ServicePointManager.ServerCertificateValidationCallback = Check;
        }

        static bool Check(object sender, X509Certificate cert, X509Chain chain, SslPolicyErrors errors)
        {
            if (cert == null)
                return false;
            string host = null;
            var q = sender as HttpWebRequest;
            if (q != null)
                host = q.Address.Host;
            else
                host = sender as string;
            var s = sender as SslStream;
            if (s != null)
                foreach (var n in new[] { "InternalTargetHost", "TargetHost" })
                {
                    var p = typeof(SslStream).GetProperty(
                        n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (p != null)
                        host = p.GetValue(s, null) as string;
                    if (host != null)
                        break;
                }

            if (string.IsNullOrEmpty(host) && (errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0)
                return false;
            uint why;
            try
            {
                why = Windows(cert.GetRawCertData(), chain, host);
            }
            catch (Exception e)
            {
                MelonLogger.Error("Checking a certificate: " + e);
                return false;
            }

            if (why != 0)
                lock (said)
                    if (said.Add(host + why))
                        MelonLogger.Error(
                            "The secure connection to " + (host ?? "a server") + " was refused, its certificate isn't good: Windows says 0x" + why.ToString("X8") + (
                                why == 0x800B010F
                                    ? " (made for another address)"
                                    : why == 0x800B0101
                                    ? " (out of date, or this PC's clock is wrong)"
                                    : why == 0x800B0109
                                    ? " (nobody this PC trusts vouches for it)"
                                    : ""));
            return why == 0;
        }

        static uint Windows(byte[] cert, X509Chain with, string host)
        {
            IntPtr store = CertOpenStore((IntPtr)2, 0, IntPtr.Zero, 0, IntPtr.Zero);
            IntPtr own = CertCreateCertificateContext(Der, cert, cert.Length);
            IntPtr chain = IntPtr.Zero;
            IntPtr name = IntPtr.Zero;
            IntPtr extra = IntPtr.Zero;
            IntPtr oid = Marshal.StringToHGlobalAnsi("1.3.6.1.5.5.7.3.1");
            IntPtr oids = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                if (own == IntPtr.Zero)
                    return 0x80092002;
                if (with != null)
                {
                    foreach (var c in with.ChainPolicy.ExtraStore)
                        Add(store, c);
                    foreach (var c in with.ChainElements)
                        Add(store, c.Certificate);
                }

                Marshal.WriteIntPtr(oids, oid);
                var a = new ChainAsk { type = 1, usage = new Usage { count = 1, names = oids } };
                a.size = (uint)Marshal.SizeOf(a);
                if (!CertGetCertificateChain(IntPtr.Zero, own, IntPtr.Zero, store, ref a, 0, IntPtr.Zero, out chain))
                    return 0x800B010A;
                if (!string.IsNullOrEmpty(host))
                    name = Marshal.StringToHGlobalUni(host);
                var ssl = new Ssl { side = 2, host = name };
                ssl.size = (uint)Marshal.SizeOf(ssl);
                extra = Marshal.AllocHGlobal(Marshal.SizeOf(ssl));
                Marshal.StructureToPtr(ssl, extra, false);
                var ask = new Ask { extra = extra };
                ask.size = (uint)Marshal.SizeOf(ask);
                var answer = new Answer();
                answer.size = (uint)Marshal.SizeOf(answer);
                return CertVerifyCertificateChainPolicy((IntPtr)4, chain, ref ask, ref answer)
                    ? answer.error
                    : 0x800B010A;
            }
            finally
            {
                if (chain != IntPtr.Zero)
                    CertFreeCertificateChain(chain);
                if (own != IntPtr.Zero)
                    CertFreeCertificateContext(own);
                if (store != IntPtr.Zero)
                    CertCloseStore(store, 0);
                Marshal.FreeHGlobal(name);
                Marshal.FreeHGlobal(extra);
                Marshal.FreeHGlobal(oid);
                Marshal.FreeHGlobal(oids);
            }
        }

        static void Add(IntPtr store, X509Certificate2 c)
        {
            var b = c.RawData;
            CertAddEncodedCertificateToStore(store, Der, b, b.Length, 3, IntPtr.Zero);
        }
    }
}
