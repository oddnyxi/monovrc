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

    internal enum UnixFileMode { UserRead = 256, UserWrite = 128 }

    internal static class Newer
    {
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static readonly RandomNumberGenerator rng = RandomNumberGenerator.Create();

        [ThreadStatic]
        static Random random;

        static byte[] Some(int n)
        {
            var b = new byte[n];
            lock (rng)
                rng.GetBytes(b);
            return b;
        }

        static int Below(int from, int to) => from + (int)(BitConverter.ToUInt32(Some(4), 0) % (uint)(to - from));

        extension(Environment)
        {
            public static long TickCount64 => 100000 + clock.ElapsedMilliseconds;
            public static string ProcessPath => null;
        }

        extension(OperatingSystem)
        {
            public static bool IsWindows() => Environment.OSVersion.Platform == PlatformID.Win32NT;
        }

        extension(Math)
        {
            public static int Clamp(int v, int a, int b) => Math.Min(b, Math.Max(a, v));

            public static double Clamp(double v, double a, double b) => Math.Min(b, Math.Max(a, v));

            public static float Clamp(float v, float a, float b) => Math.Min(b, Math.Max(a, v));
        }

        extension(double)
        {
            public static bool IsFinite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
        }

        extension(float)
        {
            public static bool IsFinite(float d) => !float.IsNaN(d) && !float.IsInfinity(d);
        }

        extension(Random)
        {
            public static Random Shared => random ??= new Random(BitConverter.ToInt32(Some(4), 0));
        }

        extension(Convert)
        {
            public static string ToHexString(
                byte[] b, int at, int n) => BitConverter.ToString(b, at, n).Replace("-", "");

            public static string ToHexString(byte[] b) => BitConverter.ToString(b).Replace("-", "");

            public static byte[] FromHexString(string s)
            {
                var b = new byte[s.Length / 2];
                for (int i = 0; i < b.Length; i++)
                    b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
                return b;
            }
        }

        extension(RandomNumberGenerator)
        {
            public static void Fill(byte[] b)
            {
                lock (rng)
                    rng.GetBytes(b);
            }

            public static int GetInt32(int to) => Below(0, to);

            public static int GetInt32(int from, int to) => Below(from, to);

            public static T[] GetItems<T>(string from, int n) => (T[])(object)Enumerable.Range(0, n)
                .Select(_ => from[Below(0, from.Length)])
                .ToArray();
        }

        extension(SHA256)
        {
            public static byte[] HashData(byte[] b)
            {
                using (var h = SHA256.Create())
                    return h.ComputeHash(b);
            }
        }

        extension(File)
        {
            public static void Move(string from, string to, bool over)
            {
                if (over && File.Exists(to))
                    File.Replace(from, to, null);
                else
                    File.Move(from, to);
            }

            public static void SetUnixFileMode(string f, UnixFileMode m)
            {
            }
        }

        extension(GCCollectionMode)
        {
            public static GCCollectionMode Aggressive => GCCollectionMode.Forced;
        }

        public static void Clear<T>(this ConcurrentQueue<T> q)
        {
            while (q.TryDequeue(out _))
            {
            }
        }
    }
}
#endif
