// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public sealed class Motion
    {
        public string Style = "ring", Target = "";
        public double Radius = 3, Rpm = 4, Height = 0, Spacing = 0, Step = 0;
        public string Face = "in";
        public Vec3? At;
        public bool Copy;
        public int Index, Count = 1, Group;

        public Motion For(int i, int n)
        {
            var m = (Motion)MemberwiseClone();
            m.Index = i;
            m.Count = Math.Max(1, n);
            return m;
        }
    }

    public static class Patterns
    {
        public static readonly string[] Around =
        {
            "ring",
            "counter",
            "halo",
            "wheel",
            "helix",
            "atom",
            "figure8",
            "galaxy",
            "wave",
            "pulse",
            "bounce",
            "swarm",
            "heart",
            "square",
            "star",
            "clover",
            "sphere",
            "tornado"
        };

        public static readonly string[] Beside =
        {
            "sides",
            "wings",
            "wall",
            "train",
            "tower",
            "grid",
            "arc",
            "stairs"
        };

        public static bool Known(string s) => Around.Contains(s)
            || Beside.Contains(s)
            || s is "hold" or "follow" or "spawnring";

        public static Vec3 Offset(Motion m, double t)
        {
            double r = m.Radius;
            double w = m.Rpm * 2 * Math.PI / 60;
            double n = m.Count;
            double i = m.Index;
            double h = m.Height + i * m.Step;
            double T = 2 * Math.PI;
            double a = i * (m.Spacing > 0 ? m.Spacing * Math.PI / 180 : T / n);
            double q = a + w * t;
            double gap = Math.Max(0.6, r * 0.4);
            int row = (int)i / 2;
            double side = (int)i % 2 == 0 ? -1 : 1;
            Vec3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);
            double S(double x) => Math.Sin(x);
            double C(double x) => Math.Cos(x);
            switch (m.Style)
            {
                case "counter":
                    return (int)i % 2 == 0
                        ? V(C(q) * r, h, S(q) * r)
                        : V(C(a - w * t) * r * 0.6, h + 0.5, S(a - w * t) * r * 0.6);
                case "halo":
                    return V(C(q) * r * 0.35, h + 1.9, S(q) * r * 0.35);
                case "wheel":
                    return V(C(q) * r, h + r + S(q) * r, 0);
                case "helix":
                    return V(C(q) * r, h + 1.2 + 1.2 * S(w * t * 0.5 + T * i / n), S(q) * r);
                case "atom":
                {
                    double k = (int)i % 3 * Math.PI / 3, x = C(q) * r, z = S(q) * r, tilt = 1.0;
                    double y = z * S(tilt), f = z * C(tilt);
                    return V(x * C(k) - f * S(k), h + 1 + y * 0.6, x * S(k) + f * C(k));
                }

                case "figure8":
                    return V(S(q) * r, h, S(q) * C(q) * r);
                case "galaxy":
                {
                    double d = r * (0.45 + 0.9 * i / n), g = (int)i % 3 * T / 3 + d * 0.7 + w * t;
                    return V(C(g) * d, h, S(g) * d);
                }

                case "wave":
                    return V(C(q) * r, h + 0.6 + 0.6 * S(3 * a + 2 * w * t), S(q) * r);
                case "pulse":
                {
                    double d = r * (0.72 + 0.28 * S(w * t * 2));
                    return V(C(q) * d, h, S(q) * d);
                }

                case "bounce":
                    return V(C(q) * r, h + Math.Abs(S(w * t * 3 + a)) * 1.2, S(q) * r);
                case "swarm":
                    return V(
                        r * S(w * t * 0.7 + i * 1.7), h + 0.8 + 0.8 * S(w * t * 1.1 + i * 2.3),
                        r * C(w * t * 0.9 + i * 0.9));
                case "heart":
                {
                    double s = S(q);
                    return V(r * s * s * s, h, r * (13 * C(q) - 5 * C(2 * q) - 2 * C(3 * q) - C(4 * q)) / 16);
                }

                case "square":
                {
                    double k = q / (T / 4), e = k - Math.Floor(k), s = e * 2 - 1;
                    int edge = (((int)Math.Floor(k) % 4) + 4) % 4;
                    return edge switch
                    {
                        0 => V(r, h, s * r),
                        1 => V(-s * r, h, r),
                        2 => V(-r, h, -s * r),
                        _ => V(s * r, h, -r)};
                }

                case "star":
                {
                    double d = r * (0.68 + 0.32 * C(5 * q));
                    return V(C(q) * d, h, S(q) * d);
                }

                case "clover":
                {
                    double d = r * (0.25 + 0.75 * Math.Abs(C(2 * q)));
                    return V(C(q) * d, h, S(q) * d);
                }

                case "sphere":
                {
                    double y = 1 - 2 * (i + 0.5) / n, d = Math.Sqrt(1 - y * y) * r, g = i * 2.39996 + w * t;
                    return V(C(g) * d, h + r + y * r, S(g) * d);
                }

                case "tornado":
                {
                    double k = (i + 0.5) / n, d = r * (0.2 + 0.8 * k), g = i * 2.39996 + w * t * (2 - k);
                    return V(C(g) * d, h + 3 * k, S(g) * d);
                }

                case "grid":
                {
                    int cols = (int)Math.Ceiling(Math.Sqrt(n));
                    return V(((int)i % cols - (cols - 1) / 2.0) * gap, h, -1.5 - (int)i / cols * gap);
                }

                case "arc":
                {
                    double g = Math.PI * (i + 0.5) / n;
                    return V(C(g) * r, h, -S(g) * r);
                }

                case "stairs":
                    return V(0, h + 0.4 * (i + 1), -gap * (i + 1));
                case "sides":
                    return V(side * gap * (row + 1), h, 0);
                case "wings":
                    return V(side * gap * (row + 1), h + 0.25 * row, -gap * 0.6 * (row + 1));
                case "wall":
                    return V((i - (n - 1) / 2) * gap, h, -1.5);
                case "train":
                    return V(0, h, -gap * (i + 1));
                case "tower":
                    return V(0, h + 1.8 * (i + 1), 0);
                default:
                    return V(C(q) * r, h, S(q) * r);
            }
        }

        public static Vec3 Turn(Vec3 v, float yawDeg)
        {
            double y = yawDeg * Math.PI / 180, s = Math.Sin(y), c = Math.Cos(y);
            return new Vec3((float)(v.x * c + v.z * s), v.y, (float)(v.z * c - v.x * s));
        }

        public static float YawOf(Quat q) =>
            (float)(Math.Atan2(2 * (q.w * q.y + q.x * q.z), 1 - 2 * (q.x * q.x + q.y * q.y)) * 180 / Math.PI);

        public static float Facing(Vec3 d) => (float)(Math.Atan2(d.x, d.z) * 180 / Math.PI);
    }
}
