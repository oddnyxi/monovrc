// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MelonLoader.TinyJSON;

namespace NebulaLoader
{
    static class Json
    {
        internal static Variant Read(string s)
        {
            try
            {
                return JSON.Load(s);
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static bool Has(Variant v, string k)
        {
            var o = v as ProxyObject;
            Variant x;
            return o != null && o.TryGetValue(k, out x) && x != null;
        }

        internal static Variant At(Variant v, string k)
        {
            return Has(v, k) ? v[k] : null;
        }

        internal static string Get(Variant v, string k)
        {
            return Has(v, k) && !(v[k] is ProxyObject) && !(v[k] is ProxyArray)
                ? v[k].ToString(CultureInfo.InvariantCulture) ?? ""
                : "";
        }

        internal static int Num(Variant v, string k)
        {
            double d;
            return double.TryParse(Get(v, k), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? (int)d : 0;
        }

        internal static bool Yes(Variant v, string k)
        {
            return string.Equals(Get(v, k), "true", StringComparison.OrdinalIgnoreCase);
        }

        internal static IEnumerable<Variant> Items(Variant v)
        {
            return v is ProxyArray ? (IEnumerable<Variant>)(ProxyArray)v : new Variant[0];
        }

        internal static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            foreach (var c in s ?? "")
                if (c == '"' || c == '\\')
                    b.Append('\\').Append(c);
                else if (c < ' ' || c > '~')
                    b.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    b.Append(c);
            return b.Append('"').ToString();
        }

        internal static string Object(params object[] x)
        {
            var b = new StringBuilder("{");
            for (int i = 0; i + 1 < x.Length; i += 2)
                b.Append(i > 0 ? "," : "").Append(Quote((string)x[i])).Append(':').Append(Value(x[i + 1]));
            return b.Append('}').ToString();
        }

        static string Value(object v)
        {
            return v == null
                ? "null"
                : v is bool
                ? (bool)v
                ? "true"
                : "false"
                : v is int || v is float || v is double || v is long
                ? Convert.ToString(v, CultureInfo.InvariantCulture)
                : v is Raw
                ? ((Raw)v).S
                : Quote(v.ToString());
        }

        internal sealed class Raw
        {
            internal string S;

            internal Raw(string s)
            {
                S = s;
            }
        }
    }
}
