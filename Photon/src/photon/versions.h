// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "base/config.h"

namespace nebula::photon {

struct GameVersion {
  int build = 0;
  std::string name;

  static std::optional<GameVersion> parse(std::string_view text);
  /// Text for the log and for messages to players.
  static std::string label(const std::optional<GameVersion>& v);
};

/// Decides which game versions share a room. Two versions can send different events for the same
/// thing, so a mixed room looks broken to both. Each version has its own rooms, except those listed
/// as together in config.json.
///
/// The game reports its version to the API with every request (2022.2.1-1201-02f8466bdf-Release),
/// and the API passes it on at Photon sign-in.
class VersionRules {
 public:
  explicit VersionRules(const VersionConfig& config);

  /// The key that separates rooms. Empty for games without a version, which may join any room.
  std::string family(const std::optional<GameVersion>& v) const;
  bool allowed(const std::optional<GameVersion>& v) const;
  /// Whether the guard knows this build's movement and spawn layout.
  static bool known_layout(const std::optional<GameVersion>& v);

 private:
  using Ranges = std::vector<std::pair<int, int>>;
  static Ranges parse_ranges(std::string_view text, std::string_view setting);
  static bool within(const Ranges& ranges, int build);

  bool shared_;
  std::vector<Ranges> together_;
  Ranges allow_;
};

}  // namespace nebula::photon
