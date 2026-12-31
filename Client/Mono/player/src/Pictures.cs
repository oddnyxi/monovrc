using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Mono.Player
{
    static class Picture2
    {
        private static bool Blocks(int kind) => kind is 10 or 12 or 24 or 25 or 26 or 27;

        public static int Bytes(int kind, int w, int h) => kind switch
        {
            10 or 26 => (w + 3) / 4 * ((h + 3) / 4) * 8,
            12 or 24 or 25 or 27 => (w + 3) / 4 * ((h + 3) / 4) * 16,
            1 => w * h,
            2 or 7 or 13 => w * h * 2,
            3 => w * h * 3,
            17 => w * h * 8,
            _ => w * h * 4
        };

        public static byte[] Decode(int kind, int w, int h, byte[] d, int at)
        {
            if (kind is not (1 or 2 or 3 or 4 or 5 or 7 or 10 or 12 or 13 or 14 or 17 or 25) || d.Length < at + Bytes(kind, w, h))
                return null;
            var o = new byte[w * h * 4];
            if (Blocks(kind))
            {
                var b = new byte[64];
                int size = kind == 10 ? 8 : 16;
                for (int y = 0; y < h; y += 4)
                    for (int x = 0; x < w; x += 4, at += size)
                    {
                        if (kind == 25)
                            Bc7(d, at, b);
                        else
                            Dxt(d, at, kind == 12, b);
                        for (int j = 0; j < 4 && y + j < h; j++)
                            for (int i = 0; i < 4 && x + i < w; i++)
                                Buffer.BlockCopy(b, (j * 4 + i) * 4, o, ((y + j) * w + x + i) * 4, 4);
                    }

                return o;
            }

            for (int i = 0; i < w * h; i++)
            {
                int k = i * 4;
                (o[k], o[k + 1], o[k + 2], o[k + 3]) = kind switch
                {
                    1 => ((byte)255, (byte)255, (byte)255, d[at + i]),
                    2 => ((byte)((d[at + i * 2 + 1] & 15) * 17), (byte)((d[at + i * 2] >> 4) * 17), (byte)((d[at + i * 2] & 15) * 17), (byte)((d[at + i * 2 + 1] >> 4) * 17)),
                    3 => (d[at + i * 3], d[at + i * 3 + 1], d[at + i * 3 + 2], (byte)255),
                    4 => (d[at + k], d[at + k + 1], d[at + k + 2], d[at + k + 3]),
                    5 => (d[at + k + 1], d[at + k + 2], d[at + k + 3], d[at + k]),
                    7 => C565(BitConverter.ToUInt16(d, at + i * 2)),
                    13 => ((byte)((d[at + i * 2 + 1] >> 4) * 17), (byte)((d[at + i * 2 + 1] & 15) * 17), (byte)((d[at + i * 2] >> 4) * 17), (byte)((d[at + i * 2] & 15) * 17)),
                    14 => (d[at + k + 2], d[at + k + 1], d[at + k], d[at + k + 3]),
                    _ => (Half1(d, at + i * 8), Half1(d, at + i * 8 + 2), Half1(d, at + i * 8 + 4), Half1(d, at + i * 8 + 6))
                };
            }

            return o;
        }

        private static byte Half1(byte[] d, int at) => (byte)Math.Clamp((float)BitConverter.ToHalf(d, at) * 255, 0, 255);

        private static (byte, byte, byte, byte) C565(int c) =>
            ((byte)((c >> 11) * 255 / 31), (byte)((c >> 5 & 63) * 255 / 63), (byte)((c & 31) * 255 / 31), (byte)255);

        private static void Dxt(byte[] d, int at, bool five, byte[] o)
        {
            int c = five ? at + 8 : at, c0 = BitConverter.ToUInt16(d, c), c1 = BitConverter.ToUInt16(d, c + 2);
            uint bits = BitConverter.ToUInt32(d, c + 4);
            var (r0, g0, b0, _) = C565(c0);
            var (r1, g1, b1, _) = C565(c1);
            bool four = five || c0 > c1;
            ulong al = five ? BitConverter.ToUInt64(d, at) >> 16 : 0;
            for (int i = 0; i < 16; i++, bits >>= 2, al >>= 3)
            {
                int s = (int)(bits & 3), k = i * 4;
                int Mix(int p, int q) => s switch { 0 => p, 1 => q, 2 => four ? (2 * p + q) / 3 : (p + q) / 2, _ => four ? (p + 2 * q) / 3 : 0 };
                (o[k], o[k + 1], o[k + 2]) = ((byte)Mix(r0, r1), (byte)Mix(g0, g1), (byte)Mix(b0, b1));
                o[k + 3] = five ? Alpha(d[at], d[at + 1], (int)(al & 7)) : (byte)(!four && s == 3 ? 0 : 255);
            }
        }

        private static byte Alpha(int a, int b, int s) => (byte)(s == 0 ? a : s == 1 ? b
            : a > b ? ((8 - s) * a + (s - 1) * b) / 7
            : s == 6 ? 0 : s == 7 ? 255 : ((6 - s) * a + (s - 1) * b) / 5);

        private static readonly int[] W4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };
        private static readonly (int sets, int part, int rot, int col, int alpha, int p)[] Modes =
            { (3, 4, 0, 4, 0, 6), (2, 6, 0, 6, 0, 2), (3, 6, 0, 5, 0, 0), (2, 6, 0, 7, 0, 4), (1, 0, 3, 5, 6, 0), (1, 0, 2, 7, 8, 0), (1, 0, 0, 7, 7, 2), (2, 6, 0, 5, 5, 4) };

        private static void Bc7(byte[] d, int at, byte[] o)
        {
            int mode = 0, pos;
            while (mode < 8 && (d[at] >> mode & 1) == 0)
                mode++;
            if (mode == 8)
            {
                Array.Clear(o);
                return;
            }

            pos = mode + 1;
            int Take(int n)
            {
                int r = 0;
                for (int i = 0; i < n; i++, pos++)
                    r |= (d[at + (pos >> 3)] >> (pos & 7) & 1) << i;
                return r;
            }

            var m = Modes[mode];
            Take(m.part);
            int turn = m.rot > 0 ? Take(2) : 0;
            if (m.rot == 3)
                Take(1);
            int ends = m.sets * 2;
            var e = new int[4, ends];
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < ends; i++)
                    e[c, i] = Take(m.col);
            for (int i = 0; i < ends; i++)
                e[3, i] = m.alpha > 0 ? Take(m.alpha) : 255;
            if (mode == 6)
            {
                int p0 = Take(1), p1 = Take(1);
                for (int c = 0; c < 4; c++)
                    (e[c, 0], e[c, 1]) = (e[c, 0] << 1 | p0, e[c, 1] << 1 | p1);
                for (int i = 0; i < 16; i++)
                {
                    int w = W4[Take(i == 0 ? 3 : 4)];
                    for (int c = 0; c < 4; c++)
                        o[i * 4 + c] = (byte)(((64 - w) * e[c, 0] + w * e[c, 1] + 32) >> 6);
                }

                return;
            }

            for (int c = 0; c < 4; c++)
            {
                int sum = 0, most = c == 3 ? m.alpha > 0 ? (1 << m.alpha) - 1 : 255 : (1 << m.col) - 1;
                for (int i = 0; i < ends; i++)
                    sum += e[c, i];
                o[c] = (byte)(sum * 255 / (most * ends));
            }

            if (turn > 0)
                (o[3], o[turn - 1]) = (o[turn - 1], o[3]);
            for (int i = 4; i < 64; i++)
                o[i] = o[i - 4];
        }

        public static (byte[] rgba, int w, int h) Half(byte[] s, int w, int h)
        {
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
            var o = new byte[nw * nh * 4];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int x1 = Math.Min(w - 1, x * 2 + 1), y1 = Math.Min(h - 1, y * 2 + 1);
                        o[(y * nw + x) * 4 + c] = (byte)((s[(y * 2 * w + x * 2) * 4 + c] + s[(y * 2 * w + x1) * 4 + c] + s[(y1 * w + x * 2) * 4 + c] + s[(y1 * w + x1) * 4 + c]) / 4);
                    }

            return (o, nw, nh);
        }

        public static void Png(string file, byte[] rgb, int w, int h)
        {
            using var o = new MemoryStream();
            o.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            void Part(string name, byte[] d)
            {
                var b = new byte[d.Length + 4];
                Encoding.ASCII.GetBytes(name).CopyTo(b, 0);
                d.CopyTo(b, 4);
                o.Write(Big((uint)d.Length));
                o.Write(b);
                uint c = 0xffffffff;
                foreach (byte x in b)
                {
                    c ^= x;
                    for (int k = 0; k < 8; k++)
                        c = (c & 1) != 0 ? 0xedb88320 ^ c >> 1 : c >> 1;
                }

                o.Write(Big(~c));
            }

            static byte[] Big(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
            var head = new byte[13];
            Big((uint)w).CopyTo(head, 0);
            Big((uint)h).CopyTo(head, 4);
            (head[8], head[9]) = (8, 2);
            Part("IHDR", head);
            using var z = new MemoryStream();
            using (var c = new ZLibStream(z, CompressionLevel.Fastest, true))
                for (int y = 0; y < h; y++)
                {
                    c.WriteByte(0);
                    c.Write(rgb, y * w * 3, w * 3);
                }

            Part("IDAT", z.ToArray());
            Part("IEND", Array.Empty<byte>());
            File.WriteAllBytes(file, o.ToArray());
        }
    }
}
