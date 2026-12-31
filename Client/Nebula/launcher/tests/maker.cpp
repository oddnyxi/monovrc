#include <windows.h>
#include <string>
static void put(std::wstring p) { HANDLE h = CreateFileW(p.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr); CloseHandle(h); }
int main() { std::wstring c = GetCommandLineW(), d; size_t i = c.find(L"--output="); if (i == std::wstring::npos) { CreateDirectoryW(L"cpp2il_out", nullptr); d = L"cpp2il_out"; if (c.find(L"--exe-name \"VRChat\"") == std::wstring::npos) return 2; } else { i += 9; d = c.substr(i, c.find(L'"', i) - i); if (GetFileAttributesW(d.c_str()) == INVALID_FILE_ATTRIBUTES) return 3; } for (auto n : {L"Assembly-CSharp.dll", L"UnhollowerBaseLib.dll", L"Il2Cppmscorlib.dll", L"UnityEngine.CoreModule.dll", L"MethodAddressToToken.db"}) put(d + L"\\" + n); return 0; }
