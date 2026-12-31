// SPDX-License-Identifier: GPL-3.0-only
// LoadBalancing codes. Learned from Segually/photon-server (Protocol.cs), GPL-3.0, and the
// community notes on the 2022 protocol: https://github.com/OptoCloud/VRC-PhotonDocs
#pragma once

#include <array>
#include <cstdint>
#include <string_view>
#include <utility>

namespace nebula::photon {

namespace op {
inline constexpr std::uint8_t kSettings = 218, kGetRegions = 220, kFindFriends = 222,
                              kJoinRandom = 225, kJoin = 226, kCreate = 227, kLeaveLobby = 228,
                              kJoinLobby = 229, kAuthenticate = 230, kAuthenticateOnce = 231,
                              kChangeGroups = 248, kGetProperties = 251, kSetProperties = 252,
                              kRaiseEvent = 253, kLeave = 254;
}

namespace ev {
inline constexpr std::uint8_t kGameList = 230, kPropertiesChanged = 253, kLeave = 254, kJoin = 255;
// VRChat events.
inline constexpr std::uint8_t kVoice = 1, kExecutiveMessage = 2, kMovement = 7, kInterest = 8,
                              kExecutiveAction = 33, kRateLimits = 34, kRateTick = 35,
                              kRecordUpdate = 40, kRecordUpdate2 = 42, kPhysBones = 60,
                              kSpawn = 202;
// Nebula's own event, see staff.h.
inline constexpr std::uint8_t kNebula = 177;
}  // namespace ev

namespace par {
inline constexpr std::uint8_t kEncryptionData = 192, kEncryptionMode = 193, kMasterId = 203,
                              kRoomFlags = 191, kRegion = 210, kJoinMode = 215, kAuthParams = 216,
                              kAppVersion = 220, kToken = 221, kGameList = 222, kUserId = 225,
                              kAddress = 230, kInactive = 233, kPlayerTtl = 235, kExpected = 231,
                              kAddGroups = 238, kRemoveGroups = 239, kGroup = 240, kCode = 244,
                              kData = 245, kReceivers = 246, kCache = 247, kGameProperties = 248,
                              kPlayerProperties = 249, kProperties = 251, kActorList = 252,
                              kTargetActor = 253, kActor = 254, kGameId = 255;
}

namespace err {
inline constexpr std::int16_t kInvalid = -2, kDenied = -3, kNoRejoin = 32748,
                              kAuthentication = 32755, kMissing = 32758, kNoMatch = 32760,
                              kClosed = 32764, kFull = 32765, kExists = 32766;
}

namespace room_flag {
inline constexpr std::int32_t kDeleteCacheOnLeave = 2, kSuppressRoomEvents = 4, kPublishUserId = 8,
                              kDeleteNull = 16;
}

namespace room_property {
inline constexpr std::uint8_t kMaster = 248, kOpen = 253, kVisible = 254, kMaxPlayers = 255;
}

/// Events the game trusts as coming from the server. A player's copy is never relayed.
constexpr bool only_from_server(std::uint8_t event) {
  switch (event) {
    case ev::kExecutiveMessage:
    case ev::kInterest:
    case ev::kExecutiveAction:
    case ev::kRateLimits:
    case ev::kRateTick:
    case ev::kRecordUpdate:
    case ev::kRecordUpdate2:
    case ev::kPhysBones:
      return true;
    default:
      return false;
  }
}

/// Events per second the game accepts from one player, by event code.
inline constexpr std::array<std::pair<std::uint8_t, int>, 15> kRateLimits{{{1, 60},
                                                                           {3, 5},
                                                                           {4, 200},
                                                                           {5, 50},
                                                                           {6, 400},
                                                                           {7, 500},
                                                                           {8, 1},
                                                                           {9, 75},
                                                                           {33, 2},
                                                                           {40, 1},
                                                                           {42, 1},
                                                                           {60, 1},
                                                                           {202, 1},
                                                                           {209, 20},
                                                                           {210, 90}}};

/// Every region an instance may ask for. All of them map to this server.
inline constexpr std::array<std::string_view, 5> kRegions{"us", "use", "usw", "eu", "jp"};

}  // namespace nebula::photon
