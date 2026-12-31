# Settings

`nebulad` reads `config.json` in the current folder, or the file named in `NEBULA_CONFIG`. On a server
that is `/etc/nebula-vrc/config.json`. Everything has a default. A name it doesn't know stops the server
with a message, so a typing error doesn't go unnoticed. Restart after a change.

## Addresses

| Setting | Default | |
|---|---|---|
| `serverName` | `"Nebulaware"` | the name on the website |
| `host` | `"127.0.0.1"` | address to listen on; `"0.0.0.0"` for everyone |
| `apiHost` | same as `host` | the same for the website and API alone, such as `127.0.0.1` behind nginx |
| `apiPort` | 8088 | website and API, TCP |
| `photonPort` | 5055 | game traffic, UDP |
| `photonWsPorts` | `[photonPort, 9090, 9093]` | game traffic over WebSockets, TCP, for Quest |
| `photonPublicHost` | same as `host` | the address the game is told for Photon |
| `publicDomain` | none | the website's host name |
| `publicUrl` | `http://127.0.0.1:<apiPort>` | the website's full address |
| `extraAllowedHosts` | `[]` | more host names the API answers to |

## Files

| Setting | Default | |
|---|---|---|
| `dataDir` | `"data"` | database, uploads and secrets |
| `webRoot` | `"web/dist"` (`"Web/dist"` in a checkout) | the built website |

Relative paths start at the folder that `config.json` is in.

## Members and uploads

| Setting | Default | |
|---|---|---|
| `allowRegistration` | `true` | `false`: only `add-user` makes accounts |
| `registrationsPerHourPerIp` | 10 | new accounts from one address |
| `freeVrcPlus` | `true` | everyone has VRC+ |
| `allowUploads` | `true` | `false`: only staff uploads |
| `maxAvatarMB`, `maxWorldMB`, `maxImageMB` | 200, 500, 10 | largest single file |
| `storagePerUserMB` | 2000 | everything one account keeps |
| `maxContentPerUser` | 100 | avatars, and worlds, of one account |
| `unityVersion` | `"2019.4.31f1"` | the Unity version the game runs |
| `enforceUnityVersion` | `true` | `false`: accept builds the game can't load |
| `homeWorld` | the first imported world | where the game goes after signing in |

## Game server

| Setting | Default | |
|---|---|---|
| `requireApiAuth` | `true` | only signed-in members may join |
| `photonMaxPeers` | 500 | connections at once |
| `peerTimeoutMs` | 35000 | silence before someone counts as gone |
| `photonGatherMs` | 4 | how long events wait to share a packet; 0 sends each at once |

### Guard

Checks what players send before others receive it: broken numbers, ids that belong to somebody else,
events only the server may send, floods and oversized events.

```json
"guard": { "mode": "on", "strikes": 20, "maxCoord": 100000, "maxBytes": 262144, "rates": { "7": 40 } }
```

`mode` is `on`, `log` (only report) or `off`. `strikes` is how many broken events within ten seconds
disconnect someone. `rates` changes how many events of one code are let through in a second.

### Plugins

```json
"plugins": { "welcome": { "text": "Hi {name}!" }, "maintenance": false }
```

Each plugin by name, with its settings or `true`. None runs by default. [PLUGINS.md](../../Photon/docs/PLUGINS.md)
lists them, and [AUTH.md](../../Photon/docs/AUTH.md) explains `auth`, which verifies clients.

### Versions of the game

```json
"gameVersions": { "rooms": "apart", "together": ["1201-1207"], "allow": [] }
```

People meet in a world only when their versions fit together. `together` lists the groups that do.
`"rooms": "shared"` puts everybody together. `allow` lists the only builds that may join; empty lets all in.
