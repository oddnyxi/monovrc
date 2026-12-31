// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <bitset>
#include <cstdint>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <vector>

#include "photon/codes.h"
#include "photon/transport.h"
#include "photon/value.h"
#include "photon/writer.h"

namespace nebula::photon {

/// A persistent hashtable: keys and values in wire form, in insertion order.
class Properties {
 public:
  void set(const Value& key, const Value& value, bool delete_null);
  void merge(const std::vector<Value::Entry>& entries, bool delete_null);
  void set(const Buffer& key, const Buffer& value);

  bool has(const std::string& key) const { return find(key) != nullptr; }
  /// The value under Value::key(), or null.
  const Buffer* find(const std::string& key) const;
  std::optional<std::int32_t> integer(std::uint8_t key) const;
  std::optional<bool> boolean(std::uint8_t key) const;

  bool empty() const { return items_.empty(); }
  std::size_t size() const { return items_.size(); }
  /// Memory taken by the keys and values.
  std::size_t bytes() const;
  /// Writes the pairs without the header, so that more can be added.
  void write_pairs(Writer& w) const;
  void write(Writer& w) const;

 private:
  struct Item {
    std::string id;
    Buffer key, value;
  };
  std::vector<Item> items_;
};

/// The line and colour a player chose for the nameplate, shown to players with the client mod.
struct Plate {
  std::string line, color;
};

/// A player's place in a room. It can outlive the connection for a while.
struct Actor {
  std::int32_t number = 0;
  std::string user_id;
  Properties properties;
  std::shared_ptr<Peer> peer;  // null while away
  std::bitset<256> groups;
  std::int64_t left_at = 0;
  bool silenced = false;  // by staff
  bool spawned = false;
  Buffer last_move;  // the latest body movement, to know where the player stands
  bool visiting = false;  // an admin sent from the website, with no connection
  std::optional<Plate> plate;
};

struct CachedEvent {
  std::uint8_t code = 0;
  std::optional<Buffer> data;
  std::int32_t owner = 0, sender = 0;
  bool room = false;    // stored apart from its owner's own events
  bool global = false;  // outlives its owner
};

/// A room (Photon "game"): its players, properties and cached events.
class Room {
 public:
  static constexpr std::size_t kMaxCache = 20000, kMaxCacheBytes = 64 << 20;

  Room(std::string name, std::string family) : name(std::move(name)), family(std::move(family)) {}

  std::uint32_t id = 0;  // not reused while the server runs
  std::string name, family;
  std::int32_t master = 0;
  std::int32_t player_ttl = 0;  // ms an absent player's place is kept; -1: as long as the room
  std::int32_t flags = room_flag::kDeleteCacheOnLeave;
  Properties properties;
  std::map<std::int32_t, std::shared_ptr<Actor>> actors;  // connected or away, by number
  std::vector<CachedEvent> cache;  // changed only by Room, which counts its bytes

  std::size_t max_players() const;
  bool full() const { return max_players() && actors.size() >= max_players(); }
  bool open() const { return properties.boolean(room_property::kOpen).value_or(true); }
  bool visible() const { return properties.boolean(room_property::kVisible).value_or(true); }

  /// All connected players.
  const std::vector<std::shared_ptr<Actor>>& present() const { return present_; }
  std::shared_ptr<Actor> find(std::int32_t number) const;
  std::shared_ptr<Actor> find_away(const std::string& user_id) const;
  std::vector<std::int32_t> numbers() const;

  std::shared_ptr<Actor> add(const std::string& user_id);
  void connect(const std::shared_ptr<Actor>& a, std::shared_ptr<Peer> peer);
  void disconnect(const std::shared_ptr<Actor>& a);
  void remove(const std::shared_ptr<Actor>& a);
  /// Picks a new master if the current one has left. True if it changed.
  bool elect_master();

  /// Applies a cache operation. False if the event only did that and is not relayed.
  bool update_cache(const Actor& from, int mode, std::uint8_t code, const Value* data);

  std::size_t cache_bytes() const { return cache_bytes_; }

 private:
  void refresh();
  template <class Match>
  void forget(Match match) {
    std::erase_if(cache, [&](const CachedEvent& e) {
      if (!match(e)) return false;
      if (e.data) cache_bytes_ -= e.data->size();
      return true;
    });
  }
  std::size_t cache_bytes_ = 0;
  std::int32_t next_ = 1;
  std::vector<std::shared_ptr<Actor>> present_;
};

}  // namespace nebula::photon
