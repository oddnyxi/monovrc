// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <boost/asio/co_spawn.hpp>
#include <boost/asio/io_context.hpp>
#include <boost/asio/thread_pool.hpp>
#include <boost/asio/use_awaitable.hpp>
#include <functional>
#include <optional>
#include <string>
#include <string_view>

#include "api/content.h"
#include "api/http.h"
#include "api/pipeline.h"
#include "api/views.h"
#include "photon/directory.h"
#include "store/store.h"

namespace nebula::api {

/// Shared state of all routes: the records, presence, and notifications.
class Context {
 public:
  Context(boost::asio::io_context& io, const Config& config, Store& store);

  const Config& config;
  Store& store;
  StringMap<Presence> presence;
  ContentLibrary content;
  Views views;
  Pipeline pipeline;
  const std::string bot_key;
  /// Shared with the auth plugin of the Photon server.
  const std::string pass_secret;
  /// Sends an admin into a player's world (GameServer::visit). `act` runs on the API thread.
  std::function<void(IdentityPtr who, std::string target, std::string warp,
                     std::function<void()> act, std::string dismissal,
                     std::vector<Buffer> voice)>
      visit;

  /// Runs slow work (hashing, big files) off the API thread.
  template <class F>
  Task<std::invoke_result_t<F>> in_background(F work) {
    co_return co_await boost::asio::co_spawn(
        pool_,
        [work = std::move(work)]() mutable -> Task<std::invoke_result_t<F>> { co_return work(); },
        boost::asio::use_awaitable);
  }

  /// Signs a user in and sets the cookies on the response. `password` is what they signed in with;
  /// a device key is tied to the session.
  void start_session(const Request& r, Response& response, const User& u,
                     std::string_view password = {});
  Session* session(std::string_view token);
  /// The user behind a session token, or null.
  User* user_of(std::string_view token);
  static std::string token_of(const Request& r);
  void end_sessions(const std::string& user, std::string_view except_token = {});
  /// Records which game version a user plays, for the Photon server.
  void note_game(std::string_view token, std::string_view version);
  /// Accepts a name with a password or a device key. Null if they do not match.
  Task<User*> check_credentials(std::string name, std::string password);
  /// Hashes in the background.
  Task<std::pair<std::string, std::string>> new_password(std::string password);

  User& user(std::string_view id) const;
  static std::string banned_text(const User& u);
  /// Whether this is a bot whose owner is no longer staff.
  bool bot_stopped(const User& u) const;
  const Group* group_of(const User& u) const;
  IdentityPtr identity(std::string_view user_id, std::string_view token);

  /// Marks a user as active. If `location` is unset, the previous one is kept.
  void set_presence(const User& u, const std::optional<std::string>& location, bool website);
  void go_offline(const std::string& user);
  void sweep_presence();
  std::size_t players() const;

  json notify(const User& from, const User& to, std::string_view type, std::string_view message,
              const json& details);
  static json view(const Notification& n);
  void tell_friends(const User& u, std::string_view type, const json& content);
  /// Notifies a user and their friends of a profile change. Returns the updated own profile.
  json profile_changed(const User& u);

  /// The part of a list selected by the `offset` and `n` parameters.
  template <class List, class View>
  static json page(const List& list, const Query& q, View&& view) {
    const auto [from, count] = page_range(q);
    json out = json::array();
    std::size_t i = 0;
    for (const auto& x : list) {
      if (i++ < from) continue;
      if (out.size() == count) break;
      out.push_back(view(x));
    }
    return out;
  }

 private:
  static std::pair<std::size_t, std::size_t> page_range(const Query& q);
  json friend_event(const User& u) const;
  boost::asio::thread_pool pool_{2};
};

// Each is defined in its own file in routes/.
void add_auth_routes(Router& router, Context& context);
void add_content_routes(Router& router, Context& context);
void add_device_routes(Router& router, Context& context);
void add_favorite_routes(Router& router, Context& context);
void add_file_routes(Router& router, Context& context);
void add_friend_routes(Router& router, Context& context);
void add_group_routes(Router& router, Context& context);
void add_instance_routes(Router& router, Context& context);
void add_moderation_routes(Router& router, Context& context);
void add_system_routes(Router& router, Context& context);
void add_user_routes(Router& router, Context& context);

}  // namespace nebula::api
