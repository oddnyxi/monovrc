// SPDX-License-Identifier: GPL-3.0-only
// The file service, as used by the SDK and uploaders:
//
//   POST /file                      create a file record
//   POST /file/:id                  announce a version: md5 and size of the file (and signature)
//   PUT  /file/:id/:v/file/start    get a link to send the bytes to (?partNumber= for big files)
//   PUT  <link>                     the bytes themselves
//   PUT  /file/:id/:v/file/finish   the server checks size, md5 and file type
//
// The link holds a single-use ticket, because uploaders send no cookie to storage.
#include <algorithm>
#include <format>
#include <fstream>
#include <set>

#include "api/context.h"
#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

namespace fs = std::filesystem;
using Slot = ContentLibrary::Slot;

constexpr std::int64_t kTicketMs = 2 * 3600'000;
constexpr std::int64_t kMaxSignature = 32 << 20;
constexpr std::size_t kMaxParts = 1000;
constexpr std::int64_t kMb = 1 << 20;
constexpr std::size_t kChunk = 256 << 10;

struct Ticket {
  std::string file_id;
  int version;
  Slot slot;
  std::size_t part;  // 0: the whole file at once
  std::int64_t until;
};

struct Uploads {
  StringMap<Ticket> tickets;
  std::set<std::string> finishing;
};

bool md5_ok(const std::string& s) {
  return s.size() == 24 && base64_decode(s).size() == 16 && s.ends_with("==");
}

std::string part_path(const fs::path& whole, std::size_t part) {
  return std::format("{}.part{}", whole.string(), part);
}

/// A temporary file, removed on destruction unless keep_as() was called.
class Temporary {
 public:
  explicit Temporary(fs::path path) : path_(std::move(path)) {}
  ~Temporary() {
    std::error_code ignored;
    if (!kept_) fs::remove(path_, ignored);
  }
  const fs::path& path() const { return path_; }
  void keep_as(const fs::path& to) {
    fs::rename(path_, to);
    kept_ = true;
  }

 private:
  fs::path path_;
  bool kept_ = false;
};

File& my_file(Context& x, const Request& r) {
  File& f = x.content.file(r.param("id"));
  if (f.owner_id != r.me->id && r.me->role != Role::admin) {
    fail(403, "That file belongs to someone else");
  }
  return f;
}
Slot slot_kind(const Request& r) {
  const std::string& kind = r.param("kind");
  if (kind == "file") return Slot::file;
  if (kind == "signature") return Slot::signature;
  fail(404, "File version not found");
}
FileSlot* find_slot(Context& x, std::string_view file, int version, Slot kind) {
  File* f = x.store.file_records.find(file);
  if (!f || version < 1 || version >= std::ssize(f->versions)) return nullptr;
  FileVersion& v = f->versions[static_cast<std::size_t>(version)];
  auto& slot = kind == Slot::file ? v.file : v.signature;
  return v.deleted || !slot ? nullptr : &*slot;
}

void create_file_routes(Router& router, Context& x) {
  constexpr auto kMember = Access::member;

  router.on("GET", "/files", kMember, [&x](Request& r) {
    std::vector<const File*> mine;
    for (const File& f : x.store.file_records) {
      if (f.owner_id == r.me->id) mine.push_back(&f);
    }
    return Context::page(mine, r.query, [&](const File* f) { return x.views.file(*f); });
  });
  router.on("GET", "/files/usage", kMember, [&x](Request& r) {
    const Config& c = x.config;
    return json{{"usedBytes", x.content.used_bytes(r.me->id)},
                {"maxBytes", c.storage_per_user_mb * kMb},
                {"maxAvatarBytes", c.max_avatar_mb * kMb},
                {"maxWorldBytes", c.max_world_mb * kMb},
                {"maxImageBytes", c.max_image_mb * kMb},
                {"allowed", c.allow_uploads || r.me->staff()},
                {"unityVersion", c.unity_version}};
  });

  router.on("POST", "/file", kMember, [&x](Request& r) {
    if (!x.config.allow_uploads && !r.me->staff()) {
      fail(403, "Uploads are switched off on this server");
    }
    const std::string extension = lower(r.text("extension"));
    if (!file_kind(extension)) {
      fail(400, "Only .vrca, .vrcw, .unitypackage, .png and .jpg files can be uploaded");
    }
    const auto mine = std::ranges::count_if(x.store.file_records,
                                            [&](const File& f) { return f.owner_id == r.me->id; });
    if (mine >= x.config.max_content_per_user * 6) {
      fail(400, "You have too many files here. Delete something first");
    }
    const std::string name = clean_text(r.text("name"), 200), now = iso_time();
    return x.views.file(x.store.save(File{new_id("file"),
                                          name.empty() ? "file" : name,
                                          extension,
                                          r.me->id,
                                          now,
                                          {{0, now, false, {}, {}}}}));
  });
  router.on("GET", "/file/:id", Access::open,
            [&x](Request& r) { return x.views.file(x.content.file(r.param("id"))); });
  router.on("DELETE", "/file/:id", kMember, [&x](Request& r) {
    const File& f = my_file(x, r);
    if (x.content.in_use(f.id)) fail(400, "An avatar or world still uses this file");
    x.content.delete_file(f);
    return success("File deleted");
  });

  router.on("POST", "/file/:id", kMember, [&x](Request& r) {
    File& f = my_file(x, r);
    if (!r.text("deltaMd5").empty()) {
      fail(400, "Delta uploads are not supported; send the whole file");
    }
    if (!f.versions.back().complete()) fail(400, "Finish or delete the previous version first");
    const std::int64_t limit = x.config.*file_kind(f.extension)->limit_mb;
    const auto announced = [&](const char* md5, const char* size, const char* problem) {
      FileSlot s;
      s.md5 = r.text(md5);
      s.size = parse_int(r.text(size)).value_or(0);
      if (!md5_ok(s.md5) || s.size < 1) fail(400, problem);
      return s;
    };
    FileVersion v{static_cast<int>(f.versions.size()), iso_time(), false, {}, {}};
    v.file = announced("fileMd5", "fileSizeInBytes", "fileMd5 and fileSizeInBytes are needed");
    if (v.file->size > limit * kMb) {
      fail(413, std::format("That is too big: the limit here is {} MB", limit));
    }
    if (!r.text("signatureMd5").empty()) {
      v.signature = announced("signatureMd5", "signatureSizeInBytes", "Bad signature details");
      if (v.signature->size > kMaxSignature) fail(400, "Bad signature details");
    }
    const std::int64_t size = v.file->size + (v.signature ? v.signature->size : 0);
    const int quota = x.config.storage_per_user_mb;
    if (x.content.used_bytes(r.me->id) + size > quota * kMb) {
      fail(413, std::format("Your {} MB of storage is full. Delete something first", quota));
    }
    std::error_code unknown;
    const auto disk = fs::space(x.store.files(), unknown);
    if (!unknown && disk.available < static_cast<std::uintmax_t>(size + 512 * kMb)) {
      fail(507, "The server is out of disk space");
    }
    f.versions.push_back(std::move(v));
    x.store.save(f);
    return x.views.file(f);
  });
  router.on("DELETE", "/file/:id/:version", kMember, [&x](Request& r) {
    File& f = my_file(x, r);
    const FileVersion& v = x.content.version(f, r.param("version"));
    if (&v != &f.versions.back()) fail(400, "Only the newest version can be deleted");
    if (x.content.in_use(FileRef{f.id, v.version})) {
      fail(400, "An avatar or world still uses this version");
    }
    x.content.remove_from_disk(f, v);
    f.versions.pop_back();
    x.store.save(f);
    return x.views.file(f);
  });
}

Task<Response> receive(Context& x, Uploads& uploads, Request& r) {
  const auto it = uploads.tickets.find(r.param("ticket"));
  if (it == uploads.tickets.end() || it->second.until < now_ms()) {
    fail(403, "This upload link has expired");
  }
  const Ticket t = it->second;
  const FileSlot* slot = find_slot(x, t.file_id, t.version, t.slot);
  if (!slot) fail(403, "This upload link has expired");
  std::int64_t room = slot->size;
  for (std::size_t i = 0; t.part && i + 1 < t.part; ++i) room -= slot->parts[i].size;
  if (parse_int(r.header("content-length")).value_or(0) > room) {
    fail(413, "That is more than was announced");
  }
  uploads.tickets.erase(it);  // single use

  const fs::path whole = x.content.path(*x.store.file_records.find(t.file_id), t.version, t.slot);
  const fs::path to = t.part ? fs::path(part_path(whole, t.part)) : whole;
  Temporary temporary(to.string() + "." + random_hex(4) + ".tmp");
  Hasher hash(Hasher::Kind::md5);
  std::int64_t size = 0;
  {
    std::ofstream out(temporary.path(), std::ios::binary);
    Buffer chunk(kChunk);
    while (const std::size_t n = co_await r.reader->read(chunk)) {
      size += static_cast<std::int64_t>(n);
      if (size > room) fail(413, "That is more than was announced");
      hash.update({chunk.data(), n});
      out.write(reinterpret_cast<const char*>(chunk.data()), static_cast<std::streamsize>(n));
    }
    out.close();
    if (!out) fail(507, "The server could not write the file");
  }
  // The record may have changed or gone while the body was read.
  FileSlot* now = find_slot(x, t.file_id, t.version, t.slot);
  if (!now || now->done || (t.part && t.part > now->parts.size() + 1)) {
    fail(409, "This upload was replaced");
  }
  const Buffer digest = hash.finish();
  const auto given = r.header("content-md5");
  if (!size || (!given.empty() && given != base64(digest))) {
    fail(400, "The file was damaged on the way. Send it again");
  }
  temporary.keep_as(to);
  const std::string etag = hex(digest);
  if (t.part) {
    if (now->parts.size() < t.part) now->parts.resize(t.part);
    now->parts[t.part - 1] = {etag, size};
  } else {
    now->sent_md5 = base64(digest);
    now->sent_size = size;
  }
  x.store.save(*x.store.file_records.find(t.file_id));
  Response out;
  out.header("etag", "\"" + etag + "\"");
  co_return out;
}

struct Whole {
  std::string md5;
  std::int64_t size = 0;
};
/// Joins the parts into one file and hashes it in the same pass.
Whole join(const fs::path& to, std::size_t parts) {
  Hasher hash(Hasher::Kind::md5);
  Whole w;
  std::ofstream out(to, std::ios::binary);
  Buffer chunk(1 << 20);
  for (std::size_t i = 1; i <= parts; ++i) {
    std::ifstream in(part_path(to, i), std::ios::binary);
    while (
        in.read(reinterpret_cast<char*>(chunk.data()), static_cast<std::streamsize>(chunk.size())),
        in.gcount() > 0) {
      const auto n = static_cast<std::size_t>(in.gcount());
      hash.update({chunk.data(), n});
      out.write(reinterpret_cast<const char*>(chunk.data()), in.gcount());
      w.size += in.gcount();
    }
  }
  w.md5 = base64(hash.finish());
  return w;
}

Task<Response> finish(Context& x, Uploads& uploads, Request& r) {
  File& f = my_file(x, r);
  const int version = x.content.version(f, r.param("version")).version;
  const Slot kind = slot_kind(r);
  FileSlot* slot = find_slot(x, f.id, version, kind);
  if (!slot) fail(404, "Nothing to upload there");
  if (slot->done) co_return x.views.file(f);
  const std::string id = f.id;
  const std::string key = std::format("{}.{}.{}", id, version, r.param("kind"));
  if (!uploads.finishing.insert(key).second) fail(409, "Already finishing this upload");
  struct Release {
    std::set<std::string>& set;
    const std::string& key;
    ~Release() { set.erase(key); }
  } release{uploads.finishing, key};

  const fs::path path = x.content.path(f, version, kind);
  const std::size_t parts = slot->parts.size();
  const auto clear_parts = [&] {
    std::error_code ignored;
    for (std::size_t i = 1; i <= parts; ++i) fs::remove(part_path(path, i), ignored);
  };
  const auto refuse = [&](const std::string& why) {
    std::error_code ignored;
    fs::remove(path, ignored);
    clear_parts();
    if (FileSlot* s = find_slot(x, id, version, kind)) {
      s->parts.clear();
      s->sent_md5.reset();
      x.store.save(*x.store.file_records.find(id));
    }
    fail(400, why);
  };

  Whole got{slot->sent_md5.value_or(""), slot->sent_size};
  if (parts) {
    if (const auto it = r.body.find("etags"); it != r.body.end() && it->is_array()) {
      bool fits = it->size() == parts;
      for (std::size_t i = 0; fits && i < parts; ++i) {
        std::string tag = (*it)[i].is_string() ? (*it)[i].get<std::string>() : "";
        std::erase_if(tag, [](char c) { return c == '"' || c == '\''; });
        fits = tag == slot->parts[i].etag;
      }
      if (!fits) refuse("The parts do not match what was sent. Start again");
    }
    got = co_await x.in_background([path, parts] { return join(path, parts); });
    slot = find_slot(x, id, version, kind);
    if (!slot) fail(409, "This upload was replaced");
  }
  if (got.md5.empty()) fail(400, "Nothing has been uploaded yet");
  if (got.size != slot->size || got.md5 != slot->md5) {
    refuse("The file arrived incomplete or damaged. Upload it again");
  }
  File& now = *x.store.file_records.find(id);
  if (kind == Slot::file) {
    const std::string_view magic = file_kind(now.extension)->magic;
    std::string head(magic.size(), '\0');
    std::ifstream(path, std::ios::binary)
        .read(head.data(), static_cast<std::streamsize>(head.size()));
    if (head != magic) refuse(std::format("That is not really a {} file", now.extension));
  }
  clear_parts();
  slot->parts.clear();
  slot->sent_md5.reset();
  slot->done = true;
  x.store.save(now);
  co_return x.views.file(now);
}

void create_upload_routes(Router& router, Context& x) {
  constexpr auto kMember = Access::member;
  const auto uploads = std::make_shared<Uploads>();

  router.on("PUT", "/file/:id/:version/:kind/start", kMember, [&x, uploads](Request& r) {
    File& f = my_file(x, r);
    const int version = x.content.version(f, r.param("version")).version;
    const Slot kind = slot_kind(r);
    const FileSlot* slot = find_slot(x, f.id, version, kind);
    if (!slot) fail(404, "Nothing to upload there");
    if (slot->done) fail(400, "This has already been uploaded");
    std::size_t part = 0;
    if (r.query.has("partNumber")) {
      const std::size_t next = slot->parts.size() + 1;
      part = static_cast<std::size_t>(parse_int(r.query.get("partNumber")).value_or(0));
      if (part < 1 || part > next || part > kMaxParts) {
        fail(400, std::format("The next part is number {}", next));
      }
    }
    const std::int64_t now = now_ms();
    std::erase_if(uploads->tickets, [&](const auto& entry) {
      const Ticket& t = entry.second;
      return t.until < now ||
             (t.file_id == f.id && t.version == version && t.slot == kind && t.part == part);
    });
    const std::string key = random_hex(32);
    uploads->tickets[key] = {f.id, version, kind, part, now + kTicketMs};
    return json{{"url", std::format("{}/api/1/upload/{}", x.config.base_url(), key)}};
  });
  router.on_raw("PUT", "/upload/:ticket", Access::open,
                [&x, uploads](Request& r) { return receive(x, *uploads, r); });
  // nextPartNumber is the number of parts received, which is how the SDK interprets it.
  router.on("GET", "/file/:id/:version/:kind/status", kMember, [&x](Request& r) {
    File& f = my_file(x, r);
    const FileSlot* slot =
        find_slot(x, f.id, x.content.version(f, r.param("version")).version, slot_kind(r));
    if (!slot) fail(404, "Nothing to upload there");
    json etags = json::array();
    for (const auto& p : slot->parts) etags.push_back(p.etag);
    return json{
        {"uploadId", ""},        {"fileName", f.name},     {"nextPartNumber", slot->parts.size()},
        {"maxParts", kMaxParts}, {"parts", json::array()}, {"etags", std::move(etags)}};
  });
  router.on_async("PUT", "/file/:id/:version/:kind/finish", kMember,
                  [&x, uploads](Request& r) { return finish(x, *uploads, r); });
}

Response serve(Context& x, const Request& r, Slot kind) {
  File& f = x.content.file(r.param("id"));
  const FileVersion& v = x.content.version(f, r.param("version"));
  const auto& slot = kind == Slot::file ? v.file : v.signature;
  const fs::path path = x.content.path(f, v.version, kind);
  std::error_code missing;
  const std::uint64_t size = slot && slot->done ? fs::file_size(path, missing) : 0;
  if (!slot || !slot->done || missing) fail(404, "File version not found");

  const std::string_view mime = file_kind(f.extension)->mime;
  const std::string tag = "\"" + slot->md5 + "\"";
  Response out;
  out.header("etag", tag);
  if (r.header("if-none-match") == tag) {
    out.status = 304;
    return out;
  }
  out.header("content-type",
             kind == Slot::signature ? "application/x-rsync-signature" : std::string(mime));
  // A version never changes, so it can be cached permanently.
  out.header("cache-control", "public, max-age=31536000, immutable")
      .header("accept-ranges", "bytes");
  if (kind == Slot::signature || !mime.starts_with("image/")) {
    out.header("content-disposition", "attachment");
  }
  std::uint64_t from = 0, to = size - 1;
  if (const std::string_view range = r.header("range"); range.starts_with("bytes=")) {
    const auto ends = split(range.substr(6), '-');
    const auto a = parse_int(ends.front());
    if (ends.size() == 2 && a && (ends[1].empty() || parse_int(ends[1]))) {
      from = static_cast<std::uint64_t>(*a);
      if (const auto b = parse_int(ends[1])) to = std::min(to, static_cast<std::uint64_t>(*b));
      if (from > to) {
        Response no;
        no.status = 416;
        no.header("content-range", std::format("bytes */{}", size));
        return no;
      }
      out.status = 206;
      out.header("content-range", std::format("bytes {}-{}/{}", from, to, size));
    }
  }
  out.file = Response::FilePart{path, from, to - from + 1};
  return out;
}

}  // namespace

void add_file_routes(Router& router, Context& context) {
  Context& x = context;
  create_file_routes(router, x);
  create_upload_routes(router, x);

  router.on("GET|HEAD", "/file/:id/:version", Access::open,
            [&x](Request& r) { return serve(x, r, Slot::file); });
  router.on("GET|HEAD", "/file/:id/:version/:kind", Access::open,
            [&x](Request& r) { return serve(x, r, slot_kind(r)); });
  // The game requests a picture in a certain width; it gets the original.
  router.on("GET|HEAD", "/image/:id/:version/:width", Access::open, [&x](Request& r) {
    const File& f = x.content.file(r.param("id"));
    if (!file_kind(f.extension)->mime.starts_with("image/")) fail(404, "Not a picture");
    return serve(x, r, Slot::file);
  });

  // Upload agreements, in which the user confirms having the rights to the content.
  const auto agreement = [](const User& me, const std::string& code, const std::string& id,
                            const std::string& version) {
    const std::string key =
        std::format("{}:{}:{}", cut(code, 64), cut(id, 64), parse_int(version).value_or(1));
    return std::pair(key, json{{"agreementCode", code},
                               {"contentId", id},
                               {"version", parse_int(version).value_or(1)},
                               {"userId", me.id},
                               {"agreed", me.agreements.contains(key)}});
  };
  router.on("GET", "/agreement", Access::member, [agreement](Request& r) {
    return agreement(*r.me, r.query.get("agreementCode"), r.query.get("contentId"),
                     r.query.get("version"))
        .second;
  });
  router.on("POST", "/agreement", Access::member, [&x, agreement](Request& r) {
    if (r.text("agreementCode").empty() || r.text("contentId").empty()) {
      fail(400, "agreementCode and contentId are needed");
    }
    if (r.me->agreements.size() > 2000) fail(400, "Too many agreements");
    auto [key, view] =
        agreement(*r.me, r.text("agreementCode"), r.text("contentId"), r.text("version"));
    r.me->agreements[key] = iso_time();
    x.store.save(*r.me);
    view["agreed"] = true;
    return view;
  });
}

}  // namespace nebula::api
