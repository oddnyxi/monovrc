// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using MelonLoader;

namespace MonoVRC
{
    static class Voices
    {
        const string Game = "GameAssembly";
        const int Static = 0x10;

        [DllImport(Game)]
        static extern void il2cpp_runtime_class_init(IntPtr klass);

        [DllImport(Game)]
        static extern IntPtr il2cpp_class_get_fields(IntPtr klass, ref IntPtr iter);

        [DllImport(Game)]
        static extern int il2cpp_field_get_flags(IntPtr field);

        [DllImport(Game)]
        static extern IntPtr il2cpp_field_get_type(IntPtr field);

        [DllImport(Game)]
        static extern IntPtr il2cpp_type_get_name(IntPtr type);

        [DllImport(Game)]
        static extern void il2cpp_free(IntPtr p);

        [DllImport(Game)]
        static extern void il2cpp_field_static_get_value(IntPtr field, IntPtr value);

        [DllImport(Game)]
        static extern void il2cpp_field_static_set_value(IntPtr field, IntPtr value);

        internal static void LiftLimit()
        {
            foreach (var x in typeof(Speaker).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
            {
                x.GetValue(null);
                break;
            }

            var speaker = UnhollowerBaseLib.Il2CppClassPointerStore<Speaker>.NativeClassPtr;
            if (speaker == IntPtr.Zero)
                throw new TypeLoadException("the game's voice class isn't there");
            il2cpp_runtime_class_init(speaker);
            var found = new List<IntPtr>();
            var iter = IntPtr.Zero;
            IntPtr f;
            while ((f = il2cpp_class_get_fields(speaker, ref iter)) != IntPtr.Zero)
            {
                if ((il2cpp_field_get_flags(f) & Static) == 0)
                    continue;
                var s = il2cpp_type_get_name(il2cpp_field_get_type(f));
                var name = Marshal.PtrToStringAnsi(s) ?? "";
                il2cpp_free(s);
                if (name.StartsWith("System.Nullable") && name.Contains("System.Int32"))
                    found.Add(f);
            }

            if (found.Count != 1)
                throw new MissingFieldException("expected one limit, found " + found.Count);
            int was;
            if (!Read(found[0], out was))
            {
                MelonLogger.Msg("The game has no voice limit here.");
                return;
            }

            if (was < 1 || was > 1000)
                throw new InvalidDataException("unexpected value " + was);
            var none = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.WriteInt64(none, 0, 0);
                Marshal.WriteInt64(none, 8, 0);
                il2cpp_field_static_set_value(found[0], none);
            }
            finally
            {
                Marshal.FreeHGlobal(none);
            }

            int now;
            if (Read(found[0], out now))
                throw new InvalidOperationException("the limit is still " + now);
            MelonLogger.Msg("The game would play " + was + " voices at once; now it plays everyone.");
        }

        static bool Read(IntPtr field, out int value)
        {
            var b = Marshal.AllocHGlobal(16);
            try
            {
                Marshal.WriteInt64(b, 0, 0);
                Marshal.WriteInt64(b, 8, 0);
                il2cpp_field_static_get_value(field, b);
                value = Marshal.ReadInt32(b, 0);
                return Marshal.ReadByte(b, 4) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(b);
            }
        }

        internal static void MoreChannels()
        {
            var t = Type.GetType("UnityEngine.AudioSettings, UnityEngine.AudioModule", true);
            var get = t.GetMethod("GetConfiguration", Type.EmptyTypes);
            var reset = t.GetMethods().FirstOrDefault(
                m => m.Name == "Reset" && m.IsStatic && m.GetParameters().Length == 1);
            if (get == null || reset == null)
                throw new MissingMethodException("AudioSettings.Reset not present");
            var cfg = get.Invoke(null, null);
            int real = Number(cfg, "numRealVoices", null);
            if (real >= 128)
                return;
            Number(cfg, "numRealVoices", 128);
            if (Number(cfg, "numVirtualVoices", null) < 512)
                Number(cfg, "numVirtualVoices", 512);
            if (!(bool)reset.Invoke(null, new[] { cfg }))
                throw new InvalidOperationException("the sound system said no");
            MelonLogger.Msg("Sounds mixed at once: " + real + " before, 128 now.");
        }

        static int Number(object o, string name, int? set)
        {
            var f = o.GetType().GetField(name);
            if (f != null)
            {
                if (set != null)
                    f.SetValue(o, set.Value);
                return (int)f.GetValue(o);
            }

            var p = o.GetType().GetProperty(name);
            if (p == null)
                throw new MissingMemberException(name);
            if (set != null)
                p.SetValue(o, set.Value, null);
            return (int)p.GetValue(o, null);
        }
    }
}
