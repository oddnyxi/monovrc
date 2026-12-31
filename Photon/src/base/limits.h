// SPDX-License-Identifier: GPL-3.0-only
// Per-address limits shared by the API and the Photon server.
#pragma once

#include <boost/asio/ip/address.hpp>
#include <boost/asio/ip/network_v4.hpp>
#include <boost/asio/ip/network_v6.hpp>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <map>
#include <mutex>
#include <sstream>
#include <string>
#include <string_view>

namespace nebula::limits {

inline constexpr int kConnections = 2, kHighConnections = 50;   // Photon, per address
inline constexpr int kRequests = 600, kHighRequests = 3000;     // API, per address per minute
inline constexpr int kHighRegistrations = 50;                   // per address per hour

/// IPv4 as it is; IPv6 as its /64, because one home owns the whole block. Empty if unreadable.
inline std::string normalize(std::string_view text) {
  namespace ip = boost::asio::ip;
  boost::system::error_code error;
  const auto a = ip::make_address(std::string(text), error);
  if (error) return {};
  if (a.is_v4()) return a.to_v4().to_string();
  const auto v6 = a.to_v6();
  if (v6.is_v4_mapped()) return ip::make_address_v4(ip::v4_mapped, v6).to_string();
  return ip::network_v6(v6, 64).network().to_string();
}

inline bool is_loopback(std::string_view text) {
  boost::system::error_code error;
  const auto a = boost::asio::ip::make_address(std::string(text), error);
  return !error && a.is_loopback();
}

inline bool is_cloudflare(std::string_view text) {
  namespace ip = boost::asio::ip;
  boost::system::error_code error;
  const auto a = ip::make_address(std::string(text), error);
  if (error) return false;
  if (a.is_v4()) {
    for (const char* range :
         {"173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22",
          "141.101.64.0/18", "108.162.192.0/18", "190.93.240.0/20", "188.114.96.0/20",
          "197.234.240.0/22", "198.41.128.0/17", "162.158.0.0/15", "104.16.0.0/13",
          "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22"}) {
      const auto net = ip::make_network_v4(range);
      if (ip::network_v4(a.to_v4(), net.prefix_length()).network() == net.network()) return true;
    }
    return false;
  }
  for (const char* range : {"2400:cb00::/32", "2606:4700::/32", "2803:f800::/32",
                            "2405:b500::/32", "2405:8100::/32", "2a06:98c0::/29",
                            "2c0f:f248::/32"}) {
    const auto net = ip::make_network_v6(range);
    if (ip::network_v6(a.to_v6(), net.prefix_length()).network() == net.network()) return true;
  }
  return false;
}

/// The visitor's address. Proxy headers count only when our own proxy passed them on, and
/// cf-connecting-ip only when the request really came through Cloudflare (or a local tunnel).
/// Empty: this machine itself, which is never limited.
inline std::string client_ip(std::string_view peer, std::string_view forwarded,
                             std::string_view cloudflare) {
  std::string_view hop = peer;
  if (is_loopback(peer)) {
    if (const auto at = forwarded.rfind(','); at != std::string_view::npos) {
      forwarded.remove_prefix(at + 1);
    }
    while (!forwarded.empty() && forwarded.front() == ' ') forwarded.remove_prefix(1);
    hop = forwarded;
  }
  const bool local = hop.empty() || is_loopback(hop);
  if (!cloudflare.empty() && (is_cloudflare(hop) || (local && is_loopback(peer)))) {
    return normalize(cloudflare);
  }
  return local ? std::string() : normalize(hop);
}

/// <data>/high_limits.txt: one "address admin-id" per line. Read each time, so hand edits work
/// without a restart. Delete a line to take the higher limits away.
inline bool is_high(const std::filesystem::path& data, const std::string& address) {
  std::ifstream in(data / "high_limits.txt");
  for (std::string line; std::getline(in, line);) {
    std::istringstream fields(line);
    std::string listed;
    if (fields >> listed && listed == address) return true;
  }
  return false;
}

/// Saves the first address an admin is seen from: one IPv4 and one IPv6, because the website
/// and the game server can see different ones.
inline void remember_admin(const std::filesystem::path& data, const std::string& address,
                           const std::string& admin) {
  static std::mutex lock;  // the API and Photon run on different threads
  const std::lock_guard<std::mutex> held(lock);
  if (address.empty()) return;
  const bool v6 = address.find(':') != std::string::npos;
  {
    std::ifstream in(data / "high_limits.txt");
    for (std::string line; std::getline(in, line);) {
      std::istringstream fields(line);
      std::string listed, who;
      if (fields >> listed >> who && who == admin &&
          (listed.find(':') != std::string::npos) == v6) {
        return;
      }
    }
  }
  std::ofstream(data / "high_limits.txt", std::ios::app) << address << ' ' << admin << '\n';
}

/// Open Photon connections per address. Photon thread only.
inline std::map<std::string, int>& open_connections() {
  static std::map<std::string, int> open;
  return open;
}

/// Counts a new connection. False if the address already has all it may have.
inline bool take(const std::filesystem::path& data, const std::string& address) {
  if (address.empty()) return true;
  int& n = open_connections()[address];
  if (n >= (is_high(data, address) ? kHighConnections : kConnections)) return false;
  ++n;
  return true;
}

inline void release(const std::string& address) {
  const auto it = open_connections().find(address);
  if (it != open_connections().end() && --it->second <= 0) open_connections().erase(it);
}

/// Counts an API request. False once the address is over its limit for this minute. API thread only.
inline bool request(const std::filesystem::path& data, const std::string& address,
                    std::int64_t now) {
  static std::map<std::string, int> seen;
  static std::int64_t minute = 0;
  if (address.empty()) return true;
  if (now / 60000 != minute) {
    minute = now / 60000;
    seen.clear();
  }
  const int n = ++seen[address];
  return n <= kRequests || (n <= kHighRequests && is_high(data, address));
}

}  // namespace nebula::limits
