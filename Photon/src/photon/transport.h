// SPDX-License-Identifier: GPL-3.0-only
// The interface between the game server and its transports. PC games connect over reliable UDP, the
// Quest and Android client over WebSocket; the game server treats both the same.
#pragma once

#include <cstdint>
#include <memory>
#include <string>
#include <string_view>

#include "base/bytes.h"

namespace nebula::photon {

class Client;

struct SendOptions {
  std::uint8_t channel = 0;
  bool reliable = true;
};

/// One connection. Used only on the Photon thread.
class Peer : public std::enable_shared_from_this<Peer> {
 public:
  Peer(const Peer&) = delete;
  Peer& operator=(const Peer&) = delete;
  virtual ~Peer() = default;

  virtual void send(const SharedBuffer& message, SendOptions options) = 0;
  virtual void drop(std::string_view reason) = 0;

  std::uint32_t id() const { return id_; }
  bool dead() const { return dead_; }

  /// The game server's state for this connection.
  std::shared_ptr<Client> client;
  /// Counted against the connection limit. Empty: not counted.
  std::string ip;

 protected:
  explicit Peer(std::uint32_t id) : id_(id) {}
  bool dead_ = false;

 private:
  std::uint32_t id_;
};

class TransportListener {
 public:
  virtual void on_message(const std::shared_ptr<Peer>& peer, std::uint8_t channel, bool reliable,
                          Bytes message) = 0;
  virtual void on_drop(const std::shared_ptr<Peer>& peer) = 0;

 protected:
  ~TransportListener() = default;
};

}  // namespace nebula::photon
