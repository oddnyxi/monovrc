// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NebulaLocal.Config;
using NebulaLocal.Protocol;

namespace NebulaLocal.Core
{
    public sealed class LocalApi
    {
        private const string PassPath = "/nebula/pass";
        private readonly BotConfig _c;
        private string _secret;

        private static readonly HttpClient Shared = new(
            new SocketsHttpHandler {
                UseCookies = false, UseProxy = false, MaxConnectionsPerServer = 32,
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
                AutomaticDecompression = System.Net.DecompressionMethods.None
            })
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        public static Func<string, string, System.Collections.Generic.Dictionary<string, string>, string, Task<(
            int status, string body, string cookie)>> Through;

        public string UserId { get; private set; }
        public string DisplayName { get; private set; }
        public string AuthCookie { get; private set; }
        public string AvatarId { get; private set; }

        public event Action<object> OnRequest;
        private string Base => _c.ApiBase + "/api/1";

        public LocalApi(BotConfig c)
        {
            _c = c;
        }

        public Task<(int status, string body)> GetAsync(string path) => SendAsync("GET", path);

        public Task<(int status, string body)> PostAsync(
            string path, string json = null) => SendAsync("POST", path, json);

        public async Task<(int status, string body)> SendAsync(
            string method, string path, string json = null, AuthenticationHeaderValue auth = null)
        {
            using var req = new HttpRequestMessage(new HttpMethod(method), Base + path);
            if (json != null)
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            req.Headers.Authorization = auth;
            if (auth == null && AuthCookie != null)
                req.Headers.TryAddWithoutValidation("Cookie", "auth=" + AuthCookie);
            req.Headers.TryAddWithoutValidation("X-Platform", _c.Platform);
            req.Headers.TryAddWithoutValidation("X-Unity-Version", _c.UnityVersion);
            req.Headers.TryAddWithoutValidation("X-Client-Version", _c.ClientVersion);
            if (auth != null || path is "/auth/register" or "/nebula/bot/name")
            {
                if (!string.IsNullOrEmpty(_c.BotKey))
                    req.Headers.TryAddWithoutValidation("X-Nebula-Key", _c.BotKey);
                var owner = _c.Owner?.Invoke();
                if (!string.IsNullOrEmpty(owner))
                    req.Headers.TryAddWithoutValidation("X-Nebula-Owner", owner);
            }

            var clock = Stopwatch.StartNew();
            string body = "", error = null;
            int status = 0;
            try
            {
                if (Through != null)
                {
                    var head = new System.Collections.Generic.Dictionary<string, string>();
                    foreach (var h in req.Headers)
                        if (h.Key != "Cookie" && h.Key != "X-Unity-Version")
                            head[h.Key] = string.Join(", ", h.Value);
                    if (auth == null && AuthCookie != null)
                        head["x-nebula-auth"] = AuthCookie;
                    var got = await Through(method, Base + path, head, json);
                    status = got.status;
                    body = got.body ?? "";
                    if (status == 0)
                        throw new Exception("no answer");
                    if (got.cookie != null)
                        Grab(new[] { got.cookie });
                    return (status, body);
                }

                using var res = await Shared.SendAsync(req);
                status = (int)res.StatusCode;
                body = await res.Content.ReadAsStringAsync();
                if (res.Headers.TryGetValues("Set-Cookie", out var all))
                    Grab(all);
                if (res.Headers.TryGetValues("X-Nebula-Secret", out var secrets))
                    _secret = string.Join("", secrets);
                return (status, body);
            }
            catch (Exception e)
            {
                error = e is TaskCanceledException ? "timed out" : e.Message;
                throw new Exception($"can't reach the API at {_c.ApiBase} ({error})");
            }
            finally
            {
                OnRequest?.Invoke(
                    new {
                        type = "request", method, url = "/api/1" + path, fullUrl = Base + path,
                        status = status == 0 ? "ERR" : status.ToString(), ms = clock.ElapsedMilliseconds,
                        time = DateTime.Now.ToString("HH:mm:ss.fff"), isError = status == 0 || status >= 400, error,
                        headers =
                            $"X-Platform: {_c.Platform}\nX-Unity-Version: {_c.UnityVersion}\nX-Client-Version: {_c.ClientVersion}"
                        + (auth != null ? "\nAuthorization: Basic (hidden)" : "")
                        + (AuthCookie != null ? "\nCookie: auth=(hidden)" : ""),
                        reqBody = Redact(json),
                        resBody = path == PassPath && status == 200
                            ? "(hidden)"
                            : body.Length > 20000 ? body[..20000] + "…" : body,
                    });
            }
        }

        public async Task<PhotonPass> PassAsync()
        {
            var(status, body) = await SendAsync(
                "POST", PassPath, JsonSerializer.Serialize(new { secret = _secret ?? "" }));
            if (status != 200)
                throw new Exception(ErrorOf(status, body));
            using var doc = JsonDocument.Parse(body);
            return new PhotonPass(
                doc.RootElement.GetProperty("pass").GetString(), doc.RootElement.GetProperty("key").GetString());
        }

        private static string Redact(string json)
        {
            return json == null
                ? null
                : System.Text.RegularExpressions.Regex.Replace(
                    json, "\"(password|secret)\"\\s*:\\s*\"(?:\\\\.|[^\"\\\\])*\"", "\"$1\":\"(hidden)\"");
        }

        public async Task SignInAsync()
        {
            string creds = $"{Uri.EscapeDataString(_c.Username)}:{Uri.EscapeDataString(_c.Password)}";
            var(s, b) = await SendAsync(
                "GET", "/auth/user", null,
                new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(creds))));
            if (s != 200)
                throw new Exception(ErrorOf(s, b));
            Adopt(b);
        }

        public async Task RegisterAsync()
        {
            var(s, b) = await SendAsync(
                "POST", "/auth/register",
                JsonSerializer.Serialize(new { username = _c.Username, password = _c.Password }));
            if (s != 200)
                throw new Exception(ErrorOf(s, b));
            Adopt(b);
        }

        public async Task<bool> SessionAliveAsync()
        {
            var(s, _) = await GetAsync("/auth/user");
            return s == 200;
        }

        private void Grab(System.Collections.Generic.IEnumerable<string> all)
        {
            foreach (var cookie in all)
            {
                AuthCookie = Part(cookie, "auth=") ?? AuthCookie;
                _secret = Part(cookie, "secret=") ?? _secret;
            }
        }

        private static string Part(string cookie, string name)
        {
            int start = cookie.IndexOf(name, StringComparison.Ordinal);
            if (start < 0)
                return null;
            start += name.Length;
            int end = cookie.IndexOf(';', start);
            return end < 0 ? cookie.Substring(start) : cookie.Substring(start, end - start);
        }

        public async Task SignOutAsync()
        {
            if (AuthCookie == null)
                return;
            try
            {
                await SendAsync("PUT", "/logout");
            }
            finally
            {
                AuthCookie = null;
            }
        }

        private void Adopt(string body)
        {
            using var doc = JsonDocument.Parse(body);
            UserId = doc.RootElement.GetProperty("id").GetString();
            DisplayName = doc.RootElement.TryGetProperty("displayName", out var dn) ? dn.GetString() : _c.Username;
            if (doc.RootElement.TryGetProperty("currentAvatar", out var av))
                AvatarId = av.GetString();
            if (AuthCookie == null)
                throw new Exception("the server did not set an auth cookie");
        }

        public async Task<string> WearAsync(string id)
        {
            var(s, b) = await GetAsync($"/avatars/{Uri.EscapeDataString(id)}");
            if (s != 200)
                throw new Exception(s == 404 ? "that avatar isn't on this server, or it's private" : ErrorOf(s, b));
            var(s2, b2) = await SendAsync("PUT", $"/avatars/{Uri.EscapeDataString(id)}/select");
            if (s2 != 200)
                throw new Exception(ErrorOf(s2, b2));
            AvatarId = id;
            using var d = JsonDocument.Parse(b);
            Worn = d.RootElement.Clone();
            return Worn.GetProperty("name").GetString();
        }

        public JsonElement Worn { get; private set; }

        public async Task<string> HomeWorldAsync()
        {
            var(s, b) = await GetAsync("/config");
            if (s != 200)
                throw new Exception(ErrorOf(s, b));
            using var doc = JsonDocument.Parse(b);
            var id = doc.RootElement.GetProperty("homeWorldId").GetString();
            if (string.IsNullOrEmpty(id))
                throw new Exception(
                    "this server has no worlds yet. Import them with: node api/manage.js import-builtin \"<game folder>\"");
            return id;
        }

        public async Task RenameAsync(string name)
        {
            var(s, b) = await SendAsync(
                "PUT", "/nebula/bot/name", JsonSerializer.Serialize(new { displayName = name }));
            if (s == 404)
                throw new Exception("this server can't rename bots yet, it needs the newest Nebulaware");
            if (s != 200)
                throw new Exception(ErrorOf(s, b));
            using var d = JsonDocument.Parse(b);
            DisplayName = d.RootElement.GetProperty("displayName").GetString();
        }

        public static string ErrorOf(int status, string body)
        {
            try
            {
                using var d = JsonDocument.Parse(body);
                return d.RootElement.GetProperty("error").GetProperty("message").GetString();
            }
            catch
            {
                return $"HTTP {status}";
            }
        }
    }
}
