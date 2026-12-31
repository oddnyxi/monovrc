// SPDX-License-Identifier: GPL-3.0-only
// Blocks and mutes between players, and staff actions on accounts.
#include <algorithm>
#include <format>
#include <random>

#include "api/context.h"
#include "base/crypto.h"
#include "base/log.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr Log kLog{"api"};

json view(const Context& x, const Moderation& m) {
  const auto name = [&](const std::string& id) {
    const User* u = x.store.users.find(id);
    return u ? u->display_name : "";
  };
  return {{"id", m.id},
          {"type", m.type},
          {"sourceUserId", m.source_id},
          {"sourceDisplayName", name(m.source_id)},
          {"targetUserId", m.target_id},
          {"targetDisplayName", name(m.target_id)},
          {"created", m.created}};
}

template <class F>
json list(const Context& x, F&& wanted) {
  json out = json::array();
  for (const Moderation& m : x.store.moderations) {
    if (wanted(m)) out.push_back(view(x, m));
  }
  return out;
}

json record(Context& x, const User& me, const std::string& target, const std::string& type) {
  const User& t = x.user(target);
  if (type.empty()) fail(400, "Which kind of moderation?");
  for (const Moderation& m : x.store.moderations) {
    if (m.source_id == me.id && m.target_id == t.id && m.type == type) return view(x, m);
  }
  return view(x, x.store.save(Moderation{new_id("pmod"), cut(type, 24), me.id, t.id, iso_time()}));
}

const Moderation& mine(const Context& x, const Request& r) {
  const Moderation* m = x.store.moderations.find(r.param("id"));
  if (!m || m->source_id != r.me->id) fail(404, "Moderation not found");
  return *m;
}

void need(const User& me, Role least) {
  if (me.role >= least) return;
  fail(403, least == Role::admin ? "Only admins can do that" : "Only staff can do that");
}

json ban(Context& x, const User& me, User& target, const std::string& reason) {
  if (target.id == me.id) fail(400, "That's you");
  if (target.role >= me.role) {
    fail(403, target.display_name + " has the same rank as you or a higher one");
  }
  target.ban = Ban{reason, me.display_name, iso_time()};
  target.keys.clear();
  x.store.save(target);
  // The Photon server re-checks every player every ten seconds and closes the game's connection.
  x.pipeline.close_user(target.id);
  x.go_offline(target.id);
  kLog.info("staff: ban");
  return success(target.display_name + " is banned");
}

// Signs someone out everywhere and closes their game's connection.
void force_logout(Context& x, const User& me, User& target) {
  if (target.role >= me.role) {
    fail(403, target.display_name + " has the same rank as you or a higher one");
  }
  target.keys.clear();
  x.store.save(target);
  x.end_sessions(target.id);
  x.pipeline.close_user(target.id);
  x.go_offline(target.id);
  kLog.info("staff: force logout");
}

}  // namespace

void add_moderation_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kMember = Access::member;

  router.on("GET", "/auth/user/moderations", kMember, [](Request&) { return json::array(); });
  router.on("GET", "/auth/user/playermoderations", kMember, [&x](Request& r) {
    return list(x, [&](const Moderation& m) { return m.source_id == r.me->id; });
  });
  router.on("GET", "/auth/user/playermoderated", kMember, [&x](Request& r) {
    return list(x, [&](const Moderation& m) { return m.target_id == r.me->id; });
  });
  router.on("POST", "/auth/user/playermoderations", kMember,
            [&x](Request& r) { return record(x, *r.me, r.text("moderated"), r.text("type")); });
  router.on("DELETE", "/auth/user/playermoderations", kMember, [&x](Request& r) {
    x.store.erase_if(x.store.moderations,
                     [&](const Moderation& m) { return m.source_id == r.me->id; });
    return success("All moderations removed");
  });
  router.on("GET", "/auth/user/playermoderations/:id", kMember,
            [&x](Request& r) { return view(x, mine(x, r)); });
  router.on("DELETE", "/auth/user/playermoderations/:id", kMember, [&x](Request& r) {
    x.store.erase(mine(x, r));
    return success("Moderation removed");
  });
  router.on("PUT", "/auth/user/unplayermoderate", kMember, [&x](Request& r) {
    x.store.erase_if(x.store.moderations, [&](const Moderation& m) {
      return m.source_id == r.me->id && m.target_id == r.text("moderated") &&
             m.type == r.text("type");
    });
    return success("Ok");
  });
  // The client records a warning or kick here. The Photon server enforces it.
  router.on("POST", "/user/:id/moderations", kMember, [&x](Request& r) {
    const std::string type = r.text("type").empty() ? r.text("moderationType") : r.text("type");
    kLog.info("moderation request");
    // These type names are guesses until a trace shows what the client sends.
    if (type == "ban") {
      need(*r.me, Role::moderator);
      ban(x, *r.me, x.user(r.param("id")), one_line(r.text("reason"), 200));
    } else if (type == "logout" || type == "forcelogout") {
      need(*r.me, Role::moderator);
      force_logout(x, *r.me, x.user(r.param("id")));
    }
    return record(x, *r.me, r.param("id"), type);
  });
  router.on("GET", "/user/:id/moderations", kMember, [&x](Request& r) {
    return list(x, [&](const Moderation& m) {
      return m.source_id == r.me->id && m.target_id == r.param("id");
    });
  });

  router.on("GET", "/nebula/bans", kMember, [&x](Request& r) {
    need(*r.me, Role::moderator);
    json out = json::array();
    for (const User& u : x.store.users) {
      if (!u.ban) continue;
      out.push_back({{"id", u.id},
                     {"displayName", u.display_name},
                     {"reason", u.ban->reason},
                     {"by", u.ban->by},
                     {"at", u.ban->at}});
    }
    return out;
  });
  router.on("POST", "/nebula/staff", kMember, [&x](Request& r) {
    const std::string what = r.text("do"), text = one_line(r.text("text"), 200);
    if (what == "ban") {
      need(*r.me, Role::moderator);
      return ban(x, *r.me, x.user(r.text("user")), text);
    }
    if (what == "unban") {
      need(*r.me, Role::moderator);
      User& u = x.user(r.text("user"));
      if (!u.ban) fail(400, u.display_name + " isn't banned");
      u.ban.reset();
      x.store.save(u);
      kLog.info("staff: unban");
      return success(u.display_name + " can come back");
    }
    if (what == "announce") {
      need(*r.me, Role::admin);
      if (text.empty()) fail(400, "Write something first");
      x.pipeline.announce("nebula-notice", {{"by", r.me->display_name}, {"text", text}});
      kLog.info("staff: announcement");
      return success("Everyone was told");
    }
    fail(400, "Unknown command");
  });
  // An admin appears in the player's world, acts, and leaves.
  router.on("POST", "/nebula/visit", kMember, [&x](Request& r) {
    need(*r.me, Role::admin);
    const std::string what = r.text("do"), reason = one_line(r.text("text"), 200);
    User& target = x.user(r.text("user"));
    if (what != "warp" && what != "logout" && what != "ban" && what != "jumpscare" && what != "oof") fail(400, "Unknown command");
    if (target.id == r.me->id) fail(400, "That's you");
    if (target.role >= r.me->role) {
      fail(403, target.display_name + " has the same rank as you or a higher one");
    }
    // The admin's own web session says who joins. No password is involved.
    IdentityPtr who = x.identity(r.me->id, Context::token_of(r));
    if (!who || !x.visit) fail(503, "Can't join right now");

    std::string warp, dismissal;
    std::function<void()> act;
    std::vector<Buffer> voice;
    if (what == "warp") {
      const auto p = x.presence.find(target.id);
      if (p == x.presence.end() || p->second.world_id.empty()) {
        fail(400, target.display_name + " isn't in a world");
      }
      std::random_device random;
      warp = std::format("{}:{}~region(us)", p->second.world_id, 10000 + random() % 90000);
    } else if (what == "oof") {
      const auto p = x.presence.find(target.id);
      if (p == x.presence.end() || p->second.world_id.empty()) {
        fail(400, target.display_name + " isn't in a world");
      }
      warp = "oof";
    } else if (what == "jumpscare") {
      const auto p = x.presence.find(target.id);
      if (p == x.presence.end() || p->second.world_id.empty()) {
        fail(400, target.display_name + " isn't in a world");
      }
      // The website sends at most five seconds of 20 ms Opus frames.
      const auto it = r.body.find("frames");
      if (it != r.body.end() && it->is_array() && it->size() <= 250) {
        for (const auto& f : *it) {
          if (!f.is_string()) fail(400, "Bad sound");
          Buffer bytes = base64_decode(f.get_ref<const std::string&>());
          if (bytes.empty() || bytes.size() > 400) fail(400, "Bad sound");
          voice.push_back(std::move(bytes));
        }
      }
      if (voice.empty()) fail(400, "Choose a sound first");
    } else {
      dismissal = std::format("{} {}{}{}", r.me->display_name,
                              what == "ban" ? "banned you" : "signed you out",
                              reason.empty() ? "" : ": ", reason);
      // Looked up again when it runs: ranks may have changed in the meantime.
      act = [&x, what, reason, by = r.me->id, id = target.id] {
        try {
          const User& me = x.user(by);
          if (me.role < Role::admin) return;
          if (what == "ban") {
            ban(x, me, x.user(id), reason);
          } else {
            force_logout(x, me, x.user(id));
          }
        } catch (const std::exception&) {
          kLog.info("visit: action failed");
        }
      };
    }
    x.visit(std::move(who), target.id, std::move(warp), std::move(act), std::move(dismissal),
            std::move(voice));
    return success("Joining " + target.display_name);
  });
}

}  // namespace nebula::api
