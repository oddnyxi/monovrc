// SPDX-License-Identifier: GPL-3.0-only
// MelonLoader's, so the same code builds against both. Apart from its copy of TinyJSON (MIT, Patrick Hogan), no
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MelonLoader
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public class MelonInfoAttribute : Attribute
    {
        public Type SystemType { get; }
        public string Name { get; }
        public string Version { get; }
        public string Author { get; }
        public string DownloadLink { get; }

        public MelonInfoAttribute(Type type, string name, string version, string author, string downloadLink = null)
        {
            SystemType = type;
            Name = name;
            Version = version;
            Author = author;
            DownloadLink = downloadLink;
        }
    }

    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public class MelonGameAttribute : Attribute
    {
        public string Developer { get; }
        public string Name { get; }

        public MelonGameAttribute(string developer = null, string name = null)
        {
            Developer = developer;
            Name = name;
        }
    }

    public abstract class MelonBase
    {
        public MelonInfoAttribute Info { get; internal set; }

        public virtual void OnApplicationStart()
        {
        }

        public virtual void OnApplicationLateStart()
        {
        }

        public virtual void OnUpdate()
        {
        }

        public virtual void OnLateUpdate()
        {
        }

        public virtual void OnGUI()
        {
        }

        public virtual void OnApplicationQuit()
        {
        }
    }

    public abstract class MelonMod : MelonBase
    {
        public virtual void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
        }
    }

    public static class MelonHandler
    {
        static readonly List<MelonMod> mods = new List<MelonMod>();

        public static List<MelonMod> Mods
        {
            get
            {
                return mods;
            }
        }
    }

    public static class MelonLogger
    {
        public static void Msg(string s)
        {
            Nebula.Native.Log(s);
        }

        public static void Msg(object s)
        {
            Msg(s + "");
        }

        public static void Warning(string s)
        {
            Nebula.Native.Log("WARNING " + s);
        }

        public static void Error(string s)
        {
            Nebula.Native.Log("ERROR " + s);
        }
    }

    public static class MelonUtils
    {
        static string folder;

        public static string UserDataDirectory
        {
            get
            {
                if (folder == null)
                {
                    folder = Path.Combine(Nebula.Native.Folder(), "UserData");
                    Directory.CreateDirectory(folder);
                }

                return folder;
            }
        }
    }

    public abstract class MelonPreferences_Entry
    {
        public string Identifier { get; internal set; }

        internal abstract string Write();

        internal abstract void Read(string s);
    }

    public class MelonPreferences_Entry<T> : MelonPreferences_Entry
    {
        public T Value { get; set; }

        internal override string Write()
        {
            return Text.Of(Value);
        }

        internal override void Read(string s)
        {
            object v;
            if (Text.To(s, typeof(T), out v))
                Value = (T)v;
        }
    }

    public class MelonPreferences_Category
    {
        public string Identifier { get; internal set; }

        internal readonly List<MelonPreferences_Entry> Entries = new List<MelonPreferences_Entry>();

        public MelonPreferences_Entry<T> CreateEntry<T>(
            string identifier, T value, string name = null, string description = null)
        {
            var had = Entries.FirstOrDefault(x => x.Identifier == identifier) as MelonPreferences_Entry<T>;
            if (had != null)
                return had;
            var e = new MelonPreferences_Entry<T> { Identifier = identifier, Value = value };
            string s;
            if (MelonPreferences.Said.TryGetValue(Identifier + "\n" + identifier, out s))
                e.Read(s);
            Entries.Add(e);
            return e;
        }
    }

    public static class MelonPreferences
    {
        static Dictionary<string, string> said;
        static readonly List<MelonPreferences_Category> all = new List<MelonPreferences_Category>();

        static string Place
        {
            get
            {
                return Path.Combine(MelonUtils.UserDataDirectory, "Nebula.cfg");
            }
        }

        internal static Dictionary<string, string> Said
        {
            get
            {
                if (said == null)
                {
                    said = new Dictionary<string, string>();
                    var f = Place;
                    if (!File.Exists(f))
                        f = Path.Combine(MelonUtils.UserDataDirectory, "MelonPreferences.cfg");
                    try
                    {
                        if (File.Exists(f))
                            Text.Parse(File.ReadAllLines(f), said);
                    }
                    catch (Exception e)
                    {
                        MelonLogger.Warning("Settings can't be read: " + e.Message);
                    }
                }

                return said;
            }
        }

        public static MelonPreferences_Category CreateCategory(string identifier)
        {
            return CreateCategory(identifier, null);
        }

        public static MelonPreferences_Category CreateCategory(string identifier, string name)
        {
            var c = all.FirstOrDefault(x => x.Identifier == identifier);
            if (c == null)
                all.Add(c = new MelonPreferences_Category { Identifier = identifier });
            return c;
        }

        public static void Save()
        {
            var b = new StringBuilder();
            foreach (var c in all)
            {
                b.Append('[').Append(c.Identifier).AppendLine("]");
                foreach (var e in c.Entries)
                    b.Append(e.Identifier).Append(" = ").AppendLine(e.Write());
                b.AppendLine();
            }

            var t = Place + ".new";
            File.WriteAllText(t, b.ToString());
            if (File.Exists(Place))
                File.Delete(Place);
            File.Move(t, Place);
        }
    }

    static class Text
    {
        internal static void Parse(IEnumerable<string> lines, Dictionary<string, string> to)
        {
            string at = "";
            foreach (var raw in lines)
            {
                var l = raw.Trim();
                if (l == "" || l[0] == '#')
                    continue;
                if (l[0] == '[' && l[l.Length - 1] == ']')
                {
                    at = l.Substring(1, l.Length - 2).Trim('"', '\'', ' ');
                    continue;
                }

                int i = l.IndexOf('=');
                if (i > 0)
                    to[at + "\n" + l.Substring(0, i).Trim().Trim('"', '\'')] = l.Substring(i + 1).Trim();
            }
        }

        internal static string Of(object v)
        {
            if (v is bool)
                return (bool)v ? "true" : "false";
            if (v is float)
            {
                var f = ((float)v).ToString("R", CultureInfo.InvariantCulture);
                return f.IndexOfAny(new[] { '.', 'E', 'N', 'I' }) < 0 ? f + ".0" : f;
            }

            var s = v as string;
            if (s == null)
                return v == null ? "\"\"" : Convert.ToString(v, CultureInfo.InvariantCulture);
            var b = new StringBuilder("\"");
            foreach (var c in s)
                if (c == '"' || c == '\\')
                    b.Append('\\').Append(c);
                else if (c == '\n')
                    b.Append("\\n");
                else if (c == '\t')
                    b.Append("\\t");
                else if (c == '\r')
                    b.Append("\\r");
                else if (c < ' ')
                    b.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    b.Append(c);
            return b.Append('"').ToString();
        }

        internal static bool To(string s, Type t, out object v)
        {
            v = null;
            if (t == typeof(string))
            {
                v = Words(s);
                return v != null;
            }

            bool y;
            int i;
            float f;
            if (t == typeof(bool))
            {
                if (!bool.TryParse(s, out y))
                    return false;
                v = y;
                return true;
            }

            if (t == typeof(int))
            {
                if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out i))
                    return false;
                v = i;
                return true;
            }

            if (t == typeof(float))
            {
                if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                    return false;
                v = f;
                return true;
            }

            return false;
        }

        static string Words(string s)
        {
            if (s.Length < 2)
                return null;
            char q = s[0];
            if (q == '\'')
            {
                int e = s.IndexOf('\'', 1);
                return e < 0 ? null : s.Substring(1, e - 1);
            }

            if (q != '"')
                return null;
            var b = new StringBuilder();
            for (int i = 1; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"')
                    return b.ToString();
                if (c != '\\' || i + 1 >= s.Length)
                {
                    b.Append(c);
                    continue;
                }

                c = s[++i];
                int u;
                if (c == 'n')
                    b.Append('\n');
                else if (c == 't')
                    b.Append('\t');
                else if (c == 'r')
                    b.Append('\r');
                else if (
                    c == 'u'
                        && i + 4 < s.Length
                        && int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, null, out u))
                {
                    b.Append((char)u);
                    i += 4;
                }
                else
                    b.Append(c);
            }

            return null;
        }
    }
}
