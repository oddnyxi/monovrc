# Nebula Versions

A small Windows program, in C++, to get, keep and start different versions of VRChat. One file, nothing to install.

- **Only what's different gets downloaded.** Steam keeps every version as chunks. A new version starts from the closest
  one you have, and only the chunks that changed are fetched. The first one comes whole.
- **The same file is on your drive once.** Versions share equal files through hard links, on an NTFS drive. A shared file
  is never written to: a changed one is put beside it, and after a stopped download the files are separated first.
- **Steam.** Downloads are done by [DepotDownloader](https://github.com/SteamRE/DepotDownloader) 3.4.0, fetched once from
  GitHub and checked by SHA-256. You sign in by scanning a code; no password is typed or kept here.
- **Nebula, without MelonLoader.** `loader/` is Nebula's own `version.dll`, in C++. The game loads it by itself; it passes
  every call on to the real one, starts Mono, and in it `runtime/`, which starts Nebula and passes every frame on. All of
  it is in one folder, `Nebula`, with its log, `Nebula.log`. A `MelonLoader` folder isn't needed and can be deleted.
  Settings from MelonLoader are taken over once, into `UserData/Nebula.cfg`. Other mods made for MelonLoader don't run.
- **Once per version**, the game's classes are written in a form C# can use, by Cpp2IL and Il2CppAssemblyUnhollower, from
  the game on your PC. If MelonLoader made them before, those are taken. Mono, Harmony and the standard library come out
  of MelonLoader 0.5.4's package; the rest of it is thrown away. Every download is checked by SHA-256.
- **Switched off**, the loader is taken out again. If `version.dll` was MelonLoader's, it is kept beside it as
  `version.dll.melonloader`, so it doesn't start by itself; rename it back if you want it.
- **Anti-cheat.** Build 1213 is the first with Easy Anti-Cheat. From there on, or wherever its files are, Nebula isn't put
  in and the loader does nothing.

## Versions

Build 1207 is known by number. Nebula fits both 1201 and 1207. For 1201 use a folder you have or enter its manifest number from
[SteamDB](https://steamdb.info/depot/438101/manifests/). Steam decides which old versions it still gives out.
Everything is kept in `%LocalAppData%\NebulaVersions`; `versions.ini` has the list, and `library=` under `[settings]`
puts the versions on another drive. Use a folder with plain letters only, or mods can't start.

## Building

`bash build.sh` with MinGW-w64 makes `build/NebulaVersions.exe`. `bash tests/run.sh` runs the tests in Wine.
The C# parts are built first, with a folder of classes made from the game: `dotnet build runtime -c Release -p:Managed=<folder>`,
then `mod/NebulaLoader.csproj` with `-p:Managed=<folder> -p:Runtime=<Nebula.Runtime.dll>`. Ready ones are in the two `prebuilt` folders.

`vendor/miniz` and `runtime/TinyJSON` are MIT licensed, `vendor/minhook` BSD-2-Clause, `runtime/Patcher.cs` Apache-2.0
(from MelonLoader, which also showed how and when to start); the rest is GPL-3.0.
