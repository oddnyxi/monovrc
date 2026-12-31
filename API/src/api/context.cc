// SPDX-License-Identifier: GPL-3.0-only
#include "api/context.h"

#include <algorithm>
#include <format>

#include "base/access_pass.h"
#include "base/crypto.h"
#include "base/log.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr Log kLog{"api"};
constexpr std::int64_t kQuietMs = 150'000;        // without a request before someone is gone
constexpr std::int64_t kPipelineGoneMs = 20'000;  // the same, once their live connection closed
constexpr std::int64_t kSessionMs = 30LL * 24 * 3600'000;
constexpr std::int64_t kNoteEveryMs = 3600'000;

bool is_world_id(std::string_view s) {
  return s.starts_with("wrld_") || s.starts_with("wld_");
}

}  // namespace

Context::Context(boost::asio::io_context& io, const Config& config, Store& store)
    : config(config),
      store(store),
      content(store, config),
      views(store, config, content, presence),
      pipeline(io),
      bot_key(stored_secret(config.data_dir, "bot.key")),
      pass_secret(stored_secret(config.data_dir, kPassSecret)) {
  const std::int64_t now = now_ms();
  store.erase_if(store.sessions, [&](const Session& s) {
    return now - s.used > kSessionMs || !store.users.contains(s.user_id);
  });
}

std::string Context::token_of(const Request& r) {
  // The game cannot always set a cookie on its own requests, so the client mod sends a header.
  if (r.has_header("x-nebula-auth")) return std::string(r.header("x-nebula-auth"));
  for (const auto part : split(r.header("cookie"), ';')) {
    const auto pair = trim(part);
    if (pair.starts_with("auth=")) return std::string(pair.substr(5));
  }
  return "";
}

void Context::start_session(const Request& r, Response& response, const User& u,
                            std::string_view password) {
  const std::string token = "authcookie_" + uuid();
  std::string version(r.header("x-client-version"));
  Session s{sha256_hex(token), u.id, version.substr(0, 80), now_ms(), ""};
  if (password.starts_with("nbk_")) {
    s.proof = sha256_hex(password);
  } else if (version == "nebula-bots") {
    const std::string secret = "nbs_" + random_token(32);
    s.proof = sha256_hex(secret);
    response.header("x-nebula-secret", secret);
  }
  store.save(std::move(s));
  // Browsers get Secure and SameSite. The 2022 game must not: its cookie parser does not know
  // SameSite, and sign-in then hangs. Only browsers send Sec-Fetch headers.
  const bool strict = !config.public_domain.empty() && r.has_header("sec-fetch-mode");
  const std::string flags = strict ? "; Secure; SameSite=Lax" : "";
  response.header("set-cookie",
                  std::format("auth={}; Path=/; HttpOnly{}{}", token,
                              r.has_header("sec-fetch-mode") ? "; Max-Age=2592000" : "", flags));
  response.header("set-cookie", "apiKey=nebula; Path=/" + flags);
  // Unity only passes the last of several cookies to a mod, so in-game bots get theirs in a header.
  if (version == "nebula-bots") response.header("x-nebula-session", token);
}

Session* Context::session(std::string_view token) {
  if (token.empty()) return nullptr;
  Session* s = store.sessions.find(sha256_hex(token));
  if (!s) return nullptr;
  const std::int64_t now = now_ms();
  if (now - s->used > kSessionMs) {
    store.erase(*s);
    return nullptr;
  }
  if (now - s->used > kNoteEveryMs) {
    s->used = now;
    store.save(*s);
  }
  return s;
}
User* Context::user_of(std::string_view token) {
  const Session* s = session(token);
  return s ? store.users.find(s->user_id) : nullptr;
}
void Context::end_sessions(const std::string& user, std::string_view except_token) {
  const std::string except = except_token.empty() ? "" : sha256_hex(except_token);
  store.erase_if(store.sessions,
                 [&](const Session& s) { return s.user_id == user && s.id != except; });
}
void Context::note_game(std::string_view token, std::string_view version) {
  // Format: 2022.2.1-1201-02f8466bdf-Release
  if (version.size() < 8 || version.find('.') != 4) return;
  Session* s = session(token);
  if (!s || s->game_version == version.substr(0, 80)) return;
  s->game_version = version.substr(0, 80);
  store.save(*s);
}

Task<std::pair<std::string, std::string>> Context::new_password(std::string password) {
  Store::check_password(password);
  co_return co_await in_background([password = std::move(password)] {
    const std::string salt = random_hex(16);
    return std::pair(salt, hash_password(password, salt));
  });
}

Task<User*> Context::check_credentials(std::string name, std::string password) {
  if (password.starts_with("nbk_")) {
    if (User* u = store.find_user(name)) {
      const std::string hash = sha256_hex(password);
      for (DeviceKey& k : u->keys) {
        if (!same(k.hash, hash)) continue;
        k.used = iso_time();
        store.save(*u);
        co_return u;
      }
    }
  }
  const User* found = store.find_user(name);
  // Unknown names cost the same work, so that the response time reveals nothing.
  const std::string salt = found ? found->salt : "x";
  const std::string hash = co_await in_background(
      [password = std::move(password), salt] { return hash_password(password, salt); });
  User* u = store.find_user(name);
  co_return u&& same(hash, u->password_hash) ? u : nullptr;
}

User& Context::user(std::string_view id) const {
  User* u = store.users.find(id);
  if (!u) fail(404, "User not found");
  return *u;
}
std::string Context::banned_text(const User& u) {
  const bool reason = u.ban && !u.ban->reason.empty();
  return "You are banned from this server" + (reason ? ": " + u.ban->reason : "");
}
bool Context::bot_stopped(const User& u) const {
  if (!u.bot_owner.starts_with("usr_")) return false;
  const User* owner = store.users.find(u.bot_owner);
  return !owner || owner->ban || !owner->staff();
}
const Group* Context::group_of(const User& u) const {
  if (u.represents) {
    if (u.represents->empty()) return nullptr;
    const Group* g = store.groups.find(*u.represents);
    if (g && std::ranges::contains(g->members, u.id)) return g;
  }
  const Group* first = nullptr;
  for (const Group& g : store.groups) {
    if (std::ranges::contains(g.members, u.id) && (!first || g.created < first->created))
      first = &g;
  }
  return first;
}

IdentityPtr Context::identity(std::string_view user_id, std::string_view token) {
  const Session* s = session(token);
  const User* u = s && s->user_id == user_id ? store.users.find(s->user_id) : nullptr;
  if (!u) return nullptr;
  auto who = std::make_shared<Identity>();
  who->user_id = u->id;
  who->game_version = s->game_version;
  if (u->ban) {
    who->refusal = banned_text(*u);
  } else if (bot_stopped(*u)) {
    who->refusal = "The person who runs this bot is no longer staff";
  }
  who->role = to_string(u->role);
  who->display_name = u->display_name;
  who->icon = views.picture(*u);
  who->profile = views.photon_profile(*u);
  if (const Group* g = group_of(*u)) who->group = {{"name", g->name}, {"code", g->short_code}};
  for (const Moderation& m : store.moderations) {
    if (m.source_id != u->id) continue;
    if (m.type == "block") who->blocked.push_back(m.target_id);
    if (m.type == "mute") who->muted.push_back(m.target_id);
  }
  return who;
}

json Context::friend_event(const User& u) const {
  const json who = views.user(u);
  json out{{"userId", u.id}, {"user", who}};
  if (who["state"] != "online") return out;
  const std::string location = who["location"];
  const auto p = presence.find(u.id);
  const Content* w = p == presence.end() ? nullptr : store.worlds.find(p->second.world_id);
  const InstanceName n(location);
  out["location"] = location;
  out["worldId"] = who["worldId"];
  out["canRequestInvite"] =
      is_world_id(location) && (n.kind != InstanceName::Kind::invite || n.can_request_invite);
  out["world"] = w ? views.world(*w, false) : json::object();
  return out;
}

void Context::set_presence(const User& u, const std::optional<std::string>& location,
                           bool website) {
  const auto [it, fresh] = presence.try_emplace(u.id);
  Presence& p = it->second;
  const std::string before = p.location();
  const bool played = p.in_game;
  p.user_id = u.id;
  p.seen = now_ms();
  if (!website) {
    p.in_game = true;
    p.seen_in_game = p.seen;
  }
  if (location) {
    const bool in_world = is_world_id(*location);
    const auto at = location->find(':');
    p.world_id = in_world ? location->substr(0, at) : "";
    p.instance_id = in_world && at != std::string::npos ? location->substr(at + 1) : "";
  }
  if (fresh || played != p.in_game) {
    tell_friends(u, p.in_game ? "friend-online" : "friend-active", friend_event(u));
  } else if (before != p.location()) {
    tell_friends(u, "friend-location", friend_event(u));
  }
}

void Context::go_offline(const std::string& id) {
  if (!presence.erase(id)) return;
  if (const User* u = store.users.find(id)) tell_friends(*u, "friend-offline", {{"userId", id}});
}

// Handles games that closed while the website is still open, and users who are gone entirely.
void Context::sweep_presence() {
  const std::int64_t now = now_ms();
  std::vector<std::string> gone, only_website;

  // Each minute in game counts towards the trust rank.
  static std::int64_t counted = now;
  if (now - counted >= 60'000) {
    counted = now;
    for (const auto& [id, p] : presence) {
      const auto* found = p.in_game ? store.users.find(id) : nullptr;
      if (!found) continue;
      auto u = *found;
      const auto ranks = [](const auto& tags) {
        return std::ranges::count_if(
            tags, [](const std::string& t) { return t.starts_with("system_trust_"); });
      };
      const auto had = ranks(u.tags);
      long minutes = 0;
      std::erase_if(u.tags, [&](const std::string& t) {
        if (t.starts_with("nebula_minutes:")) {
          minutes = std::stol(t.substr(15));
          return true;
        }
        return t.starts_with("system_trust_");
      });
      ++minutes;
      u.tags.emplace_back("nebula_minutes:" + std::to_string(minutes));
      if (minutes >= 24 * 60) u.tags.emplace_back("system_trust_basic");     // New User
      if (minutes >= 100 * 60) u.tags.emplace_back("system_trust_known");    // User
      if (minutes >= 250 * 60) u.tags.emplace_back("system_trust_trusted");  // Known User
      if (minutes >= 500 * 60) u.tags.emplace_back("system_trust_veteran");  // Trusted User
      const auto& saved = store.save(std::move(u));
      if (ranks(saved.tags) != had) {
        pipeline.send(id, "user-update", {{"userId", id}, {"user", views.current_user(saved)}});
        tell_friends(saved, "friend-update", {{"userId", id}, {"user", views.user(saved)}});
      }
    }
  }
  for (auto& [id, p] : presence) {
    const bool live = pipeline.in_game(id);
    if (live) p.had_pipeline = true;
    if (p.in_game && !live &&
        now - p.seen_in_game > (p.had_pipeline ? kPipelineGoneMs : kQuietMs)) {
      p.in_game = p.had_pipeline = false;
      p.world_id.clear();
      p.instance_id.clear();
      (pipeline.connected(id) || now - p.seen < 30'000 ? only_website : gone).push_back(id);
    } else if (!p.in_game && !pipeline.connected(id) && now - p.seen > kQuietMs) {
      gone.push_back(id);
    }
  }
  for (const auto& id : only_website) {
    if (const User* u = store.users.find(id)) tell_friends(*u, "friend-active", friend_event(*u));
  }
  for (const auto& id : gone) go_offline(id);
}

std::size_t Context::players() const {
  return static_cast<std::size_t>(
      std::ranges::count_if(presence, [](const auto& p) { return p.second.in_game; }));
}

json Context::view(const Notification& n) {
  return {{"id", n.id},
          {"type", n.type},
          {"senderUserId", n.sender_id},
          {"senderUsername", n.sender_name},
          {"message", n.message},
          {"details", n.details},
          {"seen", n.seen},
          {"created_at", n.created}};
}

json Context::notify(const User& from, const User& to, std::string_view type,
                     std::string_view message, const json& details) {
  const json given = details.is_object() ? details : json::object();
  const Notification& n = store.save(Notification{
      new_id("not"), std::string(type), from.id, from.display_name, to.id, cut(message, 256),
      given.dump(-1, ' ', false, json::error_handler_t::replace), iso_time(), false});
  const json shown = view(n);
  // `details` is an object on live connections and text in the REST API. The game relies on both.
  json live = shown;
  live.erase("seen");
  live["receiverUserId"] = to.id;
  live["details"] = given;
  pipeline.send(to.id, "notification", live);
  kLog.info("{}: {}", type,
            pipeline.in_game(to.id)     ? "sent to their game"
            : pipeline.connected(to.id) ? "sent to their website only"
                                        : "saved; they have no live connection");
  return shown;
}

void Context::tell_friends(const User& u, std::string_view type, const json& content) {
  for (const auto& id : store.friends(u.id)) pipeline.send(id, type, content);
}

json Context::profile_changed(const User& u) {
  const json self = views.current_user(u);
  pipeline.send(u.id, "user-update", {{"userId", u.id}, {"user", self}});
  tell_friends(u, "friend-update", {{"userId", u.id}, {"user", views.user(u)}});
  return self;
}

std::pair<std::size_t, std::size_t> Context::page_range(const Query& q) {
  const auto n = parse_int(q.get("n")).value_or(0);
  return {static_cast<std::size_t>(parse_int(q.get("offset")).value_or(0)),
          static_cast<std::size_t>(n ? std::min<std::int64_t>(n, 100) : 60)};
}

}  // namespace nebula::api
