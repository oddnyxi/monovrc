// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    static partial class Web
    {
        internal static void Do(string method, string path, string body, string said, Action then = null)
        {
            Send(method, path, body, (status, answer) =>
            {
                if (status != 200)
                {
                    Toast.Say(Wrong(status, answer), "Server");
                    return;
                }

                if (said != null)
                    Toast.Say(said == "" ? Json.Get(Json.At(answer, "success"), "message") : said, "Server");
                then?.Invoke();
            });
        }
    }
}
