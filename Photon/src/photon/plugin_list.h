// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <array>
#include <functional>
#include <map>
#include <memory>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <vector>

#include "photon/plugin.h"

namespace nebula::photon {

/// The enabled plugins. Passes every hook to each of them in turn and isolates the failures of one
/// from the others and from the server.
class PluginList {
 public:
  /// Failures before a plugin is switched off until the next start, unless it guards.
  static constexpr int kMaxFailures = 10;

  /// `wanted` is Config::plugins. Throws if it names a plugin that does not exist.
  PluginList(std::span<const PluginEntry> available,
             const std::map<std::string, nlohmann::json>& wanted);

  void start(PluginServer& server);
  void stop();
  std::size_t size() const { return plugins_.size(); }

  void tick();
  Plugin::Refusal sign_in(const Player& p);
  void disconnect(const Player& p);
  void room_open(const RoomInfo& r);
  void room_close(const RoomInfo& r);
  Plugin::Refusal join(const Player& p, const RoomInfo& r);
  void joined(const Player& p, const RoomInfo& r);
  void mod(const Player& p, const RoomInfo& r);
  void leave(const Player& p, const RoomInfo& r);
  bool wants(std::uint8_t code) const { return !listeners_[code].empty(); }
  bool event(const Player& p, const Event& e);
  Plugin::Refusal staff(const Player& p, std::string_view command);
  bool call(const Player& p, std::string_view what, const nlohmann::json& data);

  /// Makes `then` count as a hook of the plugin that is currently running.
  std::function<void()> bind(std::function<void()> then);

 private:
  struct Loaded {
    std::string name;
    nlohmann::json settings;
    std::unique_ptr<Plugin> plugin;
    int failures = 0;
    bool off = false;
  };

  /// False if the hook threw and the plugin guards.
  bool run(Loaded& l, std::string_view hook, const std::function<void()>& what);
  Plugin::Refusal ask(std::string_view hook, const std::function<Plugin::Refusal(Plugin&)>& what);
  void each(std::string_view hook, const std::function<void(Plugin&)>& what);
  void failed(Loaded& l, std::string_view hook, std::string_view why);

  std::vector<std::unique_ptr<Loaded>> plugins_;  // sorted by name
  std::array<std::vector<Loaded*>, 256> listeners_;
  Loaded* running_ = nullptr;
  bool started_ = false;
};

}  // namespace nebula::photon
