// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;

namespace Mono2025
{
    static class Local
    {
        static readonly string[] Lists = { "/notifications", "/tokenBundles", "/economy/purchases", "/user/bulk/gift/purchases", "/groups/requested" };
        static readonly HttpClient web = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromSeconds(15) };
        static string root;

        internal static volatile string Key;

        internal static volatile string Me;
        internal static readonly System.Collections.Concurrent.ConcurrentQueue<string> News = new System.Collections.Concurrent.ConcurrentQueue<string>();

        internal static bool IsHere(string url) => url.StartsWith(root + "/");

        internal static string Instance(string location) => root + "/fill/instances/" + location;

        internal static void Start()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            root = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            new Thread(() =>
            {
                for (;;)
                    try
                    {
                        var c = listener.AcceptTcpClient();
                        ThreadPool.QueueUserWorkItem(_ => Answer(c));
                    }
                    catch (SocketException)
                    {
                    }
            }) { IsBackground = true, Name = "MONO answers" }.Start();
        }

        internal static string For(string method, string url)
        {
            var uri = new Uri(url);
            var path = uri.AbsolutePath;
            if (method != "GET" || !path.StartsWith("/api/1/"))
                return null;
            path = path.Substring(6);
            if (path.StartsWith("/instances/wrld_") && (path.LastIndexOf('/') == 10 || path.EndsWith("/join")) || path.StartsWith("/travel/") && path.EndsWith("/token"))
                return root + "/fill" + path;
            if (path.StartsWith("/analysis/file_"))
                return root + "/analysis";
            foreach (var list in Lists)
                if (path == list || list == "/groups/requested" && path.EndsWith(list))
                    return root + "/list";
            return path.EndsWith("/groups/represented") ? root + "/thing" : null;
        }

        static readonly string Analysis = new JsonObject
        {
            ["success"] = true, ["performanceRating"] = "Medium", ["fileSize"] = 0, ["uncompressedSize"] = 0,
            ["created_at"] = "2024-01-01T00:00:00.000Z", ["name"] = "", ["unityVersion"] = "2019.4.31f1",
            ["avatarStats"] = Stats()
        }.ToJsonString();

        static JsonObject Stats()
        {
            var o = new JsonObject();
            foreach (var k in ("animatorCount audioSourceCount blendShapeCount boneCount cameraCount clothCount constraintCount "
                + "constraintDepth contactCount lightCount lineRendererCount materialCount materialSlotsUsed meshCount meshIndices "
                + "meshParticleMaxPolygons meshPolygons meshVertices particleSystemCount physBoneColliderCount "
                + "physBoneCollisionCheckCount physBoneComponentCount physBoneTransformCount physicsColliders physicsRigidbodies "
                + "skinnedMeshCount skinnedMeshIndices skinnedMeshPolygons skinnedMeshVertices totalClothVertices totalIndices "
                + "totalMaxParticles totalPolygons totalTextureUsage totalVertices trailRendererCount").Split(' '))
                o[k] = 0;
            foreach (var k in "customExpressions customizeAnimationLayers enableEyeLook lipSync particleCollisionEnabled particleTrailsEnabled writeDefaultsUsed".Split(' '))
                o[k] = false;
            o["bounds"] = new JsonArray(1, 2, 1);
            return o;
        }

        static string Fill(string path, out int code)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, Address.Api + "/api/1" + path);
            var key = Key;
            if (!string.IsNullOrEmpty(key))
                ask.Headers.TryAddWithoutValidation("Cookie", "auth=" + key);
            using var got = web.Send(ask);
            code = (int)got.StatusCode;
            string text = new StreamReader(got.Content.ReadAsStream()).ReadToEnd();
            News.Enqueue("[Room] your server says " + code);
            if (code != 200)
                return text;
            var all = JsonNode.Parse(text).AsObject();
            void Add(string name, JsonNode value)
            {
                if (!all.ContainsKey(name))
                    all[name] = value;
            }

            if (path.EndsWith("/join") || path.EndsWith("/token"))
            {
                var where = Uri.UnescapeDataString(path);
                Add("canModerateInstance", !string.IsNullOrEmpty(Me) && where.Contains("(" + Me + ")"));
                return all.ToJsonString();
            }

            Add("ageGate", false);
            Add("closedAt", null);
            Add("displayName", null);
            Add("gameServerVersion", 0);
            Add("hardClose", false);
            Add("hasCapacityForYou", true);
            Add("playerPersistenceEnabled", false);
            Add("queueEnabled", false);
            Add("queueSize", 0);
            Add("recommendedCapacity", (int?)all["capacity"] ?? 40);
            Add("roleRestricted", false);
            Add("strict", false);
            Add("userCount", (int?)all["n_users"] ?? 0);
            return all.ToJsonString();
        }

        static void Answer(TcpClient c)
        {
            try
            {
                using (c)
                using (var s = c.GetStream())
                {
                    c.ReceiveTimeout = c.SendTimeout = 5000;
                    var read = new StreamReader(s, Encoding.ASCII);
                    var first = read.ReadLine() ?? "";
                    for (string line = read.ReadLine(); !string.IsNullOrEmpty(line); line = read.ReadLine())
                    {
                    }

                    var asked = first.Split(' ');
                    var path = asked.Length > 1 ? asked[1] : "";
                    int code = 200;
                    var body = path == "/list" ? "[]" : path == "/analysis" ? Analysis : path.StartsWith("/fill/") ? Fill(path.Substring(5), out code) : "{}";
                    var bytes = Encoding.UTF8.GetBytes(body);
                    s.Write(Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " OK\r\nContent-Type: application/json\r\nContent-Length: "
                        + bytes.Length + "\r\nConnection: close\r\n\r\n"));
                    s.Write(bytes);
                }
            }
            catch (IOException)
            {
            }
            catch (Exception e)
            {
                News.Enqueue("[Room] no answer: " + e.GetType().Name + " " + e.Message);
            }
        }
    }
}
