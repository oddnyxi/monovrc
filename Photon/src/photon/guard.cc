// SPDX-License-Identifier: GPL-3.0-only
#include "photon/guard.h"

#include <algorithm>
#include <cmath>
#include <format>
#include <string>

#include "base/log.h"
#include "photon/codes.h"

namespace nebula::photon {
namespace {

constexpr Log kLog{"photon"};

constexpr std::int32_t kViewsPerActor = 100000;  // view id = actor * 100000 + part; part 1: body
constexpr std::uint8_t kReserved = 224;          // first code reserved by Photon
constexpr double kDefaultRate = 200, kTotalRate = 2000;
constexpr double kReportEvery = 10000, kStrikeWindow = 10000;

// Movement: view id, server time, a short header, then twice: a flag byte, the position as three
// floats and the rotation in 40 bits. The rotation is always a unit quaternion, which locates the
// position even if the position itself is invalid.
constexpr std::size_t kPositionAt = 21, kCopyAfter = 18, kRotationAfter = 12, kNeeded = 41;

bool unit_rotation(const std::uint8_t* p) {
  std::uint64_t packed = 0;
  for (int i = 4; i >= 0; --i) packed = packed << 8 | p[i];
  double sum = 0;
  for (int k = 0; k < 4; ++k) {
    const double f = static_cast<double>(packed >> (10 * k) & 1023) / 511.5 - 1;
    sum += f * f;
  }
  return std::abs(sum - 1) < 0.02;
}

bool is_stream(std::uint8_t code) {
  return code == 7 || code == 9 || code == 12 || code == 13 || code == 16 || code == 17;
}

}  // namespace

bool Guard::movement_ok(Bytes b, double max_coord) {
  const auto fits = [&](std::size_t at) {
    return at + kNeeded <= b.size() && unit_rotation(b.data() + at + kRotationAfter) &&
           unit_rotation(b.data() + at + kCopyAfter + kRotationAfter);
  };
  const auto point = [&](std::size_t at) {
    for (std::size_t k = 0; k < 12; k += 4) {
      const float f = load_le<float>(b.data() + at + k);
      if (!std::isfinite(f) || std::abs(f) > max_coord) return false;
    }
    return true;
  };
  if (fits(kPositionAt)) return point(kPositionAt) && point(kPositionAt + kCopyAfter);
  for (std::size_t at = 12; at < 40; ++at) {
    if (fits(at)) return point(at) && point(at + kCopyAfter);
  }
  return true;  // no position found
}

Guard::Guard(GuardConfig config) : config_(std::move(config)) {
  rates_.fill(kDefaultRate);
  for (const auto& [code, rate] : kRateLimits) rates_[code] = rate;
  for (const auto& [code, rate] : config_.rates) {
    if (code >= 0 && code < 256) rates_[static_cast<std::size_t>(code)] = rate;
  }
}

// Twice the announced rate, with room for a burst: a lag spike delivers seconds of events at once.
bool Guard::allow(State::Bucket& b, double rate, double now) {
  const double most = std::max(20.0, rate * 6);
  if (b.left < 0) b = {most, now};
  b.left = std::min(most, b.left + (now - b.at) / 1000 * std::max(2.0, rate * 2));
  b.at = now;
  if (b.left < 1) return false;
  --b.left;
  return true;
}

std::optional<Guard::Finding> Guard::inspect(std::int32_t actor, std::uint8_t code,
                                             const Value* data, bool known_layout) const {
  if (code >= kReserved) return Finding{"server event", true};
  if (!data) return std::nullopt;
  // Event 4 is the catch-up for newcomers, which is legitimately large.
  if (data->raw().size() > config_.max_bytes * (code == 4 ? 4 : 1)) return Finding{"too big", true};
  if (!data->numbers_ok()) return Finding{"broken number", true};
  if (!known_layout) return std::nullopt;

  if (const auto b = data->bytes(); b && b->size() >= 8) {
    const auto id = load_le<std::int32_t>(b->data());
    if (code == ev::kVoice && b->size() > 12 && id != actor) return Finding{"posing", true};
    if (is_stream(code) && id > kViewsPerActor && id % kViewsPerActor == 1) {
      if (id / kViewsPerActor != actor) return Finding{"posing", true};
      if (code == ev::kMovement && !movement_ok(*b, config_.max_coord)) {
        return Finding{"broken number", true};
      }
    }
  }
  if (code == ev::kSpawn && data->kind() == Kind::hash) {
    for (const auto& [key, value] : data->entries()) {
      if (key.kind() != Kind::byte || (key.integer() != 7 && key.integer() != 4)) continue;
      std::vector<std::int32_t> ids = value.ints();
      if (const auto one = value.integer()) ids.push_back(*one);
      for (const auto id : ids) {
        if (id > kViewsPerActor && id / kViewsPerActor != actor) return Finding{"posing", true};
      }
    }
  }
  return std::nullopt;
}

// Counts dropped events, logs them at most every ten seconds, and decides when to disconnect.
Guard::Verdict Guard::refuse(State& s, std::int32_t actor, Finding f, double now) const {
  ++s.dropped[f.what];
  if (!s.reported || now - s.reported > kReportEvery) {
    s.reported = now;
    std::string list;
    for (const auto& [what, n] : s.dropped) {
      list += std::format("{}{} {}", list.empty() ? "" : ", ", n, what);
    }
    kLog.info("guard: actor {}: {} {}", actor, config_.mode == "log" ? "would drop" : "dropped",
              list);
    s.dropped.clear();
  }
  if (config_.mode == "log") return Verdict::pass;
  if (f.strike) {
    while (!s.strikes.empty() && now - s.strikes.front() >= kStrikeWindow) s.strikes.pop_front();
    s.strikes.push_back(now);
    if (static_cast<int>(s.strikes.size()) > config_.strikes) {
      s.expelled = true;
      kLog.info("guard: actor {} disconnected: {}", actor, f.what);
      return Verdict::expel;
    }
  }
  return Verdict::drop;
}

Guard::Verdict Guard::check_event(State& s, std::int32_t actor, std::uint8_t code,
                                  const Value* data, bool known_layout, double now) const {
  if (config_.mode == "off") return Verdict::pass;
  if (s.expelled) return Verdict::drop;
  if (!allow(s.buckets[256], kTotalRate, now) || !allow(s.buckets[code], rates_[code], now)) {
    return refuse(s, actor, {"flooding", false}, now);
  }
  const auto finding = inspect(actor, code, data, known_layout);
  return finding ? refuse(s, actor, *finding, now) : Verdict::pass;
}

Guard::Verdict Guard::check_properties(State& s, std::int32_t actor, const Value& properties,
                                       double now) const {
  if (config_.mode == "off" || properties.numbers_ok()) return Verdict::pass;
  return refuse(s, actor, {"broken number", true}, now);
}

}  // namespace nebula::photon
