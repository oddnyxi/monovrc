// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace MonoVRC
{
    public static class Rewriter
    {
        public static string ApiRoot = "http://127.0.0.1:8088";
        public static bool BlockOtherHosts = true;

        static bool Under(string host, string domain) => host.Equals(domain, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

        public static string CleanApi(string s)
        {
            Uri u;
            if (
                !Uri.TryCreate((s ?? "").Trim(), UriKind.Absolute, out u)
                    || u.Scheme != "https" && !(u.Scheme == "http" && u.IsLoopback))
                throw new FormatException("api must start with https://");
            if (Under(u.Host, "vrchat.cloud") || Under(u.Host, "vrchat.com") || Under(u.Host, "vrchat.net"))
                throw new FormatException("api must be your own server");
            return u.GetLeftPart(UriPartial.Authority);
        }

        public static string CleanPhoton(string s)
        {
            s = (s ?? "").Trim();
            int i = s.LastIndexOf(':');
            int port;
            if (
                i < 1
                    || !int.TryParse(s.Substring(i + 1), out port)
                    || port < 1
                    || port > 65535
                    || Uri.CheckHostName(s.Substring(0, i)) == UriHostNameType.Unknown)
                throw new FormatException("photon must look like host:port");
            return s;
        }

        public static string Rewrite(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url))
                return null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u))
                return null;
            bool ws = u.Scheme == "ws" || u.Scheme == "wss";
            if (!ws && u.Scheme != "http" && u.Scheme != "https")
                return null;
            var api = new Uri(ApiRoot);
            if (u.IsLoopback || !ws && u.Scheme == api.Scheme && u.Authority == api.Authority)
                return null;
            string root = ws ? (api.Scheme == "https" ? "wss" : "ws") + ApiRoot.Substring(api.Scheme.Length) : ApiRoot;
            if (Under(u.Host, "vrchat.cloud") || Under(u.Host, "vrchat.com") || Under(u.Host, "vrchat.net"))
                return root + (ws ? "/_pipeline" : "") + u.PathAndQuery;
            return BlockOtherHosts ? root + "/_blocked" : null;
        }
    }
}
