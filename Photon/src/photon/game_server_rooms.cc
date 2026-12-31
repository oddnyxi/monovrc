// SPDX-License-Identifier: GPL-3.0-only
// Rooms: finding, entering and leaving them, events and properties.
#include <bit>
#include <cmath>
#include <numbers>
#include <openssl/evp.h>
#include <algorithm>
#include <format>
#include <set>

#include "base/crypto.h"
#include "base/log.h"
#include "base/text.h"
#include "photon/game_server.h"
#include "photon/plugin_bridge.h"
#include "photon/staff.h"
#include "photon/voiceline.h"

namespace nebula::photon {
namespace {

constexpr Log kLog{"photon"};
constexpr std::int64_t kPendingMs = 60'000;
constexpr std::int64_t kSessionMs = 24 * 3600'000;
constexpr std::int64_t kEmptyRoomMs = 60'000;
constexpr std::size_t kMaxProperties = 1 << 20;  // bytes, per player or room
enum JoinMode { kJoinOnly = 0, kCreateIfMissing = 1, kJoinOrRejoin = 2, kRejoinOnly = 3 };
enum Receivers { kOthers = 0, kAll = 1, kMasterOnly = 2 };

}  // namespace

// The same world instance exists once per version family. Bots, and games that do not report a
// version, join the most populated room. A room without a family adopts that of the first client
// that has one.
std::shared_ptr<Room> GameServer::find_room(const std::string& name, const Session& s) {
  const std::string family = versions_.family(s.version);
  std::shared_ptr<Room> best, unclaimed;
  for (const auto& room : rooms_) {
    if (room->name != name) continue;
    if (!family.empty() && room->family == family) return room;
    if (room->family.empty()) unclaimed = room;
    if (!best || room->present().size() > best->present().size()) best = room;
  }
  if (family.empty()) return best;
  if (unclaimed) unclaimed->family = family;
  return unclaimed;
}

bool GameServer::meets(const Room& room, const Session& s) const {
  const std::string family = versions_.family(s.version);
  return family.empty() || room.family.empty() || family == room.family;
}

std::size_t GameServer::people_in_other_versions(const Room& room) const {
  std::size_t n = 0;
  for (const auto& other : rooms_) {
    if (other.get() == &room || other->name != room.name) continue;
    n += static_cast<std::size_t>(
        std::ranges::count_if(other->present(), [](const auto& a) { return !client_of(*a).bot; }));
  }
  return n;
}

void GameServer::write_game_list(Writer& w, const Session& s) const {
  std::vector<const Room*> list;
  for (const auto& room : rooms_) {
    if (room->visible() && meets(*room, s)) list.push_back(room.get());
  }
  w.hash(list.size());
  for (const Room* room : list) {
    const auto small = [](std::size_t n) {
      return static_cast<std::uint8_t>(std::min<std::size_t>(255, n));
    };
    w.string(room->name).hash(4);
    w.byte(252).byte(small(room->actors.size()));
    w.byte(room_property::kMaxPlayers).byte(small(room->max_players()));
    w.byte(room_property::kOpen).boolean(room->open());
    w.byte(room_property::kVisible).boolean(true);
  }
}

// All three server roles share one port, so the role is decided per request: the first create or
// join for a room is the master's step and returns the game server's address. The same request on
// the client's next connection enters the room.
bool GameServer::redirect(Client& c, std::uint8_t channel, std::uint8_t operation,
                          const std::string& room) {
  auto& pending = c.session->pending;
  if (pending && pending->room == room && pending->peer != c.peer.id() &&
      now_ms() - pending->at < kPendingMs) {
    return false;
  }
  pending = Session::Pending{room, c.peer.id(), now_ms()};
  auto answer = MessageBuilder::operation_response(operation, 0);
  answer.add(par::kAddress).string(address_);
  answer.add(par::kToken).string(c.session->token);
  answer.add(par::kGameId).string(room);
  send(c, answer.finish(), {channel, true});
  return true;
}

void GameServer::join_random(Client& c, std::uint8_t channel, const Message& m) {
  if (c.room) return reply(c, channel, m.code, err::kDenied, "Already in a room");
  const auto it = std::ranges::find_if(rooms_, [&](const auto& r) {
    return r->open() && r->visible() && !r->full() && meets(*r, *c.session);
  });
  if (it == rooms_.end()) return reply(c, channel, m.code, err::kNoMatch, "No match found");
  const std::string name = (*it)->name;
  if (!redirect(c, channel, m.code, name)) enter(c, channel, m, name);
}

void GameServer::enter(Client& c, std::uint8_t channel, const Message& m,
                       const std::optional<std::string>& chosen) {
  const auto refuse = [&](std::int16_t code, std::string_view why) {
    reply(c, channel, m.code, code, why);
  };
  if (c.room) return refuse(err::kDenied, "Already in a room");
  std::string name = chosen.value_or(std::string(m.string(par::kGameId).value_or("")));
  if (name.empty()) name = c.session->pending ? c.session->pending->room : uuid();
  const int mode = m.integer(par::kJoinMode).value_or(kJoinOnly);
  auto room = find_room(name, *c.session);
  if (m.code == op::kCreate && room && !room->present().empty()) {
    return refuse(err::kExists, "Game already exists");
  }
  const bool may_create =
      m.code == op::kCreate || mode == kCreateIfMissing || mode == kJoinOrRejoin;
  if (!room && !may_create) return refuse(err::kMissing, "Game does not exist");
  if (!chosen && redirect(c, channel, m.code, name)) return;

  auto me = room ? room->find_away(c.session->user_id) : nullptr;
  if (mode == kRejoinOnly && !me) return refuse(err::kNoRejoin, "No inactive player to rejoin");
  if (room && !me) {
    if (!room->open()) return refuse(err::kClosed, "Game closed");
    if (room->full()) return refuse(err::kFull, "Game full");
  }
  if (const auto why = plugins_->join(c, name, room.get())) return refuse(err::kClosed, *why);
  if (!room) {
    room = std::make_shared<Room>(name, versions_.family(c.session->version));
    room->id = ++rooms_made_;
    room->flags = m.integer(par::kRoomFlags).value_or(room->flags);
    room->player_ttl = m.integer(par::kPlayerTtl).value_or(0);
    room->properties.merge(m.entries(par::kGameProperties), true);
    rooms_.push_back(room);
    kLog.info("room created ({} open)", rooms_.size());
    plugins_->room_open(*room);
  }
  if (!me) me = room->add(c.session->user_id);
  room->connect(me, c.peer.shared_from_this());
  const Value* given = m.find(par::kPlayerProperties);
  if (given &&
      guard_.check_properties(c.guard, me->number, *given, clock()) == Guard::Verdict::pass) {
    me->properties.merge(honest(c, m.entries(par::kPlayerProperties)), true);
  }
  if (c.session->identity) add_profile(me->properties, c.session->identity->profile);
  complete_properties(*me);
  c.room = room;
  c.actor = me;
  c.session->pending.reset();
  room->elect_master();

  const auto numbers = room->numbers();
  auto answer = MessageBuilder::operation_response(m.code, 0);
  answer.add(par::kActor).int_(me->number);
  answer.add(par::kActorList).ints(numbers);
  write_all_actors(answer.add(par::kPlayerProperties), *room);
  write_room_properties(answer.add(par::kGameProperties), *room);
  answer.add(par::kRoomFlags).int_(room->flags);
  send(c, answer.finish(), {channel, true});

  if (!(room->flags & room_flag::kSuppressRoomEvents)) {
    auto joined = MessageBuilder::event(ev::kJoin);
    joined.add(par::kActor).int_(me->number);
    joined.add(par::kActorList).ints(numbers);
    write_actor_properties(joined.add(par::kPlayerProperties), *room, *me);
    broadcast(*room, joined.finish());
  }
  Writer limits;
  if (c.session->version && c.session->version->build > 1212) {
    limits.byte_dict(2).u8(2).boolean(true).u8(0);
  }
  limits.byte_int_dict(kRateLimits.size());
  for (const auto& [code, rate] : kRateLimits) limits.u8(code).int_body(rate);
  server_event(c, ev::kRateLimits, limits.data());
  for (const auto& a : room->present()) send_interest(*room, *a);
  introduce(*room, *me);
  for (const CachedEvent& e : room->cache) {
    send(c, event_message(e.code, e.data ? &*e.data : nullptr, e.sender));
  }
  kLog.info("peer {}: entered as actor {}; {} in room; {} cached events sent", c.peer.id(),
            me->number, room->present().size(), room->cache.size());
  plugins_->joined(c);
}

void GameServer::write_room_properties(Writer& w, const Room& room) const {
  Properties p = room.properties;
  Writer key, value;
  key.byte(room_property::kMaster);
  value.int_(room.master);
  p.set(key.data(), value.data());
  p.write(w);
}
void GameServer::write_actor_properties(Writer& w, const Room& room, const Actor& a) const {
  const bool with_id = room.flags & room_flag::kPublishUserId;
  w.hash(a.properties.size() + with_id);
  a.properties.write_pairs(w);
  if (with_id) w.byte(253).string(a.user_id);
}
void GameServer::write_all_actors(Writer& w, const Room& room) const {
  w.hash(room.actors.size());
  for (const auto& [number, a] : room.actors) write_actor_properties(w.int_(number), room, *a);
}

void GameServer::leave(Client& c, bool may_return) {
  if (!c.room) return;
  const auto room = std::exchange(c.room, nullptr);
  const auto me = std::exchange(c.actor, nullptr);
  room->disconnect(me);
  const bool away = may_return && room->player_ttl != 0;
  if (away) {
    me->left_at = now_ms();
  } else {
    room->remove(me);
  }
  plugins_->leave(c, *room, *me);
  announce_leave(room, me, away);
}

void GameServer::announce_leave(const std::shared_ptr<Room>& room, const ActorPtr& a, bool away) {
  const bool new_master = room->elect_master();
  if (!(room->flags & room_flag::kSuppressRoomEvents)) {
    auto left = MessageBuilder::event(ev::kLeave);
    left.add(par::kActor).int_(a->number);
    left.add(par::kActorList).ints(room->numbers());
    left.add(par::kInactive).boolean(away);
    if (new_master && room->master) left.add(par::kMasterId).int_(room->master);
    broadcast(*room, left.finish());
  }
  kLog.info("actor {} left; {} in room", a->number, room->present().size());
  for (const auto& other : room->present()) send_interest(*room, *other);
  if (room->actors.empty()) {
    std::erase(rooms_, room);
    kLog.info("room closed ({} open)", rooms_.size());
    plugins_->room_close(*room);
  }
}

void GameServer::visit(IdentityPtr who, const std::string& target, const std::string& warp,
                       std::function<void()> act, const std::string& dismissal,
                       std::vector<Buffer> voice) {
  // With a voice this is a jumpscare: wait, then fly at the target while only they hear it.
  const bool scare = !voice.empty();
  const bool oof = warp == "oof";  // says "oof" and ragdolls
  const std::int64_t began = now_ms();
  std::shared_ptr<Room> room;
  for (const auto& r : rooms_) {
    for (const auto& a : r->present()) {
      if (a->user_id == target) room = r;
    }
  }
  // No world to join, or the admin is already in it: just carry out the action.
  if (!who || !room ||
      std::ranges::any_of(room->actors,
                          [&](const auto& e) { return e.second->user_id == who->user_id; })) {
    kLog.info("visit: no world to join");
    if (act) act();
    return;
  }

  auto me = room->add(who->user_id);
  me->visiting = true;
  me->left_at = now_ms() + 60000;  // keeps sweep() away from it
  // Wear an avatar that downloads very slowly, so the game keeps showing its loading avatar. A new
  // id each time avoids the cache. 157.173.193.62 is replaced with the server's address when installing.
  auto profile = who->profile;
  if (!oof && profile.contains("avatarDict")) {  // a ragdoll needs limbs
    auto& avatar = profile["avatarDict"];
    const std::string url = "http://157.173.193.62:8099/loading.vrca";
    avatar["id"] = "avtr_" + uuid();
    avatar["assetUrl"] = url;
    for (auto& package : avatar["unityPackages"]) package["assetUrl"] = url;
  }
  add_profile(me->properties, profile);
  complete_properties(*me);
  room->actors[me->number] = me;

  auto joined = MessageBuilder::event(ev::kJoin);
  joined.add(par::kActor).int_(me->number);
  joined.add(par::kActorList).ints(room->numbers());
  write_actor_properties(joined.add(par::kPlayerProperties), *room, *me);
  broadcast(*room, joined.finish());

  // The game shows a player once it knows their block and mute state (executive action 21).
  Writer state;
  state.byte_dict(4).u8(0).byte(21).u8(1).int_(me->number);
  state.u8(10).boolean(false).u8(11).boolean(false);
  for (const auto& a : room->present()) {
    server_event(client_of(*a), ev::kExecutiveAction, state.data());
    send_interest(*room, *a);
  }

  // The same spawn the bots send for the 2022 game: key 7 view id, 6 time, 4 other views,
  // 2 rotation, 1 position, 0 prefab.
  const auto floats = [](std::initializer_list<float> values) {
    Buffer out;
    for (const float f : values) {
      const auto bits = std::bit_cast<std::uint32_t>(f);
      for (int shift = 24; shift >= 0; shift -= 8) {
        out.push_back(static_cast<std::uint8_t>(bits >> shift));
      }
    }
    return out;
  };
  const std::int32_t view = me->number * 100000 + 1;
  const std::int32_t more[] = {view, view + 1, view + 2};
  Writer spawn;
  spawn.hash(6);
  spawn.byte(7).int_(view);
  spawn.byte(6).int_(static_cast<std::int32_t>(clock()));
  spawn.byte(4).ints(more);
  spawn.byte(2).custom('Q', floats({1, 0, 0, 0}));
  spawn.byte(1).custom('V', floats({0, 1, 0}));
  spawn.byte(0).string("VRCPlayer");
  broadcast(*room, event_message(ev::kSpawn, Bytes(spawn.data()), me->number));
  kLog.info("visit: actor {} joined", me->number);

  // Without movement the game shows a falling pose. This repeats one standing frame recorded from a
  // real player (the bots' body.txt), placed in front of the target.
  static const std::string_view kStanding =
      "AAAAAAAAAAAFBAIAAQQBBDknFAERAAAAAAAAAAAAAAAAAAAAAAATAAAAAAAAAAAAAAAAAAAAAABHAAcV"
      "AAALCgEGBQQACAAABwuAAQD/QxADAADEnbw7CJ7+QRig/7Sb3zs7JIGb6aRvnn6pciazqQAAAAAAAMqz"
      "5y+TqXcqMrDvqb82khoUmJ84EiNVsgyzQrKbOAap9rMnOoIxabNEtMaeqa+wNDe4PjN0sf44p6LZkho0"
      "gCBwMzq4DDBOsSA6RCsvofsV";
  Buffer frame(kStanding.size() / 4 * 3);
  const int decoded = EVP_DecodeBlock(frame.data(),
                                      reinterpret_cast<const unsigned char*>(kStanding.data()),
                                      static_cast<int>(kStanding.size()));
  frame.resize(decoded < 198 ? 0 : 198);
  const auto put = [&frame](std::size_t at, std::uint64_t value, int bytes) {
    for (int i = 0; i < bytes; ++i) frame[at + i] = static_cast<std::uint8_t>(value >> (8 * i));
  };
  // Rotation is x, y, z, w in 10 bits each.
  const auto part = [](float v) { return static_cast<std::uint64_t>((v + 1) * 511.5f + 0.5f); };
  if (!frame.empty()) {
    put(0, static_cast<std::uint32_t>(view), 4);
    auto move = std::make_shared<std::function<void(std::uint16_t)>>();
    *move = [this, room, me, frame, part, target, scare, oof, began, weak = std::weak_ptr(move)](
                std::uint16_t number) mutable {
      const auto self = weak.lock();
      if (!self || !room->actors.contains(me->number)) return;  // it has left
      const auto time = static_cast<std::uint32_t>(clock());
      for (int i = 0; i < 4; ++i) frame[4 + i] = static_cast<std::uint8_t>(time >> (8 * i));
      frame[60] = static_cast<std::uint8_t>(number);
      frame[61] = static_cast<std::uint8_t>(number >> 8);
      const auto put = [&frame](std::size_t at, std::uint64_t value, int bytes) {
        for (int i = 0; i < bytes; ++i) frame[at + i] = static_cast<std::uint8_t>(value >> (8 * i));
      };
      // Stand just in front of the target, looking back at them.
      float x = 0, y = 1, z = 0, yaw = 0;
      for (const auto& a : room->present()) {
        const Buffer& seen = a->last_move;
        if (a->user_id != target || seen.size() < 38) continue;
        const auto read = [&seen](std::size_t at, int bytes) {
          std::uint64_t v = 0;
          for (int i = bytes - 1; i >= 0; --i) v = v << 8 | seen[at + i];
          return v;
        };
        const auto number_at = [&read](std::size_t at) {
          return std::bit_cast<float>(static_cast<std::uint32_t>(read(at, 4)));
        };
        const std::uint64_t q = read(33, 5);
        const auto q_part = [q](int k) { return ((q >> (10 * k)) & 1023) / 511.5f - 1; };
        const float qx = q_part(0), qy = q_part(1), qz = q_part(2), qw = q_part(3);
        const float facing =
            std::atan2(2 * (qx * qz + qw * qy), 1 - 2 * (qx * qx + qy * qy));
        const float px = number_at(21), py = number_at(25), pz = number_at(29);
        if (!std::isfinite(px) || !std::isfinite(py) || !std::isfinite(pz) ||
            !std::isfinite(facing)) {
          continue;
        }
        float away = 1.0f;
        if (scare) {  // 8 m ahead for ten seconds, then into their face within one
          const auto flying = std::max<std::int64_t>(0, now_ms() - began - 10000);
          away = std::max(0.3f, 8.0f - 7.7f * static_cast<float>(flying) / 1000.0f);
        }
        x = px + std::sin(facing) * away;
        y = py;
        z = pz + std::cos(facing) * away;
        yaw = facing + std::numbers::pi_v<float>;
      }
      // The fall: 0 upright, 1 flat on the floor, speeding up like something dropped.
      float fall = 0;
      if (oof) {
        const float t = std::clamp(static_cast<float>(now_ms() - began - 2000) / 600.0f, 0.0f, 1.0f);
        fall = t * t;
        // Joints are half floats from byte 100, in the order of the bots' Joint list.
        const auto bend = [&frame, fall](int joint, float to) {
          const std::size_t at = 100 + 2 * static_cast<std::size_t>(joint);
          if (at + 1 >= frame.size()) return;
          const float v = to * fall;
          const auto bits = std::bit_cast<std::uint32_t>(v);
          const int exponent = static_cast<int>((bits >> 23) & 255) - 112;
          const std::uint32_t half =
              exponent <= 0 ? 0 : (bits >> 16 & 0x8000) | exponent << 10 | (bits >> 13 & 0x3ff);
          frame[at] = static_cast<std::uint8_t>(half);
          frame[at + 1] = static_cast<std::uint8_t>(half >> 8);
        };
        bend(0, 0.6f);    // spine
        bend(12, -0.9f);  // head
        bend(13, 0.7f);
        for (const int leg : {15, 23}) {
          bend(leg, leg == 15 ? -0.5f : 0.2f);
          bend(leg + 1, 0.6f);
          bend(leg + 3, -0.9f);  // knees give way
        }
        for (const int arm : {31, 40}) {
          bend(arm + 2, arm == 31 ? 0.8f : 0.2f);
          bend(arm + 3, arm == 31 ? -0.4f : 0.7f);
          bend(arm + 5, 0.1f);
        }
      }
      const float pitch = -fall * std::numbers::pi_v<float> / 2;  // tips over backwards
      const float cy = std::cos(yaw / 2), sy = std::sin(yaw / 2);
      const float cp = std::cos(pitch / 2), sp = std::sin(pitch / 2);
      const std::uint64_t turned = part(cy * sp) | part(sy * cp) << 10 | part(-sy * sp) << 20 |
                                   part(cy * cp) << 30;
      for (const std::size_t at : {21u, 39u}) {  // position and rotation, sent twice
        put(at, std::bit_cast<std::uint32_t>(x), 4);
        put(at + 4, std::bit_cast<std::uint32_t>(y), 4);
        put(at + 8, std::bit_cast<std::uint32_t>(z), 4);
        put(at + 12, turned, 5);
      }
      Writer w;
      w.bytes(frame);
      broadcast(*room, event_message(ev::kMovement, Bytes(w.data()), me->number), {0, false});
      after(std::chrono::milliseconds(50), [self, number] { (*self)(number + 1); });
    };
    (*move)(1);
  }

  // Plays Opus frames to the target only, then calls `then`.
  const auto play = [this, room, me, target](std::vector<Buffer> voice, std::function<void()> then) {
    auto speak = std::make_shared<std::function<void(std::size_t)>>();
    *speak = [this, room, me, target, voice, then,
              weak = std::weak_ptr(speak)](std::size_t next) {
      const auto self = weak.lock();
      if (!self || !room->actors.contains(me->number)) return;
      if (next >= voice.size()) {
        if (then) then();
        return;
      }
      const std::size_t end = std::min(voice.size(), next + 3);
      // Speaker, server time, then each 20 ms Opus frame with its number and size.
      Buffer packet;
      const auto add = [&packet](std::uint32_t value, int bytes) {
        for (int i = 0; i < bytes; ++i) packet.push_back(static_cast<std::uint8_t>(value >> (8 * i)));
      };
      add(static_cast<std::uint32_t>(me->number), 4);
      add(static_cast<std::uint32_t>(clock()), 4);
      for (std::size_t i = next; i < end; ++i) {
        add(static_cast<std::uint32_t>(i), 2);
        add(static_cast<std::uint32_t>(voice[i].size()), 2);
        packet.insert(packet.end(), voice[i].begin(), voice[i].end());
      }
      Writer w;
      w.bytes(packet);
      for (const auto& a : room->present()) {
        if (a->user_id != target) continue;
        send(client_of(*a), event_message(ev::kVoice, Bytes(w.data()), me->number), {0, false});
      }
      after(std::chrono::milliseconds(60), [self, end] { (*self)(end); });
    };
    (*speak)(0);
  };

  const auto leave = [this, room, me] {
    if (!room->actors.contains(me->number)) return;
    room->remove(me);
    announce_leave(room, me, false);
    kLog.info("visit: actor {} left", me->number);
  };
  const auto frames = [](const auto& encoded) {
    std::vector<Buffer> out;
    for (const std::string_view text : encoded) {
      Buffer bytes(text.size() / 4 * 3);
      const int size = EVP_DecodeBlock(bytes.data(),
                                       reinterpret_cast<const unsigned char*>(text.data()),
                                       static_cast<int>(text.size()));
      const int padding = text.ends_with("==") ? 2 : text.ends_with("=") ? 1 : 0;
      if (size <= padding) continue;
      bytes.resize(static_cast<std::size_t>(size - padding));
      out.push_back(std::move(bytes));
    }
    return out;
  };

  if (scare) {  // leaves as soon as the sound ends, but not before the flight has landed
    const auto length = static_cast<std::int64_t>(voice.size()) * 20;
    const auto linger = std::chrono::milliseconds(std::max<std::int64_t>(0, 1200 - length));
    after(std::chrono::seconds(10), [this, play, leave, linger, voice = std::move(voice)] {
      play(voice, [this, leave, linger] { after(linger, leave); });
    });
    return;
  }

  if (oof) {
    after(std::chrono::milliseconds(2000), [this, play, leave, sound = frames(kOof)] { play(sound, [this, leave] { after(std::chrono::seconds(3), leave); }); });
    return;
  }

  const std::function<void()> action = [this, room, me, target, warp, dismissal, leave,
                                        act = std::move(act)] {
    for (const auto& a : std::vector(room->present())) {
      if (a->user_id != target) continue;
      Client& them = client_of(*a);
      const auto colon = warp.find(':');
      if (colon != std::string::npos) {
        Writer w;  // executive action 11, Warp_To_Instance
        w.byte_dict(4).u8(0).byte(11).u8(1).int_(a->number);
        w.u8(8).string(warp.substr(0, colon)).u8(9).string(warp.substr(colon + 1));
        server_event(them, ev::kExecutiveAction, w.data());
      } else if (!dismissal.empty()) {
        dismiss(them, dismissal);
      }
    }
    if (act) act();
    leave();
  };
  // Just long enough for the game to create the player, then talk.
  after(std::chrono::milliseconds(1000),
        [this, play, action, line = frames(kVoiceline)] { play(line, [this, action] { after(std::chrono::milliseconds(1500), action); }); });
}

/// Runs twice a second. Drops places and sessions whose owner did not return.
void GameServer::sweep() {
  const std::int64_t now = now_ms();
  for (const auto& room : std::vector(rooms_)) {
    for (const auto number : room->numbers()) {
      const auto a = room->find(number);
      if (!a || a->peer) continue;
      const std::int64_t gone = now - a->left_at;
      const bool expired = room->player_ttl > 0 && gone > room->player_ttl;
      if (expired || (room->present().empty() && gone > kEmptyRoomMs)) {
        room->remove(a);
        announce_leave(room, a, false);
      }
    }
  }
  std::set<const Session*> live;
  for (const auto& c : clients()) live.insert(c->session.get());
  std::erase_if(sessions_, [&](const auto& entry) {
    return !live.contains(entry.second.get()) && now - entry.second->used > kSessionMs;
  });
  sweep_timer_.expires_after(std::chrono::milliseconds(500));
  sweep_timer_.async_wait([this](const boost::system::error_code& error) {
    if (!error && !stopped_) sweep();
  });
}

Buffer GameServer::event_message(std::uint8_t code, Bytes data, std::int32_t sender) {
  Writer w;
  w.u8(kMagic).u8(static_cast<std::uint8_t>(MessageType::event)).u8(code).u8(2);
  w.u8(par::kData).raw(data).u8(par::kActor).int_(sender);
  return w.take();
}
Buffer GameServer::event_message(std::uint8_t code, const Buffer* data, std::int32_t sender) {
  if (data) return event_message(code, Bytes(*data), sender);
  auto m = MessageBuilder::event(code);
  m.add(par::kActor).int_(sender);
  return m.finish();
}

// Bots receive no voice, except the one that has to repeat it. A voice that a player blocked or
// muted does not reach them through a bot either.
bool GameServer::hears(const Client& to, const Client& from) {
  if (to.bot) return to.hears && to.repeats == from.actor->number;
  if (!from.bot || !from.repeats) return true;
  const auto said_by = from.room->find(from.repeats);
  const auto& who = to.session->identity;
  return said_by && !said_by->silenced &&
         !(who && (std::ranges::contains(who->blocked, said_by->user_id) ||
                   std::ranges::contains(who->muted, said_by->user_id)));
}

void GameServer::raise(Client& c, const Message& m, bool reliable) {
  if (!c.room) return;
  const auto room = c.room;
  const auto me = c.actor;
  const auto code = static_cast<std::uint8_t>(m.integer(par::kCode).value_or(0));
  const Value* data = m.find(par::kData);
  if (code == ev::kVoice && me->silenced) return;
  if (code != 1 && code != 7 && code != 9 && code != 12) kLog.info("raised event {} from actor {}", static_cast<int>(code), me->number);
  if (code == ev::kNebula) return staff_->received(c, data);

  const auto keep_move = [&] {
    const auto body = data ? data->bytes() : std::nullopt;
    if (code != ev::kMovement || !body || body->size() < 38 || body->size() > 1024) return;
    const std::uint32_t view = (*body)[0] | (*body)[1] << 8 | (*body)[2] << 16 |
                               static_cast<std::uint32_t>((*body)[3]) << 24;
    if (view == static_cast<std::uint32_t>(me->number * 100000 + 1)) {
      me->last_move.assign(body->begin(), body->end());
    }
  };
  switch (guard_.check_event(c.guard, me->number, code, data,
                             VersionRules::known_layout(c.session->version), clock())) {
    case Guard::Verdict::pass:
      break;
    case Guard::Verdict::drop:
      return;
    case Guard::Verdict::expel:
      return dismiss(c, "You were disconnected: your game is sending broken data.");
  }
  if (only_from_server(code)) return asked(c, code, data);
  keep_move();
  if (plugins_->wants(code) && (!plugins_->event(c, {code, data, reliable}) || !c.room)) return;
  const int mode = m.integer(par::kCache).value_or(0);
  if (mode && !room->update_cache(*me, mode, code, data)) return;

  SharedMessage message(data
                            ? event_message(code, data->raw(), me->number)
                            : event_message(code, static_cast<const Buffer*>(nullptr), me->number));
  const auto pass_on = [&](const ActorPtr& a) {
    if (!a || !a->peer) return;
    Client& to = client_of(*a);
    if (code == ev::kVoice && !hears(to, c)) return;
    send(to, message, {0, reliable});
  };
  if (const Value* targets = m.find(par::kActorList); targets && targets->kind() == Kind::ints) {
    auto list = targets->ints();
    std::ranges::sort(list);
    list.erase(std::ranges::unique(list).begin(), list.end());
    for (const auto number : list) pass_on(room->find(number));
  } else if (const int receivers = m.integer(par::kReceivers).value_or(kOthers);
             receivers == kMasterOnly) {
    pass_on(room->find(room->master));
  } else {
    const auto group = static_cast<std::uint8_t>(m.integer(par::kGroup).value_or(0));
    for (const auto& a : room->present()) {
      if ((receivers == kAll || a != me) && (!group || a->groups[group])) pass_on(a);
    }
  }
  // Repeated once the player object exists, in case the first one came too early for the game.
  if (code == ev::kSpawn && mode && !me->spawned) {
    me->spawned = true;
    after(std::chrono::milliseconds(1500), [this, room, me] {
      if (!me->peer) return;
      for (const auto& a : room->present()) {
        if (a == me) continue;
        tell_moderation(*me, *a);
        tell_moderation(*a, *me);
      }
    });
  }
}

void GameServer::change_groups(Client& c, const Message& m) {
  if (!c.actor) return;
  auto& groups = c.actor->groups;
  const auto list = [&](std::uint8_t code) {
    const Value* v = m.find(code);
    return v ? v->bytes() : std::nullopt;
  };
  // An empty list means all groups.
  if (const auto remove = list(par::kRemoveGroups)) {
    if (remove->empty()) groups.reset();
    for (const auto g : *remove) groups.reset(g);
  }
  if (const auto add = list(par::kAddGroups)) {
    if (add->empty()) groups.set();
    for (const auto g : *add) groups.set(g);
  }
}

void GameServer::set_properties(Client& c, std::uint8_t channel, const Message& m) {
  const auto refuse = [&](std::int16_t code, std::string_view why) {
    reply(c, channel, m.code, code, why);
  };
  if (!c.room) return refuse(err::kDenied, "Not in a room");
  const auto room = c.room;
  const Value* given = m.find(par::kProperties);
  if (!given || given->kind() != Kind::hash) return refuse(err::kInvalid, "Missing properties");
  const std::int32_t target = m.integer(par::kActor).value_or(0);
  if (target && !room->find(target)) return refuse(err::kInvalid, "Unknown actor");
  if (target && target != c.actor->number) {
    return refuse(err::kDenied, "Players set their own properties");
  }
  switch (guard_.check_properties(c.guard, c.actor->number, *given, clock())) {
    case Guard::Verdict::pass:
      break;
    case Guard::Verdict::drop:
      return refuse(err::kInvalid, "Bad property value");
    case Guard::Verdict::expel:
      return dismiss(c, "You were disconnected: your game is sending broken data.");
  }
  const auto all = given->entries();
  const auto entries = target ? honest(c, all) : all;
  Properties& bag = target ? c.actor->properties : room->properties;
  if (bag.bytes() + given->raw().size() > kMaxProperties) {
    return refuse(err::kInvalid, "Too many properties");
  }
  const std::string master_key = std::format("b:{}", room_property::kMaster);
  for (const auto& [key, wanted] : m.entries(par::kExpected)) {
    const std::string id = key.key();
    const Buffer* now = bag.find(id);
    const bool equal = id == master_key && !target ? wanted.integer() == room->master
                       : wanted.kind() == Kind::null
                           ? !now || Value::read(*now).kind() == Kind::null
                           : now && std::ranges::equal(*now, wanted.raw());
    if (!equal) return refuse(err::kInvalid, "Expected values do not match");
  }
  bag.merge(entries, room->flags & room_flag::kDeleteNull);
  if (!target) {  // this property transfers the master client role
    const auto next = bag.integer(room_property::kMaster);
    if (const auto a = next ? room->find(*next) : nullptr; a && a->peer) room->master = *next;
  }
  reply(c, channel, m.code);

  auto changed = MessageBuilder::event(ev::kPropertiesChanged);
  Writer& w = changed.add(par::kProperties).hash(entries.size());
  for (const auto& [key, value] : entries) w.raw(key.raw()).raw(value.raw());
  changed.add(par::kTargetActor).int_(target);
  changed.add(par::kActor).int_(c.actor->number);
  broadcast(*room, changed.finish());
  // The player sent profile properties: broadcast the API's version instead.
  if (entries.size() != all.size()) update_record(c, {});
}

void GameServer::get_properties(Client& c, std::uint8_t channel, const Message& m) {
  if (!c.room) return reply(c, channel, m.code, err::kDenied, "Not in a room");
  auto answer = MessageBuilder::operation_response(m.code, 0);
  write_all_actors(answer.add(par::kPlayerProperties), *c.room);
  write_room_properties(answer.add(par::kGameProperties), *c.room);
  send(c, answer.finish(), {channel, true});
}

}  // namespace nebula::photon
