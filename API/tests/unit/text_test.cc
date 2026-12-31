// SPDX-License-Identifier: GPL-3.0-only
#include <doctest/doctest.h>

#include "api/http.h"
#include "base/config.h"
#include "base/text.h"

using namespace nebula;

TEST_CASE("text helpers") {
  CHECK(cut("h\xc3\xa9llo", 2) == "h\xc3\xa9");
  CHECK(one_line("  a<b>\nc ", 40) == "a b  c");
  CHECK(url_decode("a%20b+c") == "a b+c");
  CHECK(url_decode("a%2") == "a%2");
  CHECK(is_id("wrld_4432ea9b-729c-46e3-8eaf-846aa0a37fdd", "wrld_"));
  CHECK_FALSE(is_id("wrld_4432ea9b-729c-46e3-8eaf-846aa0a37fd", "wrld_"));
  CHECK(iso_time(0) == "1970-01-01T00:00:00.000Z");
  CHECK(parse_iso("2026-12-24T18:03:00.000Z") == 1798135380000);
  CHECK_FALSE(parse_int("12x").has_value());
}

TEST_CASE("only the game's hosts and our own are answered") {
  Config c;
  c.public_domain = "vrc.example.com";
  for (const char* h : {"127.0.0.1:8088", "localhost", "api.vrchat.cloud", "vrchat.com:443",
                        "vrc.example.com", "WWW.vrc.example.com"}) {
    CHECK_MESSAGE(c.allows_host(h), h);
  }
  for (const char* h : {"", "evil.example", "evilvrchat.com", "vrchat.com.evil.example",
                        "vrc.example.com.evil", "vrc.example.com:x"}) {
    CHECK_FALSE_MESSAGE(c.allows_host(h), h);
  }
  CHECK(c.allows_origin("https://vrc.example.com"));
  CHECK_FALSE(c.allows_origin("null"));
  CHECK_FALSE(c.allows_origin("file://localhost"));
}

TEST_CASE("routes take parameters in order of registration") {
  api::Router router;
  const auto handler = [](api::Request&) { return api::json(1); };
  router.on("GET", "/worlds/favorites", api::Access::open, handler);
  router.on("GET|PUT", "/worlds/:id", api::Access::open, handler);
  api::Pairs parameters;
  CHECK(router.match("GET", "/worlds/favorites", parameters)->pattern == "/worlds/favorites");
  CHECK(router.match("PUT", "/worlds/a%3Ab/", parameters)->pattern == "/worlds/:id");
  CHECK(parameters.at(0).second == "a:b");
  CHECK(router.match("DELETE", "/worlds/x", parameters) == nullptr);
  CHECK(router.match("GET", "/worlds/x/y", parameters) == nullptr);
}
