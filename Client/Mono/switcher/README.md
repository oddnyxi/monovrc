# MonoSwitcher

Keeps, gets and starts the archived VRChat versions MONO is made for. One file, nothing to install (Windows 10 or 11).

- **The list** starts with what Nebula Versions knows, and is kept in `%LocalAppData%\MonoSwitcher\versions.ini`. Nebula Versions' own list is only read.
- **MONO** for 2018.4.4p4, 2022.2.1 and 2025.1.1p1 is packed in. It is put in when you press the button; a newer one already in the game stays.
  MelonLoader comes along if it's missing (0.5.4 for 2022.2.1, 0.7.5 for the others). NebulaRedirect and older Nebula mods go to `Mods.off`.
- **Without MONO** a game goes to VRChat's own servers. MonoSwitcher asks before that.
- **Downloads** come from Steam through DepotDownloader 3.4.0, checked by SHA-256. You sign in with a code, never a password.
  Files that are the same in two versions are on the drive once (hard links).

Build the three MONO editions first, then `dotnet build MonoSwitcher.csproj -c Release`.
Tests: build `tests/fake/fake.csproj` and `tests/tests.csproj`, then `tests.exe <empty folder> <fake DepotDownloader.exe>`.

GPL-3.0. How versions are kept, downloaded and prepared follows Nebula Versions.
