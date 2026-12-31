// SPDX-License-Identifier: GPL-3.0-only
#include "photon/plugin_bridge.h"

#include <utility>

#include "base/text.h"
#include "photon/game_server.h"
#include "photon/staff.h"

namespace nebula::photon {

Player PluginBridge::player(const Client& c) {
  Player p;
  p.id = c.peer.id();
  p.mod = !c.mod_version.empty();
  p.bot = c.bot;
  p.role = "user";
  if (c.actor) p.actor = c.actor->number;
  if (c.room) p.room = c.room->id;
  if (c.session) {
    p.user_id = c.session->user_id;
    p.version = GameVersion::label(c.session->version);
    if (const auto& who = c.session->identity) {
      p.name = who->display_name;
      p.role = who->role;
    }
  }
  return p;
}

RoomInfo PluginBridge::info(const Room& room) {
  return {room.id,     room.name,     room.present().size(), room.max_players(),
          room.open(), room.visible()};
}

std::shared_ptr<Client> PluginBridge::find(std::uint32_t id) const {
  for (auto& c : server_.clients()) {
    if (c->peer.id() == id && c->session) return c;
  }
  return nullptr;
}

Plugin::Refusal PluginBridge::sign_in(const Client& c) {
  return list_.size() ? list_.sign_in(player(c)) : std::nullopt;
}
Plugin::Refusal PluginBridge::join(const Client& c, const std::string& name, const Room* room) {
  if (!list_.size()) return {};
  RoomInfo r;
  if (room) {
    r = info(*room);
  } else {
    r.name = name;
  }
  return list_.join(player(c), r);
}
void PluginBridge::joined(const Client& c) {
  if (list_.size() && c.room) list_.joined(player(c), info(*c.room));
}
void PluginBridge::mod(const Client& c) {
  if (list_.size() && c.room) list_.mod(player(c), info(*c.room));
}
void PluginBridge::leave(const Client& c, const Room& room, const Actor& a) {
  if (!list_.size()) return;
  Player p = player(c);
  p.actor = a.number;
  p.room = room.id;
  list_.leave(p, info(room));
}
void PluginBridge::disconnect(const Client& c) {
  if (list_.size() && c.session) list_.disconnect(player(c));
}
void PluginBridge::room_open(const Room& room) {
  if (list_.size()) list_.room_open(info(room));
}
void PluginBridge::room_close(const Room& room) {
  if (list_.size()) list_.room_close(info(room));
}
bool PluginBridge::event(const Client& c, const Event& e) {
  return list_.event(player(c), e);
}
Plugin::Refusal PluginBridge::staff(const Client& c, std::string_view command) {
  return list_.size() ? list_.staff(player(c), command) : std::nullopt;
}
bool PluginBridge::call(const Client& c, std::string_view what, const nlohmann::json& data) {
  return list_.size() && list_.call(player(c), what, data);
}

const std::string& PluginBridge::name() const {
  return server_.config_.server_name;
}
std::vector<RoomInfo> PluginBridge::rooms() const {
  std::vector<RoomInfo> out;
  out.reserve(server_.rooms_.size());
  for (const auto& room : server_.rooms_) out.push_back(info(*room));
  return out;
}
std::vector<Player> PluginBridge::players(std::uint32_t room) const {
  std::vector<Player> out;
  for (const auto& r : server_.rooms_) {
    if (room && r->id != room) continue;
    for (const auto& a : r->present()) out.push_back(player(GameServer::client_of(*a)));
  }
  return out;
}

bool PluginBridge::notice(std::uint32_t id, std::string_view text) {
  return call(id, "nb.notice", {{"by", name()}, {"text", one_line(text, 200)}});
}
bool PluginBridge::call(std::uint32_t id, std::string_view what, const nlohmann::json& data) {
  const auto c = find(id);
  return c && server_.staff_->tell(*c, what, data);
}
bool PluginBridge::send(std::uint32_t id, std::uint8_t code, Bytes value) {
  Value::read(value);  // throws if it is not a single valid value
  const auto c = find(id);
  if (!c || !c->room) return false;
  server_.send(*c, GameServer::event_message(code, value, 0));
  return true;
}
bool PluginBridge::kick(std::uint32_t id, std::string_view reason) {
  const auto c = find(id);
  if (!c) return false;
  server_.dismiss(*c, one_line(reason, 200));
  return true;
}
bool PluginBridge::silence(std::uint32_t id, bool on) {
  const auto c = find(id);
  if (!c || !c->actor) return false;
  c->actor->silenced = on;
  return true;
}
std::string PluginBridge::secret(std::string_view name) {
  return stored_secret(server_.config_.data_dir, name);
}
void PluginBridge::after(std::chrono::milliseconds delay, std::function<void()> then) {
  server_.after(delay, list_.bind(std::move(then)));
}

}  // namespace nebula::photon
