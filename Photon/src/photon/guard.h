// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <array>
#include <cstdint>
#include <deque>
#include <map>
#include <optional>
#include <string_view>

#include "base/config.h"
#include "photon/value.h"

namespace nebula::photon {

/// Checks everything a player sends before anyone else receives it:
///
///   broken numbers  NaN, infinity or absurd positions in movement, spawns and properties
///   posing          movement, voice or spawns carrying another player's id
///   server events   event codes only Photon itself may send
///   flooding        far more of an event than the limits the server announces
///   size            events much bigger than the game ever makes
///
/// Bad events are dropped. A player who keeps sending broken or posing ones is disconnected.
/// The contents of RPCs (event 6) and synced world data are not inspected; those are only checked
/// for size, rate and sender.
class Guard {
 public:
  explicit Guard(GuardConfig config);

  /// Per-connection state.
  struct State {
    struct Bucket {
      double left = -1, at = 0;
    };
    std::array<Bucket, 257> buckets;  // one per event code, plus the total
    std::deque<double> strikes;
    std::map<std::string_view, int> dropped;
    double reported = 0;
    bool expelled = false;
  };
  enum class Verdict { pass, drop, expel };

  Verdict check_event(State& s, std::int32_t actor, std::uint8_t code, const Value* data,
                      bool known_layout, double now) const;
  Verdict check_properties(State& s, std::int32_t actor, const Value& properties, double now) const;

  /// Movement (event 7): whether its positions are finite and within `max_coord`.
  static bool movement_ok(Bytes b, double max_coord);

 private:
  struct Finding {
    std::string_view what;
    bool strike;
  };
  static bool allow(State::Bucket& b, double rate, double now);
  std::optional<Finding> inspect(std::int32_t actor, std::uint8_t code, const Value* data,
                                 bool known_layout) const;
  Verdict refuse(State& s, std::int32_t actor, Finding f, double now) const;

  GuardConfig config_;
  std::array<double, 256> rates_;
};

}  // namespace nebula::photon
