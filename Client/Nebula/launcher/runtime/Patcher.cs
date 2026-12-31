// SPDX-License-Identifier: Apache-2.0
// Lets Harmony patch the game's own (IL2CPP) methods. Taken from MelonLoader 0.5.4, Copyright LavaGang,
// licensed under the Apache License 2.0; changed for Nebula: checks and lookups moved, warnings removed.
using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using HarmonyLib.Tools;
using Mono.Cecil;
using MonoMod.Utils;
using MonoMod.Cil;
using UnhollowerBaseLib;
using UnhollowerBaseLib.Runtime;
using UnhollowerRuntimeLib;

namespace Nebula
{
    internal class Patcher : MethodPatcher
    {
        private static AccessTools.FieldRef<ILGenerator, int> codeLenGetter = null;
        private static AccessTools.FieldRef<ILGenerator, LocalBuilder[]> localsGetter = null;
        private static AccessTools.FieldRef<ILGenerator, int> localCountGetter = null;
        private IntPtr originalMethodInfoPointer;
        private IntPtr copiedMethodInfoPointer;
        private IntPtr methodDetourPointer;
        private delegate void PatchTools_RememberObject_Delegate(object key, object value);
        private static PatchTools_RememberObject_Delegate PatchTools_RememberObject = null;

        static Patcher()
        {
            try
            {
                codeLenGetter = AccessTools.FieldRefAccess<ILGenerator, int>("code_len");
            }
            catch
            {
                codeLenGetter = AccessTools.FieldRefAccess<ILGenerator, int>("m_length");
            }

            try
            {
                localsGetter = AccessTools.FieldRefAccess<ILGenerator, LocalBuilder[]>("locals");
            }
            catch
            {
            }

            try
            {
                localCountGetter = AccessTools.FieldRefAccess<ILGenerator, int>("m_localCount");
            }
            catch
            {
            }

            PatchTools_RememberObject = AccessTools.Method(
                "HarmonyLib.PatchTools:RememberObject").CreateDelegate<PatchTools_RememberObject_Delegate>();
        }

        internal static void Resolve(object sender, PatchManager.PatcherResolverEventArgs args)
        {
            if (Proxies.Is(args.Original.DeclaringType) && !Proxies.IsOurs(args.Original.DeclaringType))
                args.MethodPatcher = new Patcher(args.Original);
        }

        private Patcher(MethodBase original) : base(original)
        {
            originalMethodInfoPointer = Proxies.Pointer(Original);
            copiedMethodInfoPointer = UnityVersionHandler.CopyMethodInfoStruct(originalMethodInfoPointer);
        }

        public override MethodBase DetourTo(MethodBase replacement)
        {
            DynamicMethodDefinition newreplacementdmd = CopyOriginal();
            HarmonyManipulator.Manipulate(
                Original, Original.GetPatchInfo(), new ILContext(newreplacementdmd.Definition));
            MethodInfo newreplacement = newreplacementdmd.Generate();
            MethodInfo il2CppShim = CreateIl2CppShim(newreplacement).Generate();
            Type il2CppShimDelegateType = DelegateTypeFactory.instance.CreateDelegateType(
                il2CppShim, CallingConvention.Cdecl);
            Delegate il2CppShimDelegate = il2CppShim.CreateDelegate(il2CppShimDelegateType);
            IntPtr il2CppShimDelegatePtr = Marshal.GetFunctionPointerForDelegate(il2CppShimDelegate);
            if (methodDetourPointer != IntPtr.Zero)
                Native.Detach(copiedMethodInfoPointer, methodDetourPointer);
            Native.Attach(copiedMethodInfoPointer, il2CppShimDelegatePtr);
            methodDetourPointer = il2CppShimDelegatePtr;
            PatchTools_RememberObject(Original, new object[] { newreplacement, il2CppShim, il2CppShimDelegate });
            return newreplacement;
        }

        public override DynamicMethodDefinition CopyOriginal()
        {
            DynamicMethodDefinition method = new DynamicMethodDefinition(Original);
            method.Definition.Name += "_wrapper";
            ILContext ilcontext = new ILContext(method.Definition);
            ILCursor ilcursor = new ILCursor(ilcontext);
            FieldReference tempfieldreference = null;
            if (
                ilcursor.TryGotoNext(
                    x => x.MatchLdsfld(out tempfieldreference),
                    x => x.MatchCall(typeof(IL2CPP), "il2cpp_object_get_virtual_method")))
            {
                ilcursor.Index -= 2;
                ilcursor.RemoveRange(4);
            }
            else if (
                ilcursor.TryGotoNext(
                    x => x.MatchLdsfld(UnhollowerUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(Original))))
                ilcursor.Remove();
            else
            {
                MelonLoader.MelonLogger.Error(
                    "Harmony Patcher could not rewrite Il2Cpp Unhollowed Method. Expect a stack overflow.");
                return method;
            }

            ilcursor.Emit(Mono.Cecil.Cil.OpCodes.Ldc_I8, copiedMethodInfoPointer.ToInt64());
            ilcursor.Emit(Mono.Cecil.Cil.OpCodes.Conv_I);
            return method;
        }

        private DynamicMethodDefinition CreateIl2CppShim(MethodInfo patch)
        {
            string patchName = patch.Name + "_il2cpp";
            ParameterInfo[] patchParams = patch.GetParameters();
            Type[] patchParamTypes = patchParams.Types().ToArray();
            Type[] il2cppParamTypes = patchParamTypes.Select(Il2CppTypeForPatchType).ToArray();
            Type patchReturnType = AccessTools.GetReturnedType(patch);
            Type il2cppReturnType = Il2CppTypeForPatchType(patchReturnType);
            var method = new DynamicMethodDefinition(patchName, il2cppReturnType, il2cppParamTypes);
            var il = method.GetILGenerator();
            LocalBuilder returnLocal = null;
            if (patchReturnType != typeof(void))
            {
                returnLocal = il.DeclareLocal(patchReturnType);
                LogLocalVariable(il, returnLocal);
            }

            Type exceptionType = typeof(Exception);
            LocalBuilder exceptionLocal = il.DeclareLocal(exceptionType);
            LogLocalVariable(il, exceptionLocal);
            il.BeginExceptionBlock();
            LocalBuilder[] byRefValues = new LocalBuilder[patchParams.Length];
            for (int i = 0; i < patchParamTypes.Length; ++i)
            {
                il.Emit(OpCodes.Ldarg, i);
                ConvertArgument(il, patchParamTypes[i], ref byRefValues[i]);
                if (byRefValues[i] != null)
                    LogLocalVariable(il, byRefValues[i]);
            }

            il.Emit(OpCodes.Call, patch);
            if (returnLocal != null)
                il.Emit(OpCodes.Stloc, returnLocal);
            il.BeginCatchBlock(exceptionType);
            il.Emit(OpCodes.Stloc, exceptionLocal);
            il.Emit(OpCodes.Ldstr, $"Exception in Harmony patch of method {Original.FullDescription()}:\n");
            il.Emit(OpCodes.Ldloc, exceptionLocal);
            il.Emit(OpCodes.Call, AccessTools.DeclaredMethod(typeof(Exception), "ToString", new Type[0]));
            il.Emit(
                OpCodes.Call,
                AccessTools.DeclaredMethod(typeof(string), "Concat", new Type[] { typeof(string), typeof(string) }));
            il.Emit(
                OpCodes.Call,
                AccessTools.DeclaredMethod(typeof(MelonLoader.MelonLogger), "Error", new Type[] { typeof(string) }));
            il.EndExceptionBlock();
            for (var i = 0; i < patchParamTypes.Length; ++i)
            {
                if (byRefValues[i] == null)
                    continue;
                il.Emit(OpCodes.Ldarg_S, i);
                il.Emit(OpCodes.Ldloc, byRefValues[i]);
                ConvertTypeToIl2Cpp(il, patchParamTypes[i].GetElementType());
                il.Emit(OpCodes.Stind_I);
            }

            if (returnLocal != null)
            {
                il.Emit(OpCodes.Ldloc, returnLocal);
                ConvertTypeToIl2Cpp(il, patchReturnType);
            }

            il.Emit(OpCodes.Ret);
            return method;
        }

        private static Type Il2CppTypeForPatchType(Type type)
        {
            if (type.IsByRef)
            {
                Type element = type.GetElementType();
                if (element == typeof(string) || Proxies.Is(element))
                    return typeof(IntPtr*);
            }
            else if (type == typeof(string) || Proxies.Is(type))
                return typeof(IntPtr);
            return type;
        }

        private static void ConvertArgument(ILGenerator il, Type paramType, ref LocalBuilder byRefLocal)
        {
            if (paramType.IsValueType)
                return;
            Type currentType = paramType;
            bool byRef = paramType.IsByRef;
            if (byRef)
                currentType = paramType.GetElementType();
            if (currentType == typeof(string))
            {
                if (byRef)
                {
                    byRefLocal = il.DeclareLocal(currentType);
                    il.Emit(OpCodes.Ldind_I);
                }

                il.Emit(
                    OpCodes.Call,
                    AccessTools.DeclaredMethod(typeof(IL2CPP), "Il2CppStringToManaged", new Type[] { typeof(IntPtr) }));
                if (byRef)
                {
                    il.Emit(OpCodes.Stloc, byRefLocal);
                    il.Emit(OpCodes.Ldloca, byRefLocal);
                }
            }
            else if (Proxies.Is(currentType))
            {
                Label ptrNonZero = il.DefineLabel();
                Label done = il.DefineLabel();
                if (byRef)
                {
                    byRefLocal = il.DeclareLocal(currentType);
                    il.Emit(OpCodes.Ldind_I);
                }

                il.Emit(OpCodes.Dup);
                il.Emit(OpCodes.Brtrue_S, ptrNonZero);
                il.Emit(OpCodes.Pop);
                if (!byRef)
                    il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Br_S, done);
                il.MarkLabel(ptrNonZero);
                il.Emit(OpCodes.Newobj, Il2CppConstuctor(currentType));
                if (byRef)
                    il.Emit(OpCodes.Stloc, byRefLocal);
                il.MarkLabel(done);
                if (byRef)
                    il.Emit(OpCodes.Ldloca, byRefLocal);
            }
        }

        private static void ConvertTypeToIl2Cpp(ILGenerator il, Type returnType)
        {
            if (returnType == typeof(string))
                il.Emit(
                    OpCodes.Call,
                    AccessTools.DeclaredMethod(typeof(IL2CPP), "ManagedStringToIl2Cpp", new Type[] { typeof(string) }));
            else if (!returnType.IsValueType && Proxies.Is(returnType))
                il.Emit(
                    OpCodes.Call,
                    AccessTools.DeclaredMethod(
                        typeof(IL2CPP), "Il2CppObjectBaseToPtr", new Type[] { typeof(Il2CppObjectBase) }));
        }

        private static string CodePos(ILGenerator il)
        {
            int offset = 0;
            if (codeLenGetter != null)
                offset = codeLenGetter(il);
            return string.Format("L_{0:x4}: ", offset);
        }

        private static void LogLocalVariable(ILGenerator il, LocalBuilder variable)
        {
            if (!HarmonyFileLog.Enabled)
                return;
            var localCount = -1;
            var localsArray = localsGetter != null ? localsGetter(il) : null;
            if (localsArray != null && localsArray.Length > 0)
                localCount = localsArray.Length;
            else if (localCountGetter != null)
                localCount = localCountGetter(il);
            else
                localCount = 0;
            var str = string.Format(
                "{0}Local var {1}: {2}{3}", CodePos(il), localCount - 1, variable.LocalType.FullName,
                variable.IsPinned ? "(pinned)" : "");
            FileLog.LogBuffered(str);
        }

        private static ConstructorInfo Il2CppConstuctor(Type type) =>
            AccessTools.DeclaredConstructor(type, new Type[] { typeof(IntPtr) });

        public override DynamicMethodDefinition PrepareOriginal() => null;
    }

    static class Proxies
    {
        internal static bool Is(Type t)
        {
            return t != null && t.IsSubclassOf(typeof(Il2CppObjectBase));
        }

        internal static IntPtr Pointer(MethodBase m)
        {
            var f = UnhollowerUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
            return f == null ? IntPtr.Zero : (IntPtr)f.GetValue(null);
        }

        internal static bool IsOurs(Type t)
        {
            var p = (IntPtr)typeof(Il2CppClassPointerStore<>)
                .MakeGenericType(t)
                .GetField("NativeClassPtr")
                .GetValue(null);
            return p != IntPtr.Zero && RuntimeSpecificsStore.IsInjected(p);
        }
    }
}
