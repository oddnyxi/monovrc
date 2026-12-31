using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using F = AssetsTools.NET.AssetTypeValueField;

namespace Mono.Player
{
    sealed class Unity : IDisposable
    {
        public sealed class Mat
        {
            public Vector4 Color = Vector4.One;
            public int Tex = -1;
            public Vector2 Scale = Vector2.One, Offset;
            public bool Clear;
        }

        public sealed class Pic
        {
            public int W, H;
            public byte[] Rgba;
            public string Name;
        }

        private sealed class Shape
        {
            public Vector3[] V;
            public Vector2[] UV;
            public int[][] Parts;
            public byte[] Weights;
            public Vector4[] W;
            public int[] Bones;
            public Matrix4x4[] Bind;
        }

        public const int MostTris = 1500000;
        public readonly List<Vector3> Solid = new(), V = new();

        public sealed class Part
        {
            public string Name;
            public readonly List<Vector3> Solid = new();
            public readonly List<(string name, Vector3 lo, Vector3 hi)> Things = new();
        }

        public readonly Dictionary<(int, long), Part> Off = new();

        public readonly List<(string name, Vector3 at)> Spawns = new();
        public readonly List<Vector2> UV = new();
        public readonly List<int> I = new();
        public readonly List<ushort> M = new();
        public readonly List<Mat> Mats = new() { new Mat() };
        public readonly List<Pic> Pics = new();
        public readonly SortedDictionary<string, int> Missed = new();
        public readonly List<(string name, Vector3 lo, Vector3 hi)> Things = new();
        public bool Scene;

        private readonly AssetsManager _m = new() { UseTemplateFieldCache = true, UseQuickLookup = true };
        private readonly List<(AssetsFileInstance f, string name)> _files = new();
        private readonly Dictionary<string, (long at, long size)> _raw = new();
        private readonly Dictionary<(int, long), Matrix4x4> _where = new();
        private readonly Dictionary<(int, long), bool> _on = new();
        private readonly Dictionary<(int, long), Shape> _shapes = new();
        private readonly Dictionary<(int, long), int> _mats = new(), _pics = new();
        private FileStream _open;
        private int _side;

        public Unity(string file, string temp)
        {
            using var packed = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var a = new AssetBundleFile();
            a.Read(new AssetsFileReader(packed));
            _open = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
            a.Unpack(new AssetsFileWriter(_open));
            _open.Position = 0;
            var b = new AssetBundleFile();
            b.Read(new AssetsFileReader(_open));
            long data = b.Header.GetFileDataOffset();
            foreach (var d in b.BlockAndDirInfo.DirectoryInfos)
            {
                long at = data + (long)d.Offset, size = (long)d.DecompressedSize;
                _raw[Bare(d.Name)] = (at, size);
                if ((d.Flags & 4) != 0 && !d.Name.EndsWith(".resS") && !d.Name.EndsWith(".resource"))
                    _files.Add((_m.LoadAssetsFile(new SegmentStream(_open, at, size), d.Name, false, null), Bare(d.Name)));
            }

            Scene = _files.Any(f => f.name.EndsWith(".sharedassets"));
        }

        private static string Bare(string s) => s[(s.LastIndexOf('/') + 1)..].ToLowerInvariant();

        public void Dispose()
        {
            _m.UnloadAll(true);
            _open?.Dispose();
        }

        private (int file, long id) Ref(int file, F p)
        {
            if (p.IsDummy)
                return (-1, 0);
            int n = p["m_FileID"].AsInt;
            long id = p["m_PathID"].AsLong;
            if (id == 0)
                return (-1, 0);
            if (n == 0)
                return (file, id);
            var ex = _files[file].f.file.Metadata.Externals;
            if (n > ex.Count)
                return (-1, 0);
            string name = Bare(ex[n - 1].PathName);
            return (_files.FindIndex(x => x.name == name), id);
        }

        private F Get((int file, long id) r)
        {
            if (r.file < 0)
                return null;
            var info = _files[r.file].f.file.GetAssetInfo(r.id);
            return info == null ? null : _m.GetBaseField(_files[r.file].f, info);
        }

        private static readonly System.Text.RegularExpressions.Regex Plant = new("tree(?!t)|bush|hedge|foliage|leaves|palm|ivy", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        private static float N(F f) => f.AsFloat;
        private static Vector3 V3(F f) => new(N(f["x"]), N(f["y"]), N(f["z"]));

        private Matrix4x4 Where((int file, long id) t)
        {
            if (_where.TryGetValue(t, out var w))
                return w;
            var f = Get(t);
            if (f == null)
                return Matrix4x4.Identity;
            var q = f["m_LocalRotation"];
            w = Matrix4x4.CreateScale(V3(f["m_LocalScale"])) *
                Matrix4x4.CreateFromQuaternion(new Quaternion(N(q["x"]), N(q["y"]), N(q["z"]), N(q["w"]))) *
                Matrix4x4.CreateTranslation(V3(f["m_LocalPosition"]));
            var up = Ref(t.file, f["m_Father"]);
            if (up.file >= 0)
                w *= Where(up);
            return _where[t] = w;
        }

        private bool On((int file, long id) t)
        {
            if (_on.TryGetValue(t, out bool on))
                return on;
            var f = Get(t);
            if (f == null)
                return true;
            var up = Ref(t.file, f["m_Father"]);
            on = Get(Ref(t.file, f["m_GameObject"]))?["m_IsActive"].AsBool != false && (up.file < 0 || On(up));
            return _on[t] = on;
        }

        private Part Switch((int file, long id) t)
        {
            (int file, long id) off = (-1, 0);
            string name = "";
            for (var x = t; x.file >= 0 && Get(x) is { } f; x = Ref(x.file, f["m_Father"]))
                if (Get(Ref(x.file, f["m_GameObject"])) is { } go && !go["m_IsActive"].AsBool)
                {
                    if (off.file >= 0)
                        return null;
                    (off, name) = (x, go["m_Name"].AsString);
                }

            if (off.file < 0)
                return null;
            return Off.TryGetValue(off, out var p) ? p : Off[off] = new Part { Name = name + "#" + off.id };
        }

        private void Miss(string what) => Missed[what] = Missed.GetValueOrDefault(what) + 1;

        public void Read()
        {
            for (int n = 0; n < _files.Count; n++)
                foreach (var info in _files[n].f.file.GetAssetsOfType(AssetClassID.Texture2D))
                    _side++;
            _side = _side > 90 ? 256 : 512;
            for (int n = 0; n < _files.Count; n++)
            {
                var far = new HashSet<long>();
                foreach (var info in _files[n].f.file.GetAssetsOfType(AssetClassID.LODGroup))
                {
                    var l = _m.GetBaseField(_files[n].f, info)["m_LODs"]["Array"].Children;
                    var near = l.Take(1).SelectMany(Renderers).ToHashSet();
                    far.UnionWith(l.Skip(1).SelectMany(Renderers).Where(x => !near.Contains(x)));
                }

                foreach (var info in _files[n].f.file.GetAssetsOfType(AssetClassID.GameObject))
                    try
                    {
                        One(n, _m.GetBaseField(_files[n].f, info), far);
                    }
                    catch (Exception e)
                    {
                        Miss("trouble: " + e.GetType().Name + " " + e.Message);
                    }
            }
        }

        private static IEnumerable<long> Renderers(F lod) =>
            lod["renderers"]["Array"].Children.Select(r => r["renderer"]["m_PathID"].AsLong);

        private void One(int n, F go, HashSet<long> far)
        {
            (int, long) at = (-1, 0), filter = (-1, 0);
            var rest = new List<((int file, long id) r, AssetClassID kind)>();
            foreach (var c in go["m_Component"]["Array"].Children)
            {
                var r = Ref(n, c["component"]);
                if (r.file < 0)
                    continue;
                var kind = (AssetClassID)_files[r.file].f.file.GetAssetInfo(r.id).TypeId;
                if (kind is AssetClassID.Transform or AssetClassID.RectTransform)
                    at = r;
                else if (kind == AssetClassID.MeshFilter)
                    filter = r;
                else
                    rest.Add((r, kind));
            }

            List<Vector3> solid = Solid;
            Part part = null;
            if (On(at) && at.Item1 >= 0 && System.Text.RegularExpressions.Regex.IsMatch(go["m_Name"].AsString, @"^(vrc_?world|spawn.*|vrc_?scene.*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                foreach (var r in rest.Where(x => x.kind == AssetClassID.MonoBehaviour).Select(x => x.r))
                    if (Get(r) is { } script && script["spawns"] is { IsDummy: false } l && l["Array"] is { IsDummy: false } all)
                        foreach (var to in all.Children.Select(x => Ref(r.file, x)).Where(x => x.file >= 0))
                            Spawns.Insert(0, ("spawn", Where(to).Translation));
                Spawns.Add((go["m_Name"].AsString, Where(at).Translation));
            }

            if (!On(at))
            {
                if (at.Item1 < 0 || (part = Switch(at)) == null)
                    return;
                solid = part.Solid;
            }

            var here = Where(at);
            int layer = go["m_Layer"].AsInt;
            foreach (var (r, kind) in rest)
                switch (kind)
                {
                    case AssetClassID.BoxCollider or AssetClassID.SphereCollider or AssetClassID.CapsuleCollider or AssetClassID.MeshCollider:
                    {
                        var c = Get(r);
                        if (!c["m_Enabled"].AsBool || c["m_IsTrigger"].AsBool || layer is 5 or 9 or 10 or 12 or 13 or 14 or 17 or 18)
                            break;
                        if (kind == AssetClassID.MeshCollider)
                        {
                            var s = Form(Ref(r.file, c["m_Mesh"]));
                            var all = (s?.Parts.SelectMany(x => x) ?? Array.Empty<int>()).Select(i => Vector3.Transform(s.V[i], here)).ToList();
                            if (all.Count > 0 && Plant.IsMatch(go["m_Name"].AsString))
                            {
                                float top = all.Min(v => v.Y) + 2.3f;
                                all = all.Chunk(3).Where(x => x.All(v => v.Y < top)).SelectMany(x => x).ToList();
                            }

                            solid.AddRange(all);
                        }
                        else
                            Block(kind, c, here, solid);

                        break;
                    }
                    case AssetClassID.TerrainCollider:
                        Miss("terrain");
                        break;
                    case AssetClassID.MeshRenderer when filter.Item1 >= 0:
                    {
                        var c = Get(r);
                        if (!c["m_Enabled"].AsBool || far.Contains(r.id))
                            break;
                        var s = Form(Ref(filter.Item1, Get(filter)["m_Mesh"]));
                        if (s == null)
                        {
                            Miss("built-in shape");
                            break;
                        }

                        var b = c["m_StaticBatchInfo"];
                        int first = 0, count = s.Parts.Length;
                        var w = here;
                        if (!b.IsDummy && b["subMeshCount"].AsInt > 0)
                        {
                            (first, count) = (b["firstSubMesh"].AsInt, b["subMeshCount"].AsInt);
                            var root = Ref(r.file, c["m_StaticBatchRoot"]);
                            w = root.file < 0 ? Matrix4x4.Identity : Where(root);
                        }

                        if (part != null)
                        {
                            Vector3 lo2 = new(1e9f), hi2 = new(-1e9f);
                            foreach (int i in s.Parts.Skip(first).Take(count).SelectMany(x => x))
                            {
                                var v = Vector3.Transform(s.V[i], w);
                                (lo2, hi2) = (Vector3.Min(lo2, v), Vector3.Max(hi2, v));
                            }

                            if (Worth(hi2 - lo2))
                                part.Things.Add((go["m_Name"].AsString, lo2, hi2));
                            break;
                        }

                        int was = V.Count;
                        Show(r.file, c, s, first, count, i => Vector3.Transform(s.V[i], w));
                        if (V.Count > was)
                        {
                            Vector3 lo = V[was], hi = V[was];
                            for (int i = was; i < V.Count; i++)
                                (lo, hi) = (Vector3.Min(lo, V[i]), Vector3.Max(hi, V[i]));
                            if (Worth(hi - lo))
                                Things.Add((go["m_Name"].AsString, lo, hi));
                        }

                        break;
                    }
                    case AssetClassID.SkinnedMeshRenderer when part == null:
                    {
                        var c = Get(r);
                        if (!c["m_Enabled"].AsBool || far.Contains(r.id))
                            break;
                        var s = Form(Ref(r.file, c["m_Mesh"]));
                        if (s == null)
                            break;
                        var bones = c["m_Bones"]["Array"].Children.Select(x => Where(Ref(r.file, x))).ToArray();
                        if (s.W != null && s.Bind.Length > 0 && bones.Length >= s.Bind.Length)
                        {
                            var m = s.Bind.Select((x, i) => x * bones[i]).ToArray();
                            Show(r.file, c, s, 0, s.Parts.Length, i =>
                            {
                                var sum = Vector3.Zero;
                                float all = 0;
                                for (int k = 0; k < 4; k++)
                                {
                                    float x = k == 0 ? s.W[i].X : k == 1 ? s.W[i].Y : k == 2 ? s.W[i].Z : s.W[i].W;
                                    int bone = s.Bones[i * 4 + k];
                                    if (x <= 0 || bone >= m.Length)
                                        continue;
                                    sum += Vector3.Transform(s.V[i], m[bone]) * x;
                                    all += x;
                                }

                                return all > 0 ? sum / all : Vector3.Transform(s.V[i], here);
                            });
                        }
                        else
                            Show(r.file, c, s, 0, s.Parts.Length, i => Vector3.Transform(s.V[i], here));

                        break;
                    }
                }
        }

        private static bool Worth(Vector3 size) =>
            Math.Max(size.X, Math.Max(size.Y, size.Z)) is > .15f and < 4 && Math.Max(size.X, size.Z) < 3.2f && size.Y > .04f;

        private void Show(int file, F c, Shape s, int first, int count, Func<int, Vector3> place)
        {
            var mats = c["m_Materials"]["Array"].Children;
            var seen = new Dictionary<int, int>();
            for (int p = 0; p < count && first + p < s.Parts.Length; p++)
            {
                if (I.Count / 3 > MostTris)
                {
                    Miss("too much to see");
                    return;
                }

                ushort m = (ushort)(mats.Count == 0 ? 0 : Material(Ref(file, mats[Math.Min(p, mats.Count - 1)])));
                var part = s.Parts[first + p];
                for (int i = 0; i < part.Length; i++)
                {
                    if (!seen.TryGetValue(part[i], out int k))
                    {
                        seen[part[i]] = k = V.Count;
                        V.Add(place(part[i]));
                        UV.Add(s.UV?[part[i]] ?? default);
                    }

                    I.Add(k);
                    if (i % 3 == 0)
                        M.Add(m);
                }
            }
        }

        private void Block(AssetClassID kind, F c, Matrix4x4 w, List<Vector3> solid)
        {
            var o = V3(c["m_Center"]);
            if (kind == AssetClassID.BoxCollider)
            {
                var h = V3(c["m_Size"]) / 2;
                Vector3 P(int i) => Vector3.Transform(o + new Vector3((i & 1) != 0 ? h.X : -h.X, (i & 2) != 0 ? h.Y : -h.Y, (i & 4) != 0 ? h.Z : -h.Z), w);
                foreach (int i in new[] { 0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5 })
                    solid.Add(P(i));
                return;
            }

            var sc = new Vector3(new Vector3(w.M11, w.M12, w.M13).Length(), new Vector3(w.M21, w.M22, w.M23).Length(), new Vector3(w.M31, w.M32, w.M33).Length());
            int dir = kind == AssetClassID.CapsuleCollider ? c["m_Direction"].AsInt : 1;
            float around = dir == 0 ? Math.Max(sc.Y, sc.Z) : dir == 1 ? Math.Max(sc.X, sc.Z) : Math.Max(sc.X, sc.Y);
            float along = dir == 0 ? sc.X : dir == 1 ? sc.Y : sc.Z;
            if (kind == AssetClassID.SphereCollider)
                around = Math.Max(around, along);
            float r = c["m_Radius"].AsFloat * around, half = kind == AssetClassID.CapsuleCollider ? Math.Max(0, c["m_Height"].AsFloat * along / 2 - r) : 0;
            var mid = Vector3.Transform(o, w);
            Matrix4x4.Decompose(w, out _, out var turn, out _);
            Vector3 Q(int ring, int k)
            {
                float a = (float)(ring * Math.PI / 4 - Math.PI / 2), b = (float)(k * Math.PI / 4);
                float y = MathF.Sin(a) * r + (ring < 2 ? -half : ring > 2 ? half : 0), x = MathF.Cos(a) * r;
                var p = new Vector3(x * MathF.Cos(b), y, x * MathF.Sin(b));
                p = dir == 0 ? new Vector3(p.Y, p.X, p.Z) : dir == 2 ? new Vector3(p.X, p.Z, p.Y) : p;
                return mid + Vector3.Transform(p, turn);
            }

            for (int ring = 0; ring < 4; ring++)
                for (int k = 0; k < 8; k++)
                    solid.AddRange(new[] { Q(ring, k), Q(ring, k + 1), Q(ring + 1, k), Q(ring + 1, k), Q(ring, k + 1), Q(ring + 1, k + 1) });
        }

        private byte[] Stream(F s, byte[] own)
        {
            if (s.IsDummy || s["size"].AsUInt == 0)
                return own;
            if (!_raw.TryGetValue(Bare(s["path"].AsString), out var r))
                return Array.Empty<byte>();
            var b = new byte[s["size"].AsUInt];
            lock (_open)
            {
                _open.Position = r.at + (long)s["offset"].AsULong;
                _open.ReadExactly(b);
            }

            return b;
        }

        private Shape Form((int file, long id) r)
        {
            if (_shapes.TryGetValue(r, out var s))
                return s;
            var f = Get(r);
            return _shapes[r] = f == null ? null : Form(r.file, f);
        }

        private Shape Form(int file, F f)
        {
            var s = new Shape();
            var vd = f["m_VertexData"];
            int count = (int)vd["m_VertexCount"].AsUInt;
            var data = Stream(f["m_StreamData"], vd["m_DataSize"].AsByteArray);
            int year = int.Parse(_files[file].f.file.Metadata.UnityVersion.Split('.')[0]);
            var ch = vd["m_Channels"]["Array"].Children
                .Select(c => (stream: (int)c["stream"].AsByte, at: (int)c["offset"].AsByte, kind: (int)c["format"].AsByte, n: c["dimension"].AsByte & 15)).ToArray();
            int Kind(int k) => year >= 2019 || k < 2 ? k : k == 2 ? 2 : k - 1;
            int Bytes(int k) => Kind(k) switch { 0 or 10 or 11 => 4, 1 or 4 or 5 or 8 or 9 => 2, _ => 1 };
            var stride = new int[8];
            foreach (var c in ch.Where(c => c.n > 0))
                stride[c.stream] = Math.Max(stride[c.stream], c.at + c.n * Bytes(c.kind));
            var begin = new int[8];
            for (int i = 0, at = 0; i < 8; i++)
            {
                stride[i] = (stride[i] + 3) & ~3;
                begin[i] = at;
                at = (at + stride[i] * count + 15) & ~15;
            }

            float Read(int c, int v, int k)
            {
                var x = ch[c];
                int at = begin[x.stream] + stride[x.stream] * v + x.at + k * Bytes(x.kind);
                return Kind(x.kind) switch
                {
                    0 => BitConverter.ToSingle(data, at),
                    1 => (float)BitConverter.ToHalf(data, at),
                    2 => data[at] / 255f,
                    3 => (sbyte)data[at] / 127f,
                    4 => BitConverter.ToUInt16(data, at) / 65535f,
                    5 => BitConverter.ToInt16(data, at) / 32767f,
                    6 => data[at],
                    7 => (sbyte)data[at],
                    8 => BitConverter.ToUInt16(data, at),
                    9 => BitConverter.ToInt16(data, at),
                    10 => BitConverter.ToUInt32(data, at),
                    _ => BitConverter.ToInt32(data, at)
                };
            }

            int uv = year >= 2018 ? 4 : 3;
            var parts = f["m_SubMeshes"]["Array"].Children;
            var pack = f["m_CompressedMesh"];
            if (count > 0 && ch.Length > 0 && ch[0].n >= 3)
            {
                s.V = Enumerable.Range(0, count).Select(i => new Vector3(Read(0, i, 0), Read(0, i, 1), Read(0, i, 2))).ToArray();
                if (ch.Length > uv && ch[uv].n >= 2)
                    s.UV = Enumerable.Range(0, count).Select(i => new Vector2(Read(uv, i, 0), Read(uv, i, 1))).ToArray();
                if (ch.Length > 13 && ch[13].n > 0)
                {
                    int n = Math.Min(4, ch[13].n), nw = Math.Min(4, ch[12].n);
                    s.W = new Vector4[count];
                    s.Bones = new int[count * 4];
                    var x = new float[4];
                    for (int i = 0; i < count; i++)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            x[k] = nw == 0 ? k == 0 ? 1 : 0 : k < nw ? Read(12, i, k) : 0;
                            s.Bones[i * 4 + k] = k < n ? (int)Read(13, i, k) : 0;
                        }

                        s.W[i] = new Vector4(x[0], x[1], x[2], x[3]);
                    }
                }

                var ib = f["m_IndexBuffer"]["Array"].AsByteArray;
                bool wide = !f["m_IndexFormat"].IsDummy && f["m_IndexFormat"].AsInt == 1;
                s.Parts = parts.Select(p =>
                {
                    int at = (int)p["firstByte"].AsUInt, n = (int)p["indexCount"].AsUInt, up = p["baseVertex"].IsDummy ? 0 : (int)p["baseVertex"].AsUInt;
                    var ix = Enumerable.Range(0, n).Select(i => up + (wide ? BitConverter.ToInt32(ib, at + i * 4) : BitConverter.ToUInt16(ib, at + i * 2))).ToArray();
                    return Tris(p["topology"].AsInt, ix, count);
                }).ToArray();
            }
            else if (!pack.IsDummy && pack["m_Vertices"]["m_NumItems"].AsUInt > 0)
            {
                var v = Floats(pack["m_Vertices"]);
                s.V = Enumerable.Range(0, v.Length / 3).Select(i => new Vector3(v[i * 3], v[i * 3 + 1], v[i * 3 + 2])).ToArray();
                var u = Floats(pack["m_UV"]);
                if (u.Length >= s.V.Length * 2)
                    s.UV = Enumerable.Range(0, s.V.Length).Select(i => new Vector2(u[i * 2], u[i * 2 + 1])).ToArray();
                var t = Bits(pack["m_Triangles"]).Select(x => (int)x).ToArray();
                int size = !f["m_IndexFormat"].IsDummy && f["m_IndexFormat"].AsInt == 1 ? 4 : 2;
                s.Parts = parts.Select(p => Tris(p["topology"].AsInt,
                    t.Skip((int)p["firstByte"].AsUInt / size).Take((int)p["indexCount"].AsUInt).ToArray(), s.V.Length)).ToArray();
                if (pack["m_BoneIndices"]["m_NumItems"].AsUInt > 0)
                    Miss("packed skin");
            }
            else
                return null;

            s.Bind = f["m_BindPose"]["Array"].Children.Select(m =>
            {
                float E(int row, int col) => m[$"e{row}{col}"].AsFloat;
                return new Matrix4x4(E(0, 0), E(1, 0), E(2, 0), 0, E(0, 1), E(1, 1), E(2, 1), 0, E(0, 2), E(1, 2), E(2, 2), 0, E(0, 3), E(1, 3), E(2, 3), 1);
            }).ToArray();
            return s;
        }

        private static int[] Tris(int topology, int[] x, int count)
        {
            if (topology == 2)
                x = Enumerable.Range(0, x.Length / 4).SelectMany(i => new[] { x[i * 4], x[i * 4 + 1], x[i * 4 + 2], x[i * 4], x[i * 4 + 2], x[i * 4 + 3] }).ToArray();
            else if (topology != 0)
                return Array.Empty<int>();
            return x.Any(i => i < 0 || i >= count) ? Array.Empty<int>() : x[..(x.Length / 3 * 3)];
        }

        private static uint[] Bits(F p)
        {
            int n = (int)p["m_NumItems"].AsUInt, bits = p["m_BitSize"].AsByte;
            var d = p["m_Data"]["Array"].AsByteArray;
            var r = new uint[n];
            for (long i = 0, at = 0; i < n; i++)
                for (int k = 0; k < bits; k++, at++)
                    r[i] |= (uint)(d[at >> 3] >> (int)(at & 7) & 1) << k;
            return r;
        }

        private static float[] Floats(F p)
        {
            float start = p["m_Start"].AsFloat, range = p["m_Range"].AsFloat, most = (1L << p["m_BitSize"].AsByte) - 1;
            return Bits(p).Select(x => start + (most > 0 ? x / most * range : 0)).ToArray();
        }

        private int Material((int file, long id) r)
        {
            if (r.file < 0)
                return 0;
            if (_mats.TryGetValue(r, out int n))
                return n;
            var f = Get(r);
            if (f == null || Mats.Count > 60000)
                return 0;
            var m = new Mat();
            var p = f["m_SavedProperties"];
            string Name(F x) => x["first"].Value != null ? x["first"].AsString : x["first"]["name"].AsString;
            var tex = p["m_TexEnvs"]["Array"].Children.ToList();
            var main = tex.FirstOrDefault(x => Name(x) == "_MainTex" && x["second"]["m_Texture"]["m_PathID"].AsLong != 0) ??
                       tex.FirstOrDefault(x => Name(x) is "_EmissionMap" or "_BaseMap" or "_Texture" or "_Tex" && x["second"]["m_Texture"]["m_PathID"].AsLong != 0);
            if (main != null)
            {
                var s = main["second"];
                m.Tex = Picture(Ref(r.file, s["m_Texture"]));
                m.Scale = new Vector2(s["m_Scale"]["x"].AsFloat, s["m_Scale"]["y"].AsFloat);
                m.Offset = new Vector2(s["m_Offset"]["x"].AsFloat, s["m_Offset"]["y"].AsFloat);
            }

            var c = p["m_Colors"]["Array"].Children.FirstOrDefault(x => Name(x) == "_Color")?["second"];
            if (c != null)
                m.Color = new Vector4(N(c["r"]), N(c["g"]), N(c["b"]), N(c["a"]));
            float mode = p["m_Floats"]["Array"].Children.FirstOrDefault(x => Name(x) == "_Mode")?["second"].AsFloat ?? 0;
            m.Clear = mode >= 1 || f["m_CustomRenderQueue"].AsInt >= 2450;
            Mats.Add(m);
            return _mats[r] = Mats.Count - 1;
        }

        private int Picture((int file, long id) r)
        {
            if (r.file < 0)
                return -1;
            if (_pics.TryGetValue(r, out int n))
                return n;
            _pics[r] = -1;
            var info = _files[r.file].f.file.GetAssetInfo(r.id);
            if (info == null || info.TypeId != (int)AssetClassID.Texture2D)
                return -1;
            var f = Get(r);
            int w = f["m_Width"].AsInt, h = f["m_Height"].AsInt, kind = f["m_TextureFormat"].AsInt;
            var d = Stream(f["m_StreamData"], f["image data"].AsByteArray);
            int at = 0;
            for (int left = f["m_MipCount"].AsInt; Math.Max(w, h) > _side && left > 1; left--)
            {
                at += Picture2.Bytes(kind, w, h);
                (w, h) = (Math.Max(1, w / 2), Math.Max(1, h / 2));
            }

            var rgba = Picture2.Decode(kind, w, h, d, at);
            if (rgba == null)
            {
                Miss("picture of kind " + kind);
                return -1;
            }

            while (Math.Max(w, h) > _side)
                (rgba, w, h) = Picture2.Half(rgba, w, h);
            Pics.Add(new Pic { W = w, H = h, Rgba = rgba, Name = f["m_Name"].AsString });
            return _pics[r] = Pics.Count - 1;
        }
    }
}
