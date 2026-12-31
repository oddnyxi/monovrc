// SPDX-License-Identifier: GPL-3.0-only
#include "photon/room.h"

#include <algorithm>
#include <format>
#include <utility>

#include "base/log.h"

namespace nebula::photon {
namespace {

constexpr Log kLog{"photon"};

// Photon's cache operations.
enum CacheMode {
  kMerge = 1,
  kReplace = 2,
  kRemove = 3,
  kAddToRoom = 4,
  kAddToRoomGlobal = 5,
  kRemoveFromRoom = 6,
  kRemoveForAbsent = 7,
};

Buffer copy(Bytes b) {
  return {b.begin(), b.end()};
}

bool matches(const CachedEvent& e, std::uint8_t code, const std::vector<Value::Entry>& filter) {
  if (code != 0 && e.code != code) return false;
  if (filter.empty()) return true;
  if (!e.data) return false;
  const Value data = Value::read(*e.data);
  if (data.kind() != Kind::hash) return false;
  const auto have = data.entries();
  return std::ranges::all_of(filter, [&](const auto& wanted) {
    return std::ranges::any_of(have, [&](const auto& h) {
      return h.first.key() == wanted.first.key() &&
             std::ranges::equal(h.second.raw(), wanted.second.raw());
    });
  });
}

}  // namespace

void Properties::set(const Value& key, const Value& value, bool delete_null) {
  std::string id = key.key();
  const auto it = std::ranges::find(items_, id, &Item::id);
  if (delete_null && value.kind() == Kind::null) {
    if (it != items_.end()) items_.erase(it);
  } else if (it != items_.end()) {
    it->key = copy(key.raw());
    it->value = copy(value.raw());
  } else {
    items_.push_back({std::move(id), copy(key.raw()), copy(value.raw())});
  }
}
void Properties::set(const Buffer& key, const Buffer& value) {
  set(Value::read(key), Value::read(value), false);
}
void Properties::merge(const std::vector<Value::Entry>& entries, bool delete_null) {
  for (const auto& [k, v] : entries) set(k, v, delete_null);
}
const Buffer* Properties::find(const std::string& key) const {
  const auto it = std::ranges::find(items_, key, &Item::id);
  return it == items_.end() ? nullptr : &it->value;
}
std::optional<std::int32_t> Properties::integer(std::uint8_t key) const {
  const Buffer* b = find(std::format("b:{}", key));
  return b ? Value::read(*b).integer() : std::nullopt;
}
std::optional<bool> Properties::boolean(std::uint8_t key) const {
  const Buffer* b = find(std::format("b:{}", key));
  return b ? Value::read(*b).boolean() : std::nullopt;
}
std::size_t Properties::bytes() const {
  std::size_t n = 0;
  for (const Item& i : items_) n += i.id.size() + i.key.size() + i.value.size();
  return n;
}
void Properties::write_pairs(Writer& w) const {
  for (const Item& i : items_) w.raw(i.key).raw(i.value);
}
void Properties::write(Writer& w) const {
  w.hash(items_.size());
  write_pairs(w);
}

std::size_t Room::max_players() const {
  return static_cast<std::size_t>(
      std::max(0, properties.integer(room_property::kMaxPlayers).value_or(0)));
}

std::shared_ptr<Actor> Room::find(std::int32_t number) const {
  const auto it = actors.find(number);
  return it == actors.end() ? nullptr : it->second;
}
std::shared_ptr<Actor> Room::find_away(const std::string& user_id) const {
  for (const auto& [number, a] : actors) {
    if (!a->peer && !a->visiting && a->user_id == user_id) return a;
  }
  return nullptr;
}
std::vector<std::int32_t> Room::numbers() const {
  std::vector<std::int32_t> out;
  out.reserve(actors.size());
  for (const auto& [number, a] : actors) out.push_back(number);
  return out;
}

std::shared_ptr<Actor> Room::add(const std::string& user_id) {
  auto a = std::make_shared<Actor>();
  a->number = next_++;
  a->user_id = user_id;
  return a;
}
void Room::connect(const std::shared_ptr<Actor>& a, std::shared_ptr<Peer> peer) {
  a->peer = std::move(peer);
  a->groups.reset();
  actors[a->number] = a;
  refresh();
}
void Room::disconnect(const std::shared_ptr<Actor>& a) {
  a->peer = nullptr;
  refresh();
}
void Room::remove(const std::shared_ptr<Actor>& a) {
  actors.erase(a->number);
  refresh();
  if (flags & room_flag::kDeleteCacheOnLeave) {
    forget([&](const CachedEvent& e) { return e.owner == a->number && !e.global; });
  }
}
void Room::refresh() {
  present_.clear();
  for (const auto& [number, a] : actors) {
    if (a->peer) present_.push_back(a);
  }
}

bool Room::elect_master() {
  if (const auto now = find(master); now && now->peer) return false;
  const std::int32_t next = present_.empty() ? 0 : present_.front()->number;
  return std::exchange(master, next) != next;
}

bool Room::update_cache(const Actor& from, int mode, std::uint8_t code, const Value* data) {
  const auto own = [&](const CachedEvent& e) {
    return e.code == code && e.owner == from.number && !e.room;
  };
  const auto add = [&](bool room, bool global) {
    const std::size_t size = data ? data->raw().size() : 0;
    if (cache.size() >= kMaxCache || cache_bytes_ + size > kMaxCacheBytes) {
      kLog.info("event cache full");
      return;
    }
    CachedEvent e{code, std::nullopt, from.number, global ? 0 : from.number, room, global};
    if (data) e.data = copy(data->raw());
    cache.push_back(std::move(e));
    cache_bytes_ += size;
  };
  switch (mode) {
    case kMerge: {
      const auto old = std::ranges::find_if(cache, own);
      const bool both = old != cache.end() && old->data && data && data->kind() == Kind::hash &&
                        Value::read(*old->data).kind() == Kind::hash;
      if (!both) {
        add(false, false);
        return true;
      }
      Properties merged;
      merged.merge(Value::read(*old->data).entries(), false);
      merged.merge(data->entries(), true);
      Writer w;
      merged.write(w);
      const std::size_t others = cache_bytes_ - old->data->size();
      if (others + w.data().size() > kMaxCacheBytes) {
        kLog.info("event cache full");
        return true;
      }
      cache_bytes_ = others + w.data().size();
      old->data = w.take();
      return true;
    }
    case kReplace:
      forget(own);
      add(false, false);
      return true;
    case kRemove:
      forget(own);
      return true;
    case kAddToRoom:
      add(true, false);
      return true;
    case kAddToRoomGlobal:
      add(true, true);
      return true;
    case kRemoveFromRoom: {
      const auto filter =
          data && data->kind() == Kind::hash ? data->entries() : std::vector<Value::Entry>{};
      forget([&](const CachedEvent& e) { return matches(e, code, filter); });
      return false;
    }
    case kRemoveForAbsent:
      forget([&](const CachedEvent& e) { return !e.global && !actors.contains(e.owner); });
      return false;
    default:
      kLog.info("cache mode {} is not implemented", mode);
      return true;
  }
}

}  // namespace nebula::photon
