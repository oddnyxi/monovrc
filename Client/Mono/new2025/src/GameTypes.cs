// SPDX-License-Identifier: GPL-3.0-only
global using UiPage = Il2Cpp.MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique;
global using UiPages = Il2Cpp.MonoBehaviourPublicObTrBoLiOb1Di2StObUnique;
global using UiTab = Il2Cpp.Button1PublicObUnique;
global using GameButton = Il2Cpp.ButtonPublicIMoveHandlerIEventSystemHandlerIPointerDownHandlerIPointerUpHandlerIPointerEnterHandlerIPointerExitHandlerISelectHandlerIDeselectHandlerSt_cBo_sObTrObStGaUnique;
global using UiTip = Il2Cpp.MonoBehaviourPublicIPointerEnterHandlerIEventSystemHandlerIPointerExitHandler1Lo_lLo_aBoLoBo1BoUnique;
global using GamePlayer = Il2Cpp.MonoBehaviourPublicAPOb_vOb_l_pBoOb_UBoUnique;
global using GameRoom = Il2Cpp.MonoBehaviourPublicBoApSiApBoObStApBo1Unique;
global using Loader = Mono2025.Loader;

namespace MonoVRC
{
    static class Hud
    {
        internal const bool Up = false, TopOn = false;
        internal static UnityEngine.Transform Root;

        internal static void Say(string who, string what)
        {
        }

        internal static void Person(string name, bool came)
        {
        }
    }

    static class Wire
    {
        internal static string Size(long bytes) => bytes < 10240 ? bytes + " B"
            : bytes < 10485760 ? bytes / 1024 + " KB" : (bytes / 1048576f).ToString("0.0") + " MB";
    }

    static class MelonUtils
    {
        internal static string UserDataDirectory => MelonLoader.Utils.MelonEnvironment.UserDataDirectory;
    }

    static class Plates
    {
        internal static System.Collections.Generic.IEnumerable<UnityEngine.Transform> Roots()
        {
            yield break;
        }
    }
}
