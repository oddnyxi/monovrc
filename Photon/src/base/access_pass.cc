// SPDX-License-Identifier: GPL-3.0-only
#include "base/access_pass.h"

#include <format>
#include <stdexcept>

#include "base/crypto.h"
#include "base/text.h"

namespace nebula {
namespace {

constexpr std::string_view kVersion = "1";

std::string mac(std::string_view key, std::string_view purpose, std::string_view text) {
  return hex(hmac_sha256(as_bytes(key), as_bytes(std::format("{}\n{}", purpose, text))));
}

}  // namespace

AccessPass AccessPass::issue(std::string_view user_id, bool bot, std::int64_t now) {
  if (user_id.empty() || user_id.contains('|')) throw std::invalid_argument("user id");
  return {random_hex(16), std::string(user_id), bot, now + kPassLifetimeMs};
}

std::string AccessPass::text() const {
  return std::format("{}|{}|{}|{}|{}", kVersion, id, user_id, bot ? "bot" : "player", expires);
}

std::optional<AccessPass> AccessPass::parse(std::string_view text) {
  if (text.size() > 256) return std::nullopt;
  const auto parts = split(text, '|');
  if (parts.size() != 5 || parts[0] != kVersion) return std::nullopt;
  if (parts[1].empty() || parts[2].empty()) return std::nullopt;
  if (parts[3] != "bot" && parts[3] != "player") return std::nullopt;
  const auto expires = parse_int(parts[4]);
  if (!expires) return std::nullopt;
  return AccessPass{std::string(parts[1]), std::string(parts[2]), parts[3] == "bot", *expires};
}

std::string pass_key(std::string_view secret, std::string_view pass_text) {
  return mac(secret, "nebula-pass", pass_text);
}
std::string client_proof(std::string_view key, const PassChallenge& c) {
  return mac(key, "nebula-client", c.server_nonce + "\n" + c.client_nonce);
}
std::string server_proof(std::string_view key, const PassChallenge& c) {
  return mac(key, "nebula-server", c.server_nonce + "\n" + c.client_nonce);
}

}  // namespace nebula
