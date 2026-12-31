// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase;

namespace Nebulaware.Uploader
{
    internal enum ContentKind { Avatar, World }

    internal sealed class Content
    {
        public ContentKind Kind { get; }
        public Component Descriptor { get; }
        public GameObject Object => Descriptor.gameObject;

        public bool Exists => Descriptor != null;

        public Content(VRC_AvatarDescriptor avatar) { Kind = ContentKind.Avatar; Descriptor = avatar; }
        public Content(VRC_SceneDescriptor world) { Kind = ContentKind.World; Descriptor = world; }

        public static Content InScene(ContentKind kind)
        {
            if (kind == ContentKind.World)
            {
                VRC_SceneDescriptor world = First<VRC_SceneDescriptor>();
                return world != null ? new Content(world) : null;
            }
            VRC_AvatarDescriptor avatar = First<VRC_AvatarDescriptor>();
            return avatar != null ? new Content(avatar) : null;
        }

        public static ContentKind Guess()
        {
            if (InScene(ContentKind.World) != null) return ContentKind.World;
            if (InScene(ContentKind.Avatar) != null) return ContentKind.Avatar;
            return CanMakeWorlds ? ContentKind.World : ContentKind.Avatar;
        }

        public static bool CanMakeWorlds => WorldDescriptor() != null;

        public static Content MakeWorld()
        {
            Type type = WorldDescriptor();
            if (type == null) throw new BuildException("This project has the SDK for avatars. Worlds need the Worlds SDK, in a project of their own.");
            var made = new GameObject("VRCWorld");
            Undo.RegisterCreatedObjectUndo(made, "Make this scene a world");
            var descriptor = (VRC_SceneDescriptor)made.AddComponent(type);
            descriptor.spawns = new[] { made.transform };
            if (made.GetComponent<PipelineManager>() == null) made.AddComponent<PipelineManager>();
            EditorSceneManager.MarkSceneDirty(made.scene);
            Selection.activeGameObject = made;
            return new Content(descriptor);
        }

        private static Type WorldDescriptor() =>
            TypeCache.GetTypesDerivedFrom<VRC_SceneDescriptor>()
                .Where(t => !t.IsAbstract)
                .OrderByDescending(t => t.FullName.Contains("SDK3"))
                .FirstOrDefault();

        public string SuggestedName => Kind == ContentKind.Avatar ? Object.name : Object.scene.name;

        public string Id
        {
            get
            {
                var pipeline = Object.GetComponent<PipelineManager>();
                return pipeline == null || string.IsNullOrEmpty(pipeline.blueprintId) ? null : pipeline.blueprintId;
            }
        }

        public void Remember(string id)
        {
            var pipeline = Object.GetComponent<PipelineManager>();
            if (pipeline == null) pipeline = Undo.AddComponent<PipelineManager>(Object);
            if (pipeline.blueprintId == id) return;
            Undo.RecordObject(pipeline, "Set Nebulaware ID");
            pipeline.blueprintId = id;
            EditorUtility.SetDirty(pipeline);
            EditorSceneManager.MarkSceneDirty(Object.scene);
            EditorSceneManager.SaveScene(Object.scene);
        }

        private static T First<T>() where T : Component => UnityEngine.Object.FindObjectsOfType<T>().FirstOrDefault();
    }
}
