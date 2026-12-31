// SPDX-License-Identifier: GPL-3.0-only
#include "photon/plugin_list.h"

#include <algorithm>
#include <exception>
#include <format>
#include <stdexcept>
#include <typeinfo>
#include <utility>

#include "base/log.h"

namespace nebula::photon {
namespace {
constexpr Log kLog{"plugins"};
constexpr const char* kCheckFailed = "The server couldn't check this. Try again in a moment";
}  // namespace

void Plugin::only_settings(const nlohmann::json& settings,
                           std::initializer_list<std::string_view> known) {
  for (const auto& [key, value] : settings.items()) {
    if (!std::ranges::contains(known, std::string_view(key))) {
      throw std::runtime_error(std::format("unknown setting {}", key));
    }
  }
}

PluginList::PluginList(std::span<const PluginEntry> available,
                       const std::map<std::string, nlohmann::json>& wanted) {
  for (const auto& [name, settings] : wanted) {
    const auto entry = std::ranges::find(available, std::string_view(name), &PluginEntry::name);
    if (entry == available.end()) {
      throw std::runtime_error(
          std::format("config.json switches on the plugin {}, which this program doesn't have. "
                      "\"nebulad plugins\" lists those it has",
                      name));
    }
    auto l = std::make_unique<Loaded>();
    l->name = name;
    l->settings = settings;
    l->plugin = entry->make();
    plugins_.push_back(std::move(l));
  }
}

void PluginList::start(PluginServer& server) {
  started_ = true;
  for (const auto& l : plugins_) {
    Loaded* const before = std::exchange(running_, l.get());
    try {
      l->plugin->on_start(server, l->settings);
      for (const std::uint8_t code : l->plugin->events()) {
        auto& list = listeners_[code];
        if (!std::ranges::contains(list, l.get())) list.push_back(l.get());
      }
    } catch (const std::exception& e) {
      running_ = before;
      throw std::runtime_error(std::format("The plugin {} can't start: {}", l->name, e.what()));
    }
    running_ = before;
    kLog.info("{} is on", l->name);
  }
}

void PluginList::stop() {
  if (!std::exchange(started_, false)) return;
  each("on_stop", [](Plugin& p) { p.on_stop(); });
}

// An exception from a plugin may contain player text, so only its type is logged.
void PluginList::failed(Loaded& l, std::string_view hook, std::string_view why) {
  kLog.info("{}: {} failed ({})", l.name, hook, why);
  if (++l.failures < kMaxFailures || l.off || l.plugin->guards()) return;
  l.off = true;
  kLog.info("{} failed {} times and is off until the next start", l.name, l.failures);
}

bool PluginList::run(Loaded& l, std::string_view hook, const std::function<void()>& what) {
  if (l.off) return true;
  bool threw = true;
  Loaded* const before = std::exchange(running_, &l);
  try {
    what();
    threw = false;
  } catch (const std::exception& e) {
    failed(l, hook, typeid(e).name());
  } catch (...) {
    failed(l, hook, "unknown");
  }
  running_ = before;
  return !threw || !l.plugin->guards();
}

void PluginList::each(std::string_view hook, const std::function<void(Plugin&)>& what) {
  for (const auto& l : plugins_) run(*l, hook, [&] { what(*l->plugin); });
}

std::function<void()> PluginList::bind(std::function<void()> then) {
  if (!running_) return then;
  return [this, l = running_, then = std::move(then)] { run(*l, "a delayed call", then); };
}

void PluginList::tick() {
  each("on_tick", [](Plugin& p) { p.on_tick(); });
}
void PluginList::disconnect(const Player& player) {
  each("on_disconnect", [&](Plugin& p) { p.on_disconnect(player); });
}
void PluginList::room_open(const RoomInfo& r) {
  each("on_room_open", [&](Plugin& p) { p.on_room_open(r); });
}
void PluginList::room_close(const RoomInfo& r) {
  each("on_room_close", [&](Plugin& p) { p.on_room_close(r); });
}
void PluginList::joined(const Player& player, const RoomInfo& r) {
  each("on_joined", [&](Plugin& p) { p.on_joined(player, r); });
}
void PluginList::mod(const Player& player, const RoomInfo& r) {
  each("on_mod", [&](Plugin& p) { p.on_mod(player, r); });
}
void PluginList::leave(const Player& player, const RoomInfo& r) {
  each("on_leave", [&](Plugin& p) { p.on_leave(player, r); });
}

// The first refusal decides; the remaining plugins are not asked.
Plugin::Refusal PluginList::ask(std::string_view hook,
                                const std::function<Plugin::Refusal(Plugin&)>& what) {
  for (const auto& l : plugins_) {
    Plugin::Refusal no;
    if (!run(*l, hook, [&] { no = what(*l->plugin); })) return kCheckFailed;
    if (no) return no;
  }
  return {};
}
Plugin::Refusal PluginList::sign_in(const Player& player) {
  return ask("on_sign_in", [&](Plugin& p) { return p.on_sign_in(player); });
}
Plugin::Refusal PluginList::join(const Player& player, const RoomInfo& r) {
  return ask("on_join", [&](Plugin& p) { return p.on_join(player, r); });
}
Plugin::Refusal PluginList::staff(const Player& player, std::string_view command) {
  return ask("on_staff", [&](Plugin& p) { return p.on_staff(player, command); });
}
bool PluginList::event(const Player& player, const Event& e) {
  bool pass = true;
  for (Loaded* l : listeners_[e.code]) {
    if (!run(*l, "on_event", [&] { pass = l->plugin->on_event(player, e); })) pass = false;
    if (!pass) break;
  }
  return pass;
}
bool PluginList::call(const Player& player, std::string_view what, const nlohmann::json& data) {
  bool handled = false;
  for (const auto& l : plugins_) {
    if (!run(*l, "on_call", [&] { handled = l->plugin->on_call(player, what, data); })) {
      handled = true;
    }
    if (handled) break;
  }
  return handled;
}

}  // namespace nebula::photon
