// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NebulaLocal.Core
{
    public static class VoicePacket
    {
        public const int FrameMs = 20;
        public const int Largest = 4096;
        private const int Head = 8, FrameHead = 4, LargestFrame = 1275, MostFrames = 12, FurthestMs = 60000;

        public static byte[] Write(int actor, int time, int number, IReadOnlyList<byte[]> opus)
        {
            int n = Head;
            foreach (var f in opus)
                n += FrameHead + f.Length;
            var b = new byte[n];
            BitConverter.GetBytes(actor).CopyTo(b, 0);
            BitConverter.GetBytes(time).CopyTo(b, 4);
            int o = Head;
            foreach (var f in opus)
            {
                BitConverter.GetBytes((ushort)number++).CopyTo(b, o);
                BitConverter.GetBytes((ushort)f.Length).CopyTo(b, o + 2);
                f.CopyTo(b, o + FrameHead);
                o += FrameHead + f.Length;
            }

            return b;
        }

        public static string Wrong(byte[] b, int sender, int serverTime, out int frames)
        {
            frames = 0;
            if (b == null)
                return "voice that isn't voice";
            if (b.Length > Largest)
                return "an oversized voice packet";
            if (b.Length < Head + FrameHead + 1)
                return "an empty voice packet";
            if (BitConverter.ToInt32(b, 0) != sender)
                return "a voice packet in someone else's name";
            if (Math.Abs((long)unchecked(BitConverter.ToInt32(b, 4) - serverTime)) > FurthestMs)
                return "a voice packet with a made-up time";
            int o = Head;
            while (o < b.Length)
            {
                if (o + FrameHead > b.Length)
                    return "a broken voice packet";
                int size = BitConverter.ToUInt16(b, o + 2);
                o += FrameHead;
                if (size == 0 || size > LargestFrame || o + size > b.Length || ++frames > MostFrames)
                    return "a broken voice packet";
                o += size;
            }

            return null;
        }
    }
}
