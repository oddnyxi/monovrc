// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using ExitGames.Client.Photon;
using HarmonyLib;
using MelonLoader;
using UnhollowerBaseLib;
using UnityEngine;
using Engine = NebulaLocal.Core;

namespace MonoVRC
{
    static class Wire
    {
        enum Shape
        {
            Other,
            Bytes,
            Slice
        }

        static readonly Dictionary<IntPtr, Shape> shapes = new Dictionary<IntPtr, Shape>();

        static Shape Of(Il2CppSystem.Object o)
        {
            var c = IL2CPP.il2cpp_object_get_class(o.Pointer);
            Shape s;
            if (shapes.TryGetValue(c, out s))
                return s;
            var n = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(c)) ?? "";
            return shapes[c] = n == "Byte[]" ? Shape.Bytes : n == "ByteArraySlice" ? Shape.Slice : Shape.Other;
        }

        static IntPtr Place(Il2CppSystem.Object o, out int size)
        {
            size = 0;
            if (o == null)
                return IntPtr.Zero;
            switch (Of(o))
            {
                case Shape.Bytes:
                    size = new Il2CppStructArray<byte>(o.Pointer).Length;
                    return o.Pointer + 4 * IntPtr.Size;
                case Shape.Slice:
                {
                    var s = o.Cast<ByteArraySlice>();
                    var b = s.Buffer;
                    if (b == null || s.Offset < 0 || s.Count < 0 || s.Offset + s.Count > b.Length)
                        return IntPtr.Zero;
                    size = s.Count;
                    return b.Pointer + 4 * IntPtr.Size + s.Offset;
                }

                default:
                    return IntPtr.Zero;
            }
        }

        internal static byte[] Bytes(Il2CppSystem.Object o)
        {
            int n;
            var p = Place(o, out n);
            if (p == IntPtr.Zero)
                return null;
            var b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return b;
        }

        internal static bool Hooked;

        internal static void Install(HarmonyLib.Harmony h)
        {
            var m = typeof(GameEvents).BaseType.GetMethods(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly).Single(x =>
            {
                System.Reflection.ParameterInfo[] p;
                try
                {
                    p = x.GetParameters();
                }
                catch (Exception)
                {
                    return false;
                }

                return x.ReturnType == typeof(bool) && p.Length == 4 && p[0].ParameterType == typeof(byte)
                    && p[1].ParameterType == typeof(Il2CppSystem.Object)
                    && p[3].ParameterType == typeof(SendOptions);
            });
            h.Patch(m, new HarmonyMethod(typeof(Wire).GetMethod(nameof(Outgoing), AccessTools.all)));
            Hooked = true;
        }

        static int voiceSeen;
        internal static bool MoveKnown;

        internal static bool VoiceKnown
        {
            get { return Settings.VoiceLayout.Value == 1; }
        }

        static bool Outgoing(byte __0, Il2CppSystem.Object __1, ref bool __result)
        {
            try
            {
                var me = People.Me;
                byte[] b = null;
                bool mine = (__0 == 6 && WritingRpc) || __0 == 1 || __0 == 7 || __0 == 9 || Tapes.Wants(true);
                if (me != null && (mine || Watching))
                    b = Bytes(__1);
                Count(true, me == null ? 0 : me.Id, __0, b == null ? 0 : b.Length);
                if (__0 == 7 && CameraCheck.Enabled) CameraCheck.Compare(me,b);
                if (__0 == 6 && WritingRpc && b != null)
                    RecordRpc(b);
                if (Watching)
                    Show(true, 0, __0, b, __1);
                if (b == null)
                    return true;
                if (__0 == 1)
                {
                    if (voiceSeen < 5)
                    {
                        int n;
                        var wrong = Engine.VoicePacket.Wrong(b, me.Id, Rpc.ServerTime, out n);
                        if (++voiceSeen == 5 || wrong != null)
                        {
                            voiceSeen = 5;
                            int now = wrong == null ? 1 : 2;
                            if (Settings.VoiceLayout.Value != now)
                                Settings.Set(Settings.VoiceLayout, now);
                            if (wrong != null)
                                MelonLogger.Warning(
                                    "Your own voice isn't packed the way MONO knows (" + wrong
                                    + "), so other people's voices are only checked for size and loudness.");
                        }
                    }

                    if (Voice.On)
                        return !(__result = true);
                }

                int part;
                bool move = (__0 == 7 || __0 == 9) && Engine.PoseReader.ViewId(b, me.Id, out part) && part == 1;
                if (move && !MoveKnown)
                    MoveKnown = Engine.PoseReader.Find(b) == 21;
                Tapes.Heard(me.Id, __0, b);
                if (!move || !Puppet.On && !Tapes.Mine)
                    return true;
                if (!Puppet.Change(b))
                    return !(__result = true);
                int size;
                var to = Place(__1, out size);
                if (to != IntPtr.Zero && size == b.Length)
                    Marshal.Copy(b, 0, to, size);
                return true;
            }
            catch (Exception e)
            {
                Once(e);
                return true;
            }
        }

        static bool told;

        static void Once(Exception e)
        {
            if (told)
                return;
            told = true;
            MelonLogger.Warning("Photon hook: " + e);
        }

        internal sealed class Tally
        {
            internal long Events, Bytes;
            internal int Now, Rate;
        }

        internal static readonly Dictionary<int, Tally> Codes = new Dictionary<int, Tally>();
        internal static readonly Dictionary<int, Tally> Who = new Dictionary<int, Tally>();
        internal static readonly Tally In = new Tally(), Out = new Tally();
        static float second;

        static void Up(Tally t, int size)
        {
            t.Events++;
            t.Bytes += size;
            t.Now++;
        }

        static Tally At(Dictionary<int, Tally> d, int k)
        {
            Tally t;
            if (!d.TryGetValue(k, out t))
                d[k] = t = new Tally();
            return t;
        }

        static void Count(bool leaving, int who, byte code, int size)
        {
            Up(leaving ? Out : In, size);
            Up(At(Codes, (leaving ? 1000 : 0) + code), size);
            Up(At(Who, who), size);
        }

        internal static void Came(EventData e, int from, byte[] b)
        {
            Count(false, from, e.Code, b == null ? 0 : b.Length);
            if (Watching)
                Show(false, from, e.Code, b, e.CustomData);
        }

        internal static void Reset()
        {
            Codes.Clear();
            Who.Clear();
            In.Events = In.Bytes = Out.Events = Out.Bytes = 0;
        }

        internal static void NewWorld()
        {
            Who.Clear();
        }

        internal static bool Watching
        {
            get { return Live || file != null; }
        }

        internal static bool Live, Detail;
        internal static readonly HashSet<byte> Hidden = new HashSet<byte> { 1, 7 };
        internal static bool ShowIn = true, ShowOut = true;
        static readonly List<string> rows = new List<string>();
        static StreamWriter file;
        static float flush;
        static int written;
        const int MostRows = 200, MostWritten = 200000;

        internal static bool Writing
        {
            get { return file != null; }
        }

        static void Show(bool leaving, int from, byte code, byte[] b, Il2CppSystem.Object o)
        {
            bool full = file != null && leaving && ShowOut &&
                (code == 6 || code == 7 || code == 8 || code == 9);
            bool visible = (leaving ? ShowOut : ShowIn) && !Hidden.Contains(code);
            if (!full && !visible)
                return;
            var p = leaving ? People.Me : People.All.Find(x => x.Id == from);
            var s = new StringBuilder(DateTime.Now.ToString("HH:mm:ss.fff"))
                .Append(leaving ? "  out  " : "  in   ")
                .Append(leaving ? "You" : from <= 0 ? "Server" : p == null ? "Player " + from : p.Name)
                .Append("  ").Append(Name(code)).Append(" (").Append(code).Append(")  ");
            if (b != null)
            {
                s.Append(b.Length).Append(" B");
                if (code == 6)
                {
                    var c = Engine.Rpc.Read(b);
                    if (c != null)
                        s.Append("  ").Append(Text.OneLine(c.Name, 40));
                }
            }
            else
                s.Append(o == null ? "nothing" : Text.OneLine(o.GetIl2CppType().Name, 30));
            string summary = s.ToString();
            string line = summary;
            if (visible && Detail && b != null && b.Length > 0 && (Live || !full))
                line += "  " + BitConverter.ToString(b, 0, Math.Min(b.Length, 24)).Replace("-", "");
            if (Live && visible)
            {
                rows.Add(line);
                if (rows.Count > MostRows)
                    rows.RemoveAt(0);
            }

            if (file == null)
                return;
            if (full && b != null)
                file.WriteLine(summary + "  " + BitConverter.ToString(b).Replace("-", ""));
            else
                file.WriteLine(line);
            if (++written < MostWritten)
                return;
            Write(false);
            Toast.Say("The event log is full, so it stopped");
        }

        internal static string Last(int n)
        {
            return string.Join("\n", rows.Skip(Math.Max(0, rows.Count - n)).ToArray());
        }

        internal static void Clear()
        {
            rows.Clear();
        }

        internal static string Folder
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "MonoVRC", "Photon logs"); }
        }

        static StreamWriter rpcLog;
        static int rpcCount;

        internal static bool WritingRpc
        {
            get { return rpcLog != null; }
        }

        internal static string RpcFolder
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "MonoVRC", "RPC logs"); }
        }

        internal static void WriteRpc(bool on)
        {
            if (on == WritingRpc)
                return;
            try
            {
                if (!on)
                {
                    var previous = rpcLog;
                    rpcLog = null;
                    previous.Dispose();
                    Toast.Say("RPC log saved in UserData\\MonoVRC\\RPC logs");
                    return;
                }

                Directory.CreateDirectory(RpcFolder);
                string name = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fff") + ".txt";
                rpcLog = new StreamWriter(Path.Combine(RpcFolder, name));
                rpcCount = 0;
                Toast.Say("Recording outgoing RPCs");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("RPC log: " + ex.Message);
                Toast.Say("RPC log error. See the MelonLoader log");
            }
        }

        static string RpcLabel(byte[] data)
        {
            const string unknown = "(not the known RPC layout)";
            if (data.Length < 11 || data[0] != (byte)'j')
                return unknown;
            int length = data[9] | (data[10] << 8);
            int at = 11 + length + 7 + 4;
            if (at + 2 > data.Length)
                return unknown;
            int count = data[at] | (data[at + 1] << 8);
            at += 2;
            if (count == 0 || at + count > data.Length)
                return unknown;
            string path = Encoding.UTF8.GetString(data, 11, length);
            string method = Encoding.UTF8.GetString(data, at, count);
            int tail = at + count;
            string args = "";
            if (data.Length - tail == 13 && data[tail + 5] == 5 && data[tail + 6] == 0 &&
                data[tail + 7] == 2 && data[tail + 8] == 10 && data[tail + 9] == 1 &&
                data[tail + 10] == 0 && data[tail + 11] == 8 && data[tail + 12] <= 1)
                args = data[tail + 12] == 0 ? "(false)" : "(true)";
            return Text.OneLine(path, 200) + "  " + Text.OneLine(method, 100) + args;
        }

        static void RecordRpc(byte[] data)
        {
            try
            {
                rpcLog.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + RpcLabel(data)
                    + "  " + data.Length + " B  " + BitConverter.ToString(data).Replace("-", ""));
                rpcLog.Flush();
                if (++rpcCount >= MostWritten)
                    WriteRpc(false);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("RPC recording stopped: " + ex.Message);
                WriteRpc(false);
            }
        }

        internal static void Write(bool on)
        {
            if (file != null)
            {
                file.Dispose();
                file = null;
                Toast.Say("Event log saved in UserData\\MonoVRC\\Photon logs");
            }

            if (!on)
                return;
            Directory.CreateDirectory(Folder);
            written = 0;
            file = new StreamWriter(Path.Combine(Folder, DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fff") + ".txt"));
            Toast.Say("Logging full outgoing events 6-9 when Going out is enabled");
        }

        internal static void Tick()
        {
            float t = Time.unscaledTime;
            if (t < second)
                return;
            second = t + 1;
            foreach (var x in Codes.Values.Concat(Who.Values).Concat(new[] { In, Out }))
            {
                x.Rate = x.Now;
                x.Now = 0;
            }

            if (file != null && t > flush)
            {
                flush = t + 3;
                file.Flush();
            }
        }

        internal static string Name(byte code)
        {
            switch (code)
            {
                case 1: return "Voice";
                case 6: return "Game call";
                case 7: return "Movement";
                case 9: return "Synced data";
                case 60: return "PhysBones";
                case 177: return "MONO";
                default: return NebulaLocal.Photon.Ev.NameOf(code);
            }
        }

        internal static string Size(long bytes)
        {
            return bytes < 10240 ? bytes + " B"
                : bytes < 10485760 ? (bytes / 1024) + " KB" : (bytes / 1048576f).ToString("0.0") + " MB";
        }
    }
}
