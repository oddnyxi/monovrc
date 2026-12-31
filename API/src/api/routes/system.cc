// SPDX-License-Identifier: GPL-3.0-only
// Settings, health, and stubs for what the game requests but this server does not provide.
#include <format>

#include "api/context.h"
#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {

void add_system_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kOpen = Access::open;
  constexpr auto kMember = Access::member;

  router.on("GET", "/config", kOpen, [&x](Request&) { return remote_config(x.config, x.store); });
  router.on("GET", "/health", kOpen, [&x](Request&) {
    return json{{"ok", true},
                {"serverName", x.config.server_name},
                {"buildVersionTag", "nebula"},
                {"photon", x.config.photon_address()}};
  });
  router.on("GET", "/ping", kOpen, [](Request&) { return json{{"ok", true}}; });
  router.on("GET", "/time", kOpen, [](Request&) { return json(iso_time()); });
  router.on("GET", "/visits", kOpen, [&x](Request&) { return json(x.presence.size()); });
  router.on("GET", "/infoPush", kOpen, [](Request&) { return json::array(); });

  // Placeholder for missing pictures.
  router.on("GET", "/image/blank.png", kOpen, [](Request&) {
    static const Buffer kPixel = base64_decode(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5E"
        "rkJggg==");
    Response out;
    out.header("content-type", "image/png").header("cache-control", "public, max-age=86400");
    out.body = as_text(kPixel);
    return out;
  });

  // Available before sign-in: used by the website's front page and the client mod's server list.
  router.on("GET", "/nebula/info", kOpen, [&x](Request&) {
    return json{{"nebula", 1},
                {"name", x.config.server_name},
                {"photon", x.config.photon_address()},
                {"players", x.players()},
                {"registration", x.config.allow_registration}};
  });

  // VRC+ is free for everyone when freeVrcPlus is on. Nothing is charged and no payment service is
  // contacted; Steam's calls are answered so that the game carries on.
  const auto plan = [] {
    return json{{"id", "nebula.vrcplus"},
                {"steamItemId", ""},
                {"amount", 0},
                {"description", "VRC+ (free here)"},
                {"period", "year"},
                {"tier", 1}};
  };
  // The game decodes this as a list, so an object fails with "Could not decode list".
  router.on("GET", "/auth/user/subscription", kMember, [](Request&) { return json::array(); });
  router.on("GET", "/subscriptions", kMember, [plan](Request&) { return json::array({plan()}); });
  router.on("GET", "/auth/user/transactions", kMember, [](Request&) { return json::array(); });
  router.on("GET", "/Steam/transactions", kMember, [](Request&) { return json::array(); });
  router.on("POST", "/steam/transactions", kOpen, [](Request&) { return success("ok"); });
  // Quest builds retry this until it succeeds. There is nothing to synchronize.
  router.on("PUT", "/oculus/transactions/synchronize", kOpen, [](Request&) { return json::array(); });
}

}  // namespace nebula::api
