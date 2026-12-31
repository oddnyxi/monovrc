// SPDX-License-Identifier: GPL-3.0-only
#include "photon/versions.h"

#include <algorithm>
#include <format>
#include <regex>
#include <stdexcept>

#include "base/text.h"

namespace nebula::photon {

std::optional<GameVersion> GameVersion::parse(std::string_view text) {
  static const std::regex current(R"((\d{4})\.(\d+)\.(\d+)(p\d+)?-(\d{3,5})(?!\d))");
  static const std::regex old(R"(server_(\d{3,5})(?!\d))");
  const std::string s(text.substr(0, 100));
  std::smatch m;
  if (std::regex_search(s, m, current)) {
    return GameVersion{std::stoi(m[5]),
                       std::format("{}.{}.{}{}", m[1].str(), m[2].str(), m[3].str(), m[4].str())};
  }
  if (std::regex_search(s, m, old)) {
    return GameVersion{std::stoi(m[1]), std::format("build {}", m[1].str())};
  }
  return std::nullopt;
}

std::string GameVersion::label(const std::optional<GameVersion>& v) {
  return v ? std::format("{} ({})", v->name, v->build) : "a version it didn't say";
}

VersionRules::VersionRules(const VersionConfig& config) : shared_(config.shared) {
  for (const auto& group : config.together) together_.push_back(parse_ranges(group, "together"));
  for (const auto& text : config.allow) {
    const Ranges r = parse_ranges(text, "allow");
    allow_.insert(allow_.end(), r.begin(), r.end());
  }
}

VersionRules::Ranges VersionRules::parse_ranges(std::string_view text, std::string_view setting) {
  Ranges out;
  for (const std::string_view part : split(text, ',')) {
    const auto ends = split(part, '-');
    const auto from = parse_int(trim(ends.front()));
    const auto to = parse_int(trim(ends.back()));
    if (ends.size() > 2 || !from || !to) {
      throw std::runtime_error(
          std::format("gameVersions.{}: \"{}\" should look like \"1201-1207\" or \"1201,1204\"",
                      setting, text));
    }
    out.emplace_back(static_cast<int>(*from), static_cast<int>(*to));
  }
  return out;
}

bool VersionRules::within(const Ranges& ranges, int build) {
  return std::ranges::any_of(
      ranges, [build](const auto& r) { return build >= r.first && build <= r.second; });
}

std::string VersionRules::family(const std::optional<GameVersion>& v) const {
  if (shared_ || !v) return {};
  for (std::size_t i = 0; i < together_.size(); ++i) {
    if (within(together_[i], v->build)) return std::format("group {}", i);
  }
  return std::format("build {}", v->build);
}

bool VersionRules::allowed(const std::optional<GameVersion>& v) const {
  return allow_.empty() || !v || within(allow_, v->build);
}

bool VersionRules::known_layout(const std::optional<GameVersion>& v) {
  return !v || (v->build >= 1100 && v->build <= 1212);
}

}  // namespace nebula::photon
