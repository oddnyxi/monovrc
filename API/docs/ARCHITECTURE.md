# How the server works

`nebulad` is one program with two threads. Each runs its own event loop and owns its own data, so there
are no locks on the way of a message.

```
             TCP 8088                                     UDP 5055, TCP for Quest
                |                                                  |
   +------------v------------+      ApiDirectory      +------------v------------+
   |  API thread             |  <------------------>  |  Photon thread          |
   |  HTTP, WebSocket, files |   who is this, may     |  sessions, rooms, relay |
   |  Store (memory+SQLite)  |   they join, who left  |  guard                  |
   +-------------------------+                        +-------------------------+
```

The API thread answers what the Photon thread asks (who a token belongs to, whether somebody may enter an
instance), and hears from it who joined or left. `API/src/app/bridge.h` passes those messages. Version 2 did
this over HTTP between two processes.

`photon/` below is `Photon/src/photon`; `api/` and `store/` are in `API/src`.

## Photon

`photon/udp_transport` speaks Photon's reliable UDP: channels, acknowledgements, resending, fragments. It
reads and writes many packets in one system call, and lets events wait up to 4 ms so that they share a
packet. `photon/ws_transport` carries the same messages over WebSockets.

`photon/value` and `photon/writer` are the 1.8 message format. A received value is a view into the packet:
relaying an event copies bytes and doesn't take the event apart. `photon/protocol16` translates for games
that speak the older 1.6 format.

`photon/game_server*` is the rest: signing in, rooms, properties, cached events, rejoining, and what the
game expects of VRChat's own server on top. `photon/guard` looks at events before they are relayed.
`photon/staff` handles what moderators do and what the client mod sends (event 177).

`photon/plugin_list` hands what happens to the plugins that are switched on, and keeps their errors away from
the server. `photon/plugin_bridge` is the only part of the server they can reach. See
[PLUGINS.md](../../Photon/docs/PLUGINS.md).

`base/access_pass` holds the passes that clients show the `auth` plugin. The API issues them in
`api/routes/devices.cc`, and `Photon/plugins/auth` checks them. Both derive the keys from `photon.key` in the data
folder. See [AUTH.md](../../Photon/docs/AUTH.md).

What players make the server remember has limits: 64 MB of cached events in a room, 1 MB of properties that a
room or a player gets while playing, and 8 MB of messages that wait while somebody signs in.

Moderation in the game itself (kick, warn, microphone off) is only passed on when it comes from staff or
from whoever the instance belongs to.

## Store

Everything is in memory, in plain structures in `store/models.h`. A change is written to SQLite in the
same step. Reading never waits for the disk.

Passwords are kept as scrypt hashes, the same as in version 2. Session tokens and device keys are kept only as
SHA-256. A session also remembers the hash of the one secret that may ask for its passes.

## API

A request goes through `api/server` (HTTP, limits, headers) to a router with one file for each part in
`api/routes`. Routes say who may use them: anyone, members, staff or admins. `api/views` turns records
into the JSON the game expects, and decides what one person may see of another. `api/pipeline` is the
WebSocket that tells people about friends, invites and notifications.

Commands such as `nebulad add-user` ask the running server to do it, through an address that only answers
on the machine itself and needs a secret from the data folder. If no server runs, they work on the
database directly.
