// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;

namespace Nebulaware.Uploader
{
    internal static class Photographer
    {
        private const int Width = 1200;
        private const int Height = 900;

        public static string Take(Content content)
        {
            var holder = new GameObject("Nebulaware camera") { hideFlags = HideFlags.HideAndDontSave };
            var target = new RenderTexture(Width, Height, 24) { antiAliasing = 4 };
            var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            RenderTexture before = RenderTexture.active;
            try
            {
                Camera camera = holder.AddComponent<Camera>();
                if (content.Kind == ContentKind.Avatar) FaceAvatar(camera, (VRC_AvatarDescriptor)content.Descriptor);
                else UseSceneView(camera);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                picture.Apply();
                string path = Path.Combine(Application.temporaryCachePath, "nebulaware-picture.png");
                File.WriteAllBytes(path, picture.EncodeToPNG());
                return path;
            }
            finally
            {
                RenderTexture.active = before;
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(picture);
            }
        }

        private static void FaceAvatar(Camera camera, VRC_AvatarDescriptor avatar)
        {
            Transform body = avatar.transform;
            Vector3 eyes = body.position + body.rotation * avatar.ViewPosition;
            float height = avatar.ViewPosition.y;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.13f, 0.13f, 0.13f);
            camera.fieldOfView = 40;
            camera.nearClipPlane = 0.01f;
            camera.transform.position = eyes + body.forward * Mathf.Max(0.5f, height * 0.75f);
            camera.transform.LookAt(eyes - body.up * (height * 0.06f), body.up);
        }

        private static void UseSceneView(Camera camera)
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) throw new BuildException("Open the Scene window. The picture is what it shows.");
            camera.CopyFrom(view.camera);
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.aspect = (float)Width / Height;
        }
    }
}
