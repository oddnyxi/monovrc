// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <boost/asio/io_context.hpp>
#include <boost/asio/ip/tcp.hpp>
#include <boost/asio/steady_timer.hpp>
#include <memory>
#include <string>
#include <vector>

#include "api/context.h"
#include "api/website.h"

namespace nebula::api {

/// The HTTP server: connections, sign-in checks, the website, and notification websockets.
class ApiServer {
 public:
  ApiServer(boost::asio::io_context& io, const Config& config, Store& store);
  ~ApiServer();

  void start();
  void stop();
  Context& context() { return context_; }

 private:
  class Connection;
  Task<void> accept();
  Task<void> housekeeping();
  /// Handles a request and always returns a response. `label` is for the log.
  Task<Response> respond(Request& r, std::string& label);
  Task<Response> call_api(Request& r, std::string& label);
  Response local(Request& r);
  void add_common_headers(const Request& r, Response& response) const;

  boost::asio::io_context& io_;
  const Config& config_;
  Context context_;
  Router router_;
  Website website_;
  const std::string admin_secret_;
  boost::asio::ip::tcp::acceptor acceptor_;
  boost::asio::steady_timer timer_;
  bool stopped_ = false;
};

}  // namespace nebula::api
