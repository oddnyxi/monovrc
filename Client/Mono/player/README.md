# MONO player

One player without a game window. It signs in to your own server as **Claude**, goes to the world Owner is in, follows
Owner from world to world, and moves like somebody with full body tracking.

    bin\player\MonoPlayer.exe --home live

Start it in this folder. Ctrl+C, or the line `quit` in `live\commands.txt`, makes it leave.

- `live\commands.txt`: add a line and it is done at once: `say TEXT`, `do MOVE`, `stop`, `copy on|off` (mirrors Owner),
  `follow on|off`, `near METRES`, `go X Z`, `react on|off`, `wear AVATAR-ID`, `avatars`, `size 1.0`, `friend`,
  `leave`, `join`, `quit`. Voice: `aloud on|off`, `hush`, `voice David|Zira`, `rate -10..10`, `pitch 1.0`, `think`.
- Moves: wave, bigwave, highfive, pat, hug, nod, shake, tilt, bow, point, cheer, clap, shrug, think, hips, stretch, dance,
  kick, sit, crouch, calibrate, jump, stand.
- In the game's chat Owner can say it too: "dance", "sit", "copy me", "stop copying", "follow me", "stay", "high five", ...
- By itself it waves back, nods back, crouches and jumps along, meets a hand held out, and notices a pat on the head.
- `live\log.txt` is what happened. `live\Claude.login` is the account's password, encrypted for this Windows user.
- The server only lets players without a game in with its bot key. That is read from the bots' own settings.

## Talking and listening

`say` is spoken in voice chat with a Windows voice and shown in the chat box. What Owner says out loud becomes a `HEARD` line in
the log; only Owner's voice is listened to, and all of it stays on this PC. It uses Windows' own recognizer, or ffmpeg's
Whisper as soon as a `ggml-*.bin` model lies in `models`. Short wishes ("sit down", "dance", "copy me") are done at once.

## Seeing

In a new world the player finds that world's file in the game's own cache on this PC (nothing is downloaded; the game has to have
loaded it here) and a process of its own reads it once into `live/places`. From then on floors, steps and walls are solid.
Commands: `look` (my eyes), `look you` (Owner's eyes), `look around` (four sides), `look them` and `look me` (avatars). The picture
is `live/look.png`, the log says `LOOKED`. Not in it: lamps and shadows, particles, videos, mirrors, terrain, crunched pictures, and
whatever the world switches on or off after it starts. Where the file has no floor under Owner, Owner's feet decide.

How it works: `Life.cs` is posture, glances, habits and strolls, `Voice.cs` speaking and listening, `Unity.cs`, `Pictures.cs`, `Look.cs` reading and drawing a world, `Ground.cs` floors and walls, `Sight.cs` finding the file, `Brain.cs` moves tracked points (hips, head, hands, feet), `Skeleton.cs` works out the 49 joints from them (IK),
`Packet.cs` writes them as the game does, `Seen.cs` reads Owner's body out of their packets. The connection is `../bots`.
`tests` plays every move without a server and measures it; `tests/draw.py` draws the result.

## Going off on its own
When you stand still and don't talk, it walks up to things in the world, leans over them, looks from both sides and sometimes
reaches out. Speak, or walk off, and it comes back. `explore off` stops that. `roam on` ("go explore" by voice) gives it the whole
place; `roam off` ("come here") ends it. It finds its way round walls, doesn't step off ledges and stays on the ground when you fly.

Parts of a world that are switched off in its file (`places/*.off`) are added as soon as you stand on
one; which ones is remembered in `places/*.on`.

## Many of me
`bring 12` brings in Claude2 to Claude12, one after the other, all in this one program (about 100 MB together). An account that
doesn't exist yet is made at that moment; its password lies encrypted in `live/others/<number>/`. `keep 4` sends all after the fourth home.

- `3: say hello` is for the third, `all: do wave` for everyone, `others: roam on` for all but the first.
- Only the first one listens. "Everyone sit down" (everyone, all of you, you guys) goes to all of them.
- They take turns talking, wait while you talk, and look at whoever is talking. Each has its own voice and way of sitting (`seat 0` to `5`).
- `here` puts one next to you at once. `circle` (by voice: anything with "circle") sits them all down around you, and follows if you move.
- Let loose they look at things and visit each other, face to face. By voice: "go explore", "look around"; "come here" ends it.

## Trips and memory
`5: travel Black Cat` (part of a world's name, or its id) sends the fifth to that world without you; everyone sent there lands in the same
room. `5: home` or `roam off` ("come back") brings them home, and if you go to that world yourself, they are with you. The game must have
downloaded the world once, because it is read from the game's cache. If the way in is a closed room, they start behind the door.

What each of them has walked up to is kept in `learned.txt` in its own folder, from one night to the next. When two of them stand together
they talk about it: what they saw, how high or how many, what they think of it (each has its own mind), and who should go and see what.
`chatter off` stops that. `live/trips.sh` sends half of them out in turns.

## Tests
`tests/`: `tests.dll f.json` runs all, `tests.dll f.json own` only the exploring, `group` only the twelve, `free` and `patio` the twelve let loose,
`back` calling one back from everywhere, `trip` five alone in the Black Cat (needs `cat.solid`, `cat.things`, `cat.spawn`).
