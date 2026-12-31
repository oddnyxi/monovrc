// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include "photon/room.h"

using namespace nebula;
using namespace nebula::photon;

namespace {
enum { kMerge = 1, kReplace = 2, kRemove = 3, kAddToRoom = 4, kRemoveFromRoom = 6 };

std::size_t counted(const Room& r) {
  std::size_t n = 0;
  for (const auto& e : r.cache) n += e.data ? e.data->size() : 0;
  return n;
}
}  // namespace

TEST_CASE("the size of the event cache is known after every change") {
  Room room("r", "");
  const auto a = room.add("usr_a");
  const Buffer text = Writer().string("hello").data();
  const Value value = Value::read(text);
  room.update_cache(*a, kAddToRoom, 5, &value);
  room.update_cache(*a, kReplace, 6, &value);
  room.update_cache(*a, kReplace, 6, &value);
  CHECK(room.cache.size() == 2);
  CHECK(room.cache_bytes() == 2 * text.size());

  const Buffer one = Writer().hash(1).byte(1).string("one").data();
  const Buffer two = Writer().hash(1).byte(2).string("two").data();
  const Value first = Value::read(one), second = Value::read(two);
  room.update_cache(*a, kMerge, 7, &first);
  room.update_cache(*a, kMerge, 7, &second);
  CHECK(room.cache.size() == 3);
  CHECK(room.cache_bytes() == counted(room));

  room.update_cache(*a, kRemove, 6, nullptr);
  CHECK(room.cache_bytes() == counted(room));
  room.update_cache(*a, kRemoveFromRoom, 0, nullptr);
  CHECK(room.cache.empty());
  CHECK(room.cache_bytes() == 0);
}

TEST_CASE("the event cache has a largest size") {
  Room room("r", "");
  const auto a = room.add("usr_a");
  const Buffer big = Writer().bytes(Buffer(4 << 20)).data();
  const Value value = Value::read(big);
  for (int i = 0; i < 40; ++i) CHECK(room.update_cache(*a, kAddToRoom, 5, &value));
  CHECK(room.cache.size() == 15);
  CHECK(room.cache_bytes() <= Room::kMaxCacheBytes);
}
