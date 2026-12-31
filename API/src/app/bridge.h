// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <boost/asio/io_context.hpp>
#include <boost/asio/post.hpp>

#include "api/context.h"
#include "photon/directory.h"

namespace nebula {

/// Lets the Photon thread look up identities on the API thread.
class ApiDirectory final : public Directory {
 public:
  ApiDirectory(boost::asio::io_context& api, boost::asio::io_context& photon, api::Context& context)
      : api_(api), photon_(photon), context_(context) {}

  void look_up(const std::string& user_id, const std::string& token, Callback done) override {
    boost::asio::post(api_, [this, user_id, token, done = std::move(done)]() mutable {
      IdentityPtr who = context_.identity(user_id, token);
      boost::asio::post(photon_, [done = std::move(done), who = std::move(who)] { done(who); });
    });
  }

 private:
  boost::asio::io_context& api_;
  boost::asio::io_context& photon_;
  api::Context& context_;
};

}  // namespace nebula
