// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDKBase;
using VRC.SDKBase.Editor;
using VRC.SDKBase.Editor.BuildPipeline;

namespace Nebulaware.Uploader
{
    internal static class WorldBuilder
    {
        private const string PlainName = "Assets/NebulawareWorld.unity";

        public static bool LayersReady => UpdateLayers.AreLayersSetup() && UpdateLayers.IsCollisionLayerMatrixSetup();

        public static void SetUpLayers()
        {
            if (!UpdateLayers.AreLayersSetup()) UpdateLayers.SetupEditorLayers();
            if (!UpdateLayers.IsCollisionLayerMatrixSetup()) UpdateLayers.SetupCollisionLayerMatrix();
        }

        public static string Build(VRC_SceneDescriptor world)
        {
            Scene scene = world.gameObject.scene;
            if (Object.FindObjectsOfType<VRC_SceneDescriptor>().Length > 1)
            {
                throw new BuildException("The scene has more than one VRC Scene Descriptor. Delete all but one.");
            }
            if (EditorUtility.scriptCompilationFailed)
            {
                throw new BuildException("A script in the project has an error, so Unity can't build. Fix the red lines with \"error CS\" in the Console first.");
            }
            if (!VRCBuildPipelineCallbacks.OnVRCSDKBuildRequested(VRCSDKRequestedBuildType.Scene))
            {
                throw new BuildException("The SDK or another tool stopped the build. The Console says why.");
            }
            Prepare(world);
            if (!EditorSceneManager.SaveScene(scene)) throw new BuildException("Save the scene first.");

            string path = scene.path;
            bool copied = Path.GetFileNameWithoutExtension(path).Contains(".");
            if (copied)
            {
                if (!AssetDatabase.CopyAsset(path, PlainName)) throw new BuildException("The scene could not be copied. Rename it so that there is no dot in its name.");
                path = PlainName;
            }
            try
            {
                return Pack(path);
            }
            finally
            {
                if (copied) AssetDatabase.DeleteAsset(PlainName);
            }
        }

        private static void Prepare(VRC_SceneDescriptor world)
        {
            if (world.spawns == null || world.spawns.All(s => s == null)) world.spawns = new[] { world.transform };

            var prefabs = new List<GameObject>();
            var materials = new List<Material>();
            AssetExporter.DoPreExportShaderReplacement();
            AssetExporter.FindDynamicContent(ref prefabs, ref materials);
            if (world.DynamicPrefabs != null) prefabs.AddRange(world.DynamicPrefabs.Where(p => p != null && !prefabs.Contains(p)));
            world.DynamicPrefabs = prefabs;
            world.DynamicMaterials = materials;
            world.gravity = Physics.gravity;
            world.layerCollisionArr = UpdateLayers.GetLayerCollisionArray();
            world.unityVersion = Application.unityVersion;
            EditorUtility.SetDirty(world);
            EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
        }

        private static string Pack(string scene)
        {
            string folder = Path.Combine(Application.temporaryCachePath, "nebulaware");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            const string name = "world.vrcw";
            var bundle = new AssetBundleBuild { assetBundleName = name, assetNames = new[] { scene } };
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                folder, new[] { bundle }, BuildAssetBundleOptions.ForceRebuildAssetBundle, EditorUserBuildSettings.activeBuildTarget);
            string built = Path.Combine(folder, name);
            if (manifest == null || !File.Exists(built))
            {
                throw new BuildException("Unity could not build the world. The first red line in the Console says why.");
            }
            return built;
        }
    }
}
