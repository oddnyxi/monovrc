// SPDX-License-Identifier: GPL-3.0-only
#include "app/legacy_import.h"

#include <format>
#include <fstream>
#include <nlohmann/json.hpp>
#include <stdexcept>

#include "base/text.h"

namespace nebula {
namespace {

using nlohmann::json;
namespace fs = std::filesystem;

/// Missing and null both count as absent.
template <class T>
T get(const json& v, const char* key, T otherwise = {}) {
  const auto it = v.find(key);
  return it == v.end() || it->is_null() ? otherwise : it->get<T>();
}

std::optional<FileRef> ref(const json& v, const char* key) {
  const auto it = v.find(key);
  if (it == v.end() || !it->is_object()) return std::nullopt;
  return FileRef{it->at("fileId"), it->at("ver")};
}

User user(const json& v) {
  User u;
  u.id = v.at("id");
  u.username = v.at("username");
  u.display_name = v.at("displayName");
  u.salt = v.at("salt");
  u.password_hash = v.at("hash");
  u.joined = get<std::string>(v, "joined", iso_time());
  u.role = parse_role(get<std::string>(v, "role")).value_or(Role::user);
  u.status = get<std::string>(v, "status", "active");
  u.status_description = get<std::string>(v, "statusDescription");
  u.bio = get<std::string>(v, "bio");
  u.bio_links = get<std::vector<std::string>>(v, "bioLinks");
  u.tags = get<std::vector<std::string>>(v, "tags");
  u.avatar = get<std::string>(v, "avatar");
  u.fallback_avatar = get<std::string>(v, "fallback");
  u.home_location = get<std::string>(v, "homeLocation");
  u.allow_avatar_copying = get<bool>(v, "allowAvatarCopying", true);
  u.picture = ref(v, "picture");
  if (v.contains("represents") && v["represents"].is_string()) u.represents = v["represents"];
  if (const json b = get<json>(v, "banned"); b.is_object()) {
    u.ban =
        Ban{get<std::string>(b, "reason"), get<std::string>(b, "by"), get<std::string>(b, "at")};
  }
  if (v.contains("bot") && v["bot"].is_string()) u.bot_owner = v["bot"];
  for (const json& k : get<json>(v, "keys", json::array())) {
    u.keys.push_back({k.at("id"), get<std::string>(k, "name"), k.at("hash"),
                      get<std::string>(k, "created"), get<std::string>(k, "used")});
  }
  const json messages = get<json>(v, "messages", json::object());
  for (const auto& [kind, slots] : messages.items()) {
    for (const auto& [slot, text] : slots.items()) {
      if (text.is_string()) u.messages[kind][std::stoi(slot)] = text;
    }
  }
  u.agreements = get<std::map<std::string, std::string>>(v, "agreements");
  return u;
}

FileSlot slot(const json& v) {
  FileSlot s;
  s.md5 = v.at("md5");
  s.size = v.at("size");
  s.done = get<bool>(v, "done");
  return s;
}

/// Files added by the owner had no version list and a different name on disk.
File file(const json& v) {
  File f{v.at("id"),
         get<std::string>(v, "name"),
         v.at("extension"),
         get<std::string>(v, "ownerId"),
         get<std::string>(v, "created", iso_time()),
         {}};
  if (!v.contains("versions")) {
    FileSlot s = slot(v);
    s.done = true;
    f.versions = {{0, f.created, false, {}, {}}, {1, f.created, false, s, {}}};
    return f;
  }
  for (const json& x : v["versions"]) {
    FileVersion n{x.at("version"),
                  get<std::string>(x, "created", f.created),
                  get<bool>(x, "deleted"),
                  {},
                  {}};
    if (x.contains("file")) n.file = slot(x["file"]);
    if (x.contains("signature")) n.signature = slot(x["signature"]);
    f.versions.push_back(std::move(n));
  }
  while (!f.versions.back().complete())
    f.versions.pop_back();  // incomplete when the old server stopped
  return f;
}

Content content(ContentKind kind, const json& v, const std::string& unity) {
  Content c;
  c.kind = kind;
  c.id = v.at("id");
  c.name = v.at("name");
  c.description = get<std::string>(v, "description");
  c.author_id = get<std::string>(v, "authorId");
  c.author_name = get<std::string>(v, "authorName", "local");
  c.is_public = get<std::string>(v, "releaseStatus", "public") == "public";
  c.tags = get<std::vector<std::string>>(v, "tags");
  c.image = ref(v, "image");
  c.version = get<int>(v, "version", 1);
  c.capacity = get<int>(v, "capacity", 16);
  c.recommended_capacity = get<int>(v, "recommendedCapacity");
  c.created = get<std::string>(v, "created", iso_time());
  c.updated = get<std::string>(v, "updated");
  c.published = get<std::string>(v, "published");
  for (const json& p : get<json>(v, "packages", json::array())) {
    c.packages.push_back({p.at("platform"),
                          {p.at("fileId"), p.at("ver")},
                          get<std::string>(p, "unityVersion", unity),
                          get<int>(p, "assetVersion", 1),
                          get<std::string>(p, "created", c.created)});
  }
  if (const auto id = get<std::string>(v, "fileId"); c.packages.empty() && !id.empty()) {
    c.packages.push_back(
        {"standalonewindows", {id, 1}, get<std::string>(v, "unityVersion", unity), 4, c.created});
  }
  return c;
}

bool bring(const fs::path& from, const fs::path& to) {
  std::error_code error;
  if (!fs::exists(from) || fs::exists(to)) return fs::exists(to);
  fs::create_hard_link(from, to, error);
  if (error) fs::copy_file(from, to, error);
  return !error;
}

}  // namespace

std::string import_legacy(Store& store, const fs::path& from) {
  if (!store.users.empty()) throw std::runtime_error("the new database already has accounts in it");
  std::ifstream in(from / "store.json");
  if (!in) throw std::runtime_error("there is no store.json in that folder");
  const json old = json::parse(in);
  const auto each = [&](const char* table, auto&& take) {
    const json records = get<json>(old, table, json::object());
    for (const auto& [key, v] : records.items()) take(key, v);
  };

  int lost = 0;
  Transaction t(store.database());
  each("files", [&](const std::string&, const json& v) {
    const File f = file(v);
    const bool versioned = v.contains("versions");
    for (const FileVersion& x : f.versions) {
      if (!x.version || x.deleted) continue;
      const std::string name = std::format("{}.{}.file", f.id, x.version);
      const fs::path had = from / "files" / (versioned ? name : f.id + f.extension);
      lost += !bring(had, store.files() / name);
      if (x.signature) {
        const std::string sig = std::format("{}.{}.signature", f.id, x.version);
        lost += !bring(from / "files" / sig, store.files() / sig);
      }
    }
    store.save(f);
  });
  each("worlds", [&](const std::string&, const json& v) {
    store.save(content(ContentKind::world, v, "2019.4.31f1"));
  });
  each("avatars", [&](const std::string&, const json& v) {
    store.save(content(ContentKind::avatar, v, "2019.4.31f1"));
  });
  each("users", [&](const std::string&, const json& v) { store.save(user(v)); });
  for (const json& pair : get<json>(old, "friends", json::array())) {
    if (store.users.contains(pair.at(0).get<std::string>()) &&
        store.users.contains(pair.at(1).get<std::string>())) {
      store.befriend(pair[0], pair[1]);
    }
  }
  each("notifications", [&](const std::string&, const json& v) {
    if (get<bool>(v, "hidden")) return;
    store.save(Notification{v.at("id"), v.at("type"), v.at("senderUserId"),
                            get<std::string>(v, "senderUsername"), v.at("receiverUserId"),
                            get<std::string>(v, "message"), get<std::string>(v, "details", "{}"),
                            get<std::string>(v, "created_at", iso_time()), get<bool>(v, "seen")});
  });
  each("moderations", [&](const std::string&, const json& v) {
    store.save(Moderation{v.at("id"), v.at("type"), v.at("source"), v.at("target"),
                          get<std::string>(v, "created")});
  });
  each("favorites", [&](const std::string&, const json& v) {
    store.save(Favorite{v.at("id"), v.at("type"), v.at("favoriteId"), v.at("owner"),
                        get<std::vector<std::string>>(v, "tags")});
  });
  each("groups", [&](const std::string& key, const json& v) {
    store.save(
        FavoriteGroup{key, get<std::string>(v, "displayName"), get<std::string>(v, "visibility")});
  });
  each("socialGroups", [&](const std::string&, const json& v) {
    store.save(Group{v.at("id"), v.at("name"), v.at("shortCode"),
                     get<std::string>(v, "description"), v.at("ownerId"),
                     get<std::string>(v, "created"), get<std::vector<std::string>>(v, "members")});
  });
  t.commit();
  // Bots keep their key, so that they can still sign in.
  if (fs::exists(from / "bot.key") && from != store.directory()) {
    fs::copy_file(from / "bot.key", store.directory() / "bot.key",
                  fs::copy_options::overwrite_existing);
  }
  return std::format("{} accounts, {} worlds, {} avatars, {} groups and {} files{}",
                     store.users.size(), store.worlds.size(), store.avatars.size(),
                     store.groups.size(), store.file_records.size(),
                     lost ? std::format("; {} files were missing from the old folder", lost) : "");
}

}  // namespace nebula
