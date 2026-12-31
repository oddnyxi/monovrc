// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NebulaLocal.Core
{
    public sealed class Tempo
    {
        public const double Slowest = 0.25, Fastest = 4, Lowest = -24, Highest = 24;
        private readonly Func<float[], int, int> _read;
        private readonly int _rate;
        public double Speed = 1;
        public double Semitones;

        public Tempo(int rate, Func<float[], int, int> read)
        {
            _rate = rate;
            _read = read;
            _hop = Math.Max(64, rate / 50);
            _seek = rate / 80;
            _piece = _hop * 2;
            _tail = new float[_hop];
            _window = new float[_piece];
            for (int i = 0; i < _piece; i++)
                _window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / _piece));
        }

        private float[] _in = new float[1 << 16];
        private readonly float[] _some = new float[4608];
        private int _have;
        private long _dropped;
        private bool _over;

        private bool Want(int upTo)
        {
            while (_have < upTo && !_over)
            {
                int n = _read(_some, _some.Length);
                if (n <= 0)
                {
                    _over = true;
                    break;
                }

                if (_have + n > _in.Length)
                    Array.Resize(ref _in, Math.Max(_in.Length * 2, _have + n));
                Array.Copy(_some, 0, _in, _have, n);
                _have += n;
            }

            if (_have >= upTo)
                return true;
            if (upTo > _in.Length)
                Array.Resize(ref _in, upTo);
            Array.Clear(_in, _have, upTo - _have);
            return false;
        }

        private readonly int _hop, _seek, _piece;
        private readonly float[] _window, _tail;
        private double _at;
        private int _natural = -1;
        private float[] _long = new float[1 << 14];
        private int _longHave;
        private bool _done;

        private void Stretch(double tempo)
        {
            int meant = (int)_at;
            if (!Want(meant + _seek + _piece) && meant >= _have)
            {
                _done = true;
                return;
            }

            int from = _natural < 0 ? meant : Best(meant);
            if (_longHave + _hop > _long.Length)
                Array.Resize(ref _long, _long.Length * 2);
            for (int i = 0; i < _hop; i++)
            {
                _long[_longHave + i] = _tail[i] + _in[from + i] * (_natural < 0 ? 1 : _window[i]);
                _tail[i] = _in[from + _hop + i] * _window[_hop + i];
            }

            _longHave += _hop;
            _natural = from + _hop;
            _at += _hop * tempo;
            int old = Math.Min((int)_at - _seek, _natural) - 1;
            if (old > 1 << 15)
            {
                old = Math.Min(old, _have);
                Array.Copy(_in, old, _in, 0, _have - old);
                _have -= old;
                _dropped += old;
                _at -= old;
                _natural -= old;
            }
        }

        private int Best(int meant)
        {
            Want(Math.Max(_natural, meant + _seek) + _piece);
            int low = Math.Max(0, meant - _seek), high = meant + _seek;
            if (_natural >= low && _natural <= high)
                return _natural;
            int best = Look(low, high, 8, 4);
            return Look(Math.Max(low, best - 8), Math.Min(high, best + 8), 1, 2);
        }

        private int Look(int low, int high, int step, int every)
        {
            int best = low;
            double most = double.NegativeInfinity;
            for (int k = low; k <= high; k += step)
            {
                double same = 0, loud = 1e-9;
                for (int i = 0; i < _hop; i += every)
                {
                    double v = _in[k + i];
                    same += v * _in[_natural + i];
                    loud += v * v;
                }

                double score = same / Math.Sqrt(loud);
                if (score > most)
                {
                    most = score;
                    best = k;
                }
            }

            return best;
        }

        private const int Half = 16, Steps = 128;
        private readonly float[] _curve = new float[(Steps + 1) * Half * 2];
        private double _curveFor = -1, _pos = Half;

        private void Curve(double step)
        {
            if (Math.Abs(step - _curveFor) < 1e-6)
                return;
            _curveFor = step;
            double cut = Math.Min(1, 1 / step) * 0.97;
            for (int s = 0; s <= Steps; s++)
            {
                double sum = 0;
                int row = s * Half * 2;
                for (int k = 0; k < Half * 2; k++)
                {
                    double x = k - Half + 1 - (double)s / Steps;
                    double w = Math.Abs(x) >= Half ? 0 : 0.5 + 0.5 * Math.Cos(Math.PI * x / Half);
                    double y = Math.Abs(x) < 1e-9 ? cut : Math.Sin(Math.PI * x * cut) / (Math.PI * x);
                    _curve[row + k] = (float)(y * w);
                    sum += y * w;
                }

                for (int k = 0; k < Half * 2; k++)
                    _curve[row + k] /= (float)sum;
            }
        }

        public bool Read(float[] to)
        {
            double pitch = Math.Pow(2, Math.Max(Lowest, Math.Min(Highest, Semitones)) / 12);
            double speed = Math.Max(Slowest, Math.Min(Fastest, Speed));
            double step = _rate * pitch / Opus.Rate;
            Curve(step);
            bool any = false;
            for (int i = 0; i < to.Length; i++)
            {
                while (!_done && (int)_pos + Half + 1 >= _longHave)
                    Stretch(speed / pitch);
                int at = (int)_pos;
                if (at + Half + 1 >= _longHave)
                {
                    to[i] = 0;
                    continue;
                }

                any = true;
                int row = (int)((_pos - at) * Steps + 0.5) * Half * 2;
                float sum = 0;
                for (int k = 0; k < Half * 2; k++)
                    sum += _long[at - Half + 1 + k] * _curve[row + k];
                to[i] = sum;
                _pos += step;
            }

            int old = (int)_pos - Half;
            if (old > 8192)
            {
                Array.Copy(_long, old, _long, 0, _longHave - old);
                _longHave -= old;
                _pos -= old;
            }

            return any;
        }

        public double Heard => Math.Max(0, (_dropped + _at) / _rate);
    }
}
