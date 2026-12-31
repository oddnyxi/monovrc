// SPDX-License-Identifier: GPL-3.0-only
#include "photon/writer.h"

#include <algorithm>
#include <nlohmann/json.hpp>

namespace nebula::photon {

Writer& Writer::varint(std::uint64_t v) {
  while (v >= 0x80) {
    out_.push_back(static_cast<std::uint8_t>(v) | 0x80);
    v >>= 7;
  }
  return u8(static_cast<std::uint8_t>(v));
}

Writer& Writer::short_(std::int16_t v) {
  return u8(0x04).u8(static_cast<std::uint8_t>(v)).u8(static_cast<std::uint8_t>(v >> 8));
}

Writer& Writer::long_(std::int64_t v) {
  return u8(0x0a).varint(static_cast<std::uint64_t>(v) << 1 ^ static_cast<std::uint64_t>(v >> 63));
}

Writer& Writer::double_(double v) {
  std::uint8_t b[8];
  std::memcpy(b, &v, sizeof v);
  return u8(0x06).raw(b);
}

Writer& Writer::bytes(Bytes v) {
  return u8(0x43).varint(v.size()).raw(v);
}

Writer& Writer::ints(std::span<const std::int32_t> v) {
  u8(0x49).varint(v.size());
  for (const auto x : v) int_body(x);
  return *this;
}

Writer& Writer::strings(std::span<const std::string> v) {
  u8(0x47).varint(v.size());
  for (const auto& x : v) text(x);
  return *this;
}

Writer& Writer::booleans(const std::vector<bool>& v) {
  Buffer packed((v.size() + 7) / 8);
  for (std::size_t i = 0; i < v.size(); ++i) {
    if (v[i]) packed[i / 8] |= static_cast<std::uint8_t>(1 << (i % 8));
  }
  return u8(0x42).varint(v.size()).raw(packed);
}

Writer& Writer::custom(std::uint8_t code, Bytes data) {
  return u8(0x13).u8(code).varint(data.size()).raw(data);
}

Writer& Writer::json(const nlohmann::json& v) {
  if (v.is_null()) return null();
  if (v.is_boolean()) return boolean(v.get<bool>());
  if (v.is_string()) return string(v.get_ref<const std::string&>());
  if (v.is_number_integer()) {
    const auto n = v.get<std::int64_t>();
    return n == static_cast<std::int32_t>(n) ? int_(static_cast<std::int32_t>(n)) : long_(n);
  }
  if (v.is_number()) return double_(v.get<double>());
  if (v.is_array()) {
    if (std::ranges::all_of(v, [](const auto& x) { return x.is_string(); })) {
      return strings(v.get<std::vector<std::string>>());
    }
    objects(v.size());
    for (const auto& x : v) json(x);
    return *this;
  }
  string_dict(v.size());
  for (const auto& [k, x] : v.items()) text(k).json(x);
  return *this;
}

}  // namespace nebula::photon
