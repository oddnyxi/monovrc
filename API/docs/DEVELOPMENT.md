# Building and testing

## Server

Needs a compiler with C++23 (GCC 13 or newer, Clang 17 or newer), CMake 3.25 and Ninja. On Ubuntu 24.04:

    apt install g++ cmake ninja-build libssl-dev libsqlite3-dev libboost-dev nlohmann-json3-dev doctest-dev
    cmake --preset release
    cmake --build build
    build/API/nebulad help

For the program in `API/bin/`, which runs on any Linux of the same processor type:

    cmake --preset static
    cmake --build build-static
    mkdir -p API/bin && cp build-static/API/nebulad API/bin/

### Tests

    build/Photon/tests/photon_tests
    build/API/tests/api_tests
    node --test API/tests/conformance/*.test.js

The second needs Node.js 20 or newer. It starts the real server and plays the game against it: signing in,
encryption, joining, uploads, broken packets, restarts. `NEBULAD=<path>` tests another build.

With `cmake --preset sanitize` the build, in `build-sanitize`, looks for memory errors while the tests run.

    node API/tests/conformance/bench.js 60        # 60 moving, talking players in one room

`clang-format -i` with the `.clang-format` here sets the style.

## Website

Needs Node.js 20 or newer.

    cd Web
    npm install
    npm run dev        # http://localhost:5173, with the API of a server on port 8088
    npm run lint
    npm run build      # into Web/dist, which nebulad serves

`NEBULA_API=https://example.com npm run dev` uses another server's API.

## Client mods

    dotnet build Client/Mono/MonoVRC.csproj -c Release -p:GameDir="C:\folder\with\VRChat.exe"
    dotnet build Client/Connect/MonoConnect.csproj -c Release -p:GameDir="C:\folder\with\VRChat.exe"
    dotnet build Client/Mono/bots/NebulaBots.Local.csproj -c Release

`Client/Connect` links the connection and verification code of `Client/Mono/src`, so a change there is in both. The
two copies of `bots/Protocol/PhotonPass.cs`, in `Client/Mono` and `Client/Nebula`, have to stay the same.

### Nebula Loader

A finished build is in `Client/Nebula/mod/prebuilt`. To build it, start the game once with MelonLoader 0.5.4,
which makes the files it compiles against. Then, with the .NET 10 SDK:

    dotnet build Client/Nebula/mod -c Release -p:GameDir="C:\folder\with\VRChat.exe"

## Launcher

On Linux or in MSYS2, with MinGW-w64: `bash Client/Nebula/launcher/build.sh`. It packs `Client/Nebula/mod/prebuilt/Nebula.dll`
into itself, so build the mod first when you changed it.

## Unity package

`python3 Client/Unity/unitypackage.py` packs `Client/Unity/space.nebulaware.uploader` for the website. To work on it,
put the folder itself into the `Packages` folder of a Unity 2019.4 project that has the
VRChat SDK.

## A release

Build `API/bin/nebulad`, `Web/dist` and the prebuilt client files, then zip the folder without `build*`,
`node_modules`, `data` and `config.json`. `install.sh` and `nebula-vrc update` take that zip.
