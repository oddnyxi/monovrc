// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.IO;

namespace NebulaLocal.Core
{
    public sealed class Track
    {
        private const int Longest = 900;
        public const double MostLater = 0.5;
        private static readonly string[] Kinds = { ".wav", ".mp3" };

        public readonly string Name;
        public readonly short[] Wave;
        public readonly int Rate;
        public double Round;
        public double Later;
        private readonly string _notes;

        public double Seconds => (double)Wave.Length / Rate;

        public Track(string name, short[] wave, int rate, string notes = null)
        {
            if (rate < 8000 || rate > 192000)
                throw new InvalidDataException("its sample rate can't be used");
            if (wave.Length < rate / 10)
                throw new InvalidDataException("there's no sound in it");
            (Name, Wave, Rate, _notes) = (name, wave, rate, notes);
        }

        public static string FileFor(string clip)
        {
            foreach (var kind in Kinds)
            {
                var f = Path.ChangeExtension(clip, kind);
                if (File.Exists(f))
                    return f;
            }

            return null;
        }

        public static Track Load(string file)
        {
            int rate;
            var wave = file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                ? Wav(File.ReadAllBytes(file), out rate) : Mp3(file, out rate);
            var t = new Track(Path.GetFileNameWithoutExtension(file), wave, rate, Path.ChangeExtension(file, ".beat.txt"));
            if (File.Exists(t._notes))
                t.Read(File.ReadAllLines(t._notes));
            return t;
        }

        public void Read(string[] lines)
        {
            foreach (var l in lines)
            {
                var p = l.Split(new[] { ' ', '\t', ':', '=' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2 || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !Sys.IsFinite(v))
                    continue;
                if (p[0].Equals("round", StringComparison.OrdinalIgnoreCase))
                    Round = v < 0.2 || v > Longest ? 0 : v;
                else if (p[0].Equals("later", StringComparison.OrdinalIgnoreCase))
                    Later = Sys.Clamp(v, -MostLater, MostLater);
            }
        }

        public void Save()
        {
            if (_notes == null)
                return;
            var c = CultureInfo.InvariantCulture;
            File.WriteAllText(
                _notes, (Round > 0 ? "round " + Round.ToString("0.#####", c) + "\r\n" : "") + "later "
                + Later.ToString("0.###", c) + "\r\n");
        }

        private static short Short(double v) => (short)(Math.Max(-1, Math.Min(1, v)) * short.MaxValue);

        public static short[] Wav(byte[] b, out int rate)
        {
            if (b.Length < 12 || BitConverter.ToInt32(b, 0) != 0x46464952 || BitConverter.ToInt32(b, 8) != 0x45564157)
                throw new InvalidDataException("this isn't a wav");
            int kind = 0, sides = 0, bits = 0;
            rate = 0;
            for (long at = 12; at + 8 <= b.Length;)
            {
                int id = BitConverter.ToInt32(b, (int)at);
                long size = BitConverter.ToUInt32(b, (int)at + 4);
                int from = (int)at + 8;
                if (id == 0x20746D66 && size >= 16 && from + size <= b.Length)
                {
                    kind = BitConverter.ToUInt16(b, from);
                    sides = BitConverter.ToUInt16(b, from + 2);
                    rate = BitConverter.ToInt32(b, from + 4);
                    bits = BitConverter.ToUInt16(b, from + 14);
                    if (kind == 0xFFFE && size >= 26)
                        kind = BitConverter.ToUInt16(b, from + 24);
                }
                else if (id == 0x61746164)
                {
                    bool real = kind == 3 && bits == 32;
                    if (sides < 1 || sides > 8 || !(real || kind == 1 && bits is 16 or 24 or 32))
                        throw new InvalidDataException("this kind of wav can't be read. Save it as 16 bit");
                    size = Math.Min(size, b.Length - from);
                    int wide = bits / 8, n = (int)(size / (wide * sides));
                    if (rate > 0 && n / rate > Longest)
                        throw new InvalidDataException("it is longer than 15 minutes");
                    var w = new short[n];
                    for (int i = 0, o = from; i < n; i++)
                    {
                        double sum = 0;
                        for (int k = 0; k < sides; k++, o += wide)
                            sum += real ? BitConverter.ToSingle(b, o) : BitConverter.ToInt16(b, o + wide - 2) / 32768.0;
                        w[i] = Short(sum / sides);
                    }

                    return w;
                }

                at += 8 + size + (size & 1);
            }

            throw new InvalidDataException("there's no sound in it");
        }

        private static short[] Mp3(string file, out int rate)
        {
            using var m = new NLayer.MpegFile(file);
            rate = m.SampleRate;
            if (rate <= 0)
                throw new InvalidDataException("this isn't an mp3");
            int sides = m.Channels, n;
            var some = new float[4608 * sides];
            var all = new System.Collections.Generic.List<short>(rate * 60);
            while ((n = m.ReadSamples(some, 0, some.Length) / sides) > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    double sum = 0;
                    for (int k = 0; k < sides; k++)
                        sum += some[i * sides + k];
                    all.Add(Short(sum / sides));
                }

                if (all.Count / rate > Longest)
                    throw new InvalidDataException("it is longer than 15 minutes");
            }

            return all.ToArray();
        }
    }
}
