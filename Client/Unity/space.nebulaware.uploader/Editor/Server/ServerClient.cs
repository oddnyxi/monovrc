// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Nebulaware.Uploader
{
    internal sealed class ServerClient
    {
        private const int PartBytes = 32 * 1024 * 1024;
        private const int BufferBytes = 256 * 1024;
        private const int AnswerTimeoutMs = 5 * 60 * 1000;
        private const int UploadTimeoutMs = 30 * 60 * 1000;

        private string _session;

        public string Address { get; }

        public ServerClient(string address)
        {
            if (!Uri.TryCreate(address.Contains("://") ? address : "https://" + address, UriKind.Absolute, out Uri uri))
            {
                throw new ArgumentException("That is not a server address.");
            }
            if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            {
                throw new ArgumentException("Use an address that starts with https://.");
            }
            Address = uri.GetLeftPart(UriPartial.Authority);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public Account SignIn(string user, string password)
        {
            _session = null;
            string pair = Uri.EscapeDataString(user) + ":" + Uri.EscapeDataString(password);
            return Send<Account>("GET", "/auth/user", basic: Convert.ToBase64String(Encoding.UTF8.GetBytes(pair)));
        }

        public void SignOut()
        {
            try { Send<Account>("PUT", "/logout"); }
            catch (ServerException) { }
            _session = null;
        }

        public Limits GetLimits() => Send<Limits>("GET", "/files/usage");

        public ContentRecord Find(ContentKind kind, string id)
        {
            try { return Send<ContentRecord>("GET", $"/{Folder(kind)}/{Uri.EscapeDataString(id)}"); }
            catch (ServerException e) when (e.Status == 404) { return null; }
        }

        public ContentRecord Create(ContentKind kind, JsonText body) =>
            Send<ContentRecord>("POST", "/" + Folder(kind), body.ToString());

        public ContentRecord Change(ContentKind kind, string id, JsonText body) =>
            Send<ContentRecord>("PUT", $"/{Folder(kind)}/{id}", body.ToString());

        public string Upload(string path, string name, Func<float, bool> progress)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            var file = Send<FileRecord>("POST", "/file", new JsonText().Add("name", name).Add("extension", extension).ToString());
            try
            {
                using (FileStream source = File.OpenRead(path))
                {
                    string md5;
                    using (MD5 hash = MD5.Create()) md5 = Convert.ToBase64String(hash.ComputeHash(source));
                    source.Position = 0;

                    var about = new JsonText().Add("fileMd5", md5).Add("fileSizeInBytes", source.Length);
                    file = Send<FileRecord>("POST", "/file/" + file.id, about.ToString());
                    string slot = $"/file/{file.id}/{file.versions.Length - 1}/file";
                    for (int part = 1; source.Position < source.Length; part++)
                    {
                        var link = Send<UploadLink>("PUT", $"{slot}/start?partNumber={part}");
                        SendPart(link.url, source, progress);
                    }
                    file = Send<FileRecord>("PUT", slot + "/finish");
                }
                return file.versions[file.versions.Length - 1].file.url;
            }
            catch
            {
                try { Send<FileRecord>("DELETE", "/file/" + file.id); }
                catch (ServerException) { }
                throw;
            }
        }

        private static string Folder(ContentKind kind) => kind == ContentKind.World ? "worlds" : "avatars";

        private static HttpWebRequest Request(string method, string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.UserAgent = "NebulawareUploader/3.0";
            request.Headers["X-Nebula-Uploader"] = "1";
            request.ServicePoint.Expect100Continue = false;
            request.AllowAutoRedirect = false;
            return request;
        }

        private T Send<T>(string method, string path, string json = null, string basic = null)
        {
            HttpWebRequest request = Request(method, Address + "/api/1" + path);
            request.Timeout = AnswerTimeoutMs;
            request.Accept = "application/json";
            if (basic != null) request.Headers["Authorization"] = "Basic " + basic;
            else if (_session != null) request.Headers["Cookie"] = "auth=" + _session;
            try
            {
                if (json != null)
                {
                    byte[] body = Encoding.UTF8.GetBytes(json);
                    request.ContentType = "application/json";
                    request.ContentLength = body.Length;
                    using (Stream stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
                }
                else if (method != "GET")
                {
                    request.ContentLength = 0;
                }
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream()))
                {
                    KeepSession(response);
                    return JsonUtility.FromJson<T>(reader.ReadToEnd());
                }
            }
            catch (WebException e)
            {
                throw ServerException.From(e);
            }
        }

        private void KeepSession(HttpWebResponse response)
        {
            foreach (string cookie in response.Headers.GetValues("Set-Cookie") ?? new string[0])
            {
                if (cookie.StartsWith("auth=", StringComparison.Ordinal)) _session = cookie.Substring(5).Split(';')[0];
            }
        }

        private static void SendPart(string url, FileStream source, Func<float, bool> progress)
        {
            long left = Math.Min(PartBytes, source.Length - source.Position);
            HttpWebRequest request = Request("PUT", url);
            request.Timeout = request.ReadWriteTimeout = UploadTimeoutMs;
            request.ContentLength = left;
            request.AllowWriteStreamBuffering = false;
            var buffer = new byte[BufferBytes];
            try
            {
                using (Stream target = request.GetRequestStream())
                {
                    while (left > 0)
                    {
                        int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                        if (read == 0) throw new IOException("The file changed while it was being sent.");
                        target.Write(buffer, 0, read);
                        left -= read;
                        if (progress((float)source.Position / source.Length)) continue;
                        request.Abort();
                        throw new OperationCanceledException("Upload cancelled.");
                    }
                }
                request.GetResponse().Close();
            }
            catch (WebException e)
            {
                throw ServerException.From(e);
            }
        }
    }
}
