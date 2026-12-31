// SPDX-License-Identifier: GPL-3.0-only
#if NETFRAMEWORK
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}

namespace System
{
    internal readonly struct Index
    {
        readonly int v;

        public Index(int value, bool fromEnd = false)
        {
            v = fromEnd ? ~value : value;
        }

        public static Index Start => new Index(0);
        public static Index End => new Index(0, true);

        public int GetOffset(int length) => v < 0 ? length + v + 1 : v;

        public static implicit operator Index(int i) => new Index(i);
    }

    internal readonly struct Range
    {
        public Index Start { get; }
        public Index End { get; }

        public Range(Index start, Index end)
        {
            Start = start;
            End = end;
        }

        public static Range StartAt(Index i) => new Range(i, Index.End);

        public static Range EndAt(Index i) => new Range(Index.Start, i);

        public static Range All => new Range(Index.Start, Index.End);
    }
}

namespace System.Runtime.CompilerServices
{
    internal static class RuntimeHelpers
    {
        public static T[] GetSubArray<T>(T[] a, Range r)
        {
            int s = r.Start.GetOffset(a.Length), n = r.End.GetOffset(a.Length) - s;
            var b = new T[n];
            Array.Copy(a, s, b, 0, n);
            return b;
        }
    }
}

namespace NebulaLocal
{
    internal sealed class SocketsHttpHandler : System.Net.Http.HttpClientHandler
    {
        public new int MaxConnectionsPerServer
        {
            set
            {
                System.Net.ServicePointManager.DefaultConnectionLimit = Math.Max(
                    value, System.Net.ServicePointManager.DefaultConnectionLimit);
            }
        }

        public TimeSpan PooledConnectionIdleTimeout
        {
            set
            {
            }
        }
    }

    internal static class Sys
    {
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static readonly RandomNumberGenerator secure = RandomNumberGenerator.Create();

        [ThreadStatic]
        static Random random;

        public static long TickCount64 => 100000 + clock.ElapsedMilliseconds;
        public static string ProcessPath => null;
        public static Random Random => random ??= new Random(GetInt32(int.MaxValue));
        public static GCCollectionMode Aggressive => GCCollectionMode.Forced;

        public static bool IsWindows() => Environment.OSVersion.Platform == PlatformID.Win32NT;

        public static int Clamp(int v, int a, int b) => Math.Min(b, Math.Max(a, v));

        public static double Clamp(double v, double a, double b) => Math.Min(b, Math.Max(a, v));

        public static float Clamp(float v, float a, float b) => Math.Min(b, Math.Max(a, v));

        public static bool IsFinite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);

        public static string ToHexString(byte[] b, int at, int n) => BitConverter.ToString(b, at, n).Replace("-", "");

        public static string ToHexString(byte[] b) => ToHexString(b, 0, b.Length);

        public static byte[] FromHexString(string s)
        {
            var b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++)
                b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
            return b;
        }

        public static void Fill(byte[] b)
        {
            lock (secure)
                secure.GetBytes(b);
        }

        public static int GetInt32(int to) => GetInt32(0, to);

        public static int GetInt32(int from, int to)
        {
            var b = new byte[4];
            Fill(b);
            return from + (int)(BitConverter.ToUInt32(b, 0) % (uint)(to - from));
        }

        public static char[] GetItems(string from, int n) => Enumerable.Range(0, n)
            .Select(_ => from[GetInt32(from.Length)])
            .ToArray();

        public static byte[] Sha256(byte[] b)
        {
            using (var h = SHA256.Create())
                return h.ComputeHash(b);
        }

        public static void KeepPrivate(string file)
        {
        }

        public static void Replace(string from, string to)
        {
            if (File.Exists(to))
                File.Replace(from, to, null);
            else
                File.Move(from, to);
        }

        public static void Clear<T>(this ConcurrentQueue<T> q)
        {
            while (q.TryDequeue(out _))
            {
            }
        }
    }
}
#else
using System;
using System.IO;
using System.Security.Cryptography;

namespace NebulaLocal
{
    internal static class Sys
    {
        public static long TickCount64 => Environment.TickCount64;
        public static string ProcessPath => Environment.ProcessPath;
        public static Random Random => Random.Shared;
#if NET8_0_OR_GREATER
        public static GCCollectionMode Aggressive => GCCollectionMode.Aggressive;
#else
        public static GCCollectionMode Aggressive => GCCollectionMode.Forced;
#endif

        public static bool IsWindows() => OperatingSystem.IsWindows();

        public static int Clamp(int v, int a, int b) => Math.Clamp(v, a, b);

        public static double Clamp(double v, double a, double b) => Math.Clamp(v, a, b);

        public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);

        public static bool IsFinite(double d) => double.IsFinite(d);

        public static string ToHexString(byte[] b, int at, int n) => Convert.ToHexString(b, at, n);

        public static string ToHexString(byte[] b) => Convert.ToHexString(b);

        public static byte[] FromHexString(string s) => Convert.FromHexString(s);

        public static void Fill(byte[] b) => RandomNumberGenerator.Fill(b);

        public static int GetInt32(int to) => RandomNumberGenerator.GetInt32(to);

        public static int GetInt32(int from, int to) => RandomNumberGenerator.GetInt32(from, to);

        public static char[] GetItems(string from, int n)
        {
            var all = new char[n];
            for (int i = 0; i < n; i++)
                all[i] = from[RandomNumberGenerator.GetInt32(from.Length)];
            return all;
        }

        public static byte[] Sha256(byte[] b) => SHA256.HashData(b);

        public static void KeepPrivate(string file)
        {
#if NET8_0_OR_GREATER
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
#endif
        }

        public static void Replace(string from, string to) => File.Move(from, to, true);
    }
}
#endif
