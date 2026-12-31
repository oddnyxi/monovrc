// SPDX-License-Identifier: GPL-3.0-only
#include "photon/wire.h"

#include "base/bytes.h"

namespace nebula::photon {
namespace {

constexpr std::uint8_t kChecksumFlag = 0xcc;

std::size_t extra_bytes(CommandType t) {
  switch (t) {
    case CommandType::unreliable:
    case CommandType::unsequenced:
      return 4;
    case CommandType::fragment:
    case CommandType::fragment_unsequenced:
      return 20;
    default:
      return 0;
  }
}

constexpr std::array<std::uint32_t, 256> crc_table() {
  std::array<std::uint32_t, 256> table{};
  for (std::uint32_t n = 0; n < 256; ++n) {
    std::uint32_t v = n;
    for (int k = 0; k < 8; ++k) v = v & 1 ? 0xedb88320u ^ v >> 1 : v >> 1;
    table[n] = v;
  }
  return table;
}

}  // namespace

std::uint32_t datagram_checksum(Bytes b) {
  static constexpr auto kTable = crc_table();
  std::uint32_t c = 0xffffffffu;
  for (std::size_t i = 0; i < b.size(); ++i) {
    const std::uint8_t x = i >= 12 && i < 16 ? 0 : b[i];
    c = kTable[(c ^ x) & 0xff] ^ c >> 8;
  }
  return c;
}

bool Datagram::parse(Bytes b, Datagram& out) {
  out.commands.clear();
  if (b.size() < kHeaderSize || (b[2] != 0 && b[2] != kChecksumFlag)) return false;
  out.checksum = b[2] == kChecksumFlag;
  out.timestamp = load_be32(b.data() + 4);
  out.challenge = load_be32(b.data() + 8);
  // The checksum itself is not verified. Some builds compute it slightly differently, and dropping
  // their datagrams would only break them: UDP already carries a checksum.
  std::size_t at = out.checksum ? kChecksumHeaderSize : kHeaderSize;
  for (int i = 0; i < b[3]; ++i) {
    if (at + 12 > b.size()) return false;
    const std::uint8_t* p = b.data() + at;
    Command c{static_cast<CommandType>(p[0]), p[1], p[2], load_be32(p + 8), 0, {}, {}};
    const std::size_t size = load_be32(p + 4);
    const std::size_t extra = extra_bytes(c.type);
    if (size < 12 + extra || size > b.size() - at) return false;
    if (extra == 4) c.unreliable_sequence = load_be32(p + 12);
    if (extra == 20) {
      c.fragment = {load_be32(p + 12), load_be32(p + 16), load_be32(p + 20), load_be32(p + 24),
                    load_be32(p + 28)};
    }
    c.payload = b.subspan(at + 12 + extra, size - 12 - extra);
    out.commands.push_back(c);
    at += size;
  }
  return true;
}

std::uint8_t* OutgoingCommand::write(std::uint8_t* out) const {
  const bool control = type == CommandType::ack || type == CommandType::ack_unsequenced ||
                       type == CommandType::verify;
  out[0] = static_cast<std::uint8_t>(type);
  out[1] = channel;
  out[2] = flags;
  out[3] = control ? 0 : 4;
  store_be32(out + 4, static_cast<std::uint32_t>(size()));
  store_be32(out + 8, sequence);
  out += 12;
  for (std::size_t i = 0; i < extra_count; ++i, out += 4) store_be32(out, extra[i]);
  if (length) std::memcpy(out, payload->data() + offset, length);
  return out + length;
}

OutgoingCommand OutgoingCommand::acknowledge(const Command& c, std::uint32_t sent_time) {
  // Unsequenced reliable commands have their own acknowledgement type.
  const bool own =
      c.type == CommandType::reliable_unsequenced || c.type == CommandType::fragment_unsequenced;
  OutgoingCommand a{
      own ? CommandType::ack_unsequenced : CommandType::ack, c.channel, 0, 0, 2, {}, {}, 0, 0};
  a.extra = {c.sequence, sent_time};
  return a;
}

OutgoingCommand OutgoingCommand::verify(std::uint16_t peer_id) {
  // Peer id, MTU 1200, window, 2 channels and throttling values, as observed upstream.
  Buffer p{0, 0, 0x04, 0xb0, 0, 2, 0x80, 0, 0, 0, 0, 2, 0, 0x32, 0, 0,
           0, 0, 0,    0,    0, 0, 0,    0, 0, 0, 0, 0, 0, 0,    0, 0};
  store_be16(p.data(), peer_id);
  const auto n = static_cast<std::uint32_t>(p.size());
  return {CommandType::verify, 255, 1, 1, 0, {}, share(std::move(p)), 0, n};
}

void write_header(std::span<std::uint8_t> b, std::uint8_t commands, std::uint32_t now,
                  std::uint32_t challenge, bool checksum) {
  b[0] = b[1] = 0;
  b[2] = checksum ? kChecksumFlag : 0;
  b[3] = commands;
  store_be32(b.data() + 4, now);
  store_be32(b.data() + 8, challenge);
  if (checksum) {
    store_be32(b.data() + 12, 0);
    store_be32(b.data() + 12, datagram_checksum(b));
  }
}

}  // namespace nebula::photon
