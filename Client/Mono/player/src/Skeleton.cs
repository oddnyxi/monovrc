using System;
using System.Numerics;

namespace Mono.Player
{
    public enum B
    {
        Hips, Spine, Chest, Upper, Neck, Head, Top,
        LThigh, LShin, LFoot, LToe, RThigh, RShin, RFoot, RToe,
        LShoulder, LArm, LFore, LHand, LTip, RShoulder, RArm, RFore, RHand, RTip,
        Count
    }

    public sealed class Skeleton
    {
        public const int Leg = 15, Arm = 31;
        private const float D = MathF.PI / 180;
        public const float Thigh = .43f, Shin = .44f, Upper = .28f, Fore = .26f, HipWide = .09f, Ankle = .08f;

        public readonly float[] M = new float[49];
        public readonly Vector3[] P = new Vector3[(int)B.Count];
        public readonly Quaternion[] R = new Quaternion[(int)B.Count];
        public Vector3 Hips = new(0, .955f, 0);
        public Quaternion HipsTurn = Quaternion.Identity;

        public static Quaternion Rot(Vector3 v)
        {
            float a = v.Length();
            return a < 1e-7f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(v / a, a);
        }

        public static Vector3 Log(Quaternion q)
        {
            if (q.W < 0)
                q = -q;
            var v = new Vector3(q.X, q.Y, q.Z);
            float s = v.Length();
            return s < 1e-7f ? v * 2 : v * (2 * MathF.Atan2(s, q.W) / s);
        }

        private static float A(float v, float low, float high) => (v >= 0 ? v * high : -v * low) * D;

        private void Put(B bone, B parent, Vector3 offset, Quaternion turn)
        {
            P[(int)bone] = P[(int)parent] + Vector3.Transform(offset, R[(int)parent]);
            R[(int)bone] = R[(int)parent] * turn;
        }

        public Vector3 this[B b] => P[(int)b];
        public Quaternion Turn(B b) => R[(int)b];

        public void Trunk()
        {
            P[0] = Hips;
            R[0] = HipsTurn;
            void One(B b, B from, int i, float up, float r) => Put(
                b, from, new Vector3(0, up, 0),
                Rot(new Vector3(-A(M[i], -r, r), A(M[i + 2], -r, r), -A(M[i + 1], -r, r))));
            One(B.Spine, B.Hips, 0, .09f, 40);
            One(B.Chest, B.Spine, 3, .1f, 40);
            One(B.Upper, B.Chest, 6, .13f, 20);
            One(B.Neck, B.Upper, 9, .21f, 40);
            One(B.Head, B.Neck, 12, .1f, 40);
            Put(B.Top, B.Head, new Vector3(0, .18f, 0), Quaternion.Identity);
        }

        public void LegOf(int side)
        {
            int i = Leg + side * 8;
            float s = side == 0 ? -1 : 1;
            B thigh = side == 0 ? B.LThigh : B.RThigh, shin = thigh + 1, foot = thigh + 2;
            Put(
                thigh, B.Hips, new Vector3(s * HipWide, -.03f, 0),
                Rot(new Vector3(-30 * D + A(M[i], -90, 50), 0, s * A(M[i + 1], -60, 60)))
                    * Rot(new Vector3(0, -s * A(M[i + 2], -60, 60), 0)));
            Put(
                shin, thigh, new Vector3(0, -Thigh, 0),
                Rot(new Vector3(80 * D - A(M[i + 3], -80, 80), 0, 0)) * Rot(new Vector3(0, -s * A(M[i + 4], -90, 90), 0)));
            Put(
                foot, shin, new Vector3(0, -Shin, 0),
                Rot(new Vector3(-A(M[i + 5], -50, 50), 0, 0)) * Rot(new Vector3(0, 0, s * A(M[i + 6], -30, 30))));
            Put(foot + 1, foot, new Vector3(0, -.07f, .13f), Quaternion.Identity);
        }

        public void ArmOf(int side)
        {
            int i = Arm + side * 9;
            float s = side == 0 ? -1 : 1;
            B shoulder = side == 0 ? B.LShoulder : B.RShoulder, arm = shoulder + 1, fore = shoulder + 2, hand = shoulder + 3;
            Put(
                shoulder, B.Upper, new Vector3(s * .03f, .13f, 0),
                Rot(new Vector3(0, s * A(M[i + 1], -15, 15), s * A(M[i], -15, 30))));
            Put(
                arm, shoulder, new Vector3(s * .12f, 0, 0),
                Rot(new Vector3(0, s * (-30 * D + A(M[i + 3], -100, 100)), s * (-40 * D + A(M[i + 2], -60, 100))))
                    * Rot(new Vector3(-A(M[i + 4], -90, 90), 0, 0)));
            Put(fore, arm, new Vector3(s * Upper, 0, 0), Rot(new Vector3(0, -s * (80 * D - A(M[i + 5], -80, 80)), 0)));
            Put(
                hand, fore, new Vector3(s * Fore, 0, 0),
                Rot(new Vector3(-A(M[i + 6], -90, 90), 0, 0))
                    * Rot(new Vector3(0, s * A(M[i + 8], -40, 40), s * A(M[i + 7], -80, 80))));
            Put(hand + 1, hand, new Vector3(s * .17f, 0, 0), Quaternion.Identity);
        }

        public void All()
        {
            Trunk();
            for (int s = 0; s < 2; s++)
            {
                LegOf(s);
                ArmOf(s);
            }
        }

        private Vector3 Mid(B a, B b) => (P[(int)a] + P[(int)b]) / 2;

        public Vector3 Weight()
        {
            var c = .145455f * Mid(B.Hips, B.Spine) + .030303f * Mid(B.Spine, B.Chest) + .145455f * Mid(B.Chest, B.Upper)
                + .145455f * Mid(B.Upper, B.Neck) + .0121212f * Mid(B.Neck, B.Head) + .0484848f * Mid(B.Head, B.Top);
            for (int s = 0; s < 2; s++)
            {
                B t = s == 0 ? B.LThigh : B.RThigh, a = s == 0 ? B.LShoulder : B.RShoulder;
                c += .121212f * Mid(t, t + 1) + .0484848f * Mid(t + 1, t + 2) + .0121212f * Mid(t + 2, t + 3)
                    + .00606061f * Mid(a, a + 1) + .0242424f * Mid(a + 1, a + 2) + .0181818f * Mid(a + 2, a + 3)
                    + .00606061f * Mid(a + 3, a + 4);
            }

            return c;
        }

        public Quaternion Facing()
        {
            var up = Vector3.Normalize(Mid(B.LArm, B.RArm) - Mid(B.LThigh, B.RThigh));
            var right = this[B.RThigh] - this[B.LThigh] + this[B.RArm] - this[B.LArm];
            right = Vector3.Normalize(right - up * Vector3.Dot(right, up));
            var ahead = Vector3.Cross(right, up);
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, ahead.X, ahead.Y, ahead.Z, 0, 0, 0, 0, 1)));
        }

        public float Lowest()
        {
            float y = float.MaxValue;
            foreach (var f in new[] { B.LFoot, B.RFoot })
                y = Math.Min(y, Math.Min(this[f + 1].Y, (this[f] + Vector3.Transform(new Vector3(0, -.08f, -.04f), Turn(f))).Y));
            return y;
        }

        private readonly float[] _r0 = new float[24], _r1 = new float[24];
        private readonly float[,] _j = new float[24, 16];

        public void Solve(int first, int count, float[] rest, float pull, int rounds, Func<float[], int> left)
        {
            const float Step = 1e-3f;
            var a = new double[count, count + 1];
            for (int round = 0; round < rounds; round++)
            {
                int n = left(_r0);
                for (int k = 0; k < count; k++)
                {
                    float was = M[first + k];
                    M[first + k] = was + Step;
                    left(_r1);
                    for (int i = 0; i < n; i++)
                        _j[i, k] = (_r1[i] - _r0[i]) / Step;
                    M[first + k] = was;
                }

                for (int r = 0; r < count; r++)
                {
                    for (int c = 0; c < count; c++)
                    {
                        double sum = 0;
                        for (int i = 0; i < n; i++)
                            sum += _j[i, r] * _j[i, c];
                        a[r, c] = sum + (r == c ? pull * pull + 2e-4 : 0);
                    }

                    double b = -pull * pull * (M[first + r] - rest[r]);
                    for (int i = 0; i < n; i++)
                        b -= _j[i, r] * _r0[i];
                    a[r, count] = b;
                }

                for (int p = 0; p < count; p++)
                    for (int r = p + 1; r < count; r++)
                    {
                        double f = a[r, p] / a[p, p];
                        for (int c = p; c <= count; c++)
                            a[r, c] -= f * a[p, c];
                    }

                for (int r = count - 1; r >= 0; r--)
                {
                    double v = a[r, count];
                    for (int c = r + 1; c < count; c++)
                        v -= a[r, c] * a[c, count];
                    a[r, count] = v / a[r, r];
                }

                for (int k = 0; k < count; k++)
                    M[first + k] = Math.Clamp(M[first + k] + Math.Clamp((float)a[k, count], -.35f, .35f), -1, 1);
            }

            left(_r0);
        }
    }
}
