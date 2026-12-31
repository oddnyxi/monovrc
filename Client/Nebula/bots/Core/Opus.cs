// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using Concentus.Celt.Structs;

namespace NebulaLocal.Core
{
    public static class Opus
    {
        public const int Rate = 48000, Frame = Rate / 50;
        private const byte FullBand20Ms = 0xF8;
        private const int Bytes = 160;
        private const int Bands = 21;

        public static List<byte[]> Loop(short[] pcm)
        {
            if (pcm.Length == 0 || pcm.Length % Frame != 0)
                throw new ArgumentException("not a whole number of frames");
            var celt = new CeltEncoder();
            celt.celt_encoder_init(Rate, 1);
            celt.SetSignalling(0);
            celt.SetComplexity(5);
            celt.SetPrediction(0);
            celt.SetVBR(false);
            celt.SetBitrate(Bytes * 8 * 50);
            celt.SetStartBand(0);
            celt.SetEndBand(Bands);
            var all = new List<byte[]>();
            for (int round = 0; round < 2; round++)
                for (int at = 0; at < pcm.Length; at += Frame)
                {
                    var packet = new byte[1 + Bytes];
                    packet[0] = FullBand20Ms;
                    int n = celt.celt_encode_with_ec(pcm, at, Frame, packet, 1, Bytes, null);
                    if (n <= 0)
                        throw new InvalidOperationException("the sound couldn't be encoded");
                    if (round == 1)
                        all.Add(packet);
                }

            return all;
        }
    }
}
