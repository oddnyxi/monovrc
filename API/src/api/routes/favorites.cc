// SPDX-License-Identifier: GPL-3.0-only
// Favorites and their named groups.
#include <algorithm>
#include <format>

#include "api/context.h"
#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr std::string_view kTypes[] = {"world", "avatar", "friend"};

json view(const Favorite& f) {
  return {{"id", f.id}, {"type", f.type}, {"favoriteId", f.favorite_id}, {"tags", f.tags}};
}

const Favorite& mine(const Context& x, const Request& r) {
  for (const Favorite& f : x.store.favorites) {
    if (f.owner_id == r.me->id && (f.id == r.param("id") || f.favorite_id == r.param("id")))
      return f;
  }
  fail(404, "Favorite not found");
}

/// The groups exist for every user; only their names are stored.
std::vector<json> groups(const Context& x, const User& me, std::string_view wanted) {
  std::vector<json> out;
  for (const auto type : kTypes) {
    if (!wanted.empty() && wanted != type) continue;
    const bool friends = type == "friend";
    for (int i = 0; i < (friends ? 3 : 4); ++i) {
      const std::string name =
          friends ? std::format("group_{}", i) : std::format("{}s{}", type, i + 1);
      const FavoriteGroup* g =
          x.store.favorite_groups.find(std::format("{}/{}/{}", me.id, type, name));
      out.push_back({{"id", "fvgrp_" + md5_uuid(std::format("{}{}{}", me.id, type, name))},
                     {"type", type},
                     {"name", name},
                     {"displayName", g && !g->display_name.empty() ? g->display_name : name},
                     {"ownerId", me.id},
                     {"ownerDisplayName", me.display_name},
                     {"visibility", g && !g->visibility.empty() ? g->visibility : "private"},
                     {"tags", json::array()}});
    }
  }
  return out;
}

std::string group_key(const Request& r) {
  if (r.param("user") != r.me->id) fail(403, "Not yours");
  if (!std::ranges::contains(kTypes, r.param("type"))) fail(400, "Bad favorite type");
  return std::format("{}/{}/{}", r.me->id, r.param("type"), r.param("name"));
}

}  // namespace

void add_favorite_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kMember = Access::member;

  router.on("GET", "/favorites", kMember, [&x](Request& r) {
    const std::string type = r.query.get("type"), tag = r.query.get("tag");
    std::vector<const Favorite*> list;
    for (const Favorite& f : x.store.favorites) {
      if (f.owner_id == r.me->id && (type.empty() || f.type == type) &&
          (tag.empty() || std::ranges::contains(f.tags, tag))) {
        list.push_back(&f);
      }
    }
    return Context::page(list, r.query, [](const Favorite* f) { return view(*f); });
  });
  router.on("POST", "/favorites", kMember, [&x](Request& r) {
    Favorite f{new_id("fvrt"), r.text("type"), r.text("favoriteId"), r.me->id, {}};
    if (!std::ranges::contains(kTypes, f.type)) fail(400, "Bad favorite type");
    if (f.favorite_id.empty() || f.favorite_id.size() > 64) fail(400, "Bad favorite id");
    for (const Favorite& have : x.store.favorites) {
      if (have.owner_id == f.owner_id && have.favorite_id == f.favorite_id) {
        fail(400, "You already have that favorited");
      }
    }
    if (const auto it = r.body.find("tags"); it != r.body.end() && it->is_array()) {
      for (const json& t : *it) {
        if (t.is_string() && f.tags.size() < 4) f.tags.push_back(cut(t.get<std::string>(), 64));
      }
    }
    return view(x.store.save(std::move(f)));
  });
  router.on("GET", "/favorites/:id", kMember, [&x](Request& r) { return view(mine(x, r)); });
  router.on("DELETE", "/favorites/:id", kMember, [&x](Request& r) {
    x.store.erase(mine(x, r));
    return success("Favorite removed");
  });

  router.on("GET", "/favorite/groups", kMember, [&x](Request& r) {
    return Context::page(groups(x, *r.me, r.query.get("type")), r.query,
                         [](const json& g) { return g; });
  });
  router.on("GET", "/favorite/group/:type/:name/:user", kMember, [&x](Request& r) {
    group_key(r);
    for (const json& g : groups(x, *r.me, r.param("type"))) {
      if (g["name"] == r.param("name")) return g;
    }
    fail(404, "Favorite group not found");
  });
  router.on("PUT", "/favorite/group/:type/:name/:user", kMember, [&x](Request& r) {
    x.store.save(
        FavoriteGroup{group_key(r), cut(r.text("displayName"), 64), cut(r.text("visibility"), 16)});
    return success("Group updated");
  });
  router.on("DELETE", "/favorite/group/:type/:name/:user", kMember, [&x](Request& r) {
    const std::string key = group_key(r);
    x.store.erase_if(x.store.favorites, [&](const Favorite& f) {
      return f.owner_id == r.me->id && f.type == r.param("type") &&
             std::ranges::contains(f.tags, r.param("name"));
    });
    if (const FavoriteGroup* g = x.store.favorite_groups.find(key)) x.store.erase(*g);
    return success("Group cleared");
  });
  router.on("GET", "/auth/user/favoritelimits", kMember, [](Request&) {
    return json{{"defaultMaxFavoriteGroups", 4},
                {"defaultMaxFavoritesPerGroup", 100},
                {"maxFavoriteGroups", {{"avatar", 4}, {"world", 4}, {"friend", 3}}},
                {"maxFavoritesPerGroup", {{"avatar", 50}, {"world", 100}, {"friend", 150}}}};
  });
}

}  // namespace nebula::api
