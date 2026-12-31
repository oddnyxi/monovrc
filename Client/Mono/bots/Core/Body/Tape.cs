// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace NebulaLocal.Core
{
    public sealed class Tape
    {
        public const int LongestMs = 10 * 60 * 1000;
        private const string Mark = "MonoVRC tape 1";
        private const int MostBits = 400000, LargestBit = 8192;

        public sealed class Bit
        {
            public int At;
            public byte Code;
            public int Part, PoseAt = -1;
            public byte[] Data;
            public bool Voice => Code == 1;
        }

        public string Name = "";
        public int From;
        public readonly List<Bit> Bits = new();
        public int Length => Bits.Count == 0 ? 0 : Bits[Bits.Count - 1].At;
        public bool Speaks => Bits.Any(b => b.Voice);
        private Bit _voice;

        public int Slip(Bit b)
        {
            int ms = unchecked(BitConverter.ToInt32(b.Data, 4) - BitConverter.ToInt32(_voice.Data, 4)) - (b.At - _voice.At);
            return Math.Abs(ms) > 500 ? 0 : ms;
        }

        private static bool Moves(byte code) => code is 7 or 9 or 12 or 13 or 16 or 17;

        public bool Add(int at, byte code, byte[] data)
        {
            if (data == null || data.Length > LargestBit || Bits.Count >= MostBits || at > LongestMs)
                return false;
            var bit = new Bit { At = Math.Max(at, Length), Code = code, Data = data };
            if (code == 1)
            {
                if (data.Length < 13 || BitConverter.ToInt32(data, 0) != From)
                    return false;
                _voice ??= bit;
            }
            else
            {
                if (!Moves(code) || !PoseReader.ViewId(data, From, out bit.Part))
                    return false;
                bit.PoseAt = Dialect.Place(code, bit.Part, data);
            }

            Bits.Add(bit);
            return true;
        }

        public void Save(string file)
        {
            using var w = new BinaryWriter(File.Create(file));
            w.Write(Mark);
            w.Write(From);
            w.Write(Bits.Count);
            foreach (var b in Bits)
            {
                w.Write(b.At);
                w.Write(b.Code);
                w.Write((ushort)b.Data.Length);
                w.Write(b.Data);
            }
        }

        public static Tape Load(string file)
        {
            using var r = new BinaryReader(File.OpenRead(file));
            if (r.ReadString() != Mark)
                throw new InvalidDataException("this isn't a recording");
            var t = new Tape { Name = Path.GetFileNameWithoutExtension(file), From = r.ReadInt32() };
            int n = r.ReadInt32();
            if (n < 0 || n > MostBits)
                throw new InvalidDataException("this recording is damaged");
            for (int i = 0; i < n; i++)
            {
                int at = r.ReadInt32();
                byte code = r.ReadByte();
                int size = r.ReadUInt16();
                var data = r.ReadBytes(size);
                if (data.Length != size)
                    throw new InvalidDataException("this recording is cut off");
                t.Add(at, code, data);
            }

            return t;
        }
    }

    public sealed class TapeWay
    {
        public volatile bool Loop = true;
        public volatile bool Formation;
        public volatile bool Voice = true;
        public double Speed = 1, Gap = 0.7;
    }

    public sealed partial class BotManager
    {
        private const int TapeTickMs = 10, TapeRestMs = 400;
        private volatile Tape _tape;

        public Tape Playing => _tape;

        public void PlayTape(Tape t, TapeWay way)
        {
            _tape = null;
            if (t == null || t.Bits.Count == 0 || Need().Count == 0)
                return;
            if (_acting?.Beat != null)
            {
                _acting = null;
                SetRates();
            }

            _tape = t;
            new Thread(() => RunTape(t, way)) { IsBackground = true, Name = "Nebula Bots recording" }.Start();
        }

        private sealed class Head
        {
            public int Next, Round;
            public long Moved;
        }

        private void RunTape(Tape t, TapeWay way)
        {
            try
            {
                var heads = new Dictionary<LocalBot, Head>();
                double at = 0, before = LocalBot.Now;
                int whole = t.Length + TapeRestMs;
                while (_tape == t)
                {
                    Thread.Sleep(TapeTickMs);
                    double now = LocalBot.Now, speed = Sys.Clamp(way.Speed, 0.25, 4);
                    at += Math.Min(now - before, 0.5) * 1000 * speed;
                    before = now;
                    var bots = InRoom();
                    long least = bots.Count * 1000L / FastTotal;
                    bool any = false;
                    for (int i = 0; i < bots.Count; i++)
                    {
                        var b = bots[i];
                        if (!heads.TryGetValue(b, out var h))
                            heads[b] = h = new Head { Round = Math.Max(0, (int)((at - i * way.Gap * 1000) / whole)) };
                        while (_tape == t)
                        {
                            if (h.Next >= t.Bits.Count)
                            {
                                if (!way.Loop)
                                    break;
                                h.Next = 0;
                                h.Round++;
                            }

                            var bit = t.Bits[h.Next];
                            double due = (double)h.Round * whole + bit.At + i * way.Gap * 1000;
                            if (due > at)
                                break;
                            h.Next++;
                            Give(b, i, t, bit, way, h, least, at - due);
                        }

                        any |= h.Next < t.Bits.Count || way.Loop;
                    }

                    if (bots.Count > 0 && !any)
                        break;
                }
            }
            catch (Exception e)
            {
                Warn("The bots stopped playing the recording", e.Message);
            }
            finally
            {
                if (_tape == t)
                    _tape = null;
            }
        }

        private void Give(
            LocalBot b, int index, Tape t, Tape.Bit bit, TapeWay way, Head h, long least, double late)
        {
            if (bit.Voice)
            {
                if (way.Voice && Math.Abs(way.Speed - 1) < 0.01 && late < 300)
                    b.RepeatVoice(bit.Data, unchecked(b.ServerTime - (int)late + t.Slip(bit)), 0);
                return;
            }

            if (bit.Part == 1 && bit.PoseAt < 0)
                return;
            if (bit.PoseAt >= 0)
            {
                long now = Sys.TickCount64;
                if (now - h.Moved < least)
                    return;
                h.Moved = now;
            }

            var spot = bit.PoseAt < 0
                ? b.Position
                : way.Formation
                ? Drive(b).Item1
                : PoseReader.Read(bit.Data, bit.PoseAt).Item1;
            b.MirrorNow(
                new Mirror.Packet { Code = bit.Code, Part = bit.Part, Data = bit.Data, PoseAt = bit.PoseAt }, spot);
        }
    }
}
