// SPDX-License-Identifier: GPL-3.0-only
#include "base/config.h"

#include <algorithm>
#include <cstdlib>
#include <format>
#include <fstream>
#include <functional>
#include <nlohmann/json.hpp>
#include <stdexcept>
#include <unordered_map>

#include "base/crypto.h"
#include "base/text.h"

namespace nebula {
namespace {

using nlohmann::json;
namespace fs = std::filesystem;

template <class T>
auto into(T& target) {
  return [&target](const json& v) {
    if (!v.is_null()) v.get_to(target);
  };
}

GuardConfig read_guard(const json& v) {
  GuardConfig g;
  g.mode = v.value("mode", g.mode);
  g.strikes = v.value("strikes", g.strikes);
  g.max_coord = v.value("maxCoord", g.max_coord);
  g.max_bytes = v.value("maxBytes", g.max_bytes);
  const json rates = v.value("rates", json::object());
  for (const auto& [code, rate] : rates.items()) {
    g.rates[std::stoi(code)] = rate.get<double>();
  }
  if (g.mode != "on" && g.mode != "log" && g.mode != "off") {
    throw std::runtime_error("guard.mode is \"on\", \"log\" or \"off\"");
  }
  return g;
}

VersionConfig read_versions(const json& v) {
  VersionConfig c;
  const std::string rooms = v.value("rooms", "apart");
  if (rooms != "apart" && rooms != "shared") {
    throw std::runtime_error("gameVersions.rooms is \"apart\" or \"shared\"");
  }
  c.shared = rooms == "shared";
  c.together = v.value("together", c.together);
  c.allow = v.value("allow", c.allow);
  return c;
}

std::map<std::string, json> read_plugins(const json& v) {
  std::map<std::string, json> on;
  for (const auto& [name, settings] : v.items()) {
    if (settings.is_object()) {
      on[name] = settings;
    } else if (!settings.is_boolean()) {
      throw std::runtime_error(
          std::format("plugins.{} in config.json is true, false or the plugin's settings", name));
    } else if (settings.get<bool>()) {
      on[name] = json::object();
    }
  }
  return on;
}

const std::vector<std::string>& retired_settings() {
  static const std::vector<std::string> kNames{
      "webPort",   "joinSignal", "vrcEvents",      "injectVrcProfile", "traceShapes",
      "maxSongMB", "maxVideoMB", "mediaPerUserMB", "mediaTotalMB",     "mediaDays"};
  return kNames;
}

bool host_matches(std::string_view host, std::string_view wanted) {
  if (host.size() < wanted.size() || lower(host.substr(0, wanted.size())) != lower(wanted)) {
    return false;
  }
  host.remove_prefix(wanted.size());
  return host.empty() || (host.front() == ':' && parse_int(host.substr(1)).has_value());
}

}  // namespace

fs::path Config::default_path() {
  const char* given = std::getenv("NEBULA_CONFIG");
  return given && *given ? fs::path(given) : fs::path("config.json");
}

Config Config::load(const fs::path& file) {
  Config c;
  std::uint16_t ws_port = 0;
  const std::unordered_map<std::string, std::function<void(const json&)>> settings{
      {"serverName", into(c.server_name)},
      {"host", into(c.host)},
      {"apiHost", into(c.api_host)},
      {"apiPort", into(c.api_port)},
      {"photonPort", into(c.photon_port)},
      {"photonWsPort", into(ws_port)},
      {"photonWsPorts", into(c.photon_ws_ports)},
      {"photonPublicHost", into(c.photon_public_host)},
      {"publicDomain", into(c.public_domain)},
      {"publicUrl", into(c.public_url)},
      {"extraAllowedHosts", into(c.extra_allowed_hosts)},
      {"dataDir", [&](const json& v) { c.data_dir = v.get<std::string>(); }},
      {"webRoot", [&](const json& v) { c.web_root = v.get<std::string>(); }},
      {"requireApiAuth", into(c.require_api_auth)},
      {"peerTimeoutMs", into(c.peer_timeout_ms)},
      {"photonMaxPeers", into(c.photon_max_peers)},
      {"photonGatherMs", into(c.photon_gather_ms)},
      {"unityVersion", into(c.unity_version)},
      {"homeWorld", into(c.home_world)},
      {"steamUser", into(c.steam_user)},
      {"freeVrcPlus", into(c.free_vrc_plus)},
      {"allowRegistration", into(c.allow_registration)},
      {"registrationsPerHourPerIp", into(c.registrations_per_hour)},
      {"allowUploads", into(c.allow_uploads)},
      {"maxAvatarMB", into(c.max_avatar_mb)},
      {"maxWorldMB", into(c.max_world_mb)},
      {"maxImageMB", into(c.max_image_mb)},
      {"storagePerUserMB", into(c.storage_per_user_mb)},
      {"maxContentPerUser", into(c.max_content_per_user)},
      {"enforceUnityVersion", into(c.enforce_unity_version)},
      {"gameVersions", [&](const json& v) { c.game_versions = read_versions(v); }},
      {"guard", [&](const json& v) { c.guard = read_guard(v); }},
      {"plugins",
       [&](const json& v) {
         // Version 2 had a list of plugins that no longer exist.
         if (v.is_array()) {
           c.retired.emplace_back("plugins");
         } else if (v.is_object()) {
           c.plugins = read_plugins(v);
         } else {
           throw std::runtime_error("plugins in config.json has the wrong type");
         }
       }},
  };

  if (std::ifstream in(file); in) {
    const json user = json::parse(in, nullptr, true, true);
    for (const auto& [key, value] : user.items()) {
      if (const auto it = settings.find(key); it != settings.end()) {
        try {
          it->second(value);
        } catch (const json::exception&) {
          throw std::runtime_error(std::format("{} in config.json has the wrong type", key));
        }
      } else if (std::ranges::contains(retired_settings(), key)) {
        c.retired.push_back(key);
      } else {
        throw std::runtime_error(std::format("Unknown setting in config.json: {}", key));
      }
    }
  }

  if (c.photon_ws_ports.empty()) {
    c.photon_ws_ports = {ws_port ? ws_port : c.photon_port, 9090, 9093};
  }
  const fs::path folder = fs::absolute(file).parent_path();
  c.data_dir = (folder / c.data_dir).lexically_normal();
  c.web_root = c.web_root.empty() ? folder / "web" / "dist" : (folder / c.web_root);
  c.web_root = c.web_root.lexically_normal();
  while (c.public_url.ends_with('/')) c.public_url.pop_back();
  return c;
}

std::string Config::base_url() const {
  return public_url.empty() ? std::format("http://127.0.0.1:{}", api_port) : public_url;
}

std::string Config::photon_address() const {
  return std::format("{}:{}", photon_public_host.empty() ? host : photon_public_host, photon_port);
}

bool Config::allows_host(std::string_view h) const {
  if (h.empty()) return false;
  for (const std::string_view own : {"127.0.0.1", "localhost", "[::1]"}) {
    if (host_matches(h, own)) return true;
  }
  const std::string name = lower(
      h.substr(0, h.rfind(':') == std::string_view::npos || !parse_int(h.substr(h.rfind(':') + 1))
                      ? h.size()
                      : h.rfind(':')));
  for (const std::string_view game : {"vrchat.com", "vrchat.cloud", "vrchat.net"}) {
    if (name == game || name.ends_with("." + std::string(game))) return true;
  }
  if (!public_domain.empty()) {
    for (const std::string_view prefix : {"", "www.", "api.", "pun."}) {
      if (host_matches(h, std::string(prefix) + public_domain)) return true;
    }
  }
  return std::ranges::any_of(extra_allowed_hosts,
                             [&](const std::string& x) { return host_matches(h, x); });
}

bool Config::allows_origin(std::string_view origin) const {
  if (const auto at = origin.find("://"); at != std::string_view::npos) {
    const std::string scheme = lower(origin.substr(0, at));
    if (scheme != "http" && scheme != "https" && scheme != "ws" && scheme != "wss") return false;
    origin.remove_prefix(at + 3);
  }
  if (origin.ends_with('/')) origin.remove_suffix(1);
  return allows_host(origin);
}

std::string stored_secret(const fs::path& data_dir, std::string_view name) {
  fs::create_directories(data_dir);
  const fs::path file = data_dir / name;
  if (!fs::exists(file)) {
    std::ofstream(file) << random_hex(32);
    fs::permissions(file, fs::perms::owner_read | fs::perms::owner_write);
  }
  std::string secret;
  std::ifstream(file) >> secret;
  if (secret.size() < 32) throw std::runtime_error(std::format("{} is damaged", file.string()));
  return secret;
}

}  // namespace nebula
