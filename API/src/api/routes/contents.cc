// SPDX-License-Identifier: GPL-3.0-only
// Avatars and worlds: lists, wearing, and managing the user's own.
#include <algorithm>

#include "api/context.h"
#include "base/text.h"

namespace nebula::api {
namespace {

/// The avatar or world records behind a user's favorites.
std::vector<const Content*> favorites(const Context& x, const User& me, ContentKind kind) {
  const std::string_view type = kind == ContentKind::world ? "world" : "avatar";
  std::vector<const Content*> out;
  for (const Favorite& f : x.store.favorites) {
    if (f.owner_id != me.id || f.type != type) continue;
    const Content* c = x.store.contents(kind).find(f.favorite_id);
    if (c && x.content.visible(*c, &me)) out.push_back(c);
  }
  return out;
}

void add_avatars(Router& router, Context& x) {
  constexpr auto kMember = Access::member;
  constexpr auto kAvatar = ContentKind::avatar;

  const auto wearable = [&x](const User& me, const std::string& id) -> const Content& {
    const Content& a = x.content.see(kAvatar, id, me);
    if (a.packages.empty()) fail(400, "Nothing has been uploaded for this avatar yet");
    return a;
  };
  const auto wear = [&x, wearable](User& me, const std::string& id) {
    me.avatar = wearable(me, id).id;
    x.store.save(me);
    return x.profile_changed(me);
  };

  router.on("GET", "/avatars", kMember, [&x](Request& r) {
    auto found = x.content.list(kAvatar, *r.me, r.query);
    // Only your own avatars and the ones uploaded by the VRChat account.
    std::erase_if(found, [&](const Content* c) { return c->author_id != r.me->id && c->author_name != "VRChat"; });
    return Context::page(found, r.query,
                         [&](const Content* a) { return x.views.avatar(*a); });
  });
  router.on("POST", "/avatars", kMember, [&x](Request& r) {
    return x.views.avatar(x.store.save(x.content.draft(kAvatar, *r.me, r)));
  });
  router.on("GET", "/avatars/licensed", kMember, [](Request&) { return json::array(); });
  router.on("GET", "/avatars/favorites", kMember, [&x](Request& r) {
    return Context::page(favorites(x, *r.me, kAvatar), r.query,
                         [&](const Content* a) { return x.views.avatar(*a); });
  });
  router.on("GET", "/avatars/:id", kMember, [&x](Request& r) {
    return x.views.avatar(x.content.see(kAvatar, r.param("id"), *r.me));
  });
  router.on("PUT", "/avatars/:id", kMember, [&x](Request& r) {
    Content next = x.content.own(kAvatar, r.param("id"), *r.me);
    x.content.edit(next, *r.me, r);
    const Content& a = x.store.save(std::move(next));
    // Users who wear this avatar get the new build.
    for (const User& u : x.store.users) {
      if (u.avatar == a.id && x.presence.contains(u.id)) x.profile_changed(u);
    }
    return x.views.avatar(a);
  });
  router.on("DELETE", "/avatars/:id", kMember, [&x](Request& r) {
    const Content& a = x.content.removable(kAvatar, r.param("id"), *r.me);
    const std::string id = a.id;
    json was = x.views.avatar(a);
    was["releaseStatus"] = "hidden";
    x.content.remove(a);
    const std::string spare = x.store.default_avatar();
    for (User& u : x.store.users) {
      const bool worn = u.avatar == id;
      if (!worn && u.fallback_avatar != id) continue;
      if (worn) u.avatar = spare;
      if (u.fallback_avatar == id) u.fallback_avatar.clear();
      x.store.save(u);
      if (worn && x.presence.contains(u.id)) x.profile_changed(u);
    }
    return was;
  });
  router.on("PUT", "/avatars/:id/select", kMember,
            [wear](Request& r) { return wear(*r.me, r.param("id")); });
  // Shown to others while the real avatar loads, or when they hide it.
  router.on("PUT", "/avatars/:id/selectFallback", kMember, [&x, wearable](Request& r) {
    r.me->fallback_avatar = wearable(*r.me, r.param("id")).id;
    x.store.save(*r.me);
    return x.profile_changed(*r.me);
  });
  router.on("GET", "/users/:id/avatar", kMember, [&x](Request& r) {
    return x.views.avatar(x.content.see(kAvatar, x.user(r.param("id")).avatar, *r.me));
  });
  router.on("PUT", "/users/:id/avatar", kMember, [wear](Request& r) {
    if (r.param("id") != r.me->id) fail(403, "You can only edit yourself");
    return wear(*r.me, r.text("avatarId"));
  });
}

void add_worlds(Router& router, Context& x) {
  constexpr auto kMember = Access::member;
  constexpr auto kWorld = ContentKind::world;

  const auto list = [&x](Request& r) {
    return Context::page(x.content.list(kWorld, *r.me, r.query), r.query,
                         [&](const Content* w) { return x.views.world(*w, false, r.me); });
  };
  for (const char* path : {"/worlds", "/worlds/active", "/worlds/recent"}) {
    router.on("GET", path, kMember, list);
  }
  router.on("POST", "/worlds", kMember, [&x](Request& r) {
    return x.views.world(x.store.save(x.content.draft(kWorld, *r.me, r)), true);
  });
  router.on("GET", "/worlds/favorites", kMember, [&x](Request& r) {
    return Context::page(favorites(x, *r.me, kWorld), r.query,
                         [&](const Content* w) { return x.views.world(*w, false, r.me); });
  });
  router.on("GET", "/worlds/:id", kMember, [&x](Request& r) {
    // The website and the uploader are told the real author.
    const bool from_game = !r.has_header("x-nebula-site") && !r.has_header("x-nebula-uploader") &&
                           !r.has_header("x-sdk-version");
    return x.views.world(x.content.see(kWorld, r.param("id"), *r.me), true, r.me, from_game);
  });
  router.on("PUT", "/worlds/:id", kMember, [&x](Request& r) {
    Content next = x.content.own(kWorld, r.param("id"), *r.me);
    x.content.edit(next, *r.me, r);
    return x.views.world(x.store.save(std::move(next)), true);
  });
  router.on("DELETE", "/worlds/:id", kMember, [&x](Request& r) {
    const Content& w = x.content.removable(kWorld, r.param("id"), *r.me);
    const std::string id = w.id;
    x.content.remove(w);
    for (User& u : x.store.users) {
      if (u.home_location != id) continue;
      u.home_location.clear();
      x.store.save(u);
    }
    return success("World deleted");
  });
  router.on("GET", "/worlds/:id/metadata", kMember, [&x](Request& r) {
    return json{{"id", x.content.see(kWorld, r.param("id"), *r.me).id},
                {"metadata", json::object()}};
  });
  router.on("GET", "/worlds/:id/publish", kMember, [&x](Request& r) {
    const Content* w = x.store.worlds.find(r.param("id"));
    const bool can = !w || w->author_id == r.me->id;
    // "canPubilsh" is a misspelling in the specification.
    return json{{"canPublish", can}, {"canPubilsh", can}};
  });
  router.on("PUT|DELETE", "/worlds/:id/publish", kMember, [&x](Request& r) {
    Content& w = x.content.own(kWorld, r.param("id"), *r.me);
    const bool publish = r.method == "PUT";
    if (publish && w.packages.empty()) fail(400, "Upload the world first");
    w.is_public = publish;
    if (publish && w.published.empty()) w.published = iso_time();
    x.store.save(w);
    return x.views.world(w, true);
  });
  // Knowing a private instance's id implies an invite; the lists never show it to others.
  router.on("GET", "/worlds/:id/:instance", kMember, [&x](Request& r) {
    return x.views.instance(x.content.see(kWorld, r.param("id"), *r.me), r.param("instance"), r.me);
  });
}

}  // namespace

void add_content_routes(Router& router, Context& context) {
  add_avatars(router, context);
  add_worlds(router, context);
}

}  // namespace nebula::api
