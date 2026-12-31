// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Il2CppVRC.Core;
using MelonLoader;
using MonoVRC;
using UnityEngine;

namespace Mono2025
{
    static class Staff
    {
        static readonly HttpClient web = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromSeconds(10) };
        static volatile string known = "user";
        static volatile bool asking;
        static string of;
        static float next, asked = -99;

        internal static void Tick()
        {
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + 1;
            var key = APIUser.CurrentUser == null ? null : ApiCredentials.GetAuthToken();
            if (string.IsNullOrEmpty(key))
                key = null;
            if (key != of)
            {
                of = key;
                known = "user";
                asked = -99;
            }

            if (key != null && !asking && Time.unscaledTime > asked + 60)
            {
                asked = Time.unscaledTime;
                asking = true;
                Task.Run(() => Ask(key));
            }

            Bots.Photon(Address.Photon);
            Bots.Me(known != "user", key, Address.Api);
        }

        static async Task Ask(string key)
        {
            try
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, Address.Api + "/api/1/auth/user");
                ask.Headers.TryAddWithoutValidation("Cookie", "auth=" + key);
                using var got = await web.SendAsync(ask);
                if (!got.IsSuccessStatusCode)
                    return;
                using var d = JsonDocument.Parse(await got.Content.ReadAsStringAsync());
                var type = d.RootElement.TryGetProperty("developerType", out var t) ? t.GetString() : null;
                var now = type == "internal" ? "admin" : type == "moderator" ? "moderator" : "user";
                if (now != known)
                    MelonLogger.Msg("Your role on this server: " + now);
                if (key == of)
                    known = now;
            }
            catch (Exception e)
            {
                if (Loader.Trace)
                    MelonLogger.Msg("[Role] " + e.GetBaseException().Message);
            }
            finally
            {
                asking = false;
            }
        }
    }
}
