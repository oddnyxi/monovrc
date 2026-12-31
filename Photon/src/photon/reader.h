// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include "base/bytes.h"
#include "photon/error.h"

namespace nebula::photon {

/// A bounds-checked cursor over bytes from the network.
class Reader {
 public:
  explicit Reader(Bytes data, std::size_t at = 0) : data_(data), at_(at) {}

  std::size_t position() const { return at_; }
  std::size_t left() const { return data_.size() - at_; }
  bool done() const { return at_ == data_.size(); }
  Bytes since(std::size_t start) const { return data_.subspan(start, at_ - start); }

  std::uint8_t u8() {
    if (at_ >= data_.size()) throw ProtocolError("truncated value");
    return data_[at_++];
  }
  Bytes take(std::size_t n) {
    if (n > left()) throw ProtocolError("truncated value");
    const Bytes out = data_.subspan(at_, n);
    at_ += n;
    return out;
  }
  template <class T>
  T le() {
    return load_le<T>(take(sizeof(T)).data());
  }
  template <class T>
  T be() {
    return load_be<T>(take(sizeof(T)).data());
  }

  std::uint64_t varint(int max_bytes) {
    std::uint64_t v = 0;
    for (int i = 0; i < max_bytes; ++i) {
      const std::uint8_t x = u8();
      v |= std::uint64_t{x & 0x7fu} << (7 * i);
      if (!(x & 0x80)) return v;
    }
    throw ProtocolError("compressed integer too long");
  }
  std::uint32_t varint32() { return static_cast<std::uint32_t>(varint(5)); }
  std::int32_t int32() {
    const std::uint32_t v = varint32();
    return static_cast<std::int32_t>(v >> 1 ^ (0u - (v & 1)));
  }
  std::int64_t int64() {
    const std::uint64_t v = varint(10);
    return static_cast<std::int64_t>(v >> 1 ^ (0ull - (v & 1)));
  }
  /// Reads an element count. Each element takes at least `least` bytes, which bounds the count.
  std::uint32_t count(std::size_t least = 1) {
    const std::uint32_t n = varint32();
    if (n * least > left()) throw ProtocolError("count exceeds data");
    return n;
  }

 private:
  Bytes data_;
  std::size_t at_;
};

}  // namespace nebula::photon
