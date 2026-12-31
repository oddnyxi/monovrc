// SPDX-License-Identifier: GPL-3.0-only
#include "api/pipeline.h"

#include <algorithm>
#include <boost/asio/redirect_error.hpp>
#include <boost/asio/use_awaitable.hpp>

#include "base/crypto.h"
#include "base/text.h"

namespace nebula::api {
namespace {

constexpr auto kPollFor = std::chrono::seconds(25);
constexpr std::size_t kKeep = 60;
constexpr std::int64_t kForgetMs = 120'000;
constexpr std::size_t kMaxPolls = 4;

// The content is a JSON string inside the JSON message, as the game expects.
std::shared_ptr<const std::string> wrap(std::string_view type, const json& content) {
  const auto text = [](const json& v) {
    return v.dump(-1, ' ', false, json::error_handler_t::replace);
  };
  return std::make_shared<const std::string>(text({{"type", type}, {"content", text(content)}}));
}

}  // namespace

Pipeline::Pipeline(boost::asio::io_context& io) : io_(io), boot_(random_hex(4)) {}

void Pipeline::add(const std::string& user, std::shared_ptr<LiveConnection> c) {
  connections_[user].push_back(std::move(c));
}
void Pipeline::remove(const std::string& user, const LiveConnection* c) {
  const auto it = connections_.find(user);
  if (it == connections_.end()) return;
  std::erase_if(it->second, [&](const auto& x) { return x.get() == c; });
  if (it->second.empty()) connections_.erase(it);
}
void Pipeline::close_user(const std::string& user) {
  const auto it = connections_.find(user);
  if (it == connections_.end()) return;
  for (const auto& c : std::vector(it->second)) c->close();
}
void Pipeline::close_all() {
  for (const auto& [user, list] : connections_) {
    for (const auto& c : list) c->close();
  }
  connections_.clear();
  for (const auto& [user, box] : mailboxes_) {
    for (const auto& t : box->waiting) t->cancel();
  }
}

bool Pipeline::in_game(std::string_view user) const {
  const auto it = connections_.find(user);
  return it != connections_.end() &&
         std::ranges::any_of(it->second, [](const auto& c) { return !c->website; });
}

void Pipeline::send(std::string_view user, std::string_view type, const json& content) {
  post(user, type, content);
  const auto it = connections_.find(user);
  if (it == connections_.end()) return;
  const auto text = wrap(type, content);
  for (const auto& c : it->second) c->send(text);
}
void Pipeline::send_to_website(std::string_view user, std::string_view type, const json& content) {
  const auto it = connections_.find(user);
  if (it == connections_.end()) return;
  const auto text = wrap(type, content);
  for (const auto& c : it->second) {
    if (c->website) c->send(text);
  }
}
void Pipeline::announce(std::string_view type, const json& content) {
  for (const auto& [user, box] : mailboxes_) post(user, type, content);
}

void Pipeline::post(std::string_view user, std::string_view type, const json& data) {
  const auto it = mailboxes_.find(user);
  if (it == mailboxes_.end()) return;
  Mailbox& box = *it->second;
  box.events.push_back({++sequence_, std::string(type), data});
  if (box.events.size() > kKeep) box.events.pop_front();
  for (const auto& t : box.waiting) t->cancel();
}

Task<json> Pipeline::poll(std::string user, std::int64_t since, std::string boot) {
  auto& slot = mailboxes_[user];
  if (!slot) slot = std::make_shared<Mailbox>();
  const auto box = slot;
  box->seen = now_ms();
  if (boot != boot_) since = -1;
  const auto news = [&] {
    return std::ranges::any_of(box->events, [&](const Event& e) { return e.number > since; });
  };
  if (since >= 0 && !news() && box->waiting.size() < kMaxPolls) {
    const auto timer = std::make_shared<boost::asio::steady_timer>(io_, kPollFor);
    box->waiting.push_back(timer);
    boost::system::error_code cancelled;
    co_await timer->async_wait(boost::asio::redirect_error(boost::asio::use_awaitable, cancelled));
    std::erase(box->waiting, timer);
    box->seen = now_ms();
  }
  json events = json::array();
  for (const Event& e : box->events) {
    if (since >= 0 && e.number > since) {
      events.push_back({{"seq", e.number}, {"type", e.type}, {"data", e.data}});
    }
  }
  co_return json{{"boot", boot_}, {"seq", sequence_}, {"events", std::move(events)}};
}

void Pipeline::sweep() {
  const std::int64_t now = now_ms();
  std::erase_if(mailboxes_, [&](const auto& entry) {
    return entry.second->waiting.empty() && now - entry.second->seen > kForgetMs;
  });
}

}  // namespace nebula::api
