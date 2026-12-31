// SPDX-License-Identifier: GPL-3.0-only
// Refuses sign-in to everyone but staff and shows the configured text. Players who are already
// connected are not affected, but enabling the plugin takes a restart, which disconnects them.
//
//   "maintenance": { "text": "Back at eight." }
#include <string>

#include "photon/plugin.h"

namespace nebula::plugins {
namespace {

using namespace photon;

class Maintenance final : public Plugin {
 public:
  void on_start(PluginServer&, const nlohmann::json& settings) override {
    only_settings(settings, {"text"});
    text_ = settings.value("text", text_);
  }

  Refusal on_sign_in(const Player& player) override {
    if (player.staff()) return {};
    return text_;
  }

 private:
  std::string text_ = "The server is closed for maintenance.";
};

}  // namespace
}  // namespace nebula::plugins

NEBULA_PLUGIN(maintenance, "lets only staff in", Maintenance)
