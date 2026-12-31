// SPDX-License-Identifier: GPL-3.0-only
// Sign-in, sign-out and registration.
#include <algorithm>
#include <fstream>
#include <sstream>
#include <map>
#include <vector>

#include "api/context.h"
#include "base/crypto.h"
#include "base/limits.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr const char* kNotStaff = "Only moderators and admins can run bots on this server";
constexpr std::int64_t kHour = 3600'000;

struct Credentials {
  std::string name, password;
};

/// Basic authentication. The game percent-encodes both parts first.
std::optional<Credentials> basic(const Request& r) {
  const std::string_view h = r.header("authorization");
  if (h.size() < 7 || lower(h.substr(0, 6)) != "basic ") return std::nullopt;
  const Buffer decoded = base64_decode(trim(h.substr(6)));
  const std::string_view text = as_text(decoded);
  const auto at = text.find(':');
  if (at == std::string_view::npos) return std::nullopt;
  return Credentials{url_decode(text.substr(0, at)), url_decode(text.substr(at + 1))};
}

/// Behind Cloudflare the visitor is in cf-connecting-ip. Behind another proxy it is the last
/// x-forwarded-for entry, because a visitor can forge earlier ones.
std::string forwarded_for(const Request& r) {
  if (const auto ip = r.header("cf-connecting-ip"); !ip.empty()) return std::string(ip);
  const auto list = split(r.header("x-forwarded-for"), ',');
  return std::string(trim(list.back()));
}

bool is_bot(const Request& r) {
  return r.header("x-client-version") == "nebula-bots";
}

/// A request from this machine without a proxy or a public domain: the owner testing locally.
bool at_home(const Context& x, const Request& r) {
  return r.loopback && forwarded_for(r).empty() && x.config.public_domain.empty();
}

/// Only staff can run bots. A bot presents either the server's bot key or the session of the
/// moderator or admin it belongs to. Returns the owner's user id, "key", "local", or nothing.
std::string bot_runner(Context& x, const Request& r) {
  if (same(r.header("x-nebula-key"), x.bot_key)) return "key";
  const User* owner = x.user_of(r.header("x-nebula-owner"));
  if (owner && !owner->ban && owner->staff()) return owner->id;
  return at_home(x, r) ? "local" : "";
}

std::string address_of(const Request& r) {
  return limits::client_ip(r.address, r.header("x-forwarded-for"), r.header("cf-connecting-ip"));
}

std::string hardware_of(const Request& r) {
  std::string mac(r.header("x-macaddress").substr(0, 128));
  std::erase_if(mac, [](unsigned char c) { return c <= ' '; });
  return mac.empty() || mac == "unknown" ? "-" : mac;
}

/// <data>/accounts_by_device.txt: one "user-id address hardware" per line. Deleted accounts
/// no longer count.
bool has_account(Context& x, const std::string& address, const std::string& hardware) {
  std::ifstream in(x.config.data_dir / "accounts_by_device.txt");
  for (std::string line; std::getline(in, line);) {
    std::istringstream fields(line);
    std::string id, ip, mac;
    if (!(fields >> id >> ip >> mac) || !x.store.users.find(id)) continue;
    if (ip == address || (hardware != "-" && mac == hardware)) return true;
  }
  return false;
}

/// Called on every password sign-in and registration of a person (not a bot).
void note_device(Context& x, const Request& r, const User& u) {
  const std::string address = address_of(r);
  if (address.empty()) return;
  if (u.role == Role::admin) limits::remember_admin(x.config.data_dir, address, u.id);
  if (limits::is_high(x.config.data_dir, address)) return;
  const std::string line = u.id + " " + address + " " + hardware_of(r);
  const auto file = x.config.data_dir / "accounts_by_device.txt";
  std::ifstream in(file);
  for (std::string old; std::getline(in, old);) {
    if (old == line) return;
  }
  std::ofstream(file, std::ios::app) << line << '\n';
}

}  // namespace

void add_auth_routes(Router& router, Context& context) {
  Context& x = context;

  router.on("GET", "/auth/exists", Access::open, [&x](Request& r) {
    const std::string wanted =
        lower(r.query.has("username") ? r.query.get("username") : r.query.get("displayName"));
    const User* u = x.store.find_user(wanted);
    return json{{"userExists", u && u->id != r.query.get("excludeUserId")}};
  });

  router.on("GET", "/auth", Access::member,
            [](Request& r) { return json{{"ok", true}, {"token", r.token}}; });

  router.on_async("GET", "/auth/user", Access::open, [&x](Request& r) -> Task<Response> {
    const auto given = basic(r);
    if (!given) {
      // The client mod sends x-nebula-out to show its account list first.
      if (!r.me || r.has_header("x-nebula-out")) fail(401, "Missing Credentials");
      co_return x.views.current_user(*r.me);
    }
    User* u = co_await x.check_credentials(given->name, given->password);
    if (!u) fail(401, "Invalid Username/Email or Password");
    if (u->ban) fail(403, Context::banned_text(*u));
    std::string owner;
    if (is_bot(r)) {
      owner = bot_runner(x, r);
      if (owner.empty()) fail(403, kNotStaff);
    }
    if (u->bot_owner != owner) {
      u->bot_owner = owner;
      x.store.save(*u);
    }
    Response out(x.views.current_user(*u));
    x.start_session(r, out, *u, given->password);
    if (!is_bot(r)) note_device(x, r, *u);
    co_return out;
  });

  router.on("POST", "/auth/steam", Access::open, [&x](Request& r) {
    const User* u = x.config.steam_user.empty() ? nullptr : x.store.find_user(x.config.steam_user);
    if (!u || u->ban) fail(401, "Steam sign-in is off on this server");
    Response out(x.views.current_user(*u));
    x.start_session(r, out, *u);
    return out;
  });

  router.on("PUT", "/logout", Access::member, [&x](Request& r) {
    const std::string id = r.me->id;
    if (const Session* s = x.session(r.token)) x.store.erase(*s);
    x.go_offline(id);
    return success("Ok!");
  });

  const auto attempts = std::make_shared<std::map<std::string, std::vector<std::int64_t>>>();
  router.on_async(
      "POST", "/auth/register", Access::open, [&x, attempts](Request& r) -> Task<Response> {
        const bool bot = is_bot(r) || r.has_header("x-nebula-owner");
        const std::string owner = bot ? bot_runner(x, r) : "";
        if (bot && owner.empty()) fail(403, kNotStaff);
        const bool trusted = same(r.header("x-nebula-key"), x.bot_key) || (bot && owner != "local");
        if (!x.config.allow_registration && !trusted) {
          fail(403, "Registration is closed on this server");
        }
        const std::string address = address_of(r);
        const std::string from = address.empty() ? r.address : address;
        const bool high = !address.empty() && limits::is_high(x.config.data_dir, address);
        const bool one_only = !trusted && !bot && !high && !address.empty();
        constexpr const char* kOneEach = "You already have an account. Only one is allowed";
        if (one_only && has_account(x, address, hardware_of(r))) fail(403, kOneEach);
        const std::int64_t now = now_ms();
        std::erase_if(*attempts, [&](auto& entry) {
          std::erase_if(entry.second, [&](std::int64_t t) { return now - t > kHour; });
          return entry.second.empty();
        });
        if (!trusted && !at_home(x, r) &&
            std::ssize((*attempts)[from]) >=
                (high ? limits::kHighRegistrations : x.config.registrations_per_hour)) {
          fail(429, "Too many registrations from here, try later");
        }
        const std::string name =
            r.text("username").empty() ? r.text("displayName") : r.text("username");
        Store::check_name(name);
        if (x.store.find_user(name)) fail(400, "That name is taken");
        if (!trusted) (*attempts)[from].push_back(now);
        const auto [salt, hash] = co_await x.new_password(r.text("password"));
        // Again: another registration can have finished while this password was hashed.
        if (one_only && has_account(x, address, hardware_of(r))) fail(403, kOneEach);
        User& u = x.store.add_user(name, salt, hash);
        if (bot) {
          u.bot_owner = owner;
          x.store.save(u);
        }
        Response out(x.views.current_user(u));
        x.start_session(r, out, u);
        if (!bot) note_device(x, r, u);
        co_return out;
      });

  // Two-factor sign-in is not implemented, so a signed-in client that asks is already verified.
  router.on("POST", "/auth/twofactorauth/:kind/verify", Access::member,
            [](Request&) { return json{{"verified", true}}; });
  router.on("GET", "/auth/permissions", Access::member, [](Request&) { return json::array(); });
  router.on("GET", "/permissions", Access::member, [](Request&) { return json::array(); });
}

}  // namespace nebula::api
