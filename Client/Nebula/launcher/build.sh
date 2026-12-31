#!/usr/bin/env bash
# Builds build/NebulaVersions.exe with MinGW-w64, on Linux or in MSYS2. Needs x86_64-w64-mingw32-g++.
set -euo pipefail; cd "$(dirname "$0")"; mkdir -p build; X=${CROSS:-x86_64-w64-mingw32-}; G=${X}g++; command -v ${X}g++-posix >/dev/null && G=${X}g++-posix; C="-O2 -s -static -DUNICODE -D_UNICODE -D_WIN32_WINNT=0x0A00 -DWINVER=0x0A00"
for f in hook buffer trampoline hde/hde64; do ${X}gcc -O2 -c vendor/minhook/src/$f.c -o build/mh_${f#*/}.o; done
$G $C -std=c++17 -Wall -Wno-misleading-indentation -shared -o build/version.dll loader/loader.cpp loader/loader.def build/mh_*.o -lshell32 -lpsapi
${X}windres app.rc build/app.o; ${X}gcc -O2 -DMINIZ_NO_STDIO -c vendor/miniz.c -o build/miniz.o
$G $C -std=c++17 -Wall -Wno-misleading-indentation -municode -mwindows -o build/NebulaVersions.exe src/*.cpp build/app.o build/miniz.o -ld2d1 -ldwrite -lwinhttp -lbcrypt -ldwmapi -lole32 -luuid -lshell32 -lshlwapi -lgdi32
echo "build/NebulaVersions.exe, $(du -h build/NebulaVersions.exe | cut -f1)"
