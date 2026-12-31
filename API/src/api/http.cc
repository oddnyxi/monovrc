// SPDX-License-Identifier: GPL-3.0-only
#include "api/http.h"

#include <algorithm>

#include "base/text.h"

namespace nebula::api {

Task<Buffer> BodyReader::read_all(std::size_t max) {
  Buffer out, chunk(16 << 10);
  while (const std::size_t n = co_await read(chunk)) {
    if (out.size() + n > max) fail(413, "Too large");
    append(out, Bytes(chunk).first(n));
  }
  co_return out;
}

Query::Query(std::string_view text) {
  if (text.empty()) return;
  for (const std::string_view pair : split(text, '&')) {
    if (pair.empty()) continue;
    const auto at = pair.find('=');
    pairs_.emplace_back(url_decode(pair.substr(0, at), true),
                        at == std::string_view::npos ? "" : url_decode(pair.substr(at + 1), true));
  }
}
const std::string* Query::find(std::string_view key) const {
  const auto it = std::ranges::find(pairs_, key, &Pairs::value_type::first);
  return it == pairs_.end() ? nullptr : &it->second;
}
std::string Query::get(std::string_view key) const {
  const std::string* v = find(key);
  return v ? *v : "";
}

std::string_view Request::header(std::string_view name) const {
  const auto it = std::ranges::find(headers, name, &Pairs::value_type::first);
  return it == headers.end() ? std::string_view() : std::string_view(it->second);
}
bool Request::has_header(std::string_view name) const {
  return std::ranges::contains(headers, name, &Pairs::value_type::first);
}
const std::string& Request::param(std::string_view name) const {
  const auto it = std::ranges::find(parameters, name, &Pairs::value_type::first);
  if (it == parameters.end()) throw std::logic_error("no such route parameter");
  return it->second;
}
std::string Request::text(std::string_view key) const {
  const auto it = body.find(key);
  if (it == body.end() || it->is_null()) return "";
  return it->is_string() ? it->get<std::string>() : it->dump();
}

Response::Response(const json& v) : body(v.dump(-1, ' ', false, json::error_handler_t::replace)) {
  header("content-type", "application/json; charset=utf-8");
  header("cache-control", "no-store");
}
Response Response::error(int status, const std::string& message) {
  Response r(json{{"error", {{"message", message}, {"status_code", status}}}});
  r.status = status;
  return r;
}
json success(const std::string& message) {
  return {{"success", {{"message", message}, {"status_code", 200}}}};
}

void Router::add(std::string_view methods, std::string_view pattern, Access access, bool raw,
                 Route::Handler handler) {
  std::vector<std::string> parts;
  for (const auto p : split(pattern.substr(1), '/')) parts.emplace_back(p);
  for (const auto m : split(methods, '|')) {
    routes_.push_back({std::string(m), std::string(pattern), parts, access, raw, handler});
  }
}
void Router::on(std::string_view methods, std::string_view pattern, Access access,
                std::function<Response(Request&)> handler) {
  add(methods, pattern, access, false,
      [handler = std::move(handler)](Request& r) -> Task<Response> { co_return handler(r); });
}
void Router::on_async(std::string_view methods, std::string_view pattern, Access access,
                      Route::Handler handler) {
  add(methods, pattern, access, false, std::move(handler));
}
void Router::on_raw(std::string_view methods, std::string_view pattern, Access access,
                    Route::Handler handler) {
  add(methods, pattern, access, true, std::move(handler));
}

const Route* Router::match(std::string_view method, std::string_view path,
                           Pairs& parameters) const {
  if (path.starts_with('/')) path.remove_prefix(1);
  if (path.ends_with('/')) path.remove_suffix(1);
  const auto parts = split(path, '/');
  for (const Route& r : routes_) {
    if (r.method != method || r.parts.size() != parts.size()) continue;
    const bool fits =
        std::ranges::equal(r.parts, parts, [](const std::string& p, std::string_view s) {
          return p.starts_with(':') ? !s.empty() : p == s;
        });
    if (!fits) continue;
    parameters.clear();
    for (std::size_t i = 0; i < parts.size(); ++i) {
      if (r.parts[i].starts_with(':')) {
        parameters.emplace_back(r.parts[i].substr(1), url_decode(parts[i]));
      }
    }
    return &r;
  }
  return nullptr;
}

}  // namespace nebula::api
