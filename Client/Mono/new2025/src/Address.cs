// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace Mono2025
{
    public static class Address
    {
        public const string Nowhere = "http://127.0.0.1:9/blocked";

        public static string Api = "http://127.0.0.1:8088";
        public static string Photon = "127.0.0.1:5055";

        static bool Under(string host, string domain)
        {
            return host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
        }

        static bool Theirs(string host)
        {
            return Under(host, "vrchat.cloud") || Under(host, "vrchat.com") || Under(host, "vrchat.net");
        }

        public static string CleanApi(string s)
        {
            Uri u;
            if (!Uri.TryCreate((s ?? "").Trim(), UriKind.Absolute, out u)
                || u.Scheme != "https" && !(u.Scheme == "http" && u.IsLoopback))
                throw new FormatException("api must start with https://");
            if (Theirs(u.Host))
                throw new FormatException("api must be your own server");
            return u.GetLeftPart(UriPartial.Authority);
        }

        public static string CleanPhoton(string s)
        {
            s = (s ?? "").Trim();
            int i = s.LastIndexOf(':'), port;
            if (i < 1 || !int.TryParse(s.Substring(i + 1), out port) || port < 1 || port > 65535
                || Uri.CheckHostName(s.Substring(0, i)) == UriHostNameType.Unknown
                || Theirs(s.Substring(0, i)) || Under(s.Substring(0, i), "exitgames.com")
                || Under(s.Substring(0, i), "photonengine.com") || Under(s.Substring(0, i), "photonengine.io"))
                throw new FormatException("photon must look like host:port, on your own server");
            return s;
        }

        public static string Turn(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u))
                return url;
            if (u.Scheme != "http" && u.Scheme != "https" && u.Scheme != "ws" && u.Scheme != "wss" && u.Scheme != "ftp")
                return url;
            var api = new Uri(Api);
            if (u.IsLoopback || u.Authority == api.Authority && (u.Scheme == api.Scheme || api.Scheme == "https" && u.Scheme == "wss"))
                return url;
            if (Theirs(u.Host) && u.Scheme.StartsWith("ws"))
                return (api.Scheme == "https" ? "wss://" : "ws://") + api.Authority + "/_pipeline" + u.PathAndQuery;
            if (Theirs(u.Host) && u.Scheme.StartsWith("http") && u.AbsolutePath.StartsWith("/api/1/"))
                return Api + u.PathAndQuery;
            return Nowhere;
        }

        public static bool Allowed(string host)
        {
            if (string.IsNullOrEmpty(host))
                return true;
            host = host.TrimEnd('.');
            return host == "localhost" || host == "127.0.0.1" || host == "::1"
                || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
                || host.Equals(new Uri(Api).Host, StringComparison.OrdinalIgnoreCase)
                || host.Equals(Photon.Substring(0, Photon.LastIndexOf(':')), StringComparison.OrdinalIgnoreCase);
        }
    }
}
