// SPDX-License-Identifier: GPL-3.0-only
// Photon messages: 0xF3, a type, a code, and numbered parameters.
#pragma once

#include <optional>
#include <string_view>
#include <utility>
#include <vector>

#include "photon/value.h"
#include "photon/writer.h"

namespace nebula::photon {

inline constexpr std::uint8_t kMagic = 0xf3;
inline constexpr std::uint8_t kEncrypted = 0x80;

enum class MessageType : std::uint8_t {
  init = 0,
  init_response = 1,
  operation = 2,
  operation_response = 3,
  event = 4,
  internal = 6,
  internal_response = 7,
};

struct Message {
  MessageType type{};
  std::uint8_t code = 0;
  std::vector<std::pair<std::uint8_t, Value>> parameters;

  static Message parse(Bytes b);

  const Value* find(std::uint8_t code) const;
  bool has(std::uint8_t code) const { return find(code) != nullptr; }
  std::optional<std::int32_t> integer(std::uint8_t code) const;
  std::optional<std::string_view> string(std::uint8_t code) const;
  std::vector<Value::Entry> entries(std::uint8_t code) const;
};

/// Builds one message. Parameters are written through the Writer that add() returns.
class MessageBuilder {
 public:
  static MessageBuilder event(std::uint8_t code);
  static MessageBuilder operation_response(std::uint8_t code, std::int16_t result,
                                           std::string_view debug = {});
  static MessageBuilder internal_response(std::uint8_t code);

  Writer& add(std::uint8_t parameter) {
    ++count_;
    return w_.u8(parameter);
  }
  Buffer finish();

 private:
  MessageBuilder() = default;
  void head(MessageType type, std::uint8_t code) {
    w_.u8(kMagic).u8(static_cast<std::uint8_t>(type)).u8(code);
  }
  void begin() {
    count_at_ = w_.data().size();
    w_.u8(0);
  }
  Writer w_;
  std::size_t count_at_ = 0;
  std::uint8_t count_ = 0;
};

}  // namespace nebula::photon
