// SPDX-License-Identifier: GPL-3.0-only
#include "api/views.h"

#include <algorithm>
#include <format>
#include <map>
#include <set>

#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr std::string_view kNobody = "usr_00000000-0000-0000-0000-000000000000";
constexpr std::int64_t kMultipartFrom = 48 << 20;

std::int64_t unity_sort_number(std::string_view v) {
  const auto parts = split(v, '.');
  if (parts.size() < 3) return 0;
  std::string_view patch = parts[2];
  patch = patch.substr(0, patch.find_first_not_of("0123456789"));
  return parse_int(parts[0]).value_or(0) * 10'000'000 + parse_int(parts[1]).value_or(0) * 100'000 +
         parse_int(patch).value_or(0) * 1000;
}

const std::string& updated(const Content& c) {
  return c.updated.empty() ? c.created : c.updated;
}

}  // namespace

InstanceName::InstanceName(std::string_view id) {
  const auto parts = split(id, '~');
  name = parts.front();
  for (std::size_t i = 1; i < parts.size(); ++i) {
    std::string_view part = parts[i];
    if (part == "canRequestInvite") can_request_invite = true;
    const auto open = part.find('(');
    if (open == std::string_view::npos || !part.ends_with(')')) continue;
    const std::string_view key = part.substr(0, open);
    const std::string value(part.substr(open + 1, part.size() - open - 2));
    if (key == "region") region = value;
    if (key == "hidden") kind = Kind::friends_of_guests;
    if (key == "friends") kind = Kind::friends;
    if (key == "private") kind = Kind::invite;
    if (key == "hidden" || key == "friends" || key == "private") owner = value;
  }
}
std::string_view InstanceName::type() const {
  switch (kind) {
    case Kind::friends_of_guests:
      return "hidden";
    case Kind::friends:
      return "friends";
    case Kind::invite:
      return "private";
    case Kind::open:
      break;
  }
  return "public";
}

std::vector<const Presence*> Views::people_in(std::string_view world,
                                              std::string_view instance) const {
  std::vector<const Presence*> out;
  for (const auto& [id, p] : presence_) {
    if (p.world_id == world && (instance.empty() || p.instance_id == instance)) out.push_back(&p);
  }
  return out;
}

// Public instances are visible to everyone, "friends" ones to friends of the owner, "friends+" ones
// to friends of anyone inside. An "invite+" one is shown to friends of the people inside, who may
// ask to join. A plain invite-only instance is visible only from the inside.
bool Views::may_see(std::string_view world, std::string_view instance, const User* viewer) const {
  const InstanceName n(instance);
  if (n.kind == InstanceName::Kind::open || !viewer) return true;
  if (n.owner == viewer->id || viewer->role == Role::admin) return true;
  const auto inside = people_in(world, instance);
  if (std::ranges::any_of(inside, [&](const Presence* p) { return p->user_id == viewer->id; })) {
    return true;
  }
  if (n.kind == InstanceName::Kind::invite && !n.can_request_invite) return false;
  if (store_.are_friends(viewer->id, n.owner)) return true;
  return n.kind != InstanceName::Kind::friends &&
         std::ranges::any_of(
             inside, [&](const Presence* p) { return store_.are_friends(viewer->id, p->user_id); });
}

std::string Views::asset_url(const Content* c) const {
  const Package* p = c ? c->main_package() : nullptr;
  return p ? content_.url(p->file) : "";
}
std::string Views::image_url(const Content* c) const {
  const std::string url = c ? content_.picture(*c) : "";
  return url.empty() ? blank_image() : url;
}
std::string Views::thumbnail_url(const Content* c) const {
  if (!c || content_.picture(*c).empty()) return blank_image();
  return std::format("{}/api/1/image/{}/{}/256", config_.base_url(), c->image->file_id,
                     c->image->version);
}
std::string Views::picture(const User& u) const {
  return u.picture && store_.file_records.contains(u.picture->file_id) ? content_.url(*u.picture)
                                                                       : "";
}
std::string Views::author_name(const Content& c) const {
  const User* u = store_.users.find(c.author_id);
  return u ? u->display_name : c.author_name;
}

json Views::packages(const Content& c) const {
  json out = json::array();
  for (const Package& p : c.packages) {
    // The PC build uses the content's own UUID; other platforms get a derived one.
    const std::string id = p.platform == "standalonewindows" ? c.id.substr(c.id.find('_') + 1)
                                                             : md5_uuid(c.id + p.platform);
    out.push_back({{"id", "unp_" + id},
                   {"assetUrl", content_.url(p.file)},
                   {"assetVersion", p.asset_version},
                   {"created_at", p.created},
                   {"platform", p.platform},
                   {"pluginUrl", ""},
                   {"unityVersion", p.unity_version},
                   {"unitySortNumber", unity_sort_number(p.unity_version)}});
  }
  return out;
}

json Views::avatar(const Content& a) const {
  json v{{"id", a.id},
         {"name", a.name},
         {"description", a.description},
         {"authorId", a.author_id.empty() ? kNobody : std::string_view(a.author_id)},
         {"authorName", author_name(a)},
         {"assetUrl", asset_url(&a)},
         {"assetUrlObject", json::object()},
         {"unityPackageUrl", ""},
         {"unityPackageUrlObject", json::object()},
         {"imageUrl", image_url(&a)},
         {"thumbnailImageUrl", thumbnail_url(&a)},
         {"releaseStatus", a.is_public ? "public" : "private"},
         {"version", std::max(1, a.version)},
         {"featured", false},
         {"tags", a.tags},
         {"unityPackages", packages(a)},
         {"created_at", a.created},
         {"updated_at", updated(a)}};
  if (a.packages.empty()) v["pendingUpload"] = true;
  return v;
}

json Views::world(const Content& w, bool full, const User* viewer, bool from_game) const {
  const bool as_author = from_game && viewer && viewer->staff();
  const auto people = people_in(w.id);
  std::vector<std::string> tags = w.tags;
  tags.emplace_back("system_approved");
  const auto favorites = std::ranges::count_if(
      store_.favorites, [&](const Favorite& f) { return f.favorite_id == w.id; });
  json v{{"id", w.id},
         {"name", w.name},
         {"description", w.description},
         {"authorId", as_author             ? std::string_view(viewer->id)
                      : w.author_id.empty() ? kNobody
                                            : std::string_view(w.author_id)},
         {"authorName", as_author ? viewer->display_name : author_name(w)},
         {"capacity", w.capacity},
         {"recommendedCapacity", w.recommended_capacity ? w.recommended_capacity : w.capacity},
         {"imageUrl", image_url(&w)},
         {"thumbnailImageUrl", thumbnail_url(&w)},
         {"releaseStatus", w.is_public ? "public" : "private"},
         {"organization", "vrchat"},
         {"tags", tags},
         {"favorites", favorites},
         {"visits", 0},
         {"heat", 0},
         {"popularity", 0},
         {"occupants", people.size()},
         {"publicationDate", w.published.empty() ? w.created : w.published},
         {"labsPublicationDate", "none"},
         {"created_at", w.created},
         {"updated_at", updated(w)},
         {"unityPackages", packages(w)}};
  if (!full) return v;
  std::map<std::string, int> open;
  for (const Presence* p : people) {
    if (may_see(w.id, p->instance_id, viewer)) ++open[p->instance_id];
  }
  json instances = json::array();
  for (const auto& [id, n] : open) instances.push_back(json::array({id, n}));
  v.update({{"assetUrl", asset_url(&w)},
            {"assetUrlObject", json::object()},
            {"pluginUrlObject", json::object()},
            {"unityPackageUrlObject", json::object()},
            {"instances", std::move(instances)},
            {"publicOccupants", people.size()},
            {"privateOccupants", 0},
            {"featured", false},
            {"version", std::max(1, w.version)},
            {"previewYoutubeId", nullptr},
            {"namespace", ""}});
  return v;
}

json Views::instance(const Content& w, const std::string& id, const User* viewer) const {
  const InstanceName n(id);
  const auto people = people_in(w.id, id);
  const std::string location = w.id + ":" + id;
  json users = json::array();
  if (may_see(w.id, id, viewer)) {
    for (const Presence* p : people) {
      if (const User* u = store_.users.find(p->user_id)) users.push_back(user(*u, viewer));
    }
  }
  json v{{"id", location},
         {"location", location},
         {"instanceId", id},
         {"name", n.name},
         {"worldId", w.id},
         {"type", n.type()},
         {"region", n.region},
         {"photonRegion", n.region},
         {"capacity", w.capacity},
         {"n_users", people.size()},
         {"full", static_cast<int>(people.size()) >= w.capacity},
         {"active", true},
         {"permanent", false},
         {"canRequestInvite", n.kind != InstanceName::Kind::invite || n.can_request_invite},
         {"tags", json::array()},
         {"platforms", {{"android", 0}, {"standalonewindows", people.size()}}},
         {"clientNumber", "unknown"},
         {"shortName", short_name(w.id, id)},
         {"secureName", ""},
         {"ageGate", false},
         {"closedAt", nullptr},
         {"displayName", nullptr},
         {"gameServerVersion", 0},
         {"hardClose", false},
         {"hasCapacityForYou", static_cast<int>(people.size()) < w.capacity},
         {"playerPersistenceEnabled", false},
         {"queueEnabled", false},
         {"queueSize", 0},
         {"recommendedCapacity", w.capacity},
         {"roleRestricted", false},
         {"strict", false},
         {"userCount", people.size()},
         {"nonce", ""},
         {"world", world(w, true, viewer, true)},
         {"users", std::move(users)}};
  if (n.kind != InstanceName::Kind::open) v["ownerId"] = n.owner;
  return v;
}

std::string Views::short_name(std::string_view world, std::string_view instance) {
  return sha256_hex(std::format("{}:{}", world, instance)).substr(0, 8);
}

// Trust rank and staff status in the client's terms: system_trust_* tags set the badge,
// admin_moderator and developerType unlock the moderation menus.
std::vector<std::string> Views::tags(const User& u) const {
  std::vector<std::string> out = u.tags;
  std::erase_if(out, [](const std::string& t) { return t.starts_with("nebula_minutes:"); });
  const auto add = [&](std::initializer_list<const char*> list) {
    for (const char* t : list) {
      if (!std::ranges::contains(out, t)) out.emplace_back(t);
    }
  };
  if (config_.free_vrc_plus) add({"system_supporter", "system_early_adopter"});
  if (u.staff()) {
    add({"system_trust_basic", "system_trust_known", "system_trust_trusted", "system_trust_veteran",
         "admin_moderator"});
  }
  if (u.role == Role::admin) {
    add({"admin_avatar_access", "admin_world_access", "admin_can_grant_licenses",
         "admin_canny_access"});
  }
  return out;
}
std::string_view Views::developer_type(const User& u) {
  return u.role == Role::admin ? "internal" : u.role == Role::moderator ? "moderator" : "none";
}

json Views::user(const User& u, const User* viewer) const {
  const auto it = presence_.find(u.id);
  const Presence* p = it == presence_.end() ? nullptr : &it->second;
  const bool seen = p && !p->world_id.empty() && may_see(p->world_id, p->instance_id, viewer);
  const std::string where = seen ? p->location() : p && p->in_game ? "private" : "offline";
  const Content* avatar = store_.avatars.find(u.avatar);
  const std::string face = picture(u);
  const bool incognito = std::ranges::contains(u.tags, "nebula_incognito") &&
                         !(viewer && viewer->id == u.id);
  std::vector<std::string> badges = tags(u);
  if (incognito) {
    std::erase_if(badges, [&](const std::string& t) {
      return t.starts_with("admin_") || t.starts_with("nebula_") ||
             (t.starts_with("system_trust_") && !std::ranges::contains(u.tags, t));
    });
  }
  return {{"id", u.id},
          {"username", u.username},
          {"displayName", u.display_name},
          {"bio", u.bio},
          {"bioLinks", u.bio_links},
          {"status", p || (viewer && viewer->id == u.id) ? u.status : "offline"},
          {"statusDescription", u.status_description},
          {"state", !p           ? "offline"
                    : p->in_game ? "online"
                                 : "active"},
          {"developerType", incognito ? "none" : developer_type(u)},
          {"userIcon", face},
          {"profilePicOverride", face},
          {"tags", badges},
          {"currentAvatarImageUrl", image_url(avatar)},
          {"currentAvatarThumbnailImageUrl", thumbnail_url(avatar)},
          {"last_platform", "standalonewindows"},
          {"last_login", u.joined},
          {"last_activity", u.joined},
          {"date_joined", u.joined.substr(0, 10)},
          {"allowAvatarCopying", u.allow_avatar_copying},
          {"isFriend", viewer && store_.are_friends(viewer->id, u.id)},
          {"friendKey", ""},
          {"location", where},
          {"worldId", seen ? p->world_id : where},
          {"instanceId", seen && !p->instance_id.empty() ? p->instance_id : where},
          {"fallbackAvatar",
           store_.avatars.contains(u.fallback_avatar) ? u.fallback_avatar : u.avatar}};
}

json Views::current_user(const User& u) const {
  json v = user(u);
  v.erase("location");
  v.erase("worldId");
  v.erase("instanceId");
  json online = json::array(), active = json::array(), offline = json::array();
  for (const auto& id : store_.friends(u.id)) {
    const auto it = presence_.find(id);
    (it == presence_.end() ? offline : it->second.in_game ? online : active).push_back(id);
  }
  v.update({{"currentAvatar", u.avatar},
            {"currentAvatarAssetUrl", asset_url(store_.avatars.find(u.avatar))},
            {"status", u.status},
            {"state", "online"},
            {"pastDisplayNames", json::array()},
            {"hasEmail", true},
            {"emailVerified", true},
            {"hasPendingEmail", false},
            {"obfuscatedEmail", "l***@local.invalid"},
            {"obfuscatedPendingEmail", ""},
            {"hasBirthday", true},
            {"unsubscribe", true},
            {"statusHistory", json::array()},
            {"statusFirstTime", false},
            {"friends", store_.friends(u.id)},
            {"friendGroupNames", json::array()},
            {"onlineFriends", std::move(online)},
            {"activeFriends", std::move(active)},
            {"offlineFriends", std::move(offline)},
            {"homeLocation", u.home_location},
            {"twoFactorAuthEnabled", false},
            {"acceptedTOSVersion", 7},
            {"steamId", ""},
            {"steamDetails", json::object()},
            {"oculusId", ""},
            {"hasLoggedInFromClient", true},
            {"accountDeletionDate", nullptr}});
  // You always see your own rank.
  v["developerType"] = developer_type(u);
  v["tags"] = tags(u);
  return v;
}

json Views::photon_profile(const User& u) const {
  json who = user(u);
  // The fields a real player carries.
  static const std::set<std::string, std::less<>> kKeep{"id",
                                                        "displayName",
                                                        "bio",
                                                        "status",
                                                        "statusDescription",
                                                        "tags",
                                                        "developerType",
                                                        "userIcon",
                                                        "profilePicOverride",
                                                        "currentAvatarImageUrl",
                                                        "currentAvatarThumbnailImageUrl",
                                                        "last_platform",
                                                        "allowAvatarCopying"};
  json kept = json::object();
  for (const auto& [key, value] : who.items()) {
    if (kKeep.contains(key)) kept[key] = value;
  }
  kept["status"] = u.status;
  const auto worn = [&](const Content& a) {
    json v = avatar(a);
    for (const char* key :
         {"assetUrlObject", "unityPackageUrl", "unityPackageUrlObject", "created_at"}) {
      v.erase(key);
    }
    for (json& p : v["unityPackages"]) p.erase("pluginUrl");
    return v;
  };
  json out{{"user", std::move(kept)}};
  const Content* a = store_.avatars.find(u.avatar);
  // Shown while the real avatar loads.
  const Content* fallback = store_.avatars.find(u.fallback_avatar);
  if (!fallback) fallback = store_.avatars.find(store_.default_avatar());
  if (!fallback) fallback = a;
  if (a) out["avatarDict"] = worn(*a);
  if (fallback) out["favatarDict"] = worn(*fallback);
  return out;
}

json Views::file(const File& f) const {
  static const json kNone{{"fileName", ""},   {"url", ""},        {"md5", ""},
                          {"sizeInBytes", 0}, {"status", "none"}, {"category", "simple"},
                          {"uploadId", ""}};
  const auto slot = [&](const FileVersion& v, const std::optional<FileSlot>& s, bool main) {
    if (!s) return kNone;
    return json{
        {"fileName", std::format("{}.{}{}", f.name, v.version, main ? f.extension : ".sig")},
        {"url", content_.url({f.id, v.version}, main ? "file" : "signature")},
        {"md5", s->md5},
        {"sizeInBytes", s->size},
        {"status", s->done ? "complete" : "waiting"},
        {"category", s->size > kMultipartFrom ? "multipart" : "simple"},
        {"uploadId", ""}};
  };
  json versions = json::array();
  for (const FileVersion& v : f.versions) {
    // The SDK reads the list by position, so deleted versions stay in it.
    json x{{"version", v.version},
           {"status", v.deleted || v.complete() ? "complete" : "waiting"},
           {"created_at", v.created}};
    if (v.deleted) {
      x["deleted"] = true;
    } else if (v.version) {
      x["file"] = slot(v, v.file, true);
      x["signature"] = slot(v, v.signature, false);
      x["delta"] = kNone;
    }
    versions.push_back(std::move(x));
  }
  const FileKind* kind = file_kind(f.extension);
  return {{"id", f.id},
          {"name", f.name},
          {"ownerId", f.owner_id},
          {"mimeType", kind ? kind->mime : "application/octet-stream"},
          {"extension", f.extension},
          {"tags", json::array()},
          {"versions", std::move(versions)}};
}

json remote_config(const Config& config, const Store& store) {
  const std::string base = config.base_url();
  const std::string mail = "local@local.invalid";
  const auto row = [](int index, const char* name, const char* ownership) {
    return json{{"index", index},
                {"name", name},
                {"platform", "ThisPlatformSupported"},
                {"sortHeading", "updated"},
                {"sortOrder", "descending"},
                {"sortOwnership", ownership}};
  };
  json v = json::object();
  for (const char* key :
       {"address", "apiKey", "clientApiKey", "buildVersionTag", "devAppVersionStandalone",
        "devSdkVersion", "devServerVersionStandalone", "gearDemoRoomId", "messageOfTheDay",
        "notAllowedToSelectAvatarInPrivateWorldMessage", "plugin", "releaseAppVersionStandalone",
        "releaseSdkVersion", "releaseServerVersionStandalone", "sdkNotAllowedToPublishMessage",
        "serverName", "youtubedl-hash", "youtubedl-version"}) {
    v[key] = "local";
  }
  for (const char* key :
       {"contactEmail", "copyrightEmail", "jobsEmail", "moderationEmail", "supportEmail"}) {
    v[key] = mail;
  }
  for (const char* key :
       {"devDownloadLinkWindows", "devSdkUrl", "downloadLinkWindows", "homepageRedirectTarget",
        "releaseSdkUrl", "sdkDeveloperFaqUrl", "sdkDiscordUrl", "viveWindowsUrl"}) {
    v[key] = base;
  }
  for (const char* key :
       {"disableAvatarGating", "disableCommunityLabs", "disableCommunityLabsPromotion",
        "disableEmail", "disableFeedbackGating", "disableHello", "disableOculusSubs",
        "disableRegistration", "disableSteamNetworking", "disableTwoFactorAuth",
        "disableUpgradeAccount", "VoiceEnableReceiverLimiting"}) {
    v[key] = true;
  }
  for (const char* key : {"disableAvatarCopying", "disableEventStream", "disableFrontendBuilds",
                          "disableUdon", "useReliableUdpForVoice", "VoiceEnableDegradation"}) {
    v[key] = false;
  }
  v.update({
      {"announcements", {{{"name", "local"}, {"text", config.server_name}}}},
      {"appName", "VrChat"},
      {"clientBPSCeiling", 18432},
      {"clientDisconnectTimeout", 30000},
      {"clientReservedPlayerBPS", 7168},
      {"clientSentCountAllowance", 15},
      {"currentTOSVersion", 7},
      {"defaultAvatar", store.default_avatar()},
      {"deploymentGroup", "blue"},
      {"dis-countdown", "2021-01-01T01:01:01.000Z"},
      {"downloadUrls", {{"sdk2", base}, {"sdk3-avatars", base}, {"sdk3-worlds", base}}},
      {"dynamicWorldRows", {row(1, "Local worlds", "any"), row(2, "Mine", "mine")}},
      {"events",
       {{"distanceClose", 2},
        {"distanceFactor", 100},
        {"distanceFar", 80},
        {"groupDistance", 3},
        {"maximumBunchSize", 247},
        {"notVisibleFactor", 100},
        {"playerOrderBucketSize", 5},
        {"playerOrderFactor", 55},
        {"slowUpdateFactorThreshold", 25},
        {"viewSegmentLength", 5}}},
      {"homeWorldId", store.world_or_any(config.home_world)},
      {"hubWorldId", store.world_or_any(builtin::kHub)},
      {"timeOutWorldId", store.world_or_any(config.home_world)},
      {"tutorialWorldId", store.world_or_any(builtin::kTutorial)},
      {"moderationQueryPeriod", 60},
      {"sdkUnityVersion", config.unity_version},
      {"updateRateMsMaximum", 1000},
      {"updateRateMsMinimum", 50},
      {"updateRateMsNormal", 200},
      {"updateRateMsUdonManual", 50},
      {"uploadAnalysisPercent", 0},
      {"urlList", json::array()},
      {"userUpdatePeriod", 60},
      {"userVerificationDelay", 5},
      {"userVerificationRetry", 30},
      {"userVerificationTimeout", 60},
      {"whiteListedAssetUrls", {base + "/", base + "/api/1/file/"}},
      {"worldUpdatePeriod", 60},
  });
  return v;
}

}  // namespace nebula::api
