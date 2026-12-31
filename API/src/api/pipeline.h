// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <boost/asio/io_context.hpp>
#include <boost/asio/steady_timer.hpp>
#include <cstdint>
#include <deque>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

#include "api/http.h"
#include "store/store.h"

namespace nebula::api {

/// One websocket. Created by the HTTP server; the pipeline only sends to it and closes it.
class LiveConnection {
 public:
  virtual ~LiveConnection() = default;
  virtual void send(std::shared_ptr<const std::string> text) = 0;
  virtual void close() = 0;
  bool website = false;  // false: the game or a bot
};

/// The live connections that carry notifications: websockets for the game and the website, and long
/// polling for the client mod.
class Pipeline {
 public:
  explicit Pipeline(boost::asio::io_context& io);

  void add(const std::string& user, std::shared_ptr<LiveConnection> c);
  void remove(const std::string& user, const LiveConnection* c);
  void close_user(const std::string& user);
  void close_all();

  bool connected(std::string_view user) const { return connections_.contains(user); }
  bool in_game(std::string_view user) const;

  void send(std::string_view user, std::string_view type, const json& content);
  /// Sends only to open website tabs. The game keeps its own count of these.
  void send_to_website(std::string_view user, std::string_view type, const json& content);
  /// Sends to every user who is long polling.
  void announce(std::string_view type, const json& content);

  /// Long polling: returns as soon as something newer than `since` happens, or after a timeout.
  Task<json> poll(std::string user, std::int64_t since, std::string boot);
  void sweep();

 private:
  struct Event {
    std::int64_t number;
    std::string type;
    json data;
  };
  struct Mailbox {
    std::deque<Event> events;
    std::vector<std::shared_ptr<boost::asio::steady_timer>> waiting;
    std::int64_t seen = 0;
  };
  void post(std::string_view user, std::string_view type, const json& data);

  boost::asio::io_context& io_;
  StringMap<std::vector<std::shared_ptr<LiveConnection>>> connections_;
  StringMap<std::shared_ptr<Mailbox>> mailboxes_;
  std::string boot_;  // identifies this run; the sequence restarts with the server
  std::int64_t sequence_ = 0;
};

}  // namespace nebula::api
