// SPDX-License-Identifier: GPL-3.0-only
#include "base/log.h"

#include <chrono>
#include <cstdio>
#include <mutex>

namespace nebula {

void Log::write(std::string_view line) const {
  static std::mutex mutex;
  const auto now = std::chrono::floor<std::chrono::milliseconds>(std::chrono::system_clock::now());
  const std::string out = std::format("{:%H:%M:%S} [{}] {}\n", now, tag_, line);
  const std::scoped_lock lock(mutex);
  std::fwrite(out.data(), 1, out.size(), stdout);
  std::fflush(stdout);
}

}  // namespace nebula
