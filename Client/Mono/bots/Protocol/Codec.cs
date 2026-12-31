// SPDX-License-Identifier: GPL-3.0-only
// GpBinaryV18 ("Protocol18") codec, ported from the server's photon/codec.js (adapted from Segually/photon-server,
// GPL-3.0). Little-endian fixed numbers, LEB128/zigzag compressed integers, 1-byte parameter counts.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Numerics;
using System.Text;

namespace NebulaLocal.Protocol
{
    public sealed class PV
    {
        public string Kind;
        public object Value;
        public byte[] Raw;

        public PV(string k, object v)
        {
            Kind = k;
            Value = v;
        }

        public long L => Convert.ToInt64(Value);
        public int I => Convert.ToInt32(Value);
        public string S => Value as string;
        public byte[] Bytes => Value as byte[];
        public List<KeyValuePair<PV, PV>> Hash => (List<KeyValuePair<PV, PV>>)Value;
        public PV[] Arr => (PV[])Value;

        public override string ToString() => Kind == "custom"
            ? $"custom{((Custom)Value).Code}({((Custom)Value).Data.Length})"
            : Value is byte[] b
            ? $"byte[{b.Length}]"
            : Value is Array a
            ? $"{Kind}[{a.Length}]"
            : $"{Value}";
    }

    public static class PvJson
    {
        public static object Plain(PV v, int depth = 0)
        {
            if (v == null || v.Kind == "null")
                return null;
            if (depth > 8)
                return "…";
            switch (v.Kind)
            {
                case "byte[]":
                {
                    var b = v.Bytes;
                    return new
                    {
                        bytes = b.Length,
                        hex = Sys.ToHexString(b, 0, Math.Min(b.Length, 48)) + (b.Length > 48 ? "…" : "")
                    };
                }

                case "custom":
                {
                    var c = (Custom)v.Value;
                    if (c.Code == 0x56 && c.Data.Length == 12)
                        return new
                        {
                            x = BitConverter.ToSingle(c.Data, 0),
                            y = BitConverter.ToSingle(c.Data, 4),
                            z = BitConverter.ToSingle(c.Data, 8)
                        };
                    return new { custom = c.Code, hex = Sys.ToHexString(c.Data) };
                }

                case "hash":
                case "dict":
                {
                    var o = new Dictionary<string, object>();
                    foreach (var kv in v.Hash)
                        o[Convert.ToString(kv.Key.Value) ?? "null"] = Plain(kv.Value, depth + 1);
                    return o;
                }

                case "object[]":
                    return v.Arr.Select(x => Plain(x, depth + 1)).ToArray();
                case "float":
                {
                    var f = (float)v.Value;
                    return Sys.IsFinite(f) ? f : f.ToString();
                }

                default:
                    return v.Value;
            }
        }

        public static PV Get(PV map, string key) => map != null && (map.Kind is "hash" or "dict")
            ? map.Hash.FirstOrDefault(e => e.Key.Kind == "string" && e.Key.S == key).Value
            : null;

        public static PV Get(PV map, byte key) => map != null && (map.Kind is "hash" or "dict")
            ? map.Hash.FirstOrDefault(e => e.Key.Kind == "byte" && e.Key.I == key).Value
            : null;
    }

    public sealed class Custom
    {
        public byte Code;
        public byte[] Data;
    }

    public sealed class Message
    {
        public int Type;
        public byte Code;
        public short Ret;
        public PV Debug;
        public Dictionary<byte, PV> Params = new();

        public PV P(byte k) => Params.TryGetValue(k, out var v) ? v : null;
    }

    public static class Codec
    {
        public const int TInit = 0;
        public const int TInitResp = 1;
        public const int TOp = 2;
        public const int TOpResp = 3;
        public const int TEvent = 4;
        public const int TInternal = 6;
        public const int TInternalResp = 7;

        private sealed class Reader
        {
            public byte[] B;
            public int O;

            public Reader(byte[] b, int o = 0)
            {
                B = b;
                O = o;
            }

            public byte U8()
            {
                if (O >= B.Length)
                    throw new InvalidDataException("truncated");
                return B[O++];
            }

            public byte[] Take(int n)
            {
                if (n < 0 || O + n > B.Length)
                    throw new InvalidDataException("truncated");
                var s = new byte[n];
                Array.Copy(B, O, s, 0, n);
                O += n;
                return s;
            }

            public ulong Var(int max = 5)
            {
                ulong v = 0;
                for (int i = 0; i < max; i++)
                {
                    byte x = U8();
                    v |= (ulong)(x & 0x7f) << (7 * i);
                    if ((x & 0x80) == 0)
                        return v;
                }

                throw new InvalidDataException("varint too long");
            }

            public int Count(int min = 1)
            {
                int n = (int)Var();
                if ((long)n * min > B.Length - O)
                    throw new InvalidDataException("count exceeds data");
                return n;
            }
        }

        private static long Zig(ulong v) => (long)(v >> 1) ^ -(long)(v & 1);

        public static PV ReadValue(byte[] b)
        {
            var r = new Reader(b);
            return Read(r);
        }

        private static PV Read(Reader r, int depth = 0)
        {
            int start = r.O;
            byte t = r.U8();
            var v = Body(r, t, depth);
            v.Raw = new byte[r.O - start];
            Array.Copy(r.B, start, v.Raw, 0, v.Raw.Length);
            return v;
        }

        private static PV Body(Reader r, byte t, int depth)
        {
            if (depth > 32)
                throw new InvalidDataException("too deep");
            if ((t & 0x80) != 0 && t < 0xe5)
                return new PV("custom", new Custom { Code = (byte)(t & 0x7f), Data = r.Take(r.Count()) });
            PV V(string k, object val) => new PV(k, val);
            string Str() => Encoding.UTF8.GetString(r.Take(r.Count()));
            switch (t)
            {
                case 8:
                    return V("null", null);
                case 2:
                    return V("bool", r.U8() != 0);
                case 0x1b:
                    return V("bool", false);
                case 0x1c:
                    return V("bool", true);
                case 3:
                    return V("byte", r.U8());
                case 0x22:
                    return V("byte", (byte)0);
                case 0x1d:
                    return V("short", (short)0);
                case 0x1e:
                    return V("int", 0);
                case 0x20:
                    return V("float", 0f);
                case 0x21:
                    return V("double", 0d);
                case 0x1f:
                    return V("long", 0L);
                case 4:
                {
                    var x = r.Take(2);
                    return V("short", BitConverter.ToInt16(x, 0));
                }

                case 5:
                {
                    var x = r.Take(4);
                    return V("float", BitConverter.ToSingle(x, 0));
                }

                case 6:
                {
                    var x = r.Take(8);
                    return V("double", BitConverter.ToDouble(x, 0));
                }

                case 7:
                    return V("string", Str());
                case 9:
                    return V("int", (int)Zig(r.Var()));
                case 0x0b:
                    return V("int", (int)r.U8());
                case 0x0c:
                    return V("int", -(int)r.U8());
                case 0x0d:
                {
                    var x = r.Take(2);
                    return V("int", (int)BitConverter.ToUInt16(x, 0));
                }

                case 0x0e:
                {
                    var x = r.Take(2);
                    return V("int", -(int)BitConverter.ToUInt16(x, 0));
                }

                case 0x0a:
                    return V("long", Zig(r.Var(10)));
                case 0x0f:
                    return V("long", (long)r.U8());
                case 0x10:
                    return V("long", -(long)r.U8());
                case 0x13:
                {
                    byte code = r.U8();
                    return V("custom", new Custom { Code = code, Data = r.Take(r.Count()) });
                }

                case 0x43:
                    return V("byte[]", r.Take(r.Count()));
                case 0x15:
                {
                    int n = r.Count(2);
                    var h = new List<KeyValuePair<PV, PV>>(n);
                    for (int i = 0; i < n; i++)
                    {
                        var k = Read(r, depth + 1);
                        var val = Read(r, depth + 1);
                        h.Add(new(k, val));
                    }

                    return V("hash", h);
                }

                case 0x14:
                {
                    byte kt = r.U8(), vt = r.U8();
                    int n = r.Count();
                    var h = new List<KeyValuePair<PV, PV>>(n);
                    for (int i = 0; i < n; i++)
                    {
                        var k = kt == 0 ? Read(r, depth + 1) : Body(r, kt, depth + 1);
                        var val = vt == 0 ? Read(r, depth + 1) : Body(r, vt, depth + 1);
                        h.Add(new(k, val));
                    }

                    return V("dict", h);
                }

                case 0x17:
                case 0x40:
                {
                    int n = r.Count();
                    var a = new PV[n];
                    for (int i = 0; i < n; i++)
                        a[i] = Read(r, depth + 1);
                    return V("object[]", a);
                }

                case 0x49:
                {
                    int n = r.Count();
                    var a = new int[n];
                    for (int i = 0; i < n; i++)
                        a[i] = (int)Zig(r.Var());
                    return V("int[]", a);
                }

                case 0x47:
                {
                    int n = r.Count();
                    var a = new string[n];
                    for (int i = 0; i < n; i++)
                        a[i] = Str();
                    return V("string[]", a);
                }

                case 0x45:
                {
                    int n = r.Count(4);
                    var a = new float[n];
                    for (int i = 0; i < n; i++)
                        a[i] = BitConverter.ToSingle(r.Take(4), 0);
                    return V("float[]", a);
                }

                case 0x42:
                {
                    int n = (int)r.Var();
                    var bits = r.Take((n + 7) / 8);
                    var a = new bool[n];
                    for (int i = 0; i < n; i++)
                        a[i] = ((bits[i >> 3] >> (i & 7)) & 1) != 0;
                    return V("bool[]", a);
                }

                default:
                    throw new InvalidDataException($"unsupported type 0x{t:X2}");
            }
        }

        public static Message ParseMessage(byte[] b)
        {
            var r = new Reader(b);
            if (r.U8() != 0xf3)
                throw new InvalidDataException("bad magic");
            int type = r.U8() & 0x7f;
            var m = new Message { Type = type };
            if (type is TOp or TOpResp or TEvent or TInternal or TInternalResp)
            {
                m.Code = r.U8();
                if (type is TOpResp or TInternalResp)
                {
                    var x = r.Take(2);
                    m.Ret = BitConverter.ToInt16(x, 0);
                    m.Debug = Read(r);
                }

                if (r.O < b.Length)
                {
                    int n = r.U8();
                    for (int i = 0; i < n; i++)
                    {
                        byte c = r.U8();
                        m.Params[c] = Read(r);
                    }
                }
            }

            return m;
        }

        public static byte[] Varint(long value)
        {
            ulong x = (ulong)value;
            var o = new List<byte>();
            while (x >= 0x80)
            {
                o.Add((byte)(x | 0x80));
                x >>= 7;
            }

            o.Add((byte)x);
            return o.ToArray();
        }

        private static byte[] Zz(long v) => Varint((long)(((ulong)v << 1) ^ (ulong)(v >> 63)));

        private static byte[] Cat(params byte[][] parts)
        {
            using var ms = new MemoryStream();
            foreach (var p in parts)
                ms.Write(p, 0, p.Length);
            return ms.ToArray();
        }

        private static byte[] T(byte t, params byte[][] rest)
        {
            using var ms = new MemoryStream();
            ms.WriteByte(t);
            foreach (var p in rest)
                ms.Write(p, 0, p.Length);
            return ms.ToArray();
        }

        private static byte[] RawStr(string s)
        {
            var b = Encoding.UTF8.GetBytes(s ?? "");
            return Cat(Varint(b.Length), b);
        }

        public static class W
        {
            public static byte[] Nil() => new byte[] { 8 };

            public static byte[] Bool(bool v) => new byte[] { (byte)(v ? 0x1c : 0x1b) };

            public static byte[] Byte(byte v) => new byte[] { 3, v };

            public static byte[] Int(int v)
            {
                if (v != (v | 0))
                    throw new ArgumentException("not int32");
                return T(9, Zz(v));
            }

            public static byte[] Long(long v) => T(0x0a, Zz(v));

            public static byte[] Str(string s) => s == null ? Nil() : T(7, RawStr(s));

            public static byte[] Bytes(byte[] b) => T(0x43, Varint(b.Length), b);

            public static byte[] Ints(IReadOnlyList<int> a)
            {
                using var ms = new MemoryStream();
                ms.WriteByte(0x49);
                var n = Varint(a.Count);
                ms.Write(n, 0, n.Length);
                foreach (var x in a)
                {
                    var z = Zz(x);
                    ms.Write(z, 0, z.Length);
                }

                return ms.ToArray();
            }

            public static byte[] Strs(IReadOnlyList<string> a)
            {
                using var ms = new MemoryStream();
                ms.WriteByte(0x47);
                var n = Varint(a.Count);
                ms.Write(n, 0, n.Length);
                foreach (var x in a)
                {
                    var s = RawStr(x);
                    ms.Write(s, 0, s.Length);
                }

                return ms.ToArray();
            }

            public static byte[] Floats(IReadOnlyList<float> a)
            {
                using var ms = new MemoryStream();
                ms.WriteByte(0x45);
                var n = Varint(a.Count);
                ms.Write(n, 0, n.Length);
                foreach (var x in a)
                    ms.Write(BitConverter.GetBytes(x), 0, 4);
                return ms.ToArray();
            }

            public static byte[] Custom(byte code, byte[] data) => code < 100
                ? T((byte)(0x80 | code), Varint(data.Length), data)
                : T(0x13, new[] { code }, Varint(data.Length), data);

            public static byte[] Objs(IReadOnlyList<byte[]> items)
            {
                using var ms = new MemoryStream();
                ms.WriteByte(0x17);
                var n = Varint(items.Count);
                ms.Write(n, 0, n.Length);
                foreach (var it in items)
                    ms.Write(it, 0, it.Length);
                return ms.ToArray();
            }

            public static byte[] StrDict(IReadOnlyList<(string k, byte[] v)> entries)
            {
                using var ms = new MemoryStream();
                ms.WriteByte(0x14);
                ms.WriteByte(7);
                ms.WriteByte(0);
                var n = Varint(entries.Count);
                ms.Write(n, 0, n.Length);
                foreach (var(k, v)in entries)
                {
                    var kb = RawStr(k);
                    ms.Write(kb, 0, kb.Length);
                    ms.Write(v, 0, v.Length);
                }

                return ms.ToArray();
            }

            public static byte[] Double(double v) => T(6, BitConverter.GetBytes(v));

            public static byte[] FromJson(JsonElement e)
            {
                switch (e.ValueKind)
                {
                    case JsonValueKind.String:
                        return Str(e.GetString());
                    case JsonValueKind.True:
                        return Bool(true);
                    case JsonValueKind.False:
                        return Bool(false);
                    case JsonValueKind.Number:
                        return e.TryGetInt32(out var i)
                            ? Int(i)
                            : e.TryGetInt64(out var l)
                            ? Long(l)
                            : Double(e.GetDouble());
                    case JsonValueKind.Array:
                    {
                        var items = e.EnumerateArray().ToList();
                        return items.All(x => x.ValueKind == JsonValueKind.String)
                            ? Strs(items.Select(x => x.GetString()).ToList())
                            : Objs(items.Select(FromJson).ToList());
                    }

                    case JsonValueKind.Object:
                        return StrDict(e.EnumerateObject().Select(x => (x.Name, FromJson(x.Value))).ToList());
                    default:
                        return Nil();
                }
            }

            public static byte[] Hash(IReadOnlyList<(byte[] k, byte[] v)> entries)
            {
                using var ms = new MemoryStream();
                ms.WriteByte(0x15);
                var n = Varint(entries.Count);
                ms.Write(n, 0, n.Length);
                foreach (var(k, v)in entries)
                {
                    ms.Write(k, 0, k.Length);
                    ms.Write(v, 0, v.Length);
                }

                return ms.ToArray();
            }
        }

        private static byte[] Head(byte type, byte code) => new byte[] { 0xf3, type, code };

        public static byte[] Params(IReadOnlyList<(byte code, byte[] val)> p)
        {
            using var ms = new MemoryStream();
            ms.WriteByte((byte)p.Count);
            foreach (var(code, val)in p)
            {
                ms.WriteByte(code);
                ms.Write(val, 0, val.Length);
            }

            return ms.ToArray();
        }

        public static byte[] Op(byte code, IReadOnlyList<(byte, byte[])> p) => Cat(Head(TOp, code), Params(p));

        public static byte[] Event(byte code, IReadOnlyList<(byte, byte[])> p) => Cat(Head(TEvent, code), Params(p));

        public static byte[] Internal(
            byte code, IReadOnlyList<(byte, byte[])> p) => Cat(Head(TInternal, code), Params(p));
    }
}
