using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NebulaLocal.Core;

namespace Mono.Player
{
    public sealed class Seen
    {
        public readonly Skeleton Body = new();
        public int Actor;
        public float Size;
        public bool Met;

        public bool Ready(double now) => Since >= 0 && (Size > .05f || now - Since > 40);
        public Vector3 At, Speed;
        public float Yaw, Floor;
        public double Last = -99, Since = -1, Spoke = -99;
        public Vector3 Head, LHand, RHand, Chest;
        public bool Waving, Low, Nodding, Shaking, Jumped;
        public float HeadHigh = 1.5f;
        public readonly List<Vector3> Trail = new();
        private readonly Swing _l = new(), _r = new(), _nod = new(), _shake = new();
        private double _air = -9;
        private readonly Swing _step = new();

        public bool Nobody { get; private set; }

        public static Seen Spot() => new() { Nobody = true, Actor = -1, Size = 1, Since = 0, Met = true };

        public void Stand(Vector3 at, double now) => (At, Floor, Walked, Last) = (at, at.Y, at.Y, now);

        public float Walked = float.NaN;

        public bool Grounded(float? under) => under is float u && Floor - u < .35f || Math.Abs(Walked - Floor) < .4f || float.IsNaN(Walked) && under == null;

        public static Vector3 Ahead(float yaw) => new(MathF.Sin(yaw * MathF.PI / 180), 0, MathF.Cos(yaw * MathF.PI / 180));

        private sealed class Swing
        {
            private float _far;
            private int _way;
            private readonly Queue<double> _turns = new();

            public int Turns(double now, float v, float least, double window)
            {
                if (_way == 0)
                    _way = 1;
                if ((v - _far) * _way > 0)
                    _far = v;
                else if ((_far - v) * _way > least)
                {
                    _way = -_way;
                    _far = v;
                    _turns.Enqueue(now);
                }

                while (_turns.Count > 0 && now - _turns.Peek() > window)
                    _turns.Dequeue();
                return _turns.Count;
            }

            public void Clear() => _turns.Clear();
        }

        public Vector3 World(Vector3 p) => At
            + Vector3.Transform(p * Size, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw * MathF.PI / 180));

        public void Take(byte[] b, double now)
        {
            int at = PoseReader.Find(b);
            if (at < 0)
                return;
            var (p, q) = PoseReader.Read(b, at);
            var here = new Vector3(p.x, p.y, p.z);
            double dt = now - Last;
            if (Since < 0 || dt > 3 || Vector3.Distance(here, At) > 6)
            {
                Speed = Vector3.Zero;
                Trail.Clear();
                Floor = here.Y;
                Walked = float.NaN;
                _step.Clear();
                Since = now;
            }
            else if (dt > .01)
                Speed = Vector3.Lerp(Speed, (here - At) / (float)dt, .4f);
            At = here;
            Last = now;
            Yaw = 2 * MathF.Atan2(q.y, q.w) * 180 / MathF.PI;
            if (Math.Abs(Speed.Y) < .8f)
                Floor += (here.Y - Floor) * .5f;
            Jumped = false;
            if (here.Y - Floor > .3f && Speed.Y > .8f && now - _air > 1.5)
            {
                _air = now;
                Jumped = true;
            }

            if (Trail.Count == 0 || Vector3.Distance(Trail[^1], here) > .3f)
            {
                Trail.Add(new Vector3(here.X, Floor, here.Z));
                if (Trail.Count > 200)
                    Trail.RemoveAt(0);
            }

            if (!Packet.Read(b, Body, ref Size))
            {
                Head = here + new Vector3(0, 1.5f, 0);
                return;
            }

            int steps = _step.Turns(now, Body[B.LFoot].Z - Body[B.RFoot].Z, .18f, 1.6);
            if (steps >= 2 && Math.Abs(Speed.Y) < .8f && new Vector2(Speed.X, Speed.Z).Length() > .5f)
                Walked = here.Y;
            Head = World(Body[B.Head] + new Vector3(0, .07f, 0));
            LHand = World((Body[B.LHand] + Body[B.LTip]) / 2);
            RHand = World((Body[B.RHand] + Body[B.RTip]) / 2);
            Chest = World(Body[B.Upper]);
            float high = (Head.Y - At.Y) / Size;
            HeadHigh = Math.Max(HeadHigh * .9995f, high);
            Low = high < HeadHigh * .78f;
            bool lUp = Body[B.LHand].Y > Body[B.LArm].Y - .05f, rUp = Body[B.RHand].Y > Body[B.RArm].Y - .05f;
            bool still = new Vector2(Speed.X, Speed.Z).Length() < 1;
            int l = _l.Turns(now, Body[B.LTip].X - Body[B.LArm].X, .09f, 2), r = _r.Turns(now, Body[B.RTip].X - Body[B.RArm].X, .09f, 2);
            Waving = still && (lUp && l >= 3 || rUp && r >= 3);
            var look = Vector3.Transform(Vector3.UnitZ, Body.Turn(B.Head));
            int nods = _nod.Turns(now, MathF.Asin(Math.Clamp(look.Y, -1, 1)), .14f, 1.8);
            int shakes = _shake.Turns(now, MathF.Atan2(look.X, look.Z), .25f, 1.8);
            Nodding = still && nods >= 4 && shakes < 2;
            Shaking = still && shakes >= 4 && nods < 3;
            Describe(now);
        }

        private readonly List<(double at, string what)> _story = new();
        private string _pose = "", _next = "";
        private double _nextAt;

        private string Arm(bool right)
        {
            B arm = right ? B.RArm : B.LArm, tip = right ? B.RTip : B.LTip;
            var d = Body[tip] - Body[arm];
            float side = right ? d.X : -d.X;
            var top = Body[B.Head] + new Vector3(0, .1f, 0);
            return Vector3.Distance(Body[tip], top) < .24f ? "at the head"
                : d.Y > .28f ? "raised"
                : d.Y > -.22f ? side > .38f ? "out to the side" : d.Z > .3f ? "held out in front" : "in front of the chest"
                : d.Z > .28f ? "low in front" : side > .3f ? "low to the side" : "hanging";
        }

        private void Describe(double now)
        {
            string l = Arm(false), r = Arm(true);
            string s = (l == r ? "both arms " + l : $"left arm {l}, right arm {r}") + (Low ? ", crouching" : "") + (Waving ? ", waving" : "");
            if (s != _next)
                (_next, _nextAt) = (s, now);
            if (_next == _pose || now - _nextAt < .35)
                return;
            _pose = _next;
            _story.Add((_nextAt, _pose));
            if (_story.Count > 40)
                _story.RemoveAt(0);
        }

        public string Lately(double now, double seconds)
        {
            int from = Math.Max(0, _story.FindLastIndex(x => x.at < now - seconds));
            return string.Join(" > ", _story.Skip(from).Select(x => x.what));
        }

        public void Calm()
        {
            foreach (var s in new[] { _l, _r, _nod, _shake })
                s.Clear();
        }
    }
}
