// SPDX-License-Identifier: GPL-3.0-only
#include "store/store.h"

#include <nlohmann/json.hpp>
#include <stdexcept>

#include "base/crypto.h"
#include "base/text.h"

namespace nebula {

using nlohmann::json;

namespace {

// Every step raises the database by one version. Steps are never changed once released.
constexpr const char* kMigrations[] = {R"sql(
  CREATE TABLE users (
    id TEXT PRIMARY KEY, username TEXT NOT NULL UNIQUE, display_name TEXT NOT NULL,
    salt TEXT NOT NULL, password_hash TEXT NOT NULL, joined TEXT NOT NULL,
    role TEXT NOT NULL, status TEXT NOT NULL, status_description TEXT NOT NULL,
    bio TEXT NOT NULL, bio_links TEXT NOT NULL, tags TEXT NOT NULL,
    avatar TEXT NOT NULL, fallback_avatar TEXT NOT NULL, home_location TEXT NOT NULL,
    allow_avatar_copying INTEGER NOT NULL, picture TEXT NOT NULL, represents TEXT NOT NULL,
    ban TEXT NOT NULL, bot_owner TEXT NOT NULL, device_keys TEXT NOT NULL,
    messages TEXT NOT NULL, agreements TEXT NOT NULL);
  CREATE TABLE contents (
    id TEXT PRIMARY KEY, kind TEXT NOT NULL, name TEXT NOT NULL, description TEXT NOT NULL,
    author_id TEXT NOT NULL, author_name TEXT NOT NULL, is_public INTEGER NOT NULL,
    tags TEXT NOT NULL, image TEXT NOT NULL, packages TEXT NOT NULL, version INTEGER NOT NULL,
    capacity INTEGER NOT NULL, recommended_capacity INTEGER NOT NULL, created TEXT NOT NULL,
    updated TEXT NOT NULL, published TEXT NOT NULL);
  CREATE TABLE files (
    id TEXT PRIMARY KEY, name TEXT NOT NULL, extension TEXT NOT NULL, owner_id TEXT NOT NULL,
    created TEXT NOT NULL, versions TEXT NOT NULL);
  CREATE TABLE notifications (
    id TEXT PRIMARY KEY, type TEXT NOT NULL, sender_id TEXT NOT NULL, sender_name TEXT NOT NULL,
    receiver_id TEXT NOT NULL, message TEXT NOT NULL, details TEXT NOT NULL,
    created TEXT NOT NULL, seen INTEGER NOT NULL);
  CREATE TABLE moderations (
    id TEXT PRIMARY KEY, type TEXT NOT NULL, source_id TEXT NOT NULL, target_id TEXT NOT NULL,
    created TEXT NOT NULL);
  CREATE TABLE favorites (
    id TEXT PRIMARY KEY, type TEXT NOT NULL, favorite_id TEXT NOT NULL, owner_id TEXT NOT NULL,
    tags TEXT NOT NULL);
  CREATE TABLE favorite_groups (
    id TEXT PRIMARY KEY, display_name TEXT NOT NULL, visibility TEXT NOT NULL);
  CREATE TABLE groups (
    id TEXT PRIMARY KEY, name TEXT NOT NULL, short_code TEXT NOT NULL UNIQUE,
    description TEXT NOT NULL, owner_id TEXT NOT NULL, created TEXT NOT NULL,
    members TEXT NOT NULL);
  CREATE TABLE friends (
    a TEXT NOT NULL, b TEXT NOT NULL, PRIMARY KEY (a, b)) WITHOUT ROWID;
  CREATE TABLE sessions (
    id TEXT PRIMARY KEY, user_id TEXT NOT NULL, game_version TEXT NOT NULL,
    used INTEGER NOT NULL);
)sql",
                                       R"sql(
  ALTER TABLE sessions ADD COLUMN proof TEXT NOT NULL DEFAULT '';
)sql"};

// Conversions for the parts of records that are stored as JSON.

std::string dump(const json& v) {
  return v.dump(-1, ' ', false, json::error_handler_t::replace);
}
json parse(const std::string& s) {
  return s.empty() ? json() : json::parse(s);
}

std::string dump(const std::optional<FileRef>& r) {
  return r ? dump(json{{"file", r->file_id}, {"version", r->version}}) : "";
}
std::optional<FileRef> parse_ref(const std::string& s) {
  const json v = parse(s);
  if (v.is_null()) return std::nullopt;
  return FileRef{v.at("file"), v.at("version")};
}

std::string dump(const std::optional<Ban>& b) {
  return b ? dump(json{{"reason", b->reason}, {"by", b->by}, {"at", b->at}}) : "";
}
std::optional<Ban> parse_ban(const std::string& s) {
  const json v = parse(s);
  if (v.is_null()) return std::nullopt;
  return Ban{v.at("reason"), v.at("by"), v.at("at")};
}

std::string dump(const std::vector<DeviceKey>& keys) {
  json out = json::array();
  for (const auto& k : keys) {
    out.push_back({{"id", k.id},
                   {"name", k.name},
                   {"hash", k.hash},
                   {"created", k.created},
                   {"used", k.used}});
  }
  return dump(out);
}
std::vector<DeviceKey> parse_keys(const std::string& s) {
  std::vector<DeviceKey> out;
  for (const json& k : json::parse(s)) {
    out.push_back({k.at("id"), k.at("name"), k.at("hash"), k.at("created"), k.at("used")});
  }
  return out;
}

std::string dump(const std::map<std::string, std::map<int, std::string>>& messages) {
  json out = json::object();
  for (const auto& [kind, slots] : messages) {
    for (const auto& [slot, text] : slots) out[kind][std::to_string(slot)] = text;
  }
  return dump(out);
}
std::map<std::string, std::map<int, std::string>> parse_messages(const std::string& s) {
  std::map<std::string, std::map<int, std::string>> out;
  const json v = json::parse(s);
  for (const auto& [kind, slots] : v.items()) {
    for (const auto& [slot, text] : slots.items()) out[kind][std::stoi(slot)] = text;
  }
  return out;
}

std::string dump(const std::vector<Package>& packages) {
  json out = json::array();
  for (const auto& p : packages) {
    out.push_back({{"platform", p.platform},
                   {"file", p.file.file_id},
                   {"version", p.file.version},
                   {"unity", p.unity_version},
                   {"assetVersion", p.asset_version},
                   {"created", p.created}});
  }
  return dump(out);
}
std::vector<Package> parse_packages(const std::string& s) {
  std::vector<Package> out;
  for (const json& p : json::parse(s)) {
    out.push_back({p.at("platform"),
                   {p.at("file"), p.at("version")},
                   p.at("unity"),
                   p.at("assetVersion"),
                   p.at("created")});
  }
  return out;
}

json to_json(const FileSlot& s) {
  json out{{"md5", s.md5}, {"size", s.size}, {"done", s.done}};
  if (s.sent_md5) out["sent"] = {{"md5", *s.sent_md5}, {"size", s.sent_size}};
  for (const auto& p : s.parts) out["parts"].push_back({{"etag", p.etag}, {"size", p.size}});
  return out;
}
FileSlot parse_slot(const json& v) {
  FileSlot s{v.at("md5"), v.at("size"), v.at("done"), {}, std::nullopt, 0};
  if (v.contains("sent")) {
    s.sent_md5 = v["sent"].at("md5");
    s.sent_size = v["sent"].at("size");
  }
  for (const json& p : v.value("parts", json::array()))
    s.parts.push_back({p.at("etag"), p.at("size")});
  return s;
}
std::string dump(const std::vector<FileVersion>& versions) {
  json out = json::array();
  for (const auto& v : versions) {
    json x{{"version", v.version}, {"created", v.created}};
    if (v.deleted) x["deleted"] = true;
    if (v.file) x["file"] = to_json(*v.file);
    if (v.signature) x["signature"] = to_json(*v.signature);
    out.push_back(std::move(x));
  }
  return dump(out);
}
std::vector<FileVersion> parse_versions(const std::string& s) {
  std::vector<FileVersion> out;
  for (const json& x : json::parse(s)) {
    FileVersion v{x.at("version"), x.at("created"), x.value("deleted", false), {}, {}};
    if (x.contains("file")) v.file = parse_slot(x["file"]);
    if (x.contains("signature")) v.signature = parse_slot(x["signature"]);
    out.push_back(std::move(v));
  }
  return out;
}

std::string_view name_of(ContentKind k) {
  return k == ContentKind::avatar ? "avatar" : "world";
}

}  // namespace

std::string_view to_string(Role r) {
  switch (r) {
    case Role::admin:
      return "admin";
    case Role::moderator:
      return "moderator";
    case Role::user:
      break;
  }
  return "user";
}
std::optional<Role> parse_role(std::string_view s) {
  for (const Role r : {Role::user, Role::moderator, Role::admin}) {
    if (to_string(r) == s) return r;
  }
  return std::nullopt;
}

const Package* Content::main_package() const {
  for (const auto& p : packages) {
    if (p.platform == "standalonewindows") return &p;
  }
  return packages.empty() ? nullptr : &packages.front();
}

Store::Store(const std::filesystem::path& data_dir)
    : directory_((std::filesystem::create_directories(data_dir / "files"), data_dir)),
      db_(data_dir / "nebulaware.db") {
  migrate();
  load();
}

void Store::migrate() {
  Statement& read = db_.prepare("PRAGMA user_version");
  read.bind();
  const std::int64_t have = read.next() ? read.integer(0) : 0;
  read.next();
  const auto latest = static_cast<std::int64_t>(std::size(kMigrations));
  if (have > latest) throw std::runtime_error("the database is from a newer version of the server");
  for (std::int64_t i = have; i < latest; ++i) {
    Transaction t(db_);
    db_.execute(kMigrations[i]);
    db_.execute(("PRAGMA user_version = " + std::to_string(i + 1)).c_str());
    t.commit();
  }
}

void Store::load() {
  const auto each = [&](std::string_view sql, auto&& take) {
    Statement& s = db_.prepare(sql);
    s.bind();
    while (s.next()) take(s);
  };
  each("SELECT * FROM users ORDER BY rowid", [&](const Statement& s) {
    User u;
    u.id = s.text(0);
    u.username = s.text(1);
    u.display_name = s.text(2);
    u.salt = s.text(3);
    u.password_hash = s.text(4);
    u.joined = s.text(5);
    u.role = parse_role(s.text(6)).value_or(Role::user);
    u.status = s.text(7);
    u.status_description = s.text(8);
    u.bio = s.text(9);
    u.bio_links = json::parse(s.text(10)).get<std::vector<std::string>>();
    u.tags = json::parse(s.text(11)).get<std::vector<std::string>>();
    u.avatar = s.text(12);
    u.fallback_avatar = s.text(13);
    u.home_location = s.text(14);
    u.allow_avatar_copying = s.integer(15) != 0;
    u.picture = parse_ref(s.text(16));
    if (const json r = parse(s.text(17)); r.is_string()) u.represents = r.get<std::string>();
    u.ban = parse_ban(s.text(18));
    u.bot_owner = s.text(19);
    u.keys = parse_keys(s.text(20));
    u.messages = parse_messages(s.text(21));
    u.agreements = json::parse(s.text(22)).get<std::map<std::string, std::string>>();
    names_[u.username] = u.id;
    users.put(std::move(u));
  });
  each("SELECT * FROM contents ORDER BY rowid", [&](const Statement& s) {
    Content c;
    c.id = s.text(0);
    c.kind = s.text(1) == "world" ? ContentKind::world : ContentKind::avatar;
    c.name = s.text(2);
    c.description = s.text(3);
    c.author_id = s.text(4);
    c.author_name = s.text(5);
    c.is_public = s.integer(6) != 0;
    c.tags = json::parse(s.text(7)).get<std::vector<std::string>>();
    c.image = parse_ref(s.text(8));
    c.packages = parse_packages(s.text(9));
    c.version = static_cast<int>(s.integer(10));
    c.capacity = static_cast<int>(s.integer(11));
    c.recommended_capacity = static_cast<int>(s.integer(12));
    c.created = s.text(13);
    c.updated = s.text(14);
    c.published = s.text(15);
    contents(c.kind).put(std::move(c));
  });
  each("SELECT * FROM files ORDER BY rowid", [&](const Statement& s) {
    file_records.put(
        {s.text(0), s.text(1), s.text(2), s.text(3), s.text(4), parse_versions(s.text(5))});
  });
  each("SELECT * FROM notifications ORDER BY rowid", [&](const Statement& s) {
    notifications.put({s.text(0), s.text(1), s.text(2), s.text(3), s.text(4), s.text(5), s.text(6),
                       s.text(7), s.integer(8) != 0});
  });
  each("SELECT * FROM moderations ORDER BY rowid", [&](const Statement& s) {
    moderations.put({s.text(0), s.text(1), s.text(2), s.text(3), s.text(4)});
  });
  each("SELECT * FROM favorites ORDER BY rowid", [&](const Statement& s) {
    favorites.put({s.text(0), s.text(1), s.text(2), s.text(3),
                   json::parse(s.text(4)).get<std::vector<std::string>>()});
  });
  each("SELECT * FROM favorite_groups ORDER BY rowid",
       [&](const Statement& s) { favorite_groups.put({s.text(0), s.text(1), s.text(2)}); });
  each("SELECT * FROM groups ORDER BY rowid", [&](const Statement& s) {
    groups.put({s.text(0), s.text(1), s.text(2), s.text(3), s.text(4), s.text(5),
                json::parse(s.text(6)).get<std::vector<std::string>>()});
  });
  each("SELECT * FROM sessions ORDER BY rowid", [&](const Statement& s) {
    sessions.put({s.text(0), s.text(1), s.text(2), s.integer(3), s.text(4)});
  });
  each("SELECT a, b FROM friends", [&](const Statement& s) {
    friends_[s.text(0)].push_back(s.text(1));
    friends_[s.text(1)].push_back(s.text(0));
  });
}

// ON CONFLICT keeps the rowid, and with it the order in which records were created.

User& Store::save(User v) {
  db_.prepare(R"sql(INSERT INTO users VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)
    ON CONFLICT (id) DO UPDATE SET username = excluded.username,
      display_name = excluded.display_name, salt = excluded.salt,
      password_hash = excluded.password_hash, role = excluded.role, status = excluded.status,
      status_description = excluded.status_description, bio = excluded.bio,
      bio_links = excluded.bio_links, tags = excluded.tags, avatar = excluded.avatar,
      fallback_avatar = excluded.fallback_avatar, home_location = excluded.home_location,
      allow_avatar_copying = excluded.allow_avatar_copying, picture = excluded.picture,
      represents = excluded.represents, ban = excluded.ban, bot_owner = excluded.bot_owner,
      device_keys = excluded.device_keys, messages = excluded.messages,
      agreements = excluded.agreements)sql")
      .bind(v.id, v.username, v.display_name, v.salt, v.password_hash, v.joined, to_string(v.role),
            v.status, v.status_description, v.bio, dump(json(v.bio_links)), dump(json(v.tags)),
            v.avatar, v.fallback_avatar, v.home_location, v.allow_avatar_copying, dump(v.picture),
            v.represents ? dump(json(*v.represents)) : "", dump(v.ban), v.bot_owner, dump(v.keys),
            dump(v.messages), dump(json(v.agreements)))
      .run();
  names_[v.username] = v.id;
  return users.put(std::move(v));
}

Content& Store::save(Content v) {
  db_.prepare(R"sql(INSERT INTO contents VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)
    ON CONFLICT (id) DO UPDATE SET name = excluded.name, description = excluded.description,
      author_id = excluded.author_id, author_name = excluded.author_name,
      is_public = excluded.is_public, tags = excluded.tags, image = excluded.image,
      packages = excluded.packages, version = excluded.version, capacity = excluded.capacity,
      recommended_capacity = excluded.recommended_capacity, updated = excluded.updated,
      published = excluded.published)sql")
      .bind(v.id, name_of(v.kind), v.name, v.description, v.author_id, v.author_name, v.is_public,
            dump(json(v.tags)), dump(v.image), dump(v.packages), v.version, v.capacity,
            v.recommended_capacity, v.created, v.updated, v.published)
      .run();
  return contents(v.kind).put(std::move(v));
}

File& Store::save(File v) {
  db_.prepare(R"sql(INSERT INTO files VALUES (?,?,?,?,?,?)
    ON CONFLICT (id) DO UPDATE SET name = excluded.name, versions = excluded.versions)sql")
      .bind(v.id, v.name, v.extension, v.owner_id, v.created, dump(v.versions))
      .run();
  return file_records.put(std::move(v));
}

Notification& Store::save(Notification v) {
  db_.prepare(R"sql(INSERT INTO notifications VALUES (?,?,?,?,?,?,?,?,?)
    ON CONFLICT (id) DO UPDATE SET seen = excluded.seen)sql")
      .bind(v.id, v.type, v.sender_id, v.sender_name, v.receiver_id, v.message, v.details,
            v.created, v.seen)
      .run();
  return notifications.put(std::move(v));
}

Moderation& Store::save(Moderation v) {
  db_.prepare("INSERT OR REPLACE INTO moderations VALUES (?,?,?,?,?)")
      .bind(v.id, v.type, v.source_id, v.target_id, v.created)
      .run();
  return moderations.put(std::move(v));
}

Favorite& Store::save(Favorite v) {
  db_.prepare("INSERT OR REPLACE INTO favorites VALUES (?,?,?,?,?)")
      .bind(v.id, v.type, v.favorite_id, v.owner_id, dump(json(v.tags)))
      .run();
  return favorites.put(std::move(v));
}

FavoriteGroup& Store::save(FavoriteGroup v) {
  db_.prepare("INSERT OR REPLACE INTO favorite_groups VALUES (?,?,?)")
      .bind(v.id, v.display_name, v.visibility)
      .run();
  return favorite_groups.put(std::move(v));
}

Group& Store::save(Group v) {
  db_.prepare(R"sql(INSERT INTO groups VALUES (?,?,?,?,?,?,?)
    ON CONFLICT (id) DO UPDATE SET name = excluded.name, description = excluded.description,
      owner_id = excluded.owner_id, members = excluded.members)sql")
      .bind(v.id, v.name, v.short_code, v.description, v.owner_id, v.created, dump(json(v.members)))
      .run();
  return groups.put(std::move(v));
}

Session& Store::save(Session v) {
  db_.prepare("INSERT OR REPLACE INTO sessions VALUES (?,?,?,?,?)")
      .bind(v.id, v.user_id, v.game_version, v.used, v.proof)
      .run();
  return sessions.put(std::move(v));
}

// Each erase() copies the id first: `v` is usually the record inside the table.

void Store::erase(const User& v) {
  const std::string id = v.id;
  Transaction t(db_);
  db_.prepare("DELETE FROM users WHERE id = ?").bind(id).run();
  db_.prepare("DELETE FROM friends WHERE a = ?1 OR b = ?1").bind(id).run();
  t.commit();
  for (const std::string& f : friends(id)) std::erase(friends_[f], id);
  friends_.erase(id);
  names_.erase(v.username);
  users.remove(id);
}
void Store::erase(const Content& v) {
  const std::string id = v.id;
  const ContentKind kind = v.kind;
  db_.prepare("DELETE FROM contents WHERE id = ?").bind(id).run();
  contents(kind).remove(id);
}
void Store::erase(const File& v) {
  const std::string id = v.id;
  db_.prepare("DELETE FROM files WHERE id = ?").bind(id).run();
  file_records.remove(id);
}
void Store::erase(const Notification& v) {
  const std::string id = v.id;
  db_.prepare("DELETE FROM notifications WHERE id = ?").bind(id).run();
  notifications.remove(id);
}
void Store::erase(const Moderation& v) {
  const std::string id = v.id;
  db_.prepare("DELETE FROM moderations WHERE id = ?").bind(id).run();
  moderations.remove(id);
}
void Store::erase(const Favorite& v) {
  const std::string id = v.id;
  db_.prepare("DELETE FROM favorites WHERE id = ?").bind(id).run();
  favorites.remove(id);
}
void Store::erase(const FavoriteGroup& v) {
  const std::string id = v.id;
  db_.prepare("DELETE FROM favorite_groups WHERE id = ?").bind(id).run();
  favorite_groups.remove(id);
}
void Store::erase(const Group& v) {
  const std::string id = v.id;
  db_.prepare("DELETE FROM groups WHERE id = ?").bind(id).run();
  groups.remove(id);
}
void Store::erase(const Session& v) {
  const std::string id = v.id;
  db_.prepare("DELETE FROM sessions WHERE id = ?").bind(id).run();
  sessions.remove(id);
}

const std::vector<std::string>& Store::friends(std::string_view user) const {
  static const std::vector<std::string> kNone;
  const auto it = friends_.find(user);
  return it == friends_.end() ? kNone : it->second;
}
bool Store::are_friends(std::string_view a, std::string_view b) const {
  return std::ranges::contains(friends(a), b);
}
void Store::befriend(const std::string& a, const std::string& b) {
  if (a == b || are_friends(a, b)) return;
  db_.prepare("INSERT OR IGNORE INTO friends VALUES (?,?)")
      .bind(std::min(a, b), std::max(a, b))
      .run();
  friends_[a].push_back(b);
  friends_[b].push_back(a);
}
void Store::unfriend(const std::string& a, const std::string& b) {
  if (!are_friends(a, b)) return;
  db_.prepare("DELETE FROM friends WHERE a = ? AND b = ?")
      .bind(std::min(a, b), std::max(a, b))
      .run();
  std::erase(friends_[a], b);
  std::erase(friends_[b], a);
}

User* Store::find_user(std::string_view name) {
  const auto it = names_.find(lower(name));
  return it == names_.end() ? nullptr : users.find(it->second);
}

void Store::check_name(std::string_view name) {
  const bool ok = name.size() >= 3 && name.size() <= 32 && std::ranges::all_of(name, [](char c) {
                    return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                           (c >= '0' && c <= '9') || c == '_' || c == ' ' || c == '.' || c == '-' || c == '/';
                  });
  if (!ok) {
    throw std::invalid_argument(
        "Names need 3-32 letters, digits, spaces, dots, dashes or underscores");
  }
}
void Store::check_password(std::string_view password) {
  if (password.size() < 8) throw std::invalid_argument("Password needs at least 8 characters");
}

User& Store::add_user(std::string_view name, std::string_view salt, std::string_view hash) {
  check_name(name);
  if (find_user(name)) throw std::invalid_argument("That name is taken");
  User u;
  u.id = new_id("usr");
  u.username = lower(name);
  u.display_name = name;
  u.salt = salt;
  u.password_hash = hash;
  u.joined = iso_time();
  u.tags = {"system_avatar_access", "system_world_access"};
  u.avatar = default_avatar();
  return save(std::move(u));
}

std::string Store::default_avatar() const {
  if (avatars.contains(builtin::kAvatar)) return std::string(builtin::kAvatar);
  // The first one that is public.
  for (const Content& c : avatars) {
    if (c.is_public && !c.packages.empty()) return c.id;
  }
  return "";
}

std::string Store::world_or_any(std::string_view preferred) const {
  for (const std::string_view id : {preferred, builtin::kHome, builtin::kHub}) {
    if (!id.empty() && worlds.contains(id)) return std::string(id);
  }
  return worlds.empty() ? "" : worlds.begin()->id;
}

void Store::dress_everyone() {
  const std::string fallback = default_avatar();
  Transaction t(db_);
  for (User& u : users) {
    if (avatars.contains(u.avatar) || u.avatar == fallback) continue;
    u.avatar = fallback;
    save(User(u));
  }
  t.commit();
}

}  // namespace nebula
