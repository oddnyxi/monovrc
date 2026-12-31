// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MelonLoader;
using MelonLoader.TinyJSON;
using UnityEngine;
using UnityEngine.Networking;
using VRC.Core;

namespace NebulaLoader
{
    static class Web
    {
        sealed class Ask
        {
            internal UnityWebRequest R;
            internal float Until;
            internal Action<int, UnityWebRequest> Done;
        }

        static readonly List<Ask> open = new List<Ask>();

        internal static string Key
        {
            get
            {
                try
                {
                    return ApiCredentials.GetAuthToken() ?? "";
                }
                catch (Exception)
                {
                    return "";
                }
            }
        }

        internal static bool SignedIn
        {
            get
            {
                try
                {
                    return APIUser.CurrentUser != null && Key != "";
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        static void Start(
            string method, string url, byte[] body, string type, float wait, bool key, Action<int,
            UnityWebRequest> done, Dictionary<string, string> head = null)
        {
            var r = new UnityWebRequest(url, method);
            r.downloadHandler = new DownloadHandlerBuffer();
            if (body != null)
            {
                r.uploadHandler = new UploadHandlerRaw(body);
                r.SetRequestHeader("Content-Type", type);
            }

            if (key)
            {
                r.SetRequestHeader("x-nebula-auth", Key);
                r.SetRequestHeader("x-nebula-site", "1");
            }

            if (head != null)
                foreach (var h in head)
                    Head(r, h.Key, h.Value);
            r.SendWebRequest();
            open.Add(new Ask { R = r, Until = Time.unscaledTime + wait, Done = done });
        }

        static readonly HashSet<string> own = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "X-Unity-Version",
            "User-Agent",
            "Content-Length",
            "Host",
            "Connection",
            "Cookie",
            "Expect",
            "Transfer-Encoding"
        };

        static void Head(UnityWebRequest r, string name, string value)
        {
            if (own.Contains(name) || string.IsNullOrEmpty(value))
                return;
            try
            {
                r.SetRequestHeader(name, value);
            }
            catch (Exception e)
            {
                if (own.Add(name))
                    MelonLogger.Warning("The game doesn't let us send " + name + ": " + e.Message);
            }
        }

        internal static void Send(string method, string path, string body, Action<int, Variant> done, float wait = 15)
        {
            Start(
                method, Rewriter.ApiRoot + "/api/1" + path, body == null ? null : Encoding.UTF8.GetBytes(body),
                "application/json", wait, true, (s, r) =>
            {
                if (done != null)
                    done(s, s == 0 ? null : Json.Read(r.downloadHandler.text));
            });
        }

        internal static void Get(string path, Action<int, Variant> done, float wait = 15)
        {
            Send("GET", path, null, done, wait);
        }

        internal static void Do(string method, string path, string body, string said, Action then = null)
        {
            Send(method, path, body, (s, v) =>
            {
                if (s == 200)
                {
                    if (said != null)
                        Toast.Say(said == "" ? Json.Get(Json.At(v, "success"), "message") : said);
                    if (then != null)
                        then();
                }
                else
                    Toast.Say(Wrong(s, v));
            });
        }

        internal static string Wrong(int s, Variant v)
        {
            var m = Json.Get(Json.At(v, "error"), "message");
            return s == 0 ? "The server isn't answering" : m != "" ? m : "The server said no (" + s + ")";
        }

        internal static void Picture(string link, Action<byte[]> done)
        {
            Uri u;
            if (!Uri.TryCreate(link, UriKind.Absolute, out u) || !u.AbsolutePath.StartsWith("/api/1/"))
            {
                done(null);
                return;
            }

            Start(
                "GET", Rewriter.ApiRoot + u.AbsolutePath, null, null, 20, false,
                (s, r) => done(s == 200 ? (byte[])r.downloadHandler.data : null));
        }

        internal static void Meet(string root, Action<int, Variant> done)
        {
            Rewriter.Guest = root;
            try
            {
                Start(
                    "GET", root + "/api/1/nebula/info", null, null, 10, false,
                    (s, r) => done(s, s == 0 ? null : Json.Read(r.downloadHandler.text)));
            }
            finally
            {
                Rewriter.Guest = null;
            }
        }

        sealed class Wish
        {
            internal string Method, Url, Json;
            internal Dictionary<string, string> Head;
            internal System.Threading.Tasks.TaskCompletionSource<ValueTuple<int, string, string>> Done;
        }

        static readonly System.Collections.Concurrent.ConcurrentQueue<Wish> wishes =
            new System.Collections.Concurrent.ConcurrentQueue<Wish>();

        internal static System.Threading.Tasks.Task<ValueTuple<int, string, string>> Outside(
            string method, string url, Dictionary<string, string> head, string json)
        {
            var w = new Wish
            {
                Method = method,
                Url = url,
                Json = json,
                Head = head,
                Done = new System.Threading.Tasks.TaskCompletionSource<ValueTuple<int, string, string>>(
                    System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously)
            };
            wishes.Enqueue(w);
            return w.Done.Task;
        }

        static void Grant()
        {
            Wish w;
            for (int i = 0; i < 6 && open.Count < 40 && wishes.TryDequeue(out w); i++)
            {
                var x = w;
                try
                {
                    if (!x.Url.StartsWith(Rewriter.ApiRoot + "/"))
                        throw new InvalidOperationException("another server");
                    Start(
                        x.Method, x.Url, x.Json == null ? null : Encoding.UTF8.GetBytes(x.Json), "application/json", 12,
                        false,
                        (s, r) => x.Done.TrySetResult(
                            new ValueTuple<int, string,
                            string>(s, s == 0 ? "" : r.downloadHandler.text, s == 0 ? null : Session(r))),
                        x.Head);
                }
                catch (Exception e)
                {
                    x.Done.TrySetException(e);
                }
            }
        }

        static string Session(UnityWebRequest r)
        {
            var t = r.GetResponseHeader("X-Nebula-Session");
            return string.IsNullOrEmpty(t)
                ? r.GetResponseHeader("Set-Cookie")
                : "auth=" + t + "; secret=" + r.GetResponseHeader("X-Nebula-Secret");
        }

        internal static void Tick()
        {
            Grant();
            for (int i = open.Count - 1; i >= 0; i--)
            {
                var a = open[i];
                bool late = Time.unscaledTime > a.Until;
                if (!a.R.isDone && !late)
                    continue;
                open.RemoveAt(i);
                int s = late && !a.R.isDone ? 0 : (int)a.R.responseCode;
                try
                {
                    a.Done(s, a.R);
                }
                catch (Exception e)
                {
                    MelonLogger.Error("An answer from the server went wrong: " + e);
                }
                finally
                {
                    try
                    {
                        if (!a.R.isDone)
                            a.R.Abort();
                        a.R.Dispose();
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            Live();
        }

        static bool asking;
        static float again;
        static string boot = "";
        static int seq;
        internal static event Action<string, Variant> Event;

        static void Live()
        {
            if (asking || Time.unscaledTime < again || !SignedIn)
                return;
            asking = true;
            Get("/nebula/events?boot=" + boot + "&since=" + seq, (s, v) =>
            {
                asking = false;
                if (s != 200)
                {
                    again = Time.unscaledTime + (s == 404 ? 300 : 6);
                    return;
                }

                boot = Json.Get(v, "boot");
                seq = Json.Num(v, "seq");
                foreach (var e in Json.Items(Json.At(v, "events")))
                {
                    var h = Event;
                    if (h != null)
                        try
                        {
                            h(Json.Get(e, "type"), Json.At(e, "data"));
                        }
                        catch (Exception x)
                        {
                            MelonLogger.Error("Live event: " + x);
                        }
                }
            }, 40);
        }

        internal static void Forget()
        {
            boot = "";
            seq = 0;
            again = 0;
        }
    }
}
