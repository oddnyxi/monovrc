// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Mono2025;

namespace MonoVRC
{
    static class Online
    {
        static readonly HttpClient web = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromSeconds(10) };

        internal static void Ask(Action<int> then)
        {
            Task.Run(async () =>
            {
                int n = -1;
                try
                {
                    using (var d = JsonDocument.Parse(await web.GetStringAsync(Address.Api + "/api/1/nebula/info")))
                        n = d.RootElement.TryGetProperty("players", out var p) && p.TryGetInt32(out int v) ? v : 0;
                }
                catch (Exception e)
                {
                    if (Mono2025.Loader.Trace)
                        MelonLoader.MelonLogger.Msg("[Online] " + e.GetBaseException().Message);
                }

                then(n);
            });
        }
    }
}
