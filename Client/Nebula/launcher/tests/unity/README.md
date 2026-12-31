# The loader in a real Unity game

`Test.cs` is a small mod that checks what Nebula needs: patches, frames, settings, secure connections. It was run in
`TestFiles/Simple_2019_4_34` of [Cpp2IL](https://github.com/SamboyCoding/Cpp2IL) (branch `development`), a small game made
with Unity 2019.4.34. It isn't copied here. To do it again: make its classes with the two programs and arguments in
`src/mods.cpp`, build `Test.csproj` with `-p:Managed=` that folder, put it in as `Nebula/managed/Nebula.dll`, run `web.py`
(it needs `/tmp/good.pem`, for localhost and trusted by the PC, and `/tmp/tc.pem`, which isn't) and start the game.
`Nebula/Nebula.log` has the results.
