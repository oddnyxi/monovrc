// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NebulaLocal.Core
{
    public sealed class Sound
    {
        public static readonly string[] Shapes = { "sine", "triangle", "square", "saw", "voice", "noise" };
        public const double Longest = 5, Shortest = 0.1;

        private const double Loudest = 0.5;
        public string Shape = "sine";
        public double Pitch = 220;
        public double Volume = 0.5;
        public double Seconds = 1;
        public double Slide;
        public double Wobble;
        public double WobbleRate = 6;
        public double Robot;
        public double Crush;
        public double Grit;
        public double Echo;
        public double Chop;

        public Sound Tidy() => new()
        {
            Shape = Array.IndexOf(Shapes, Shape) >= 0 ? Shape : Shapes[0],
            Pitch = In(Pitch, 30, 4000),
            Volume = In(Volume, 0, 1),
            Seconds = In(Seconds, Shortest, Longest),
            Slide = In(Slide, -36, 36),
            Wobble = In(Wobble, 0, 24),
            WobbleRate = In(WobbleRate, 0, 40),
            Robot = In(Robot, 0, 1000),
            Crush = In(Crush, 0, 1),
            Grit = In(Grit, 0, 1),
            Echo = In(Echo, 0, 1),
            Chop = In(Chop, 0, 25)
        };

        public static Sound Random(Random r, double volume)
        {
            double Some(double most) => r.Next(2) == 0 ? 0 : r.NextDouble() * most;
            return new Sound
            {
                Shape = Shapes[r.Next(Shapes.Length)],
                Pitch = 60 * Math.Pow(2, r.NextDouble() * 4),
                Volume = volume,
                Seconds = 0.4 + r.NextDouble() * 2,
                Slide = r.Next(2) == 0 ? 0 : r.Next(-24, 25),
                Wobble = Some(12),
                WobbleRate = 1 + r.NextDouble() * 15,
                Robot = Some(300),
                Crush = Some(0.8),
                Grit = Some(1),
                Echo = Some(0.8),
                Chop = Some(12)
            }.Tidy();
        }

        private static double In(double v, double low, double high) => double.IsNaN(v)
            ? low
            : Math.Max(low, Math.Min(high, v));

        public short[] Make()
        {
            var s = Tidy();
            int n = (int)Math.Round(s.Seconds * 50) * Opus.Frame;
            var x = s.Wave(n);
            s.Bend(x);
            s.Repeat(x);
            return s.Finish(x);
        }

        private double[] Wave(int n)
        {
            var x = new double[n];
            var noise = new Random(1);
            double phase = 0, held = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Opus.Rate;
                double semitones = Slide * i / n + Wobble * Math.Sin(2 * Math.PI * WobbleRate * t);
                double step = Math.Min(Pitch * Math.Pow(2, semitones / 12), Opus.Rate / 4.0) / Opus.Rate;
                phase += step;
                if (phase >= 1)
                {
                    phase -= Math.Floor(phase);
                    held = noise.NextDouble() * 2 - 1;
                }

                x[i] = Shape switch
                {
                    "triangle" => 1 - 4 * Math.Abs(phase - 0.5),
                    "square" => (phase < 0.5 ? 1 : -1) + Corner(phase, step) - Corner((phase + 0.5) % 1, step),
                    "saw" => 2 * phase - 1 - Corner(phase, step),
                    "voice" => 2 * phase - 1 - Corner(phase, step),
                    "noise" => held,
                    _ => Math.Sin(2 * Math.PI * phase)};
            }

            return Shape == "voice" ? Mouth(x) : x;
        }

        private static double Corner(double phase, double step)
        {
            if (phase < step)
            {
                double t = phase / step;
                return t + t - t * t - 1;
            }

            if (phase > 1 - step)
            {
                double t = (phase - 1) / step;
                return t * t + t + t + 1;
            }

            return 0;
        }

        private static double[] Mouth(double[] x)
        {
            double[] ah = { 730, 1090, 2440 }, ee = { 270, 2290, 3010 }, loud = { 1, 0.6, 0.3 };
            var y = new double[x.Length];
            for (int k = 0; k < ah.Length; k++)
            {
                double y1 = 0, y2 = 0, r = Math.Exp(-Math.PI * 90 / Opus.Rate);
                for (int i = 0; i < x.Length; i++)
                {
                    double open = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / x.Length);
                    double f = ah[k] + (ee[k] - ah[k]) * open;
                    double now = (1 - r) * x[i] + 2 * r * Math.Cos(2 * Math.PI * f / Opus.Rate) * y1 - r * r * y2;
                    y2 = y1;
                    y1 = now;
                    y[i] += now * loud[k];
                }
            }

            Level(y, 1);
            return y;
        }

        private void Bend(double[] x)
        {
            double push = 1 + Grit * 24, steps = Math.Pow(2, 8 - 6.5 * Crush), held = 0;
            int hold = 1 + (int)(Crush * 23);
            for (int i = 0; i < x.Length; i++)
            {
                double t = i / (double)Opus.Rate, v = x[i];
                if (Robot > 0)
                    v *= Math.Sin(2 * Math.PI * Robot * t);
                if (Grit > 0)
                    v = Math.Tanh(v * push);
                if (Crush > 0)
                    v = held = i % hold == 0 ? Math.Round(v * steps) / steps : held;
                if (Chop > 0)
                    v *= Math.Max(0, Math.Min(1, 0.5 + 8 * Math.Sin(2 * Math.PI * Chop * t)));
                x[i] = v;
            }
        }

        private void Repeat(double[] x)
        {
            if (Echo <= 0)
                return;
            int late = Math.Min(Opus.Rate * 17 / 100, x.Length / 2);
            var past = new double[late];
            for (int round = 0; round < 2; round++)
                for (int i = 0; i < x.Length; i++)
                {
                    int at = (round * x.Length + i) % late;
                    double v = x[i] + past[at] * Echo * 0.7;
                    past[at] = v;
                    if (round == 1)
                        x[i] = v;
                }
        }

        private short[] Finish(double[] x)
        {
            Level(x, Loudest * Volume);
            int edge = Opus.Rate / 200;
            var pcm = new short[x.Length];
            for (int i = 0; i < x.Length; i++)
                pcm[i] = (short)(x[i] * Math.Min(1.0, Math.Min(i, x.Length - 1 - i) / (double)edge) * short.MaxValue);
            return pcm;
        }

        private static void Level(double[] x, double peak)
        {
            double most = 0;
            foreach (var v in x)
                most = Math.Max(most, Math.Abs(v));
            for (int i = 0; i < x.Length && most > 1e-9; i++)
                x[i] *= peak / most;
        }
    }
}
