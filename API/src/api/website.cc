// SPDX-License-Identifier: GPL-3.0-only
#include "api/website.h"

#include <format>
#include <fstream>
#include <iterator>

#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

namespace fs = std::filesystem;

constexpr const char* kPolicy =
    "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; "
    "font-src 'self'; connect-src 'self' ws: wss:; manifest-src 'self'; form-action 'none'; "
    "base-uri 'none'; frame-ancestors 'none'";

const char* mime(const std::string& extension) {
  static const std::unordered_map<std::string, const char*> kTypes{
      {".html", "text/html; charset=utf-8"},
      {".js", "text/javascript; charset=utf-8"},
      {".css", "text/css; charset=utf-8"},
      {".svg", "image/svg+xml"},
      {".png", "image/png"},
      {".jpg", "image/jpeg"},
      {".webp", "image/webp"},
      {".ico", "image/x-icon"},
      {".json", "application/json"},
      {".txt", "text/plain; charset=utf-8"},
      {".woff2", "font/woff2"}};
  const auto it = kTypes.find(extension);
  return it == kTypes.end() ? "application/octet-stream" : it->second;
}

bool inside(const fs::path& root, const fs::path& path) {
  const auto relative = path.lexically_relative(root);
  return !relative.empty() && *relative.begin() != "..";
}

}  // namespace

Response Website::serve(const Request& r) {
  if (r.method != "GET" && r.method != "HEAD") return Response::error(404, "Not found");
  const std::string path = url_decode(r.path);
  if (path.starts_with("/downloads/")) return download(path.substr(11));
  const fs::path wanted = (root_ / path.substr(path.find_first_not_of('/') == std::string::npos
                                                   ? path.size()
                                                   : path.find_first_not_of('/')))
                              .lexically_normal();
  if (!inside(root_, wanted)) return Response::error(403, "Not allowed");
  if (fs::is_regular_file(wanted)) return file(r, wanted);
  if (wanted.has_extension()) return Response::error(404, "Not found");
  return file(r, root_ / "index.html");
}

Response Website::file(const Request& r, const fs::path& path) {
  std::error_code missing;
  const auto changed = fs::last_write_time(path, missing);
  if (missing) return Response::error(404, "The website isn't installed");
  Cached& c = cache_[path.string()];
  if (c.body.empty() || c.changed != changed) {
    std::ifstream in(path, std::ios::binary);
    c.body.assign(std::istreambuf_iterator<char>(in), {});
    c.changed = changed;
    c.tag = std::format("\"{}\"", base64_url(sha1(as_bytes(c.body))));
  }
  Response out;
  const std::string extension = path.extension().string();
  // Vite puts a hash in the names of everything in assets/.
  const bool forever = path.parent_path().filename() == "assets";
  out.header("content-type", mime(extension)).header("etag", c.tag);
  out.header("cache-control", forever ? "public, max-age=31536000, immutable" : "no-cache");
  if (extension == ".html") {
    out.header("content-security-policy", kPolicy).header("referrer-policy", "same-origin");
  }
  if (r.header("if-none-match") == c.tag) {
    out.status = 304;
  } else {
    out.body = c.body;
  }
  return out;
}

Response Website::download(const std::string& name) const {
  const fs::path path = (downloads_ / name).lexically_normal();
  std::error_code missing;
  const auto size = inside(downloads_, path) ? fs::file_size(path, missing) : 0;
  if (!size || missing) return Response::error(404, "Not found");
  Response out;
  out.header("content-type", "application/octet-stream").header("cache-control", "no-cache");
  out.header("content-disposition", "attachment");
  out.file = Response::FilePart{path, 0, size};
  return out;
}

}  // namespace nebula::api
