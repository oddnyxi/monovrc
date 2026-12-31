// SPDX-License-Identifier: GPL-3.0-only
using System;
using MelonLoader;
using MelonLoader.TinyJSON;
using NebulaLocal.Protocol;
using UnityEngine;

namespace MonoVRC
{
    static class Verification
    {
        internal enum Status
        {
            NotAsked,
            Working,
            Verified,
            Failed
        }

        const float RetrySeconds = 3;

        static string challenge;
        static PhotonPass pass;
        static float next;
        static bool requesting, renewed;
        static string keyProblem;

        internal static Status State { get; private set; }

        internal static Func<string, string, bool> Send = (name, data) => false;

        internal static event Action<string> Failed = delegate { };

        internal static void Start()
        {
            PhotonLine.Opened += Reset;
            Accounts.SignedIn += () =>
            {
                renewed = false;
                keyProblem = null;
            };
            Accounts.KeyRefused += why => keyProblem = why;
        }

        static void Reset()
        {
            challenge = null;
            pass = null;
            State = Status.NotAsked;
        }

        internal static void Challenged(Variant data)
        {
            challenge = Json.Get(data, "nonce");
            pass = null;
            next = 0;
            State = Status.Working;
        }

        internal static void Confirmed(Variant data)
        {
            if (pass == null || !pass.Confirms(Json.Get(data, "proof")))
            {
                Fail("The game server couldn't prove that it belongs to " + new Uri(Rewriter.ApiRoot).Host);
                return;
            }

            State = Status.Verified;
            MelonLogger.Msg("Verified with the game server.");
        }

        internal static void Tick()
        {
            if (string.IsNullOrEmpty(challenge) || requesting || Time.unscaledTime < next)
                return;
            var key = Accounts.Key;
            if (key == null)
            {
                if (keyProblem != null)
                    Fail(keyProblem);
                return;
            }

            next = Time.unscaledTime + RetrySeconds;
            requesting = true;
            var asked = challenge;
            Web.Send("POST", "/nebula/pass", Json.Object("secret", key), (status, answer) =>
            {
                requesting = false;
                if (asked != challenge)
                    return;
                if (status == 200)
                    Answer(answer);
                else if (status == 403 && !renewed)
                {
                    renewed = true;
                    Accounts.RenewKey();
                }
                else if (status >= 400 && status < 500)
                    Fail(Web.Wrong(status, answer));
            });
        }

        static void Answer(Variant answer)
        {
            var fresh = new PhotonPass(Json.Get(answer, "pass"), Json.Get(answer, "key"));
            if (!Send("auth", fresh.Answer(challenge)))
                return;
            pass = fresh;
            challenge = null;
        }

        static void Fail(string why)
        {
            challenge = null;
            State = Status.Failed;
            MelonLogger.Warning("Not verified: " + why);
            Failed(why);
        }
    }
}
