// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;

namespace NebulaLocal.Core
{
    public sealed class Beat
    {
        private const double Blend = 0.25;
        private const double Lost = 0.1;

        private struct Mark
        {
            public double Now, At, Speed;
        }

        public readonly Track Track;
        private readonly Clip _clip;
        private readonly object _gate = new();
        private readonly Mark[] _marks = new Mark[64];
        private int _count;
        private bool _over;
        private double _until = double.PositiveInfinity;

        public Beat(Track t, Clip c)
        {
            (Track, _clip) = (t, c);
            Fit(true);
        }

        public double Round { get; private set; }

        public double Cycle { get; private set; }

        public void Fit(bool beat)
        {
            double r = beat && Track.Round > 0 ? Track.Round : _clip.Seconds;
            Round = Math.Max(0.05, r);
            Cycle = Math.Max(1, Math.Ceiling(Round / Track.Seconds - 0.1)) * Track.Seconds;
        }

        public double Until
        {
            get
            {
                lock (_gate)
                    return _until;
            }
        }

        public void Loop(bool on)
        {
            lock (_gate)
            {
                double at = _count == 0 ? 0 : _marks[(_count - 1) % _marks.Length].At;
                _until = on ? double.PositiveInfinity : (Math.Floor(at / Cycle + 1e-9) + 1) * Cycle;
            }
        }

        public void Tell(double now, double at, double speed)
        {
            lock (_gate)
                _marks[_count++ % _marks.Length] = new Mark { Now = now, At = at, Speed = speed };
        }

        public void Over()
        {
            lock (_gate)
                _over = true;
        }

        public double At(double now)
        {
            lock (_gate)
            {
                if (_count == 0)
                    return -1;
                int last = _count - 1, first = Math.Max(0, _count - _marks.Length), i = last;
                while (i > first && _marks[i % _marks.Length].Now > now)
                    i--;
                var m = _marks[i % _marks.Length];
                double by = now - m.Now;
                if (i == last)
                    return m.At + (_over ? by : Math.Min(by, Lost)) * m.Speed;
                return Math.Min(m.At + by * m.Speed, _marks[(i + 1) % _marks.Length].At);
            }
        }

        private double Where(double into)
        {
            double whole = Math.Floor(Cycle / Round + 1e-3), rest = Cycle - whole * Round;
            return into >= whole * Round && rest < 0.1 * Round ? _clip.Seconds : into % Round / Round * _clip.Seconds;
        }

        public void Put(byte[] packet, Pose p, double at, float strength)
        {
            if (_clip.Still)
            {
                _clip.Put(packet, p, 0, strength);
                return;
            }

            double into = at % Cycle, seam = Math.Floor(into / Round) * Round, since = into - seam;
            bool again = into < Blend && at >= Cycle;
            bool even = Math.Abs(Cycle / Round - Math.Round(Cycle / Round)) < 1e-3;
            float part = 1;
            if (again && !(even && _clip.Closed))
            {
                _clip.Put(packet, p, Where(Cycle + into), strength);
                part = (float)(into / Blend);
            }
            else if (seam > 0 && since < Blend && !_clip.Closed && Where(into) < _clip.Seconds)
            {
                _clip.Put(packet, p, _clip.Seconds, strength);
                part = (float)(since / Blend);
            }

            _clip.Put(packet, p, Where(into), strength * part);
        }
    }

    public sealed partial class BotManager
    {
        private sealed class Backing : Speech
        {
            private readonly BotManager _all;
            private readonly Beat _beat;
            private readonly Song _song;
            private long _read;
            private double _at;
            public volatile float Speed = 1;

            public Backing(BotManager all, Beat beat) : base(SongEveryMs)
            {
                (_all, _beat) = (all, beat);
                var t = beat.Track;
                _song = new Song(t.Name, t.Rate, t.Seconds, Read);
            }

            public Beat Beat => _beat;

            private int Read(float[] to, int most)
            {
                var w = _beat.Track.Wave;
                for (int i = 0; i < most; i++)
                    to[i] = w[(int)(_read++ % w.Length)] / 32768f;
                return most;
            }

            public override List<byte[]> Next(int count)
            {
                if (_all._acting?.Beat != _beat || _at >= _beat.Until)
                    return null;
                var m = _all._mix;
                double speed = Sys.Clamp(Speed, Tempo.Slowest, Tempo.Fastest);
                var mix = new Mix
                {
                    Volume = m.Volume, Speed = speed, Pitch = m.Pitch, Bass = m.Bass, Echo = m.Echo, Grit = m.Grit
                };
                _beat.Tell(LocalBot.Now - Late, _at, speed);
                var some = new List<byte[]>(count);
                for (int i = 0; i < count; i++)
                    some.Add(_song.Next(mix));
                _at += count * FrameMs / 1000.0 * speed;
                return some;
            }

            public object Say() => new
            {
                on = true,
                paused = Paused,
                name = _song.Name,
                at = Math.Round(_at % _beat.Track.Seconds, 1),
                of = Math.Round(_beat.Track.Seconds, 1)
            };

            public override void Over() => _beat.Over();
        }
    }
}
