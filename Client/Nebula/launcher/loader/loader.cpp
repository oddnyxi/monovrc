// SPDX-License-Identifier: GPL-3.0-only
// How and when to start was learned from MelonLoader 0.5.4 (Apache-2.0, LavaGang).
#include <windows.h>
#include <shellapi.h>
#include <psapi.h>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <map>
#include <string>
#include "../vendor/minhook/include/MinHook.h"
using std::string;
using std::wstring;

#define ALL(X)                                                                                     \
  X(GetFileVersionInfoA, 0)                                                                        \
  X(GetFileVersionInfoByHandle, 1) X(GetFileVersionInfoExA, 2) X(GetFileVersionInfoExW, 3)         \
      X(GetFileVersionInfoSizeA, 4) X(GetFileVersionInfoSizeExA, 5)                                \
          X(GetFileVersionInfoSizeExW, 6) X(GetFileVersionInfoSizeW, 7) X(GetFileVersionInfoW, 8)  \
              X(VerFindFileA, 9) X(VerFindFileW, 10) X(VerInstallFileA, 11) X(VerInstallFileW, 12) \
                  X(VerLanguageNameA, 13) X(VerLanguageNameW, 14) X(VerQueryValueA, 15)            \
                      X(VerQueryValueW, 16)
extern "C" {
FARPROC nebula_real[17];
}
#define JUMP(name, n)                                                        \
  asm(".globl nebula_" #name "\nnebula_" #name ":\n\tmovq nebula_real+8*" #n \
      "(%rip), %rax\n\tjmp *%rax\n");
ALL(JUMP)
extern "C" __declspec(dllexport) const char NebulaVersionsLoader[] = "Nebula Versions loader 2";

static wstring dir;
static HANDLE book = INVALID_HANDLE_VALUE;
static CRITICAL_SECTION gate;
static void note(const char* s, size_t n) {
  SYSTEMTIME t;
  GetLocalTime(&t);
  char h[32];
  int k = snprintf(h, 32, "[%02d:%02d:%02d.%03d] ", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds);
  DWORD w;
  EnterCriticalSection(&gate);
  if (book != INVALID_HANDLE_VALUE) {
    WriteFile(book, h, k, &w, nullptr);
    WriteFile(book, s, (DWORD)n, &w, nullptr);
    WriteFile(book, "\r\n", 2, &w, nullptr);
  }
  LeaveCriticalSection(&gate);
}
static void note(const string& s) {
  note(s.data(), s.size());
}
static string utf8(const wstring& w) {
  int n = WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), nullptr, 0, nullptr, nullptr);
  string s(n, 0);
  WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), &s[0], n, nullptr, nullptr);
  return s;
}
static bool there(const wstring& p) {
  return GetFileAttributesW(p.c_str()) != INVALID_FILE_ATTRIBUTES;
}
static void say(const wchar_t* s) {
  note(utf8(s));
  MessageBoxW(nullptr, s, L"Nebula", MB_ICONWARNING | MB_OK);
}

struct Way {
  void* from;
  void* to;
};
static std::map<void*, Way> ways;
static bool attach(void** target, void* to) {
  void *from = *target, *original = nullptr;
  auto r = MH_CreateHook(from, to, &original);
  if (r == MH_OK) r = MH_EnableHook(from);
  if (r != MH_OK) {
    note(string("A function couldn't be patched: ") + MH_StatusToString(r));
    return false;
  }
  ways[original] = {from, to};
  *target = original;
  return true;
}
static void detach(void** target) {
  auto i = ways.find(*target);
  if (i == ways.end()) return;
  void* from = i->second.from;
  MH_DisableHook(from);
  MH_RemoveHook(from);
  ways.erase(i);
  *target = from;
}

typedef void Mono;
static HMODULE mono, game;
static Mono* domain;
#define M(ret, name, ...)               \
  typedef ret (*name##_t)(__VA_ARGS__); \
  static name##_t name;
M(Mono*, mono_jit_init, const char*)
M(void, mono_thread_set_main, Mono*) M(Mono*, mono_thread_current, void)
    M(void, mono_add_internal_call, const char*,
      const void*) M(Mono*, mono_runtime_invoke, Mono*, void*, void**,
                     Mono**) M(Mono*, mono_domain_assembly_open, Mono*,
                               const char*) M(Mono*, mono_assembly_get_image, Mono*)
        M(Mono*, mono_class_from_name, Mono*, const char*,
          const char*) M(Mono*, mono_class_get_method_from_name, Mono*, const char*, int)
            M(char*, mono_string_to_utf8, Mono*) M(Mono*, mono_string_new, Mono*, const char*)
                M(void, mono_free, void*) M(Mono*, mono_object_to_string, Mono*, Mono**)
                    M(void, mono_set_assemblies_path, const char*)
                        M(void, mono_assembly_setrootdir, const char*)
                            M(void, mono_set_config_dir, const char*)
                                M(void, mono_runtime_set_main_args, int, char**)
                                    M(void, mono_domain_set_config, Mono*, const char*, const char*)
#undef M
                                        static bool take(HMODULE m, const char* n, void** to) {
  *to = (void*)GetProcAddress(m, n);
  if (!*to) note(string("Missing function: ") + n);
  return *to;
}
static bool engine() {
  mono = LoadLibraryExW((dir + L"\\Nebula\\engine\\mono-2.0-bdwgc.dll").c_str(), nullptr,
                        LOAD_WITH_ALTERED_SEARCH_PATH);
  if (!mono) {
    note("Mono didn't load, error " + std::to_string(GetLastError()));
    return false;
  }
  LoadLibraryExW((dir + L"\\Nebula\\engine\\MonoPosixHelper.dll").c_str(), nullptr,
                 LOAD_WITH_ALTERED_SEARCH_PATH);
  bool ok = true;
#define T(n) ok &= take(mono, #n, (void**)&n);
  T(mono_jit_init)
  T(mono_thread_set_main) T(mono_thread_current) T(mono_add_internal_call) T(mono_runtime_invoke)
      T(mono_domain_assembly_open) T(mono_assembly_get_image) T(mono_class_from_name)
          T(mono_class_get_method_from_name) T(mono_string_to_utf8) T(mono_string_new) T(mono_free)
              T(mono_object_to_string) T(mono_set_assemblies_path) T(mono_assembly_setrootdir)
                  T(mono_set_config_dir) T(mono_runtime_set_main_args) T(mono_domain_set_config)
#undef T
                      return ok;
}
static void trouble(Mono* e) {
  Mono* bad = nullptr;
  Mono* s = mono_object_to_string(e, &bad);
  if (!s || bad) return;
  char* c = mono_string_to_utf8(s);
  note(string("ERROR ") + c);
  mono_free(c);
}

static void call_log(Mono* s) {
  if (!s) return;
  char* c = mono_string_to_utf8(s);
  note(c, strlen(c));
  mono_free(c);
}
static int call_attach(void** t, void* to) {
  return attach(t, to);
}
static void call_detach(void** t, void*) {
  detach(t);
}
static Mono* call_folder() {
  return mono_string_new(domain, utf8(dir).c_str());
}

static void* tls;
static Mono *image, *tlsReady;
typedef void (*install_t)(void*);
static install_t install;
typedef void* (*lend_t)();
static lend_t lend;
static void* myLend() {
  return tls;
}
static void myInstall(void* p) {
  if (tls) return;
  tls = p;
  install(p);
  if (!tlsReady) return;
  Mono* e = nullptr;
  mono_runtime_invoke(tlsReady, nullptr, nullptr, &e);
  if (e) trouble(e);
}
static unsigned char* find(unsigned char* at, size_t size, const char* sign) {
  int want[64], n = 0;
  for (const char* p = sign; *p && n < 64;) {
    if (*p == ' ') {
      p++;
      continue;
    }
    want[n++] = *p == '?' ? -1 : (int)strtol(p, nullptr, 16);
    p += 2;
  }
  for (unsigned char *p = at, *end = at + size; p < end;) {
    MEMORY_BASIC_INFORMATION i;
    if (!VirtualQuery(p, &i, sizeof i)) break;
    unsigned char* e = std::min(end, (unsigned char*)i.BaseAddress + i.RegionSize);
    if (i.State == MEM_COMMIT &&
        i.Protect & (PAGE_EXECUTE_READ | PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY))
      for (auto q = p; q + n <= e; q++) {
        int k = 0;
        while (k < n && (want[k] < 0 || q[k] == want[k])) k++;
        if (k == n) return q;
      }
    p = e;
  }
  return nullptr;
}
static void secure() {
  if (!take(mono, "mono_unity_get_unitytls_interface", (void**)&lend) ||
      !take(game, "il2cpp_unity_install_unitytls_interface", (void**)&install))
    return;
  attach((void**)&lend, (void*)myLend);
  attach((void**)&install, (void*)myInstall);
  HMODULE u = GetModuleHandleW(L"UnityPlayer.dll");
  MODULEINFO i{};
  if (!u || !GetModuleInformation(GetCurrentProcess(), u, &i, sizeof i)) return;
  for (auto s :
       {"48 8B 0D ?? ?? ?? ?? 48 85 C9 0F 85 DC 01 00 00 48 8B 05 ?? ?? ?? ?? 48 8D 0D ?? ?? ?? ?? "
        "48 89 05 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 89 05",
        "48 8B 0D ?? ?? ?? ?? 48 8B 15 ?? ?? ?? ?? 48 85 C9 0F 85 DC 01 00 00 48 8B 05 ?? ?? ?? ?? "
        "48 8D 0D ?? ?? ?? ?? 48 89 05 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 89 05",
        "48 8B 05 ?? ?? ?? ?? 48 85 C0 0F 85 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 89 05 ?? ?? ?? ?? "
        "48 8D 05 ?? ?? ?? ?? 48 89 05 ?? ?? ?? ?? 48 8D 05 ?? ?? ?? ?? 48 89 05"})
    if (auto p = find((unsigned char*)i.lpBaseOfDll, i.SizeOfImage, s)) {
      ((void (*)())p)();
      note(tls ? "Secure connections: ready" : "Secure connections: asked, not here yet");
      return;
    }
  note("Secure connections: Unity's part wasn't found");
}

typedef void* (*init_t)(const char*);
static init_t init;
typedef void* (*invoke_t)(void*, void*, void**, void**);
static invoke_t invoke;
typedef const char* (*nameof_t)(void*);
static nameof_t nameOf;
static bool run(const char* what) {
  Mono* k = mono_class_from_name(image, "Nebula", "Host");
  Mono* m = k ? mono_class_get_method_from_name(k, what, 0) : nullptr;
  if (!m) {
    note(string("Nebula.Runtime has no ") + what);
    return false;
  }
  Mono* e = nullptr;
  mono_runtime_invoke(m, nullptr, nullptr, &e);
  if (e) {
    trouble(e);
    return false;
  }
  return true;
}
static void* myInvoke(void* m, void* o, void** a, void** e) {
  const char* n = nameOf(m);
  if (n && strstr(n, "Internal_ActiveSceneChanged")) {
    detach((void**)&invoke);
    run("Start");
  }
  return invoke(m, o, a, e);
}
static void* myInit(const char* name) {
  detach((void**)&init);
  string code = utf8(dir + L"\\Nebula\\managed"), etc = utf8(dir + L"\\Nebula\\engine\\etc"),
         root = utf8(dir);
  mono_set_assemblies_path(code.c_str());
  mono_assembly_setrootdir(code.c_str());
  mono_set_config_dir(etc.c_str());
  static char arg[] = "VRChat";
  static char* args[] = {arg, nullptr};
  mono_runtime_set_main_args(1, args);
  domain = mono_jit_init("Nebula");
  if (!domain) {
    note("Mono didn't start");
    return init(name);
  }
  mono_thread_set_main(mono_thread_current());
  mono_domain_set_config(domain, root.c_str(), "Nebula");
  mono_add_internal_call("Nebula.Native::Log", (void*)call_log);
  mono_add_internal_call("Nebula.Native::Attach", (void*)call_attach);
  mono_add_internal_call("Nebula.Native::Detach", (void*)call_detach);
  mono_add_internal_call("Nebula.Native::Folder", (void*)call_folder);
  Mono* a = mono_domain_assembly_open(domain, (code + "\\Nebula.Runtime.dll").c_str());
  image = a ? mono_assembly_get_image(a) : nullptr;
  if (!image) {
    note("Nebula.Runtime.dll didn't load");
    return init(name);
  }
  if (run("Boot")) {
    Mono* k = mono_class_from_name(image, "Nebula", "Host");
    tlsReady = mono_class_get_method_from_name(k, "TlsReady", 0);
    secure();
    attach((void**)&invoke, (void*)myInvoke);
  }
  return init(name);
}

static wstring mine(const wchar_t* what) {
  return wstring(L"Local\\Nebula") + what + std::to_wstring(GetCurrentProcessId());
}
static void ready() {
  if (HANDLE e = OpenEventW(EVENT_MODIFY_STATE, FALSE, mine(L"Ready").c_str())) {
    SetEvent(e);
    CloseHandle(e);
  }
}
static void start() {
  if (HANDLE m = OpenMutexW(SYNCHRONIZE, FALSE, mine(L"Loader").c_str())) {
    CloseHandle(m);
    ready();
    return;
  }
  wchar_t exe[MAX_PATH * 4];
  DWORD n = GetModuleFileNameW(nullptr, exe, MAX_PATH * 4);
  if (!n || n >= MAX_PATH * 4) return;
  wstring file = exe;
  dir = file.substr(0, file.find_last_of(L"\\/"));
  wstring name = file.substr(dir.size() + 1);
  name = name.substr(0, name.find_last_of(L'.'));
  if (!there(dir + L"\\" + name + L"_Data"))
    return;
  if (there(dir + L"\\EasyAntiCheat") || there(dir + L"\\start_protected_game.exe")) return;
  int c = 0;
  bool off = false;
  if (wchar_t** v = CommandLineToArgvW(GetCommandLineW(), &c)) {
    for (int i = 1; i < c; i++)
      if (!wcscmp(v[i], L"--no-mods")) off = true;
    LocalFree(v);
  }
  if (off) return;
  CreateDirectoryW((dir + L"\\Nebula").c_str(), nullptr);
  MoveFileExW((dir + L"\\Nebula\\Nebula.log").c_str(),
              (dir + L"\\Nebula\\Nebula-before.log").c_str(), MOVEFILE_REPLACE_EXISTING);
  book = CreateFileW((dir + L"\\Nebula\\Nebula.log").c_str(), GENERIC_WRITE, FILE_SHARE_READ,
                     nullptr, CREATE_ALWAYS, 0, nullptr);
  note("Nebula's loader 2 in " + utf8(name));
  for (auto p : {L"\\Nebula\\engine\\mono-2.0-bdwgc.dll", L"\\Nebula\\managed\\Nebula.Runtime.dll",
                 L"\\Nebula\\managed\\Nebula.dll", L"\\Nebula\\managed\\UnhollowerBaseLib.dll",
                 L"\\Nebula\\managed\\Assembly-CSharp.dll"})
    if (!there(dir + p)) {
      say(L"Nebula's files aren't complete, so the game starts without it.\nPress Play in Nebula "
          L"Versions to put them back.");
      return;
    }
  game = LoadLibraryW((dir + L"\\GameAssembly.dll").c_str());
  if (!game || !take(game, "il2cpp_init", (void**)&init) ||
      !take(game, "il2cpp_runtime_invoke", (void**)&invoke) ||
      !take(game, "il2cpp_method_get_name", (void**)&nameOf)) {
    note("This game isn't built the way Nebula needs");
    return;
  }
  if (!engine() || MH_Initialize() != MH_OK) {
    say(L"Nebula couldn't be started, so the game starts without it.");
    return;
  }
  if (attach((void**)&init, (void*)myInit)) {
    CreateMutexW(nullptr, FALSE, mine(L"Loader").c_str());
    ready();
  }
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD why, LPVOID) {
  if (why != DLL_PROCESS_ATTACH) return TRUE;
  DisableThreadLibraryCalls(self);
  InitializeCriticalSection(&gate);
  wchar_t sys[MAX_PATH];
  UINT n = GetSystemDirectoryW(sys, MAX_PATH);
  if (!n || n > MAX_PATH - 16) return FALSE;
  HMODULE real = LoadLibraryW((wstring(sys) + L"\\version.dll").c_str());
  if (!real || real == self) return FALSE;
#define TAKE(name, i) nebula_real[i] = GetProcAddress(real, #name);
  ALL(TAKE)
  start();
  return TRUE;
}
