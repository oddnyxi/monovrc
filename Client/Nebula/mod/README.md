# Nebula Loader

The client mod for an archived VRChat 2022.2.1 (build 1201, also 1207) with MelonLoader 0.5.4. It points
the game at your server and adds a Nebula tab to the quick menu.

## Install

Take `nebula-client.zip` from your server's website: it already names your server. By hand, copy
`prebuilt/NebulaLoader.dll` into the game's `Mods` folder and write `UserData/LegacyEndpoint.txt`:

    api=https://vrc.example.com
    photon=pun.example.com:5055

Without that file the game uses a server on this PC. If the server patch can't be installed, the game
closes, so it never talks to the live service.

## What it does

- **Sign-in page** with the accounts you used on this PC. It keeps a key the server made for this PC, in
  `UserData/NebulaAccounts.dat`, locked to your Windows user. Never your password.
- **Quick menu tab**: who is here, friends, inbox, chat, this world, your avatars, movement, view,
  protection, looks. Ctrl+F flies, Ctrl+G goes where you look, Ctrl+T is third person, Ctrl+Enter types.
- **Nameplates** with picture, status line, trust rank, platform, ping and frames.
- **Cards** for joins, invites and requests. Ctrl+Y says yes to the newest one.
- **Protection**: limits event floods, repeated world events and heavy avatars.
- **Staff**: notices, mute, warn, freeze, bring, kick, ban. The server checks the role each time.
- **Front page**: shortcuts around the moon (press it for all of Nebula), a line about the world, a log
  with chat and comings and goings, and switches for flying, 3rd person, names and mirrors.
- **Bots**, for staff: add, move and dress the bots in `../bots`, which run inside the game. **Mimic** has
  them copy someone's moves, voice, emojis, chat and avatar. **Sounds** makes a strange sound and loops it.

Everything has one look, the website's. The big menu, the portals, the radial menu, the loading screen
and voice are the game's own.

Version 6 left out what version 5 had on top of that: things placed in worlds, Nebula Voice, the
replacement big menu, loading music, media keys, themes, nameplate styles, and the Unity "studio". Their
settings in `MelonPreferences.cfg` are ignored.

## Source

    src/
      Loader.cs       starts the parts, and switches one off when it keeps failing
      Settings.cs     what you switched on
      GameTypes.cs    readable names for the scrambled game classes it uses
      Server/         the server patch, API, accounts, friends, calls, bots
      Menu/           quick menu, its pages, sign-in, questions, typing
      World/          people, nameplates, movement, protection, cards, overlay
      Drawing/        shapes, icons, colors, repainting the game's menus

    dotnet build -c Release -p:GameDir="C:\folder\with\VRChat.exe"

`prebuilt/NebulaLoader.dll` is for MelonLoader. `prebuilt/Nebula.dll` is the same code for the loader in
`../launcher`.

### Calls of your own

People with the mod can send each other calls over the game's Photon connection (event 177):

    Rpc.On("dance", call => Toast.Say(call.Name + " dances at speed " + call.Get("speed")));
    Rpc.Send("dance", Json.Object("speed", 2));      // to everyone here
    Rpc.Send("dance", null, person.Id);              // to one person

The server stamps who sent it and their role, so neither can be faked. Names are small letters, digits,
dots and dashes; `nb.` is the server's own. Up to 12 a second, 4 KB each.
