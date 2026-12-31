# Plugins

A plugin adds something to the game server without changing the server itself: greet people, refuse a
sign-in, hold back an event, answer a call from the client mod. Each one is a folder in `Photon/plugins`.
It is built into `nebulad`, and `config.json` says which ones run. None does unless it is listed.

## Switching them on

```json
"plugins": {
  "welcome": { "text": "Hi {name}, {players} people are here." },
  "maintenance": false
}
```

A name with settings, or `true`, is on. `false` is the same as leaving it out. Restart after a change.
`nebulad plugins` lists what your program has and what is on. A name or setting that doesn't exist stops the
server with a message.

| Plugin | Does | Settings |
|---|---|---|
| `auth` | verifies clients and bots with passes from the API | see [AUTH.md](AUTH.md) |
| `welcome` | greets people with the client mod when they enter a world | `text`; `{name}`, `{server}` and `{players}` are filled in |
| `maintenance` | lets only staff in | `text`, what the others read |
| `event_filter` | keeps events from reaching others | `drop`, a list of event codes; `staffToo`, also from staff |

## Writing one

Make `Photon/plugins/counter/counter.cc`:

```cpp
// SPDX-License-Identifier: GPL-3.0-only
#include "base/log.h"
#include "photon/plugin.h"

namespace nebula::plugins {
namespace {

using namespace photon;
constexpr Log kLog{"counter"};

class Counter final : public Plugin {
 public:
  void on_start(PluginServer& server, const nlohmann::json& settings) override {
    only_settings(settings, {"limit"});
    server_ = &server;
    limit_ = settings.value("limit", limit_);
  }

  Refusal on_join(const Player& player, const RoomInfo& room) override {
    if (player.staff() || room.players < limit_) return {};
    return "This world is full here";
  }

  void on_joined(const Player&, const RoomInfo&) override {
    kLog.info("{} people are playing", server_->players().size());
  }

 private:
  PluginServer* server_ = nullptr;
  std::size_t limit_ = 40;
};

}  // namespace
}  // namespace nebula::plugins

NEBULA_PLUGIN(counter, "limits how many people fit in a room", Counter)
```

Build again and add `"counter": true` to `config.json`. The folder, the first word in `NEBULA_PLUGIN` and the
setting are the same name, in small letters, digits and `_`. CMake finds the folder by itself.

## Hooks

`Photon/src/photon/plugin.h` describes each one. Override only what you need.

| Hook | When | Can |
|---|---|---|
| `on_start`, `on_stop` | the server starts and stops | read settings; throwing in `on_start` stops the server |
| `on_tick` | about once a second | |
| `on_sign_in` | the API knows who it is | refuse, with a text |
| `on_room_open`, `on_room_close` | a room is made or given up | |
| `on_join` | before someone enters a room | refuse, with a text |
| `on_joined` | they are in | |
| `on_mod` | their client mod reported in, a moment later | from now on `notice` and `call` reach them |
| `on_staff` | staff is about to use a command | refuse, with a text |
| `on_event` | they sent an event from `events()` | hold it back |
| `on_call` | their client mod called something the server doesn't know | answer it |
| `on_leave` | they left, or their connection dropped | |
| `on_disconnect` | the connection of somebody signed in ended | |

The game signs in on one connection and plays on the next, so an `on_disconnect` comes shortly after
`on_sign_in`, too. Use `on_joined` and `on_leave` to know who is playing.

## What a plugin can do

`on_start` gets a `PluginServer`. Keep a pointer to it.

| Function | Does |
|---|---|
| `name()`, `rooms()`, `players(room)` | says what is there now |
| `notice(player, text)` | shows a line in the game, for people with the client mod |
| `call(player, what, data)` | calls a function of the client mod (`Rpc.On("what", ...)` there) |
| `send(player, code, value)` | sends an event as the server; make the value with a `Writer` |
| `kick(player, reason)` | shows the reason and disconnects them |
| `silence(player, on)` | nobody in the room hears them |
| `secret(name)` | a random secret from the data folder; only in `on_start` |
| `after(delay, then)` | does something later |

`player` is `Player::id`. The functions return false if they already left.

## Rules

- **Don't wait.** Hooks run on the one thread that relays everything. A slow hook makes the whole server
  stutter, so no files, network or sleeping in them.
- **Ask for few events.** Movement (7) and voice (1) come many times a second from everyone.
- **Keep what you need, not where it is.** `Player` and `RoomInfo` are copies. `Event::data` is only
  valid during the hook.
- **Log no names, ids or messages.** The rest of the server doesn't either.

A hook that throws counts as one that did nothing: a refusal that fails lets people in. After ten failures
the plugin is off until the next start. A plugin that keeps people out overrides `guards()` to return true. Its
failures then count as a refusal, and it stays on. A crash, such as a bad pointer, still takes the server down, so run the
tests with `cmake --preset sanitize`.

## Why not files that are loaded while it runs?

The program for servers is one file without libraries of its own, so that it runs on any Linux. Such a
program can't load others. Building plugins in also means the compiler checks them against the server they
run in.

## Tests

`Photon/tests/plugins_test.cc` and `auth_test.cc` test plugins without a server. `API/tests/conformance/plugins.test.js` does it
with the real one and real connections.
