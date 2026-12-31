// SPDX-License-Identifier: GPL-3.0-only
#include "api/server.h"

#include <algorithm>
#include <boost/asio/buffer.hpp>
#include <boost/asio/co_spawn.hpp>
#include <boost/asio/detached.hpp>
#include <boost/asio/redirect_error.hpp>
#include <boost/asio/use_awaitable.hpp>
#include <boost/beast/core.hpp>
#include <boost/beast/http.hpp>
#include <boost/beast/websocket.hpp>
#include <deque>
#include <format>
#include <fstream>

#include "api/admin.h"
#include "base/crypto.h"
#include "base/log.h"
#include "base/text.h"

#include "base/limits.h"

namespace nebula::api {
namespace {

namespace asio = boost::asio;
namespace beast = boost::beast;
namespace http = beast::http;
namespace websocket = beast::websocket;
using asio::redirect_error;
using asio::use_awaitable;
using asio::ip::tcp;

constexpr Log kLog{"api"};
constexpr std::size_t kMaxBody = 1 << 20;
constexpr std::size_t kChunk = 256 << 10;
constexpr std::size_t kMaxQueued = 512;
constexpr auto kIdle = std::chrono::seconds(75);
constexpr auto kStalled = std::chrono::seconds(60);

// Reads a request's body off the connection in pieces.
class StreamReader final : public BodyReader {
 public:
  StreamReader(beast::tcp_stream& stream, beast::flat_buffer& buffer,
               http::request_parser<http::buffer_body>& parser)
      : stream_(stream), buffer_(buffer), parser_(parser) {}

  Task<std::size_t> read(std::span<std::uint8_t> into) override {
    if (parser_.is_done()) co_return 0;
    if (!continued_) {
      continued_ = true;
      if (beast::iequals(parser_.get()[http::field::expect], "100-continue")) {
        constexpr std::string_view kContinue = "HTTP/1.1 100 Continue\r\n\r\n";
        co_await asio::async_write(stream_, asio::buffer(kContinue), use_awaitable);
      }
    }
    auto& body = parser_.get().body();
    body.data = into.data();
    body.size = into.size();
    while (body.size == into.size() && !parser_.is_done()) {
      stream_.expires_after(kStalled);
      beast::error_code error;
      co_await http::async_read_some(stream_, buffer_, parser_,
                                     redirect_error(use_awaitable, error));
      if (error == http::error::need_buffer) break;
      if (error) fail(400, "The upload was interrupted");
    }
    co_return into.size() - body.size;
  }

 private:
  beast::tcp_stream& stream_;
  beast::flat_buffer& buffer_;
  http::request_parser<http::buffer_body>& parser_;
  bool continued_ = false;
};

class LiveSocket final : public LiveConnection, public std::enable_shared_from_this<LiveSocket> {
 public:
  explicit LiveSocket(tcp::socket socket) : stream_(std::move(socket)) {}

  Task<bool> handshake(const http::request<http::empty_body>& request) {
    auto timeout = websocket::stream_base::timeout::suggested(beast::role_type::server);
    // Cloudflare closes a websocket that is idle for about 100 seconds, which would silently end
    // invites and "friend online" updates. Beast pings halfway through this timeout.
    timeout.idle_timeout = std::chrono::seconds(60);
    timeout.keep_alive_pings = true;
    stream_.set_option(timeout);
    stream_.read_message_max(kMaxBody);
    beast::error_code error;
    co_await stream_.async_accept(request, redirect_error(use_awaitable, error));
    co_return !error;
  }
  /// No client messages are expected; reading keeps pings and closing working.
  Task<void> run() {
    beast::flat_buffer buffer;
    beast::error_code error;
    while (!error) {
      buffer.clear();
      co_await stream_.async_read(buffer, redirect_error(use_awaitable, error));
    }
    closed_ = true;
  }
  void send(std::shared_ptr<const std::string> text) override {
    if (closed_ || queue_.size() >= kMaxQueued) return;
    queue_.push_back(std::move(text));
    if (queue_.size() == 1) write();
  }
  void close() override {
    closed_ = true;
    beast::get_lowest_layer(stream_).cancel();
    beast::get_lowest_layer(stream_).close();
  }

 private:
  void write() {
    stream_.text(true);
    stream_.async_write(asio::buffer(*queue_.front()),
                        [self = shared_from_this()](beast::error_code error, std::size_t) {
                          if (error) return self->close();
                          self->queue_.pop_front();
                          if (!self->queue_.empty()) self->write();
                        });
  }
  websocket::stream<beast::tcp_stream> stream_;
  std::deque<std::shared_ptr<const std::string>> queue_;
  bool closed_ = false;
};

}  // namespace

// One client connection, from accept to close.
class ApiServer::Connection {
 public:
  Connection(ApiServer& server, tcp::socket socket) : server_(server), stream_(std::move(socket)) {}

  Task<void> run() {
    while (!server_.stopped_) {
      http::request_parser<http::buffer_body> parser;
      parser.body_limit(boost::none);
      parser.header_limit(32 << 10);
      beast::error_code error;
      stream_.expires_after(kIdle);
      co_await http::async_read_header(stream_, buffer_, parser,
                                       redirect_error(use_awaitable, error));
      if (error) break;
      Request r = describe(parser.get());
      if (websocket::is_upgrade(parser.get())) {
        co_await upgrade(parser.get(), r);
        co_return;
      }
      stream_.expires_never();
      StreamReader reader(stream_, buffer_, parser);
      r.reader = &reader;
      std::string label;
      const Response response = co_await server_.respond(r, label);
      if (!label.empty()) kLog.info("{} {} {}", r.method, label, response.status);
      const bool keep = parser.is_done() && parser.get().keep_alive();
      if (!co_await write(r, response, keep) || !keep) break;
    }
    beast::error_code ignored;
    stream_.socket().shutdown(tcp::socket::shutdown_send, ignored);
  }

 private:
  Request describe(const http::request<http::buffer_body>& q) {
    Request r;
    r.method = q.method_string();
    const std::string_view target = q.target();
    const auto at = target.find('?');
    r.path = target.substr(0, at);
    if (at != std::string_view::npos) r.query = Query(target.substr(at + 1));
    for (const auto& h : q) r.headers.emplace_back(lower(h.name_string()), h.value());
    beast::error_code gone;
    const auto address = stream_.socket().remote_endpoint(gone).address();
    r.address = gone ? "" : address.to_string();
    r.loopback = !gone && address.is_loopback();
    return r;
  }

  Task<bool> write(const Request& r, const Response& response, bool keep) {
    http::response<http::empty_body> head{static_cast<http::status>(response.status), 11};
    for (const auto& [name, value] : response.headers) head.insert(name, value);
    head.insert("x-content-type-options", "nosniff");
    head.keep_alive(keep);
    const std::uint64_t size = response.file ? response.file->length : response.body.size();
    if (response.status != 304) head.content_length(size);
    http::response_serializer<http::empty_body> serializer(head);
    beast::error_code error;
    stream_.expires_after(kStalled);
    co_await http::async_write_header(stream_, serializer, redirect_error(use_awaitable, error));
    if (error) co_return false;
    if (r.method == "HEAD" || response.status == 304) co_return true;
    if (!response.file) {
      co_await asio::async_write(stream_, asio::buffer(response.body),
                                 redirect_error(use_awaitable, error));
      co_return !error;
    }
    std::ifstream in(response.file->path, std::ios::binary);
    in.seekg(static_cast<std::streamoff>(response.file->offset));
    Buffer chunk(std::min<std::uint64_t>(kChunk, size));
    for (std::uint64_t left = size; left > 0;) {
      in.read(reinterpret_cast<char*>(chunk.data()),
              static_cast<std::streamsize>(std::min<std::uint64_t>(chunk.size(), left)));
      const auto n = static_cast<std::size_t>(in.gcount());
      if (!n) co_return false;
      stream_.expires_after(kStalled);
      co_await asio::async_write(stream_, asio::buffer(chunk.data(), n),
                                 redirect_error(use_awaitable, error));
      if (error) co_return false;
      left -= n;
    }
    co_return true;
  }

  // The game connects to /_pipeline, the patched Quest client to the root. Any signed-in
  // websocket on either path is the notification stream.
  Task<void> upgrade(const http::request<http::buffer_body>& q, const Request& r) {
    Context& context = server_.context_;
    std::string token = r.query.get("authToken");
    if (token.empty()) token = r.query.get("auth");
    const bool in_url = !token.empty();
    if (token.empty()) token = Context::token_of(r);
    const User* u = context.user_of(token);
    const bool place = r.path.starts_with("/_pipeline") || r.path == "/";
    if (!u || u->ban || !place || !server_.config_.allows_host(r.header("host")) ||
        (r.has_header("origin") && !server_.config_.allows_origin(r.header("origin")))) {
      kLog.info("live connection refused");
      Response no = Response::error(401, "Missing Credentials");
      co_await write(r, no, false);
      co_return;
    }
    http::request<http::empty_body> request;
    request.method(q.method());
    request.target(q.target());
    request.version(q.version());
    for (const auto& h : q) request.insert(h.name_string(), h.value());
    const std::string user = u->id;
    stream_.expires_never();
    auto socket = std::make_shared<LiveSocket>(stream_.release_socket());
    // The game puts its token in the address; a browser uses a cookie and identifies itself.
    socket->website = !in_url && (r.has_header("sec-fetch-mode") ||
                                  r.header("user-agent").starts_with("Mozilla/"));
    if (!co_await socket->handshake(request)) co_return;
    context.pipeline.add(user, socket);
    if (const User* now = context.store.users.find(user)) {
      context.set_presence(*now, std::nullopt, socket->website);
    }
    kLog.info("live connection opened ({})", socket->website ? "website" : "game");
    co_await socket->run();
    context.pipeline.remove(user, socket.get());
  }

  ApiServer& server_;
  beast::tcp_stream stream_;
  beast::flat_buffer buffer_;
};

ApiServer::ApiServer(asio::io_context& io, const Config& config, Store& store)
    : io_(io),
      config_(config),
      context_(io, config, store),
      website_(config.web_root, config.data_dir / "downloads"),
      admin_secret_(stored_secret(config.data_dir, "admin.secret")),
      acceptor_(io),
      timer_(io) {
  add_system_routes(router_, context_);
  add_auth_routes(router_, context_);
  add_user_routes(router_, context_);
  add_friend_routes(router_, context_);
  add_content_routes(router_, context_);
  add_instance_routes(router_, context_);
  add_favorite_routes(router_, context_);
  add_file_routes(router_, context_);
  add_moderation_routes(router_, context_);
  add_group_routes(router_, context_);
  add_device_routes(router_, context_);
}
ApiServer::~ApiServer() = default;

void ApiServer::start() {
  const std::string& host = config_.api_host.empty() ? config_.host : config_.api_host;
  const tcp::endpoint at(asio::ip::make_address(host), config_.api_port);
  acceptor_.open(at.protocol());
  acceptor_.set_option(asio::socket_base::reuse_address(true));
  acceptor_.bind(at);
  acceptor_.listen();
  const Store& s = context_.store;
  kLog.info("listening on http://{}:{}; {} accounts, {} worlds, {} avatars", host,
            acceptor_.local_endpoint().port(), s.users.size(), s.worlds.size(), s.avatars.size());
  if (s.worlds.empty())
    kLog.info("no world registered yet; run: nebulad import-builtin <game folder>");
  asio::co_spawn(io_, accept(), asio::detached);
  asio::co_spawn(io_, housekeeping(), asio::detached);
}

void ApiServer::stop() {
  if (stopped_) return;
  stopped_ = true;
  beast::error_code ignored;
  acceptor_.close(ignored);
  timer_.cancel();
  context_.pipeline.close_all();
}

Task<void> ApiServer::accept() {
  while (!stopped_) {
    beast::error_code error;
    tcp::socket socket = co_await acceptor_.async_accept(redirect_error(use_awaitable, error));
    if (stopped_) co_return;
    // Most likely out of file handles.
    if (error) {
      asio::steady_timer pause(io_, std::chrono::milliseconds(100));
      co_await pause.async_wait(use_awaitable);
      continue;
    }
    socket.set_option(tcp::no_delay(true), error);
    auto connection = std::make_shared<Connection>(*this, std::move(socket));
    asio::co_spawn(io_, connection->run(), [connection](std::exception_ptr) {});
  }
}

Task<void> ApiServer::housekeeping() {
  for (int i = 1; !stopped_; ++i) {
    beast::error_code stopping;
    timer_.expires_after(std::chrono::seconds(10));
    co_await timer_.async_wait(redirect_error(use_awaitable, stopping));
    if (stopping) co_return;
    context_.sweep_presence();
    context_.pipeline.sweep();
    if (i % 360) continue;
    if (const auto n = context_.content.sweep()) kLog.info("cleared {} unfinished uploads", n);
  }
}

void ApiServer::add_common_headers(const Request& r, Response& response) const {
  if (!r.has_header("origin") || !config_.allows_origin(r.header("origin"))) return;
  response.header("access-control-allow-origin", std::string(r.header("origin")));
  response.header("access-control-allow-credentials", "true").header("vary", "Origin");
}

Task<Response> ApiServer::respond(Request& r, std::string& label) {
  Response response;
  try {
    if (!config_.allows_host(r.header("host")) ||
        (r.has_header("origin") && !config_.allows_origin(r.header("origin")))) {
      label = "(refused: host)";
      response = Response::error(403, "Host not allowed");
    } else if (r.method == "OPTIONS") {
      response.status = 204;
      response.header("access-control-allow-methods", "GET,POST,PUT,DELETE,OPTIONS");
      response.header("access-control-allow-headers", "content-type,authorization");
    } else if (r.path.starts_with("/_local/")) {
      const Buffer body = co_await r.reader->read_all(kMaxBody);
      if (!body.empty()) r.body = json::parse(as_text(body), nullptr, false);
      response = local(r);
    } else if (r.path.starts_with("/api/1/")) {
      response = co_await call_api(r, label);
    } else if (r.path.starts_with("/_")) {
      response = Response::error(404, "Not found");
    } else {
      response = website_.serve(r);
    }
  } catch (const HttpError& e) {
    response = Response::error(e.status, e.what());
  } catch (const std::invalid_argument& e) {  // from the store: unacceptable name or password
    response = Response::error(400, e.what());
  } catch (const std::exception& e) {
    kLog.info("internal error on {}: {}", label, e.what());
    response = Response::error(500, "Internal error");
  }
  add_common_headers(r, response);
  co_return response;
}

Task<Response> ApiServer::call_api(Request& r, std::string& label) {
  const std::string_view path = std::string_view(r.path).substr(6);
  const Route* route = router_.match(r.method, path, r.parameters);
  if (!route) {
    // Only the shape of the path, without anything that could be an id or a name.
    label = "(not implemented)";
    const std::vector<std::string_view> parts = split(path, '/');
    for (const std::string_view& part : parts) {
      const bool word = part.size() <= 20 && std::ranges::all_of(part, [](char c) {
                          return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
                        });
      const bool first = &part == &parts[1];
      if (!part.empty()) label += word && first ? std::format(" /{}", part) : "/*";
    }
    fail(404, "Not implemented by this server");
  }
  label = route->pattern;
  if (!same(r.header("x-nebula-key"), context_.bot_key) &&
      !limits::request(config_.data_dir,
                       limits::client_ip(r.address, r.header("x-forwarded-for"),
                                         r.header("cf-connecting-ip")),
                       now_ms())) {
    fail(429, "Too many requests, slow down");
  }
  r.token = Context::token_of(r);
  r.me = context_.user_of(r.token);
  if (r.me && r.me->ban && route->pattern != "/logout") {
    fail(403, Context::banned_text(*r.me));
  }
  if (route->access == Access::member && !r.me) fail(401, "Missing Credentials");
  if (r.me) {
    context_.note_game(r.token, r.header("x-client-version"));
    // Browsers and upload tools show that a user is active, not that they are in the game.
    const bool website = r.has_header("sec-fetch-mode") || r.has_header("x-sdk-version") ||
                         r.has_header("x-nebula-uploader");
    context_.set_presence(*r.me, std::nullopt, website);
  }
  if (!route->raw && (r.method == "POST" || r.method == "PUT" || r.method == "DELETE")) {
    const Buffer raw = co_await r.reader->read_all(kMaxBody);
    const std::string_view text = as_text(raw);
    if (contains(r.header("content-type"), "urlencoded")) {
      const Query form(text);
      for (const auto& [key, value] : form.all()) r.body[key] = value;
    } else if (!text.empty()) {
      r.body = json::parse(text, nullptr, false);
      if (r.body.is_discarded()) fail(400, "Bad body");
      if (!r.body.is_object()) r.body = json::object();
    }
    if (route->access == Access::member) {
      r.me = context_.user_of(r.token);
      if (!r.me) fail(401, "Missing Credentials");
    }
  }
  co_return co_await route->handler(r);
}

// Serves `nebulad` commands from this machine while the server runs.
Response ApiServer::local(Request& r) {
  if (!r.loopback || !same(r.header("x-admin-secret"), admin_secret_)) fail(403, "Forbidden");
  Store& store = context_.store;
  if (r.path == "/_local/online") {
    json users = json::array();
    for (const auto& [id, p] : context_.presence) {
      const User* u = store.users.find(id);
      if (!u) continue;
      users.push_back({{"name", u->display_name},
                       {"role", to_string(u->role)},
                       {"live", context_.pipeline.connected(id)},
                       {"game", context_.pipeline.in_game(id)},
                       {"location", p.location()}});
    }
    return json{{"users", std::move(users)}};
  }
  if (r.path != "/_local/admin") fail(404, "Not found");
  return run_admin_command(store, config_, r.text("command"),
                           r.body.value("arguments", json::object()));
}

}  // namespace nebula::api
