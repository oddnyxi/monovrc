// SPDX-License-Identifier: GPL-3.0-only
// The records kept by the server.
#pragma once

#include <array>
#include <cstdint>
#include <map>
#include <optional>
#include <set>
#include <string>
#include <string_view>
#include <vector>

namespace nebula {

enum class Role { user, moderator, admin };
std::string_view to_string(Role r);
std::optional<Role> parse_role(std::string_view s);

struct FileRef {
  std::string file_id;
  int version = 0;
  bool operator==(const FileRef&) const = default;
};

struct Ban {
  std::string reason, by, at;
};

/// Signs one device in without its owner's password. Only the hash is stored.
struct DeviceKey {
  std::string id, name, hash, created, used;
};

struct User {
  std::string id, username, display_name;
  std::string salt, password_hash;
  std::string joined;
  Role role = Role::user;
  std::string status = "active", status_description, bio;
  std::vector<std::string> bio_links, tags;
  std::string avatar, fallback_avatar, home_location;
  bool allow_avatar_copying = true;
  std::optional<FileRef> picture;
  /// The group on the nameplate. Unset: the first one joined. Empty: none.
  std::optional<std::string> represents;
  std::optional<Ban> ban;
  std::string bot_owner;  // for bots: the owner's user id, "key" or "local"
  std::vector<DeviceKey> keys;
  std::map<std::string, std::map<int, std::string>> messages;  // kind -> slot -> text
  std::map<std::string, std::string> agreements;               // agreement -> when it was accepted

  bool staff() const { return role != Role::user; }
};

enum class ContentKind { avatar, world };

/// One platform's build of an avatar or world.
struct Package {
  std::string platform;
  FileRef file;
  std::string unity_version;
  int asset_version = 1;
  std::string created;
};

struct Content {
  ContentKind kind = ContentKind::avatar;
  std::string id, name, description;
  std::string author_id, author_name;
  bool is_public = false;
  std::vector<std::string> tags;
  std::optional<FileRef> image;
  std::vector<Package> packages;
  int version = 0;
  int capacity = 16, recommended_capacity = 0;  // worlds only
  std::string created, updated, published;

  const Package* main_package() const;
};

/// The file itself, or its signature.
struct FileSlot {
  struct Part {
    std::string etag;
    std::int64_t size = 0;
  };
  std::string md5;
  std::int64_t size = 0;
  bool done = false;
  std::vector<Part> parts;              // during a multipart upload
  std::optional<std::string> sent_md5;  // during a single upload
  std::int64_t sent_size = 0;
};

struct FileVersion {
  int version = 0;
  std::string created;
  bool deleted = false;
  std::optional<FileSlot> file, signature;

  bool complete() const {
    return version == 0 || (file && file->done && (!signature || signature->done));
  }
};

struct File {
  std::string id, name, extension, owner_id, created;
  std::vector<FileVersion> versions;  // by number; 0 is a placeholder the SDK expects
};

struct Notification {
  std::string id, type, sender_id, sender_name, receiver_id, message;
  std::string details = "{}";  // JSON
  std::string created;
  bool seen = false;
};

struct Moderation {
  std::string id, type, source_id, target_id, created;
};

struct Favorite {
  std::string id, type, favorite_id, owner_id;
  std::vector<std::string> tags;
};

struct FavoriteGroup {
  std::string id;  // "<user>/<type>/<name>"
  std::string display_name, visibility;
};

struct Group {
  std::string id, name, short_code, description, owner_id, created;
  std::vector<std::string> members;
};

struct Session {
  std::string id;  // sha256 of the token
  std::string user_id;
  std::string game_version;
  std::int64_t used = 0;
  /// Hash of the secret that a client has to present for an access pass, besides the token: its
  /// device key, or for bots one made at sign-in. Empty until a client presents one.
  std::string proof;
};

}  // namespace nebula
