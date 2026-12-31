using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Mono.Player
{
    public sealed class Ground
    {
        private const float Cell = 1;
        public const float Up = .36f;
        private readonly Vector3[] _v;
        private readonly Dictionary<(int, int), List<int>> _cells;
        private readonly List<int> _huge;
        public int Count => _v.Length / 3;

        public Ground(IReadOnlyList<Vector3> corners)
        {
            var v = new List<Vector3>();
            for (int i = 0; i + 2 < corners.Count; i += 3)
            {
                Vector3 a = corners[i], b = corners[i + 1], c = corners[i + 2];
                float s = a.X + a.Y + a.Z + b.X + b.Y + b.Z + c.X + c.Y + c.Z;
                if (float.IsFinite(s) && Vector3.Cross(b - a, c - a).LengthSquared() > 1e-12f)
                    v.AddRange(new[] { a, b, c });
            }

            _v = v.ToArray();
            _cells = new();
            _huge = new();
            for (int i = 0; i < _v.Length; i += 3)
            {
                Vector3 lo = Vector3.Min(_v[i], Vector3.Min(_v[i + 1], _v[i + 2])), hi = Vector3.Max(_v[i], Vector3.Max(_v[i + 1], _v[i + 2]));
                if ((hi.X - lo.X) * (hi.Z - lo.Z) > 1500 || hi.X - lo.X > 400 || hi.Z - lo.Z > 400)
                {
                    _huge.Add(i);
                    continue;
                }

                for (int x = At(lo.X); x <= At(hi.X); x++)
                    for (int z = At(lo.Z); z <= At(hi.Z); z++)
                    {
                        if (!_cells.TryGetValue((x, z), out var l))
                            _cells[(x, z)] = l = new List<int>();
                        l.Add(i);
                    }
            }
        }

        private Ground(Ground g) => (_v, _cells, _huge) = (g._v, g._cells, g._huge);

        public Ground Copy() => new(this);

        private static int At(float f) => (int)MathF.Floor(f / Cell);

        public static Ground Load(string file)
        {
            using var r = new BinaryReader(new BufferedStream(File.OpenRead(file), 1 << 16));
            r.ReadString();
            var v = new Vector3[r.ReadInt32()];
            for (int i = 0; i < v.Length; i++)
                v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            return new Ground(v);
        }

        public sealed record Part(string Name, Vector3[] Corners, List<Thing> Things)
        {
            private Ground _alone;
            public Ground Alone => _alone ??= new Ground(Corners);
        }

        public static List<Part> Off(string file)
        {
            var l = new List<Part>();
            using var r = new BinaryReader(new BufferedStream(File.OpenRead(file), 1 << 16));
            r.ReadString();
            Vector3 V() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var name = r.ReadString();
                var c = new Vector3[r.ReadInt32()];
                for (int i = 0; i < c.Length; i++)
                    c[i] = V();
                var things = new List<Thing>();
                for (int k = r.ReadInt32(); k > 0; k--)
                    things.Add(new Thing(r.ReadString(), V(), V()));
                l.Add(new Part(name, c, things));
            }

            return l;
        }

        public Ground With(Part p) => new(_v.Concat(p.Corners).ToArray());

        public Part Under(IEnumerable<Part> off, Vector3 feet) => Floor(feet, .15f, .15f) != null ? null
            : off.Where(p => p.Alone.Floor(feet, .13f, .13f) != null).MinBy(p => p.Corners.Length + (p.Name.Contains("xplat", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("quest", StringComparison.OrdinalIgnoreCase) ? 1 << 24 : 0));

        private IEnumerable<int> Near(Vector3 p, float r)
        {
            for (int x = At(p.X - r); x <= At(p.X + r); x++)
                for (int z = At(p.Z - r); z <= At(p.Z + r); z++)
                    if (_cells.TryGetValue((x, z), out var l))
                        foreach (int i in l)
                            yield return i;
            foreach (int i in _huge)
                yield return i;
        }

        public float? Floor(Vector3 p, float step = .5f, float deep = 3)
        {
            float best = float.MinValue;
            foreach (int i in Near(p, 0))
            {
                Vector3 a = _v[i], b = _v[i + 1], c = _v[i + 2];
                float d = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                if (Math.Abs(d) < 1e-9f)
                    continue;
                float u = ((p.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (p.Z - a.Z)) / d, w = ((b.X - a.X) * (p.Z - a.Z) - (p.X - a.X) * (b.Z - a.Z)) / d;
                if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f)
                    continue;
                float y = a.Y + u * (b.Y - a.Y) + w * (c.Y - a.Y);
                if (y > best && y <= p.Y + step && y >= p.Y - deep)
                    best = y;
            }

            return best > float.MinValue ? best : null;
        }

        public Vector3 Out(Vector3 p, float r = .24f)
        {
            for (int round = 0; round < 3; round++)
            {
                var push = Vector3.Zero;
                float most = 0;
                foreach (int i in Near(p, r))
                {
                    Vector3 a = _v[i], b = _v[i + 1], c = _v[i + 2];
                    if (Math.Max(a.Y, Math.Max(b.Y, c.Y)) < p.Y + .5f || Math.Min(a.Y, Math.Min(b.Y, c.Y)) > p.Y + 1.6f)
                        continue;
                    var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                    if (Math.Abs(n.Y) > .7f)
                        continue;
                    foreach (float h in new[] { .55f, .9f, 1.25f, 1.55f })
                    {
                        var q = p + new Vector3(0, h, 0);
                        var d = q - Closest(q, a, b, c);
                        if (Math.Abs(d.Y) > r)
                            continue;
                        d.Y = 0;
                        float far = d.Length();
                        if (far >= r || r - far <= most)
                            continue;
                        most = r - far;
                        push = far > 1e-4f ? d / far * most : new Vector3(n.X, 0, n.Z) * most;
                    }
                }

                if (most < .001f)
                    return p;
                p += push;
            }

            return p;
        }

        private const float Grid = .3f;
        private readonly Dictionary<(int, int, int), float?> _stand = new();

        private float? Stand(int x, int z, float y)
        {
            var key = (x, z, (int)MathF.Round(y / .25f));
            if (_stand.TryGetValue(key, out var r))
                return r;
            if (_stand.Count > 60000)
                _stand.Clear();
            var p = new Vector3(x * Grid, y, z * Grid);
            r = Floor(p, Up, .6f);
            if (r is float f)
            {
                p.Y = f;
                if (Vector3.Distance(Out(p, .25f), p) > .02f)
                    r = null;
            }

            return _stand[key] = r;
        }

        public List<Vector3> Way(Vector3 a, Vector3 b, int most = 2500) => Search(a, b, most, out _, out _);

        public Vector3? Enter(Vector3 p) => (Floor(p, .7f, 4) ?? Floor(p, 1.8f, 1)) is float y ? new Vector3(p.X, y, p.Z) : null;

        public float Room(Vector3 p, float most = 120)
        {
            Search(p, p + new Vector3(0, 0, 500), (int)(most / Grid / Grid), out _, out int n);
            return n * Grid * Grid;
        }

        public Vector3? Begin(IEnumerable<Vector3> ways, List<Thing> things)
        {
            var into = ways.Select(Enter).FirstOrDefault(x => x != null);
            if (into is Vector3 a && Room(a) > 45)
                return a;
            var told = things.Where(t => Memory.Words(t.Name) != null).ToList();
            foreach (var t in told.Where(t => told.Count(o => Vector3.Distance(o.Mid, t.Mid) < 5) > 4).DefaultIfEmpty(told.FirstOrDefault()).Where(t => t != null)
                .OrderBy(t => into is Vector3 b ? new Vector2(t.Mid.X - b.X, t.Mid.Z - b.Z).Length() + 6 * Math.Abs(t.Lo.Y - b.Y - .8f) : 0).Take(12))
                for (int k = 0; k < 24; k++)
                {
                    var p = t.Mid + Seen.Ahead(k * 30) * (k < 12 ? 1.6f : 2.6f);
                    if (Floor(p, .1f, 2.2f) is not float y)
                        continue;
                    p.Y = y;
                    if (Vector3.Distance(Out(p, .4f), p) < .01f && Room(p) > 45)
                        return p;
                }

            return into;
        }

        public Vector3 Arrive(Vector3 at, int n)
        {
            for (int k = 0; k < 40; k++)
            {
                var p = at + Seen.Ahead((n + k * 5) * 137.5f) * (1 + (n * 7 + k * 3) % 11 * .2f);
                if (Floor(p, Up, .6f) is not float y)
                    continue;
                p.Y = y;
                if (Vector3.Distance(Out(p, .3f), p) < .01f && Way(at, p, 900) != null && Way(p, at, 900) != null)
                    return p;
            }

            return at;
        }

        public Vector3? Toward(Vector3 a, Vector3 b)
        {
            var way = Search(a, b, 2200, out var near, out _);
            var p = way != null ? way[^1] : near;
            return new Vector2(p.X - a.X, p.Z - a.Z).Length() > 2 ? p : null;
        }

        private List<Vector3> Search(Vector3 a, Vector3 b, int most, out Vector3 near, out int seen)
        {
            seen = 0;
            near = a;
            float nearest = 1e9f;
            (int x, int z) S(Vector3 p) => ((int)MathF.Round(p.X / Grid), (int)MathF.Round(p.Z / Grid));
            var from = S(a);
            var to = S(b);
            float Left((int x, int z) c) => new Vector2(c.x - to.x, c.z - to.z).Length() * Grid;
            var open = new PriorityQueue<(int x, int z), float>();
            var best = new Dictionary<(int, int), (float cost, (int, int) back, float y)> { [from] = (0, from, a.Y) };
            var shut = new HashSet<(int, int)>();
            open.Enqueue(from, 0);
            (int x, int z) end = from;
            while (open.TryDequeue(out var c, out _) && shut.Count < most)
            {
                if (!shut.Add(c))
                    continue;
                seen++;
                var (cost, _, y) = best[c];
                float off = Left(c) + 2 * Math.Abs(y - b.Y);
                if (off < nearest)
                    (nearest, near) = (off, new Vector3(c.x * Grid, y, c.z * Grid));
                if (Left(c) < .45f && Math.Abs(y - b.Y) < .7f)
                {
                    end = c;
                    break;
                }

                for (int k = 0; k < 9; k++)
                {
                    int dx = k % 3 - 1, dz = k / 3 - 1;
                    var n = (x: c.x + dx, z: c.z + dz);
                    if (k == 4 || shut.Contains(n) || Stand(n.x, n.z, y) is not float f)
                        continue;
                    if (dx != 0 && dz != 0 && (Stand(c.x + dx, c.z, y) == null || Stand(c.x, c.z + dz, y) == null))
                        continue;
                    float all = cost + (dx != 0 && dz != 0 ? 1.414f : 1) * Grid;
                    if (best.TryGetValue(n, out var o) && o.cost <= all)
                        continue;
                    best[n] = (all, c, f);
                    open.Enqueue(n, all + Left(n));
                }
            }

            if (end == from)
                return Left(from) < .5f ? new List<Vector3> { b } : null;
            var way = new List<Vector3>();
            for (var c = end; c != from; c = best[c].back)
                way.Add(new Vector3(c.x * Grid, best[c].y, c.z * Grid));
            way.Reverse();
            return way;
        }

        public bool Clear(Vector3 a, Vector3 b)
        {
            var d = b - a;
            int n = Math.Max(1, (int)(new Vector2(d.X, d.Z).Length() / .15f));
            float y = a.Y;
            for (int i = 1; i <= n; i++)
            {
                var p = a + d * (i / (float)n);
                p.Y = y;
                if (Floor(p, Up, .6f) is not float f)
                    return false;
                p.Y = y = f;
                if (Vector3.Distance(Out(p, .2f), p) > .03f)
                    return false;
            }

            return true;
        }

        public float Free(Vector3 a, Vector3 b)
        {
            var d = b - a;
            float best = 1, step = Cell * .5f;
            int n = Math.Max(1, (int)(new Vector2(d.X, d.Z).Length() / step));
            var done = new HashSet<int>();
            for (int k = 0; k <= n; k++)
                foreach (int i in Near(a + d * (k / (float)n), step))
                {
                    if (!done.Add(i))
                        continue;
                    Vector3 e = _v[i + 1] - _v[i], f = _v[i + 2] - _v[i], p = Vector3.Cross(d, f);
                    float det = Vector3.Dot(e, p);
                    if (Math.Abs(det) < 1e-9f)
                        continue;
                    var t = a - _v[i];
                    float u = Vector3.Dot(t, p) / det;
                    var q = Vector3.Cross(t, e);
                    float v = Vector3.Dot(d, q) / det, w = Vector3.Dot(f, q) / det;
                    if (u >= 0 && v >= 0 && u + v <= 1 && w > 0 && w < best)
                        best = w;
                }

            return best;
        }

        private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0)
                return a;
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3)
                return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0)
                return a + ab * (d1 / (d1 - d3));
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6)
                return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0)
                return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
            float k = 1 / (va + vb + vc);
            return a + ab * (vb * k) + ac * (vc * k);
        }
    }
}
