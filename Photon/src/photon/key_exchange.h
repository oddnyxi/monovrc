// SPDX-License-Identifier: GPL-3.0-only
// Photon's Diffie-Hellman key exchange and payload encryption. The group, the zero IV and the
// hashing are dictated by the client. Scheme learned from Segually/photon-server (Crypto.cs).
#pragma once

#include <optional>
#include <vector>

#include "base/bytes.h"

namespace nebula::photon {

struct KeyExchange {
  Buffer public_key;  // always 96 bytes
  Buffer secret;      // without leading zeros

  /// Answers a client's public key. Throws ProtocolError for degenerate keys.
  static KeyExchange answer(Bytes client_public);
};

/// The possible AES keys. Client versions derive the key from the shared secret differently.
std::vector<Buffer> key_candidates(Bytes secret);

enum class Cipher { cbc, gcm };  // cbc: older clients; gcm: 2025 and newer

/// The plain text, or nothing if it was not encrypted with this key and cipher.
std::optional<Buffer> decrypt(Cipher cipher, Bytes key, Bytes data);
Buffer encrypt_cbc(Bytes key, Bytes plain);

}  // namespace nebula::photon
