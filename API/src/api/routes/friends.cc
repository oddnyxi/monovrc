// SPDX-License-Identifier: GPL-3.0-only
// Friends, friend requests, notifications and invites.
#include <algorithm>
#include <format>

#include "api/context.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr std::string_view kMessageKinds[] = {"message", "response", "request", "requestResponse"};
constexpr int kSlots = 12;

const User& other_person(Context& x, const Request& r) {
  if (r.param("id") == r.me->id) fail(400, "You can't do that to yourself");
  return x.user(r.param("id"));
}

Notification& my_notification(Context& x, const Request& r) {
  Notification* n = x.store.notifications.find(r.param("id"));
  if (!n || n->receiver_id != r.me->id) fail(404, "Notification not found");
  return *n;
}

/// Saved messages for invites: twelve of each kind.
std::string slot_text(const User& u, std::string_view kind, int slot) {
  if (const auto k = u.messages.find(std::string(kind)); k != u.messages.end()) {
    if (const auto s = k->second.find(slot); s != k->second.end() && !s->second.empty()) {
      return s->second;
    }
  }
  return std::format("Message {}", slot + 1);
}
/// The message for the slot number in a request, or nothing if it names none.
std::string chosen_text(const User& u, std::string_view kind, const json& slot) {
  if (!slot.is_number_integer() || slot < 0 || slot >= kSlots) return "";
  return slot_text(u, kind, slot);
}
json slot_view(const User& u, std::string_view kind, int slot) {
  return {{"id", "invm_" + u.id.substr(4)},
          {"messageType", kind},
          {"slot", slot},
          {"message", slot_text(u, kind, slot)},
          {"updatedAt", u.joined},
          {"remainingCooldownMinutes", 0},
          {"canBeUpdated", true}};
}
void check_messages(const Request& r) {
  if (r.param("user") != r.me->id) fail(403, "Not yours");
  if (!std::ranges::contains(kMessageKinds, r.param("kind"))) fail(400, "Bad message type");
}
int slot_number(const Request& r) {
  const auto n = parse_int(r.param("slot"));
  if (!n || *n >= kSlots) fail(400, "Bad slot");
  return static_cast<int>(*n);
}
json all_slots(const Request& r) {
  json out = json::array();
  for (int i = 0; i < kSlots; ++i) out.push_back(slot_view(*r.me, r.param("kind"), i));
  return out;
}

/// The game shows an invite only if it names the world, so the name is always filled in.
json invite_details(Context& x, const User& me, const std::string& to, const std::string& message) {
  std::string location = to.starts_with("wrld_") || to.starts_with("wld_") ? to : "";
  if (location.empty()) {
    if (const auto p = x.presence.find(me.id); p != x.presence.end())
      location = p->second.location();
  }
  if (location.empty()) fail(400, "You need to be in a world to invite someone");
  const Content* w = x.store.worlds.find(location.substr(0, location.find(':')));
  json out{{"worldId", location}, {"worldName", w ? w->name : "a world"}};
  if (!message.empty()) out["inviteMessage"] = message;
  return out;
}

json as_object(const json& v) {
  const json parsed =
      v.is_string() ? json::parse(v.get_ref<const std::string&>(), nullptr, false) : v;
  return parsed.is_object() ? parsed : json::object();
}

}  // namespace

void add_friend_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kMember = Access::member;

  router.on("GET", "/auth/user/friends", kMember, [&x](Request& r) {
    const bool offline = r.query.get("offline") == "true";
    std::vector<const User*> list;
    for (const auto& id : x.store.friends(r.me->id)) {
      const auto p = x.presence.find(id);
      const bool playing = p != x.presence.end() && p->second.in_game;
      if (playing != offline) {
        if (const User* u = x.store.users.find(id)) list.push_back(u);
      }
    }
    return Context::page(list, r.query, [&](const User* u) { return x.views.user(*u, r.me); });
  });
  router.on("DELETE", "/auth/user/friends/:id", kMember, [&x](Request& r) {
    x.store.unfriend(r.me->id, r.param("id"));
    x.pipeline.send(r.param("id"), "friend-delete", {{"userId", r.me->id}});
    return success("Friendship destroyed");
  });
  router.on("GET", "/user/:id/friendStatus", kMember, [&x](Request& r) {
    const std::string& me = r.me->id;
    const std::string& them = r.param("id");
    const auto asked = [&](const std::string& from, const std::string& to) {
      return from != to && std::ranges::any_of(x.store.notifications, [&](const Notification& n) {
               return n.type == "friendRequest" && n.sender_id == from && n.receiver_id == to;
             });
    };
    return json{{"isFriend", x.store.are_friends(me, them)},
                {"outgoingRequest", asked(me, them)},
                {"incomingRequest", asked(them, me)}};
  });
  router.on("POST", "/user/:id/friendRequest", kMember, [&x](Request& r) {
    const User& u = other_person(x, r);
    if (x.store.are_friends(r.me->id, u.id)) fail(400, "Users are already friends!");
    // A repeated request changes nothing.
    for (const Notification& n : x.store.notifications) {
      if (n.type == "friendRequest" && n.sender_id == r.me->id && n.receiver_id == u.id) {
        return Context::view(n);
      }
    }
    return x.notify(*r.me, u, "friendRequest", "", {});
  });
  router.on("DELETE", "/user/:id/friendRequest", kMember, [&x](Request& r) {
    x.store.erase_if(x.store.notifications, [&](const Notification& n) {
      return n.type == "friendRequest" && n.sender_id == r.me->id && n.receiver_id == r.param("id");
    });
    return success("Friendship request deleted");
  });

  router.on("POST", "/user/:id/notification", kMember, [&x](Request& r) {
    const User& to = other_person(x, r);
    const std::string type = r.text("type");
    json details = as_object(r.body.value("details", json()));
    if (type == "invite") {
      details.update(invite_details(x, *r.me, details.value("worldId", ""),
                                    details.value("inviteMessage", "")));
    } else if (type == "requestInvite") {
      if (!details.contains("platform")) details["platform"] = "standalonewindows";
    } else if (type != "inviteResponse" && type != "requestInviteResponse") {
      fail(400, "Unsupported notification type");
    }
    return x.notify(*r.me, to, type, r.text("message"), details);
  });
  router.on("POST", "/invite/:id/response", kMember, [&x](Request& r) {
    Notification& n = my_notification(x, r);
    const bool invite = n.type == "invite";
    if (!invite && n.type != "requestInvite") fail(400, "That cannot be answered");
    n.seen = true;
    x.store.save(n);
    const std::string text = chosen_text(*r.me, invite ? "response" : "requestResponse",
                                         r.body.value("responseSlot", json()));
    return x.notify(
        *r.me, x.user(n.sender_id), invite ? "inviteResponse" : "requestInviteResponse", "",
        {{"inResponseTo", n.id}, {invite ? "responseMessage" : "requestMessage", text}});
  });
  // "Invite me" on the website: the invite arrives in the user's own game, and accepting it takes
  // them there.
  router.on("POST", "/invite/myself/to/:location", kMember, [&x](Request& r) {
    const std::string& location = r.param("location");
    const auto at = location.find(':');
    const Content* w =
        at == std::string::npos ? nullptr : x.store.worlds.find(location.substr(0, at));
    if (!w) fail(404, "World not found");
    const std::string instance = location.substr(at + 1);
    const bool sane = !instance.empty() && instance.size() <= 200 &&
                      instance.find_first_not_of(
                          "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"
                          "0123456789_()~-") == std::string::npos;
    if (!sane || !x.views.may_see(w->id, instance, r.me)) fail(403, "That instance is private");
    if (!x.pipeline.in_game(r.me->id)) fail(400, "Start the game first, then try again");
    return x.notify(*r.me, *r.me, "invite", "", {{"worldId", location}, {"worldName", w->name}});
  });
  router.on("POST", "/invite/:id", kMember, [&x](Request& r) {
    const User& to = other_person(x, r);
    const std::string where =
        r.text("instanceId").empty() ? r.text("worldId") : r.text("instanceId");
    return x.notify(
        *r.me, to, "invite", "",
        invite_details(x, *r.me, where,
                       chosen_text(*r.me, "message", r.body.value("messageSlot", json()))));
  });
  router.on("POST", "/requestInvite/:id", kMember, [&x](Request& r) {
    const User& to = other_person(x, r);
    const json slot = r.body.value("messageSlot", r.body.value("requestSlot", json()));
    json details{{"platform", "standalonewindows"}};
    if (const std::string text = chosen_text(*r.me, "request", slot); !text.empty()) {
      details["requestMessage"] = text;
    }
    return x.notify(*r.me, to, "requestInvite", "", details);
  });

  router.on("GET", "/auth/user/notifications", kMember, [&x](Request& r) {
    const std::string type = r.query.get("type");
    std::vector<const Notification*> list;
    for (const Notification& n : x.store.notifications) {
      if (n.receiver_id == r.me->id && (type.empty() || type == "all" || type == n.type)) {
        list.push_back(&n);
      }
    }
    return Context::page(list, r.query, [](const Notification* n) { return Context::view(*n); });
  });
  router.on("PUT", "/auth/user/notifications/clear", kMember, [&x](Request& r) {
    x.store.erase_if(x.store.notifications,
                     [&](const Notification& n) { return n.receiver_id == r.me->id; });
    x.pipeline.send_to_website(r.me->id, "clear-notification", "");
    return success("Notifications cleared");
  });
  router.on("PUT", "/auth/user/notifications/:id/see", kMember, [&x](Request& r) {
    Notification& n = my_notification(x, r);
    n.seen = true;
    x.store.save(n);
    x.pipeline.send_to_website(r.me->id, "see-notification", n.id);
    return Context::view(n);
  });
  router.on("PUT", "/auth/user/notifications/:id/hide", kMember, [&x](Request& r) {
    const Notification& n = my_notification(x, r);
    const json was = Context::view(n);
    x.store.erase(n);
    x.pipeline.send_to_website(r.me->id, "hide-notification", was["id"]);
    return was;
  });
  router.on("PUT", "/auth/user/notifications/:id/accept", kMember, [&x](Request& r) {
    const Notification& n = my_notification(x, r);
    if (n.type != "friendRequest") fail(400, "Not a friend request");
    const User& other = x.user(n.sender_id);
    const User& me = *r.me;
    x.store.erase(n);
    x.store.befriend(me.id, other.id);
    x.pipeline.send(other.id, "friend-add",
                    {{"userId", me.id}, {"user", x.views.user(me, &other)}});
    x.pipeline.send(me.id, "friend-add",
                    {{"userId", other.id}, {"user", x.views.user(other, &me)}});
    return success("Friendship accepted");
  });

  router.on("GET", "/message/:user/:kind", kMember, [](Request& r) {
    check_messages(r);
    return all_slots(r);
  });
  router.on("GET", "/message/:user/:kind/:slot", kMember, [](Request& r) {
    check_messages(r);
    return slot_view(*r.me, r.param("kind"), slot_number(r));
  });
  router.on("PUT|DELETE", "/message/:user/:kind/:slot", kMember, [&x](Request& r) {
    check_messages(r);
    r.me->messages[r.param("kind")][slot_number(r)] =
        r.method == "PUT" ? cut(r.text("message"), 64) : "";
    x.store.save(*r.me);
    return all_slots(r);
  });
}

}  // namespace nebula::api
