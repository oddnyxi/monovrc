#!/usr/bin/env bash
# Requires Wine and everything build.sh requires.
set -euo pipefail; cd "$(dirname "$0")/.."; bash build.sh >/dev/null; T=$(mktemp -d); export WINEPREFIX=${WINEPREFIX:-$T/w} WINEDEBUG=-all WINEDLLOVERRIDES="version=n,b;mscoree,mshtml="; G=$(command -v x86_64-w64-mingw32-g++-posix || echo x86_64-w64-mingw32-g++)
$G -O1 -static -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0A00 -std=c++17 -o $T/test.exe tests/test.cpp src/{text,files,library,steam,mods}.cpp build/app.o build/miniz.o -lwinhttp -lbcrypt -lole32 -luuid -lshell32
$G -O1 -static -DUNICODE -D_UNICODE -std=c++17 -o $T/maker.exe tests/maker.cpp
(cd $T && wine ./test.exe) | tr -d '\r'
D=$T/g; mkdir -p $D/VRChat_Data; $G -static -o $D/VRChat.exe tests/game.cpp -lversion; cp build/version.dll $D/
t(){ rm -rf $D/game.txt $D/Nebula; (cd $D && wine ./VRChat.exe "$@"); [ "$(tr -d '\r' < $D/game.txt)" = "version works plain" ] && [ ! -e $D/Nebula ] && echo "PASS loader: $n" || { echo "FAIL loader: $n, $(cat $D/game.txt)"; exit 1; }; }
n="--no-mods does nothing, and version.dll still answers" t --no-mods; mkdir $D/EasyAntiCheat; n="stays out where there's anti-cheat" t; rm -rf "$T"
echo "The loader inside a real Unity game: tests/unity/run.sh"
