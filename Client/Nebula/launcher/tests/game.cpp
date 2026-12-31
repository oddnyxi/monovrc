#include <windows.h>
#include <cstdio>
int main() { DWORD z; DWORD n = GetFileVersionInfoSizeW(L"C:\\windows\\system32\\kernel32.dll", &z); FILE* f = fopen("game.txt", "w"); fprintf(f, "%s %s\n", n ? "version works" : "version broken", GetEnvironmentVariableA("NEBULA_BOOT", nullptr, 0) ? "mods" : "plain"); fclose(f); }
