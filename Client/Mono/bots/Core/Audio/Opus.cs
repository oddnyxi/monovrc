// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using Concentus.Celt.Structs;

namespace NebulaLocal.Core
{
    public sealed class Opus
    {
        public const int Rate = 48000, Frame = Rate / 50;
        public const int ForVoice = 160, ForMusic = 280;
        private const byte FullBand20Ms = 0xF8;
        private const int Bands = 21;
        private readonly CeltEncoder _celt = new();
        private readonly int _bytes;

        public Opus(int bytes)
        {
            _bytes = bytes;
            _celt.celt_encoder_init(Rate, 1);
            _celt.SetSignalling(0);
            _celt.SetComplexity(5);
            _celt.SetPrediction(0);
            _celt.SetVBR(false);
            _celt.SetBitrate(bytes * 8 * 50);
            _celt.SetStartBand(0);
            _celt.SetEndBand(Bands);
        }

        public byte[] Encode(short[] pcm, int at)
        {
            var packet = new byte[1 + _bytes];
            packet[0] = FullBand20Ms;
            if (_celt.celt_encode_with_ec(pcm, at, Frame, packet, 1, _bytes, null) <= 0)
                throw new InvalidOperationException("the sound couldn't be encoded");
            return packet;
        }

        public static List<byte[]> Loop(short[] pcm)
        {
            if (pcm.Length == 0 || pcm.Length % Frame != 0)
                throw new ArgumentException("not a whole number of frames");
            var opus = new Opus(ForVoice);
            var all = new List<byte[]>();
            for (int round = 0; round < 2; round++)
                for (int at = 0; at < pcm.Length; at += Frame)
                {
                    var packet = opus.Encode(pcm, at);
                    if (round == 1)
                        all.Add(packet);
                }

            return all;
        }
    }
}
