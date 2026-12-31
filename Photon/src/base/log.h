// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <format>
#include <string_view>

namespace nebula {

/// Logger for one component. Callers pass fixed text, numbers, codes and sizes only: never names,
/// tokens, passwords, keys, room ids, payloads or anything else a client sent.
class Log {
 public:
  explicit constexpr Log(std::string_view tag) : tag_(tag) {}

  template <class... Args>
  void info(std::format_string<Args...> f, Args&&... args) const {
    write(std::format(f, std::forward<Args>(args)...));
  }

 private:
  void write(std::string_view line) const;
  std::string_view tag_;
};

}  // namespace nebula
