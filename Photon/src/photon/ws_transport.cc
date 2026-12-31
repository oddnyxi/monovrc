// SPDX-License-Identifier: GPL-3.0-only
#include "photon/ws_transport.h"

#include <boost/asio/buffer.hpp>
#include <boost/beast/core.hpp>
#include <boost/beast/http.hpp>
#include <boost/beast/websocket.hpp>
#include <deque>

#include "base/limits.h"
#include "base/log.h"

namespace nebula::photon {
namespace {

namespace asio = boost::asio;
namespace beast = boost::beast;
namespace http = beast::http;
namespace websocket = beast::websocket;
using asio::ip::tcp;

constexpr Log kLog{"photon"};
constexpr std::size_t kMaxMessage = 4 << 20;
// Queued bytes above which unreliable messages are skipped, and above which the peer is dropped.
constexpr std::size_t kSlow = 64 << 10;
constexpr std::size_t kStuck = 16 << 20;
constexpr std::uint8_t kFrameMarker = 0xfb, kPing = 0xf0, kPhoton = 0xf3;
constexpr std::size_t kFrameHeader = 7;

}  // namespace

class WsTransport::WsPeer final : public Peer {
 public:
  WsPeer(WsTransport& net, std::uint32_t id, tcp::socket socket)
      : Peer(id), net_(net), stream_(std::move(socket)) {}

  void start() {
    beast::get_lowest_layer(stream_).expires_after(std::chrono::seconds(10));
    http::async_read(
        stream_.next_layer(), buffer_, request_,
        [self = self()](beast::error_code error, std::size_t) { self->on_request(error); });
  }

  void send(const SharedBuffer& message, SendOptions options) override {
    if (dead_) return;
    // Nothing queued here can be skipped later, and on a slow connection stale movement and voice
    // would pile up and delay everything.
    if (!options.reliable && queued_ > kSlow) return;
    if (queued_ > kStuck) return drop("is too slow to keep up");
    Outgoing out{{}, message};
    out.header[0] = kFrameMarker;
    store_be32(out.header.data() + 1, static_cast<std::uint32_t>(message->size() + kFrameHeader));
    queued_ += message->size();
    queue_.push_back(std::move(out));
    if (!writing_) write();
  }

  void drop(std::string_view reason) override {
    if (dead_) return;
    dead_ = true;
    const auto self = shared_from_this();
    beast::get_lowest_layer(stream_).cancel();
    beast::get_lowest_layer(stream_).close();
    net_.peers_.erase(id());
    limits::release(ip);
    if (open_) {
      kLog.info("websocket peer {} {}", id(), reason);
      net_.listener_.on_drop(self);
    }
  }

 private:
  std::shared_ptr<WsPeer> self() { return std::static_pointer_cast<WsPeer>(shared_from_this()); }

  struct Outgoing {
    std::array<std::uint8_t, kFrameHeader> header;
    SharedBuffer message;
  };

  void on_request(beast::error_code error) {
    if (error || dead_ || !websocket::is_upgrade(request_)) return drop("sent no upgrade");
    beast::error_code gone;
    const auto from = beast::get_lowest_layer(stream_).socket().remote_endpoint(gone);
    if (gone) return drop("disconnected");
    const std::string address = limits::client_ip(
        from.address().to_string(), std::string(request_["x-forwarded-for"]),
        std::string(request_["cf-connecting-ip"]));
    if (!limits::take(net_.options_.data_dir, address)) {
      return drop("has too many connections from one address");
    }
    ip = address;
    beast::get_lowest_layer(stream_).expires_never();
    auto timeout = websocket::stream_base::timeout::suggested(beast::role_type::server);
    timeout.idle_timeout = std::chrono::seconds(60);
    stream_.set_option(timeout);
    stream_.read_message_max(kMaxMessage);
    stream_.binary(true);
    // Photon requests a subprotocol such as GpBinaryV16 and gives up unless it is echoed.
    const std::string offered(request_[http::field::sec_websocket_protocol]);
    const std::string protocol = offered.substr(0, offered.find(','));
    stream_.set_option(websocket::stream_base::decorator([protocol](websocket::response_type& r) {
      if (!protocol.empty()) r.set(http::field::sec_websocket_protocol, protocol);
    }));
    stream_.async_accept(request_, [self = self()](beast::error_code e) {
      if (e) return self->drop("failed the handshake");
      self->open_ = true;
      kLog.info("websocket peer {} connected", self->id());
      self->read();
    });
  }

  void read() {
    buffer_.clear();
    stream_.async_read(buffer_, [self = self()](beast::error_code e, std::size_t) {
      if (e) return self->drop("disconnected");
      const auto data = self->buffer_.data();
      self->received({static_cast<const std::uint8_t*>(data.data()), data.size()});
      if (!self->dead_) self->read();
    });
  }

  void received(Bytes data) {
    if (data.empty() || data[0] != kFrameMarker) return message(data);
    framed_ = true;
    while (!dead_ && data.size() >= kFrameHeader && data[0] == kFrameMarker) {
      const std::size_t total = load_be32(data.data() + 1);
      if (total < kFrameHeader || total > data.size()) return;
      message(data.subspan(kFrameHeader, total - kFrameHeader));
      data = data.subspan(total);
    }
  }
  void message(Bytes payload) {
    if (payload.size() < 2) return;
    if (payload[0] == kPing) return send(share(Buffer(payload.begin(), payload.end())), {});
    if (payload[0] == kPhoton) net_.listener_.on_message(shared_from_this(), 0, true, payload);
  }

  void write() {
    writing_ = true;
    const Outgoing& out = queue_.front();
    const std::array<asio::const_buffer, 2> parts{
        asio::buffer(out.header.data(), framed_ ? out.header.size() : 0),
        asio::buffer(*out.message)};
    stream_.async_write(parts, [self = self()](beast::error_code e, std::size_t) {
      if (e) return self->drop("could not be written to");
      self->queued_ -= self->queue_.front().message->size();
      self->queue_.pop_front();
      self->writing_ = false;
      if (!self->queue_.empty() && !self->dead_) self->write();
    });
  }

  friend class WsTransport;
  WsTransport& net_;
  websocket::stream<beast::tcp_stream> stream_;
  beast::flat_buffer buffer_;
  http::request<http::empty_body> request_;
  std::deque<Outgoing> queue_;
  std::size_t queued_ = 0;
  bool framed_ = false, writing_ = false, open_ = false;
};

WsTransport::WsTransport(asio::io_context& io, WsOptions options, TransportListener& listener)
    : io_(io), options_(std::move(options)), listener_(listener) {}
WsTransport::~WsTransport() = default;

void WsTransport::start() {
  for (const std::uint16_t port : options_.ports) {
    auto acceptor = std::make_unique<Acceptor>(io_);
    try {
      const tcp::endpoint at(asio::ip::make_address(options_.host), port);
      acceptor->open(at.protocol());
      acceptor->set_option(asio::socket_base::reuse_address(true));
      acceptor->bind(at);
      acceptor->listen();
    } catch (const boost::system::system_error& e) {
      kLog.info("WebSocket port {} unavailable: {}", port, e.code().message());
      continue;
    }
    accept(*acceptor);
    acceptors_.push_back(std::move(acceptor));
  }
}

void WsTransport::accept(Acceptor& acceptor) {
  acceptor.async_accept([this, &acceptor](boost::system::error_code error, tcp::socket socket) {
    if (stopped_) return;
    if (!error && peers_.size() < options_.max_peers) {
      boost::system::error_code ignored;
      socket.set_option(tcp::no_delay(true), ignored);
      const std::uint32_t id = next_id_++;
      auto peer = std::make_shared<WsPeer>(*this, id, std::move(socket));
      peers_[id] = peer;
      peer->start();
    }
    accept(acceptor);
  });
}

void WsTransport::stop() {
  stopped_ = true;
  for (const auto& acceptor : acceptors_) {
    boost::system::error_code ignored;
    acceptor->close(ignored);
  }
  const auto peers = peers_;
  for (const auto& [id, peer] : peers) peer->drop("closed by the server");
}

}  // namespace nebula::photon
