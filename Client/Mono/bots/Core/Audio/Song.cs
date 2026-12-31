// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;

namespace NebulaLocal.Core
{
    public sealed class Mix
    {
        public double Volume = 0.5;
        public double Speed = 1;
        public double Pitch;
        public double Bass;
        public double Echo;
        public double Grit;

        public Mix Tidy() => new()
        {
            Volume = In(Volume, 0, 1, 0.5),
            Speed = In(Speed, Tempo.Slowest, Tempo.Fastest, 1),
            Pitch = In(Pitch, Tempo.Lowest, Tempo.Highest, 0),
            Bass = In(Bass, 0, 1, 0),
            Echo = In(Echo, 0, 1, 0),
            Grit = In(Grit, 0, 1, 0)
        };

        private static double In(double v, double low, double high, double odd) => double.IsNaN(v)
            ? odd
            : Math.Max(low, Math.Min(high, v));
    }

    public sealed class Song : IDisposable
    {
        private const double Loudest = 0.7;
        public readonly string Name;
        public readonly double Seconds;
        private readonly NLayer.MpegFile _file;
        private readonly Opus _opus = new(Opus.ForMusic);
        private readonly float[] _wave = new float[Opus.Frame];
        private readonly short[] _pcm = new short[Opus.Frame];
        private readonly float[] _past = new float[Opus.Rate * 32 / 100];
        private float[] _sides = new float[0];
        private Tempo _tempo;
        private double _from, _low;

        public short[] Heard => _pcm;
        private int _echoAt;

        public Song(string path)
        {
            Name = Path.GetFileNameWithoutExtension(path);
            _file = new NLayer.MpegFile(path);
            if (_file.SampleRate <= 0)
                throw new InvalidDataException("this isn't an mp3");
            Seconds = _file.Duration.TotalSeconds;
            _tempo = new Tempo(_file.SampleRate, Read);
        }

        public Song(string name, int rate, double seconds, Func<float[], int, int> read)
        {
            (Name, Seconds) = (name, seconds);
            _tempo = new Tempo(rate, read);
        }

        public double At => Math.Min(_from + _tempo.Heard, Seconds > 0 ? Seconds : double.MaxValue);

        public void Seek(double seconds)
        {
            if (_file == null)
                return;
            _from = Math.Max(0, Math.Min(seconds, Math.Max(0, Seconds - 1)));
            _file.Time = TimeSpan.FromSeconds(_from);
            _tempo = new Tempo(_file.SampleRate, Read);
        }

        public byte[] Next(Mix mix)
        {
            _tempo.Speed = mix.Speed;
            _tempo.Semitones = mix.Pitch;
            if (!_tempo.Read(_wave))
                return null;
            double push = 1 + mix.Grit * 14, bass = mix.Bass * 3;
            for (int i = 0; i < _wave.Length; i++)
            {
                double v = _wave[i];
                _low += (v - _low) * 0.018;
                v += _low * bass;
                if (mix.Grit > 0)
                    v = Math.Tanh(v * push) * 0.6;
                float back = _past[_echoAt];
                v += back * mix.Echo * 0.7;
                _past[_echoAt] = (float)Math.Max(-2, Math.Min(2, v));
                if (++_echoAt == _past.Length)
                    _echoAt = 0;
                _pcm[i] = (short)(Soft(v * mix.Volume) * short.MaxValue);
            }

            return _opus.Encode(_pcm, 0);
        }

        private static double Soft(double v)
        {
            const double knee = Loudest * 0.7;
            double a = Math.Abs(v);
            return a <= knee ? v : Math.Sign(v) * (knee + (Loudest - knee) * Math.Tanh((a - knee) / (Loudest - knee)));
        }

        private int Read(float[] to, int most)
        {
            int c = _file.Channels;
            if (_sides.Length < most * c)
                _sides = new float[most * c];
            int n = _file.ReadSamples(_sides, 0, most * c) / c;
            for (int i = 0; i < n; i++)
            {
                float sum = 0;
                for (int k = 0; k < c; k++)
                    sum += _sides[i * c + k];
                to[i] = sum / c;
            }

            return n;
        }

        public void Dispose() => _file?.Dispose();
    }
}
