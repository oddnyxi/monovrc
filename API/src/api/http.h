// SPDX-License-Identifier: GPL-3.0-only
// Requests, responses and routes, independent of the underlying HTTP library.
#pragma once

#include <boost/asio/awaitable.hpp>
#include <cstdint>
#include <filesystem>
#include <functional>
#include <nlohmann/json.hpp>
#include <optional>
#include <span>
#include <stdexcept>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "base/bytes.h"
#include "store/models.h"

namespace nebula::api {

using nlohmann::json;
template <class T>
using Task = boost::asio::awaitable<T>;

/// Ends a request with a status and a message for the user.
struct HttpError : std::runtime_error {
  HttpError(int status, const std::string& message) : std::runtime_error(message), status(status) {}
  int status;
};
[[noreturn]] inline void fail(int status, const std::string& message) {
  throw HttpError(status, message);
}

using Pairs = std::vector<std::pair<std::string, std::string>>;

class Query {
 public:
  Query() = default;
  explicit Query(std::string_view text);
  bool has(std::string_view key) const { return find(key) != nullptr; }
  /// Empty if the key is missing.
  std::string get(std::string_view key) const;
  const Pairs& all() const { return pairs_; }

 private:
  const std::string* find(std::string_view key) const;
  Pairs pairs_;
};

/// A request body that is read in pieces, for uploads.
class BodyReader {
 public:
  virtual ~BodyReader() = default;
  /// Returns the bytes read; 0 at the end. Throws HttpError if the connection breaks.
  virtual Task<std::size_t> read(std::span<std::uint8_t> into) = 0;

  /// Reads the remaining body. Fails with 413 if it exceeds `max`.
  Task<Buffer> read_all(std::size_t max);
};

struct Request {
  std::string method, path;
  Pairs headers;     // names in lower case
  Pairs parameters;  // from the route's pattern
  Query query;
  json body = json::object();
  BodyReader* reader = nullptr;  // for raw routes
  std::string address;           // the peer's address
  bool loopback = false;
  std::string token;  // session token
  /// Null only on open routes. Look it up again after any co_await.
  User* me = nullptr;

  std::string_view header(std::string_view name) const;
  bool has_header(std::string_view name) const;
  const std::string& param(std::string_view name) const;
  /// A text field of the body, or empty. Numbers and booleans are converted to text.
  std::string text(std::string_view key) const;
};

struct Response {
  struct FilePart {
    std::filesystem::path path;
    std::uint64_t offset = 0, length = 0;
  };
  int status = 200;
  Pairs headers;
  std::string body;
  std::optional<FilePart> file;

  Response() = default;
  Response(const json& v);  // NOLINT: handlers return JSON directly
  static Response error(int status, const std::string& message);
  Response& header(std::string name, std::string value) {
    headers.emplace_back(std::move(name), std::move(value));
    return *this;
  }
};

/// {"success": {...}}, which the game expects where there is no other result.
json success(const std::string& message);

enum class Access {
  member,  // signed in
  open,    // anyone
};

struct Route {
  using Handler = std::function<Task<Response>(Request&)>;
  std::string method, pattern;
  std::vector<std::string> parts;
  Access access;
  bool raw;  // the handler reads the body itself
  Handler handler;
};

class Router {
 public:
  /// methods: "GET" or "GET|HEAD". A segment of the pattern that starts with : is a parameter.
  void on(std::string_view methods, std::string_view pattern, Access access,
          std::function<Response(Request&)> handler);
  void on_async(std::string_view methods, std::string_view pattern, Access access,
                Route::Handler handler);
  void on_raw(std::string_view methods, std::string_view pattern, Access access,
              Route::Handler handler);

  /// The first matching route, with its parameters filled in.
  const Route* match(std::string_view method, std::string_view path, Pairs& parameters) const;

 private:
  void add(std::string_view methods, std::string_view pattern, Access access, bool raw,
           Route::Handler handler);
  std::vector<Route> routes_;
};

}  // namespace nebula::api
