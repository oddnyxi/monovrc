// SPDX-License-Identifier: GPL-3.0-only
// Helpers for text, ids and time.
#pragma once

#include <cstdint>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

namespace nebula {

std::string lower(std::string_view s);
std::string upper(std::string_view s);
std::string_view trim(std::string_view s);
bool contains(std::string_view text, std::string_view part);
std::vector<std::string_view> split(std::string_view s, char separator);

/// Cuts to at most `max` characters (not bytes), never inside a multi-byte character.
std::string cut(std::string_view s, std::size_t max);
/// A single printable line: control characters and markup brackets become spaces.
std::string one_line(std::string_view s, std::size_t max);
/// Drops control characters except tab and newline, trims and cuts.
std::string clean_text(std::string_view s, std::size_t max);

/// A whole non-negative number, or nothing.
std::optional<std::int64_t> parse_int(std::string_view s);
bool is_hex(std::string_view s);
/// Whether `s` is `prefix` followed by a UUID, such as "wrld_<uuid>".
bool is_id(std::string_view s, std::string_view prefix);

std::string url_decode(std::string_view s, bool plus_is_space = false);

std::int64_t now_ms();
/// "2026-01-31T12:00:00.000Z". Sorts chronologically as text.
std::string iso_time(std::int64_t ms = now_ms());
std::int64_t parse_iso(std::string_view s);

}  // namespace nebula
