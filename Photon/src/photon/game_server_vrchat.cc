// SPDX-License-Identifier: GPL-3.0-only
// What VRChat's own server adds to Photon: player identity, block and mute state, interest lists
// and moderation.
#include <algorithm>

#include "base/log.h"
#include "photon/game_server.h"
#include "photon/plugin_bridge.h"
#include "photon/staff.h"

namespace nebula::photon {
namespace {

constexpr Log kLog{"photon"};
constexpr std::uint8_t kModerationState = 21;  // executive action: block and mute state
constexpr std::uint8_t kTypeKey = 0, kActorKey = 1, kBlockedKey = 10, kMutedKey = 11;
constexpr std::string_view kFromApi[] = {"user", "avatarDict", "favatarDict"};

struct Moderation {
  bool blocked = false, muted = false;
  bool operator==(const Moderation&) const = default;
};
/// What `who` has done to `about`.
Moderation moderation(const IdentityPtr& who, const Actor& about) {
  if (!who) return {};
  return {std::ranges::contains(who->blocked, about.user_id),
          std::ranges::contains(who->muted, about.user_id)};
}
const IdentityPtr& identity_of(const Actor& a) {
  return a.peer->client->session->identity;
}

bool is_staff(const Client& c) {
  return c.session->identity && c.session->identity->role != "user";
}

Buffer key(std::string_view name) {
  Writer w;
  w.string(name);
  return w.take();
}

}  // namespace

std::vector<Value::Entry> GameServer::honest(const Client& c,
                                             std::vector<Value::Entry> entries) const {
  const auto& who = c.session->identity;
  if (!who) return entries;
  std::erase_if(entries, [&](const auto& e) {
    const auto name = e.first.string();
    return name && std::ranges::contains(kFromApi, *name) && who->profile.contains(*name);
  });
  return entries;
}

void GameServer::add_profile(Properties& properties, const nlohmann::json& profile) const {
  for (const auto& [name, value] : profile.items()) {
    Writer w;
    w.json(value);
    properties.set(key(name), w.data());
  }
}

// Properties the live server adds to every player, for other games to read.
void GameServer::complete_properties(Actor& a) const {
  const Buffer* tag = a.properties.find("s:modTag");
  if (!tag || Value::read(*tag).kind() == Kind::null) {
    a.properties.set(key("modTag"), Writer().string("").data());
  }
  if (!a.properties.has("s:avatarEyeHeight")) {
    a.properties.set(key("avatarEyeHeight"), Writer().short_(1700).data());
  }
  const Buffer id = Writer().string(a.user_id).data();
  a.properties.set(Writer().byte(225).data(), id);
  // The recordings do not show whether this key is a byte or a string, so both are set.
  a.properties.set(key("225"), id);
}

void GameServer::server_event(Client& c, std::uint8_t code, const Buffer& data) {
  send(c, event_message(code, Bytes(data), 0));
}

void GameServer::send_interest(const Room& room, const Actor& to) {
  std::vector<std::int32_t> others;
  for (const auto& [number, a] : room.actors) {
    if (a.get() != &to && (a->peer || a->visiting)) others.push_back(number);
  }
  server_event(client_of(to), ev::kInterest, Writer().ints(others).data());
}

void GameServer::tick() {
  ++beat_;
  plugins_->tick();
  for (const auto& room : std::vector(rooms_)) {
    for (const auto& a : std::vector(room->present())) {
      if (!a->peer) continue;
      if ((beat_ + static_cast<std::uint64_t>(a->number)) % 10 == 0) refresh_identity(a);
      send_interest(*room, *a);
      server_event(client_of(*a), ev::kRateTick, Writer().null().data());
    }
  }
  tick_timer_.expires_after(std::chrono::seconds(1));
  tick_timer_.async_wait([this](const boost::system::error_code& error) {
    if (!error && !stopped_) tick();
  });
}

// The game hides a player until the server has reported whether that player blocked the local one.
// This is sent once per player, and a newcomer also gets both lists in one message.

void GameServer::tell_moderation(const Actor& to, const Actor& about) {
  const Moderation m = moderation(identity_of(about), to);
  Writer w;
  w.byte_dict(4).u8(kTypeKey).byte(kModerationState).u8(kActorKey).int_(about.number);
  w.u8(kBlockedKey).boolean(m.blocked).u8(kMutedKey).boolean(m.muted);
  server_event(client_of(to), ev::kExecutiveAction, w.data());
}

void GameServer::introduce(const Room& room, const Actor& newcomer) {
  std::vector<std::int32_t> blocked, muted;
  for (const auto& a : room.present()) {
    if (a.get() == &newcomer) continue;
    const Moderation m = moderation(identity_of(*a), newcomer);
    if (m.blocked) blocked.push_back(a->number);
    if (m.muted) muted.push_back(a->number);
  }
  Writer w;
  w.byte_dict(3).u8(kTypeKey).byte(kModerationState);
  w.u8(kBlockedKey).ints(blocked).u8(kMutedKey).ints(muted);
  server_event(client_of(newcomer), ev::kExecutiveAction, w.data());
  for (const auto& a : room.present()) {
    if (a.get() == &newcomer) continue;
    tell_moderation(newcomer, *a);
    tell_moderation(*a, newcomer);
  }
}

/// Asks the API about a player again and distributes what changed.
void GameServer::refresh_identity(const ActorPtr& a) {
  const auto session = client_of(*a).session;
  if (session->api_token.empty()) return;
  directory_.look_up(session->user_id, session->api_token, [this, a, session](IdentityPtr now) {
    if (!now || !a->peer || a->peer->dead()) return;
    Client& c = client_of(*a);
    if (now->refusal) return dismiss(c, *now->refusal);
    const auto before = std::exchange(session->identity, now);
    if (!c.room || !before) return;
    if (before->icon != now->icon) staff_->show(*c.room, *a);
    for (const auto& other : c.room->present()) {
      if (other != a && moderation(before, *other) != moderation(now, *other)) {
        tell_moderation(*other, *a);
      }
    }
  });
}

/// A player raised an event that only the server may send. None of these are relayed as they are:
/// the game trusts them as coming from the server (a kick, for example).
void GameServer::asked(Client& c, std::uint8_t code, const Value* data) {
  if (code == ev::kRecordUpdate || code == ev::kRecordUpdate2) {
    std::vector<std::pair<Buffer, Buffer>> extra;
    if (data && data->kind() == Kind::hash) {
      for (const auto& [k, v] : data->entries()) {
        const auto name = k.string();
        if (!name || *name == "225" || std::ranges::contains(kFromApi, *name)) continue;
        extra.emplace_back(Buffer(k.raw().begin(), k.raw().end()),
                           Buffer(v.raw().begin(), v.raw().end()));
      }
    }
    return update_record(c, std::move(extra));
  }
  if (code != ev::kExecutiveAction) return;  // interest: every player receives everyone

  if (data) {
    for (const auto& [k, v] : data->entries()) {
      kLog.info("event 33 from actor {}: key {} = {}", c.actor->number, k.integer().value_or(-1),
                v.string() ? std::string(*v.string()) : std::to_string(v.integer().value_or(-1)));
    }
  }

  std::optional<std::int32_t> type;
  std::optional<std::string_view> target;  // a user id
  std::optional<std::int64_t> number;      // or an actor number
  if (data) {
    for (const auto& [k, v] : data->entries()) {
      if (k.kind() != Kind::byte) continue;
      if (k.integer() == kTypeKey) type = v.integer();
      if (k.integer() == kActorKey) {
        target = v.string();
        number = v.integer();
      }
    }
  }
  // A warning, kick or forced mute. The client offers these to whoever it takes for the world's
  // author, so permission is checked here: staff, and whoever opened the instance.
  if (type && type != kModerationState && (target || number)) {
    const bool host = c.room->name.contains("(" + c.actor->user_id + ")");
    // Ban, gain, warp and teleport are for staff, not for whoever opened the instance.
    const bool staff_only = *type == 7 || *type == 9 || *type == 11 || *type == 12;
    if (!is_staff(c) && (!host || staff_only)) {
      kLog.info("moderation refused: actor {} may not", c.actor->number);
      return;
    }
    for (const auto& a : c.room->present()) {
      const bool meant = target ? a->user_id == *target : a->number == *number;
      if (!meant || (is_staff(client_of(*a)) && !is_staff(c))) continue;
      kLog.info("moderation: actor {} -> actor {}, type {}", c.actor->number, a->number, *type);
      send(client_of(*a), event_message(ev::kExecutiveAction, data->raw(), 0));
    }
  }
  // Blocking itself goes through the API; look there after a short delay.
  after(std::chrono::seconds(1), [this, a = c.actor] {
    if (a->peer) refresh_identity(a);
  });
}

/// Part of a player's profile changed (avatar, status). Read from the API, never from the client.
void GameServer::update_record(Client& c, std::vector<std::pair<Buffer, Buffer>> extra) {
  const auto finish = [this, peer = c.peer.shared_from_this(), a = c.actor,
                       extra = std::move(extra)](IdentityPtr who) {
    const auto& client = peer->client;
    if (client->actor != a || !a->peer) return;
    Properties changed;
    for (const auto& [k, v] : extra) changed.set(k, v);
    if (who && !who->refusal) {
      client->session->identity = who;
      add_profile(changed, who->profile);
    }
    if (changed.empty()) return;
    Writer w;
    changed.write(w);
    a->properties.merge(Value::read(w.data()).entries(), false);
    auto m = MessageBuilder::event(ev::kPropertiesChanged);
    m.add(par::kProperties).raw(w.data());
    m.add(par::kTargetActor).int_(a->number);
    m.add(par::kActor).int_(0);
    broadcast(*client->room, m.finish());
  };
  if (c.session->api_token.empty()) return finish(nullptr);
  directory_.look_up(c.session->user_id, c.session->api_token, finish);
}

}  // namespace nebula::photon
