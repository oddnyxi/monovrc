// SPDX-License-Identifier: GPL-3.0-only
// Requires every client in a room to be vouched for by the API. See Photon/docs/AUTH.md.
//
//   "auth": { "required": true, "graceSeconds": 120, "renewMinutes": 10, "exemptVersions": [] }
#include <algorithm>
#include <map>
#include <stdexcept>
#include <string>
#include <utility>
#include <vector>

#include "base/access_pass.h"
#include "base/crypto.h"
#include "base/log.h"
#include "base/text.h"
#include "photon/plugin.h"

namespace nebula::plugins {
namespace {

using namespace photon;
using nlohmann::json;

constexpr Log kLog{"auth"};
constexpr int kMaxAttempts = 3;
constexpr int kRenewalSeconds = 60;  // time to answer a renewal challenge
constexpr const char* kUnverified =
    "This server only takes verified clients. Update the mod, or sign out and in again.";

int whole_number(const json& settings, const char* name, int fallback, int least, int most) {
  const auto it = settings.find(name);
  if (it == settings.end()) return fallback;
  if (!it->is_number_integer() || it->get<int>() < least || it->get<int>() > most) {
    throw std::runtime_error(std::string(name) + " has to be a whole number from " +
                             std::to_string(least) + " to " + std::to_string(most));
  }
  return it->get<int>();
}

std::string text_of(const json& data, const char* name) {
  if (!data.is_object()) return {};
  const auto it = data.find(name);
  return it != data.end() && it->is_string() ? it->get<std::string>() : std::string();
}

class Auth final : public Plugin {
 public:
  bool guards() const override { return true; }

  void on_start(PluginServer& server, const json& settings) override {
    only_settings(settings, {"required", "graceSeconds", "renewMinutes", "exemptVersions"});
    server_ = &server;
    secret_ = server.secret(kPassSecret);
    if (const auto it = settings.find("required"); it != settings.end()) {
      if (!it->is_boolean()) throw std::runtime_error("required has to be true or false");
      required_ = it->get<bool>();
    }
    grace_ = whole_number(settings, "graceSeconds", grace_, 10, 600);
    renew_ = whole_number(settings, "renewMinutes", renew_ / 60, 0, 1440) * 60;
    if (const auto it = settings.find("exemptVersions"); it != settings.end()) {
      if (!it->is_array()) throw std::runtime_error("exemptVersions has to be a list");
      for (const json& v : *it) {
        if (!v.is_string() || v.get<std::string>().empty()) {
          throw std::runtime_error("exemptVersions takes names such as \"2018.4.4p4\"");
        }
        exempt_.push_back(v.get<std::string>());
      }
    }
  }

  void on_joined(const Player& player, const RoomInfo&) override {
    Client c;
    c.user_id = player.user_id;
    c.exempt = std::ranges::any_of(exempt_, [&](const std::string& version) {
      return player.version.starts_with(version + " ");
    });
    c.deadline = now_ + grace_;
    clients_[player.id] = std::move(c);
  }

  void on_mod(const Player& player, const RoomInfo&) override {
    if (const auto it = clients_.find(player.id); it != clients_.end()) {
      challenge(player.id, it->second);
    }
  }

  void on_leave(const Player& player, const RoomInfo&) override { clients_.erase(player.id); }

  Refusal on_staff(const Player& player, std::string_view) override {
    if (allowed(player.id)) return {};
    return "Your client isn't verified yet. Try again in a moment";
  }

  bool on_call(const Player& player, std::string_view what, const json& data) override {
    if (what != "auth") return !allowed(player.id);
    if (const auto it = clients_.find(player.id); it != clients_.end()) {
      answer(player, it->second, data);
    }
    return true;
  }

  // Counts seconds itself so that a change of the system clock cannot extend a deadline.
  void on_tick() override {
    ++now_;
    const std::int64_t wall = now_ms();
    std::erase_if(used_, [&](const auto& pass) { return pass.second <= wall; });

    std::vector<std::uint32_t> expired;
    for (auto& [id, c] : clients_) {
      if (c.deadline && now_ >= c.deadline) {
        c.deadline = 0;
        c.verified = false;
        if (!c.exempt) expired.push_back(id);
      } else if (c.renew_at && now_ >= c.renew_at) {
        c.renew_at = 0;
        c.attempts = 0;
        c.deadline = now_ + kRenewalSeconds;
        challenge(id, c);
      }
    }
    for (const std::uint32_t id : expired) reject(id, "no answer in time");
  }

 private:
  struct Client {
    std::string user_id;
    std::string nonce;  // empty: no open challenge
    int attempts = 0;
    bool verified = false;
    bool exempt = false;
    std::int64_t deadline = 0;  // 0: none
    std::int64_t renew_at = 0;  // 0: never
  };

  bool allowed(std::uint32_t id) const {
    if (!required_) return true;
    const auto it = clients_.find(id);
    return it != clients_.end() && (it->second.verified || it->second.exempt);
  }

  void challenge(std::uint32_t id, Client& c) {
    c.nonce = random_hex(32);
    server_->call(id, "nb.auth", {{"v", 1}, {"nonce", c.nonce}});
  }

  void answer(const Player& player, Client& c, const json& data) {
    // A challenge accepts a single answer, right or wrong.
    const PassChallenge given{std::exchange(c.nonce, {}), text_of(data, "nonce")};
    if (given.server_nonce.empty()) return;

    const std::string text = text_of(data, "pass");
    const std::string key = pass_key(secret_, text);
    const auto pass = AccessPass::parse(text);
    if (const char* why = problem(player, pass, key, given, text_of(data, "proof"))) {
      if (++c.attempts < kMaxAttempts) return challenge(player.id, c);
      c.verified = false;
      c.deadline = 0;
      if (!c.exempt) reject(player.id, why);
      return;
    }
    used_[pass->id] = pass->expires;
    const bool first = !c.verified;
    c.verified = true;
    c.attempts = 0;
    c.deadline = 0;
    c.renew_at = renew_ ? now_ + renew_ : 0;
    server_->call(player.id, "nb.auth.ok", {{"proof", server_proof(key, given)}});
    if (first) kLog.info("actor {}: verified{}", player.actor, pass->bot ? " (bot)" : "");
  }

  /// Returns why an answer is rejected, or null. The text is logged, so it holds no client data.
  const char* problem(const Player& player, const std::optional<AccessPass>& pass,
                      std::string_view key, const PassChallenge& given,
                      std::string_view proof) const {
    if (!pass) return "unreadable pass";
    if (given.client_nonce.size() < 32 || given.client_nonce.size() > 128) return "bad nonce";
    if (!same(proof, client_proof(key, given))) return "wrong proof";
    if (pass->user_id != player.user_id) return "somebody else's pass";
    if (pass->bot != player.bot) return "wrong kind of client";
    if (pass->expires <= now_ms()) return "expired pass";
    if (used_.contains(pass->id)) return "pass used before";
    return nullptr;
  }

  void reject(std::uint32_t id, const char* why) {
    kLog.info("peer {}: not verified ({}){}", id, why, required_ ? "" : ", let in");
    if (required_) server_->kick(id, kUnverified);
  }

  PluginServer* server_ = nullptr;
  std::string secret_;
  bool required_ = true;
  int grace_ = 120;
  int renew_ = 600;
  std::vector<std::string> exempt_;

  std::int64_t now_ = 0;
  std::map<std::uint32_t, Client> clients_;   // by connection id
  std::map<std::string, std::int64_t> used_;  // pass id -> expiry time
};

}  // namespace
}  // namespace nebula::plugins

NEBULA_PLUGIN(auth, "verifies clients and bots with passes from the API", Auth)
