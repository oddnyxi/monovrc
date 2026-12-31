// SPDX-License-Identifier: GPL-3.0-only
#include "photon/message.h"

namespace nebula::photon {

Message Message::parse(Bytes b) {
  Reader r(b);
  if (r.u8() != kMagic) throw ProtocolError("bad magic");
  Message m;
  m.type = static_cast<MessageType>(r.u8() & 0x7f);
  switch (m.type) {
    case MessageType::operation:
    case MessageType::operation_response:
    case MessageType::event:
    case MessageType::internal:
    case MessageType::internal_response:
      break;
    default:
      return m;
  }
  m.code = r.u8();
  if (m.type == MessageType::operation_response || m.type == MessageType::internal_response) {
    r.take(2);
    Value::read(r);
  }
  if (!r.done()) {
    const std::uint8_t n = r.u8();
    m.parameters.reserve(n);
    for (int i = 0; i < n; ++i) {
      const std::uint8_t code = r.u8();
      m.parameters.emplace_back(code, Value::read(r));
    }
  }
  if (!r.done()) throw ProtocolError("trailing bytes");
  return m;
}

const Value* Message::find(std::uint8_t wanted) const {
  // The last duplicate wins, as in the dictionary the client fills.
  for (auto it = parameters.rbegin(); it != parameters.rend(); ++it) {
    if (it->first == wanted) return &it->second;
  }
  return nullptr;
}
std::optional<std::int32_t> Message::integer(std::uint8_t wanted) const {
  const Value* v = find(wanted);
  return v ? v->integer() : std::nullopt;
}
std::optional<std::string_view> Message::string(std::uint8_t wanted) const {
  const Value* v = find(wanted);
  return v ? v->string() : std::nullopt;
}
std::vector<Value::Entry> Message::entries(std::uint8_t wanted) const {
  const Value* v = find(wanted);
  return v && v->kind() == Kind::hash ? v->entries() : std::vector<Value::Entry>{};
}

MessageBuilder MessageBuilder::event(std::uint8_t code) {
  MessageBuilder b;
  b.head(MessageType::event, code);
  b.begin();
  return b;
}

MessageBuilder MessageBuilder::operation_response(std::uint8_t code, std::int16_t result,
                                                  std::string_view debug) {
  MessageBuilder b;
  b.head(MessageType::operation_response, code);
  b.w_.u8(static_cast<std::uint8_t>(result)).u8(static_cast<std::uint8_t>(result >> 8));
  if (debug.empty()) {
    b.w_.null();
  } else {
    b.w_.string(debug);
  }
  b.begin();
  return b;
}

MessageBuilder MessageBuilder::internal_response(std::uint8_t code) {
  MessageBuilder b;
  b.head(MessageType::internal_response, code);
  b.w_.u8(0).u8(0).null();
  b.begin();
  return b;
}

Buffer MessageBuilder::finish() {
  Buffer out = w_.take();
  out[count_at_] = count_;
  return out;
}

}  // namespace nebula::photon
