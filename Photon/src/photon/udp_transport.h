// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <boost/asio/io_context.hpp>
#include <boost/asio/ip/udp.hpp>
#include <boost/asio/steady_timer.hpp>
#include <chrono>
#include <filesystem>
#include <list>
#include <map>
#include <set>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

#include "base/log.h"
#include "photon/transport.h"
#include "photon/wire.h"

namespace nebula::photon {

struct UdpOptions {
  std::string host = "127.0.0.1";
  std::uint16_t port = 5055;
  int peer_timeout_ms = 35000;
  std::size_t max_peers = 500;
  /// Commands for one player within this time share a datagram. 0 sends each batch at once.
  double gather_ms = 4;
  std::filesystem::path data_dir{};
};

/// Reliable UDP: connect and verify, acknowledgements, in-order delivery, retransmission,
/// fragments and timeouts. Started from Segually/photon-server (PhotonServer.cs), GPL-3.0.
class UdpTransport {
 public:
  UdpTransport(boost::asio::io_context& io, UdpOptions options, TransportListener& listener);
  ~UdpTransport();

  void start();
  void stop();
  std::uint16_t port() const { return port_; }
  /// Milliseconds since the server started: the clock games synchronise with.
  std::uint32_t now() const { return static_cast<std::uint32_t>(clock()); }

 private:
  class UdpPeer;
  class SendQueue;
  using PeerPtr = std::shared_ptr<UdpPeer>;
  using Endpoint = boost::asio::ip::udp::endpoint;

  double clock() const;
  void wait_for_data();
  void receive_ready();
  void receive(Bytes data, const Endpoint& from);
  PeerPtr connect(const Command& c, const Endpoint& from, std::uint64_t key, PeerPtr old);
  void wait_for_tick();
  void tick();
  void queue_flush();
  void flush_all(bool everything);
  void flush(UdpPeer& peer, double now);

  boost::asio::io_context& io_;
  UdpOptions options_;
  TransportListener& listener_;
  boost::asio::ip::udp::socket socket_;
  boost::asio::steady_timer tick_timer_, flush_timer_;
  std::chrono::steady_clock::time_point started_ = std::chrono::steady_clock::now();
  std::uint16_t port_ = 0;
  std::unordered_map<std::uint64_t, PeerPtr> peers_;
  std::vector<PeerPtr> waiting_;  // peers with queued output
  std::unique_ptr<SendQueue> out_;
  Datagram incoming_;  // reused
  std::uint16_t next_id_ = 1;
  bool flush_posted_ = false, flush_timed_ = false, stopped_ = false;
  int malformed_logged_ = 0;
};

}  // namespace nebula::photon
