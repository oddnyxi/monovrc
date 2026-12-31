// SPDX-License-Identifier: GPL-3.0-only
#if NETFRAMEWORK
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace System.Text.Json
{
    public enum JsonValueKind { Undefined, Object, Array, String, Number, True, False, Null }

    public sealed class JsonException : Exception
    {
        public JsonException(string s) : base(s)
        {
        }
    }

    public sealed class JsonSerializerOptions
    {
        public bool WriteIndented { get; set; }
    }

    public readonly struct JsonElement
    {
        internal sealed class Num
        {
            internal string S;
        }

        internal static readonly object Null = new object ();
        internal readonly object V;

        internal JsonElement(object v)
        {
            V = v;
        }

        public JsonValueKind ValueKind => V == null
            ? JsonValueKind.Undefined
            : V == Null
            ? JsonValueKind.Null
            : V is Dictionary<string, JsonElement>
            ? JsonValueKind.Object
            : V is List<JsonElement>
            ? JsonValueKind.Array
            : V is string
            ? JsonValueKind.String
            : V is Num
            ? JsonValueKind.Number
            : (bool)V
            ? JsonValueKind.True
            : JsonValueKind.False;

        T As<T>(string what)
            where T : class => V as T ?? throw new InvalidOperationException("this JSON value is not " + what);

        public bool TryGetProperty(
            string k, out JsonElement v) => As<Dictionary<string, JsonElement>>("an object").TryGetValue(k, out v);

        public JsonElement GetProperty(string k) => TryGetProperty(k, out var v)
            ? v
            : throw new KeyNotFoundException(k);

        public List<JsonElement> EnumerateArray() => As<List<JsonElement>>("a list");

        public int GetArrayLength() => As<List<JsonElement>>("a list").Count;

        public string GetString() => V == Null ? null : As<string>("text");

        public double GetDouble() =>
            double.Parse(As<Num>("a number").S, NumberStyles.Float, CultureInfo.InvariantCulture);

        public bool TryGetInt32(out int i) =>
            int.TryParse(As<Num>("a number").S, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out i);

        public bool TryGetInt64(out long i) =>
            long.TryParse(As<Num>("a number").S, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out i);

        public JsonElement this[int i] => As<List<JsonElement>>("a list")[i];

        public IEnumerable<JsonProperty> EnumerateObject() =>
            As<Dictionary<string, JsonElement>>("an object").Select(p => new JsonProperty(p.Key, p.Value));

        public int GetInt32() => TryGetInt32(out var i) ? i : throw new FormatException();

        public bool GetBoolean() => V is bool b
            ? b
            : throw new InvalidOperationException("this JSON value is not true or false");

        public JsonElement Clone() => this;

        public string GetRawText() => JsonSerializer.Serialize(this);

        public override string ToString() => V is string s ? s : V == null || V == Null ? "" : GetRawText();
    }

    public readonly struct JsonProperty
    {
        public string Name { get; }
        public JsonElement Value { get; }

        internal JsonProperty(string n, JsonElement v)
        {
            Name = n;
            Value = v;
        }
    }

    public sealed class JsonDocument : IDisposable
    {
        public JsonElement RootElement { get; private set; }

        public static JsonDocument Parse(string s)
        {
            int i = 0;
            var v = Value(s, ref i, 0);
            Gap(s, ref i);
            if (i < s.Length)
                throw Bad(i);
            return new JsonDocument { RootElement = v };
        }

        public void Dispose()
        {
        }

        static JsonException Bad(int i) => new JsonException("broken JSON at " + i);

        static void Gap(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t' || s[i] == '\uFEFF'))
                i++;
        }

        static JsonElement Value(string s, ref int i, int deep)
        {
            if (deep > 64)
                throw new JsonException("too deep");
            Gap(s, ref i);
            if (i >= s.Length)
                throw Bad(i);
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, JsonElement>();
                i++;
                Gap(s, ref i);
                if (Is(s, i, '}'))
                {
                    i++;
                    return new JsonElement(d);
                }

                while (true)
                {
                    Gap(s, ref i);
                    if (!Is(s, i, '"'))
                        throw Bad(i);
                    var k = Word(s, ref i);
                    Gap(s, ref i);
                    if (!Is(s, i, ':'))
                        throw Bad(i);
                    i++;
                    d[k] = Value(s, ref i, deep + 1);
                    Gap(s, ref i);
                    if (Is(s, i, ','))
                    {
                        i++;
                        continue;
                    }

                    if (!Is(s, i, '}'))
                        throw Bad(i);
                    i++;
                    return new JsonElement(d);
                }
            }

            if (c == '[')
            {
                var l = new List<JsonElement>();
                i++;
                Gap(s, ref i);
                if (Is(s, i, ']'))
                {
                    i++;
                    return new JsonElement(l);
                }

                while (true)
                {
                    l.Add(Value(s, ref i, deep + 1));
                    Gap(s, ref i);
                    if (Is(s, i, ','))
                    {
                        i++;
                        continue;
                    }

                    if (!Is(s, i, ']'))
                        throw Bad(i);
                    i++;
                    return new JsonElement(l);
                }
            }

            if (c == '"')
                return new JsonElement(Word(s, ref i));
            foreach (var w in new[] { "true", "false", "null" })
                if (string.CompareOrdinal(s, i, w, 0, w.Length) == 0)
                {
                    i += w.Length;
                    return new JsonElement(w == "null" ? JsonElement.Null : w == "true");
                }

            int from = i;
            while (
                i < s.Length
                    && (
                        s[i] >= '0' && s[i] <= '9'
                            || s[i] == '-'
                            || s[i] == '+'
                            || s[i] == '.'
                            || s[i] == 'e'
                            || s[i] == 'E'))
                i++;
            var n = s.Substring(from, i - from);
            if (!double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                throw Bad(from);
            return new JsonElement(new JsonElement.Num { S = n });
        }

        static bool Is(string s, int i, char c) => i < s.Length && s[i] == c;

        static string Word(string s, ref int i)
        {
            i++;
            int from = i;
            while (i < s.Length && s[i] != '"' && s[i] != '\\')
                i++;
            if (Is(s, i, '"'))
                return s.Substring(from, i++ - from);
            var b = new StringBuilder(s, from, i - from, 64 + i - from);
            while (true)
            {
                if (i >= s.Length)
                    throw Bad(i);
                char c = s[i++];
                if (c == '"')
                    return b.ToString();
                if (c != '\\')
                {
                    b.Append(c);
                    continue;
                }

                if (i >= s.Length)
                    throw Bad(i);
                c = s[i++];
                switch (c)
                {
                    case 'n':
                        b.Append('\n');
                        break;
                    case 'r':
                        b.Append('\r');
                        break;
                    case 't':
                        b.Append('\t');
                        break;
                    case 'b':
                        b.Append('\b');
                        break;
                    case 'f':
                        b.Append('\f');
                        break;
                    case 'u':
                        if (
                            i + 4 > s.Length
                                || !ushort.TryParse(
                                    s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                                    out var u))
                            throw Bad(i);
                        b.Append((char)u);
                        i += 4;
                        break;
                    case '"':
                    case '\\':
                    case '/':
                        b.Append(c);
                        break;
                    default:
                        throw Bad(i);
                }
            }
        }
    }

    public static class JsonSerializer
    {
        public static string Serialize(object o, JsonSerializerOptions how = null)
        {
            var b = new StringBuilder();
            Put(b, o, how != null && how.WriteIndented ? 0 : -1);
            return b.ToString();
        }

        public static JsonElement SerializeToElement(object o) => JsonDocument.Parse(Serialize(o)).RootElement;

        public static T Deserialize<T>(string s) => (T)Make(typeof(T), JsonDocument.Parse(s).RootElement);

        static void Line(StringBuilder b, int at)
        {
            if (at >= 0)
                b.Append('\n').Append(' ', at * 2);
        }

        static void Put(StringBuilder b, object o, int at)
        {
            if (o is JsonElement e)
                o = e.V == JsonElement.Null ? null : e.V;
            int next = at < 0 ? -1 : at + 1;
            bool first = true;
            switch (o)
            {
                case null:
                    b.Append("null");
                    return;
                case string s:
                    Quote(b, s);
                    return;
                case bool y:
                    b.Append(y ? "true" : "false");
                    return;
                case JsonElement.Num n:
                    b.Append(n.S);
                    return;
                case char c:
                    Quote(b, c.ToString());
                    return;
                case double d:
                    b.Append(
                        double.IsNaN(d) || double.IsInfinity(d) ? "0" : d.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case float f:
                    b.Append(
                        float.IsNaN(f) || float.IsInfinity(f) ? "0" : f.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case IFormattable x when o.GetType().IsPrimitive || o is decimal:
                    b.Append(x.ToString(null, CultureInfo.InvariantCulture));
                    return;
                case Enum z:
                    b.Append(Convert.ToInt64(z));
                    return;
            }

            void Pair(string k, object v)
            {
                if (!first)
                    b.Append(',');
                first = false;
                Line(b, next);
                Quote(b, k);
                b.Append(at < 0 ? ":" : ": ");
                Put(b, v, next);
            }

            if (o is Dictionary<string, JsonElement> tree)
            {
                b.Append('{');
                foreach (var p in tree)
                    Pair(p.Key, p.Value);
                if (!first)
                    Line(b, at);
                b.Append('}');
                return;
            }

            if (o is IDictionary map)
            {
                b.Append('{');
                foreach (DictionaryEntry p in map)
                    Pair(Convert.ToString(p.Key, CultureInfo.InvariantCulture), p.Value);
                if (!first)
                    Line(b, at);
                b.Append('}');
                return;
            }

            if (o is IEnumerable list)
            {
                b.Append('[');
                foreach (var v in list)
                {
                    if (!first)
                        b.Append(',');
                    first = false;
                    Line(b, next);
                    Put(b, v, next);
                }

                if (!first)
                    Line(b, at);
                b.Append(']');
                return;
            }

            b.Append('{');
            foreach (var p in Props(o.GetType()))
                Pair(p.Name, p.GetValue(o, null));
            if (!first)
                Line(b, at);
            b.Append('}');
        }

        static readonly Dictionary<Type, PropertyInfo[]> props = new Dictionary<Type, PropertyInfo[]>();

        static PropertyInfo[] Props(Type t)
        {
            lock (props)
            {
                if (!props.TryGetValue(t, out var p))
                    props[t] = p = t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                        .Where(x => x.CanRead && x.GetIndexParameters().Length == 0)
                        .ToArray();
                return p;
            }
        }

        static void Quote(StringBuilder b, string s)
        {
            b.Append('"');
            foreach (var c in s)
                if (c == '"' || c == '\\')
                    b.Append('\\').Append(c);
                else if (c < ' ' || c > '~')
                    b.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    b.Append(c);
            b.Append('"');
        }

        static object Make(Type t, JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Null)
                return t.IsValueType && Nullable.GetUnderlyingType(t) == null
                    ? throw new JsonException("null for " + t.Name)
                    : (object)null;
            t = Nullable.GetUnderlyingType(t) ?? t;
            if (t == typeof(JsonElement))
                return e;
            if (t == typeof(string))
                return e.GetString();
            if (t == typeof(bool))
                return e.GetBoolean();
            if (t.IsPrimitive)
                return Convert.ChangeType(e.GetDouble(), t, CultureInfo.InvariantCulture);
            if (t.IsArray)
            {
                var i = e.EnumerateArray();
                var a = Array.CreateInstance(t.GetElementType(), i.Count);
                for (int k = 0; k < i.Count; k++)
                    a.SetValue(Make(t.GetElementType(), i[k]), k);
                return a;
            }

            var o = Activator.CreateInstance(t, true);
            if (o is IList l)
            {
                var of = t.GetGenericArguments()[0];
                foreach (var x in e.EnumerateArray())
                    l.Add(Make(of, x));
                return o;
            }

            var all = (Dictionary<string, JsonElement>)e.V ?? throw new JsonException("not an object");
            if (o is IDictionary m)
            {
                var of = t.GetGenericArguments()[1];
                foreach (var p in all)
                    m[p.Key] = Make(of, p.Value);
                return o;
            }

            foreach (var p in Props(t))
                if (p.CanWrite && all.TryGetValue(p.Name, out var v))
                    p.SetValue(o, Make(p.PropertyType, v), null);
            return o;
        }
    }
}
#endif
