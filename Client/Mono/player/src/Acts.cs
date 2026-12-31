using System;
using System.Collections.Generic;
using System.Numerics;

namespace Mono.Player
{
    public sealed partial class Brain
    {
        private delegate void Move_(Brain b, ref Want w, double t);

        private sealed record Act(double Long, bool Still, Move_ Do);

        private static float In(double t, double time) => (float)Math.Clamp(t / time, 0, 1);

        private Vector3 Reach(Vector3 world, int side, float longest = .5f)
        {
            var shoulder = new Vector3(side == 0 ? -.15f : .15f, .46f, 0);
            var d = Local(world) - _hips.X - _body.X - shoulder;
            if (d.Length() > longest)
                d *= longest / d.Length();
            return shoulder + d;
        }

        private static readonly Dictionary<string, Act> Acts = new()
        {
            ["wave"] = new(3.2, false, (Brain b, ref Want w, double t) =>
            {
                w.R = new Vector3(.36f + .1f * Sin(t, 1.7), .66f, .16f);
                w.RTwist = .9f;
                w.RWrist = new Vector3(0, .6f * Sin(t, 1.7, -.12), 0);
                w.Quick = 17;
                w.Lean.Z -= 4;
                w.Look.Z += 6;
            }),
            ["bigwave"] = new(3.5, false, (Brain b, ref Want w, double t) =>
            {
                w.R = new Vector3(.2f + .24f * Sin(t, 1.5), .92f, .1f);
                w.RTwist = .8f;
                w.Hips.Y += .012f * Sin(t, 3);
                w.Tilt.Z += 4 * Sin(t, 1.5);
                w.Lean.Z += 6 * Sin(t, 1.5);
                w.Quick = 18;
            }),
            ["highfive"] = new(6, false, (Brain b, ref Want w, double t) =>
            {
                w.R = new Vector3(.2f, .62f, .32f);
                w.RTwist = .8f;
                w.Quick = 15;
                if (b.You == null)
                    return;
                var (hand, _) = b.Nearest(b.Root + Turned(new Vector3(.15f, 1.5f, .4f), b.Yaw));
                float near = Vector3.Distance(hand, b.Root + Turned(b.Me[B.RTip], b.Yaw));
                if (hand.Y > b.Root.Y + 1.1f && Vector3.Distance(b.Root + new Vector3(0, 1.4f, 0), hand) < .85f)
                {
                    w.R = b.Reach(hand - new Vector3(0, .06f, 0), 1, .53f);
                    w.Quick = 22;
                    if (near < .17f && b.Now - b._clap > 1)
                    {
                        b._clap = b.Now;
                        b.Tell("high five!");
                        b._until = b.Now + .5;
                    }
                }
            }),
            ["pat"] = new(4.5, false, (Brain b, ref Want w, double t) =>
            {
                if (b.You == null)
                    return;
                w.R = b.Reach(b.You.Head + new Vector3(0, .17f + .045f * Sin(t, 1.8), 0), 1, .54f);
                w.RWrist = new Vector3(-.75f + .2f * Sin(t, 1.8, .2), 0, 0);
                w.RTwist = .3f;
                w.Lean.X += 8;
                w.Look.Z += 5;
                w.Quick = 17;
            }),
            ["hug"] = new(4.5, false, (Brain b, ref Want w, double t) =>
            {
                float shut = In(t - .9, .7) * (1 - In(t - 3.6, .6));
                w.L = new Vector3(-.44f + .36f * shut, .36f, .3f + .1f * shut);
                w.R = new Vector3(.44f - .3f * shut, .28f, .3f + .12f * shut);
                w.LTwist = w.RTwist = .1f;
                w.Lean.X += 7 * shut;
                w.Look.Z += 14 * shut;
                w.Tilt.Y += 5 * shut * Sin(t, .5);
                b.Near = .5f;
                b._nearUntil = b.Now + .3;
            }),
            ["nod"] = new(1.6, false, (Brain b, ref Want w, double t) => w.Look.X += -17 * Math.Max(0, Sin(t, 1.7)) + 4),
            ["shake"] = new(1.8, false, (Brain b, ref Want w, double t) => w.Look.Y += 22 * Sin(t, 1.5)),
            ["tilt"] = new(2, false, (Brain b, ref Want w, double t) => w.Look.Z += 20),
            ["bow"] = new(2.8, true, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .7) * (1 - In(t - 1.7, .7));
                w.Tilt.X += 32 * d;
                w.Hips += new Vector3(0, -.03f, -.13f) * d;
                w.Lean.X += 20 * d;
                w.Look.X = -48 * d;
                w.R = Vector3.Lerp(w.R, new Vector3(-.02f, .16f, .26f), d);
                w.L = Vector3.Lerp(w.L, new Vector3(-.3f, .06f, -.2f), d);
            }),
            ["point"] = new(2.6, false, (Brain b, ref Want w, double t) =>
            {
                if (b.You != null)
                    w.R = b.Reach(b.You.Chest, 1, .52f);
                w.Quick = 16;
            }),
            ["cheer"] = new(3, false, (Brain b, ref Want w, double t) =>
            {
                w.L = new Vector3(-.25f, .72f + .05f * Sin(t, 2.1), .13f);
                w.R = new Vector3(.25f, .72f - .05f * Sin(t, 2.1), .13f);
                w.Quick = 9;
                w.LTwist = w.RTwist = .7f;
                w.Look.X += 8;
                if (t % 1.1 < .03)
                    b.Jump(2);
            }),
            ["clap"] = new(3, false, (Brain b, ref Want w, double t) =>
            {
                float open = .05f + .1f * Math.Abs(Sin(t, 1.6));
                w.L = new Vector3(-open, .3f, .32f);
                w.R = new Vector3(open, .32f, .32f);
                w.Quick = 24;
            }),
            ["shrug"] = new(1.8, false, (Brain b, ref Want w, double t) =>
            {
                w.L = new Vector3(-.4f, .2f, .22f);
                w.R = new Vector3(.4f, .2f, .22f);
                w.LWrist.Z = w.RWrist.Z = .8f;
                w.Look.Z += 12;
                w.Hips.Y -= .01f;
            }),
            ["think"] = new(4, false, (Brain b, ref Want w, double t) =>
            {
                w.R = new Vector3(.06f, .47f, .2f);
                w.RTwist = .4f;
                w.L = new Vector3(.08f, .17f, .2f);
                w.Look = new Vector3(18, -16 + 8 * Drift(t, 3), 8);
            }),
            ["hips"] = new(6, false, (Brain b, ref Want w, double t) =>
            {
                w.L = new Vector3(-.2f, .06f, .02f);
                w.R = new Vector3(.2f, .06f, .02f);
                w.LTwist = w.RTwist = -.5f;
                w.Hips.X += .03f;
                w.Tilt.Z += 5;
                w.Lean.Z -= 5;
            }),
            ["stretch"] = new(4, true, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, 1) * (1 - In(t - 3, .8));
                w.L = Vector3.Lerp(w.L, new Vector3(-.15f, .88f, .05f), d);
                w.R = Vector3.Lerp(w.R, new Vector3(.15f, .88f, .05f), d);
                w.Lean += new Vector3(-9 * d, 0, 12 * d * Sin(t, .3));
                w.Hips.Y += .02f * d;
                w.Look.X += 18 * d;
            }),
            ["dance"] = new(16, false, (Brain b, ref Want w, double t) =>
            {
                double beat = t * 2;
                float hit = MathF.Abs(MathF.Sin((float)(Math.PI * beat))), side = Sin(beat, .25), half = Sin(beat, .125);
                w.Hips = new Vector3(.085f * side, -.05f - .045f * (1 - hit), .02f * half);
                w.Tilt = new Vector3(2, 14 * half, 9 * side);
                w.Lean = new Vector3(3, -20 * half, -13 * side);
                w.Look = new Vector3(4 - 9 * (1 - hit), w.Look.Y * .6f, 9 * side);
                bool up = (int)(beat / 8) % 2 == 1;
                w.L = up ? new Vector3(-.28f + .08f * side, .72f + .08f * hit, .16f) : new Vector3(-.26f, .2f + .13f * side, .27f);
                w.R = up ? new Vector3(.28f + .08f * side, .72f + .08f * hit, .16f) : new Vector3(.26f, .2f - .13f * side, .27f);
                w.LTwist = w.RTwist = up ? .8f : .1f;
                w.Apart = .16f;
                w.Quick = 18;
                float tap = MathF.Max(0, side) * .07f, tapL = MathF.Max(0, -side) * .07f;
                w.LFoot = new Vector3(-.16f, tap * hit, .02f + tap);
                w.RFoot = new Vector3(.16f, tapL * hit, .02f + tapL);
                w.Sole = new Vector2(tap * 180, tapL * 180);
            }),
            ["kick"] = new(1.5, true, (Brain b, ref Want w, double t) =>
            {
                float d = MathF.Sin(MathF.PI * In(t - .15, 1));
                w.RFoot = Vector3.Lerp(new Vector3(.11f, 0, 0), new Vector3(.08f, 1.05f, .8f), d);
                w.LFoot = new Vector3(-.09f, 0, 0);
                w.Sole = new Vector2(0, -50 * d * d);
                w.Hips += new Vector3(-.07f, -.03f, -.04f) * d;
                w.Tilt.X -= 16 * d;
                w.L = new Vector3(-.35f, .3f, .3f * d);
                w.R = new Vector3(.4f, .2f, -.2f * d);
            }),
            ["scratch"] = new(3.2, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .5) * (1 - In(t - 2.5, .6));
                w.R = Vector3.Lerp(w.R, new Vector3(.12f, .74f + .02f * Sin(t, 3.4), -.03f), d);
                w.RTwist = .75f;
                w.Look += new Vector3(-9, 9, 9) * d;
            }),
            ["watch"] = new(2.8, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .4) * (1 - In(t - 2, .5));
                w.L = Vector3.Lerp(w.L, new Vector3(-.03f, .3f, .28f), d);
                w.LWrist = new Vector3(0, 0, -.4f * d);
                if (t is > .3 and < 2)
                    w.Look = new Vector3(-36, -9, 0);
            }),
            ["headset"] = new(3.4, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .5) * (1 - In(t - 2.5, .6)), nudge = .012f * Sin(t, 1.3);
                w.L = Vector3.Lerp(w.L, new Vector3(-.13f, .63f + nudge, .15f), d);
                w.R = Vector3.Lerp(w.R, new Vector3(.13f, .63f - nudge, .15f), d);
                w.LTwist = w.RTwist = .45f * d;
                w.Look += new Vector3(-6 + 200 * nudge, 0, 180 * nudge) * d;
            }),
            ["neck"] = new(3, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .6) * (1 - In(t - 2.3, .6));
                w.Look = new Vector3(-16 * Math.Abs(Sin(t, .22)), 0, 27 * Sin(t, .36)) * d + w.Look * (1 - d);
            }),
            ["shoulders"] = new(2.6, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .4) * (1 - In(t - 2, .5));
                w.L += new Vector3(-.03f, .07f * Math.Max(0, Sin(t, .8)), -.09f * Sin(t, .8, .2)) * d;
                w.R += new Vector3(.03f, .07f * Math.Max(0, Sin(t, .8)), -.09f * Sin(t, .8, .2)) * d;
                w.Lean.X -= 8 * d * Math.Max(0, Sin(t, .8, .1));
            }),
            ["yawn"] = new(4, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .8) * (1 - In(t - 2.9, .8));
                w.R = Vector3.Lerp(w.R, new Vector3(.03f, .56f, .16f), d);
                w.RTwist = .5f * d;
                w.Look += new Vector3(15 * d, 4 * d, -6 * d);
                w.Lean.X -= 7 * d;
            }),
            ["hands"] = new(3.4, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .6) * (1 - In(t - 2.6, .6));
                w.L = Vector3.Lerp(w.L, new Vector3(-.1f, .2f, .29f), d);
                w.R = Vector3.Lerp(w.R, new Vector3(.1f, .2f, .29f), d);
                w.LWrist.Z = w.RWrist.Z = .8f * Sin(t, .4) * d;
                w.Look = Vector3.Lerp(w.Look, new Vector3(-37, 3 * Sin(t, .4), 0), d);
            }),
            ["tap"] = new(4.5, false, (Brain b, ref Want w, double t) =>
            {
                w.Tap = 17 * Math.Max(0, Sin(t, 1.9));
            }),
            ["brush"] = new(2.4, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .4) * (1 - In(t - 1.7, .5));
                w.R = Vector3.Lerp(w.R, new Vector3(-.13f, .43f + .05f * Sin(t, 2.2), .13f), d);
                w.Look = Vector3.Lerp(w.Look, new Vector3(-28, -34, -6), d);
            }),
            ["peek"] = new(2.8, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .5) * (1 - In(t - 2, .6)) * (b._over > 0 ? 1 : -1);
                w.Lean.Z += 15 * d;
                w.Hips.X += .05f * d;
                w.Look.Y += 24 * d;
                w.Look.Z += 10 * d;
            }),
            ["shrugoff"] = new(2.2, false, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .3) * (1 - In(t - 1.6, .5));
                w.L += new Vector3(-.05f + .03f * Sin(t, 4.3), .01f, 0) * d;
                w.R += new Vector3(.05f + .03f * Sin(t, 4.3, .3), .01f, 0) * d;
                w.LWrist = w.RWrist = new Vector3(.4f * Sin(t, 4.3), 0, .3f * Sin(t, 4.3, .2)) * d;
                w.Quick = 18;
            }),
            ["sit"] = new(9e9, true, (Brain b, ref Want w, double t) =>
            {
                float sway = Drift(b.Now * .4, 5), breath = Sin(b.Now, .24);
                switch (b.Seat % 6)
                {
                    case 1:
                        w.Hips = new Vector3(.006f * sway, -.81f, -.16f);
                        w.Tilt = new Vector3(-16, 0, 0);
                        w.Lean = new Vector3(-6 + breath, 2 * sway, 0);
                        w.LFoot = new Vector3(-.09f, .07f, .62f);
                        w.RFoot = new Vector3(.07f, .07f, .6f);
                        w.Sole = new Vector2(-60, -60);
                        w.L = new Vector3(-.27f, 0, -.27f);
                        w.R = new Vector3(.27f, 0, -.27f);
                        break;
                    case 2:
                        w.Hips = new Vector3(0, -.81f, -.16f);
                        w.Tilt = new Vector3(-4, 0, 0);
                        w.Lean = new Vector3(20 + 1.5f * breath, 2 * sway, 0);
                        w.LFoot = new Vector3(-.09f, .02f, .24f);
                        w.RFoot = new Vector3(.09f, .02f, .24f);
                        w.L = new Vector3(.03f, .2f, .47f);
                        w.R = new Vector3(-.03f, .17f, .48f);
                        break;
                    case 3:
                        w.Hips = new Vector3(0, -.61f, -.04f);
                        w.Tilt = new Vector3(0, 0, 0);
                        w.Lean = new Vector3(5 + breath, 3 * sway, 0);
                        w.LFoot = new Vector3(-.09f, .07f, -.16f);
                        w.RFoot = new Vector3(.09f, .07f, -.16f);
                        w.Sole = new Vector2(75, 75);
                        w.L = new Vector3(-.13f, -.02f, .26f + .01f * sway);
                        w.R = new Vector3(.13f, -.02f, .26f - .01f * sway);
                        break;
                    case 4:
                        w.Hips = new Vector3(0, -.8f, -.14f);
                        w.Tilt = new Vector3(-8, 0, 0);
                        w.Lean = new Vector3(8 + breath, 3 * sway, 3);
                        w.LFoot = new Vector3(-.12f, 0, .2f);
                        w.RFoot = new Vector3(-.04f, .09f, .3f);
                        w.L = new Vector3(-.17f, .32f, .4f);
                        w.R = new Vector3(.3f, .01f, -.1f);
                        break;
                    case 5:
                        w.Hips = new Vector3(-.03f, -.79f, -.08f);
                        w.Tilt = new Vector3(0, 0, 4);
                        w.Lean = new Vector3(6 + breath, 2 * sway, -6);
                        w.LFoot = new Vector3(.2f, .08f, .22f);
                        w.RFoot = new Vector3(.42f, .08f, .08f);
                        w.L = new Vector3(-.32f, .0f, .06f);
                        w.R = new Vector3(.16f, 0, .26f);
                        break;
                    default:
                        w.Hips = new Vector3(.008f * Drift(b.Now * .5, 1), -.8f, -.12f);
                        w.Tilt = new Vector3(-7 + 2 * Drift(b.Now * .4, 3), 0, 0);
                        w.Lean = new Vector3(12 + 1.5f * breath, 3 * sway, 0);
                        w.LFoot = new Vector3(.08f, .11f, .22f);
                        w.RFoot = new Vector3(-.08f, .11f, .36f);
                        w.L = new Vector3(-.3f, .14f, .3f + .02f * Drift(b.Now * .5, 6));
                        w.R = new Vector3(.3f, .14f, .3f + .02f * Drift(b.Now * .5, 7));
                        break;
                }
            }),
            ["crouch"] = new(9e9, true, (Brain b, ref Want w, double t) =>
            {
                w.Hips = new Vector3(0, -.52f, -.1f);
                w.Tilt = new Vector3(18, 0, 0);
                w.Lean = new Vector3(8, 0, 0);
                w.LFoot = new Vector3(-.13f, 0, .1f);
                w.RFoot = new Vector3(.13f, .03f, -.16f);
                w.Sole = new Vector2(0, 30);
                w.L = new Vector3(-.17f, .1f, .36f);
                w.R = new Vector3(.17f, .1f, .34f);
            }),
            ["calibrate"] = new(3.6, true, (Brain b, ref Want w, double t) =>
            {
                float d = In(t, .5) * (1 - In(t - 2.2, .4));
                w.Hips = new Vector3(0, .008f, 0);
                w.Tilt = w.Lean = Vector3.Zero;
                w.L = Vector3.Lerp(w.L, new Vector3(-.69f, .46f, 0), d);
                w.R = Vector3.Lerp(w.R, new Vector3(.69f, .46f, 0), d);
                w.Look = new Vector3(t is > 1 and < 1.7 ? -28 : 0, 0, 0);
                if (t > 2.5)
                {
                    float l = Math.Max(0, Sin(t - 2.5, 1)), r = Math.Max(0, -Sin(t - 2.5, 1));
                    w.LFoot = new Vector3(-.11f, .14f * l, .1f * l);
                    w.RFoot = new Vector3(.11f, .14f * r, .1f * r);
                    w.Sole = new Vector2(20 * l, 20 * r);
                    w.Look.X = -25;
                }
            }),
        };

        private static readonly HashSet<string> EitherHand = new() { "wave", "scratch", "think", "brush", "point", "hips", "bow", "yawn", "tap" };

        public static IEnumerable<string> Known => Acts.Keys;

        private double _clap = -9, _nearUntil;

        public bool Do(string act)
        {
            if (act == "stand" || act == "stop")
            {
                _act = null;
                _bent = false;
                _up = You?.Low == true;
                return true;
            }

            if (act is "crouch" or "sit")
                _up = false;
            if (act == "jump")
            {
                Jump();
                return true;
            }

            if (!Acts.TryGetValue(act, out var a))
                return false;
            _left = EitherHand.Contains(act) && Maybe(act == "wave" ? .2 : .4);
            _tempo = a.Long > 100 || act is "dance" or "calibrate" ? 1 : Some(.86, 1.12);
            _act = act;
            _from = Now;
            _until = Now + a.Long / _tempo;
            return true;
        }

        private (Vector3 at, float far) Nearest(Vector3 to)
        {
            float l = Vector3.Distance(You.LHand, to), r = Vector3.Distance(You.RHand, to);
            return l < r ? (You.LHand, l) : (You.RHand, r);
        }

        private bool _up;
        private double _lowAt = -9;
        private double _calm, _low = -1, _patted, _idle = 25;
        private bool _bent, _met;
        private double _slow = .8, _above = -1;

        private void Notice()
        {
            if (You.Nobody)
            {
                if (_act == null && React)
                    Habit();
                return;
            }

            if (Now > _nearUntil && Near < .9f)
                Near = 1.5f;
            if (!React || Copy)
                return;
            float far = Flat(You.At - Root).Length();
            if (!_met && far < 4 && _act == null)
            {
                _met = true;
                Tell("hello");
                Soon(Some(.5, 1.2), () => Do("wave"));
                _calm = Now + 6;
                return;
            }

            _low = You.Low ? _low < 0 ? Now : _low : -1;
            if (You.Low)
                _lowAt = Now;
            else if (Now - _lowAt > 1)
                _up = false;
            if (_low > 0 && !_up && Now - _low > _slow && _act == null && far < 5)
            {
                Tell("you went low, so I do");
                Do("crouch");
                _bent = true;
                _slow = Some(.6, 2);
            }
            else if (_bent && _low > 0 && Now - _low > 9 && _act == "crouch")
                Do("sit");
            else if (_bent && _low < 0)
            {
                _bent = false;
                Soon(Some(.3, .9), () =>
                {
                    if (_act is "crouch" or "sit" && !You.Low)
                        _act = null;
                });
            }

            if (You.Jumped)
            {
                You.Jumped = false;
                if (far < 6 && _act is null or "dance")
                {
                    Tell("you jumped");
                    Soon(Some(.25, .6), () => Jump(Some(2.5, 3.1)));
                }
            }

            var head = Root + Turned(Me[B.Head] + new Vector3(0, .12f, 0), Yaw);
            var (hand, near) = Nearest(head);
            bool above = near < .24f && hand.Y > head.Y - .06f && hand.Y > You.Chest.Y;
            _above = above ? _above < 0 ? Now : _above : -1;
            if (above && Now - _above > .35 && Now > _patted)
            {
                _patted = Now + 7;
                Tell("you patted my head");
                if (_act == null)
                    Soon(.25, () => Do("tilt"));
                return;
            }

            if (_act != null || Now < _calm)
                return;
            if (You.Waving && far < 9)
                Answer("wave", "you waved");
            else if (You.Nodding && far < 5)
                Answer("nod", "you nodded");
            else if (You.Shaking && far < 5)
                Answer("shake", "you shook your head");
            else
            {
                var ahead = Seen.Ahead(You.Yaw);
                foreach (var h in new[] { You.LHand, You.RHand })
                    if (far < 1.9f && h.Y > You.Chest.Y - .05f && Vector3.Dot(Flat(h - You.Chest), ahead) > .28f * You.Size
                        && Vector3.Dot(ahead, Vector3.Normalize(Flat(Root - You.At) + new Vector3(1e-4f, 0, 0))) > .6f)
                    {
                        Answer("highfive", "you held a hand out");
                        break;
                    }
            }

            Habit();
        }

        private void Answer(string act, string why)
        {
            Tell(why);
            You.Calm();
            Soon(act == "highfive" ? .2 : Some(.35, .95), () =>
            {
                if (_act == null)
                    Do(act);
            });
            _calm = Now + Acts[act].Long + 2.5;
            _idle = Math.Max(_idle, Now + 12);
        }
    }
}
