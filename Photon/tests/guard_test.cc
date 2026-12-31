// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include <algorithm>
#include <cmath>
#include <limits>

#include "photon/guard.h"
#include "photon/writer.h"

using namespace nebula;
using namespace nebula::photon;

namespace {

Buffer vector3(float x, float y, float z, bool big_endian = false) {
  Buffer b(12);
  const float v[] = {x, y, z};
  std::memcpy(b.data(), v, 12);
  if (big_endian) {
    for (int i = 0; i < 12; i += 4) std::reverse(b.begin() + i, b.begin() + i + 4);
  }
  return b;
}
bool ok(const Buffer& value) {
  return Value::read(value).numbers_ok();
}

/// A movement event, as packed by the game.
Buffer movement(std::int32_t view, float x) {
  Buffer b(64);
  std::memcpy(b.data(), &view, 4);
  for (const std::size_t at : {21u, 39u}) {
    std::memcpy(&b[at], &x, 4);
    const std::uint64_t rotation = 512ull | 512ull << 10 | 512ull << 20 | 1023ull << 30;
    std::memcpy(&b[at + 12], &rotation, 5);
  }
  return b;
}

constexpr float kNan = std::numeric_limits<float>::quiet_NaN();
constexpr float kInfinity = std::numeric_limits<float>::infinity();

}  // namespace

TEST_CASE("numbers are checked at any depth, in either byte order") {
  CHECK(ok(Writer().custom(kVector3, vector3(1, 2, 3)).data()));
  CHECK(ok(Writer().custom(kVector3, vector3(0, 12.5, 0, true)).data()));
  CHECK_FALSE(ok(Writer().custom(kVector3, Buffer(5)).data()));
  for (const float bad : {kNan, kInfinity, -kInfinity}) {
    CHECK_FALSE(ok(Writer().custom(kVector3, vector3(0, bad, 0)).data()));
    CHECK_FALSE(ok(Writer().custom(kVector3, vector3(0, bad, 0, true)).data()));
    CHECK_FALSE(
        ok(Writer().hash(1).byte(1).objects(1).custom(kVector3, vector3(bad, 0, 0)).data()));
  }
}

TEST_CASE("movement has to be somewhere") {
  CHECK(Guard::movement_ok(movement(100001, 12), 100000));
  CHECK(Guard::movement_ok(Buffer(30), 100000));  // no position in it
  for (const float bad : {kNan, kInfinity, 1e20f}) {
    CHECK_FALSE(Guard::movement_ok(movement(100001, bad), 100000));
  }
}

TEST_CASE("posing and floods") {
  const Guard guard(GuardConfig{});
  Guard::State s;
  const auto check = [&](std::uint8_t code, const Buffer& data, double now) {
    const Value v = Value::read(data);
    return guard.check_event(s, 1, code, &v, true, now);
  };
  CHECK(check(7, Writer().bytes(movement(100001, 1)).data(), 1) == Guard::Verdict::pass);
  CHECK(check(7, Writer().bytes(movement(200001, 1)).data(), 1) == Guard::Verdict::drop);
  CHECK(check(253, Writer().null().data(), 1) == Guard::Verdict::drop);
  int passed = 0;
  for (int i = 0; i < 400; ++i)
    passed += check(5, Writer().int_(i).data(), 1) == Guard::Verdict::pass;
  CHECK(passed == 300);
  bool expelled = false;
  for (int i = 0; i < 21; ++i)
    expelled |= check(253, Writer().null().data(), 2) == Guard::Verdict::expel;
  CHECK(expelled);
}
