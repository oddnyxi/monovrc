// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Security.Cryptography;
using System.Text;

namespace NebulaLocal.Protocol
{
    public sealed class PhotonPass
    {
        private const int NonceBytes = 32;
        private readonly string _text;
        private readonly string _key;
        private string _challenge;

        public PhotonPass(string text, string key)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(key))
                throw new ArgumentException("The server sent an incomplete pass.");
            _text = text;
            _key = key;
        }

        public string Answer(string serverNonce)
        {
            var random = new byte[NonceBytes];
            using (var source = RandomNumberGenerator.Create())
                source.GetBytes(random);
            return Answer(serverNonce, Hex(random));
        }

        internal string Answer(string serverNonce, string clientNonce)
        {
            _challenge = serverNonce + "\n" + clientNonce;
            return "{\"pass\":\"" + Escape(_text) + "\",\"nonce\":\"" + clientNonce + "\",\"proof\":\""
                + Mac("nebula-client", _challenge) + "\"}";
        }

        public bool Confirms(string serverProof)
        {
            if (_challenge == null || serverProof == null)
                return false;
            var expected = Mac("nebula-server", _challenge);
            int difference = expected.Length ^ serverProof.Length;
            for (int i = 0; i < expected.Length && i < serverProof.Length; i++)
                difference |= expected[i] ^ serverProof[i];
            return difference == 0;
        }

        private string Mac(string purpose, string text)
        {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_key)))
                return Hex(hmac.ComputeHash(Encoding.UTF8.GetBytes(purpose + "\n" + text)));
        }

        private static string Hex(byte[] bytes)
        {
            var text = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes)
                text.Append(b.ToString("x2"));
            return text.ToString();
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
