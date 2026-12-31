using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Mono.Player
{
    public sealed partial class Brain
    {
        private float Some(double from, double to) => (float)(from + (to - from) * _dice.NextDouble());
        private bool Maybe(double part) => _dice.NextDouble() < part;

        private readonly List<(double at, Action what)> _soon = new();

        private void Soon(double seconds, Action what)
        {
            bool down = _act is "sit" or "crouch";
            _soon.Add((Now + seconds, () =>
            {
                if (down || _act is not ("sit" or "crouch"))
                    what();
            }));
        }

        private void Due()
        {
            for (int i = _soon.Count - 1; i >= 0; i--)
                if (_soon[i].at <= Now)
                {
                    var what = _soon[i].what;
                    _soon.RemoveAt(i);
                    what();
                }
        }

        private static readonly (string name, double often, Vector3 l, Vector3 r, float lTwist, float rTwist)[] Holds =
        {
            ("loose", 4, new(-.25f, -.1f, .06f), new(.25f, -.1f, .06f), -.1f, -.1f),
            ("loose", 3, new(-.23f, -.09f, .1f), new(.27f, -.09f, .02f), -.1f, -.1f),
            ("crossed", 2, new(.09f, .27f, .2f), new(-.08f, .31f, .23f), 0, 0),
            ("one on the hip", 2, new(-.25f, -.1f, .05f), new(.2f, .07f, .03f), -.1f, -.5f),
            ("behind", 1.5, new(-.05f, .03f, -.17f), new(.05f, .05f, -.18f), -.3f, -.3f),
            ("together", 2, new(-.03f, .02f, .21f), new(.03f, .04f, .22f), -.1f, -.1f),
            ("pockets", 2.5, new(-.2f, -.02f, .1f), new(.2f, -.02f, .1f), -.35f, -.35f),
            ("holding an arm", 1.5, new(.12f, .16f, .17f), new(.24f, -.09f, .06f), -.1f, -.1f),
        };

        private int _hold;
        private bool _other;
        private double _holdUntil;
        private float _over = .6f;
        private readonly Spring _overNow = new();
        private readonly Vector3[] _stance = new Vector3[2];
        private double _shift;

        private void NewHold()
        {
            _holdUntil = Now + Some(7, 24);
            _over = Maybe(.15) ? Some(-.2, .2) : (_over > 0 ? -1 : 1) * Some(.55, 1);
            if (Maybe(.6))
            {
                double all = Holds.Sum(h => h.often), at = _dice.NextDouble() * all;
                int i = 0;
                while ((at -= Holds[i].often) > 0 && i < Holds.Length - 1)
                    i++;
                _hold = i;
                _other = Maybe(.5);
            }

            int free = _over > 0 ? 0 : 1;
            _stance[1 - free] = new Vector3(0, Some(-2, 5), 0);
            _stance[free] = new Vector3(Some(-.01, .07), Some(4, 20), Some(-.05, .13));
            _shift = Now + 1.6;
        }

        private void Stand(ref Want w)
        {
            if (Now > _holdUntil && _act == null && !_moving)
                NewHold();
            _overNow.To(new Vector3(_moving ? 0 : _over, 0, 0), 3.4f, .02f);
            float o = _overNow.X.X;
            w.Hips = new Vector3(.055f * o + .006f * Drift(Now * .6, 1), -.012f - .016f * Math.Abs(o), .008f * Drift(Now * .5, 2));
            w.Tilt = new Vector3(1.1f * Drift(Now * .4, 3), 4 * o + 1.5f * Drift(Now * .3, 4), -4.5f * o);
            w.Lean = new Vector3(1.1f * Sin(Now, .23) + 2, -3 * o + 1.5f * Drift(Now * .35, 5), 6.5f * o);
            var h = Holds[_hold];
            var (l, r, lt, rt) = (h.l, h.r, h.lTwist, h.rTwist);
            if (_other)
                (l, r, lt, rt) = (new Vector3(-r.X, r.Y, r.Z), new Vector3(-l.X, l.Y, l.Z), rt, lt);
            if (_pace.X.Length() > .3f && h.name != "pockets")
                (l, r, lt, rt) = (Holds[0].l, Holds[0].r, -.1f, -.1f);
            float breath = .004f * Sin(Now, .23, -.08);
            w.L = l + new Vector3(.007f * Drift(Now * .7, 6), breath + .005f * Drift(Now * .6, 7), .01f * Drift(Now * .5, 8));
            w.R = r + new Vector3(.007f * Drift(Now * .7, 9), breath + .005f * Drift(Now * .6, 10), .01f * Drift(Now * .5, 11));
            (w.LTwist, w.RTwist) = (lt, rt);
        }

        private enum At { Face, Along, Aside, Floor, Hands, Up, Peer }

        private At _at;
        private Brain _peer;
        private double _atUntil;
        private Vector3 _aside;
        private Vector2 _head;
        private float _headFast = 8;
        private double _thinkUntil = -1;

        public void Think(double seconds)
        {
            _thinkUntil = Now + seconds;
            _atUntil = Now + .3;
        }

        private volatile Brain _speaker;
        private double _chatUntil = -1;

        private bool Chatting => _speaker != null && Now < _chatUntil && !Listening && Now >= _thinkUntil;

        public void Attend(Brain who, double seconds)
        {
            if (Vector3.Distance(who.Root, Root) > 9)
                return;
            _speaker = who;
            _chatUntil = Now + seconds + 7;
            if (Listening || Now < _thinkUntil)
                return;
            _peer = who;
            _at = At.Peer;
            _atUntil = Now + seconds;
            _headFast = Some(4, 8);
        }

        private bool Listening => You != null && Now - You.Spoke < .7;

        private void NewLook(bool here)
        {
            var was = _at;
            if (Now < _thinkUntil)
                _at = Maybe(.6) ? At.Up : At.Aside;
            else if (!here)
                _at = At.Aside;
            else
            {
                bool eye = Vector3.Dot(Vector3.Transform(Vector3.UnitZ, You.Body.Turn(B.Head)), Local2You()) > .9f;
                double face = Listening ? .9 : Talking ? .62 : eye ? .62 : .42, d = _dice.NextDouble();
                _at = d < face || was != At.Face && Maybe(.5) ? At.Face
                    : Maybe(.35) ? At.Along : Maybe(.62) ? At.Aside : Maybe(.5) ? At.Floor : At.Hands;
            }

            if (Chatting)
            {
                double d = _dice.NextDouble();
                if (d < (Talking ? .88 : .98))
                {
                    _at = At.Peer;
                    _peer = d < (Talking ? .4 : .92) ? _speaker : Peers.Where(p => Vector3.Distance(p.Root, Root) < 6).OrderBy(_ => _dice.Next()).FirstOrDefault() ?? _speaker;
                }
            }
            else if (!Listening && Now >= _thinkUntil && Peers.Length > 0 && Maybe(_mine == 1 ? .12 : .4))
            {
                _peer = Peers.Where(p => p.Now > 1).OrderBy(p => Vector3.Distance(p.Root, Root) * Some(.6, 1.5)).FirstOrDefault();
                if (_peer != null && Vector3.Distance(_peer.Root, Root) < 5)
                    _at = At.Peer;
            }

            _atUntil = Now + (_at == At.Face ? Some(1.6, 5) : _at == At.Hands ? Some(.8, 1.5) : Some(.6, 2.2));
            _aside = new Vector3(Some(.5, 2.6) * (Maybe(.5) ? 1 : -1), _at == At.Up ? Some(.5, .9) : Some(-.5, .35), 1.7f);
            _headFast = Some(5.5, 9.5);
        }

        private Vector3 Local2You()
        {
            var d = Root + new Vector3(0, 1.6f, 0) - You.Head;
            d = Turned(d, -You.Yaw);
            return d.LengthSquared() < 1e-6f ? Vector3.UnitZ : Vector3.Normalize(d);
        }

        private void LookAround(ref Want w, bool here)
        {
            here &= You is { Nobody: false };
            if (Now > _atUntil)
                NewLook(here);
            var eyes = Root + Turned(Me[B.Head] + new Vector3(0, .07f, 0), Yaw);
            Vector3 to;
            bool path = _pace.X.Length() > .5f && Drift(Now * .5, 13) > -.25f;
            if (path)
                to = Turned(_pace.X, -Yaw) * 2 + new Vector3(0, -.45f, 0);
            else if (_see is Vector3 see && _seeFrom > 0 && !Listening)
                to = Turned(see + new Vector3(.12f * Drift(Now * 1.2, 30), .1f * Drift(Now, 31), .12f * Drift(Now * 1.1, 32)) - eyes, -Yaw);
            else if (_act is not (null or "sit" or "crouch") && here)
                to = Turned(You.Head - eyes, -Yaw);
            else if (_at == At.Face && here)
                to = Turned(You.Head - eyes, -Yaw);
            else if (_at == At.Along && here)
                to = Turned(You.World(You.Body[B.Head] + Vector3.Transform(Vector3.UnitZ, You.Body.Turn(B.Head)) * 3) - eyes, -Yaw);
            else if (_at == At.Hands && here)
                to = Turned((You.LHand.Y > You.RHand.Y ? You.LHand : You.RHand) - eyes, -Yaw);
            else if (_at == At.Peer && _peer != null)
                to = Turned(_peer.Root + Turned(_peer.Me[B.Head], _peer.Yaw) - eyes, -Yaw);
            else if (_at == At.Floor)
                to = new Vector3(_aside.X * .4f, -1.1f, 1.4f);
            else
                to = _aside;
            float yaw = MathF.Atan2(to.X, to.Z) / D, up = MathF.Atan2(to.Y, Math.Max(new Vector2(to.X, to.Z).Length(), .15f)) / D;
            if (Math.Abs(yaw) > 115)
                yaw = Math.Sign(yaw) * 60;
            var goal = new Vector2(Math.Clamp(up * .8f, _see != null ? -58 : -40, 40), Math.Clamp(yaw * .86f, -68, 68));
            bool act = _act != null;
            if (Math.Abs(goal.X - _head.X) > (act ? 2 : 5) || Math.Abs(goal.Y - _head.Y) > (act ? 3 : 8))
                _head = goal;
            w.Look = new Vector3(
                _head.X + 1.6f * Drift(Now * .55, 14), _head.Y + 2 * Drift(Now * .45, 15),
                3 * Drift(Now * .3, 12) + _overNow.X.X * 2 - _head.Y * .05f);
            if (Now < _thinkUntil)
                w.Look.Z += 6;
            if (Listening)
            {
                w.Look.Z += 5 * Drift(Now * .25, 16);
                w.Lean.X += 2;
                if (Now > _hum)
                {
                    _hum = Now + Some(2.5, 6);
                    _humFrom = Now;
                }
            }

            double k = Now - _humFrom;
            if (k < .9)
                w.Look.X -= 8 * MathF.Max(0, Sin(k, 1.6)) * (k < .45 ? 1 : .6f);
            w.Lean.Y += w.Look.Y * .16f;
        }

        private double _hum, _humFrom = -9;

        private float[] _voice;
        private double _voiceFrom, _handsUntil;
        private float _beat, _loud;
        private int _hands2;
        private static readonly (Vector3? l, Vector3? r, float palm)[] Gestures =
        {
            (new(-.23f, .15f, .3f), new(.23f, .15f, .3f), .45f), (null, new(.21f, .24f, .34f), .3f), (new(-.21f, .22f, .33f), null, .3f),
            (new(-.1f, .2f, .31f), new(.1f, .21f, .31f), .1f), (null, new(.02f, .33f, .2f), 0), (null, new(.4f, .2f, .25f), .6f),
            (new(-.36f, .2f, .24f), new(.36f, .2f, .24f), .7f), (null, null, 0), (null, null, 0)
        };

        public bool Talking => _voice != null && Now - _voiceFrom < _voice.Length * .02;

        public void Talk(float[] loud)
        {
            _voice = loud;
            if (_speaker != null)
                (_chatUntil, _atUntil) = (Now + loud.Length * .02 + 7, 0);
            _voiceFrom = Now;
            _thinkUntil = -1;
            _handsUntil = 0;
            _stroll = -1;
        }

        private void Speaking(ref Want w)
        {
            if (!Talking)
            {
                _loud = 0;
                return;
            }

            float v = _voice[Math.Min(_voice.Length - 1, (int)((Now - _voiceFrom) * 50))];
            _loud += (v - _loud) * (v > _loud ? .35f : .08f);
            _beat += (Math.Max(0, v - _loud * .8f) - _beat) * .25f;
            if (Now > _handsUntil)
            {
                _handsUntil = Now + Some(1, 2.6);
                _hands2 = _dice.Next(Gestures.Length);
            }

            var g = Gestures[_hands2];
            var down = new Vector3(0, -.16f * _beat, .05f * _beat);
            if (g.l is Vector3 l)
                (w.L, w.LTwist, w.LWrist) = (l + down, .1f, new Vector3(-.3f * _beat, 0, g.palm));
            if (g.r is Vector3 r)
                (w.R, w.RTwist, w.RWrist) = (r + down, .1f, new Vector3(-.3f * _beat, 0, g.palm));
            w.Look.X -= 11 * _beat;
            w.Lean.X += 3 * _loud;
            w.Lean.Y += 3 * Drift(Now * 1.1, 17);
            w.Quick = 9.5f;
        }

        private double _stroll = -1, _strollNext = 50, _stillFrom, _around = -1;
        private float _strollFace, _yourYaw, _side = 30;
        private Vector3 _yourSpot;

        private void Roam(bool here)
        {
            if (!here || You.Nobody)
                return;
            if (Vector3.Distance(You.At, _yourSpot) > .35f || Math.Abs(Short(You.Yaw - _yourYaw)) > 30)
            {
                (_yourSpot, _yourYaw, _stillFrom) = (You.At, You.Yaw, Now);
                if (Vector3.Distance(You.At, Root) > 3)
                    _stroll = -1;
            }

            if (Listening || !Follow || !React || Copy || _act is "sit" or "crouch")
                _stroll = -1;
            if (_stroll > 0 && Now > _stroll)
                _stroll = -1;
            double still = Now - _stillFrom;
            if (_act != null || Go != null || _moving || Talking || Listening || !Follow || !React || Copy || _stroll > 0 || Out4)
                return;
            if (Now > _strollNext && still > 12)
            {
                _strollNext = Now + Some(35, 90);
                var spots = You.Trail.Where(t => Math.Abs(t.Y - Root.Y) < .3f && Vector3.Distance(t, You.At) is > 1.1f and < 3.6f
                    && Vector3.Distance(t, Root) > .8f).ToList();
                if (Ground is Ground g)
                    for (int i = 0; i < 24; i++)
                    {
                        var p = You.At + Seen.Ahead(Some(-180, 180)) * Some(1.3, 4.5);
                        var chest = new Vector3(0, .8f, 0);
                        if (g.Floor(p) is not float y || Math.Abs(y - Root.Y) > .25f)
                            continue;
                        p.Y = y;
                        if (Vector3.Distance(p, Root) > .8f && Vector3.Distance(g.Out(p, .35f), p) < .01f && g.Free(Root + chest, p + chest) >= 1
                            && g.Free(You.At + chest, p + chest) >= 1)
                            spots.Add(p);
                    }

                if (spots.Count == 0)
                    return;
                Go = spots[_dice.Next(spots.Count)] + new Vector3(Some(-.15, .15), 0, Some(-.15, .15));
                _stroll = Now + Some(9, 20);
                _strollFace = Some(-180, 180);
                Tell("having a look around");
                return;
            }

            var from = Flat(Root - You.At);
            if (from.Length() < 3.5f && still > 2.2)
            {
                float mine = MathF.Atan2(from.X, from.Z) / D, off = Short(mine - You.Yaw);
                if (Math.Abs(off) > 75)
                {
                    float want = Math.Sign(off) * _side, step = Math.Clamp(want - off, -42, 42);
                    Go = You.At + Seen.Ahead(mine + step) * Math.Max(Near, 1.1f);
                    _around = Now + 4;
                }
                else if (_around > 0)
                {
                    _around = -1;
                    _side = Some(12, 45);
                    Near = Some(1.25, 1.7) + (_mine == 1 ? 0 : _mine % 4 * .45f);
                }
            }
        }

        private readonly Queue<string> _lately = new();
        private static readonly string[] Habits =
        {
            "scratch", "watch", "headset", "neck", "shoulders", "yawn", "hands", "tap", "brush", "peek", "stretch", "shrugoff"
        };

        private void Habit()
        {
            if (_act != null || Now < _idle || _see != null || _moving || Talking || Listening || Now < _thinkUntil)
                return;
            _idle = Now + Some(13, 42);
            var free = Habits.Where(h => !_lately.Contains(h)).ToArray();
            var one = free[_dice.Next(free.Length)];
            _lately.Enqueue(one);
            while (_lately.Count > 7)
                _lately.Dequeue();
            Do(one);
        }

        private static void Swap(ref Want w)
        {
            static Vector3 X(Vector3 v) => new(-v.X, v.Y, v.Z);
            static Vector3 YZ(Vector3 v) => new(v.X, -v.Y, -v.Z);
            (w.L, w.R) = (X(w.R), X(w.L));
            (w.LWrist, w.RWrist) = (w.RWrist, w.LWrist);
            (w.LTwist, w.RTwist) = (w.RTwist, w.LTwist);
            (w.Tilt, w.Lean, w.Look, w.Hips) = (YZ(w.Tilt), YZ(w.Lean), YZ(w.Look), X(w.Hips));
            (w.LFoot, w.RFoot) = (w.RFoot is Vector3 r ? X(r) : null, w.LFoot is Vector3 l ? X(l) : null);
            w.Sole = new Vector2(w.Sole.Y, w.Sole.X);
        }
    }
}
