// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public sealed class Key
    {
        public double T;
        public string Who = "all", Style = "ring", Face = "in", Say = "", Avatar = "";
        public bool Smooth = true;
        public double Radius = 3, Rpm = 4, Height, Spacing, Step, Hop;
        internal double Phase;

        public (int i, int n) Place(int i, int n)
        {
            int half = (n + 1) / 2;
            return Who switch
            {
                "odd" => i % 2 == 0 ? (i / 2, half) : (-1, 0),
                "even" => i % 2 == 1 ? (i / 2, n / 2) : (-1, 0),
                "first" => i < half ? (i, half) : (-1, 0),
                "second" => i >= half ? (i - half, n - half) : (-1, 0),
                _ => (i, n)};
        }
    }

    public sealed class Show
    {
        public const double Snap = 0.3;

        private static readonly double Unit = 60 / (2 * Math.PI);
        public double Bpm, Beat;
        public double Delay = 0.25;

        public string Around = "";
        public Vec3? Spot;
        public List<Key> Keys = new();

        private readonly Dictionary<(bool odd, bool first), Key[]> _for = new();

        public static Show Read(JsonElement j)
        {
            var s = new Show
            {
                Bpm = N(j, "bpm", 0, 0, 400),
                Beat = N(j, "beat", 0, 0, 60),
                Delay = N(j, "delay", 0.25, 0, 2),
                Around = Cut(S(j, "around", ""), 100)
            };
            if (j.TryGetProperty("spot", out var p) && p.ValueKind == JsonValueKind.Object)
                s.Spot = new Vec3(
                    (float)N(p, "x", 0, -5000, 5000), (float)N(p, "y", 1, -5000, 5000), (float)N(p, "z", 0, -5000, 5000));
            if (j.TryGetProperty("keys", out var l) && l.ValueKind == JsonValueKind.Array)
                foreach (var k in l.EnumerateArray().Take(2000))
                {
                    if (k.ValueKind != JsonValueKind.Object)
                        continue;
                    var style = S(k, "style", "ring");
                    if (!Patterns.Around.Contains(style) && !Patterns.Beside.Contains(style))
                        style = "ring";
                    s.Keys.Add(
                        new Key {
                            T = N(k, "t", 0, 0, 3600), Who = S(k, "who", "all"), Style = style,
                            Face = S(k, "face", "in"),
                            Smooth = !k.TryGetProperty("smooth", out var m) || m.ValueKind != JsonValueKind.False,
                            Say = Cut(S(k, "say", ""), 144), Avatar = Cut(S(k, "avatar", ""), 200),
                            Radius = N(k, "radius", 3, 0.3, 30), Rpm = N(k, "rpm", 4, -60, 60),
                            Height = N(k, "height", 0, -5, 30), Spacing = N(k, "spacing", 0, 0, 360),
                            Step = N(k, "step", 0, -3, 3), Hop = N(k, "hop", 0, 0, 3)
                        });
                }

            s.Keys = s.Keys.OrderBy(k => k.T).ToList();
            s.Compile();
            return s;
        }

        private static string Cut(string s, int n) => s.Length > n ? s[..n] : s;

        private static string S(JsonElement j, string k, string d) => j.TryGetProperty(k, out var v)
            && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : d;

        private static double N(
            JsonElement j, string k, double d, double min, double max) => j.TryGetProperty(k, out var v)
            && v.ValueKind == JsonValueKind.Number
            && double.IsFinite(v.GetDouble())
            ? Math.Clamp(v.GetDouble(), min, max)
            : d;

        private void Compile()
        {
            foreach (var odd in new[] { true, false })
                foreach (var first in new[] { true, false })
                {
                    var l = Keys.Where(k => k.Who switch
                    {
                        "odd" => odd,
                        "even" => !odd,
                        "first" => first,
                        "second" => !first,
                        _ => true
                    }).Select(k => Copy(k)).ToArray();
                    for (int i = 1; i < l.Length; i++)
                        l[i].Phase = l[i - 1].Phase + Turned(l[i - 1], l[i], l[i].T);
                    _for[(odd, first)] = l;
                }
        }

        private static Key Copy(Key k) => new()
        {
            T = k.T,
            Who = k.Who,
            Style = k.Style,
            Face = k.Face,
            Smooth = k.Smooth,
            Radius = k.Radius,
            Rpm = k.Rpm,
            Height = k.Height,
            Spacing = k.Spacing,
            Step = k.Step,
            Hop = k.Hop
        };

        private static double Turned(Key a, Key b, double t)
        {
            double dt = t - a.T, w = a.Rpm / Unit;
            if (b == null || !b.Smooth || b.T <= a.T)
                return w * dt;
            return w * dt + (b.Rpm / Unit - w) * dt * dt / (2 * (b.T - a.T));
        }

        public (Vec3 off, float yaw)? At(int i, int n, double t, float yaw)
        {
            var l = _for[(i % 2 == 0, i < (n + 1) / 2)];
            if (l.Length == 0 || n < 1)
                return null;
            int k = Array.FindLastIndex(l, x => x.T <= t);
            if (k < 0)
                k = 0;
            var cur = l[k];
            var next = k + 1 < l.Length ? l[k + 1] : null;
            double phase = cur.Phase + Turned(cur, t >= cur.T ? next : null, t);
            var p = Pose(cur, i, n, phase, t, yaw);
            if (!cur.Smooth && k > 0 && t < cur.T + Snap)
                p = Mix(Pose(l[k - 1], i, n, phase, t, yaw), p, (t - cur.T) / Snap);
            if (next != null && next.Smooth && t >= cur.T && next.T > cur.T)
                p = Mix(p, Pose(next, i, n, phase, t, yaw), (t - cur.T) / (next.T - cur.T));
            return p;
        }

        private (Vec3 off, float yaw) Pose(Key k, int i, int n, double phase, double t, float yaw)
        {
            var(at, of) = k.Place(i, n);
            var m = new Motion
            {
                Style = k.Style,
                Radius = k.Radius,
                Rpm = Unit,
                Height = k.Height,
                Spacing = k.Spacing,
                Step = k.Step,
                Face = k.Face,
                Index = Math.Max(0, at),
                Count = Math.Max(1, of)
            };
            bool beside = Patterns.Beside.Contains(k.Style);
            Vec3 Off(double x)
            {
                var o = Patterns.Offset(m, x);
                return beside ? Patterns.Turn(o, yaw) : o;
            }

            var off = Off(phase);
            double ahead = k.Rpm < 0 ? -0.02 : 0.02;
            float face = beside && k.Face == "in" || k.Face == "same"
                ? yaw
                : k.Face == "ahead"
                ? Patterns.Facing(Off(phase + ahead) - off)
                : k.Face == "out"
                ? Patterns.Facing(off)
                : Patterns.Facing(off * -1);
            if (k.Hop > 0 && Bpm > 0)
                off.y += (float)(k.Hop * Math.Abs(Math.Sin(Math.PI * (t - Beat) * Bpm / 60)));
            return (off, face);
        }

        internal static (Vec3 off, float yaw) Mix((Vec3 off, float yaw) a, (Vec3 off, float yaw) b, double u)
        {
            u = Math.Clamp(u, 0, 1);
            u = u * u * (3 - 2 * u);
            float turn = ((b.yaw - a.yaw) % 360 + 540) % 360 - 180;
            return (a.off + (b.off - a.off) * (float)u, a.yaw + turn * (float)u);
        }
    }

    public sealed partial class BotManager
    {
        private volatile Show _show = new();
        private volatile bool _showOn;
        private volatile Dictionary<LocalBot, int> _line = new();
        private System.Diagnostics.Stopwatch _song;
        private double _songFrom, _scrub = -1;
        private double _cued;

        private double SongAt()
        {
            var c = _song;
            var s = System.Threading.Volatile.Read(ref _scrub);
            return _showOn && c != null ? _songFrom + c.Elapsed.TotalSeconds : s;
        }

        private void LineUp(IEnumerable<LocalBot> bots)
        {
            var d = new Dictionary<LocalBot, int>();
            foreach (var b in bots.OrderBy(b => b.UserId, StringComparer.Ordinal))
                d[b] = d.Count;
            _line = d;
        }

        private void Glide()
        {
            foreach (var b in _line.Keys)
                b.SetMotion(b.Motion);
        }

        private (Vec3 off, float yaw)? ShowPose(LocalBot b, float yaw)
        {
            double at = SongAt();
            if (at < 0 || !_line.TryGetValue(b, out var i))
                return null;
            return _show.At(i, _line.Count, _showOn ? Math.Max(0, at - _show.Delay) : at, yaw);
        }

        private void SetShow(JsonElement j) => _show = Show.Read(j);

        private void ShowSeek(JsonElement j)
        {
            if (_showOn)
                return;
            double at = Dbl(j, "at"), was = _scrub;
            if (at < 0 || !double.IsFinite(at))
            {
                if (was >= 0)
                {
                    _scrub = -1;
                    Glide();
                }

                return;
            }

            LineUp(InRoom(j));
            _shuffle = null;
            _scrub = at;
            if (was < 0)
                Glide();
        }

        private void ShowStart(double from, System.Diagnostics.Stopwatch clock)
        {
            _songFrom = from;
            _cued = from - 0.001;
            _song = clock;
            _scrub = -1;
            _shuffle = null;
            _showOn = true;
            Glide();
        }

        private void ShowEnd()
        {
            if (!_showOn)
                return;
            _showOn = false;
            _song = null;
            Glide();
        }

        private void Cues(double at)
        {
            var due = _show.Keys.Where(k => k.T > _cued && k.T <= at && (k.Say != "" || k.Avatar != "")).ToList();
            _cued = at;
            if (due.Count == 0)
                return;
            var line = _line;
            foreach (var k in due)
            {
                var who = line.Where(x => k.Place(x.Value, line.Count).i >= 0).Select(x => x.Key).ToList();
                if (who.Count == 0)
                    continue;
                if (k.Say != "")
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            who[0].Say(k.Say);
                        }
                        catch
                        {
                        }
                    });
                if (AvatarId(k.Avatar)is { } id)
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await WearAll(Mine().Where(a => who.Contains(a.Bot)).Select(a => (a, id)).ToList());
                        }
                        catch
                        {
                        }
                    });
            }
        }
    }
}
