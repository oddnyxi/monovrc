// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <nlohmann/json.hpp>
#include <string>
#include <string_view>

#include "photon/room.h"
#include "photon/value.h"

namespace nebula::photon {

class Client;
class GameServer;

/// Nebula's own event (177): calls between players who run the client mod, and staff commands.
/// The data is one line of JSON: {"n": name, "d": anything, "to": [actor numbers]}. Players
/// without the mod never receive it. The server, not the sender, states who a call is from and
/// their role, and names that start with "nb." can only come from the server.
///
///   hello   {v, bot}             reports the client mod; answered with nb.room
///   plate   {line, color}        a line and a colour for the nameplate, kept for newcomers
///   repeat  {who, hear}          bots only: declares which player's voice the bot repeats
///   staff   {do, target, text}   checked and, where possible, carried out here
///   others  offered to the plugins, then relayed to the room, or to "to"
class Staff {
 public:
  explicit Staff(GameServer& server) : server_(server) {}

  void received(Client& c, const Value* data);
  /// Sends a player's card to the others after it changed (their picture).
  void show(const Room& room, const Actor& a);
  /// Calls a function of a player's client mod. False if they do not run it.
  bool tell(Client& to, std::string_view name, const nlohmann::json& data);
  static std::string picture(const Client& c);

 private:
  using json = nlohmann::json;

  static std::string role(const Client& c);
  static std::string name(const Client& c);
  static json card(const Actor& a);
  bool allowed(Client& c) const;
  void send(Client& to, std::string_view name, json data, const Actor* from = nullptr);
  void say(Client& to, std::string text);
  void hello(Client& c, const json& data);
  void command(Client& c, const json& data);

  GameServer& server_;
};

}  // namespace nebula::photon
