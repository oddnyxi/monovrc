// SPDX-License-Identifier: GPL-3.0-only
// Profiles, user search, and account deletion.
#include <algorithm>

#include "api/context.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr std::string_view kStatuses[] = {"active", "join me", "ask me", "busy", "offline"};

void edit_text(const Request& r, const char* key, std::string& field, std::size_t max) {
  const auto it = r.body.find(key);
  if (it != r.body.end() && it->is_string()) field = cut(it->get_ref<const std::string&>(), max);
}

Task<Response> edit_user(Context& x, Request& r) {
  if (r.param("id") != r.me->id) fail(403, "You can only edit yourself");
  User* me = r.me;
  if (r.body.contains("password")) {
    const std::string id = me->id;
    if (!co_await x.check_credentials(me->username, r.text("currentPassword"))) {
      fail(400, "Your current password is wrong");
    }
    const auto [salt, hash] = co_await x.new_password(r.text("password"));
    me = &x.user(id);
    me->salt = salt;
    me->password_hash = hash;
    me->keys.clear();
    x.end_sessions(id, r.token);  // signs out every other device
  }
  edit_text(r, "statusDescription", me->status_description, 32);
  edit_text(r, "bio", me->bio, 512);
  edit_text(r, "homeLocation", me->home_location, 128);
  if (const std::string s = r.text("status"); std::ranges::contains(kStatuses, s) && s != "offline") me->status = s;
  if (const auto it = r.body.find("bioLinks"); it != r.body.end() && it->is_array()) {
    me->bio_links.clear();
    for (const json& link : *it) {
      if (link.is_string() && me->bio_links.size() < 3)
        me->bio_links.push_back(cut(link.get<std::string>(), 256));
    }
  }
  if (const auto it = r.body.find("allowAvatarCopying"); it != r.body.end() && it->is_boolean()) {
    me->allow_avatar_copying = *it;
  }
  if (const auto it = r.body.find("hideAdmin");
      it != r.body.end() && it->is_boolean() && me->role == Role::admin) {
    std::erase(me->tags, "nebula_incognito");
    if (it->get<bool>()) me->tags.emplace_back("nebula_incognito");
  }
  if (const auto it = r.body.find("hideFromSearch");
      it != r.body.end() && it->is_boolean() && me->role == Role::admin) {
    std::erase(me->tags, "nebula_hidden");
    if (it->get<bool>()) me->tags.emplace_back("nebula_hidden");
  }
  x.store.save(*me);
  co_return x.profile_changed(*me);
}

// Requires the password. Deletes the account and everything that belongs to it.
Task<Response> delete_user(Context& x, Request& r) {
  const std::string id = r.me->id;
  if (r.param("id") != id) fail(403, "You can only delete yourself");
  if (!co_await x.check_credentials(r.me->username, r.text("password"))) {
    fail(400, "Your password is wrong");
  }
  User& me = x.user(id);
  Store& s = x.store;
  const auto admins =
      std::ranges::count_if(s.users, [](const User& u) { return u.role == Role::admin; });
  if (me.role == Role::admin && admins == 1) {
    fail(400, "You are the only admin. Make someone else admin first");
  }
  me.picture.reset();
  s.save(me);
  for (const ContentKind kind : {ContentKind::avatar, ContentKind::world}) {
    std::vector<const Content*> mine;
    for (const Content& c : s.contents(kind)) {
      if (c.author_id == id) mine.push_back(&c);
    }
    for (const Content* c : mine) x.content.remove(*c);
  }
  std::vector<const File*> files;
  for (const File& f : s.file_records) {
    if (f.owner_id == id && !x.content.in_use(f.id)) files.push_back(&f);
  }
  for (const File* f : files) x.content.delete_file(*f);

  for (const auto& friend_id : s.friends(id))
    x.pipeline.send(friend_id, "friend-delete", {{"userId", id}});
  x.go_offline(id);
  x.pipeline.close_user(id);
  s.erase_if(s.notifications,
             [&](const Notification& n) { return n.sender_id == id || n.receiver_id == id; });
  s.erase_if(s.moderations,
             [&](const Moderation& m) { return m.source_id == id || m.target_id == id; });
  s.erase_if(s.favorites,
             [&](const Favorite& f) { return f.owner_id == id || f.favorite_id == id; });
  s.erase_if(s.favorite_groups, [&](const FavoriteGroup& g) { return g.id.starts_with(id + "/"); });
  s.erase_if(s.groups, [&](const Group& g) { return g.owner_id == id; });
  for (Group& g : s.groups) {
    if (std::erase(g.members, id)) s.save(g);
  }
  x.end_sessions(id);
  s.erase(x.user(id));
  s.dress_everyone();
  co_return success("Account deleted");
}

}  // namespace

void add_user_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kMember = Access::member;

  router.on("GET", "/users", kMember, [&x](Request& r) {
    const std::string search = lower(r.query.get("search"));
    std::vector<const User*> found;
    // No browsing everyone: players type part of a name and get a short list. Staff see all.
    const bool staff = r.me->role >= Role::moderator;
    if (staff || search.size() >= 3) {
      for (const User& u : x.store.users) {
        if (contains(lower(u.display_name), search) && (u.id == r.me->id || !std::ranges::contains(u.tags, "nebula_hidden"))) found.push_back(&u);
        if (!staff && found.size() >= 20) break;
      }
    }
    return Context::page(found, r.query, [&](const User* u) { return x.views.user(*u, r.me); });
  });
  router.on("GET", "/users/:name/name", kMember, [&x](Request& r) {
    const User* u = x.store.find_user(r.param("name"));
    if (!u || (u->id != r.me->id && std::ranges::contains(u->tags, "nebula_hidden"))) fail(404, "User not found");
    return x.views.user(*u, r.me);
  });
  router.on("GET", "/users/:id/feedback", kMember, [](Request&) { return json::array(); });
  router.on("GET", "/users/:id", kMember,
            [&x](Request& r) {
              const User& u = x.user(r.param("id"));
              if (u.id != r.me->id && std::ranges::contains(u.tags, "nebula_hidden")) fail(404, "User not found");
              return x.views.user(u, r.me);
            });
  const auto edit = [&x](Request& r) { return edit_user(x, r); };
  router.on_async("PUT", "/users/:id", kMember, edit);
  router.on_async("PUT", "/user/:id", kMember, edit);
  router.on_async("PUT", "/user/:id/delete", kMember,
                  [&x](Request& r) { return delete_user(x, r); });
}

}  // namespace nebula::api
