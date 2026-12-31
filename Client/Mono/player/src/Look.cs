using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Mono.Player
{
    static class Look
    {
        private const string Magic = "MONOPLACE1";

        public static void Save(Unity u, string file)
        {
            using (var w = new BinaryWriter(File.Create(file + ".solid")))
            {
                w.Write(Magic);
                w.Write(u.Solid.Count);
                foreach (var v in u.Solid)
                {
                    w.Write(v.X);
                    w.Write(v.Y);
                    w.Write(v.Z);
                }
            }

            var ci = System.Globalization.CultureInfo.InvariantCulture;
            File.WriteAllLines(file + ".things", u.Things.Select(t => string.Join("\t",
                new object[] { t.name.Replace('\t', ' '), t.lo.X, t.lo.Y, t.lo.Z, t.hi.X, t.hi.Y, t.hi.Z }.Select(x => Convert.ToString(x, ci)))));
            File.WriteAllLines(file + ".spawn", u.Spawns.OrderByDescending(x => x.name.StartsWith("spawn", StringComparison.OrdinalIgnoreCase)).Select(x => string.Join("\t", x.name.Replace('\t', ' '), Convert.ToString(x.at.X, ci), Convert.ToString(x.at.Y, ci), Convert.ToString(x.at.Z, ci))));
            using (var w = new BinaryWriter(File.Create(file + ".off")))
            {
                w.Write(Magic);
                var parts = u.Off.Values.Where(p => p.Solid.Count > 0).ToList();
                w.Write(parts.Count);
                foreach (var p in parts)
                {
                    w.Write(p.Name);
                    w.Write(p.Solid.Count);
                    foreach (var v in p.Solid)
                    {
                        w.Write(v.X);
                        w.Write(v.Y);
                        w.Write(v.Z);
                    }

                    w.Write(p.Things.Count);
                    foreach (var (name, lo, hi) in p.Things)
                    {
                        w.Write(name);
                        foreach (float x in new[] { lo.X, lo.Y, lo.Z, hi.X, hi.Y, hi.Z })
                            w.Write(x);
                    }
                }
            }

            using var o = new BinaryWriter(File.Create(file + ".seen"));
            o.Write(Magic);
            o.Write(u.V.Count);
            for (int i = 0; i < u.V.Count; i++)
            {
                o.Write(u.V[i].X);
                o.Write(u.V[i].Y);
                o.Write(u.V[i].Z);
                o.Write(u.UV[i].X);
                o.Write(u.UV[i].Y);
            }

            o.Write(u.M.Count);
            foreach (int i in u.I)
                o.Write(i);
            foreach (var m in u.M)
                o.Write(m);
            o.Write(u.Mats.Count);
            foreach (var m in u.Mats)
            {
                foreach (float f in new[] { m.Color.X, m.Color.Y, m.Color.Z, m.Color.W, m.Scale.X, m.Scale.Y, m.Offset.X, m.Offset.Y })
                    o.Write(f);
                o.Write(m.Tex);
                o.Write(m.Clear);
            }

            o.Write(u.Pics.Count);
            foreach (var p in u.Pics)
            {
                o.Write(p.Name ?? "");
                o.Write(p.W);
                o.Write(p.H);
                o.Write(p.Rgba);
            }
        }

        public sealed class View
        {
            public Vector3 Eye, At;
            public float Wide = 75;
            public int W = 960, H = 540;
            public List<(Vector3 a, Vector3 b, float thick, Vector3 color)> Lines = new();
        }

        public static List<string> Draw(string file, string png, params View[] views)
        {
            using var r = new BinaryReader(new BufferedStream(File.OpenRead(file + ".seen"), 1 << 20));
            if (r.ReadString() != Magic)
                throw new Exception("made by another version of me");
            var v = new Vector3[r.ReadInt32()];
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
                (v[i], uv[i]) = (new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), new Vector2(r.ReadSingle(), r.ReadSingle()));
            int tris = r.ReadInt32();
            var ix = new int[tris * 3];
            for (int i = 0; i < ix.Length; i++)
                ix[i] = r.ReadInt32();
            var mt = new ushort[tris];
            for (int i = 0; i < tris; i++)
                mt[i] = r.ReadUInt16();
            var mats = new Unity.Mat[r.ReadInt32()];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = new Unity.Mat
                {
                    Color = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), Scale = new Vector2(r.ReadSingle(), r.ReadSingle()),
                    Offset = new Vector2(r.ReadSingle(), r.ReadSingle()), Tex = r.ReadInt32(), Clear = r.ReadBoolean()
                };
            var pics = new Unity.Pic[r.ReadInt32()];
            for (int i = 0; i < pics.Length; i++)
            {
                var p = pics[i] = new Unity.Pic { Name = r.ReadString(), W = r.ReadInt32(), H = r.ReadInt32() };
                p.Rgba = r.ReadBytes(p.W * p.H * 4);
            }

            int all = views.Sum(x => x.W), high = views.Max(x => x.H), left = 0;
            var o = new byte[all * high * 3];
            var much = new int[pics.Length];
            foreach (var one in views)
            {
                One(one, v, uv, ix, mt, mats, pics, o, left, all, much);
                left += one.W;
            }

            Picture2.Png(png, o, all, high);
            return Enumerable.Range(0, pics.Length).Where(i => much[i] > 400).OrderByDescending(i => much[i]).Select(i => pics[i].Name).Distinct().ToList();
        }

        private const int Fine = 2;

        private static void One(View s, Vector3[] v, Vector2[] uv, int[] ix, ushort[] mt, Unity.Mat[] mats, Unity.Pic[] pics, byte[] o, int left, int all, int[] much)
        {
            int w = s.W * Fine, h = s.H * Fine;
            var deep = new float[w * h];
            var c = new byte[w * h * 3];
            for (int i = 0; i < w * h; i++)
                (c[i * 3], c[i * 3 + 1], c[i * 3 + 2]) = (120, 150, 185);
            var ahead = Vector3.Normalize(s.At - s.Eye);
            var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, Math.Abs(ahead.Y) > .999f ? Vector3.UnitX : ahead));
            var up = Vector3.Cross(ahead, side);
            float f = w / 2f / MathF.Tan(s.Wide * MathF.PI / 360);
            const float Near = .06f;
            var p = new Vector3[4];
            var t = new Vector2[4];
            Vector3 See(Vector3 x)
            {
                x -= s.Eye;
                return new Vector3(Vector3.Dot(x, side), Vector3.Dot(x, up), Vector3.Dot(x, ahead));
            }

            for (int n = 0; n < mt.Length; n++)
            {
                Vector3 a = v[ix[n * 3]], b = v[ix[n * 3 + 1]], d = v[ix[n * 3 + 2]], sa = See(a), sb = See(b), sd = See(d);
                if (sa.Z < Near && sb.Z < Near && sd.Z < Near)
                    continue;
                var m = mats[mt[n]];
                var turn = Vector3.Cross(b - a, d - a);
                float light = turn.LengthSquared() < 1e-14f ? 1 : .72f + .28f * MathF.Abs(Vector3.Dot(Vector3.Normalize(turn), new Vector3(.31f, .85f, .42f)));
                int k = 0;
                void Cut(Vector3 x, Vector2 xt, Vector3 y, Vector2 yt)
                {
                    if (x.Z >= Near)
                        (p[k], t[k++]) = (x, xt);
                    if (x.Z >= Near != y.Z >= Near)
                    {
                        float q = (Near - x.Z) / (y.Z - x.Z);
                        (p[k], t[k++]) = (x + (y - x) * q, xt + (yt - xt) * q);
                    }
                }

                Vector2 ta = uv[ix[n * 3]], tb = uv[ix[n * 3 + 1]], td = uv[ix[n * 3 + 2]];
                Cut(sa, ta, sb, tb);
                Cut(sb, tb, sd, td);
                Cut(sd, td, sa, ta);
                for (int j = 2; j < k; j++)
                    Fill(p[0], p[j - 1], p[j], t[0], t[j - 1], t[j], m, light);
            }

            void Fill(Vector3 a, Vector3 b, Vector3 d, Vector2 ta, Vector2 tb, Vector2 td, Unity.Mat m, float light)
            {
                float ax = w / 2f + a.X / a.Z * f, ay = h / 2f - a.Y / a.Z * f, bx = w / 2f + b.X / b.Z * f, by = h / 2f - b.Y / b.Z * f, dx = w / 2f + d.X / d.Z * f, dy = h / 2f - d.Y / d.Z * f;
                float area = (bx - ax) * (dy - ay) - (dx - ax) * (by - ay);
                if (Math.Abs(area) < 1e-6f || float.IsNaN(area))
                    return;
                int x0 = (int)Math.Clamp(Math.Min(ax, Math.Min(bx, dx)), 0, w), x1 = (int)Math.Clamp(Math.Max(ax, Math.Max(bx, dx)) + 1, 0, w);
                int y0 = (int)Math.Clamp(Math.Min(ay, Math.Min(by, dy)), 0, h), y1 = (int)Math.Clamp(Math.Max(ay, Math.Max(by, dy)) + 1, 0, h);
                float ia = 1 / a.Z, ib = 1 / b.Z, id = 1 / d.Z;
                var pic = m.Tex >= 0 ? pics[m.Tex] : null;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        float px = x + .5f, py = y + .5f;
                        float kb = ((px - ax) * (dy - ay) - (dx - ax) * (py - ay)) / area, kd = ((bx - ax) * (py - ay) - (px - ax) * (by - ay)) / area, ka = 1 - kb - kd;
                        if (ka < 0 || kb < 0 || kd < 0)
                            continue;
                        float z = ka * ia + kb * ib + kd * id;
                        int at = y * w + x;
                        if (z <= deep[at])
                            continue;
                        float r = m.Color.X, g = m.Color.Y, bl = m.Color.Z, al = m.Color.W;
                        if (pic != null)
                        {
                            var q = (ta * (ka * ia) + tb * (kb * ib) + td * (kd * id)) / z * m.Scale + m.Offset;
                            int tx = Math.Min(pic.W - 1, (int)((q.X - MathF.Floor(q.X)) * pic.W)), ty = Math.Min(pic.H - 1, (int)((q.Y - MathF.Floor(q.Y)) * pic.H));
                            if (tx < 0 || ty < 0)
                                continue;
                            int e = (ty * pic.W + tx) * 4;
                            (r, g, bl, al) = (r * pic.Rgba[e] / 255, g * pic.Rgba[e + 1] / 255, bl * pic.Rgba[e + 2] / 255, al * pic.Rgba[e + 3] / 255);
                            much[m.Tex]++;
                        }

                        if (m.Clear && al < .35f)
                            continue;
                        deep[at] = z;
                        c[at * 3] = (byte)Math.Clamp(r * light * 255, 0, 255);
                        c[at * 3 + 1] = (byte)Math.Clamp(g * light * 255, 0, 255);
                        c[at * 3 + 2] = (byte)Math.Clamp(bl * light * 255, 0, 255);
                    }
            }

            foreach (var (from, to, thick, color) in s.Lines)
                for (int i = 0, n = Math.Max(2, (int)(Vector3.Distance(from, to) / .008f)); i <= n; i++)
                {
                    var q = See(Vector3.Lerp(from, to, i / (float)n));
                    if (q.Z < .15f)
                        continue;
                    float sx = w / 2f + q.X / q.Z * f, sy = h / 2f - q.Y / q.Z * f, r = Math.Max(1, thick / q.Z * f), z = 1 / Math.Max(.1f, q.Z - thick);
                    for (int y = Math.Max(0, (int)(sy - r)); y <= Math.Min(h - 1, (int)(sy + r)); y++)
                        for (int x = Math.Max(0, (int)(sx - r)); x <= Math.Min(w - 1, (int)(sx + r)); x++)
                        {
                            float far = ((x - sx) * (x - sx) + (y - sy) * (y - sy)) / (r * r);
                            if (far > 1 || z <= deep[y * w + x])
                                continue;
                            deep[y * w + x] = z;
                            var k = color * (255 * (1 - .45f * far));
                            (c[(y * w + x) * 3], c[(y * w + x) * 3 + 1], c[(y * w + x) * 3 + 2]) = ((byte)k.X, (byte)k.Y, (byte)k.Z);
                        }
                }

            for (int y = 0; y < s.H; y++)
                for (int x = 0; x < s.W; x++)
                    for (int k = 0; k < 3; k++)
                    {
                        int sum = 0;
                        for (int j = 0; j < Fine; j++)
                            for (int i = 0; i < Fine; i++)
                                sum += c[((y * Fine + j) * w + x * Fine + i) * 3 + k];
                        o[(y * all + left + x) * 3 + k] = (byte)(sum / (Fine * Fine));
                    }
        }

        public static int Run(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            try
            {
                if (a[0] == "--read")
                {
                    using var u = new Unity(a[1], a[2] + ".tmp");
                    u.Read();
                    if (u.Solid.Count + u.V.Count == 0)
                        throw new Exception("nothing in it that I can read");
                    Save(u, a[2]);
                    var lo = u.V.Count == 0 ? default : u.V.Aggregate(Vector3.Min);
                    var hi = u.V.Count == 0 ? default : u.V.Aggregate(Vector3.Max);
                    Console.WriteLine(string.Join("\t", u.Scene ? "world" : "avatar", u.Solid.Count / 3, u.M.Count, u.Pics.Count,
                        string.Format(ci, "{0:0.00},{1:0.00},{2:0.00},{3:0.00},{4:0.00},{5:0.00}", lo.X, lo.Y, lo.Z, hi.X, hi.Y, hi.Z),
                        string.Join("; ", u.Missed.Select(x => x.Value + " x " + x.Key))));
                    return 0;
                }

                var views = a.Skip(3).Select(x =>
                {
                    var parts = x.Split(';');
                    var n = parts[0].Split(',').Select(y => float.Parse(y, ci)).ToArray();
                    var s = new View { Eye = new Vector3(n[0], n[1], n[2]), At = new Vector3(n[3], n[4], n[5]) };
                    if (n.Length > 6)
                        s.Wide = n[6];
                    if (n.Length > 8)
                        (s.W, s.H) = ((int)n[7], (int)n[8]);
                    foreach (var q in parts.Skip(1).Select(y => y.Split(',').Select(z => float.Parse(z, ci)).ToArray()))
                        s.Lines.Add((new Vector3(q[0], q[1], q[2]), new Vector3(q[3], q[4], q[5]), q[6], new Vector3(q[7], q[8], q[9])));
                    return s;
                }).ToArray();
                Console.WriteLine(string.Join("\t", Draw(a[1], a[2], views)));
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message + (e is IndexOutOfRangeException or NullReferenceException or ArgumentException ? "\n" + e.StackTrace : ""));
                return 1;
            }
        }
    }
}
