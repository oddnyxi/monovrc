// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;

namespace Mono2018
{
    public static class Certificate
    {
        [StructLayout(LayoutKind.Sequential)]
        struct ChainPara
        {
            public int Size, How, Count;
            public IntPtr Uses;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SslPara
        {
            public int Size, Who, Ignore;
            public IntPtr Name;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PolicyPara
        {
            public int Size, Flags;
            public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PolicyStatus
        {
            public int Size, Error, Chain, Element;
            public IntPtr Extra;
        }

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern IntPtr CertOpenStore(IntPtr provider, int encoding, IntPtr crypt, int flags, IntPtr para);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CertAddEncodedCertificateToStore(IntPtr store, int encoding, byte[] der, int n, int how, out IntPtr made);

        [DllImport("crypt32.dll")]
        static extern bool CertFreeCertificateContext(IntPtr c);

        [DllImport("crypt32.dll")]
        static extern bool CertCloseStore(IntPtr store, int flags);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CertGetCertificateChain(IntPtr engine, IntPtr cert, IntPtr time, IntPtr store, ref ChainPara para, int flags, IntPtr none, out IntPtr chain);

        [DllImport("crypt32.dll")]
        static extern void CertFreeCertificateChain(IntPtr chain);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CertVerifyCertificateChainPolicy(IntPtr policy, IntPtr chain, ref PolicyPara para, ref PolicyStatus status);

        public static int Check(string host, byte[][] certificates)
        {
            const int encodings = 0x10001, memory = 2, always = 4, server = 2, tls = 4;
            if (certificates == null || certificates.Length == 0 || string.IsNullOrEmpty(host))
                return -1;
            IntPtr store = CertOpenStore(new IntPtr(memory), 0, IntPtr.Zero, 0, IntPtr.Zero), own = IntPtr.Zero;
            IntPtr chain = IntPtr.Zero, name = Marshal.StringToHGlobalUni(host), extra = IntPtr.Zero;
            if (store == IntPtr.Zero)
                return -2;
            try
            {
                for (int i = 0; i < certificates.Length; i++)
                {
                    IntPtr made;
                    bool ok = CertAddEncodedCertificateToStore(
                        store, encodings, certificates[i], certificates[i].Length, always, out made);
                    if (i == 0)
                        own = made;
                    else if (ok)
                        CertFreeCertificateContext(made);
                    if (i == 0 && !ok)
                        return -3;
                }

                var para = new ChainPara { Size = Marshal.SizeOf(typeof(ChainPara)) };
                if (!CertGetCertificateChain(IntPtr.Zero, own, IntPtr.Zero, store, ref para, 0, IntPtr.Zero, out chain))
                    return -4;
                var ssl = new SslPara { Size = Marshal.SizeOf(typeof(SslPara)), Who = server, Name = name };
                extra = Marshal.AllocHGlobal(ssl.Size);
                Marshal.StructureToPtr(ssl, extra, false);
                var how = new PolicyPara { Size = Marshal.SizeOf(typeof(PolicyPara)), Extra = extra };
                var said = new PolicyStatus { Size = Marshal.SizeOf(typeof(PolicyStatus)) };
                return CertVerifyCertificateChainPolicy(new IntPtr(tls), chain, ref how, ref said) ? said.Error : -5;
            }
            finally
            {
                if (chain != IntPtr.Zero)
                    CertFreeCertificateChain(chain);
                if (own != IntPtr.Zero)
                    CertFreeCertificateContext(own);
                CertCloseStore(store, 0);
                Marshal.FreeHGlobal(name);
                if (extra != IntPtr.Zero)
                    Marshal.FreeHGlobal(extra);
            }
        }
    }
}
