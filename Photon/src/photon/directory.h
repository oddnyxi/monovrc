// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <functional>
#include <memory>
#include <nlohmann/json.hpp>
#include <optional>
#include <string>
#include <vector>

namespace nebula {

/// A player's identity and profile, as the API knows them.
struct Identity {
  std::string user_id;
  std::string game_version;   // as reported to the API by the game
  std::string role = "user";  // user, moderator or admin
  std::string display_name, icon;
  nlohmann::json profile;  // user, avatarDict, favatarDict
  nlohmann::json group;    // the group on the nameplate, or null
  std::vector<std::string> blocked, muted;
  std::optional<std::string> refusal;  // if set, sign-in is refused with this reason
};
using IdentityPtr = std::shared_ptr<const Identity>;

/// Looks up identities. The API is the only source; a client's own claims are never used.
class Directory {
 public:
  using Callback = std::function<void(IdentityPtr)>;
  virtual ~Directory() = default;
  /// Calls back on the Photon thread. Null means that the id and token do not match.
  virtual void look_up(const std::string& user_id, const std::string& token, Callback done) = 0;
};

}  // namespace nebula
