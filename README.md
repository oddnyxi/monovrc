<div align="center">

# MonoVRC

**A self-hosted server for the archived VRChat 2022.2.1 client (build 1201)**

Web API, Photon game server, website, client mods and Unity uploader in one repository.

[Features](#features) · [Screenshots](#screenshots) · [Quick start](#quick-start) · [Client mods](#client-mods) · [Docs](#documentation)

<img src="docs/screenshots/home.png" alt="Website home page with the friends list" width="90%">

</div>

> Not affiliated with VRChat Inc. or Exit Games. See [NOTICE.md](NOTICE.md).

## Features

| | |
|---|---|
| **One program** | `nebulad` serves the API, website, WebSockets and Photon, and stores data in SQLite |
| **Photon** | UDP and WebSockets, rooms, cached events, rejoining and checks on what players send |
| **Social** | Accounts, friends, groups and invites |
| **Content** | World and avatar uploads from Unity or the website |
| **Moderation** | Staff roles, bans, warnings and kicks, checked by the server |
| **Security** | A plugin verifies players and bots with single-use passes |
| **Installer** | Ubuntu and Debian, with HTTPS, nightly backups and updates that roll back |

## Screenshots

| Sign in | Profile |
|:---:|:---:|
| <img src="docs/screenshots/sign-in.png" alt="Sign-in page"> | <img src="docs/screenshots/profile.png" alt="Player profile"> |
| **Groups** | **Upload** |
| <img src="docs/screenshots/groups.png" alt="Groups list"> | <img src="docs/screenshots/upload.png" alt="Upload page"> |

<details>
<summary>Account settings</summary>
<img src="docs/screenshots/settings.png" alt="Account settings">
</details>

*Screenshots use demo accounts.*

## Quick start

### Build

You need GCC 13 or Clang 17, CMake 3.25 and Ninja. On Ubuntu 24.04:

```bash
sudo apt install g++ cmake ninja-build libssl-dev libsqlite3-dev libboost-dev nlohmann-json3-dev doctest-dev
cmake --preset release
cmake --build build
(cd Web && npm ci && npm run build)
```

### Run locally

```bash
cp config.example.json config.json
build/API/nebulad import-builtin "/path/to/VRChat-2022.2.1"
build/API/nebulad add-user Alice
build/API/nebulad role Alice admin
build/API/nebulad
```

The website is at <http://127.0.0.1:8088> and Photon listens on UDP 5055.

### Install on a server

The installer takes the program from `API/bin/nebulad`. See [Development](API/docs/DEVELOPMENT.md) for how to build it.

```bash
sudo bash install.sh --domain example.com --dry-run   # preview, changes nothing
sudo bash install.sh --domain example.com
```

## Client mods

Both need VRChat 2022.2.1 with MelonLoader 0.5.4. Install one.

| | `MonoVRC.dll` | `MonoConnect.dll` |
|---|:---:|:---:|
| Connects to your server | ✅ | ✅ |
| Verifies the client | ✅ | ✅ |
| Menu, chat, staff tools, bots | ✅ | ❌ |

```powershell
dotnet build Client/Mono/MonoVRC.csproj -c Release -p:GameDir="C:\folder\with\VRChat.exe"
dotnet build Client/Connect/MonoConnect.csproj -c Release -p:GameDir="C:\folder\with\VRChat.exe"
```

Copy the DLL into the game's `Mods` folder and name your server in `UserData/LegacyEndpoint.txt`:

```
api=https://vrc.example.com
photon=pun.example.com:5055
```

## Client verification

```json
"plugins": { "auth": { "required": false } }
```

This verifies everyone and logs who fails. Once all players have a current mod, set `required` to `true` to admit verified clients only. See [AUTH.md](Photon/docs/AUTH.md).

## Project layout

```
MonoVRC/
├── API/       web API, accounts and uploads (C++23)
├── Photon/    Photon game server and plugins (C++23)
├── Web/       website (React, TypeScript)
└── Client/    game mods, bots, launcher and Unity package
```

## Tests

```bash
build/Photon/tests/photon_tests
build/API/tests/api_tests
node --test API/tests/conformance/*.test.js
```

## Documentation

| Guide | About |
|---|---|
| [Deployment](API/docs/DEPLOY.md) | A server on the internet, step by step |
| [Configuration](API/docs/CONFIGURATION.md) | Every setting |
| [Plugins](Photon/docs/PLUGINS.md) | Using and writing game server plugins |
| [Client verification](Photon/docs/AUTH.md) | How players and bots prove who they are |
| [Architecture](API/docs/ARCHITECTURE.md) | How the server works inside |
| [Development](API/docs/DEVELOPMENT.md) | Building and testing |

## License

[GNU GPL v3.0](LICENSE). Third-party work is listed in [NOTICE.md](NOTICE.md).
