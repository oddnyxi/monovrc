using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Mono.Player
{
    public sealed class Foot
    {
        public Vector3 At, From, To;
        public float Yaw, FromYaw, ToYaw, Part = 1, Lift;
        public bool Down => Part >= 1;
    }

    public sealed class Spring
    {
        public Vector3 X, V;

        public void To(Vector3 goal, float speed, float dt)
        {
            float e = MathF.Exp(-speed * dt);
            var d = X - goal;
            var t = (V + d * speed) * dt;
            X = goal + (d + t) * e;
            V = (V - t * speed) * e;
        }

        public void Loose(Vector3 goal, float speed, float dt, float damp = .8f)
        {
            for (int i = 0; i < 2; i++)
            {
                V += ((goal - X) * speed * speed - V * (2 * damp * speed)) * (dt / 2);
                X += V * (dt / 2);
            }
        }
    }

    public sealed partial class Brain
    {
        private const float D = MathF.PI / 180;
        public readonly Skeleton Me = new();
        public Vector3 Root;
        public float Yaw;
        public Seen You;
        public volatile bool Follow = true, React = true, Copy;
        public Vector3? Go;
        public float Near = 1.5f;
        public Action<string> Tell = _ => { };
        public Action<string> Say = _ => { };
        public string Doing => _act ?? "";
        public double Now { get; private set; }

        private readonly Foot[] _feet = { new(), new() };
        private readonly Spring _hips = new(), _tilt = new(), _look = new(), _lean = new(), _body = new(), _pace = new();
        private readonly Spring[] _hands = { new(), new() }, _wrist = { new(), new() }, _twist = { new(), new() };
        private readonly Random _dice = new();
        private float _walk;
        private bool _moving;
        private string _act;
        private double _from, _until;
        private float _height;
        private float _fall;
        private float _mix;
        private readonly float[] _copy = new float[49];

        private struct Want
        {
            public Vector3 Hips;
            public Vector3 Tilt;
            public Vector3 Lean;
            public Vector3 Look;
            public Vector3 L, R;
            public Vector3 LWrist, RWrist;
            public float LTwist, RTwist;
            public float Quick;
            public Vector3? LFoot, RFoot;
            public float Apart;
            public float Tap;
            public Vector2 Sole;
        }

        private static float Sin(double t, double perSecond, double shift = 0) => (float)Math.Sin(2 * Math.PI * (t * perSecond + shift));

        private static float Drift(double t, int which) => (float)(
            Math.Sin(t * .53 + which * 2.1) + .6 * Math.Sin(t * 1.13 + which * 4.7) + .35 * Math.Sin(t * 2.39 + which)) / 1.95f;

        public Brain()
        {
            _hips.X = new Vector3(0, .95f, 0);
            for (int s = 0; s < 2; s++)
                _hands[s].X = new Vector3(s == 0 ? -.27f : .27f, .86f, .06f);
        }

        public volatile Ground Ground;
        private double _ghost = -1, _stuck, _wayAt = -9;
        private List<Vector3> _way;
        private Vector3 _wayTo;

        private Vector3 Round(Vector3 goal, out float rest)
        {
            rest = 0;
            if (Ground is not Ground g || Now < _ghost || Flat(goal - Root).Length() < .3f)
            {
                _way = null;
                return goal;
            }

            if (Now - _wayAt > .5 && (_way == null || Vector3.Distance(goal, _wayTo) > .4f || Now - _wayAt > 3))
            {
                _wayAt = Now;
                _wayTo = goal;
                _way = g.Clear(Root, goal) ? null : g.Way(Root, goal);
            }

            if (_way == null)
                return goal;
            while (_way.Count > 1 && (Flat(_way[0] - Root).Length() < .25f || Now - _cut > .1 && g.Clear(Root, _way[1])))
                _way.RemoveAt(0);
            _cut = Now - _cut > .1 ? Now : _cut;
            if (_way.Count <= 1 && Flat(_way[0] - Root).Length() < .3f)
            {
                _way = null;
                return goal;
            }

            for (int i = 1; i < _way.Count; i++)
                rest += Vector3.Distance(_way[i - 1], _way[i]);
            return _way[0];
        }

        private Vector3? _place, _placeBy;
        private bool _crowded;
        private double _below, _placeAt, _togoAt;
        private double _gaveUp = -99;
        private float _togo;

        private float? Beside(Ground g)
        {
            for (int k = 0; k < 8; k++)
                if (g.Floor(Root + Seen.Ahead(k * 45) * .3f, .35f, .35f) is float y)
                    return y;
            return null;
        }

        private Vector3? Place()
        {
            if (Peers.Length == 0)
                return null;
            if (_placeBy is Vector3 by && Vector3.Distance(by, You.At) < .8f && (_place != null || Now - _placeAt < 2))
                return _place;
            _placeBy = You.At;
            _placeAt = Now;
            for (int k = 0; k < 24; k++)
            {
                var at = You.At + Seen.Ahead(_mine * 137.5f + (k % 2 == 0 ? 1 : -1) * (k / 2) * 15) * (Near + (k > 11 ? .7f : 0));
                if (Peers.Any(p => p._place is Vector3 o && Flat(o - at).Length() < .75f || !p._moving && Flat(p.Root - at).Length() < .65f))
                    continue;
                if (Ground is Ground g)
                {
                    var up = new Vector3(0, 1, 0);
                    at.Y = Root.Y;
                    if (g.Floor(at) is not float y || Math.Abs(y - You.Floor) > .4f && Math.Abs(y - Root.Y) > .3f || Flat(g.Out(at) - at).Length() > .02f || g.Free(new Vector3(You.At.X, Root.Y, You.At.Z) + up, at + up) < 1)
                        continue;
                }

                return _place = at;
            }

            return _place = null;
        }

        private double _cut;
        private readonly Spring _rise = new();

        public void Appear(Vector3 at, float yaw)
        {
            if (Ground is Ground g && You != null)
            {
                Vector3 eye = You.At + new Vector3(0, 1, 0), way = at - You.At, got = at;
                float deepest = 99;
                for (int k = 0; k < 18 && deepest > .4f; k++)
                {
                    var d = Turned(way, (k % 2 == 0 ? 10 : -10) * k);
                    var p = You.At + d * Math.Max(0, g.Free(eye, eye + d) - .3f / Math.Max(.3f, d.Length()));
                    p = g.Out(p);
                    p.Y = g.Floor(p, .5f, 60) ?? You.At.Y;
                    float off = Math.Abs(p.Y - You.At.Y) + (Flat(p - You.At).Length() < .6f ? .3f : 0);
                    if (off < deepest - .05f)
                        (deepest, got) = (off, p);
                }

                at = got;
            }

            Root = at;
            _rise.V = Vector3.Zero;
            Yaw = yaw;
            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                f.At = f.To = f.From = Home(s, .11f);
                f.Yaw = f.ToYaw = Yaw + Out(s);
                f.Part = 1;
            }
        }

        private static float Short(float d) => d - 360 * MathF.Round(d / 360);

        private Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);

        private Vector3 Home(int s, float apart)
        {
            float x = apart, z = 0;
            if (!_moving && _act == null)
                (x, z) = (apart + _stance[s].X, _stance[s].Z);
            return Root + Turned(new Vector3(s == 0 ? -x : x, 0, z), Yaw);
        }

        private float Out(int s) => (s == 0 ? -1 : 1) * (7 + (_moving ? 0 : _stance[s].Y));

        private static Vector3 Turned(Vector3 v, float yaw) =>
            Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * D));

        private Vector3 Local(Vector3 world) => Turned(world - Root, -Yaw);

        public void Tick(float dt)
        {
            Now += dt;
            bool here = You != null && You.Ready(Now) && Now - You.Last < 6;
            Due();
            if (here)
                Notice();
            Curiosity(here);
            Roam(here);
            if (_act != null && Now > _until)
            {
                Tell("finished " + _act);
                _act = null;
            }

            Move(dt, here);
            var w = new Want
            {
                Quick = _pace.X.Length() > .3f ? 15 : 6.5f, Apart = .1f
            };
            Stand(ref w);
            LookAround(ref w, here);
            Walk(ref w);
            Bend(ref w);
            Speaking(ref w);
            if (_act != null)
            {
                if (w.Quick < 13)
                    w.Quick = 11;
                if (_left)
                    Swap(ref w);
                Acts[_act].Do(this, ref w, (Now - _from) * _tempo);
                if (_left)
                    Swap(ref w);
            }

            Springy(ref w);
            Body(w, dt, here);
        }

        private void Move(float dt, bool here)
        {
            Vector3 goal = Root;
            float face = Yaw, most = _stroll > 0 ? 1.05f : 1.4f;
            bool held = _act != null && Acts[_act].Still;
            if (Go is Vector3 spot && !held)
            {
                goal = spot;
                if (Vector3.Distance(Flat(goal), Flat(Root)) < .15f)
                    Go = null;
            }
            else if (here && !You.Nobody && Follow && !held && _stroll < 0 && _see == null)
            {
                float far = Flat(You.At - Root).Length();
                if (far > 30)
                {
                    Tell("you were far away, so I came over");
                    Appear(You.At + Seen.Ahead(You.Yaw) * 2, You.Yaw + 180);
                    far = 2;
                }

                bool wants = Out4 ? far > (Free ? 18 : 7.5f) || far < .5f : _moving ? far > Near + .15f || far < .75f : far > Near + 1 || far < .55f;
                _crowded = Peers.Any(p => p._mine < _mine && Math.Abs(p.Root.Y - Root.Y) < 1.2f && Flat(p.Root - Root).Length() < (_crowded ? .8f : .6f));
                if (_crowded && far < Near + 2)
                {
                    if (Place() is Vector3 own && Flat(own - Root).Length() < .3f)
                        _placeBy = null;
                    wants = true;
                }

                if (wants)
                {
                    var away = Flat(Root - You.At);
                    away = away.LengthSquared() < .01f ? Seen.Ahead(You.Yaw) : Vector3.Normalize(away);
                    goal = Place() ?? You.At + away * Near;
                    if (far > 3.2f && You.Trail.Count > 2)
                    {
                        int k = 0;
                        for (int i = 0; i < You.Trail.Count; i++)
                            if (Vector3.Distance(You.Trail[i], Root) <= Vector3.Distance(You.Trail[k], Root) + .01f)
                                k = i;
                        if (Vector3.Distance(You.Trail[k], Root) < far)
                            goal = You.Trail[Math.Min(k + 3, You.Trail.Count - 1)];
                    }
                }

                most = far > 6 ? 4.2f : far > 3.5f ? 2.8f : 1.5f;
            }

            goal = Round(goal, out float rest);
            var d = Flat(goal - Root);
            float dist = d.Length();
            if (here && dist > .3f)
            {
                var them = Flat(You.At - Root);
                float along = Vector3.Dot(them, d / dist), side = d.X / dist * them.Z - d.Z / dist * them.X;
                if (along > 0 && along < Math.Min(dist, 1.8f) && Math.Abs(side) < .8f)
                {
                    var across = new Vector3(d.Z, 0, -d.X) / dist * (side >= 0 ? 1 : -1);
                    d = Vector3.Normalize(d / dist + across * (1.5f * (.95f - Math.Abs(side)) / Math.Max(.45f, along))) * dist;
                }
            }

            _moving = dist > .06f;
            var speed = dist < .02f ? Vector3.Zero : d / dist * Math.Min(most, (dist + rest) * 2.2f);
            foreach (var o in Peers)
            {
                var off = Flat(Root - o.Root);
                float gap = off.Length();
                float room = dist > 1 ? .5f : .85f;
                if (gap > room || Math.Abs(o.Root.Y - Root.Y) > 1.2f || held)
                    continue;
                off = gap < .02f ? Seen.Ahead(_mine * 40) : off / gap;
                speed += off * (room - gap) * 4;
                _moving |= gap < .55f;
            }

            _pace.To(speed, dist > .5f && _pace.X.Length() < speed.Length() ? 3.2f : 6, dt);
            float pace = _pace.X.Length();
            float floor = here && Follow && Ground == null ? You.Floor : Root.Y;
            if (Ground is Ground solid)
            {
                var before = Root;
                Root += _pace.X * dt;
                if (Now > _ghost)
                {
                    var clear = solid.Out(Root);
                    if (Vector3.Distance(clear, Root) < .08f)
                        Root = clear;
                    else if (Vector3.Distance(solid.Out(clear), clear) > .05f)
                    {
                        Root = before;
                        _pace.X *= .5f;
                    }
                    else
                    {
                        var off = clear - before;
                        Root = before + off * Math.Min(1, 1.6f * dt / Math.Max(.001f, off.Length()));
                    }
                }

                float? mine = solid.Floor(Root, Ground.Up);
                if (here && Follow && Flat(You.At - Root).Length() <= 4)
                {
                    float? under = solid.Floor(new Vector3(You.At.X, You.Floor, You.At.Z), .5f, 30);
                    bool known = under is float u && Math.Abs(u - You.Floor) < .3f;
                    if (!known && You.Grounded(under))
                        mine = You.Floor;
                }

                float level = Root.Y;
                if (here && !You.Nobody)
                {
                    float? below = solid.Floor(new Vector3(You.At.X, You.Floor, You.At.Z), .5f, 30);
                    level = You.Grounded(below) ? You.Floor : below is float b && b < Root.Y + 1 ? b : Root.Y;
                }

                mine ??= solid.Floor(Root, .5f, 60);
                if (mine == null && here && You.Nobody && solid.Floor(before) != null)
                    Root = before;
                if (here && Now > _ghost && mine is float next && Math.Abs(next - level) > (You.Nobody ? .62f : .42f) && Flat(You.At - Root).Length() < 7
                    && Math.Abs(next - level) > Math.Abs(Root.Y - level) + .01f)
                {
                    Root = new Vector3(before.X, Root.Y, before.Z);
                    _pace.V = Vector3.Zero;
                    _pace.X *= .5f;
                    mine = solid.Floor(Root, .06f, .4f) ?? Root.Y;
                }

                if (here && !You.Nobody && Now > _ghost && mine > level + .7f && mine > Root.Y + .02f)
                {
                    Root = new Vector3(before.X, Root.Y, before.Z);
                    mine = solid.Floor(Root, .06f, .4f) ?? Root.Y;
                }

                if (here && Now < _ghost && mine > level + .42f && mine > Root.Y + .02f)
                    mine = Root.Y;
                if (mine is float low && low < Root.Y - .5f)
                    mine = Math.Abs(low - level) < Math.Abs(Root.Y - level) - .2f ? low : Beside(solid) ?? Root.Y;
                floor = mine ?? floor;
                _below = here && Follow && level - Root.Y > .9f && Flat(You.At - Root).Length() < 7 ? _below + dt : 0;
                if (_below > 7)
                {
                    _below = 0;
                    Appear(You.At + Seen.Ahead(_mine * 137.5f) * Near, Yaw);
                    floor = Root.Y;
                }

                _stuck = dist > .5f && Flat(Root - before).Length() < .25f * dt ? _stuck + dt : Math.Max(0, _stuck - dt * 2);
                if (_stuck > 2)
                {
                    _stuck = 0;
                    if (Go != null && Now - _gaveUp > 12)
                        Go = null;
                    else
                        _ghost = Now + 2.5;
                    _gaveUp = Now;
                }

                if (dist + rest < .6f || dist + rest < _togo - .4f || Now < _ghost)
                    (_togo, _togoAt) = (dist + rest, Now);
                else if (dist + rest > _togo + 1.5f)
                    _togo = dist + rest;
                if (Now - _togoAt > 6)
                    (_ghost, _togoAt) = (Now + 2.5, Now);
            }
            else
                Root += _pace.X * dt;
            _rise.X.X = Root.Y;
            _rise.To(new Vector3(floor, 0, 0), pace > .3f ? 8 : 4, dt);
            Root.Y = _rise.X.X;
            if (pace > .8f && dist > 1.2f)
                face = MathF.Atan2(_pace.X.X, _pace.X.Z) / D;
            else if (_see is Vector3 see && _seeFrom > 0)
                face = MathF.Atan2(see.X - Root.X, see.Z - Root.Z) / D;
            else if (Visiting && Go == null)
                face = MathF.Atan2(_with.Root.X - Root.X, _with.Root.Z - Root.Z) / D;
            else if (_stroll > 0)
                face = _strollFace;
            else if (here && !held)
            {
                if (!You.Nobody)
                    face = MathF.Atan2(You.At.X - Root.X, You.At.Z - Root.Z) / D;
                if (Chatting && _speaker is { } s2)
                    face += Math.Clamp(Short(MathF.Atan2(s2.Root.X - Root.X, s2.Root.Z - Root.Z) / D - face), You.Nobody ? -180 : -50, You.Nobody ? 180 : 50);
            }

            float turn = Short(face - Yaw);
            if (_moving || Math.Abs(turn) > 32 || _turning)
            {
                _turning = Math.Abs(turn) > 4;
                _spin += (Math.Clamp(turn * 3.6f, -210, 210) - _spin) * Math.Min(1, dt * 9);
                Yaw = Short(Yaw + _spin * dt);
            }

            else
                _spin = 0;
            Steps(dt, pace);
            if (_height > 0 || _fall > 0)
            {
                _height = Math.Max(0, _height + _fall * dt);
                _fall = _height > 0 ? _fall - 9.8f * dt : 0;
                if (_height <= 0)
                    _landed = Now;
            }
        }

        private bool _turning;

        public void Jump(float speed = 2.9f)
        {
            if (_height > 0 || Now < _squat + .4)
                return;
            _squat = Now;
            Soon(.24, () => _fall = speed);
        }

        private double _squat = -9, _landed = -9;
        private float _spin;
        private bool _left;
        private float _tempo = 1;

        private void Springy(ref Want w)
        {
            double a = Now - _squat, b = Now - _landed;
            if (a < .24)
                w.Hips.Y -= .2f * MathF.Sin(MathF.PI / 2 * (float)(a / .2));
            else if (b < .35)
                w.Hips.Y -= .13f * MathF.Sin(MathF.PI * (float)(b / .35));
            if (_height > 0)
            {
                w.L += new Vector3(-.08f, .16f, .06f);
                w.R += new Vector3(.08f, .16f, .06f);
                w.Quick = 13;
            }
            else if (a < .24)
            {
                w.L.Z -= .2f;
                w.R.Z -= .2f;
                w.Quick = 13;
            }
        }

        private float _apart = .11f;

        private void Steps(float dt, float pace)
        {
            float time = pace < .3f ? .42f : Math.Clamp(.46f - .07f * pace, .2f, .4f);
            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                var other = _feet[1 - s];
                var home = Home(s, _apart);
                if (!f.Down)
                {
                    float behind = other.Down ? Flat(Home(1 - s, _apart) - other.At).Length() : 0;
                    f.Part = Math.Min(1, f.Part + dt / time * (1 + 6 * Math.Max(0, behind - .2f)));
                    f.To = home + _pace.X * (time * (1 - f.Part) + time * .5f);
                    f.ToYaw = Yaw + Out(s);
                    float e = f.Part * f.Part * (3 - 2 * f.Part);
                    f.At = Vector3.Lerp(f.From, f.To, e);
                    f.Yaw = f.FromYaw + Short(f.ToYaw - f.FromYaw) * e;
                    f.Lift = MathF.Sin(MathF.PI * f.Part) * (.05f + Math.Min(.13f, .05f * pace + .15f * Vector3.Distance(f.From, f.To)));
                    if (f.Down)
                        f.Lift = 0;
                    continue;
                }

                bool shift = Now < _shift && pace < .1f;
                float off = Flat(home + _pace.X * time * .15f - f.At).Length(), twist = Math.Abs(Short(Yaw + Out(s) - f.Yaw));
                float limit = pace > .3f ? .1f + .08f * pace : shift ? .035f : .14f;
                bool worse = off + twist / 250 >= Flat(Home(1 - s, _apart) - other.At).Length() + Math.Abs(Short(Yaw + Out(1 - s) - other.Yaw)) / 250;
                bool free = other.Down || (pace > 2.4f || off > .33f) && other.Part > .65f;
                if ((off > limit || twist > (shift ? 7 : 24)) && free && (worse || off > .45f))
                {
                    f.From = f.At;
                    f.FromYaw = f.Yaw;
                    f.Part = 0;
                    _walk = s;
                }

                if (off > 1.2f)
                    f.At = home;
                f.At.Y = Root.Y;
            }
        }

        private void Walk(ref Want w)
        {
            float pace = Math.Min(_pace.X.Length(), 4), part = Math.Min(1, pace / 1.2f);
            if (pace < .05f)
                return;
            var ahead = Turned(_pace.X, -Yaw);
            float l = Local(_feet[1].At).Z, r = Local(_feet[0].At).Z, swing = .45f + .1f * pace;
            w.L += new Vector3(0, Math.Abs(l) * .15f + .07f * Math.Max(0, pace - 2), l * swing);
            w.R += new Vector3(0, Math.Abs(r) * .15f + .07f * Math.Max(0, pace - 2), r * swing);
            w.Tilt += new Vector3(3 * ahead.Z / 1.5f, Math.Clamp((l - r) * -14, -12, 12), 0);
            w.Lean += new Vector3(2 * ahead.Z, Math.Clamp((l - r) * 18, -14, 14), 0);
            float up = Math.Max(_feet[0].Lift, _feet[1].Lift);
            w.Hips = Vector3.Lerp(w.Hips, new Vector3((_feet[0].Down ? -1 : 1) * .02f, -.05f - .02f * pace + up * .25f, .01f), part);
        }

        private static Quaternion Euler(Vector3 v) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, v.Y * D) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, v.X * D)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -v.Z * D);

        private static readonly float[] RestTrunk = new float[15];
        private static readonly float[] RestLeg = { .55f, .03f, 0, .85f, 0, 0, 0, 0 };
        private readonly float[] _legRest = new float[8], _armRest = new float[9];

        private void Body(Want w, float dt, bool here)
        {
            _apart = w.Apart;
            _hips.To(w.Hips + new Vector3(0, .955f, 0), Now - _squat < .7 ? 17 : _pace.X.Length() > .3f ? 11 : 6.5f, dt);
            _tilt.To(w.Tilt, _pace.X.Length() > .3f ? 10 : 6, dt);
            _lean.To(w.Lean, _pace.X.Length() > .3f ? 10 : 5, dt);
            _look.Loose(w.Look, _act != null ? 11 : _headFast, dt, .92f);
            var shake = new Vector3(Drift(Now * 7, 20), Drift(Now * 7, 21), Drift(Now * 7, 22)) * .0012f;
            var mid = Local((_feet[0].At + _feet[1].At) / 2);
            float feetYaw = (Short(_feet[0].Yaw - Yaw) + Short(_feet[1].Yaw - Yaw)) / 2;
            _body.To(new Vector3(mid.X * .5f, 0, mid.Z * .35f), 10, dt);
            Me.Hips = _hips.X + _body.X + shake + new Vector3(0, _height, 0);
            Me.HipsTurn = Euler(_tilt.X + new Vector3(0, Math.Clamp(feetYaw * .5f, -25, 25), 0));

            var chest = Euler(_tilt.X + _lean.X);
            var look = Euler(new Vector3(-_look.X.X, _look.X.Y, _look.X.Z));
            Me.Solve(0, 15, RestTrunk, .12f, 3, r =>
            {
                Me.M[6] = Me.M[7] = Me.M[8] = 0;
                Me.Trunk();
                var a = Skeleton.Log(Quaternion.Inverse(chest) * Me.Turn(B.Chest)) * .6f;
                var b = Skeleton.Log(Quaternion.Inverse(look) * Me.Turn(B.Head));
                (r[0], r[1], r[2], r[3], r[4], r[5]) = (a.X, a.Y, a.Z, b.X, b.Y, b.Z);
                return 6;
            });

            for (int s = 0; s < 2; s++)
            {
                int side = s;
                var f = _feet[s];
                var held = s == 0 ? w.LFoot : w.RFoot;
                var place = held ?? Local(f.At);
                float sole = held != null ? (s == 0 ? w.Sole.X : w.Sole.Y) : f.Down ? 0 : (f.Part < .5f ? 40 : -14) * MathF.Sin(MathF.PI * 2 * Math.Min(f.Part, 1 - f.Part)) * Math.Min(1, _pace.X.Length());
                float lift = held == null ? f.Lift : 0;
                var spot = new Vector3(place.X, (held?.Y ?? place.Y) + lift, place.Z);
                _held[s] = Math.Clamp(_held[s] + (held != null ? dt : -dt) * 4, 0, 1);
                _soles[s].To(held ?? spot, 14, dt);
                if (held == null && _held[s] <= 0)
                    (_soles[s].X, _soles[s].V) = (spot, Vector3.Zero);
                spot = Vector3.Lerp(spot, _soles[s].X, _held[s]);
                if (held == null && f.Down && s == (_left ? 1 : 0))
                    sole -= w.Tap;
                var ankle = spot + new Vector3(0, Skeleton.Ankle + .02f * Math.Max(0, sole) / 20 + _height, 0);
                var turn = Euler(new Vector3(sole, held != null ? (s == 0 ? -12 : 12) : Short(f.Yaw - Yaw), 0));
                Array.Copy(RestLeg, _legRest, 8);
                if (Me.Hips.Y < .5f)
                    (_legRest[0], _legRest[1], _legRest[2], _legRest[3], _legRest[5]) = (-.6f, .8f, -.3f, -.7f, .8f);
                B foot = s == 0 ? B.LFoot : B.RFoot;
                float sole2 = Me.Hips.Y < .3f ? .02f : .12f;
                Me.Solve(Skeleton.Leg + s * 8, 8, _legRest, .035f, 5, r =>
                {
                    Me.LegOf(side);
                    var a = Me[foot] - ankle;
                    var b = Skeleton.Log(Quaternion.Inverse(turn) * Me.Turn(foot)) * sole2;
                    (r[0], r[1], r[2], r[3], r[4], r[5]) = (a.X, a.Y, a.Z, b.X, b.Y, b.Z);
                    return 6;
                });

                _hands[s].Loose(_hips.X + _body.X + new Vector3(0, _height, 0) + (s == 0 ? w.L : w.R), w.Quick * (s == 0 ? .94f : 1), dt);
                _wrist[s].To(s == 0 ? w.LWrist : w.RWrist, 16, dt);
                _twist[s].To(new Vector3(s == 0 ? w.LTwist : w.RTwist, 0, 0), 10, dt);
                var hand = _hands[s].X;
                (_armRest[2], _armRest[3], _armRest[4], _armRest[5]) = (-.4f, .2f, _twist[s].X.X, .5f);
                B wrist = s == 0 ? B.LHand : B.RHand;
                int arm = Skeleton.Arm + s * 9;
                Array.Copy(Me.M, arm, _was, 0, 6);
                Me.Solve(arm, 6, _armRest, .06f, 5, r =>
                {
                    Me.ArmOf(side);
                    var a = Me[wrist] - hand;
                    (r[0], r[1], r[2]) = (a.X, a.Y, a.Z);
                    return 3;
                });
                for (int k = 0; k < 6; k++)
                    Me.M[arm + k] = Math.Clamp(Me.M[arm + k], _was[k] - 6.5f * dt, _was[k] + 6.5f * dt);
                Me.M[arm + 7] = Math.Clamp(_wrist[s].X.X, -1, 1);
                Me.M[arm + 8] = Math.Clamp(_wrist[s].X.Y, -1, 1);
                Me.M[arm + 6] = Math.Clamp(_wrist[s].X.Z, -1, 1);
            }

            Mirror(dt, here);
            Me.All();
        }

        private readonly Spring[] _soles = { new(), new() };
        private readonly float[] _held = new float[2], _was = new float[6];

        private void Mirror(float dt, bool here)
        {
            bool on = Copy && here && _act == null && _pace.X.Length() < .4f;
            _mix = Math.Clamp(_mix + (on ? dt : -dt) * 2.5f, 0, 1);
            if (_mix <= 0)
                return;
            if (here)
            {
                float quick = 1 - MathF.Exp(-14 * dt);
                for (int i = 0; i < 49; i++)
                    _copy[i] += (Other(You.Body.M, i) - _copy[i]) * quick;
                var h = You.Body.Hips;
                _copyHips = Vector3.Lerp(_copyHips, new Vector3(-h.X, h.Y, h.Z), quick);
                var q = You.Body.HipsTurn;
                _copyTurn = Quaternion.Slerp(_copyTurn, new Quaternion(q.X, -q.Y, -q.Z, q.W), quick);
            }

            float m = _mix * _mix * (3 - 2 * _mix);
            for (int i = 0; i < 49; i++)
                Me.M[i] += (_copy[i] - Me.M[i]) * m;
            Me.Hips = Vector3.Lerp(Me.Hips, _copyHips, m);
            Me.HipsTurn = Quaternion.Slerp(Me.HipsTurn, _copyTurn, m);
        }

        private Vector3 _copyHips = new(0, .955f, 0);
        private Quaternion _copyTurn = Quaternion.Identity;

        private static float Other(float[] m, int i) => i < 15
            ? (i % 3 == 0 ? m[i] : -m[i])
            : i < Skeleton.Arm
            ? m[i < 23 ? i + 8 : i - 8]
            : m[i < 40 ? i + 9 : i - 9];
    }
}
