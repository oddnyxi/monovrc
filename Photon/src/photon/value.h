// SPDX-License-Identifier: GPL-3.0-only
// GpBinaryV18 ("Protocol18") values. Layout learned from Segually/photon-server
// (GpBinaryV18.cs), GPL-3.0: https://github.com/Segually/photon-server
#pragma once

#include <optional>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "photon/reader.h"

namespace nebula::photon {

enum class Kind : std::uint8_t {
  null,
  boolean,
  byte,
  short_,
  int_,
  long_,
  float_,
  double_,
  string,
  custom,
  dict,
  hash,
  objects,
  arrays,
  booleans,
  bytes,
  shorts,
  floats,
  doubles,
  strings,
  ints,
  longs,
  customs,
  dicts,
  hashes,
};

/// Wire type codes.
namespace type {
inline constexpr std::uint8_t kBoolean = 0x02, kByte = 0x03, kShort = 0x04, kFloat = 0x05,
                              kDouble = 0x06, kString = 0x07, kNull = 0x08, kInt = 0x09,
                              kLong = 0x0a, kCustom = 0x13, kDict = 0x14, kHash = 0x15,
                              kObjects = 0x17, kFalse = 0x1b, kTrue = 0x1c, kByteZero = 0x22,
                              kArrays = 0x40, kBooleans = 0x42, kBytes = 0x43, kShorts = 0x44,
                              kFloats = 0x45, kDoubles = 0x46, kStrings = 0x47, kInts = 0x49,
                              kLongs = 0x4a, kCustoms = 0x53, kDicts = 0x54, kHashes = 0x55;
}  // namespace type

/// Photon's own vector types, as custom type codes.
inline constexpr std::uint8_t kVector3 = 0x56, kQuaternion = 0x51, kVector2 = 0x57;

struct Custom {
  std::uint8_t code;
  Bytes data;
};

/// A view of one encoded value. Decoding finds where it ends and checks that it is well formed, but
/// copies nothing, so relayed game data goes out byte for byte as it came in.
class Value {
 public:
  using Entry = std::pair<Value, Value>;

  Value() = default;
  Value(std::uint8_t type, Bytes body, Bytes raw) : type_(type), body_(body), raw_(raw) {}

  /// Reads one value including its type byte.
  static Value read(Reader& r, int depth = 0);
  static Value read(Bytes b);
  /// Reads a value whose type is already known, as in typed dictionaries. raw() is empty.
  static Value read_body(Reader& r, std::uint8_t type, int depth);

  Kind kind() const;
  /// The encoded value, type byte included.
  Bytes raw() const { return raw_; }

  std::optional<std::int32_t> integer() const;  // byte, short or int
  std::optional<bool> boolean() const;
  std::optional<std::string_view> string() const;
  std::optional<Bytes> bytes() const;
  std::optional<Custom> custom() const;
  std::vector<std::int32_t> ints() const;         // int[], or empty
  std::vector<std::string_view> strings() const;  // string[], or empty
  std::vector<Entry> entries() const;             // hashtable or dictionary, or empty

  /// False if any nested float is NaN or infinite, or a vector has the wrong size.
  bool numbers_ok() const;
  /// A canonical form that is equal for equivalent keys, however they were encoded.
  std::string key() const;

 private:
  std::uint8_t type_ = type::kNull;
  Bytes body_, raw_;
};

/// Whether a Photon vector holds finite numbers. Unity writes little endian, Photon's own helpers
/// big endian, so it is refused only if it is invalid both ways.
bool vector_ok(Bytes data, std::size_t floats);

}  // namespace nebula::photon
