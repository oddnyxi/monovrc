// SPDX-License-Identifier: GPL-3.0-only
// Diffie-Hellman + AES-256-CBC, the handshake the local server speaks. Ported from the server's photon/crypto.js
// (itself adapted from Segually/photon-server Crypto.cs, GPL-3.0). Same RFC 2409 768-bit group, generator 22, SHA-256
using System;
using System.Numerics;
using System.Security.Cryptography;

namespace NebulaLocal.Protocol
{
    public sealed class KeyExchange
    {
        private static readonly BigInteger P = Parse(
            "FFFFFFFFFFFFFFFFC90FDAA22168C234C4C6628B80DC1CD1" + "29024E088A67CC74020BBEA63B139B22514A08798E3404DD"
            + "EF9519B3CD3A431B302B0A6DF25F14374FE1356D6D51C245" + "E485B576625E7EC6F44C42E9A63A3620FFFFFFFFFFFFFFFF");

        private const int KeyBytes = 96;
        private static readonly BigInteger G = 22;
        private readonly BigInteger _priv;
        public byte[] PublicKey { get; }

        public KeyExchange()
        {
            var rnd = new byte[KeyBytes];
            Sys.Fill(rnd);
            _priv = Unsigned(rnd) % (P - 2) + 1;
            PublicKey = FixedBE(BigInteger.ModPow(G, _priv, P), KeyBytes);
        }

        public byte[] Derive(byte[] otherPublic)
        {
            if (otherPublic == null || otherPublic.Length != KeyBytes)
                throw new ArgumentException("bad public key length");
            var n = Unsigned(otherPublic);
            if (n <= 1 || n >= P - 1)
                throw new ArgumentException("degenerate public key");
            var shared = BigInteger.ModPow(n, _priv, P);
            return Sys.Sha256(MinimalBE(shared));
        }

        private static BigInteger Unsigned(byte[] be)
        {
            var le = new byte[be.Length + 1];
            for (int i = 0; i < be.Length; i++)
                le[i] = be[be.Length - 1 - i];
            return new BigInteger(le);
        }

        private static BigInteger Parse(string hex) => Unsigned(Sys.FromHexString(hex));

        private static byte[] MinimalBE(BigInteger v)
        {
            var le = v.ToByteArray();
            int len = le.Length;
            while (len > 1 && le[len - 1] == 0)
                len--;
            var be = new byte[len];
            for (int i = 0; i < len; i++)
                be[i] = le[len - 1 - i];
            return be;
        }

        private static byte[] FixedBE(BigInteger v, int width)
        {
            var le = v.ToByteArray();
            var be = new byte[width];
            int n = Math.Min(le.Length, width);
            for (int i = 0; i < n; i++)
                be[width - 1 - i] = le[i];
            return be;
        }
    }

    public static class Aes256
    {
        public static byte[] Encrypt(byte[] plain, byte[] key) => Run(plain, key, true);

        public static byte[] Decrypt(byte[] data, byte[] key) => Run(data, key, false);

        private static byte[] Run(byte[] input, byte[] key, bool enc)
        {
            using var aes = Aes.Create();
            aes.KeySize = 256;
            aes.Key = key;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.IV = new byte[16];
            using var t = enc ? aes.CreateEncryptor() : aes.CreateDecryptor();
            return t.TransformFinalBlock(input, 0, input.Length);
        }
    }
}
