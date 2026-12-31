// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <initializer_list>
#include <nlohmann/json_fwd.hpp>
#include <string_view>
#include <vector>

#include "base/bytes.h"

namespace nebula::photon {

/// Writes GpBinaryV18 values.
class Writer {
 public:
  Writer& null() { return u8(0x08); }
  Writer& boolean(bool v) { return u8(v ? 0x1c : 0x1b); }
  Writer& byte(std::uint8_t v) { return u8(0x03).u8(v); }
  Writer& short_(std::int16_t v);
  Writer& int_(std::int32_t v) { return u8(0x09).int_body(v); }
  Writer& long_(std::int64_t v);
  Writer& double_(double v);
  Writer& string(std::string_view v) { return u8(0x07).text(v); }
  Writer& bytes(Bytes v);
  Writer& ints(std::span<const std::int32_t> v);
  Writer& strings(std::span<const std::string> v);
  Writer& booleans(const std::vector<bool>& v);
  Writer& custom(std::uint8_t code, Bytes data);

  // Containers: writes the header; that many entries have to follow.
  Writer& hash(std::size_t pairs) { return u8(0x15).varint(pairs); }
  Writer& objects(std::size_t n) { return u8(0x17).varint(n); }
  Writer& byte_dict(std::size_t pairs) { return u8(0x14).u8(0x03).u8(0).varint(pairs); }
  Writer& byte_int_dict(std::size_t pairs) { return u8(0x14).u8(0x03).u8(0x09).varint(pairs); }
  Writer& string_dict(std::size_t pairs) { return u8(0x14).u8(0x07).u8(0).varint(pairs); }
  /// Objects become string dictionaries, as the game expects for profiles.
  Writer& json(const nlohmann::json& v);

  // Parts of values.
  Writer& u8(std::uint8_t v) {
    out_.push_back(v);
    return *this;
  }
  Writer& varint(std::uint64_t v);
  Writer& int_body(std::int32_t v) {
    return varint(static_cast<std::uint32_t>(v) << 1 ^ static_cast<std::uint32_t>(v >> 31));
  }
  Writer& text(std::string_view v) { return varint(v.size()).raw(as_bytes(v)); }
  Writer& raw(Bytes v) {
    append(out_, v);
    return *this;
  }

  const Buffer& data() const { return out_; }
  Buffer take() { return std::move(out_); }

 private:
  Buffer out_;
};

}  // namespace nebula::photon
