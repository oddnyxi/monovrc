// SPDX-License-Identifier: GPL-3.0-only
// Access passes let the API vouch for a client towards the Photon server.
//
// The API issues a pass and its key over HTTPS. The Photon server challenges the client, which
// answers with the pass and an HMAC made with the key. The key itself never travels over Photon.
// Both sides derive it from a secret in the data folder, so the Photon server needs no lookup.
#pragma once

#include <cstdint>
#include <optional>
#include <string>
#include <string_view>

namespace nebula {

/// Name of the shared secret, for stored_secret().
inline constexpr std::string_view kPassSecret = "photon.key";
inline constexpr std::int64_t kPassLifetimeMs = 120'000;

struct AccessPass {
  std::string id;  // random; a pass is accepted once
  std::string user_id;
  bool bot = false;
  std::int64_t expires = 0;  // milliseconds since 1970

  static AccessPass issue(std::string_view user_id, bool bot, std::int64_t now);

  std::string text() const;
  static std::optional<AccessPass> parse(std::string_view text);
};

/// The nonces that make every answer unique.
struct PassChallenge {
  std::string server_nonce, client_nonce;
};

/// Any change to a pass changes its key, so an answer for a forged pass cannot be computed.
std::string pass_key(std::string_view secret, std::string_view pass_text);
std::string client_proof(std::string_view key, const PassChallenge& challenge);
/// Proves to the client that this server knows the shared secret, too.
std::string server_proof(std::string_view key, const PassChallenge& challenge);

}  // namespace nebula
