// SPDX-License-Identifier: GPL-3.0-only
using UnityEditor;

namespace Nebulaware.Uploader
{
    internal static class Platform
    {
        public static string Current
        {
            get
            {
                switch (EditorUserBuildSettings.activeBuildTarget)
                {
                    case BuildTarget.StandaloneWindows:
                    case BuildTarget.StandaloneWindows64: return "standalonewindows";
                    case BuildTarget.Android: return "android";
                    default: return null;
                }
            }
        }

        public static string Label => Current == "android" ? "Quest" : "PC";

        public static bool IsNewer(string made, string game) => Number(made) > Number(game);

        private static int Number(string version)
        {
            string[] parts = (version ?? "").Split('.');
            return parts.Length > 1 && int.TryParse(parts[0], out int year) && int.TryParse(parts[1], out int minor)
                ? year * 100 + minor
                : 0;
        }
    }
}
