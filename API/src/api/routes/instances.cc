// SPDX-License-Identifier: GPL-3.0-only
// Instances, travelling to them, and reporting the current location.
#include "api/context.h"
#include "base/crypto.h"

namespace nebula::api {

void add_instance_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kMember = Access::member;

  struct Place {
    const Content& world;
    std::string instance;
  };
  const auto place = [&x](const Request& r) {
    const std::string& location = r.param("location");
    const auto at = location.find(':');
    if (at == std::string::npos) fail(400, "Bad location");
    return Place{x.content.find(ContentKind::world, location.substr(0, at)),
                 location.substr(at + 1)};
  };

  router.on("GET", "/instances/:location", kMember, [&x, place](Request& r) {
    const Place p = place(r);
    return x.views.instance(p.world, p.instance, r.me);
  });
  router.on("GET", "/instances/:location/shortName", kMember, [place](Request& r) {
    const Place p = place(r);
    return json{{"shortName", Views::short_name(p.world.id, p.instance)}, {"secureName", ""}};
  });

  const auto travel = [place](Request& r) {
    const Place p = place(r);
    return json{{"token", random_hex(24)},
                {"version", 2},
                {"canRequestInvite", false},
                {"canModerateInstance", InstanceName(p.instance).owner == r.me->id},
                {"location", p.world.id + ":" + p.instance}};
  };
  router.on("GET", "/instances/:location/join", kMember, travel);
  router.on("GET|POST", "/travel/:location/token", kMember, travel);
  router.on("POST", "/travel/:location/request", kMember, travel);
  router.on("POST", "/travel/:location/refresh", kMember, travel);

  const auto arrived = [&x](Request& r) {
    x.set_presence(*r.me, r.text("worldId"), false);
    return success("Ok");
  };
  router.on("PUT", "/visits", kMember, arrived);
  router.on("PUT", "/joins", kMember, arrived);
}

}  // namespace nebula::api
