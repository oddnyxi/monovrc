// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

namespace Nebulaware.Uploader
{
    internal static class AvatarBuilder
    {
        public static string Build(GameObject avatar, string id)
        {
            string prefab = $"Assets/prefab-id-v1_{id}_{Random.Range(1000000000, int.MaxValue)}.prefab";
            try
            {
                SavePrefab(avatar, prefab);
                return Pack(prefab);
            }
            finally
            {
                AssetDatabase.DeleteAsset(prefab);
                VRCBuildPipelineCallbacks.OnPostprocessAvatar();
            }
        }

        private static void SavePrefab(GameObject avatar, string path)
        {
            GameObject copy = Object.Instantiate(avatar);
            try
            {
                copy.name = avatar.name;
                copy.SetActive(true);
                if (!VRCBuildPipelineCallbacks.OnPreprocessAvatar(copy))
                {
                    throw new BuildException("The SDK or another tool stopped the build. The Console says why.");
                }
                foreach (Transform part in copy.GetComponentsInChildren<Transform>(true))
                {
                    if (part != null && part != copy.transform && part.CompareTag("EditorOnly")) Object.DestroyImmediate(part.gameObject);
                }
                PrefabUtility.SaveAsPrefabAsset(copy, path);
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }
        }

        private static string Pack(string prefab)
        {
            string folder = Path.Combine(Application.temporaryCachePath, "nebulaware");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            string name = Path.GetFileNameWithoutExtension(prefab).ToLowerInvariant() + ".unity3d";
            var bundle = new AssetBundleBuild { assetBundleName = name, assetNames = new[] { prefab } };
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                folder, new[] { bundle }, BuildAssetBundleOptions.None, EditorUserBuildSettings.activeBuildTarget);
            string built = Path.Combine(folder, name);
            if (manifest == null || !File.Exists(built))
            {
                throw new BuildException("Unity could not build the avatar. The Console says why.");
            }
            string result = Path.Combine(folder, "avatar.vrca");
            File.Move(built, result);
            return result;
        }
    }
}
