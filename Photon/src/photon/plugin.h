// SPDX-License-Identifier: GPL-3.0-only
// The plugin interface. Photon/docs/PLUGINS.md explains how to write a plugin; Photon/plugins has
// examples.
//
// Every hook runs on the Photon thread, between two messages. A slow hook delays every player, so
// hooks must not access files or the network, and must not wait.
#pragma once

#include <chrono>
#include <cstdint>
#include <functional>
#include <initializer_list>
#include <memory>
#include <nlohmann/json.hpp>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

#include "photon/value.h"
#include "photon/writer.h"

namespace nebula::photon {

/// A snapshot of a connected player. It is not updated.
struct Player {
  std::uint32_t id = 0;    // connection id, as taken by PluginServer
  std::int32_t actor = 0;  // number in the room, 0 outside
  std::uint32_t room = 0;  // RoomInfo::id, 0 outside
  std::string user_id;     // usr_...
  std::string name;        // empty if sign-in checks are off
  std::string role;        // user, moderator or admin
  std::string version;     // human-readable game version
  bool mod = false;        // runs the client mod, so notice() and call() work
  bool bot = false;

  bool staff() const { return role == "moderator" || role == "admin"; }
};

struct RoomInfo {
  std::uint32_t id = 0;  // 0: about to be created
  std::string name;      // wrld_...:12345~...
  std::size_t players = 0;
  std::size_t max_players = 0;  // 0: no limit
  bool open = true;
  bool visible = true;
};

/// An event a player's game sent to others.
struct Event {
  std::uint8_t code = 0;
  const Value* data = nullptr;  // may be null; only valid during the hook
  bool reliable = true;
};

/// The server, as seen by a plugin. Functions that take a player's id return false if the player
/// has left or cannot be reached this way.
class PluginServer {
 public:
  virtual const std::string& name() const = 0;
  virtual std::vector<RoomInfo> rooms() const = 0;
  /// Everyone in a room, or in all rooms if none is given.
  virtual std::vector<Player> players(std::uint32_t room = 0) const = 0;

  /// Shows a line of text in the game. Requires the client mod.
  virtual bool notice(std::uint32_t player, std::string_view text) = 0;
  /// Calls a function of the client mod, see staff.h.
  virtual bool call(std::uint32_t player, std::string_view what, const nlohmann::json& data) = 0;
  /// Sends an event that comes from the server. `value` is one value made with a Writer.
  virtual bool send(std::uint32_t player, std::uint8_t code, Bytes value) = 0;
  /// Shows the reason, then disconnects the player half a second later.
  virtual bool kick(std::uint32_t player, std::string_view reason) = 0;
  /// Stops or resumes relaying the player's voice to the room.
  virtual bool silence(std::uint32_t player, bool on) = 0;
  /// A random secret kept in the data folder under this name and created on first use. Reads a
  /// file, so call it only in on_start.
  virtual std::string secret(std::string_view name) = 0;
  /// Runs a function later, on this same thread. Never runs after the server stopped.
  virtual void after(std::chrono::milliseconds delay, std::function<void()> then) = 0;

 protected:
  ~PluginServer() = default;
};

/// Base class of all plugins. A hook that throws has no effect, unless guards() is true.
class Plugin {
 public:
  /// Empty: allowed. Otherwise the text shown to the player.
  using Refusal = std::optional<std::string>;

  Plugin() = default;
  Plugin(const Plugin&) = delete;
  Plugin& operator=(const Plugin&) = delete;
  virtual ~Plugin() = default;

  /// True for plugins that enforce access. If one of their hooks throws, the request is refused,
  /// and they are never switched off for failing.
  virtual bool guards() const { return false; }

  /// Called before the server accepts connections. `settings` is this plugin's part of config.json,
  /// always an object. The only hook that stops the server by throwing, for invalid settings.
  virtual void on_start(PluginServer& /*server*/, const nlohmann::json& /*settings*/) {}
  virtual void on_stop() {}
  /// Called about once a second.
  virtual void on_tick() {}

  /// The API has confirmed the player. Called once per sign-in.
  virtual Refusal on_sign_in(const Player& /*player*/) { return {}; }
  /// The connection of a signed-in player ended. Called after on_leave.
  virtual void on_disconnect(const Player& /*player*/) {}

  virtual void on_room_open(const RoomInfo& /*room*/) {}
  virtual void on_room_close(const RoomInfo& /*room*/) {}

  /// Called before a player enters or re-enters a room.
  virtual Refusal on_join(const Player& /*player*/, const RoomInfo& /*room*/) { return {}; }
  /// The player is in the room and has been told about the others.
  virtual void on_joined(const Player& /*player*/, const RoomInfo& /*room*/) {}
  /// The player's client mod reported in, shortly after on_joined. notice() works from here on.
  virtual void on_mod(const Player& /*player*/, const RoomInfo& /*room*/) {}
  virtual void on_leave(const Player& /*player*/, const RoomInfo& /*room*/) {}

  /// The event codes to pass to on_event. Queried once, after on_start. Movement and voice arrive
  /// many times a second from every player, so request only what is needed.
  virtual std::vector<std::uint8_t> events() const { return {}; }
  /// Called after the guard and before the relay. False: nobody receives the event and it is not
  /// cached.
  virtual bool on_event(const Player& /*player*/, const Event& /*event*/) { return true; }

  /// A staff member is about to use a command, such as "kick". The role was already checked.
  virtual Refusal on_staff(const Player& /*player*/, std::string_view /*command*/) { return {}; }

  /// The client mod called something the server itself does not know. True: handled here and not
  /// relayed to the room.
  virtual bool on_call(const Player& /*player*/, std::string_view /*what*/,
                       const nlohmann::json& /*data*/) {
    return false;
  }

 protected:
  /// Throws for any setting not listed, so that typing errors are reported.
  static void only_settings(const nlohmann::json& settings,
                            std::initializer_list<std::string_view> known);
};

/// A built-in plugin.
struct PluginEntry {
  std::string_view name, summary;
  std::unique_ptr<Plugin> (*make)() = nullptr;
};

}  // namespace nebula::photon

/// Registers a plugin. Used once at the end of its file, outside any namespace. `name` is the name
/// of its folder and of its setting.
#define NEBULA_PLUGIN(name, summary, Class)                                                 \
  namespace nebula::plugins {                                                               \
  photon::PluginEntry plugin_##name() {                                                     \
    return {#name, summary,                                                                 \
            []() -> std::unique_ptr<photon::Plugin> { return std::make_unique<Class>(); }}; \
  }                                                                                         \
  }
