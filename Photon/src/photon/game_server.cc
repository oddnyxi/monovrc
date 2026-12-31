// SPDX-License-Identifier: GPL-3.0-only
// Connections: setup, encryption, sign-in and dispatch of operations.
#include "photon/game_server.h"

#include <algorithm>
#include <format>
#include <utility>

#include "base/crypto.h"
#include "base/limits.h"
#include "base/log.h"
#include "base/text.h"
#include "photon/plugin_bridge.h"
#include "photon/protocol16.h"
#include "photon/staff.h"

namespace nebula::photon {
namespace {

constexpr Log kLog{"photon"};
constexpr std::size_t kMaxInbox = 5000, kMaxInboxBytes = 8 << 20;
constexpr std::size_t kTokenLength = 48;

struct Credentials {
  std::string user, token;
};

/// Splits "token=...&user=...".
Credentials parse_credentials(std::string_view s) {
  if (s.starts_with('?')) s.remove_prefix(1);
  Credentials c;
  for (const std::string_view pair : split(s, '&')) {
    const auto at = pair.find('=');
    if (at == std::string_view::npos) continue;
    const std::string_view key = pair.substr(0, at);
    std::string value = url_decode(pair.substr(at + 1), true);
    if (key == "user" || key == "userId" || key == "userid") {
      if (c.user.empty()) c.user = std::move(value);
    } else if (key == "token" || key == "authToken" || key == "auth") {
      if (c.token.empty()) c.token = std::move(value);
    }
  }
  return c;
}

}  // namespace

const SharedBuffer& SharedMessage::for_client(const Client& c) {
  if (!c.old_protocol) return current_;
  if (!older_) older_ = share(to_v16(*current_));
  return older_;
}

GameServer::GameServer(boost::asio::io_context& io, const Config& config, Directory& directory,
                       std::span<const PluginEntry> plugins)
    : io_(io),
      config_(config),
      directory_(directory),
      versions_(config.game_versions),
      guard_(config.guard),
      udp_(io,
           {config.host, config.photon_port, config.peer_timeout_ms,
            static_cast<std::size_t>(config.photon_max_peers), config.photon_gather_ms,
            config.data_dir},
           *this),
      ws_(io,
          {config.host, config.photon_ws_ports, static_cast<std::size_t>(config.photon_max_peers),
           config.data_dir},
          *this),
      staff_(std::make_unique<Staff>(*this)),
      plugins_(std::make_unique<PluginBridge>(*this, plugins, config.plugins)),
      sweep_timer_(io),
      tick_timer_(io) {}
GameServer::~GameServer() = default;

void GameServer::start() {
  plugins_->start();
  udp_.start();
  ws_.start();
  const std::string& host =
      config_.photon_public_host.empty() ? config_.host : config_.photon_public_host;
  address_ = std::format("{}:{}", host, udp_.port());
  kLog.info("listening on {}:{} (UDP); sign-in check {}", config_.host, udp_.port(),
            config_.require_api_auth ? "on" : "OFF");
  sweep();
  tick();
}

void GameServer::stop() {
  if (stopped_) return;
  stopped_ = true;
  sweep_timer_.cancel();
  tick_timer_.cancel();
  plugins_->stop();
  udp_.stop();
  ws_.stop();
}

double GameServer::clock() const {
  return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - started_)
             .count() +
         1;
}

std::vector<GameServer::ClientPtr> GameServer::clients() const {
  std::vector<ClientPtr> out;
  for (const auto& weak : clients_) {
    if (auto c = weak.lock(); c && !c->peer.dead()) out.push_back(std::move(c));
  }
  return out;
}

void GameServer::after(std::chrono::milliseconds delay, std::function<void()> then) {
  auto timer = std::make_shared<boost::asio::steady_timer>(io_, delay);
  timer->async_wait([this, timer, then = std::move(then)](const boost::system::error_code& error) {
    if (!error && !stopped_) then();
  });
}

void GameServer::send(Client& c, SharedMessage& message, SendOptions options) {
  c.peer.send(message.for_client(c), options);
}
void GameServer::send(Client& c, Buffer message, SendOptions options) {
  SharedMessage shared(std::move(message));
  send(c, shared, options);
}
void GameServer::reply(Client& c, std::uint8_t channel, std::uint8_t op, std::int16_t result,
                       std::string_view debug) {
  if (result) kLog.info("peer {}: op {} refused, code {}", c.peer.id(), op, result);
  send(c, MessageBuilder::operation_response(op, result, debug).finish(), {channel, true});
}
void GameServer::broadcast(const Room& room, Buffer message, SendOptions options) {
  SharedMessage shared(std::move(message));
  for (const auto& a : room.present()) send(client_of(*a), shared, options);
}
void GameServer::dismiss(Client& c, std::string_view text) {
  Writer w;
  w.string(text);
  server_event(c, ev::kExecutiveMessage, w.data());
  after(std::chrono::milliseconds(500), [peer = c.peer.shared_from_this()] {
    if (!peer->dead()) peer->drop("was dismissed");
  });
}

void GameServer::on_message(const std::shared_ptr<Peer>& peer, std::uint8_t channel, bool reliable,
                            Bytes message) {
  if (!peer->client) {
    peer->client = std::make_shared<Client>(*peer);
    std::erase_if(clients_, [](const auto& c) { return c.expired(); });
    clients_.push_back(peer->client);
  }
  Client& c = *peer->client;
  // Sign-in waits for the API, so each connection's messages are handled strictly in order.
  if (c.busy) {
    c.inbox_bytes += message.size();
    if (c.inbox.size() > kMaxInbox || c.inbox_bytes > kMaxInboxBytes) {
      return peer->drop("sent too much while signing in");
    }
    c.inbox.push_back({channel, reliable, Buffer(message.begin(), message.end())});
    return;
  }
  handle(c, channel, reliable, message);
}

void GameServer::on_drop(const std::shared_ptr<Peer>& peer) {
  if (!peer->client) return;
  leave(*peer->client, true);
  plugins_->disconnect(*peer->client);
}

void GameServer::handle_waiting(Client& c) {
  c.busy = false;
  while (!c.inbox.empty() && !c.busy && !c.peer.dead()) {
    const Client::Waiting w = std::move(c.inbox.front());
    c.inbox.pop_front();
    c.inbox_bytes -= w.message.size();
    handle(c, w.channel, w.reliable, w.message);
  }
}

void GameServer::handle(Client& c, std::uint8_t channel, bool reliable, Bytes message) {
  try {
    if (message.size() < 2 || message[0] != kMagic) throw ProtocolError("not a Photon message");
    const auto type = static_cast<MessageType>(message[1] & 0x7f);
    if (type == MessageType::init) return initialise(c, channel, message);
    Buffer own;
    if (message[1] & kEncrypted) message = own = decrypt_message(c, message);
    if (c.old_protocol) message = own = to_v18(message);
    const Message m = Message::parse(message);
    if (type == MessageType::internal) return internal(c, channel, m);
    if (type == MessageType::operation) return operation(c, channel, reliable, m);
    throw ProtocolError("unexpected message type");
  } catch (const ProtocolError& e) {
    kLog.info("peer {}: message rejected ({})", c.peer.id(), e.what());
  }
}

Buffer GameServer::decrypt_message(Client& c, Bytes message) {
  const Bytes data = message.subspan(2);
  const auto rebuilt = [&](const Buffer& plain) {
    Buffer out{kMagic, static_cast<std::uint8_t>(message[1] & 0x7f)};
    append(out, plain);
    return out;
  };
  if (!c.key.empty()) {
    const auto plain = decrypt(c.cipher, c.key, data);
    if (!plain) throw ProtocolError("decryption failed");
    return rebuilt(*plain);
  }
  if (c.shared_secret.empty()) throw ProtocolError("encrypted before key exchange");
  // The first encrypted message shows which key derivation and cipher this client uses: the pair
  // that decrypts it to something that parses. It is kept for the rest of the connection.
  for (Buffer& key : key_candidates(c.shared_secret)) {
    for (const Cipher cipher : {Cipher::cbc, Cipher::gcm}) {
      const auto plain = decrypt(cipher, key, data);
      if (!plain) continue;
      Buffer out = rebuilt(*plain);
      try {
        Message::parse(c.old_protocol ? to_v18(out) : out);
      } catch (const ProtocolError&) {
        continue;
      }
      c.key = std::move(key);
      c.cipher = cipher;
      c.shared_secret.clear();
      return out;
    }
  }
  throw ProtocolError("decryption failed: no known key or cipher fits");
}

void GameServer::initialise(Client& c, std::uint8_t channel, Bytes message) {
  if (c.initialised) return;
  c.initialised = true;
  c.old_protocol = message.size() > 3 && message[2] == 1 && message[3] == 6;
  c.peer.send(share({kMagic, static_cast<std::uint8_t>(MessageType::init_response), 0}),
              {channel, true});
  kLog.info("peer {}: started{}", c.peer.id(), c.old_protocol ? ", older format" : "");

  // AuthenticateOnce: the client puts its token into its first message and waits for a response
  // it did not request.
  const std::string_view text = as_text(message);
  for (std::size_t at = 0, run = 0; at < text.size(); ++at) {
    run = is_hex(text.substr(at, 1)) ? run + 1 : 0;
    if (run < kTokenLength) continue;
    const auto it = sessions_.find(std::string(text.substr(at + 1 - kTokenLength, kTokenLength)));
    if (it == sessions_.end() || it->second->operation != op::kAuthenticateOnce) continue;
    c.session = it->second;
    if (!c.session->secret.empty()) c.key = c.session->secret;
    kLog.info("peer {}: signed in from its first message", c.peer.id());
    return authenticated(c, channel, *c.session, c.session->operation);
  }
}

void GameServer::internal(Client& c, std::uint8_t channel, const Message& m) {
  if (m.code == 0) {  // key exchange
    const Value* key = m.find(1);
    const auto exchange = KeyExchange::answer(key ? key->bytes().value_or(Bytes{}) : Bytes{});
    auto answer = MessageBuilder::internal_response(0);
    answer.add(1).bytes(exchange.public_key);
    send(c, answer.finish(), {channel, true});
    c.shared_secret = exchange.secret;
  } else if (m.code == 1) {  // ping: returns the client's time and the server's
    auto answer = MessageBuilder::internal_response(1);
    for (const auto& [code, value] : m.parameters) answer.add(code).raw(value.raw());
    answer.add(2).int_(static_cast<std::int32_t>(udp_.now()));
    send(c, answer.finish(), {channel, true});
  } else {
    throw ProtocolError("unknown internal operation");
  }
}

void GameServer::operation(Client& c, std::uint8_t channel, bool reliable, const Message& m) {
  switch (m.code) {
    case op::kAuthenticate:
    case op::kAuthenticateOnce:
      return authenticate(c, channel, m);
    case op::kGetRegions: {
      const std::vector<std::string> regions(kRegions.begin(), kRegions.end());
      const std::vector<std::string> addresses(kRegions.size(), address_);
      auto answer = MessageBuilder::operation_response(m.code, 0);
      answer.add(par::kRegion).strings(regions);
      answer.add(par::kAddress).strings(addresses);
      return send(c, answer.finish(), {channel, true});
    }
    default:
      break;
  }
  if (!c.session) return reply(c, channel, m.code, err::kDenied, "Not authenticated");
  switch (m.code) {
    case op::kJoinLobby: {
      reply(c, channel, m.code);
      auto list = MessageBuilder::event(ev::kGameList);
      write_game_list(list.add(par::kGameList), *c.session);
      return send(c, list.finish(), {channel, true});
    }
    case op::kLeaveLobby:
      return reply(c, channel, m.code);
    case op::kSettings:
      return;
    case op::kFindFriends:
      return find_friends(c, channel, m);
    case op::kCreate:
    case op::kJoin:
      return enter(c, channel, m);
    case op::kJoinRandom:
      return join_random(c, channel, m);
    case op::kRaiseEvent:
      return raise(c, m, reliable);
    case op::kSetProperties:
      return set_properties(c, channel, m);
    case op::kGetProperties:
      return get_properties(c, channel, m);
    case op::kChangeGroups:
      return change_groups(c, m);
    case op::kLeave: {
      reply(c, channel, m.code);
      const Value* inactive = m.find(par::kInactive);
      return leave(c, inactive && inactive->boolean().value_or(false));
    }
    default:
      return reply(c, channel, m.code, err::kInvalid, "Unknown operation");
  }
}

void GameServer::find_friends(Client& c, std::uint8_t channel, const Message& m) {
  std::unordered_map<std::string_view, std::string> where;
  const auto all = clients();
  for (const auto& other : all) {
    if (!other->session) continue;
    std::string& room = where[other->session->user_id];
    if (other->room) room = other->room->name;
  }
  const Value* wanted = m.find(1);
  std::vector<bool> online;
  std::vector<std::string> rooms;
  for (const auto id : wanted ? wanted->strings() : std::vector<std::string_view>{}) {
    const auto it = where.find(id);
    online.push_back(it != where.end());
    rooms.push_back(it == where.end() ? "" : it->second);
  }
  auto answer = MessageBuilder::operation_response(m.code, 0);
  answer.add(1).booleans(online);
  answer.add(2).strings(rooms);
  send(c, answer.finish(), {channel, true});
}

void GameServer::authenticated(Client& c, std::uint8_t channel, const Session& s,
                               std::uint8_t operation) {
  auto answer = MessageBuilder::operation_response(operation, 0);
  answer.add(par::kToken).string(s.token);
  answer.add(par::kUserId).string(s.user_id);
  answer.add(par::kAddress).string(address_);
  if (!s.secret.empty()) {
    // Always payload encryption, whatever was requested, so datagram encryption never turns on.
    answer.add(par::kEncryptionData).byte_dict(2).u8(0).byte(0).u8(1).bytes(s.secret);
  }
  send(c, answer.finish(), {channel, true});
}

void GameServer::authenticate(Client& c, std::uint8_t channel, const Message& m) {
  if (const auto token = m.string(par::kToken)) {
    if (const auto it = sessions_.find(std::string(*token)); it != sessions_.end()) {
      c.session = it->second;
      c.session->used = now_ms();
      return authenticated(c, channel, *c.session, m.code);
    }
  }
  Credentials given = parse_credentials(m.string(par::kAuthParams).value_or(""));
  if (given.user.empty()) given.user = m.string(par::kUserId).value_or("");

  auto finish = [this, peer = c.peer.shared_from_this(), channel, code = m.code, given,
                 app_version = std::string(m.string(par::kAppVersion).value_or("")),
                 encrypted = m.has(par::kEncryptionMode)](IdentityPtr who) {
    if (peer->dead()) return;
    Client& client = *peer->client;
    const auto refuse = [&](std::string_view why) {
      reply(client, channel, code, err::kAuthentication, why);
      handle_waiting(client);
    };
    if (who && who->refusal) return refuse(*who->refusal);
    if (!who && config_.require_api_auth) return refuse("Local authentication failed");
    auto version = GameVersion::parse(who ? who->game_version : "");
    if (!version) version = GameVersion::parse(app_version);
    if (!versions_.allowed(version)) {
      return refuse("This server doesn't take " + GameVersion::label(version));
    }
    auto s = std::make_shared<Session>();
    s->token = random_hex(kTokenLength / 2);
    s->user_id = who ? who->user_id : given.user.empty() ? new_id("usr") : given.user;
    s->api_token = given.token;
    s->identity = std::move(who);
    if (s->identity && s->identity->role == "admin") {
      limits::remember_admin(config_.data_dir, peer->ip, s->user_id);
    }
    s->version = version;
    s->operation = code;
    s->used = now_ms();
    if (code == op::kAuthenticateOnce && encrypted) s->secret = random_bytes(32);
    const auto before = std::exchange(client.session, s);
    if (const auto why = plugins_->sign_in(client)) {
      client.session = before;
      return refuse(*why);
    }
    sessions_[s->token] = s;
    kLog.info("peer {}: signed in with {}", client.peer.id(), GameVersion::label(version));
    authenticated(client, channel, *s, code);
    handle_waiting(client);
  };

  c.busy = true;
  if (given.user.empty() || given.token.empty()) {
    if (config_.require_api_auth) {
      kLog.info("peer {}: no usable sign-in data (user {}, token {})", c.peer.id(),
                given.user.empty() ? "missing" : "present",
                given.token.empty() ? "missing" : "present");
    }
    return finish(nullptr);
  }
  directory_.look_up(given.user, given.token, std::move(finish));
}

}  // namespace nebula::photon
