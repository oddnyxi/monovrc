// SPDX-License-Identifier: GPL-3.0-only
// Drops selected game events before they reach other players. Staff are exempt by default.
//
//   "event_filter": { "drop": [210], "staffToo": false }
#include <stdexcept>
#include <vector>

#include "photon/plugin.h"

namespace nebula::plugins {
namespace {

using namespace photon;

class EventFilter final : public Plugin {
 public:
  void on_start(PluginServer&, const nlohmann::json& settings) override {
    only_settings(settings, {"drop", "staffToo"});
    for (const int code : settings.value("drop", std::vector<int>{})) {
      if (code < 0 || code > 255) throw std::runtime_error("drop takes event codes, 0 to 255");
      drop_.push_back(static_cast<std::uint8_t>(code));
    }
    staff_too_ = settings.value("staffToo", staff_too_);
  }

  std::vector<std::uint8_t> events() const override { return drop_; }

  // Only called for the codes returned by events(), so the sender's role is all that matters.
  bool on_event(const Player& player, const Event&) override {
    return player.staff() && !staff_too_;
  }

 private:
  std::vector<std::uint8_t> drop_;
  bool staff_too_ = false;
};

}  // namespace
}  // namespace nebula::plugins

NEBULA_PLUGIN(event_filter, "keeps chosen events from reaching others", EventFilter)
