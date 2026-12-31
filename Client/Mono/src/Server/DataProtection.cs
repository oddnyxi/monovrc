// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MonoVRC
{
    static class DataProtection
    {
        const int NoPrompt = 1;

        [StructLayout(LayoutKind.Sequential)]
        struct Blob
        {
            internal int Size;
            internal IntPtr Data;
        }

        [DllImport("crypt32", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(
            ref Blob input, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags,
            ref Blob output);

        [DllImport("crypt32", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(
            ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags,
            ref Blob output);

        [DllImport("kernel32")]
        static extern IntPtr LocalFree(IntPtr memory);

        internal static byte[] Protect(byte[] data) => Run(data, true);

        internal static byte[] Unprotect(byte[] data) => Run(data, false);

        static byte[] Run(byte[] data, bool protect)
        {
            var input = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(Math.Max(1, data.Length)) };
            var output = new Blob();
            try
            {
                Marshal.Copy(data, 0, input.Data, data.Length);
                bool ok = protect
                    ? CryptProtectData(
                        ref input, "Nebula Loader", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoPrompt, ref output)
                    : CryptUnprotectData(
                        ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoPrompt, ref output);
                if (!ok)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(input.Data);
                if (output.Data != IntPtr.Zero)
                    LocalFree(output.Data);
            }
        }
    }
}
