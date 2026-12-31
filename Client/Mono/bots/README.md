# Nebula Bots

Headless bots that speak the local server's protocol directly (no Photon SDK, no
anti-cheat code). Run them from the command line, or drive a swarm from the
**control panel**.

The same bots also run inside Nebula Loader, so moderators and admins don't need this program. It's still
here for a PC without the game, for keyframe shows and for the command line. Because only staff may run
bots, it needs the server's bot key (`nebula-vrc bot-key` on the VPS) in Settings to sign them in.

## Start

Windows: double-click **Start Bots.bat**. It builds the first time (needs the .NET 8
SDK), then opens the bots in their own window. Elsewhere:
`dotnet run -c Release -- panel`, then open the address it prints.

Fifty bots fit in about 120 MB. The `.bat` files set `DOTNET_GCgen0size=0x800000`
to keep it there; on Linux or with `dotnet run`, set that yourself for the same saving.

## Signing in to a server with the auth plugin

Bots verify by themselves, inside the game and in this program. They ask the server's API for a pass and answer
the game server's challenge, as described in [AUTH.md](../../../Photon/docs/AUTH.md). A bot that says "outdated or
refused" needs a current build of this program, or an account that may still run bots.

## Copying someone, and sounds

From the Nebula Loader's Bots page:

- **Mimic**: moves (each bot at its own spot), a trail (they walk where the person walked, 0.7 seconds
  apart), voice, emojis and emotes, chat and avatar, all with a delay if you like. The voice goes out again
  as it came. The server keeps it from anyone who muted or blocked the person who spoke.
- **Sounds**: a wave, its pitch, volume and length, and ways to bend it. **USpeak Loop** says it over and
  over in one packet every 50 ms. Those carry two and three 20 ms frames in turn, so the sound neither
  falls behind nor runs dry. Full volume is half of what the format allows.
- **Fast serialization**: movement goes out 20 times a second instead of 4. With more than ten bots it is
  less, so that together they stay at 200 packets a second.

- **Music**: mp3 files from `UserData\NebulaMusic` in the game folder, one after the other. Speed and pitch
  are separate and change while it plays, as do volume, bass, echo and distortion.
- **Moves**: dance, wave, kick and more, or a random one every few seconds. They are made joint by joint from
  the game's own body format (`Core/Body/Pose.cs`), so they work with any humanoid avatar. While a bot walks,
  its legs keep walking. Copying someone's moves comes first.
- **Animations**: Unity's humanoid `.anim` files from `UserData\MonoVRC\Animations` in the game folder, also in
  folders of their own. They must be saved as text (Unity: Asset Serialization, Force Text). A clip that walks
  away is played on the spot; faces and fingers aren't part of the packet (`Core/Body/Clip.cs`).
  A `.wav` or `.mp3` of the same name is its song and goes out as the bots' voices. The song is the clock
  (`Core/Body/Beat.cs`), and `Name.beat.txt` says how long one round of the dance is in the song.

What they say is in `Core/Speaking.cs` and `Core/Audio`, what they do in `Core/Body`, copying in `Core/Mimic.cs`.

## Without the window

**Start Command Line.bat** runs the same bots from a prompt, with no window, page or web
server, so it needs far less memory. Same saved accounts, so run one or the other, not
both. Type `help` for the commands. A typical start:

    gen 5
    join YourName
    ring distance=4 speed=6
    play song.mp3

Music needs ffmpeg (`winget install Gyan.FFmpeg`, or `apt install ffmpeg`). To run
commands and then stay on, for a shortcut or a server:

    "Start Command Line.bat" -c "join YourName; mimic"
    dotnet run -c Release --project Cli -- --quiet -c "join YourName; ring"    (Linux)

## The panel

Your bots are listed on the left of every page. Tick the ones you mean (shift-click for a
range); with nothing ticked, buttons apply to all of them.

- **Movement**: type your in-game name once to bring them to you, or click the map to put
  them anywhere. 18 patterns around you, 8 with you, Follow and Freeze. They can copy your
  body movement or change pattern by themselves. A saved setup keeps the movement and
  what every bot is wearing.
- **Avatars**: paste an avatar ID or its page link, or pick from the pictures. Favorites,
  recent ones, and a different one for each bot. Bots that are off change too. The avatar
  has to be public on your server, or belong to that bot.
- **Names**: tick a bot, type a name under the list and press Rename. It shows in the world at
  once, without the bot leaving. Several ticked bots get numbers. They still sign in with the
  name they were made with. Needs a server that knows how (Nebulaware with `/nebula/bot/name`).
- **Worlds**: pick one, join an instance or open a new one. Portals to any world.
- **People**: go to someone, circle them, follow them or wear their avatar.
- **Sound and chat**: music from up to 60 bots with a queue, messages, lines that repeat,
  status and bio. Bots share one clock, and a quarter of them at a time go quiet for a
  moment every 20 seconds to line up again. The game itself only plays the first few
  people who talk at once; the game mod (0.4.0 or newer) lifts that, so everyone who
  should hear all the bots needs it.
- **Keyframe to music**: choose a song and the beat is found for you. Double-click the
  timeline to add a keyframe, drag it to move it. Each one sets the shape, speed, distance,
  height, jumping on the beat, which half of the bots, a chat line and an avatar. Bots
  glide from one to the next or change on the spot. **Make a draft for me** fills a whole
  song. Everything can be edited while it plays. **Save file** writes a `.nebulashow` with
  the keyframes, not the song. If the bots move before or after the beat you hear in the
  game, change **Bots wait for the sound**.
- From inside the game: **Nebula Loader** has a Bots page that controls this program.
- **Activity**: the log, every request to your server, and the Photon events.
- **Settings**: the server, the bot key (`nebula-vrc bot-key` on the VPS, lifts the limit
  of 10 sign-ups an hour), start all bots on opening, a bot's sign-in details.

The page is plain files in `Control/web`, with nothing to build and nothing loaded from
other sites. `js/core.js` talks to the program; each page is one file in `js/pages`.

Accounts and settings are in `%LOCALAPPDATA%\NebulaBots`, passwords in plain text, so
only use accounts from your own server.

## How bots look right to the game

They spawn and move in the format of VRChat 2022.2.1, taken from a recording of two
real games, with recorded standing and walking poses (`Core/body.txt`). Portals use
the calls recorded from a real one (`Core/Rpc.cs`).
**Record my game** saves a minute of raw events for working out formats.

## Command line

    # join a few bots and run a demo (circle + periodic chat)
    dotnet run -c Release -- run --bots "alice:PW1,bob:PW2" --world home --instance 12345

    # self-test against a running server (needs 3 accounts)
    dotnet run -c Release -- selftest --bots "alice:PW1,bob:PW2,carol:PW3"

Flags: `--host`, `--api`, `--photon`, `--control` (panel port, default 8090),
`--world`, `--instance`, `--region`, `--no-encrypt`.

Panel flags: `--server <site>` for a server on a VPS, `--data <folder>`, `--no-open`.

## Not verified

Everything is tested bot to bot and against an independent test client, not against
the real 2022.2.1 game. How the game draws the bots, their avatars and their voice
is unknown. The voice packet layout is the one from the original project.

## Notes

This talks only to your own server. GPL-3.0 (see the repo's LICENSE / NOTICE).
