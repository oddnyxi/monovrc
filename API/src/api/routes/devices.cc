// SPDX-License-Identifier: GPL-3.0-only
// For the client mod: live events by long polling, keys that sign one device in, passes for the
// Photon server, and profile pictures.
#include <algorithm>
#include <fstream>

#include "api/context.h"
#include "base/access_pass.h"
#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr std::size_t kMaxPicture = 1 << 20;
constexpr std::uint32_t kMinSide = 16, kMaxSide = 1024;
constexpr std::size_t kMaxKeys = 10;

struct Picture {
  std::string extension;
  std::uint32_t width, height;
};

/// The dimensions stated in the file header, so that a tiny file cannot unpack into a huge picture.
std::optional<Picture> measure(Bytes b) {
  if (b.size() > 24 && load_be32(b.data()) == 0x89504e47 && as_text(b.subspan(12, 4)) == "IHDR") {
    return Picture{".png", load_be32(b.data() + 16), load_be32(b.data() + 20)};
  }
  if (b.size() < 4 || b[0] != 0xff || b[1] != 0xd8) return std::nullopt;
  for (std::size_t i = 2; i + 9 < b.size();) {
    if (b[i] != 0xff) return std::nullopt;
    const std::uint8_t marker = b[i + 1];
    if (marker == 0xff) {
      ++i;
      continue;
    }
    const bool frame =
        marker >= 0xc0 && marker <= 0xcf && marker != 0xc4 && marker != 0xc8 && marker != 0xcc;
    if (frame) return Picture{".jpg", load_be16(&b[i + 7]), load_be16(&b[i + 5])};
    i += 2 + std::size_t{load_be16(&b[i + 2])};
  }
  return std::nullopt;
}

json view(const DeviceKey& k) {
  return {{"id", k.id}, {"name", k.name}, {"created", k.created}, {"used", k.used}};
}

/// Whether `secret` belongs to this session. A session without one adopts the first valid device
/// key presented, which covers users who signed in with their password.
bool shows_secret(Context& x, const User& me, Session& s, std::string_view secret) {
  if (secret.empty()) return false;
  const std::string hash = sha256_hex(secret);
  const bool device = std::ranges::contains(me.keys, hash, &DeviceKey::hash);
  if (s.proof.empty() && device) {
    s.proof = hash;
    x.store.save(s);
  }
  return same(s.proof, hash) && (device || secret.starts_with("nbs_"));
}

void drop_picture(Context& x, User& me) {
  if (!me.picture) return;
  const std::string id = me.picture->file_id;
  me.picture.reset();
  x.store.save(me);
  if (const File* f = x.store.file_records.find(id); f && !x.content.in_use(id)) {
    x.content.delete_file(*f);
  }
}

}  // namespace

void add_device_routes(Router& router, Context& context) {
  Context& x = context;
  constexpr auto kMember = Access::member;

  router.on_async("GET", "/nebula/events", kMember, [&x](Request& r) -> Task<Response> {
    co_return co_await x.pipeline.poll(r.me->id, parse_int(r.query.get("since")).value_or(0),
                                       r.query.get("boot"));
  });

  router.on("GET", "/nebula/keys", kMember, [](Request& r) {
    json out = json::array();
    for (const DeviceKey& k : r.me->keys) out.push_back(view(k));
    return out;
  });
  router.on("POST", "/nebula/keys", kMember, [&x](Request& r) {
    // One key per sign-in, so that a copied session token cannot create another.
    Session* s = x.session(r.token);
    if (!s || !s->proof.empty()) fail(403, "Sign out and in again to add this device");
    const std::string key = "nbk_" + random_token(32);
    const std::string name = clean_text(r.text("name"), 40);
    auto& keys = r.me->keys;
    keys.push_back({new_id("key"), name.empty() ? "A computer" : name, sha256_hex(key), iso_time(),
                    iso_time()});
    if (keys.size() > kMaxKeys) keys.erase(keys.begin());
    x.store.save(*r.me);
    s->proof = r.me->keys.back().hash;
    x.store.save(*s);
    json out = view(r.me->keys.back());
    out["key"] = key;
    return out;
  });
  router.on("DELETE", "/nebula/keys/:id", kMember, [&x](Request& r) {
    if (!std::erase_if(r.me->keys, [&](const DeviceKey& k) { return k.id == r.param("id"); })) {
      fail(404, "Key not found");
    }
    x.store.save(*r.me);
    return success("This device has to sign in again");
  });

  router.on("POST", "/nebula/pass", kMember, [&x](Request& r) {
    if (x.bot_stopped(*r.me)) fail(403, "The person who runs this bot is no longer staff");
    Session* s = x.session(r.token);
    if (!s || !shows_secret(x, *r.me, *s, r.text("secret"))) {
      fail(403, "Sign out and in again to verify this device");
    }
    const AccessPass pass = AccessPass::issue(r.me->id, !r.me->bot_owner.empty(), now_ms());
    const std::string text = pass.text();
    return json{{"pass", text}, {"key", pass_key(x.pass_secret, text)}, {"expires", pass.expires}};
  });

  router.on_raw("PUT", "/nebula/picture", kMember, [&x](Request& r) -> Task<Response> {
    const Buffer data = co_await r.reader->read_all(kMaxPicture);
    const auto picture = measure(data);
    if (!picture) fail(400, "That is not a PNG or JPEG picture");
    const auto [least, most] = std::minmax(picture->width, picture->height);
    if (least < kMinSide || most > kMaxSide) {
      fail(400, "The picture has to be between 16 and 1024 pixels wide and high");
    }
    User* me = x.user_of(r.token);
    if (!me) fail(401, "Missing Credentials");
    File f{
        new_id("file"), "picture" + picture->extension, picture->extension, me->id, iso_time(), {}};
    Hasher hash(Hasher::Kind::md5);
    hash.update(data);
    FileSlot slot;
    slot.md5 = base64(hash.finish());
    slot.size = static_cast<std::int64_t>(data.size());
    slot.done = true;
    f.versions = {{0, f.created, false, {}, {}}, {1, f.created, false, slot, {}}};
    std::ofstream(x.content.path(f, 1, ContentLibrary::Slot::file), std::ios::binary)
        << as_text(data);
    drop_picture(x, *me);
    me->picture = FileRef{x.store.save(std::move(f)).id, 1};
    x.store.save(*me);
    co_return x.profile_changed(*me);
  });
  router.on("DELETE", "/nebula/picture", kMember, [&x](Request& r) {
    drop_picture(x, *r.me);
    return x.profile_changed(*r.me);
  });
}

}  // namespace nebula::api
