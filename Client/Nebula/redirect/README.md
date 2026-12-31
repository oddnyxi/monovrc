# Nebula Redirect

Points newer versions of the game (Unity 2022.3 and Unity 6, with MelonLoader 0.6 or 0.7) at your server.
It has no menu and no other features. If it can't be installed, the game closes, so it never talks to the
live service. The server is named in `UserData/LegacyEndpoint.txt`, as for the full mod.

    dotnet build -c Release -p:MLDir="<game folder>\MelonLoader\net6"

It is packed into the launcher, which puts it into versions the full mod doesn't fit.
