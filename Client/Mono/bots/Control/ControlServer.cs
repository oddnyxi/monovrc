// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NebulaLocal.Core;

namespace NebulaLocal.Control
{
    public sealed class ControlServer
    {
        private readonly BotManager _mgr;
        private readonly int _port;
        private readonly string _web;
        private readonly HttpListener _http = new();

        public ControlServer(BotManager mgr, int port, string webRoot)
        {
            _mgr = mgr;
            _port = port;
            _web = webRoot;
        }

        public void Start()
        {
            _http.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _http.Prefixes.Add($"http://localhost:{_port}/");
            _http.Start();
            _ = Task.Run(Loop);
        }

        public void Stop()
        {
            try
            {
                _http.Stop();
            }
            catch
            {
            }
        }

        private async Task Loop()
        {
            while (_http.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _http.GetContextAsync();
                }
                catch
                {
                    break;
                }

                _ = Task.Run(() => Handle(ctx));
            }
        }

        private bool Trusted(HttpListenerRequest r)
        {
            var host = r.Headers["Host"] ?? "";
            if (host != $"127.0.0.1:{_port}" && host != $"localhost:{_port}")
                return false;
            var origin = r.Headers["Origin"];
            if (origin != null && origin != "http://" + host)
                return false;
            return r.HttpMethod == "GET" || (r.ContentType ?? "").StartsWith("application/json");
        }

        private async Task Handle(HttpListenerContext ctx)
        {
            var path = ctx.Request.Url.AbsolutePath;
            var m = ctx.Request.HttpMethod;
            var res = ctx.Response;
            void End(int code)
            {
                res.StatusCode = code;
                res.Close();
            }

            try
            {
                if (!Trusted(ctx.Request))
                {
                    End(403);
                    return;
                }

                if (m == "POST" && path == "/bridge")
                {
                    if (ctx.Request.ContentLength64 > MaxBody)
                    {
                        End(413);
                        return;
                    }

                    using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    JsonElement cmd;
                    try
                    {
                        using var doc = JsonDocument.Parse(await sr.ReadToEndAsync());
                        cmd = doc.RootElement.Clone();
                    }
                    catch
                    {
                        End(400);
                        return;
                    }

                    _ = Task.Run(() => _mgr.HandleAsync(cmd));
                    Json(ctx, "{\"ok\":true}");
                    return;
                }

                if (m == "GET" && path == "/bridge/pull")
                {
                    long.TryParse(ctx.Request.QueryString["since"], out var since);
                    Json(ctx, JsonSerializer.Serialize(_mgr.Pull(since, ctx.Request.QueryString["events"] == "1")));
                    return;
                }

                if (m == "GET" && path.StartsWith("/data/"))
                {
                    try
                    {
                        Json(ctx, await _mgr.ListAsync(path[6..], ctx.Request.QueryString["id"]));
                    }
                    catch (Exception e)
                    {
                        Json(ctx, JsonSerializer.Serialize(new { error = e.Message }), 400);
                    }

                    return;
                }

                if (m == "GET" && path.StartsWith("/picture/"))
                {
                    await Picture(ctx, path[9..]);
                    return;
                }

                if (m == "POST" && path == "/show")
                {
                    if (ctx.Request.ContentLength64 > MaxBody)
                    {
                        End(413);
                        return;
                    }

                    using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    _showFile = await sr.ReadToEndAsync();
                    Json(ctx, "{\"ok\":true}");
                    return;
                }

                if (m == "GET" && path == "/show")
                {
                    if (_showFile == null)
                    {
                        End(404);
                        return;
                    }

                    var name = System.Text.RegularExpressions.Regex.Replace(
                        ctx.Request.QueryString["name"] ?? "", @"[^\w .-]+", "").Trim(' ', '.');
                    if (name == "")
                        name = "show";
                    if (name.Length > 80)
                        name = name[..80];
                    var b = Encoding.UTF8.GetBytes(_showFile);
                    res.ContentType = "application/octet-stream";
                    res.Headers[
                        "Content-Disposition"]
                        = $"attachment; filename=\"show.nebulashow\"; filename*=UTF-8''{Uri.EscapeDataString(name + ".nebulashow")}";
                    res.OutputStream.Write(b, 0, b.Length);
                    res.Close();
                    return;
                }

                if (m != "GET")
                {
                    End(405);
                    return;
                }

                var root = Path.GetFullPath(_web) + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(
                    Path.Combine(root, path == "/" ? "index.html" : Uri.UnescapeDataString(path).TrimStart('/')));
                if (!full.StartsWith(root) || !File.Exists(full))
                {
                    End(404);
                    return;
                }

                var bytes = File.ReadAllBytes(full);
                res.ContentType = Mime(full);
                res.Headers["Cache-Control"] = "no-cache";
                res.Headers[
                    "Content-Security-Policy"]
                    = "default-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'none'; frame-ancestors 'none'";
                res.Headers["X-Content-Type-Options"] = "nosniff";
                res.OutputStream.Write(bytes, 0, bytes.Length);
                res.Close();
            }
            catch
            {
                try
                {
                    End(500);
                }
                catch
                {
                }
            }
        }

        private string _showFile;
        private const long MaxBody = 32L << 20;

        private static readonly System.Net.Http.HttpClient Web = new(
            new System.Net.Http.SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 12 << 20
        };

        private async Task Picture(HttpListenerContext ctx, string which)
        {
            var res = ctx.Response;
            byte[] b = null;
            string type = null;
            if (System.Text.RegularExpressions.Regex.IsMatch(which, @"^file_[0-9a-f-]{36}/\d{1,6}$"))
                try
                {
                    using var r = await Web.GetAsync($"{_mgr.ServerUrl}/api/1/image/{which}/256");
                    type = r.Content.Headers.ContentType?.MediaType;
                    if (r.IsSuccessStatusCode && type is "image/png" or "image/jpeg")
                        b = await r.Content.ReadAsByteArrayAsync();
                }
                catch
                {
                }

            if (b == null)
            {
                res.StatusCode = 404;
                res.Close();
                return;
            }

            res.ContentType = type;
            res.Headers["Cache-Control"] = "private, max-age=604800, immutable";
            res.Headers["X-Content-Type-Options"] = "nosniff";
            res.OutputStream.Write(b, 0, b.Length);
            res.Close();
        }

        private static void Json(HttpListenerContext ctx, string s, int code = 200)
        {
            var b = Encoding.UTF8.GetBytes(s);
            ctx.Response.StatusCode = code;
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.ContentType = "application/json";
            ctx.Response.OutputStream.Write(b, 0, b.Length);
            ctx.Response.Close();
        }

        private static string Mime(string f) => Path.GetExtension(f).ToLower() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" => "text/javascript",
            ".css" => "text/css",
            ".svg" => "image/svg+xml",
            ".json" => "application/json",
            ".png" => "image/png",
            ".woff2" => "font/woff2",
            _ => "application/octet-stream"
        };
    }
}
