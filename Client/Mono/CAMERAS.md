# Native bot camera indicators (2022 client)

The implementation uses one existing UserCameraIndicator/Indicator per bot. The bot sends event 6 ChangeVisibility(true) on activation and ChangeVisibility(false) on shutdown or target departure. It does not instantiate another prefab. Event 7 carries rotation and position in the first pose, leaving the second pose for the avatar. This assignment is inferred from a recording and must be checked in game. No custom network event or viewer modification is needed by this design.

## Build

Open PowerShell in Client/Mono. Use the same game and MelonLoader references as your normal build.

```powershell
dotnet build .\MonoVRC.csproj -c Release
dotnet build .\bots\Cli\NebulaCli.csproj -c Release
```

Deploy bin/Release/net472/MonoVRC.dll to the game Mods directory. The prebuilt DLL in the archive is the original. Restart the CLI from its new Release output if using it. Run one controller at a time.

## Controls

Select a player and open Bot cameras. The same page is available from Player Interact or Photon Bots. Select a path and press Spawn / apply for all connected bots in the current room. Reapply after changing the bot roster to redistribute the offsets. Set spacing to 0 for even distribution. Four bots start 90 degrees apart. Negative RPM reverses motion. RPM 0 parks the indicators. Phase, X, height and Z move the orbit. Choose inward, outward, tangent or fixed facing, then adjust yaw, pitch, roll and spin. Despawn all hides the indicators in this room. Controls do not capture photos or record video.

The CLI respects the existing pick selection. Replace 3 with the target actor number or user ID. Actor numbers are room-specific. Each command uses defaults for omitted values.

```
cameras test
cameras 3 ring rpm=0 radius=1.5 height=1.6
cameras 3 star rpm=6 radius=2 face=tangent
cameras 3 heart phase=30 spacing=0 yaw=10 pitch=-5 roll=4
cameras 3 sphere rpm=-4 spin=20
cameras 3 figure8 x=1 z=-1
cameras off
```

## Verify

The CLI test compares packet bytes and checks sample orbit frames without sending anything. In the menu, enable Check my poses, open your own native camera and move it while standing still. Compare the two distances to the local indicator. A should stay near zero while B moves relative to the indicator. If B tracks better, stop using the orbit and retain the logs for checking the layout. If the local hierarchy differs, the check can report unavailable.

For a live check start with one bot on a stationary ring in a private room. Confirm from another client that the indicator appears, moves independently of the body, and disappears when stopped. Repeat with four bots. The actual movement rate follows the existing bot timer. The captures establish the serialized fields but do not establish receiver behavior. Photon Tools includes full outgoing event 6 through 9 logging and separate outgoing RPC logging. Keep logs private.
