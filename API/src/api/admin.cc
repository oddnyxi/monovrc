// SPDX-License-Identifier: GPL-3.0-only
#include "api/admin.h"

#include <algorithm>
#include <format>
#include <fstream>
#include <map>

#include "api/content.h"
#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

namespace fs = std::filesystem;

struct NewContent {
  ContentKind kind;
  fs::path file;
  std::string id, name;
  const User* owner = nullptr;
  int capacity = 16;
  bool link = false;  // hard-link instead of copying, for a game folder that stays in place
};

/// Registers a Unity asset bundle the owner has the right to use. Returns its Unity version.
std::string add_content(Store& store, const ContentLibrary& library, const NewContent& n) {
  const auto unity = bundle_unity_version(n.file);
  if (!unity) fail(400, "not a Unity asset bundle");
  File f;
  f.id = new_id("file");
  f.extension = n.kind == ContentKind::world ? ".vrcw" : ".vrca";
  f.name = n.name + f.extension;
  f.owner_id = n.owner ? n.owner->id : "";
  f.created = iso_time();
  const fs::path to = library.path(f, 1, ContentLibrary::Slot::file);
  std::error_code no_link;
  if (n.link) fs::create_hard_link(n.file, to, no_link);
  if (!n.link || no_link) fs::copy_file(n.file, to);

  Hasher hash(Hasher::Kind::md5);
  std::ifstream in(to, std::ios::binary);
  Buffer chunk(1 << 20);
  while (in.read(reinterpret_cast<char*>(chunk.data()), static_cast<std::streamsize>(chunk.size())),
         in.gcount() > 0) {
    hash.update({chunk.data(), static_cast<std::size_t>(in.gcount())});
  }
  FileSlot slot;
  slot.md5 = base64(hash.finish());
  slot.size = static_cast<std::int64_t>(fs::file_size(to));
  slot.done = true;
  f.versions = {{0, f.created, false, {}, {}}, {1, f.created, false, slot, {}}};
  store.save(f);

  Content c;
  c.kind = n.kind;
  c.id = n.id;
  c.name = n.name;
  c.author_id = f.owner_id;
  c.author_name = n.owner ? n.owner->display_name : "local";
  c.is_public = true;
  c.capacity = n.capacity;
  c.created = f.created;
  c.version = 1;
  c.packages = {{"standalonewindows", {f.id, 1}, *unity, 4, f.created}};
  store.save(std::move(c));
  return *unity;
}

/// The id in a file name such as avtr_....vrca.
std::string id_in(std::string_view name, std::initializer_list<std::string_view> prefixes) {
  for (const auto prefix : prefixes) {
    const auto at = name.find(prefix);
    if (at == std::string_view::npos) continue;
    const std::string id = lower(name.substr(at, prefix.size() + 36));
    if (is_id(id, prefix)) return id;
  }
  return "";
}

json import_builtin(Store& store, const ContentLibrary& library, const Config& config,
                    const fs::path& game) {
  const fs::path base = fs::is_directory(game / "Worlds") || fs::is_directory(game / "Avatars")
                            ? game
                            : game / "VRChat_Data" / "StreamingAssets";
  if (!fs::is_directory(base)) {
    fail(400,
         "No VRChat_Data/StreamingAssets in that folder. Give the folder that holds VRChat.exe");
  }
  const std::map<std::string, std::string, std::less<>> names{
      {std::string(builtin::kHome), "Home"},
      {std::string(builtin::kHub), "The Hub"},
      {std::string(builtin::kTutorial), "Tutorial"}};
  int worlds = 0, avatars = 0, had = 0;
  std::map<std::string, int> versions;
  json skipped = json::array();
  for (const ContentKind kind : {ContentKind::world, ContentKind::avatar}) {
    const bool world = kind == ContentKind::world;
    const fs::path folder = base / (world ? "Worlds" : "Avatars");
    if (!fs::is_directory(folder)) continue;
    std::vector<fs::path> files;
    for (const auto& entry : fs::directory_iterator(folder)) files.push_back(entry.path());
    std::ranges::sort(files);
    for (const auto& file : files) {
      const std::string extension = lower(file.extension().string());
      if (extension != ".vrcw" && extension != ".vrca") continue;
      const std::string name = file.filename().string();
      const std::string id = world ? id_in(name, {"wrld_", "wld_"}) : id_in(name, {"avtr_"});
      if (id.empty()) {
        skipped.push_back(name + ": no id in the name");
        continue;
      }
      if (store.contents(kind).contains(id)) {
        ++had;
        continue;
      }
      const auto known = names.find(id);
      const std::string title = known != names.end()
                                    ? known->second
                                    : std::format("Built-in {} {}", world ? "world" : "avatar",
                                                  id.substr(id.find('_') + 1, 8));
      try {
        ++versions[add_content(store, library, {kind, file, id, title, nullptr, 16, true})];
        ++(world ? worlds : avatars);
      } catch (const HttpError& e) {
        skipped.push_back(name + ": " + e.what());
      }
    }
  }
  store.dress_everyone();
  const std::string home = store.world_or_any(config.home_world);
  return {{"worlds", worlds},   {"avatars", avatars},
          {"already", had},     {"unity", versions},
          {"skipped", skipped}, {"home", home.empty() ? "" : store.worlds.find(home)->name}};
}

std::string text(const json& arguments, const char* key) {
  return arguments.value(key, "");
}

}  // namespace

json run_admin_command(Store& store, const Config& config, std::string_view command,
                       const json& arguments) {
  const ContentLibrary library(store, config);
  const auto account = [&]() -> User& {
    User* u = store.find_user(text(arguments, "name"));
    if (!u) fail(404, std::format("No account named {}", text(arguments, "name")));
    return *u;
  };
  if (command == "add-user") {
    const std::string password = text(arguments, "password"), salt = random_hex(16);
    Store::check_password(password);
    const User& u = store.add_user(text(arguments, "name"), salt, hash_password(password, salt));
    return {{"id", u.id}, {"displayName", u.display_name}};
  }
  if (command == "reset-password") {
    User& u = account();
    Store::check_password(text(arguments, "password"));
    u.salt = random_hex(16);
    u.password_hash = hash_password(text(arguments, "password"), u.salt);
    u.keys.clear();
    store.save(u);
    store.erase_if(store.sessions, [&](const Session& s) { return s.user_id == u.id; });
    return {{"displayName", u.display_name}};
  }
  if (command == "role") {
    const auto role = parse_role(text(arguments, "role"));
    if (!role) fail(400, "The role is user, moderator or admin");
    User& u = account();
    u.role = *role;
    store.save(u);
    return {{"displayName", u.display_name}, {"role", to_string(*role)}};
  }
  if (command == "list") {
    json out{{"users", json::array()}, {"worlds", json::array()}, {"avatars", json::array()}};
    for (const User& u : store.users) out["users"].push_back({u.id, u.display_name});
    for (const Content& c : store.worlds) out["worlds"].push_back({c.id, c.name});
    for (const Content& c : store.avatars) out["avatars"].push_back({c.id, c.name});
    return out;
  }
  if (command == "import-builtin") {
    return import_builtin(store, library, config, text(arguments, "path"));
  }
  if (command == "add-world" || command == "add-avatar") {
    NewContent n{command == "add-world" ? ContentKind::world : ContentKind::avatar,
                 text(arguments, "path"), text(arguments, "id"), text(arguments, "name")};
    const bool world = n.kind == ContentKind::world;
    if (n.name.empty()) fail(400, "--name is needed");
    if (n.id.empty()) n.id = new_id(world ? "wrld" : "avtr");
    if (!is_id(n.id, world ? "wrld_" : "avtr_")) fail(400, "That id isn't valid");
    if (store.contents(n.kind).contains(n.id)) fail(400, "That id is already in use");
    if (const std::string owner = text(arguments, "owner"); !owner.empty()) {
      n.owner = store.find_user(owner);
      if (!n.owner) fail(404, "No such owner");
    }
    n.capacity = static_cast<int>(parse_int(text(arguments, "capacity")).value_or(16));
    if (n.capacity < 1 || n.capacity > 80) fail(400, "Capacity is 1 to 80");
    const std::string unity = add_content(store, library, n);
    if (!world) store.dress_everyone();
    return {{"id", n.id}, {"unity", unity}, {"matches", unity == config.unity_version}};
  }
  if (command == "backup") {
    store.database().backup(text(arguments, "path"));
    return {{"ok", true}};
  }
  fail(404, "Unknown command");
}

}  // namespace nebula::api
