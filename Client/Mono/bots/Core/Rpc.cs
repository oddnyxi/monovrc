// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public sealed class Rpc
    {
        public string Path = "", Name = "";
        public int For;
        public byte Kind;
        public object[] Args = Array.Empty<object>();
        private static readonly byte[] Fixed = { 0x0e, 0, 0xff, 0, 0, 0, 0 };

        public Rpc()
        {
        }

        public Rpc(string path, string name, int to, byte kind, params object[] args)
        {
            Path = path;
            Name = name;
            For = to;
            Kind = kind;
            Args = args;
        }

        public static string View(int id) => ":" + id.ToString("X") + "/";

        private static void Text(BinaryWriter w, string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            w.Write((ushort)b.Length);
            w.Write(b);
        }

        public byte[] Write(int sender, int time)
        {
            using var body = new MemoryStream();
            using (var a = new BinaryWriter(body, Encoding.UTF8, true))
            {
                a.Write((byte)2);
                a.Write((byte)10);
                a.Write((ushort)Args.Length);
                foreach (var x in Args)
                    switch (x)
                    {
                        case bool value:
                            a.Write((byte)8);
                            a.Write(value);
                            break;
                        case int i:
                            a.Write((byte)5);
                            a.Write(i);
                            break;
                        case float f:
                            a.Write((byte)4);
                            a.Write(f);
                            break;
                        case string s:
                            a.Write((byte)9);
                            Text(a, s);
                            break;
                        case Vec3 v:
                            a.Write((byte)'e');
                            a.Write(v.x);
                            a.Write(v.y);
                            a.Write(v.z);
                            break;
                        case Quat q:
                            a.Write((byte)'g');
                            a.Write(q.x);
                            a.Write(q.y);
                            a.Write(q.z);
                            a.Write(q.w);
                            break;
                        default:
                            throw new ArgumentException("can't send " + x);
                    }
            }

            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write((byte)'j');
            w.Write(time);
            w.Write(sender);
            Text(w, Path);
            w.Write(Fixed);
            w.Write(For);
            Text(w, Name);
            w.Write(0);
            w.Write(Kind);
            w.Write((ushort)(body.Length - 1));
            w.Write(body.ToArray());
            return ms.ToArray();
        }

        public static bool IsEmoji(byte[] b)
        {
            var name = Read(b)?.Name;
            return name != null && (name.Contains("Emoji") || name.Contains("Emote"));
        }

        public static byte[] Retarget(byte[] b, int from, int to, int time)
        {
            const int pathAt = 11;
            int length = b.Length > pathAt ? BitConverter.ToUInt16(b, pathAt - 2) : 0;
            if (length == 0 || b.Length < pathAt + length)
                return null;
            var parts = Encoding.UTF8.GetString(b, pathAt, length).Split('/');
            if (
                !parts[0].StartsWith(":")
                    || !int.TryParse(
                        parts[0].Substring(1), System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture, out int view)
                    || view / PoseReader.Scale != from)
                return null;
            parts[0] = View(to * PoseReader.Scale + view % PoseReader.Scale).TrimEnd('/');
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write((byte)'j');
            w.Write(time);
            w.Write(to);
            Text(w, string.Join("/", parts));
            w.Write(b, pathAt + length, b.Length - pathAt - length);
            return ms.ToArray();
        }

        public static Rpc Read(byte[] b)
        {
            try
            {
                using var r = new BinaryReader(new MemoryStream(b));
                string Str() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
                if (r.ReadByte() != 'j')
                    return null;
                r.ReadInt32();
                r.ReadInt32();
                var c = new Rpc { Path = Str() };
                r.ReadBytes(7);
                c.For = r.ReadInt32();
                c.Name = Str();
                r.ReadInt32();
                c.Kind = r.ReadByte();
                var lengthMinusOne = r.ReadUInt16();
                if (lengthMinusOne == 0 && r.BaseStream.Length - r.BaseStream.Position == 1 && r.ReadByte() == 2)
                    return c;
                r.ReadUInt16();
                int n = r.ReadUInt16();
                if (n > 32)
                    return null;
                c.Args = new object[n];
                for (int i = 0; i < n; i++)
                    c.Args[i] = r.ReadByte() switch
                    {
                        8 => r.ReadBoolean(),
                        5 => r.ReadInt32(),
                        4 => r.ReadSingle(),
                        9 => Str(),
                        (byte)'e' => new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                        (byte)'g' => new Quat(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                        _ => throw new InvalidDataException()};
                return c;
            }
            catch (Exception e)when (e is EndOfStreamException or InvalidDataException or ArgumentException)
            {
                return null;
            }
        }
    }
}
