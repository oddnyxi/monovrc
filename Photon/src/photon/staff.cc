// SPDX-License-Identifier: GPL-3.0-only
#include "photon/staff.h"

#include <algorithm>
#include <bit>
#include <format>

#include "base/log.h"
#include "base/text.h"
#include "photon/game_server.h"
#include "photon/plugin_bridge.h"

namespace nebula::photon {
namespace {

constexpr Log kLog{"photon"};
constexpr std::size_t kMaxCall = 4096;
constexpr double kCallsPerSecond = 12, kCallBurst = 30;

int rank(std::string_view role) {
  return role == "admin" ? 2 : role == "moderator" ? 1 : 0;
}

struct StaffCommand {
  std::string_view name;
  int rank;
  bool targeted;
};
constexpr StaffCommand kCommands[] = {
    {"notice", 1, false}, {"everyone", 2, false}, {"warn", 1, true},  {"kick", 1, true},
    {"freeze", 1, true},  {"thaw", 1, true},      {"bring", 1, true}, {"respawn", 1, true},
    {"mute", 1, true},    {"unmute", 1, true}, {"warp", 1, true},  {"logout", 1, true}, {"gain", 1, true},
    {"ban", 1, true}};

std::string text_of(const nlohmann::json& v, const char* key) {
  if (!v.is_object()) return {};
  const auto it = v.find(key);
  if (it == v.end() || it->is_null()) return {};
  return it->is_string() ? it->get<std::string>() : it->dump();
}

bool call_name_ok(std::string_view s) {
  if (s.empty() || s.size() > 32 || s[0] < 'a' || s[0] > 'z' || s.starts_with("nb.")) return false;
  return std::ranges::all_of(s, [](char c) {
    return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-';
  });
}

}  // namespace

std::string Staff::role(const Client& c) {
  return c.session && c.session->identity ? c.session->identity->role : "user";
}
std::string Staff::name(const Client& c) {
  const bool known = c.session && c.session->identity && !c.session->identity->display_name.empty();
  return known ? c.session->identity->display_name : "Someone";
}
std::string Staff::picture(const Client& c) {
  return c.session && c.session->identity ? c.session->identity->icon : "";
}

Staff::json Staff::card(const Actor& a) {
  const Client& c = *a.peer->client;
  json card{{"nr", a.number}, {"v", c.mod_version}, {"role", role(c)}, {"icon", picture(c)}};
  if (c.bot) card["bot"] = 1;
  if (c.session->identity && !c.session->identity->group.is_null()) {
    card["group"] = c.session->identity->group;
  }
  if (a.plate) card["plate"] = {{"line", a.plate->line}, {"color", a.plate->color}};
  return card;
}

bool Staff::allowed(Client& c) const {
  const double now = server_.clock();
  c.calls_left = std::min(kCallBurst, c.calls_left + (now - c.calls_at) / 1000 * kCallsPerSecond);
  c.calls_at = now;
  if (c.calls_left < 1) return false;
  --c.calls_left;
  return true;
}

void Staff::send(Client& to, std::string_view name, json data, const Actor* from) {
  json call{{"n", name}, {"d", std::move(data)}};
  if (from) {
    call["from"] = from->number;
    call["role"] = role(*from->peer->client);
  }
  Writer w;
  w.string(call.dump(-1, ' ', false, json::error_handler_t::replace));
  server_.send(to, GameServer::event_message(ev::kNebula, w.data(), from ? from->number : 0));
}

bool Staff::tell(Client& to, std::string_view name, const json& data) {
  if (!to.room || to.mod_version.empty()) return false;
  send(to, name, data);
  return true;
}

void Staff::say(Client& to, std::string text) {
  send(to, "nb.reply", {{"text", std::move(text)}});
}

void Staff::show(const Room& room, const Actor& a) {
  if (!a.peer || a.peer->client->mod_version.empty()) return;
  for (const auto& other : room.present()) {
    Client& c = *other->peer->client;
    if (other.get() != &a && !c.mod_version.empty()) send(c, "nb.here", card(a));
  }
}

void Staff::received(Client& c, const Value* data) {
  if (!c.room || !data) return;
  const auto text = data->string();
  if (!text || text->size() > kMaxCall || !allowed(c)) return;
  const json call = json::parse(*text, nullptr, false);
  if (!call.is_object()) return;
  const std::string what = text_of(call, "n");
  if (!call_name_ok(what)) return;
  const json body = call.value("d", json());

  if (what == "hello") return hello(c, body);
  if (c.mod_version.empty()) return;
  if (what == "staff") return command(c, body);
  if (what == "repeat") {
    if (!c.bot || !body.is_object()) return;
    const auto who = body.find("who");
    c.repeats = who != body.end() && who->is_number_integer() ? who->get<std::int32_t>() : 0;
    c.hears = text_of(body, "hear") == "1" || text_of(body, "hear") == "true";
    return;
  }
  if (what == "plate") {
    const std::string color = lower(text_of(body, "color"));
    c.actor->plate =
        Plate{one_line(text_of(body, "line"), 48), color.size() == 6 && is_hex(color) ? color : ""};
    return show(*c.room, *c.actor);
  }

  if (server_.plugins_->call(c, what, body)) return;

  const json to = call.value("to", json());
  for (const auto& other : c.room->present()) {
    Client& o = *other->peer->client;
    if (other == c.actor || o.mod_version.empty()) continue;
    if (to.is_array() &&
        !std::ranges::any_of(to, [&](const json& n) { return n == other->number; })) {
      continue;
    }
    // A player who blocked the sender does not receive calls from them either.
    const auto& who = o.session->identity;
    if (who && std::ranges::contains(who->blocked, c.actor->user_id)) continue;
    send(o, what, body, c.actor.get());
  }
}

void Staff::hello(Client& c, const json& data) {
  const bool first = c.mod_version.empty();
  const std::string version = one_line(text_of(data, "v"), 16);
  c.mod_version = version.empty() ? "?" : version;
  c.bot = text_of(data, "bot") == "1" || text_of(data, "bot") == "true";

  json people = json::array();
  for (const auto& other : c.room->present()) {
    if (other != c.actor && !other->peer->client->mod_version.empty())
      people.push_back(card(*other));
  }
  send(c, "nb.room", {{"you", role(c)}, {"people", std::move(people)}});
  if (!first) return;
  if (const auto n = c.bot ? 0 : server_.people_in_other_versions(*c.room)) {
    send(c, "nb.notice",
         {{"by", server_.config_.server_name},
          {"text", std::format("{} in this world with another version of the game, so you can't "
                               "see each other",
                               n == 1 ? "One person is" : std::format("{} people are", n))}});
  }
  show(*c.room, *c.actor);
  server_.plugins_->mod(c);
}

void Staff::command(Client& c, const json& data) {
  const std::string what = text_of(data, "do");
  const auto rule = std::ranges::find(kCommands, what, &StaffCommand::name);
  if (rule == std::end(kCommands)) return say(c, "This server doesn't know that command");
  const int mine = rank(role(c));
  if (mine < rule->rank) {
    kLog.info("staff command refused: actor {}", c.actor->number);
    return say(c, rule->rank == 2 ? "Only admins can do that" : "Only staff can do that");
  }
  if (const auto why = server_.plugins_->staff(c, what)) return say(c, *why);
  const std::string text = one_line(text_of(data, "text"), 200);
  const std::string by = name(c);

  if (!rule->targeted) {
    if (text.empty()) return say(c, "Write something first");
    if (what == "notice") {
      for (const auto& a : c.room->present()) {
        if (!a->peer->client->mod_version.empty()) {
          send(*a->peer->client, "nb.notice", {{"by", by}, {"text", text}});
        }
      }
      return;
    }
    for (const auto& other : server_.clients()) {
      if (other->actor && !other->mod_version.empty()) {
        send(*other, "nb.notice", {{"by", by}, {"text", text}, {"all", true}});
      }
    }
    return;
  }

  const auto target =
      c.room->find(static_cast<std::int32_t>(parse_int(text_of(data, "target")).value_or(0)));
  if (!target || !target->peer) return say(c, "They already left");
  if (target == c.actor) return say(c, "That's you");
  Client& them = *target->peer->client;
  const std::string who = name(them);
  if (rank(role(them)) >= mine) {
    return say(c, std::format("{} has the same rank as you or a higher one", who));
  }
  kLog.info("staff command {}: actor {} -> actor {}", rule->name, c.actor->number, target->number);

  if (what == "kick") {
    server_.dismiss(them, std::format("{} removed you from this world{}{}", by,
                                      text.empty() ? "" : ": ", text));
    return say(c, who + " was removed");
  }
  if (what == "logout") {
    // Event 2. The mod also ends their sessions through the API.
    server_.dismiss(them, std::format("{} signed you out", by));
    return say(c, who + " was signed out");
  }
  if (what == "ban") {
    // Event 2 drops them at once and says why. The ban itself is saved through the API.
    server_.dismiss(them, std::format("{} banned you{}{}", by, text.empty() ? "" : ": ", text));
    return say(c, who + " was banned");
  }
  if (what == "mute" || what == "unmute") {
    target->silenced = what == "mute";
    if (!them.mod_version.empty()) {
      say(them, target->silenced ? by + " muted you in this world" : "People can hear you again");
    }
    return say(c, target->silenced ? std::format("Nobody hears {} here now", who)
                                   : who + " can be heard again");
  }
  // The game's own executive actions (Event 33), so the target needs no mod. Key 0 is the type and
  // key 1 the target. The other keys follow community notes and are not confirmed for this build.
  if (what == "bring" || what == "warp" || what == "gain") {
    Writer w;
    const auto begin = [&](std::size_t pairs, std::uint8_t type) {
      w.byte_dict(pairs).u8(0).byte(type).u8(1).int_(target->number);
    };
    if (what == "bring") {
      begin(3, 12);  // Teleport_User
      w.u8(3).int_(c.actor->number);
    } else if (what == "warp") {
      const auto colon = text.find(':');
      if (!text.starts_with("wrld_") || colon == std::string::npos) return say(c, "Bad instance");
      begin(4, 11);  // Warp_To_Instance
      w.u8(8).string(text.substr(0, colon)).u8(9).string(text.substr(colon + 1));
    } else {
      const auto db = parse_int(text);
      if (!db || *db < 0 || *db > 24) return say(c, "Bad volume");
      const auto bits = std::bit_cast<std::uint32_t>(static_cast<float>(*db));
      begin(3, 9);  // Mic_Volume_Adjust
      w.u8(3).u8(0x05);
      for (int i = 0; i < 4; ++i) w.u8(static_cast<std::uint8_t>(bits >> (8 * i)));
    }
    server_.server_event(them, ev::kExecutiveAction, w.data());
    return say(c, "Sent to " + who);
  }
  if (them.mod_version.empty() || them.bot) {
    return say(c, who + " doesn't run Nebula Loader, so only Kick and Mute work on them");
  }
  send(them, "nb." + what, {{"by", by}, {"text", text}}, c.actor.get());
  say(c, what == "warn"     ? "Warning sent"
         : what == "freeze" ? who + " can't move now"
         : what == "thaw"   ? who + " can move again"
                            : who + " was sent to the spawn");
}

}  // namespace nebula::photon
