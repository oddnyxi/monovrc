// SPDX-License-Identifier: GPL-3.0-only
// The JSON representation of records. Field names follow the community description of the VRChat
// API as of July 2022 (https://github.com/vrchatapi/specification, MIT).
#pragma once

#include <string>
#include <string_view>

#include "api/content.h"
#include "store/store.h"

namespace nebula::api {

struct Presence {
  std::string user_id, world_id, instance_id;
  std::int64_t seen = 0;
  bool in_game = false;  // false: only on the website
  std::int64_t seen_in_game = 0;
  bool had_pipeline = false;

  std::string location() const { return world_id.empty() ? "" : world_id + ":" + instance_id; }
};

/// The parsed form of "12345~private(usr_x)~canRequestInvite~region(eu)".
struct InstanceName {
  enum class Kind { open, friends_of_guests, friends, invite };
  explicit InstanceName(std::string_view id);
  std::string name, owner, region = "us";
  Kind kind = Kind::open;
  bool can_request_invite = false;

  std::string_view type() const;  // public, hidden, friends or private
};

class Views {
 public:
  Views(const Store& store, const Config& config, const ContentLibrary& content,
        const StringMap<Presence>& presence)
      : store_(store), config_(config), content_(content), presence_(presence) {}

  /// A user as seen by `viewer`. Without a viewer nothing is hidden and nobody is a friend.
  json user(const User& u, const User* viewer = nullptr) const;
  /// A user as seen by themselves.
  json current_user(const User& u) const;
  json avatar(const Content& a) const;
  /// from_game: staff are reported as the world's author, because the 2022 client only sends its
  /// moderation buttons' events for a world's author.
  json world(const Content& w, bool full, const User* viewer = nullptr,
             bool from_game = false) const;
  json instance(const Content& w, const std::string& id, const User* viewer) const;
  json file(const File& f) const;
  /// The profile the Photon server attaches to a player: user, avatarDict and favatarDict.
  json photon_profile(const User& u) const;

  /// Whether a viewer may see an instance and the people in it.
  bool may_see(std::string_view world, std::string_view instance, const User* viewer) const;
  static std::string short_name(std::string_view world, std::string_view instance);
  std::string picture(const User& u) const;

 private:
  std::vector<const Presence*> people_in(std::string_view world,
                                         std::string_view instance = {}) const;
  std::string blank_image() const { return config_.base_url() + "/api/1/image/blank.png"; }
  std::string asset_url(const Content* c) const;
  std::string image_url(const Content* c) const;
  std::string thumbnail_url(const Content* c) const;
  std::string author_name(const Content& c) const;
  json packages(const Content& c) const;
  std::vector<std::string> tags(const User& u) const;
  static std::string_view developer_type(const User& u);

  const Store& store_;
  const Config& config_;
  const ContentLibrary& content_;
  const StringMap<Presence>& presence_;
};

/// GET /config, the remote settings the game requests first.
json remote_config(const Config& config, const Store& store);

}  // namespace nebula::api
