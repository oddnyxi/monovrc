// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include <random>

#include "photon/message.h"
#include "photon/protocol16.h"
#include "photon/room.h"
#include "photon/wire.h"

using namespace nebula;
using namespace nebula::photon;

namespace {

Buffer sample() {
  const std::vector<std::int32_t> ints{-1, 0, 1000, 2147483647, -2147483647 - 1};
  Writer w;
  w.hash(4);
  w.byte(1).int_(-7);
  w.string("k")
      .objects(4)
      .custom(kVector3, Buffer(12, 3))
      .ints(ints)
      .booleans({true, false, true})
      .null();
  w.byte(2).string_dict(2).text("a").boolean(true).text("b").strings(
      std::vector<std::string>{"x", ""});
  w.int_(5).long_(-5'000'000'000);
  return w.take();
}

Buffer operation(const Buffer& value) {
  Writer w;
  w.u8(kMagic).u8(2).u8(253).u8(2).u8(par::kCode).byte(9).u8(par::kData).raw(value);
  return w.take();
}

}  // namespace

TEST_CASE("values are read back, and keep their bytes") {
  const Buffer b = sample();
  const Value v = Value::read(b);
  CHECK(std::ranges::equal(v.raw(), b));
  const auto entries = v.entries();
  REQUIRE(entries.size() == 4);
  CHECK(entries[0].second.integer() == -7);
  CHECK(entries[1].first.string() == "k");
  CHECK(entries[2].second.entries()[0].second.boolean() == true);
  Properties p;
  p.merge(entries, false);
  Writer w;
  p.write(w);
  CHECK(w.data() == b);
}

TEST_CASE("keys mean the same however they are written") {
  CHECK(Value::read(Buffer{0x03, 0}).key() == Value::read(Buffer{0x22}).key());
  CHECK(Value::read(Writer().byte(5).data()).key() != Value::read(Writer().int_(5).data()).key());
}

TEST_CASE("V16 and back gives the same message") {
  const Buffer message = operation(sample());
  const Buffer old = to_v16(message);
  CHECK(old != message);
  CHECK(to_v18(old) == message);
}

TEST_CASE("junk is refused with a protocol error and nothing else") {
  std::mt19937 random(1);
  const Buffer good = operation(sample());
  int refused = 0;
  for (int i = 0; i < 200'000; ++i) {
    Buffer b = good;
    if (i % 3 == 0) {
      b.resize(4 + random() % 60);
      for (auto& x : b) x = static_cast<std::uint8_t>(random());
      b[0] = kMagic;
      b[1] = 2;
    } else {
      b[3 + random() % (b.size() - 3)] = static_cast<std::uint8_t>(random());
      if (i % 3 == 1) b.resize(random() % b.size() + 1);
    }
    for (const auto f : {+[](Bytes x) {
                           for (const auto& [code, v] : Message::parse(x).parameters) {
                             v.numbers_ok();
                             v.entries();
                             v.key();
                           }
                         },
                         +[](Bytes x) { to_v18(x); }, +[](Bytes x) { to_v16(x); }}) {
      try {
        f(b);
      } catch (const ProtocolError&) {
        ++refused;
      }
    }
    Datagram d;
    Datagram::parse(b, d);
  }
  CHECK(refused > 100'000);
}

TEST_CASE("a datagram is read back as it was written") {
  const Command ping{CommandType::ping, 255, 1, 9, 0, {}, {}};
  const auto ack = OutgoingCommand::acknowledge(ping, 77);
  const auto verify = OutgoingCommand::verify(7);
  for (const bool checksum : {false, true}) {
    Buffer b((checksum ? 16 : 12) + ack.size() + verify.size());
    verify.write(ack.write(b.data() + (checksum ? 16 : 12)));
    write_header(b, 2, 5, 1234, checksum);
    Datagram d;
    REQUIRE(Datagram::parse(b, d));
    CHECK(d.checksum == checksum);
    CHECK(d.challenge == 1234);
    REQUIRE(d.commands.size() == 2);
    CHECK(load_be32(d.commands[0].payload.data()) == 9);
    CHECK(load_be32(d.commands[0].payload.data() + 4) == 77);
    CHECK(load_be16(d.commands[1].payload.data()) == 7);
    CHECK(load_be16(d.commands[1].payload.data() + 2) == 1200);
    CHECK(load_be32(d.commands[1].payload.data() + 8) == 2);  // channels
    if (checksum) CHECK(load_be32(b.data() + 12) == datagram_checksum(b));
  }
}

TEST_CASE("unsequenced reliable commands get their own acknowledgement") {
  Command c{CommandType::reliable_unsequenced, 2, 1, 9, 0, {}, {}};
  CHECK(OutgoingCommand::acknowledge(c, 0).type == CommandType::ack_unsequenced);
  c.type = CommandType::fragment;
  CHECK(OutgoingCommand::acknowledge(c, 0).type == CommandType::ack);
}

TEST_CASE("the room keeps events by Photon's rules") {
  Room room("r", "");
  const auto a = room.add("usr_a");
  const Buffer first = Writer().hash(1).byte(1).int_(1).data();
  const Buffer more = Writer().hash(2).byte(1).null().byte(2).int_(2).data();
  const Value v1 = Value::read(first), v2 = Value::read(more);
  CHECK(room.update_cache(*a, 1, 5, &v1));
  CHECK(room.update_cache(*a, 1, 5, &v2));
  REQUIRE(room.cache.size() == 1);
  CHECK(*room.cache[0].data == Writer().hash(1).byte(2).int_(2).data());
  CHECK(room.update_cache(*a, 4, 6, &v1));
  CHECK(room.update_cache(*a, 4, 6, &v2));
  CHECK_FALSE(room.update_cache(*a, 6, 6, &v1));  // removes the matching ones
  CHECK(room.cache.size() == 2);
}
