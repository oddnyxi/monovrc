// SPDX-License-Identifier: GPL-3.0-only
// Greets players who run the client mod when they enter a world.
//
//   "welcome": { "text": "Welcome, {name}! {players} here now." }
#include <string>

#include "photon/plugin.h"

namespace nebula::plugins {
namespace {

using namespace photon;

void replace(std::string& text, std::string_view what, std::string_view with) {
  for (std::size_t at = 0; (at = text.find(what, at)) != std::string::npos; at += with.size()) {
    text.replace(at, what.size(), with);
  }
}

class Welcome final : public Plugin {
 public:
  void on_start(PluginServer& server, const nlohmann::json& settings) override {
    only_settings(settings, {"text"});
    server_ = &server;
    text_ = settings.value("text", text_);
  }

  // Not on_joined: the mod cannot show anything until it has reported in.
  void on_mod(const Player& player, const RoomInfo& room) override {
    if (player.bot) return;
    std::string text = text_;
    replace(text, "{server}", server_->name());
    replace(text, "{players}", std::to_string(room.players));
    replace(text, "{name}", player.name);  // last, so that a name cannot inject placeholders
    server_->notice(player.id, text);
  }

 private:
  PluginServer* server_ = nullptr;
  std::string text_ = "Welcome to {server}, {name}!";
};

}  // namespace
}  // namespace nebula::plugins

NEBULA_PLUGIN(welcome, "greets people when they enter a world", Welcome)
