// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include "photon/versions.h"

using namespace nebula;
using namespace nebula::photon;

TEST_CASE("versions are read the way games write them") {
  const auto v = GameVersion::parse("2022.2.1p6-1207-aff04cef72-Release");
  REQUIRE(v);
  CHECK(v->build == 1207);
  CHECK(v->name == "2022.2.1p6");
  CHECK(GameVersion::parse("Release_2018_server_724_2.5")->build == 724);
  for (const char* s : {"local", "", "nebula-bots", "1"}) CHECK_FALSE(GameVersion::parse(s));
}

TEST_CASE("which versions meet") {
  const auto old = GameVersion::parse("2022.2.1-1201-x"),
             patched = GameVersion::parse("2022.2.1p6-1207-x");
  const auto newer = GameVersion::parse("2025.1.2-1650-x");
  const VersionRules apart(VersionConfig{});
  CHECK(apart.family(old) == apart.family(patched));
  CHECK(apart.family(old) != apart.family(newer));
  CHECK(apart.family(std::nullopt).empty());
  CHECK(VersionRules({true, {}, {}}).family(newer).empty());
  CHECK_FALSE(VersionRules({false, {}, {"1201-1207"}}).allowed(newer));
  CHECK_THROWS(VersionRules({false, {"twelve"}, {}}));
}
