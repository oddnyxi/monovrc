'use strict';
// SPDX-License-Identifier: GPL-3.0-only
// Adapted from Segually/photon-server (Crypto.cs), GPL-3.0:
// https://github.com/Segually/photon-server   Modified: ported to Node.js.
const crypto = require('node:crypto');
const PRIME = crypto.getDiffieHellman('modp1').getPrime(); // RFC 2409 group 1, 768 bit
const P = BigInt('0x' + PRIME.toString('hex'));
const GENERATOR = 22;
const KEY_BYTES = 96;
const ZERO_IV = Buffer.alloc(16);

const pad = b => (b.length >= KEY_BYTES ? b : Buffer.concat([Buffer.alloc(KEY_BYTES - b.length), b]));

// Shared by all connections: creating it checks that the prime is one, which takes 17 ms and would
// block every other connection. Each connection still has its own private key.
const shared = crypto.createDiffieHellman(PRIME, undefined, GENERATOR);

function keyPair() {
  const own = crypto.randomBytes(KEY_BYTES);
  own[0] &= 0x7f;
  shared.setPrivateKey(own);
  // Node drops leading zero bytes (about 1 key in 256); the wire needs all 96.
  const publicKey = pad(shared.generateKeys());
  return {
    publicKey,
    derive(other) {
      if (!Buffer.isBuffer(other) || other.length !== KEY_BYTES) throw new Error('bad public key length');
      const n = BigInt('0x' + other.toString('hex'));
      if (n <= 1n || n >= P - 1n) throw new Error('degenerate public key');
      shared.setPrivateKey(own);
      // The raw shared secret. The AES key is a hash of it, see keyCandidates.
      return shared.computeSecret(other);
    },
  };
}
// Photon derives the AES-256 key as the SHA-256 of the shared secret, but the byte representation it
// hashes changed between client versions (leading zeros stripped or not, padded or not). All likely keys
// are returned, and the caller keeps the one that decrypts.
function keyCandidates(s) {
  const sha = b => crypto.createHash('sha256').update(b).digest();
  let i = 0;
  while (i < s.length - 1 && s[i] === 0) i++;
  const stripped = s.subarray(i);
  const out = [
    sha(stripped), // older Photon (the 2019 client): minimal big-endian
    sha(pad(stripped, KEY_BYTES)), // fixed 96-byte big-endian, zero-padded
    sha(Buffer.concat([Buffer.from([0]), stripped])), // with a leading sign byte (Java/C# BigInteger style)
    sha(Buffer.from(stripped).reverse()), // little-endian
  ];
  return out.filter((k, n) => out.findIndex(o => o.equals(k)) === n);
}
function encrypt(plain, key) {
  const c = crypto.createCipheriv('aes-256-cbc', key, ZERO_IV);
  return Buffer.concat([c.update(plain), c.final()]);
}
function decrypt(data, key) {
  const d = crypto.createDecipheriv('aes-256-cbc', key, ZERO_IV);
  return Buffer.concat([d.update(data), d.final()]);
}
// AES-256-GCM, as used by newer Photon clients (GcmDatagramEncryption / chainingModeGCM). The C#
// EncryptorNet writes a 12-byte IV, the ciphertext, then the 16-byte auth tag. final() throws if the tag
// does not verify, so an attempt with the wrong key or layout fails cleanly.
function decryptGcm(data, key) {
  if (data.length < 12 + 16) throw new Error('too short for GCM');
  const iv = data.subarray(0, 12),
    tag = data.subarray(data.length - 16),
    ct = data.subarray(12, data.length - 16);
  const d = crypto.createDecipheriv('aes-256-gcm', key, iv);
  d.setAuthTag(tag);
  return Buffer.concat([d.update(ct), d.final()]);
}
const ciphers = [decrypt, decryptGcm];
module.exports = { keyPair, encrypt, decrypt, decryptGcm, ciphers, keyCandidates };
