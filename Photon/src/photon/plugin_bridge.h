// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <span>
#include <string>
#include <vector>

#include "photon/plugin_list.h"

namespace nebula::photon {

class Client;
class GameServer;
class Room;
struct Actor;

/// Connects the game server and its plugins: converts connections and rooms to plugin types, and
/// carries out what plugins request.
class PluginBridge final : public PluginServer {
 public:
  PluginBridge(GameServer& server, std::span<const PluginEntry> available,
               const std::map<std::string, nlohmann::json>& wanted)
      : server_(server), list_(available, wanted) {}

  void start() { list_.start(*this); }
  void stop() { list_.stop(); }

  // Events reported by the game server.
  void tick() { list_.tick(); }
  Plugin::Refusal sign_in(const Client& c);
  Plugin::Refusal join(const Client& c, const std::string& name, const Room* room);
  void joined(const Client& c);
  void mod(const Client& c);
  void leave(const Client& c, const Room& room, const Actor& a);
  void disconnect(const Client& c);
  void room_open(const Room& room);
  void room_close(const Room& room);
  bool wants(std::uint8_t code) const { return list_.wants(code); }
  bool event(const Client& c, const Event& e);
  Plugin::Refusal staff(const Client& c, std::string_view command);
  bool call(const Client& c, std::string_view what, const nlohmann::json& data);

  // PluginServer
  const std::string& name() const override;
  std::vector<RoomInfo> rooms() const override;
  std::vector<Player> players(std::uint32_t room) const override;
  bool notice(std::uint32_t player, std::string_view text) override;
  bool call(std::uint32_t player, std::string_view what, const nlohmann::json& data) override;
  bool send(std::uint32_t player, std::uint8_t code, Bytes value) override;
  bool kick(std::uint32_t player, std::string_view reason) override;
  bool silence(std::uint32_t player, bool on) override;
  std::string secret(std::string_view name) override;
  void after(std::chrono::milliseconds delay, std::function<void()> then) override;

 private:
  static Player player(const Client& c);
  static RoomInfo info(const Room& room);
  std::shared_ptr<Client> find(std::uint32_t player) const;

  GameServer& server_;
  PluginList list_;
};

}  // namespace nebula::photon
