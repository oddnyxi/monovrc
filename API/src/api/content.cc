// SPDX-License-Identifier: GPL-3.0-only
#include "api/content.h"

#include <algorithm>
#include <array>
#include <format>
#include <fstream>
#include <set>

#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr std::string_view kBundle{"UnityFS\0", 8};
constexpr std::string_view kGzip{"\x1f\x8b", 2};
constexpr std::string_view kPng{"\x89PNG", 4};
constexpr std::string_view kJpeg{"\xff\xd8\xff", 3};

const std::array<FileKind, 6> kKinds{{
    {".vrca", "application/x-avatar", &Config::max_avatar_mb, kBundle},
    {".vrcw", "application/x-world", &Config::max_world_mb, kBundle},
    {".unitypackage", "application/gzip", &Config::max_avatar_mb, kGzip},
    {".png", "image/png", &Config::max_image_mb, kPng},
    {".jpg", "image/jpeg", &Config::max_image_mb, kJpeg},
    {".jpeg", "image/jpeg", &Config::max_image_mb, kJpeg},
}};

constexpr std::string_view kPlatforms[] = {"standalonewindows", "android"};

std::string_view noun(ContentKind k) {
  return k == ContentKind::world ? "world" : "avatar";
}
std::string_view title(ContentKind k) {
  return k == ContentKind::world ? "World" : "Avatar";
}

/// "2019.4.31f1" -> 201904. Used to compare which version can load what.
std::optional<int> unity_minor(std::string_view v) {
  const auto parts = split(v, '.');
  if (parts.size() < 2) return std::nullopt;
  const auto major = parse_int(parts[0]), minor = parse_int(parts[1]);
  if (!major || !minor) return std::nullopt;
  return static_cast<int>(*major * 100 + *minor);
}

// system_ and admin_ tags grant powers in the game, so uploads may not carry them.
bool tag_ok(std::string_view t) {
  if (!t.starts_with("author_") && !t.starts_with("content_")) return false;
  return t.size() <= 48 && std::ranges::all_of(t, [](char c) {
           return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
                  c == '_';
         });
}

int whole_number(const json& v, int least, int most, const char* problem) {
  const auto n = v.is_number_integer() ? std::optional(v.get<std::int64_t>())
                 : v.is_string()       ? parse_int(v.get<std::string>())
                                       : std::nullopt;
  if (!n || *n < least || *n > most) fail(400, problem);
  return static_cast<int>(*n);
}

}  // namespace

const FileKind* file_kind(std::string_view extension) {
  const auto it = std::ranges::find(kKinds, extension, &FileKind::extension);
  return it == kKinds.end() ? nullptr : &*it;
}

// Layout: "UnityFS\0", a 32-bit format, the player's version and the engine's version.
std::optional<std::string> bundle_unity_version(const std::filesystem::path& file) {
  std::string head(128, '\0');
  std::ifstream in(file, std::ios::binary);
  in.read(head.data(), static_cast<std::streamsize>(head.size()));
  head.resize(static_cast<std::size_t>(in.gcount()));
  if (!head.starts_with(kBundle) || head.size() < 13) return std::nullopt;
  const auto parts = split(std::string_view(head).substr(12), '\0');
  return parts.size() > 1 ? std::optional(std::string(parts[1])) : std::nullopt;
}

std::string ContentLibrary::url(const FileRef& r, std::string_view slot) const {
  return std::format("{}/api/1/file/{}/{}/{}", config_.base_url(), r.file_id, r.version, slot);
}
File& ContentLibrary::file(std::string_view id) const {
  File* f = store_.file_records.find(id);
  if (!f) fail(404, "File not found");
  return *f;
}
FileVersion& ContentLibrary::version(File& f, std::string_view number) const {
  const auto n = parse_int(number);
  if (!n || *n < 1 || *n >= static_cast<std::int64_t>(f.versions.size()) ||
      f.versions[static_cast<std::size_t>(*n)].deleted) {
    fail(404, "File version not found");
  }
  return f.versions[static_cast<std::size_t>(*n)];
}
std::filesystem::path ContentLibrary::path(const File& f, int version, Slot slot) const {
  return store_.files() /
         std::format("{}.{}.{}", f.id, version, slot == Slot::file ? "file" : "signature");
}
void ContentLibrary::remove_from_disk(const File& f, const FileVersion& v) const {
  std::error_code ignored;
  for (const auto& [slot, record] :
       {std::pair(Slot::file, &v.file), {Slot::signature, &v.signature}}) {
    const auto at = path(f, v.version, slot);
    std::filesystem::remove(at, ignored);
    const std::size_t parts = *record ? (*record)->parts.size() : 0;
    for (std::size_t i = 1; i <= parts; ++i) {
      std::filesystem::remove(at.string() + std::format(".part{}", i), ignored);
    }
  }
}
void ContentLibrary::delete_file(const File& f) {
  for (const auto& v : f.versions) {
    if (v.version) remove_from_disk(f, v);
  }
  store_.erase(f);
}
std::int64_t ContentLibrary::used_bytes(const std::string& user) const {
  std::int64_t n = 0;
  for (const File& f : store_.file_records) {
    if (f.owner_id != user) continue;
    for (const auto& v : f.versions) {
      if (!v.deleted) n += (v.file ? v.file->size : 0) + (v.signature ? v.signature->size : 0);
    }
  }
  return n;
}
bool ContentLibrary::in_use(std::string_view id) const {
  const auto by = [&](const Content& c) {
    return (c.image && c.image->file_id == id) ||
           std::ranges::any_of(c.packages, [&](const Package& p) { return p.file.file_id == id; });
  };
  return std::ranges::any_of(
             store_.users, [&](const User& u) { return u.picture && u.picture->file_id == id; }) ||
         std::ranges::any_of(store_.avatars, by) || std::ranges::any_of(store_.worlds, by);
}
bool ContentLibrary::in_use(const FileRef& r) const {
  const auto by = [&](const Content& c) {
    return c.image == r ||
           std::ranges::any_of(c.packages, [&](const Package& p) { return p.file == r; });
  };
  return std::ranges::any_of(store_.avatars, by) || std::ranges::any_of(store_.worlds, by);
}

ContentLibrary::Upload ContentLibrary::uploaded(
    std::string_view link, const User& me, std::string_view what,
    std::initializer_list<std::string_view> extensions) const {
  constexpr std::string_view kMarker = "/api/1/file/";
  const auto missing = [&] {
    fail(400, std::format("The {} has to be uploaded to this server first", what));
  };
  const auto at = link.find(kMarker);
  if (at == std::string_view::npos) missing();
  const auto parts = split(link.substr(at + kMarker.size()), '/');
  if (parts.size() < 2 || !is_id(parts[0], "file_")) missing();
  File& f = file(parts[0]);
  if (f.owner_id != me.id && me.role != Role::admin) {
    fail(403, std::format("That {} belongs to someone else", what));
  }
  if (!std::ranges::contains(extensions, f.extension)) {
    fail(400, std::format("That file is not a usable {}", what));
  }
  FileVersion& v = version(f, parts[1]);
  if (!v.complete()) fail(400, std::format("The {} has not finished uploading", what));
  return {f, v};
}

void ContentLibrary::prune(File& f, int in_use) {
  for (auto& v : f.versions) {
    if (!v.version || v.version >= in_use - 1 || v.deleted) continue;
    remove_from_disk(f, v);
    v.deleted = true;
  }
  store_.save(f);
}

Content& ContentLibrary::find(ContentKind kind, std::string_view id) const {
  Content* c = store_.contents(kind).find(id);
  if (!c) fail(404, std::format("{} not found", title(kind)));
  return *c;
}
bool ContentLibrary::visible(const Content& c, const User* viewer) const {
  return c.is_public || (viewer && (c.author_id == viewer->id || viewer->staff()));
}
Content& ContentLibrary::see(ContentKind kind, std::string_view id, const User& viewer) const {
  Content& c = find(kind, id);
  if (kind == ContentKind::avatar && !visible(c, &viewer)) fail(404, "Avatar not found");
  return c;
}
Content& ContentLibrary::own(ContentKind kind, std::string_view id, const User& me) const {
  Content& c = see(kind, id, me);
  if (c.author_id != me.id && me.role != Role::admin) {
    fail(403, std::format("Only its author can change this {}", noun(kind)));
  }
  return c;
}
Content& ContentLibrary::removable(ContentKind kind, std::string_view id, const User& me) const {
  Content& c = see(kind, id, me);
  if (c.author_id != me.id && !me.staff()) {
    fail(403, std::format("Only its author can delete this {}", noun(kind)));
  }
  return c;
}

std::string ContentLibrary::picture(const Content& c) const {
  return c.image && store_.file_records.contains(c.image->file_id) ? url(*c.image) : "";
}

void ContentLibrary::attach_build(Content& c, const User& me, const Request& r) {
  const bool world = c.kind == ContentKind::world;
  auto [f, v] = uploaded(r.text("assetUrl"), me, world ? "world build" : "avatar build",
                         {world ? ".vrcw" : ".vrca"});
  std::string platform = r.text("platform");
  if (platform.empty()) platform = r.header("x-platform");
  if (platform.empty()) platform = "standalonewindows";
  if (!std::ranges::contains(kPlatforms, platform)) fail(400, "Unknown platform");
  std::string unity =
      bundle_unity_version(path(f, v.version, Slot::file)).value_or(r.text("unityVersion"));
  // A Unity player cannot load bundles made by a newer Unity. Such content would appear broken to
  // everyone.
  if (config_.enforce_unity_version &&
      unity_minor(unity).value_or(0) > unity_minor(config_.unity_version).value_or(0)) {
    fail(400, std::format("This was built with Unity {}. The game here runs Unity {} and can't "
                          "load it; rebuild it in {}",
                          unity.substr(0, 16), config_.unity_version, config_.unity_version));
  }
  std::erase_if(c.packages, [&](const Package& p) { return p.platform == platform; });
  const auto asset_version = parse_int(r.text("assetVersion")).value_or(1);
  c.packages.push_back({platform,
                        {f.id, v.version},
                        unity.empty() ? config_.unity_version : unity,
                        static_cast<int>(std::max<std::int64_t>(1, asset_version)),
                        iso_time()});
  ++c.version;
  prune(f, v.version);
}

void ContentLibrary::attach_image(Content& c, const User& me, const std::string& link) {
  // Clients send the current picture back when it has not changed.
  if (link.empty() || link == picture(c) || link.ends_with("/image/blank.png")) return;
  auto [f, v] = uploaded(link, me, "picture", {".png", ".jpg", ".jpeg"});
  c.image = FileRef{f.id, v.version};
  prune(f, v.version);
}

void ContentLibrary::edit(Content& c, const User& me, const Request& r) {
  if (r.body.contains("name")) {
    c.name = clean_text(r.text("name"), 64);
    if (c.name.empty()) fail(400, "It needs a name");
  }
  if (r.body.contains("description")) c.description = clean_text(r.text("description"), 2000);
  if (const auto it = r.body.find("tags"); it != r.body.end() && it->is_array()) {
    c.tags.clear();
    for (const json& t : *it) {
      if (!t.is_string() || !tag_ok(t.get_ref<const std::string&>())) continue;
      if (c.tags.size() < 16 && !std::ranges::contains(c.tags, t.get<std::string>())) {
        c.tags.push_back(t);
      }
    }
  }
  if (r.body.contains("releaseStatus")) {
    const std::string status = r.text("releaseStatus");
    if (status != "public" && status != "private") fail(400, "releaseStatus is public or private");
    c.is_public = status == "public";
  }
  if (c.kind == ContentKind::world) {
    constexpr const char* kProblem = "Capacity is a whole number from 1 to 80";
    if (r.body.contains("capacity")) c.capacity = whole_number(r.body["capacity"], 1, 80, kProblem);
    if (r.body.contains("recommendedCapacity")) {
      c.recommended_capacity = whole_number(r.body["recommendedCapacity"], 1, 80, kProblem);
    }
    c.recommended_capacity = std::min(c.recommended_capacity, c.capacity);
  }
  attach_image(c, me, r.text("imageUrl"));
  const std::string asset = r.text("assetUrl");
  const bool known =
      std::ranges::any_of(c.packages, [&](const Package& p) { return url(p.file) == asset; });
  if (!asset.empty() && !known) attach_build(c, me, r);
  c.updated = iso_time();
}

Content ContentLibrary::draft(ContentKind kind, const User& me, const Request& r) {
  if (!config_.allow_uploads && !me.staff()) fail(403, "Uploads are switched off on this server");
  Content c;
  c.kind = kind;
  c.id = lower(r.text("id"));
  if (c.id.empty()) c.id = new_id(kind == ContentKind::world ? "wrld" : "avtr");
  const bool valid = kind == ContentKind::world ? is_id(c.id, "wrld_") || is_id(c.id, "wld_")
                                                : is_id(c.id, "avtr_");
  if (!valid) fail(400, std::format("That is not a valid {} id", noun(kind)));
  auto& table = store_.contents(kind);
  if (const Content* taken = table.find(c.id)) {
    fail(taken->author_id == me.id ? 400 : 403,
         std::format("That {} id is already in use", noun(kind)));
  }
  const auto mine =
      std::ranges::count_if(table, [&](const Content& x) { return x.author_id == me.id; });
  if (mine >= config_.max_content_per_user) {
    fail(400, std::format("You can have up to {} {}s", config_.max_content_per_user, noun(kind)));
  }
  if (r.text("name").empty()) fail(400, "It needs a name");
  c.author_id = me.id;
  c.author_name = me.display_name;
  c.created = iso_time();
  edit(c, me, r);
  return c;
}

void ContentLibrary::remove(const Content& c) {
  std::set<std::string> files;
  for (const Package& p : c.packages) files.insert(p.file.file_id);
  if (c.image) files.insert(c.image->file_id);
  const std::string id = c.id;
  store_.erase(c);
  store_.erase_if(store_.favorites, [&](const Favorite& f) { return f.favorite_id == id; });
  for (const auto& f : files) {
    if (const File* file = store_.file_records.find(f); file && !in_use(f)) delete_file(*file);
  }
}

std::vector<const Content*> ContentLibrary::list(ContentKind kind, const User& me,
                                                 const Query& q) const {
  const std::string search = lower(trim(q.get("search")));
  const std::string who = q.get("user") == "me" ? me.id : q.get("userId");
  const std::string status = q.get("releaseStatus");
  std::vector<const Content*> out;
  for (const Content& c : store_.contents(kind)) {
    if (kind == ContentKind::world && c.id == builtin::kTutorial) continue;  // never listed
    const bool mine = c.author_id == me.id;
    if (who.empty() ? !(mine || (c.is_public && !c.packages.empty()))
                    : c.author_id != who || !visible(c, &me)) {
      continue;
    }
    if (!search.empty() && !contains(lower(c.name), search)) continue;
    if (!who.empty() && (status == "public" || status == "private") &&
        c.is_public != (status == "public")) {
      continue;
    }
    out.push_back(&c);
  }
  const std::string sort = q.get("sort");
  const bool ascending = q.get("order") == "ascending";
  const auto by = [&](auto&& key) {
    std::ranges::stable_sort(out, [&](const Content* a, const Content* b) {
      return ascending ? key(*a) < key(*b) : key(*b) < key(*a);
    });
  };
  if (sort == "updated" || sort == "_updated_at") {
    by([](const Content& c) -> const std::string& {
      return c.updated.empty() ? c.created : c.updated;
    });
  } else if (sort == "created" || sort == "_created_at") {
    by([](const Content& c) -> const std::string& { return c.created; });
  } else if (sort == "name") {
    by([](const Content& c) { return lower(c.name); });
  }
  return out;
}

std::size_t ContentLibrary::sweep(std::int64_t max_age_ms) {
  const std::int64_t now = now_ms();
  const auto old = [&](const std::string& t) { return now - parse_iso(t) > max_age_ms; };
  std::vector<std::string> ids;
  for (const File& f : store_.file_records) ids.push_back(f.id);
  std::size_t n = 0;
  for (const auto& id : ids) {
    File& f = *store_.file_records.find(id);
    if (const FileVersion& last = f.versions.back(); !last.complete() && old(last.created)) {
      remove_from_disk(f, last);
      f.versions.pop_back();
      store_.save(f);
      ++n;
    }
    if (old(f.versions.back().created) && !in_use(id)) {
      delete_file(f);
      ++n;
    }
  }
  return n;
}

}  // namespace nebula::api
