// SPDX-License-Identifier: GPL-3.0-only
using System;
using NebulaLocal.Core;

namespace MonoVRC
{
    public static class BotCams
    {
        public static void Spawn(int? actorId = null, string shape = "manual",
            float radius = 2f, float rpm = 6f, float height = 1.6f,
            string face = "in", float spacing = 0f)
        {
            var target = actorId.HasValue
                ? People.All.Find(p => p.Id == actorId.Value && p.Here)
                : People.Me;
            if (target == null || !target.Here || !People.All.Contains(target))
            {
                Toast.Say("Camera target is not in this room");
                return;
            }
            var plan = new CameraPlan();
            bool manual = string.Equals(shape?.Trim(), "manual", StringComparison.OrdinalIgnoreCase);
            if (Configure(plan, shape, manual ? "fixed" : face, radius, manual ? 0f : rpm,
                          height, spacing: spacing, z: manual ? 2f : 0f))
                Pages.ApplyBotCams(target, plan);
        }

        public static void Set(string shape = null, string face = null,
            float? radius = null, float? rpm = null, float? height = null,
            float? phase = null, float? spacing = null, float? x = null, float? z = null,
            float? yaw = null, float? pitch = null, float? roll = null, float? spin = null)
        {
            var plan = Pages.CopyBotCams();
            if (plan == null) { Toast.Say("Spawn the cameras first"); return; }
            bool wasManual = CameraPlan.Shapes[plan.Shape]=="manual";
            if (wasManual && shape==null && rpm.HasValue && rpm.Value!=0) shape="ring";
            if (wasManual && shape!=null && !string.Equals(shape.Trim(),"manual",StringComparison.OrdinalIgnoreCase))
            {
                x=x??0f; z=z??0f; rpm=rpm??6f; face=face??"in";
            }
            if (Configure(plan, shape, face, radius, rpm, height, phase, spacing,
                          x, z, yaw, pitch, roll, spin))
                Pages.ApplyBotCams(null, plan);
        }

        public static void Move(float x, float height, float z) =>
            Set(shape: "manual", face: "fixed", rpm: 0f, spin: 0f, x: x, height: height, z: z);

        public static void Place(float x, float height, float z, float yaw = 0f,
                                 float pitch = 0f, float roll = 0f) =>
            Set(shape: "manual", face: "fixed", rpm: 0f, spin: 0f, x: x, height: height, z: z,
                yaw: yaw, pitch: pitch, roll: roll);

        public static void Orbit(string shape = "ring", float radius = 2f, float rpm = 6f) =>
            Set(shape: shape, radius: radius, rpm: rpm, x: 0f, z: 0f, face: "in",
                yaw: 0f, pitch: 0f, roll: 0f, spin: 0f);

        public static void Rotate(float yaw, float pitch = 0f, float roll = 0f) =>
            Set(face: "fixed", spin: 0f, yaw: yaw, pitch: pitch, roll: roll);

        public static void Despawn() => Pages.StopBotCams();

        static bool Configure(CameraPlan plan, string shape, string face,
            float? radius, float? rpm, float? height, float? phase = null,
            float? spacing = null, float? x = null, float? z = null, float? yaw = null,
            float? pitch = null, float? roll = null, float? spin = null)
        {
            if (shape != null) plan.Shape = Array.IndexOf(CameraPlan.Shapes, shape.Trim().ToLowerInvariant());
            if (face != null) plan.Face = Array.IndexOf(CameraPlan.Faces, face.Trim().ToLowerInvariant());
            if (plan.Shape < 0 || plan.Face < 0)
            {
                Toast.Say("Unknown camera shape or facing");
                return false;
            }
            float?[] values = { radius, rpm, height, phase, spacing, x, z, yaw, pitch, roll, spin };
            for (int i = 0; i < values.Length; i++)
            {
                if (!values[i].HasValue) continue;
                float value = values[i].Value;
                if (!(value >= CameraPlan.Min[i] && value <= CameraPlan.Max[i]))
                plan.Values[i] = value;
            }
            return true;
        }
    }

    static partial class Pages
    {
        internal static CameraPlan CopyBotCams()
        {
            if (!cameraLive || cameraPerson == null || !cameraPerson.Here ||
                !People.All.Contains(cameraPerson)) return null;
            return new CameraPlan {
                Shape = cameraOptions.Shape, Face = cameraOptions.Face,
                Values = (float[])cameraOptions.Values.Clone()
            };
        }

        internal static void ApplyBotCams(Person target, CameraPlan plan)
        {
            if (target != null) cameraPerson = target;
            cameraOptions.Shape = plan.Shape;
            cameraOptions.Face = plan.Face;
            cameraOptions.Values = plan.Values;
            CameraSend(true);
        }

        internal static void StopBotCams() => CameraSend(false);
    }
}
