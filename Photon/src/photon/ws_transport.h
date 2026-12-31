// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <boost/asio/io_context.hpp>
#include <boost/asio/ip/tcp.hpp>
#include <filesystem>
#include <map>
#include <string>
#include <vector>

#include "photon/transport.h"

namespace nebula::photon {

struct WsOptions {
  std::string host = "127.0.0.1";
  std::vector<std::uint16_t> ports;
  std::size_t max_peers = 500;
  std::filesystem::path data_dir{};
};

/// Photon over WebSocket, as used by the Quest and Android client.
///
/// One binary frame holds one or more Photon messages, bare or each behind Photon's TCP header:
/// 0xFB, the length including these seven bytes, two zeros. Answers use the client's framing.
class WsTransport {
 public:
  WsTransport(boost::asio::io_context& io, WsOptions options, TransportListener& listener);
  ~WsTransport();

  /// Listens on every configured port. A port that is taken is reported and skipped.
  void start();
  void stop();

 private:
  class WsPeer;
  using Acceptor = boost::asio::ip::tcp::acceptor;

  void accept(Acceptor& acceptor);

  boost::asio::io_context& io_;
  WsOptions options_;
  TransportListener& listener_;
  std::vector<std::unique_ptr<Acceptor>> acceptors_;
  std::map<std::uint32_t, std::shared_ptr<WsPeer>> peers_;
  std::uint32_t next_id_ = 100001;  // apart from UDP peer ids, so that logs are unambiguous
  bool stopped_ = false;
};

}  // namespace nebula::photon
