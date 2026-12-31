// SPDX-License-Identifier: GPL-3.0-only
#include "photon/udp_transport.h"

#include "base/limits.h"

#include <algorithm>
#include <boost/asio/post.hpp>
#include <cmath>
#include <deque>
#include <optional>

#ifdef __linux__
#include <sys/socket.h>
#endif

namespace nebula::photon {
namespace {

namespace asio = boost::asio;
using asio::ip::udp;

constexpr Log kLog{"photon"};

constexpr std::size_t kMtu = 1200;      // what the game accepts in one datagram
constexpr std::size_t kMaxBody = 1100;  // larger messages are split into fragments
constexpr std::size_t kMaxMessage = 4 << 20;
constexpr std::uint32_t kMaxFragments = 8192;

// Unacknowledged commands in flight per peer. Starts low and grows while nothing is lost.
constexpr double kWindow = 64, kWindowMin = 32, kWindowMax = 384;
constexpr int kBurst = 48;       // new commands at once; more would overflow small receive buffers
constexpr double kResend = 200;  // until the round trip is known
constexpr double kResendMin = 60, kResendMax = 1000;
constexpr int kOvertaken = 3;  // later commands acknowledged before one counts as lost
// Distant peers on a lossy line: small events are sent a second time before a loss can be
// detected. The game ignores duplicates.
constexpr double kSpareFar = 60, kSpareAfter = 30, kSpareFor = 15000;
constexpr std::uint32_t kSpareSize = 300;
constexpr int kGiveUpTries = 7;
constexpr double kGiveUpMs = 6000;
constexpr double kGapMs = 3000;
constexpr double kQuietMs = 4000;
constexpr auto kTick = std::chrono::milliseconds(20);
constexpr std::uint32_t kMaxAhead = 2048;

std::uint64_t key_of(const udp::endpoint& e) {
  return std::uint64_t{e.address().to_v4().to_uint()} << 16 | e.port();
}

}  // namespace

// Outgoing datagrams, handed to the kernel in batches.
class UdpTransport::SendQueue {
 public:
  explicit SendQueue(udp::socket& socket) : socket_(socket) {}

  std::uint8_t* next() { return buffers_[count_].data(); }
  void commit(std::size_t size, const Endpoint& to) {
    sizes_[count_] = size;
    to_[count_] = to;
    if (++count_ == kBatch) send();
  }
  void send() {
    if (!count_) return;
#ifdef __linux__
    std::array<iovec, kBatch> data;
    std::array<mmsghdr, kBatch> messages{};
    for (std::size_t i = 0; i < count_; ++i) {
      data[i] = {buffers_[i].data(), sizes_[i]};
      messages[i].msg_hdr.msg_name = to_[i].data();
      messages[i].msg_hdr.msg_namelen = static_cast<socklen_t>(to_[i].size());
      messages[i].msg_hdr.msg_iov = &data[i];
      messages[i].msg_hdr.msg_iovlen = 1;
    }
    std::size_t sent = 0;
    while (sent < count_) {
      const int n = ::sendmmsg(socket_.native_handle(), messages.data() + sent,
                               static_cast<unsigned>(count_ - sent), 0);
      // A full buffer drops the rest, as the network might; reliable commands are sent again.
      if (n <= 0 && (errno == EAGAIN || errno == EWOULDBLOCK)) break;
      sent += n > 0 ? static_cast<std::size_t>(n) : 1;
    }
#else
    boost::system::error_code ignored;
    for (std::size_t i = 0; i < count_; ++i) {
      socket_.send_to(asio::buffer(buffers_[i].data(), sizes_[i]), to_[i], 0, ignored);
    }
#endif
    count_ = 0;
  }

 private:
  static constexpr std::size_t kBatch = 64;
  udp::socket& socket_;
  std::array<std::array<std::uint8_t, kMtu>, kBatch> buffers_;
  std::array<std::size_t, kBatch> sizes_{};
  std::array<Endpoint, kBatch> to_;
  std::size_t count_ = 0;
};

class UdpTransport::UdpPeer final : public Peer {
 public:
  UdpPeer(UdpTransport& net, std::uint16_t id, std::uint32_t challenge, const Endpoint& at,
          std::uint64_t key, bool checksum, double now)
      : Peer(id),
        net_(net),
        challenge_(challenge),
        endpoint_(at),
        key_(key),
        checksum_(checksum),
        since_(now),
        last_seen_(now) {
    outbound_[255] = {1, 1, 0};  // connecting used the first number on channel 255
  }

  void send(const SharedBuffer& message, SendOptions options) override {
    if (dead_) return;
    Outbound& out = outbound_[options.channel];
    const auto size = static_cast<std::uint32_t>(message->size());
    if (!options.reliable && size <= kMaxBody) {
      // Numbered after what has actually been sent, so that movement and voice do not wait behind a
      // long queue.
      OutgoingCommand c{
          CommandType::unreliable, options.channel, 0, out.sent, 1, {}, message, 0, size};
      c.extra[0] = ++out.unreliable;
      put(std::move(c));
      return;
    }
    if (size <= kMaxBody) {
      queue_.push_back(
          {CommandType::reliable, options.channel, 1, ++out.reliable, 0, {}, message, 0, size});
    } else {
      const auto count = static_cast<std::uint32_t>((size + kMaxBody - 1) / kMaxBody);
      const std::uint32_t start = out.reliable + 1;
      for (std::uint32_t i = 0; i < count; ++i) {
        const auto offset = static_cast<std::uint32_t>(i * kMaxBody);
        queue_.push_back({CommandType::fragment,
                          options.channel,
                          1,
                          ++out.reliable,
                          5,
                          {start, count, i, size, offset},
                          message,
                          offset,
                          std::min<std::uint32_t>(kMaxBody, size - offset)});
      }
    }
    pump();
  }

  void drop(std::string_view reason) override {
    if (dead_) return;
    dead_ = true;
    const auto self = shared_from_this();
    net_.peers_.erase(key_);
    limits::release(ip);
    unacked_.clear();
    index_.clear();
    queue_.clear();
    out_.clear();
    kLog.info("peer {} {} after {:.0f}s, {:.0f} ms away, {} commands resent", id(), reason,
              (net_.clock() - since_) / 1000, rtt_, resent_);
    net_.listener_.on_drop(self);
  }

  /// Handles everything in one datagram.
  void receive(const Datagram& d) {
    // VRChat turns checksums on after connecting, and answers have to match.
    checksum_ = d.checksum;
    if (d.challenge != challenge_) return;
    const double now = net_.clock();
    if (quiet_) {
      quiet_ = false;
      kLog.info("peer {} is back after {:.1f}s of silence", id(), (now - last_seen_) / 1000);
    }
    last_seen_ = now;
    bool acknowledged = false;
    for (const Command& c : d.commands) {
      if (c.type == CommandType::ack) {
        if (c.payload.size() >= 4) {
          const bool timed = c.payload.size() >= 8;
          this->acknowledged(c.channel, load_be32(c.payload.data()),
                             timed ? std::optional(load_be32(c.payload.data() + 4)) : std::nullopt);
          acknowledged = true;
        }
      } else if (c.wants_ack() && c.type != CommandType::connect &&
                 c.type != CommandType::ack_unsequenced) {
        put(OutgoingCommand::acknowledge(c, d.timestamp));
      }
    }
    if (acknowledged) pump();
    for (const Command& c : d.commands) {
      if (dead_) return;
      if (c.type != CommandType::ack && c.type != CommandType::connect &&
          c.type != CommandType::ack_unsequenced) {
        accept(c);
      }
    }
  }

  void welcome(const Command& connect, std::uint32_t timestamp, bool fresh) {
    const auto verify = OutgoingCommand::verify(static_cast<std::uint16_t>(id()));
    if (fresh) track(verify);
    put(OutgoingCommand::acknowledge(connect, timestamp));
    put(verify);
  }

  void tick(double now) {
    if (now - last_seen_ > net_.options_.peer_timeout_ms) return drop("timed out");
    if (!quiet_ && now - last_seen_ > kQuietMs) {
      quiet_ = true;
      kLog.info("peer {} has gone quiet", id());
    }
    if (rtt_ > kSpareFar && now - lossy_ < kSpareFor) {
      for (Sent& s : unacked_) {
        if (!s.spare && !s.tries && now - s.first >= kSpareAfter &&
            s.command.length <= kSpareSize) {
          s.spare = true;
          put(s.command);
        }
      }
    }
    const double least = patience(0);
    std::vector<SentList::iterator> late;
    for (auto it = unacked_.begin(); it != unacked_.end(); ++it) {
      if (it->tries >= kGiveUpTries && now - it->first > kGiveUpMs) {
        return drop("stopped acknowledging");
      }
      if (now - it->last < least) break;  // the list is sorted by send time
      if (now - it->last >= patience(it->tries)) late.push_back(it);
    }
    if (!late.empty()) slow_down(now);
    for (const auto it : late) again(it, now);
    // A gap that outlives several client retransmissions means that the tracked numbering is wrong.
    // Skipping it is better than stalling.
    for (auto& [channel, in] : inbound_) {
      if (dead_) return;
      if (in.gap_since && now - in.gap_since > kGapMs) {
        kLog.info("peer {}: channel {} skipped missing sequence {}..{}", id(), channel, in.next,
                  in.held.begin()->first - 1);
        in.next = in.held.begin()->first;
        in.gap_since = 0;
        release(in);
      }
    }
  }

  bool waiting() const { return waiting_; }
  double due(double now) const { return net_.options_.gather_ms - (now - flushed_); }
  std::uint32_t challenge() const { return challenge_; }

 private:
  friend class UdpTransport;

  struct Outbound {
    std::uint32_t reliable = 0, sent = 0, unreliable = 0;
  };
  struct Held {
    Command command;
    Buffer payload;
  };
  struct Inbound {
    std::uint32_t next = 1;
    std::map<std::uint32_t, Held> held;
    double gap_since = 0;
    std::int64_t reliable = -1, unreliable = -1;
  };
  struct Sent {
    OutgoingCommand command;
    double first, last;
    int tries = 0, passed = 0;
    std::uint64_t order;
    bool spare = false;
  };
  using SentList = std::list<Sent>;  // sorted by last send time
  struct Assembly {
    Buffer data;
    std::vector<bool> got;
    std::uint32_t missing;
  };

  Inbound& inbound(std::uint8_t channel) {
    const auto [it, fresh] = inbound_.try_emplace(channel);
    if (fresh && channel == 255) it->second.next = 2;  // connecting used the first number
    return it->second;
  }

  // Receiving
  void accept(const Command& c) {
    switch (c.type) {
      case CommandType::unreliable: {
        // Drops stale packets, whether or not the client restarts the unreliable counter after
        // each reliable command.
        Inbound& in = inbound(c.channel);
        if (c.sequence < in.reliable ||
            (c.sequence == in.reliable && c.unreliable_sequence <= in.unreliable)) {
          return;
        }
        in.reliable = c.sequence;
        in.unreliable = c.unreliable_sequence;
        return deliver(c.channel, false, c.payload);
      }
      case CommandType::unsequenced:
        return deliver(c.channel, false, c.payload);
      case CommandType::reliable_unsequenced:
      case CommandType::fragment_unsequenced: {
        const std::uint64_t key = std::uint64_t{c.channel} << 32 | c.sequence;
        if (!seen_.insert(key).second) return;
        seen_order_.push_back(key);
        if (seen_order_.size() > 4096) {
          seen_.erase(seen_order_.front());
          seen_order_.pop_front();
        }
        return process(c);
      }
      default:
        break;
    }
    if (!c.wants_ack()) return process(c);
    Inbound& in = inbound(c.channel);
    if (c.sequence < in.next || c.sequence > in.next + kMaxAhead) return;
    if (c.sequence == in.next && in.held.empty()) {
      ++in.next;
      return process(c);
    }
    const auto [it, fresh] = in.held.try_emplace(c.sequence);
    if (!fresh) return;
    it->second = {c, Buffer(c.payload.begin(), c.payload.end())};
    release(in);
  }
  void release(Inbound& in) {
    for (auto it = in.held.find(in.next); it != in.held.end() && !dead_;
         it = in.held.find(in.next)) {
      auto node = in.held.extract(it);
      ++in.next;
      Held& h = node.mapped();
      h.command.payload = h.payload;
      process(h.command);
    }
    if (in.held.empty()) {
      in.gap_since = 0;
    } else if (!in.gap_since) {
      in.gap_since = net_.clock();
    }
  }
  void process(const Command& c) {
    switch (c.type) {
      case CommandType::disconnect:
        return drop("disconnected");
      case CommandType::reliable:
      case CommandType::reliable_unsequenced:
        return deliver(c.channel, true, c.payload);
      case CommandType::fragment:
      case CommandType::fragment_unsequenced:
        return assemble(c);
      default:
        return;  // ping and server time: the acknowledgement is the answer
    }
  }
  void assemble(const Command& c) {
    const Fragment& f = c.fragment;
    const auto key = std::make_tuple(c.type, c.channel, f.start);
    auto it = assemblies_.find(key);
    if (it == assemblies_.end()) {
      if (f.total > kMaxMessage || f.count < 1 || f.count > kMaxFragments ||
          assemblies_.size() >= 32) {
        kLog.info("peer {}: fragment set rejected ({} bytes)", id(), f.total);
        return;
      }
      it = assemblies_.emplace(key, Assembly{Buffer(f.total), std::vector<bool>(f.count), f.count})
               .first;
    }
    Assembly& a = it->second;
    if (f.index >= a.got.size() || a.got[f.index] ||
        std::size_t{f.offset} + c.payload.size() > a.data.size()) {
      return;
    }
    std::ranges::copy(c.payload, a.data.begin() + f.offset);
    a.got[f.index] = true;
    if (--a.missing) return;
    const Buffer whole = std::move(a.data);
    assemblies_.erase(it);
    deliver(c.channel, true, whole);
  }
  void deliver(std::uint8_t channel, bool reliable, Bytes payload) {
    net_.listener_.on_message(shared_from_this(), channel, reliable, payload);
  }

  // Sending
  void pump() {
    if (dead_) return;
    while (!queue_.empty() && static_cast<double>(unacked_.size()) < window_ && burst_ < kBurst) {
      ++burst_;
      OutgoingCommand c = std::move(queue_.front());
      queue_.pop_front();
      Outbound& out = outbound_[c.channel];
      out.sent = std::max(out.sent, c.sequence);
      track(c);
      put(std::move(c));
    }
  }
  static std::uint64_t key(std::uint8_t channel, std::uint32_t sequence) {
    return std::uint64_t{channel} << 32 | sequence;
  }
  void track(const OutgoingCommand& c) {
    const double now = net_.clock();
    unacked_.push_back({c, now, now, 0, 0, ++order_, false});
    index_[key(c.channel, c.sequence)] = std::prev(unacked_.end());
  }
  void again(SentList::iterator it, double now) {
    it->last = now;
    it->passed = 0;
    ++it->tries;
    it->order = ++order_;
    unacked_.splice(unacked_.end(), unacked_, it);
    ++resent_;
    put(it->command);
  }
  /// Acknowledgement timeout: the round trip plus a margin for its variation.
  double patience(int tries) const {
    const double t = rtt_ ? std::max(kResendMin, rtt_ + std::max(50.0, jitter_ * 4)) : kResend;
    return std::min(kResendMax, t * (1 << std::min(tries, 3)));
  }
  void acknowledged(std::uint8_t channel, std::uint32_t sequence,
                    std::optional<std::uint32_t> sent_time) {
    const auto found = index_.find(key(channel, sequence));
    if (found == index_.end()) return;
    const Sent sent = std::move(*found->second);
    unacked_.erase(found->second);
    index_.erase(found);
    const double now = net_.clock();
    // The game echoes the server's send time, so retransmitted commands are measured correctly.
    if (sent_time) {
      const double trip = std::max(1.0, std::floor(now) - *sent_time);
      if (trip < 5000 && *sent_time <= now) {
        if (!rtt_) {
          rtt_ = trip;
          jitter_ = trip / 2;
        } else {
          jitter_ += (std::abs(trip - rtt_) - jitter_) / 4;
          rtt_ += (trip - rtt_) / 8;
        }
      }
    }
    if (window_ < kWindowMax &&
        (!queue_.empty() || static_cast<double>(unacked_.size()) > window_ / 2)) {
      ++window_;
    }
    if (sent.tries && sent_time != static_cast<std::uint32_t>(sent.last)) return;
    for (auto it = unacked_.begin(); it != unacked_.end() && it->order < sent.order;) {
      const auto current = it++;
      if (++current->passed >= kOvertaken && now - current->last > rtt_ / 2) {
        again(current, now);
        slow_down(now);
      }
    }
  }
  void slow_down(double now) {
    lossy_ = now;
    if (now - slowed_ < std::max(50.0, rtt_)) return;
    slowed_ = now;
    window_ = std::max(kWindowMin, std::floor(window_ * 0.75));
  }
  void put(OutgoingCommand c) {
    if (dead_) return;
    out_.push_back(std::move(c));
    if (waiting_) return;
    waiting_ = true;
    net_.waiting_.push_back(std::static_pointer_cast<UdpPeer>(shared_from_this()));
    net_.queue_flush();
  }

  UdpTransport& net_;
  std::uint32_t challenge_;
  Endpoint endpoint_;
  std::uint64_t key_;
  bool checksum_, quiet_ = false, waiting_ = false;
  double since_, last_seen_, flushed_ = -1000, slowed_ = 0, lossy_ = -kSpareFor;
  double rtt_ = 0, jitter_ = 0, window_ = kWindow;
  int burst_ = 0;
  std::uint64_t order_ = 0, resent_ = 0;
  std::map<std::uint8_t, Inbound> inbound_;
  std::unordered_map<std::uint8_t, Outbound> outbound_;
  std::deque<OutgoingCommand> queue_;
  std::vector<OutgoingCommand> out_;
  SentList unacked_;
  std::unordered_map<std::uint64_t, SentList::iterator> index_;
  std::map<std::tuple<CommandType, std::uint8_t, std::uint32_t>, Assembly> assemblies_;
  std::unordered_set<std::uint64_t> seen_;
  std::deque<std::uint64_t> seen_order_;
};

UdpTransport::UdpTransport(asio::io_context& io, UdpOptions options, TransportListener& listener)
    : io_(io),
      options_(std::move(options)),
      listener_(listener),
      socket_(io),
      tick_timer_(io),
      flush_timer_(io),
      out_(std::make_unique<SendQueue>(socket_)) {}
UdpTransport::~UdpTransport() = default;

double UdpTransport::clock() const {
  return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - started_)
      .count();
}

void UdpTransport::start() {
  const Endpoint at(asio::ip::make_address_v4(options_.host), options_.port);
  socket_.open(udp::v4());
  boost::system::error_code ignored;
  socket_.set_option(asio::socket_base::receive_buffer_size(4 << 20), ignored);
  socket_.set_option(asio::socket_base::send_buffer_size(4 << 20), ignored);
  socket_.bind(at);
  socket_.non_blocking(true);
  port_ = socket_.local_endpoint().port();
  wait_for_data();
  wait_for_tick();
}

void UdpTransport::stop() {
  if (stopped_) return;
  flush_all(true);
  stopped_ = true;
  tick_timer_.cancel();
  flush_timer_.cancel();
  boost::system::error_code ignored;
  socket_.close(ignored);
}

void UdpTransport::wait_for_data() {
  socket_.async_wait(udp::socket::wait_read, [this](const boost::system::error_code& error) {
    if (error || stopped_) return;
    receive_ready();
    wait_for_data();
  });
}

void UdpTransport::receive_ready() {
#ifdef __linux__
  constexpr std::size_t kBatch = 32, kSize = 2048;
  static thread_local std::array<std::array<std::uint8_t, kSize>, kBatch> buffers;
  std::array<iovec, kBatch> data;
  std::array<sockaddr_in, kBatch> from;
  std::array<mmsghdr, kBatch> messages{};
  for (int round = 0; round < 8; ++round) {
    for (std::size_t i = 0; i < kBatch; ++i) {
      data[i] = {buffers[i].data(), kSize};
      messages[i] = {};
      messages[i].msg_hdr.msg_name = &from[i];
      messages[i].msg_hdr.msg_namelen = sizeof from[i];
      messages[i].msg_hdr.msg_iov = &data[i];
      messages[i].msg_hdr.msg_iovlen = 1;
    }
    const int n =
        ::recvmmsg(socket_.native_handle(), messages.data(), kBatch, MSG_DONTWAIT, nullptr);
    if (n <= 0) return;
    for (int i = 0; i < n; ++i) {
      const auto at = static_cast<std::size_t>(i);
      const Endpoint sender(asio::ip::address_v4(ntohl(from[at].sin_addr.s_addr)),
                            ntohs(from[at].sin_port));
      receive({buffers[at].data(), messages[at].msg_len}, sender);
    }
    if (n < static_cast<int>(kBatch)) return;
  }
#else
  std::array<std::uint8_t, 2048> buffer;
  Endpoint from;
  boost::system::error_code error;
  for (int i = 0; i < 256; ++i) {
    const std::size_t n = socket_.receive_from(asio::buffer(buffer), from, 0, error);
    if (error) return;
    receive({buffer.data(), n}, from);
  }
#endif
}

void UdpTransport::receive(Bytes data, const Endpoint& from) {
  // The region latency probe: twelve filler bytes and a counter, echoed unchanged.
  if (data.size() == 13 && std::ranges::all_of(data.first(12), [](auto b) { return b == 0x7d; })) {
    boost::system::error_code ignored;
    socket_.send_to(asio::buffer(data.data(), data.size()), from, 0, ignored);
    return;
  }
  if (!Datagram::parse(data, incoming_)) {
    if (++malformed_logged_ <= 5) kLog.info("dropped malformed datagram: {} bytes", data.size());
    return;
  }
  const std::uint64_t key = key_of(from);
  const auto it = peers_.find(key);
  PeerPtr peer = it == peers_.end() ? nullptr : it->second;
  for (const Command& c : incoming_.commands) {
    if (c.type == CommandType::connect) peer = connect(c, from, key, peer);
  }
  if (peer) peer->receive(incoming_);
}

UdpTransport::PeerPtr UdpTransport::connect(const Command& c, const Endpoint& from,
                                            std::uint64_t key, PeerPtr old) {
  if (old && old->challenge() == incoming_.challenge) {
    old->welcome(c, incoming_.timestamp, false);
    return old;
  }
  if (old) old->drop("replaced by a new connection");
  if (peers_.size() >= options_.max_peers) {
    kLog.info("peer limit reached");
    return nullptr;
  }
  std::string address = from.address().to_string();
  if (from.address().is_loopback()) address.clear();
  if (!limits::take(options_.data_dir, address)) return nullptr;
  const std::uint16_t id = next_id_;
  next_id_ = id >= 65000 ? 1 : static_cast<std::uint16_t>(id + 1);
  auto peer = std::make_shared<UdpPeer>(*this, id, incoming_.challenge, from, key,
                                        incoming_.checksum, clock());
  peer->ip = address;
  peers_[key] = peer;
  kLog.info("peer {} connected", id);
  peer->welcome(c, incoming_.timestamp, true);
  return peer;
}

void UdpTransport::wait_for_tick() {
  tick_timer_.expires_after(kTick);
  tick_timer_.async_wait([this](const boost::system::error_code& error) {
    if (error || stopped_) return;
    tick();
    wait_for_tick();
  });
}

void UdpTransport::tick() {
  const double now = clock();
  std::vector<PeerPtr> all;
  all.reserve(peers_.size());
  for (const auto& [key, peer] : peers_) all.push_back(peer);
  for (const PeerPtr& peer : all) {
    if (!peer->dead()) peer->tick(now);
  }
}

// Commands wait until all datagrams that have arrived are handled, a fraction of a millisecond.
// If a datagram went to this player less than gather_ms ago, they wait for the rest of that time.
// A full room thus takes at most 250 datagrams a second per player instead of thousands.
void UdpTransport::queue_flush() {
  if (flush_posted_ || stopped_) return;
  flush_posted_ = true;
  asio::post(io_, [this] {
    flush_posted_ = false;
    if (!stopped_) flush_all(false);
  });
}

void UdpTransport::flush_all(bool everything) {
  if (stopped_) return;
  const double now = clock();
  double wait = 0;
  std::vector<PeerPtr> list;
  list.swap(waiting_);
  for (PeerPtr& peer : list) {
    if (peer->dead()) continue;
    const double left = everything ? 0 : peer->due(now);
    if (left > 0.5) {
      wait = wait ? std::min(wait, left) : left;
      waiting_.push_back(std::move(peer));
    } else {
      flush(*peer, now);
    }
  }
  out_->send();
  if (wait && !flush_timed_) {
    flush_timed_ = true;
    flush_timer_.expires_after(std::chrono::microseconds(static_cast<int>(wait * 1000)));
    flush_timer_.async_wait([this](const boost::system::error_code& error) {
      flush_timed_ = false;
      if (!error) flush_all(false);
    });
  }
}

void UdpTransport::flush(UdpPeer& peer, double now) {
  std::vector<OutgoingCommand> list;
  list.swap(peer.out_);
  peer.waiting_ = false;
  peer.flushed_ = now;
  const std::size_t head = peer.checksum_ ? kChecksumHeaderSize : kHeaderSize;
  for (std::size_t from = 0; from < list.size();) {
    std::uint8_t* const start = out_->next();
    std::uint8_t* at = start + head;
    std::size_t to = from;
    while (to < list.size() && to - from < 255 &&
           (to == from || static_cast<std::size_t>(at - start) + list[to].size() <= kMtu)) {
      at = list[to++].write(at);
    }
    const auto size = static_cast<std::size_t>(at - start);
    write_header({start, size}, static_cast<std::uint8_t>(to - from),
                 static_cast<std::uint32_t>(now), peer.challenge_, peer.checksum_);
    out_->commit(size, peer.endpoint_);
    from = to;
  }
  list.clear();
  if (peer.out_.empty()) peer.out_.swap(list);  // reuse the allocation
  peer.burst_ = 0;
  if (!peer.queue_.empty()) peer.pump();
}

}  // namespace nebula::photon
