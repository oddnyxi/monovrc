// SPDX-License-Identifier: GPL-3.0-only
// config.json and the defaults for everything it omits. Documented in API/docs/CONFIGURATION.md.
#pragma once

#include <cstdint>
#include <filesystem>
#include <map>
#include <nlohmann/json.hpp>
#include <string>
#include <string_view>
#include <vector>

namespace nebula {

struct GuardConfig {
  std::string mode = "on";  // on, log (report only) or off
  int strikes = 20;         // invalid events within ten seconds before a player is disconnected
  double max_coord = 100000;
  std::size_t max_bytes = 256 * 1024;
  std::map<int, double> rates;  // event code -> events per second
};

struct VersionConfig {
  bool shared = false;                             // true: all game versions share rooms
  std::vector<std::string> together{"1201-1207"};  // groups of builds that share rooms
  std::vector<std::string> allow;                  // the only builds that may join; empty: all
};

struct Config {
  std::string server_name = "Nebulaware";
  std::string host = "127.0.0.1";
  std::string api_host;  // empty: same as host
  std::uint16_t api_port = 8088;
  std::uint16_t photon_port = 5055;
  std::vector<std::uint16_t> photon_ws_ports;
  std::string photon_public_host;
  std::string public_domain;
  std::string public_url;
  std::vector<std::string> extra_allowed_hosts;

  std::filesystem::path data_dir = "data";
  std::filesystem::path web_root;
  bool require_api_auth = true;
  int peer_timeout_ms = 35000;
  int photon_max_peers = 500;
  double photon_gather_ms = 4;
  std::string unity_version = "2019.4.31f1";
  std::string home_world;
  std::string steam_user;

  bool free_vrc_plus = true;
  bool allow_registration = true;
  int registrations_per_hour = 10;
  bool allow_uploads = true;
  int max_avatar_mb = 200;
  int max_world_mb = 500;
  int max_image_mb = 10;
  int storage_per_user_mb = 2000;
  int max_content_per_user = 100;
  bool enforce_unity_version = true;

  VersionConfig game_versions;
  GuardConfig guard;
  /// The enabled plugins, each with its settings: an object, possibly empty.
  std::map<std::string, nlohmann::json> plugins;

  /// Settings in the file that belong to something this version no longer has.
  std::vector<std::string> retired;

  static Config load(const std::filesystem::path& file);
  /// NEBULA_CONFIG, or config.json in the current directory.
  static std::filesystem::path default_path();

  std::string base_url() const;
  std::string photon_address() const;
  /// Loopback, *.vrchat.com/.cloud/.net (which the game still sends), and the public domain.
  bool allows_host(std::string_view host) const;
  bool allows_origin(std::string_view origin) const;
};

/// A random secret kept in the data folder and created on first use.
std::string stored_secret(const std::filesystem::path& data_dir, std::string_view name);

}  // namespace nebula
