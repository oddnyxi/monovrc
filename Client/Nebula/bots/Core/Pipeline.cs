// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NebulaLocal.Core
{
    public sealed class Pipeline
    {
        private readonly CancellationTokenSource _stop = new();
        public volatile bool Connected;
        public event Action<string, JsonElement> OnMessage;

        public Pipeline(string apiBase, Func<string> cookie) => _ = Task.Run(() => Run(apiBase, cookie));

        public void Stop()
        {
            Connected = false;
            _stop.Cancel();
        }

        private async Task Run(string apiBase, Func<string> cookie)
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    using var ws = new ClientWebSocket();
                    ws.Options.Proxy = null;
                    ws.Options.SetRequestHeader("Cookie", "auth=" + cookie());
                    await ws.ConnectAsync(new Uri("ws" + apiBase["http".Length..] + "/_pipeline"), _stop.Token);
                    Connected = true;
                    var buf = new byte[16384];
                    while (ws.State == WebSocketState.Open)
                    {
                        using var ms = new MemoryStream();
                        WebSocketReceiveResult r;
                        do
                        {
                            r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), _stop.Token);
                            ms.Write(buf, 0, r.Count);
                        }
                        while (!r.EndOfMessage);
                        if (r.MessageType == WebSocketMessageType.Close)
                            break;
                        using var d = JsonDocument.Parse(Encoding.UTF8.GetString(ms.ToArray()));
                        using var c = JsonDocument.Parse(d.RootElement.GetProperty("content").GetString());
                        try
                        {
                            OnMessage?.Invoke(d.RootElement.GetProperty("type").GetString(), c.RootElement);
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }

                Connected = false;
                try
                {
                    await Task.Delay(3000, _stop.Token);
                }
                catch
                {
                    return;
                }
            }
        }
    }
}
