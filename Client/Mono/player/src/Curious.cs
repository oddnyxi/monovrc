using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Mono.Player
{
    public sealed record Thing(string Name, Vector3 Lo, Vector3 Hi)
    {
        public Vector3 Mid => (Lo + Hi) / 2;

        public float Away(Vector3 p) => Vector3.Distance(p, Vector3.Clamp(p, Lo, Hi));

        public static List<Thing> Load(string file)
        {
            var l = new List<Thing>();
            foreach (var x in File.ReadLines(file).Select(s => s.Split('\t')).Where(x => x.Length == 7))
            {
                float F(int i) => float.Parse(x[i], System.Globalization.CultureInfo.InvariantCulture);
                l.Add(new Thing(x[0], new Vector3(F(1), F(2), F(3)), new Vector3(F(4), F(5), F(6))));
            }

            return l;
        }
    }

    public sealed partial class Brain
    {
        public volatile IReadOnlyList<Thing> Things = Array.Empty<Thing>();

        public volatile Brain[] Peers = Array.Empty<Brain>();

        private int _mine = 1;

        public int Seat;
        private volatile Thing _goingTo;

        public void Apart(int n)
        {
            _mine = n;
            Seat = n - 1;
            Near = 1.3f + n % 4 * .45f;
            _exploreNext = 5 + n * 1.7;
            _strollNext = 30 + n * 5;
            _side = 15 + n * 23 % 60;
        }

        private readonly Queue<Thing> _known = new();
        private Vector3? _see;
        private Vector3 _seeSpot;
        private double _seeFrom = -1, _seeUntil, _exploreNext = 14, _outUntil = -1;
        private float _seeWay = 1;
        private bool _touch;

        private bool Out4 => _see != null || Now < _outUntil || Free && Now - You.Spoke > 7;

        public bool Free;

        public bool Inspect(Thing t, double seconds = 0)
        {
            if (Ground is not Ground g || Copy)
                return false;
            Vector3 mid = t.Mid, half = (t.Hi - t.Lo) / 2, best = default, look = default;
            var spots = new List<(float cost, Vector3 p, Vector3 look)>();
            for (int k = 0; k < 24; k++)
            {
                var d = Seen.Ahead(k * 15);
                float edge = Math.Min(Math.Abs(d.X) < .01f ? 99 : half.X / Math.Abs(d.X), Math.Abs(d.Z) < .01f ? 99 : half.Z / Math.Abs(d.Z));
                foreach (float gap in new[] { .4f, .55f, .75f, 1 })
                {
                    var p = new Vector3(mid.X, Root.Y, mid.Z) + d * (edge + gap);
                    if (g.Floor(p) is not float y || Math.Abs(y - Root.Y) > .3f)
                        continue;
                    p.Y = y;
                    float cost = Vector3.Distance(p, Root) + gap * 1.5f;
                    if (You is { Nobody: false } && Flat(p - You.At).Length() < .65f || Vector3.Distance(g.Out(p, .27f), p) > .01f)
                        continue;
                    var at = new Vector3(mid.X, 0, mid.Z) + d * Math.Max(0, edge - .25f);
                    at.Y = t.Hi.Y < y + 1.35f ? t.Hi.Y - .05f : Math.Clamp(mid.Y, Math.Max(t.Lo.Y, y + .5f), Math.Max(t.Lo.Y, y + .5f) + 1.4f);
                    var eye = p + new Vector3(0, 1.5f, 0);
                    if (g.Free(eye, eye + (at - eye) * .8f) < 1)
                        continue;
                    spots.Add((cost, p, at));
                    break;
                }
            }

            float good = -1;
            foreach (var (cost, p, at) in spots.OrderBy(x => x.cost).Take(5))
                if (g.Clear(Root, p) || g.Way(Root, p, 900) != null)
                {
                    (good, best, look) = (cost, p, at);
                    break;
                }

            if (good < 0)
                return false;
            (_see, _seeSpot, _seeFrom) = (look, best, -1);
            _seeUntil = Now + 6 + good * 2.5;
            _wantSee = seconds > 0 ? seconds : Some(4, 8.5);
            _seeWay = Maybe(.5) ? 1 : -1;
            _touch = Maybe(.45);
            _stroll = -1;
            Go = best;
            _known.Enqueue(t);
            _goingTo = t;
            while (_known.Count > Math.Min(You is { Nobody: true } ? 25 : 8, Things.Count / 2))
                _known.Dequeue();
            Tell("going to look at " + t.Name);
            return true;
        }

        private double _wantSee = 5;
        private int _looked;

        public Action<Thing> Saw = _ => { };

        public volatile Thing Wanted;

        public Brain Friend => Visiting ? _with : null;
        private Brain _with;
        private double _withUntil = -1;

        public Brain Visits => Visiting && Go == null && _pace.X.Length() < .1f ? _with : null;

        private bool Visiting => _with != null && Now < _withUntil;

        private bool Visit(Brain p)
        {
            if (Ground is not Ground g)
                return false;
            foreach (int turn in new[] { 0, 25, -25, 50, -50, 80, -80 })
            {
                var at = p.Root + Seen.Ahead(p.Yaw + turn) * 1.15f;
                at.Y = Root.Y;
                if (g.Floor(at) is not float y || Math.Abs(y - Root.Y) > .4f || Flat(g.Out(at) - at).Length() > .02f || !You.Nobody && Flat(at - You.At).Length() < .7f
                    || Peers.Any(o => Flat(o.Root - at).Length() < .7f) || !g.Clear(Root, at) && g.Way(Root, at, 900) == null)
                    continue;
                double there = Vector3.Distance(at, Root) * 1.4 + 1, stay = Some(9, 18);
                Go = at;
                (_with, _withUntil) = (p, Now + there + stay);
                _outUntil = _withUntil;
                _exploreNext = _withUntil + Some(1, 4);
                Attend(p, there + stay);
                p.Attend(this, there + stay);
                Tell("over to one of the others");
                return true;
            }

            return false;
        }

        public void Leave()
        {
            _see = null;
            _withUntil = _outUntil = -1;
            Go = null;
        }

        private void Curiosity(bool here)
        {
            if (_see != null)
            {
                if (Copy || _act != null && Acts[_act].Still || Go == null && _seeFrom < 0 && Flat(Root - _seeSpot).Length() > .5f || Now > _seeUntil || here && Flat(You.At - Root).Length() > (Free ? 20 : 9))
                {
                    if (_seeFrom < 0 && Go != null)
                        Go = null;
                    _see = null;
                    return;
                }

                if (_seeFrom < 0 && Go == null)
                {
                    _seeFrom = Now;
                    if (_goingTo != null)
                        Saw(_goingTo);
                    _seeUntil = Now + _wantSee;
                }

                return;
            }

            if (!here || !Follow || !React || Copy || Things.Count == 0 || Ground == null)
                return;
            if (Now - You.Spoke < 7 || Talking)
            {
                _withUntil = _outUntil = -1;
                _exploreNext = Math.Max(_exploreNext, Now + Some(5, 10));
                return;
            }

            if (Now < _exploreNext || _act != null && Acts[_act].Still || Go != null || _moving || !You.Nobody && Now - _stillFrom < 4)
                return;
            _exploreNext = Now + Some(2, 5);
            if (Wanted is { } wish)
            {
                Wanted = null;
                var name = Memory.Words(wish.Name);
                if (Inspect(wish) || Things.Where(t => t != wish && Memory.Words(t.Name) == name).OrderBy(t => t.Away(Root)).Take(6).Any(t => Inspect(t)))
                {
                    _outUntil = _seeUntil + _wantSee + 7;
                    _exploreNext = _seeUntil + _wantSee + Some(1, 4);
                    return;
                }
            }

            if (Maybe(Free ? .4 : .1))
                foreach (var p in Peers.Where(p => p != _with && !p._moving && Math.Abs(p.Root.Y - Root.Y) < .6f && Vector3.Distance(p.Root, Root) is > 1.6f and < 9
                    && Flat(p.Root - You.At).Length() < (Free ? 15 : 5)).OrderBy(_ => _dice.Next()).Take(3))
                    if (Visit(p))
                        return;
            var near = Things.Where(t => !_known.Contains(t) && (!You.Nobody || Memory.Words(t.Name) != null) && !Peers.Any(p => p._see != null && p._goingTo == t) && t.Away(You.At) < (Free ? 15 : 7) && t.Away(Root) < (Free ? 9 : 6) && t.Lo.Y < Root.Y + 1.9f && t.Hi.Y > Root.Y + .1f)
                .OrderBy(t => t.Away(Root) * Some(.4, 1.6)).Take(8);
            if (You.Nobody && _looked > 2 && Further())
                return;
            foreach (var t in near)
                if (Inspect(t))
                {
                    _looked++;
                    _outUntil = _seeUntil + _wantSee + 7;
                    _exploreNext = _seeUntil + _wantSee + (Free || Maybe(.7) ? Some(1, 4) : Some(15, 35));
                    return;
                }
            if (You.Nobody)
                Further();
        }

        private bool Further()
        {
            if (Ground is Ground g)
                foreach (var t in Things.Where(t => !_known.Contains(t) && Memory.Words(t.Name) != null && t.Away(Root) >= 6).OrderBy(t => t.Away(Root) * Some(.6, 1.4)).Take(3))
                    if (g.Toward(Root, t.Mid) is Vector3 p)
                    {
                        _looked = 0;
                        Go = p;
                        _exploreNext = Now + Some(4, 9);
                        Tell("on to somewhere else");
                        return true;
                    }

            return false;
        }

        private void Bend(ref Want w)
        {
            if (_see is not Vector3 at || _seeFrom < 0)
                return;
            float t = (float)(Now - _seeFrom), left = (float)(_seeUntil - Now);
            float d = Smooth(Math.Min(t / 1.1f, Math.Max(0, left) / .8f));
            var to = Local(at);
            float low = 1.55f - to.Y;
            float bow = Math.Clamp(low * 34, 5, 38) * d, knees = Math.Clamp((low - .75f) * .42f, 0, .3f) * d;
            float side = Smooth(Math.Clamp((t - 1.6f) / 1.2f, 0, 1)) - 2 * Smooth(Math.Clamp((t - 3.6f) / 1.4f, 0, 1));
            side *= _seeWay * d;
            w.Tilt.X += bow * .45f;
            w.Lean.X += bow * .8f;
            w.Lean.Z += 9 * side;
            w.Hips.X += .05f * side;
            w.Hips.Y -= knees;
            w.Hips.Z -= .1f * bow / 38;
            w.Look.Z += 9 * side;
            if (_touch && t > 2.2f && left > .9f)
            {
                float k = Smooth(Math.Min((t - 2.2f) / .8f, (left - .9f) / .6f));
                var hip = _hips.X;
                var reach = to - hip;
                float far = reach.Length();
                if (far > .62f)
                    reach *= .62f / far;
                reach += new Vector3(.02f * Sin(Now, .5), .015f * Sin(Now, .7), 0);
                if (_seeWay > 0)
                    w.R = Vector3.Lerp(w.R, reach, k);
                else
                    w.L = Vector3.Lerp(w.L, reach, k);
            }
            else if (low > .7f && !_touch)
            {
                w.L = Vector3.Lerp(w.L, new Vector3(-.17f, -.24f, .24f), d);
                w.R = Vector3.Lerp(w.R, new Vector3(.17f, -.24f, .24f), d);
            }

            w.Quick = 6;
        }

        private static float Smooth(float x) => x <= 0 ? 0 : x >= 1 ? 1 : x * x * (3 - 2 * x);
    }
}
