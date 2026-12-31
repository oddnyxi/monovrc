// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    static class Endpoint
    {
        const string CurrentUserPath = "/api/1/auth/user";
        static bool sceneSeen, askedOnce;

        internal static string Server => new Uri(Rewriter.ApiRoot).Authority;

        internal static bool Install()
        {
            Redirect.PhotonConnecting += PhotonLine.Connecting;
            Redirect.ApiRequest += AskForAccount;
            return Redirect.Install();
        }

        internal static void OnScene()
        {
            if (sceneSeen)
                return;
            sceneSeen = true;
            if (!Settings.HearEveryone.Value)
                return;
            Redirect.Try("Voice limit", Voices.LiftLimit);
            Redirect.Try("Audio channels", Voices.MoreChannels);
        }

        static void AskForAccount(object request, Uri address)
        {
            if (askedOnce || address.AbsolutePath != CurrentUserPath)
                return;
            askedOnce = true;
            if (Settings.AskAccount.Value && Accounts.AnyHere)
                Redirect.SetHeader(request, "x-nebula-out", "1");
        }
    }
}
