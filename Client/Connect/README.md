# MonoConnect

Connects an archived VRChat 2022.2.1 to your own server, and nothing else. It has no menu, bots or other
features. For those, use the full mod in [`../Mono`](../Mono).

It does three things:

- sends the web API, the live connection and Photon to the server in `UserData/LegacyEndpoint.txt`
- blocks requests to other hosts, and closes the game if a required redirect can't be installed
- verifies the client with the game server, as described in [AUTH.md](../../Photon/docs/AUTH.md)

## Build and install

A finished build is in `prebuilt`. To build it yourself, start the game once with MelonLoader 0.5.4, which makes the files this compiles against. Then:

    dotnet build -c Release -p:GameDir="C:\folder\with\VRChat.exe"

Copy `MonoConnect.dll` into the game's `Mods` folder, and put your server into
`UserData/LegacyEndpoint.txt`:

    api=https://vrc.example.com
    photon=pun.example.com:5055

If `MonoVRC.dll` is in `Mods` as well, this mod stays off, because the full mod does the same.

## Source

`src` holds only what is particular to this mod. The connection code is linked from `../Mono`, so both mods always
connect and verify in the same way.
