// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDKBase;

namespace Nebulaware.Uploader
{
    [Serializable]
    internal class UploadDetails
    {
        public string name = "";
        public string description = "";
        public bool isPublic;
        public bool newPicture = true;
        public int capacity = 16;
    }

    internal static class UploadJob
    {
        private const float PictureShare = 0.05f;

        public static ContentRecord Run(ServerClient server, Account me, Limits limits, Content content, UploadDetails details)
        {
            ContentRecord record = FindOrCreate(server, me, content, details.name);
            string build = null, picture = null;
            try
            {
                build = content.Kind == ContentKind.Avatar
                    ? AvatarBuilder.Build(content.Object, record.id)
                    : WorldBuilder.Build((VRC_SceneDescriptor)content.Descriptor);
                CheckSize(build, content.Kind == ContentKind.Avatar ? limits.maxAvatarBytes : limits.maxWorldBytes);

                string imageUrl = null;
                if (details.newPicture || string.IsNullOrEmpty(record.imageUrl))
                {
                    picture = Photographer.Take(content);
                    imageUrl = server.Upload(picture, details.name + " picture", p => Show("Sending the picture", p * PictureShare));
                }
                string assetUrl = server.Upload(build, $"{details.name} {Platform.Label}",
                    p => Show("Sending the build", PictureShare + p * (1 - PictureShare)));

                JsonText change = new JsonText()
                    .Add("name", details.name)
                    .Add("description", details.description)
                    .Add("releaseStatus", details.isPublic ? "public" : "private")
                    .Add("imageUrl", imageUrl)
                    .Add("assetUrl", assetUrl)
                    .Add("platform", Platform.Current)
                    .Add("unityVersion", Application.unityVersion);
                if (content.Kind == ContentKind.World) change.Add("capacity", details.capacity);
                return server.Change(content.Kind, record.id, change);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Delete(build);
                Delete(picture);
            }
        }

        private static ContentRecord FindOrCreate(ServerClient server, Account me, Content content, string name)
        {
            string id = content.Id;
            ContentRecord record = id == null ? null : server.Find(content.Kind, id);
            if (record == null)
            {
                if (string.IsNullOrEmpty(content.Object.scene.path) && !EditorSceneManager.SaveScene(content.Object.scene))
                {
                    throw new BuildException("Save the scene first. It keeps the ID of your upload.");
                }
                record = server.Create(content.Kind, new JsonText().Add("id", id).Add("name", name).Add("releaseStatus", "private"));
                content.Remember(record.id);
            }
            else if (record.authorId != me.id)
            {
                throw new BuildException("This ID belongs to somebody else's upload. Detach it in the Pipeline Manager to upload yours as a new one.");
            }
            return record;
        }

        private static void CheckSize(string path, long most)
        {
            long size = new FileInfo(path).Length;
            if (size > most) throw new BuildException($"The build is {Size.Text(size)}. This server takes up to {Size.Text(most)}.");
        }

        private static bool Show(string what, float done) => !EditorUtility.DisplayCancelableProgressBar("Nebulaware", what, done);

        private static void Delete(string path)
        {
            if (path != null && File.Exists(path)) File.Delete(path);
        }
    }

    internal static class Size
    {
        public static string Text(long bytes) => bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024)} KB" : $"{bytes / (1024 * 1024)} MB";
    }
}
