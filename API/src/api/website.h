// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <filesystem>
#include <memory>
#include <string>
#include <unordered_map>

#include "api/http.h"

namespace nebula::api {

/// Serves the built website, and downloads from the data folder.
class Website {
 public:
  Website(std::filesystem::path root, std::filesystem::path downloads)
      : root_(std::move(root)), downloads_(std::move(downloads)) {}

  /// Paths that are not files get index.html, so that client-side routes survive a refresh.
  Response serve(const Request& r);

 private:
  struct Cached {
    std::filesystem::file_time_type changed;
    std::string body, tag;
  };
  Response file(const Request& r, const std::filesystem::path& path);
  Response download(const std::string& name) const;

  std::filesystem::path root_, downloads_;
  std::unordered_map<std::string, Cached> cache_;
};

}  // namespace nebula::api
