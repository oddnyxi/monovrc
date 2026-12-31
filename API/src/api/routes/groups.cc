// SPDX-License-Identifier: GPL-3.0-only
// Player groups: create, find, join and leave.
#include <algorithm>

#include "api/context.h"
#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr int kMaxOwned = 5;

bool member(const Group& g, const User& u) {
  return std::ranges::contains(g.members, u.id);
}

json view(const Context& x, const Group& g, const User& me) {
  const User* owner = x.store.users.find(g.owner_id);
  const Group* shown = x.group_of(me);
  return {{"id", g.id},
          {"name", g.name},
          {"shortCode", g.short_code},
          {"description", g.description},
          {"ownerId", g.owner_id},
          {"ownerDisplayName", owner ? owner->display_name : ""},
          {"memberCount", g.members.size()},
          {"createdAt", g.created},
          {"privacy", "default"},
          {"joinState", "open"},
          {"membershipStatus", member(g, me) ? "member" : "inactive"},
          {"isRepresenting", shown && shown->id == g.id}};
}

Group& find(Context& x, const Request& r) {
  Group* g = x.store.groups.find(r.param("id"));
  if (!g) fail(404, "Group not found");
  return *g;
}

}  // namespace

void add_group_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kMember = Access::member;

  router.on("GET", "/groups", kMember, [&x](Request& r) {
    const std::string query = lower(r.query.get("query"));
    std::vector<const Group*> found;
    for (const Group& g : x.store.groups) {
      if (contains(lower(g.name), query) || lower(g.short_code) == query) found.push_back(&g);
    }
    std::ranges::stable_sort(found, std::greater(),
                             [](const Group* g) { return g->members.size(); });
    return Context::page(found, r.query, [&](const Group* g) { return view(x, *g, *r.me); });
  });
  router.on("POST", "/groups", kMember, [&x](Request& r) {
    Group g{new_id("grp"),
            clean_text(r.text("name"), 65),
            upper(trim(r.text("shortCode"))),
            clean_text(r.text("description"), 250),
            r.me->id,
            iso_time(),
            {r.me->id}};
    if (g.name.size() < 3 || g.name.size() > 64) fail(400, "Group names need 3-64 characters");
    const bool code_ok = g.short_code.size() >= 3 && g.short_code.size() <= 6 &&
                         std::ranges::all_of(g.short_code, [](char c) {
                           return (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
                         });
    if (!code_ok) fail(400, "Short codes need 3-6 letters or digits");
    int owned = 0;
    for (const Group& other : x.store.groups) {
      if (other.short_code == g.short_code) fail(400, "That short code is taken");
      owned += other.owner_id == r.me->id;
    }
    if (owned >= kMaxOwned) fail(400, "You can own up to 5 groups");
    return view(x, x.store.save(std::move(g)), *r.me);
  });
  router.on("GET", "/groups/:id", kMember, [&x](Request& r) { return view(x, find(x, r), *r.me); });
  router.on("DELETE", "/groups/:id", kMember, [&x](Request& r) {
    const Group& g = find(x, r);
    if (g.owner_id != r.me->id && !r.me->staff()) fail(403, "Only the owner can delete a group");
    x.store.erase(g);
    return success("Group deleted");
  });
  router.on("GET", "/groups/:id/members", kMember, [&x](Request& r) {
    std::vector<const User*> people;
    for (const auto& id : find(x, r).members) {
      if (const User* u = x.store.users.find(id)) people.push_back(u);
    }
    return Context::page(people, r.query, [&](const User* u) { return x.views.user(*u, r.me); });
  });
  // The group shown on the user's nameplate.
  router.on("PUT", "/groups/:id/representation", kMember, [&x](Request& r) {
    const Group& g = find(x, r);
    if (!member(g, *r.me)) fail(400, "Join this group first");
    r.me->represents = r.body.value("isRepresenting", true) ? g.id : "";
    x.store.save(*r.me);
    return view(x, g, *r.me);
  });
  router.on("POST", "/groups/:id/join", kMember, [&x](Request& r) {
    Group& g = find(x, r);
    if (member(g, *r.me)) fail(400, "Already a member of this group");
    g.members.push_back(r.me->id);
    x.store.save(g);
    return view(x, g, *r.me);
  });
  router.on("POST", "/groups/:id/leave", kMember, [&x](Request& r) {
    Group& g = find(x, r);
    if (g.owner_id == r.me->id) fail(400, "You own this group. Delete it instead");
    if (!std::erase(g.members, r.me->id)) fail(400, "Not a member of this group");
    x.store.save(g);
    return view(x, g, *r.me);
  });
  router.on("GET", "/users/:id/groups", kMember, [&x](Request& r) {
    const User& u = x.user(r.param("id"));
    json out = json::array();
    for (const Group& g : x.store.groups) {
      if (member(g, u)) out.push_back(view(x, g, *r.me));
    }
    return out;
  });
}

}  // namespace nebula::api
