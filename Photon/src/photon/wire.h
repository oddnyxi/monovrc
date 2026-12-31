// SPDX-License-Identifier: GPL-3.0-only
// Photon's reliable-UDP framing: a datagram header and the commands inside it. Layout learned
// from Segually/photon-server (Wire.cs), GPL-3.0: https://github.com/Segually/photon-server
#pragma once

#include <array>
#include <optional>
#include <vector>

#include "base/bytes.h"

namespace nebula::photon {

enum class CommandType : std::uint8_t {
  ack = 1,
  connect = 2,
  verify = 3,
  disconnect = 4,
  ping = 5,
  reliable = 6,
  unreliable = 7,
  fragment = 8,
  unsequenced = 11,
  server_time = 12,
  reliable_unsequenced = 14,
  fragment_unsequenced = 15,
  ack_unsequenced = 16,
};

struct Fragment {
  std::uint32_t start, count, index, total, offset;
};

/// A received command. The payload points into the datagram.
struct Command {
  CommandType type;
  std::uint8_t channel, flags;
  std::uint32_t sequence;
  std::uint32_t unreliable_sequence = 0;
  Fragment fragment{};
  Bytes payload;

  bool wants_ack() const { return flags & 1; }
};

struct Datagram {
  std::uint32_t timestamp, challenge;
  bool checksum;  // the client has checksums on, so answers need them too
  std::vector<Command> commands;

  /// Reuses `out`. False if it is not a well-formed Photon datagram.
  static bool parse(Bytes b, Datagram& out);
};

/// A command to send. Many peers can share one payload.
struct OutgoingCommand {
  CommandType type;
  std::uint8_t channel = 0, flags = 0;
  std::uint32_t sequence = 0;
  std::uint8_t extra_count = 0;
  std::array<std::uint32_t, 5> extra{};
  SharedBuffer payload;
  std::uint32_t offset = 0, length = 0;

  std::size_t size() const { return 12 + extra_count * 4u + length; }
  std::uint8_t* write(std::uint8_t* out) const;

  static OutgoingCommand acknowledge(const Command& c, std::uint32_t sent_time);
  static OutgoingCommand verify(std::uint16_t peer_id);
};

inline constexpr std::size_t kHeaderSize = 12;
inline constexpr std::size_t kChecksumHeaderSize = 16;

/// Writes a datagram header in front of commands already in place. `b` is the whole datagram.
void write_header(std::span<std::uint8_t> b, std::uint8_t commands, std::uint32_t now,
                  std::uint32_t challenge, bool checksum);

/// CRC-32 without the final inversion, computed with the checksum field as zeros.
std::uint32_t datagram_checksum(Bytes b);

}  // namespace nebula::photon
