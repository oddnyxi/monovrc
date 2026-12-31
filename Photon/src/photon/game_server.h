// SPDX-License-Identifier: GPL-3.0-only
#pragma once

#include <boost/asio/io_context.hpp>
#include <boost/asio/steady_timer.hpp>
#include <chrono>
#include <deque>
#include <functional>
#include <memory>
#include <span>
#include <string>
#include <unordered_map>
#include <vector>

#include "base/config.h"
#include "photon/directory.h"
#include "photon/guard.h"
#include "photon/key_exchange.h"
#include "photon/message.h"
#include "photon/plugin.h"
#include "photon/room.h"
#include "photon/udp_transport.h"
#include "photon/versions.h"
#include "photon/ws_transport.h"

namespace nebula::photon {

/// A signed-in user. The name, master and game server hops share one session.
struct Session {
  std::string token, user_id;
  std::string api_token;  // for later look-ups in the API
  IdentityPtr identity;   // null only if sign-in checks are off
  std::optional<GameVersion> version;
  Buffer secret;  // payload encryption, for AuthenticateOnce
  std::uint8_t operation = 0;
  std::int64_t used = 0;

  struct Pending {  // a room the client was redirected to
    std::string room;
    std::uint32_t peer = 0;
    std::int64_t at = 0;
  };
  std::optional<Pending> pending;
};

/// Per-connection state of the game server.
class Client {
 public:
  explicit Client(Peer& peer) : peer(peer) {}

  Peer& peer;
  std::shared_ptr<Session> session;
  std::shared_ptr<Room> room;
  std::shared_ptr<Actor> actor;

  bool initialised = false, old_protocol = false;
  Buffer shared_secret;  // set by the key exchange, cleared once `key` is known
  Buffer key;
  Cipher cipher = Cipher::cbc;

  struct Waiting {
    std::uint8_t channel;
    bool reliable;
    Buffer message;
  };
  std::deque<Waiting> inbox;  // messages held back during an API look-up
  std::size_t inbox_bytes = 0;
  bool busy = false;

  Guard::State guard;

  // Set for players with the client mod, see staff.h.
  std::string mod_version;
  bool bot = false;
  // The actor whose voice a bot repeats, and whether the bot receives that voice from this server.
  std::int32_t repeats = 0;
  bool hears = false;
  double calls_left = 30, calls_at = 0;
};

/// One message for many players. Encoded for older games only if a recipient needs it.
class SharedMessage {
 public:
  explicit SharedMessage(Buffer b) : current_(share(std::move(b))) {}
  const SharedBuffer& for_client(const Client& c);

 private:
  SharedBuffer current_, older_;
};

/// The LoadBalancing server: name server, master and game server in one, and the relay between
/// players. Runs entirely on the thread of the io_context it is given.
///
/// Started from Segually/photon-server, GPL-3.0; see NOTICE.md.
class GameServer final : private TransportListener {
 public:
  /// `plugins` are the built-in ones; config.plugins selects which of them run.
  GameServer(boost::asio::io_context& io, const Config& config, Directory& directory,
             std::span<const PluginEntry> plugins = {});
  ~GameServer();

  void start();
  void stop();
  std::uint16_t port() const { return udp_.port(); }

  /// Puts `who` into the world `target` is in, calls `act` after five seconds and leaves two
  /// seconds later. A non-empty `warp` ("wrld_...:instance") is sent to the target at that point.
  /// `act` still runs if there is no world to join. Call on the Photon thread.
  void visit(IdentityPtr who, const std::string& target, const std::string& warp,
             std::function<void()> act, const std::string& dismissal,
             std::vector<Buffer> voice = {});

 private:
  friend class Staff;
  friend class PluginBridge;
  using ClientPtr = std::shared_ptr<Client>;
  using ActorPtr = std::shared_ptr<Actor>;

  // Connections: game_server.cc
  void on_message(const std::shared_ptr<Peer>& peer, std::uint8_t channel, bool reliable,
                  Bytes message) override;
  void on_drop(const std::shared_ptr<Peer>& peer) override;
  void handle(Client& c, std::uint8_t channel, bool reliable, Bytes message);
  void handle_waiting(Client& c);
  Buffer decrypt_message(Client& c, Bytes message);
  void initialise(Client& c, std::uint8_t channel, Bytes message);
  void internal(Client& c, std::uint8_t channel, const Message& m);
  void operation(Client& c, std::uint8_t channel, bool reliable, const Message& m);
  void authenticate(Client& c, std::uint8_t channel, const Message& m);
  void authenticated(Client& c, std::uint8_t channel, const Session& s, std::uint8_t op);
  void find_friends(Client& c, std::uint8_t channel, const Message& m);

  void send(Client& c, Buffer message, SendOptions options = {});
  void send(Client& c, SharedMessage& message, SendOptions options = {});
  void reply(Client& c, std::uint8_t channel, std::uint8_t op, std::int16_t result = 0,
             std::string_view debug = {});
  void broadcast(const Room& room, Buffer message, SendOptions options = {});
  void after(std::chrono::milliseconds delay, std::function<void()> then);
  /// Shows a message in the player's game, then closes the connection.
  void dismiss(Client& c, std::string_view text);
  std::vector<ClientPtr> clients() const;
  double clock() const;

  // Rooms: game_server_rooms.cc
  std::shared_ptr<Room> find_room(const std::string& name, const Session& s);
  bool meets(const Room& room, const Session& s) const;
  std::size_t people_in_other_versions(const Room& room) const;
  void write_game_list(Writer& w, const Session& s) const;
  bool redirect(Client& c, std::uint8_t channel, std::uint8_t op, const std::string& room);
  void join_random(Client& c, std::uint8_t channel, const Message& m);
  void enter(Client& c, std::uint8_t channel, const Message& m,
             const std::optional<std::string>& chosen = std::nullopt);
  void leave(Client& c, bool may_return);
  void announce_leave(const std::shared_ptr<Room>& room, const ActorPtr& a, bool away);
  static bool hears(const Client& to, const Client& from);
  void raise(Client& c, const Message& m, bool reliable);
  void change_groups(Client& c, const Message& m);
  void set_properties(Client& c, std::uint8_t channel, const Message& m);
  void get_properties(Client& c, std::uint8_t channel, const Message& m);
  void write_room_properties(Writer& w, const Room& room) const;
  void write_actor_properties(Writer& w, const Room& room, const Actor& a) const;
  void write_all_actors(Writer& w, const Room& room) const;
  void sweep();

  // VRChat's additions to Photon: game_server_vrchat.cc
  /// Name, trust and avatar come from the API. Drops a player's own claims about them.
  std::vector<Value::Entry> honest(const Client& c, std::vector<Value::Entry> entries) const;
  void add_profile(Properties& properties, const nlohmann::json& profile) const;
  void complete_properties(Actor& a) const;
  void server_event(Client& c, std::uint8_t code, const Buffer& data);
  void send_interest(const Room& room, const Actor& to);
  void tick();
  void introduce(const Room& room, const Actor& newcomer);
  void tell_moderation(const Actor& to, const Actor& about);
  void refresh_identity(const ActorPtr& a);
  void asked(Client& c, std::uint8_t code, const Value* data);
  void update_record(Client& c, std::vector<std::pair<Buffer, Buffer>> extra);

  static Client& client_of(const Actor& a) { return *a.peer->client; }
  static Buffer event_message(std::uint8_t code, const Buffer* data, std::int32_t sender);
  static Buffer event_message(std::uint8_t code, Bytes data, std::int32_t sender);

  boost::asio::io_context& io_;
  const Config& config_;
  Directory& directory_;
  VersionRules versions_;
  Guard guard_;
  UdpTransport udp_;
  WsTransport ws_;
  std::unique_ptr<class Staff> staff_;
  std::unique_ptr<class PluginBridge> plugins_;
  std::string address_;
  std::vector<std::weak_ptr<Client>> clients_;
  std::vector<std::shared_ptr<Room>> rooms_;
  std::uint32_t rooms_made_ = 0;
  std::unordered_map<std::string, std::shared_ptr<Session>> sessions_;
  boost::asio::steady_timer sweep_timer_, tick_timer_;
  std::uint64_t beat_ = 0;
  bool stopped_ = false;
  std::chrono::steady_clock::time_point started_ = std::chrono::steady_clock::now();
};

}  // namespace nebula::photon
