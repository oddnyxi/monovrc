// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <filesystem>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

#include "api/http.h"
#include "base/config.h"
#include "store/store.h"

namespace nebula::api {

/// An uploadable file type. The MIME type is decided here, never by the uploader: files are served
/// from the website's own origin, so an uploaded page must stay inert.
struct FileKind {
  std::string_view extension, mime;
  int Config::* limit_mb;
  std::string_view magic;
};
const FileKind* file_kind(std::string_view extension);

/// The Unity version an asset bundle was built with, or nothing if it is not one.
std::optional<std::string> bundle_unity_version(const std::filesystem::path& file);

/// Avatars, worlds and their uploaded files: who may see or change what, which build belongs to
/// which platform, and what is kept on disk.
class ContentLibrary {
 public:
  enum class Slot { file, signature };

  ContentLibrary(Store& store, const Config& config) : store_(store), config_(config) {}

  std::string url(const FileRef& r, std::string_view slot = "file") const;
  File& file(std::string_view id) const;
  /// A finished or announced version by the number in a path. Fails with 404 otherwise.
  FileVersion& version(File& f, std::string_view number) const;
  std::filesystem::path path(const File& f, int version, Slot slot) const;
  void remove_from_disk(const File& f, const FileVersion& v) const;
  void delete_file(const File& f);
  std::int64_t used_bytes(const std::string& user) const;
  bool in_use(std::string_view file_id) const;
  bool in_use(const FileRef& r) const;

  Content& find(ContentKind kind, std::string_view id) const;
  bool visible(const Content& c, const User* viewer) const;
  /// Like find, but limited to what the viewer may see. A private world is unlisted, not locked:
  /// invited friends have to load it.
  Content& see(ContentKind kind, std::string_view id, const User& viewer) const;
  Content& own(ContentKind kind, std::string_view id, const User& me) const;
  /// Staff may take content down; only admins may edit it.
  Content& removable(ContentKind kind, std::string_view id, const User& me) const;

  /// Validates a new avatar or world. Nothing is stored until the caller saves it.
  Content draft(ContentKind kind, const User& me, const Request& r);
  /// Validates and applies changes to an existing avatar or world.
  void edit(Content& c, const User& me, const Request& r);
  void remove(const Content& c);
  std::vector<const Content*> list(ContentKind kind, const User& me, const Query& q) const;

  std::string picture(const Content& c) const;
  /// Removes uploads not finished within a day and files that are not part of any content.
  std::size_t sweep(std::int64_t max_age_ms = 24 * 3600'000);

 private:
  struct Upload {
    File& file;
    FileVersion& version;
  };
  /// Resolves a link to an uploaded file. The file has to be the user's own, finished and of the
  /// right kind.
  Upload uploaded(std::string_view link, const User& me, std::string_view what,
                  std::initializer_list<std::string_view> extensions) const;
  void attach_build(Content& c, const User& me, const Request& r);
  void attach_image(Content& c, const User& me, const std::string& link);
  /// Keeps the current version and the previous one, which may still be downloading.
  void prune(File& f, int version);

  Store& store_;
  const Config& config_;
};

}  // namespace nebula::api
