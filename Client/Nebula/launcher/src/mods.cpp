// SPDX-License-Identifier: GPL-3.0-only
#include "core.h"
#include "resource.h"

static const wchar_t* ENGINE_URL =
    L"https://github.com/LavaGang/MelonLoader/releases/download/v0.5.4/MelonLoader.x64.zip";
static const char* ENGINE_SHA = "f5e552d66ddfe4f9bb6c8b727d9ed762ae62fa5dedb534763f1b17f6ac6ee016";
static const wchar_t* READER_URL =
    L"https://github.com/SamboyCoding/Cpp2IL/releases/download/2022.1.0-pre-release.3/"
    L"Cpp2IL-2022.1.0-pre-release.3-Windows-Netframework472.zip";
static const char* READER_SHA = "3be4ca397a412b60c592d11a5f38eef188dc91e6eaf2e1bdc362c19e275f8756";
static const wchar_t* WRITER_URL =
    L"https://github.com/knah/Il2CppAssemblyUnhollower/releases/download/v0.4.18.0/"
    L"Il2CppAssemblyUnhollower.0.4.18.0.zip";
static const char* WRITER_SHA = "b7d6b019e4c9a8020683fea94190423ee1e4235b04bfa85bf085dfb5fef51d2a";
static const wchar_t* UNITY_URL =
    L"https://github.com/LavaGang/MelonLoader.UnityDependencies/releases/download/2019.4.31/"
    L"Managed.zip";
static const char* UNITY_SHA = "902d018b39ce0226de756410910e8943ba2677ef34d8dadda3a8d4c5a6117dd4";
static const wchar_t* MELON_URL =
    L"https://github.com/LavaGang/MelonLoader/releases/download/v0.7.5/MelonLoader.x64.zip";
static const char* MELON_SHA = "d9907a43f57b8301e5564273e06c143b2acff10df1dfa3722f07ef7ad628e9fc";
static const char* FULL =
    "The files couldn't be put in place. Is the drive full, or the game still open?";

static string resource(int id) {
  HRSRC r = FindResourceW(nullptr, MAKEINTRESOURCEW(id), RT_RCDATA);
  if (!r) return "";
  return string((const char*)LockResource(LoadResource(nullptr, r)), SizeofResource(nullptr, r));
}
static bool copyAll(const wstring& from, const wstring& to, bool dllsOnly = false) {
  bool ok = true;
  makeDir(to);
  eachFile(from, [&](const wstring& r, u64) {
    if (dllsOnly && (r.find(L'\\') != wstring::npos || r.size() < 4 ||
                     (_wcsicmp(r.c_str() + r.size() - 4, L".dll") &&
                      _wcsicmp(r.c_str() + r.size() - 3, L".db"))))
      return;
    wstring b = to + L"\\" + r;
    makeDir(b.substr(0, b.find_last_of(L'\\')));
    ok &= !!CopyFileW((from + L"\\" + r).c_str(), b.c_str(), FALSE);
  });
  return ok;
}
static string put(const wstring& part, const wstring& dir) {
  wipe(dir);
  return MoveFileExW(part.c_str(), dir.c_str(), 0) ? "" : FULL;
}

static string engine(const Library& l, Job& j) {
  wstring to = l.tools() + L"\\engine", old = l.tools() + L"\\runtime", part = to + L".parts";
  if (exists(to + L"\\engine\\mono-2.0-bdwgc.dll")) return "";
  string bad = tool(l, j, L"runtime", L"MelonLoader\\MonoMod.Utils.dll", ENGINE_URL, ENGINE_SHA,
                    "Getting Mono, which runs Nebula");
  if (!bad.empty()) return bad;
  wstring m = old + L"\\MelonLoader";
  wipe(part);
  bool ok = copyAll(m + L"\\Dependencies\\MonoBleedingEdge.x64", part + L"\\engine") &&
            copyAll(m + L"\\Managed", part + L"\\managed", true);
  for (auto n : {L"0Harmony", L"Mono.Cecil", L"Mono.Cecil.Mdb", L"Mono.Cecil.Pdb",
                 L"Mono.Cecil.Rocks", L"MonoMod.RuntimeDetour", L"MonoMod.Utils"})
    ok &= !!CopyFileW((m + L"\\" + n + L".dll").c_str(),
                      (part + L"\\managed\\" + n + L".dll").c_str(), FALSE);
  if (!ok || !exists(part + L"\\engine\\mono-2.0-bdwgc.dll")) {
    wipe(part);
    return FULL;
  }
  bad = put(part, to);
  if (bad.empty()) wipe(old);
  return bad;
}

static bool runTool(const wstring& exe, const wstring& args, Job& j) {
  wstring dir = exe.substr(0, exe.find_last_of(L'\\')), c = L"\"" + exe + L"\" " + args;
  SECURITY_ATTRIBUTES sa{sizeof sa, nullptr, TRUE};
  HANDLE log = CreateFileW((exe + L".log").c_str(), GENERIC_WRITE, FILE_SHARE_READ, &sa,
                           CREATE_ALWAYS, 0, nullptr),
         none = CreateFileW(L"NUL", GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, &sa,
                            OPEN_EXISTING, 0, nullptr);
  STARTUPINFOW si{};
  si.cb = sizeof si;
  si.dwFlags = STARTF_USESTDHANDLES;
  si.hStdOutput = si.hStdError = log;
  si.hStdInput = none;
  PROCESS_INFORMATION p{};
  SetEnvironmentVariableW(L"NO_COLOR", L"1");
  bool ok = CreateProcessW(exe.c_str(), &c[0], nullptr, nullptr, TRUE, CREATE_NO_WINDOW, nullptr,
                           dir.c_str(), &si, &p);
  CloseHandle(log);
  CloseHandle(none);
  if (!ok) return false;
  while (WaitForSingleObject(p.hProcess, 200) == WAIT_TIMEOUT)
    if (j.stop) {
      TerminateProcess(p.hProcess, 1);
      WaitForSingleObject(p.hProcess, 5000);
      break;
    }
  DWORD code = 1;
  GetExitCodeProcess(p.hProcess, &code);
  CloseHandle(p.hThread);
  CloseHandle(p.hProcess);
  return !code && !j.stop;
}
static bool classes(const wstring& d) {
  return exists(d + L"\\Assembly-CSharp.dll") && exists(d + L"\\UnhollowerBaseLib.dll") &&
         exists(d + L"\\Il2Cppmscorlib.dll") && exists(d + L"\\UnityEngine.CoreModule.dll");
}
static string make(const Library& l, const Version& v, const wstring& to, Job& j) {
  wstring old = v.dir + L"\\MelonLoader\\Managed";
  if (classes(old)) {
    say(j, "Taking over the classes made before");
    return copyAll(old, to, true) ? "" : FULL;
  }
  string bad;
  wstring t = l.tools(), out = t + L"\\reader\\cpp2il_out", done = t + L"\\classes.part";
  wipe(out);
  wipe(done);
  makeDir(done);
  if (!(bad = tool(l, j, L"reader", L"Cpp2IL.exe", READER_URL, READER_SHA,
                   "Getting what reads the game"))
           .empty() ||
      !(bad = tool(l, j, L"writer", L"AssemblyUnhollower.exe", WRITER_URL, WRITER_SHA,
                   "Getting what writes its classes"))
           .empty() ||
      !(bad = tool(l, j, L"unity", L"UnityEngine.CoreModule.dll", UNITY_URL, UNITY_SHA,
                   "Getting Unity's class list"))
           .empty())
    return bad;
  say(j, "Reading the game, once per version. This takes a minute or two");
  if (!runTool(
          t + L"\\reader\\Cpp2IL.exe",
          L"--game-path \"" + v.dir +
              L"\" --exe-name \"VRChat\" --use-processor attributeinjector --output-as dummydll",
          j) ||
      !exists(out + L"\\Assembly-CSharp.dll"))
    return "The game couldn't be read. What went wrong is in " + narrow(t) +
           "\\reader\\Cpp2IL.exe.log";
  say(j, "Writing its classes, once per version");
  if (!runTool(t + L"\\writer\\AssemblyUnhollower.exe",
               L"\"--input=" + out + L"\" \"--output=" + done + L"\" \"--mscorlib=" + t +
                   L"\\engine\\managed\\mscorlib.dll\" \"--unity=" + t +
                   L"\\unity\" \"--gameassembly=" + v.dir +
                   L"\\GameAssembly.dll\" --add-prefix-to=ICSharpCode --add-prefix-to=Newtonsoft "
                   L"--add-prefix-to=TinyJson --add-prefix-to=Valve.Newtonsoft",
               j) ||
      !classes(done))
    return "The game's classes couldn't be written. What went wrong is in " + narrow(t) +
           "\\writer\\AssemblyUnhollower.exe.log";
  bool ok = copyAll(done, to, true);
  wipe(done);
  wipe(out);
  return ok ? "" : FULL;
}

static void moveIn(const Library& l, const Version& v) {
  wstring to = v.dir + L"\\UserData\\";
  if (exists(to + L"LegacyEndpoint.txt")) return;
  const Version* from = nullptr;
  for (auto& o : l.all)
    if (o.id != v.id && !o.dir.empty() && exists(o.dir + L"\\UserData\\LegacyEndpoint.txt") &&
        (!from || o.used > from->used))
      from = &o;
  if (!from) return;
  makeDir(v.dir + L"\\UserData");
  eachFile(from->dir + L"\\UserData", [&](const wstring& r, u64) {
    bool mine = !_wcsnicmp(r.c_str(), L"Nebula", 6) ||
                !_wcsicmp(r.c_str(), L"LegacyEndpoint.txt") ||
                !_wcsicmp(r.c_str(), L"MelonPreferences.cfg");
    if (!mine || !_wcsnicmp(r.c_str(), L"NebulaCache\\", 12) ||
        r.find(L"\\.loaded\\") != wstring::npos || !_wcsicmp(r.c_str(), L"LegacyEndpoint.txt"))
      return;
    wstring b = to + r;
    if (size_t k = r.find_last_of(L'\\'); k != wstring::npos) makeDir(to + r.substr(0, k));
    CopyFileW((from->dir + L"\\UserData\\" + r).c_str(), b.c_str(), TRUE);
  });
  CopyFileW((from->dir + L"\\UserData\\LegacyEndpoint.txt").c_str(),
            (to + L"LegacyEndpoint.txt").c_str(), TRUE);
}
static bool ours(const string& dll) {
  return dll.find("Nebula Versions loader") != string::npos;
}
static bool melon(const string& dll) {
  return dll.find("MelonLoader\\Dependencies\\Bootstrap.dll") != string::npos ||
         dll.find("MelonLoader.Bootstrap") != string::npos;
}
static string melonTool(const Library& l, Job& j) {
  return tool(l, j, L"melon75", L"MelonLoader\\net6\\MelonLoader.dll", MELON_URL, MELON_SHA,
              "Getting MelonLoader, which runs the redirect");
}
static string melonSetup(const Library& l, const Version& v, Job& j) {
  string bad = melonTool(l, j);
  if (!bad.empty()) return bad;
  wstring from = l.tools() + L"\\melon75", loader = v.dir + L"\\winhttp.dll";
  wstring mlDir = v.dir + L"\\MelonLoader", mlStamp = mlDir + L"\\.nebula-ml";
  string tag = MELON_SHA;
  if (readFile(mlStamp) != tag) {
    say(j, "Putting MelonLoader in");
    wipe(mlDir);
    if (!copyAll(from + L"\\MelonLoader", mlDir)) return FULL;
    writeFile(mlStamp, tag.data(), tag.size());
  }
  moveIn(l, v);
  makeDir(v.dir + L"\\Mods");
  string mod = resource(RES_REDIRECT);
  if (mod.empty()) return "The redirect mod is missing from this program.";
  wstring modPath = v.dir + L"\\Mods\\NebulaRedirect.dll";
  if (readFile(modPath) != mod && !writeFile(modPath, mod.data(), mod.size()))
    return "Close the game first, then try again.";
  wstring stale = v.dir + L"\\version.dll";
  if (melon(readFile(stale))) {
    DeleteFileW(stale.c_str());
    if (exists(stale + L".before")) MoveFileW((stale + L".before").c_str(), stale.c_str());
  }
  string proxy = readFile(from + L"\\winhttp.dll");
  if (proxy.empty()) return FULL;
  if (readFile(loader) != proxy && !writeFile(loader, proxy.data(), proxy.size()))
    return "Close the game first, then try again.";
  return "";
}
static string melonOff(const Version& v) {
  wstring loader = v.dir + L"\\winhttp.dll";
  wstring stale = v.dir + L"\\version.dll";
  if (melon(readFile(stale))) {
    DeleteFileW(stale.c_str());
    if (exists(stale + L".before")) MoveFileW((stale + L".before").c_str(), stale.c_str());
  }
  if (!melon(readFile(loader))) return "";
  if (!DeleteFileW(loader.c_str())) return "Close the game first, then try again.";
  return "";
}
string prepare(const Library& l, const Version& v, Job& j) {
  if (v.guarded)
    return v.mods ? melonSetup(l, v, j)
                  : melonOff(v);
  wstring gate = v.dir + L"\\version.dll", before = gate + L".before",
          aside = gate + L".melonloader", n = v.dir + L"\\Nebula";
  bool fit = fits(v);
  auto away = [&](const wstring& p) {
    return !!MoveFileExW(p.c_str(), aside.c_str(), MOVEFILE_REPLACE_EXISTING);
  };
  if (fit && exists(before) && melon(readFile(before))) away(before);
  string now = readFile(gate);
  if (fit && melon(now)) {
    if (!away(gate)) return "Close the game first, then try again.";
    now.clear();
  }
  if (!fit || !v.mods) {
    if (ours(now)) {
      if (!DeleteFileW(gate.c_str())) return "Close the game first, then try again.";
      if (exists(before)) MoveFileW(before.c_str(), gate.c_str());
    }
    return "";
  }
  string bad = engine(l, j);
  if (!bad.empty()) return bad;
  wstring from = l.tools() + L"\\engine", code = n + L"\\managed", part = n + L"\\managed.part";
  if (!exists(n + L"\\engine\\mono-2.0-bdwgc.dll") ||
      !exists(n + L"\\engine\\MonoPosixHelper.dll")) {
    say(j, "Putting Mono in");
    if (!copyAll(from + L"\\engine", n + L"\\engine")) return FULL;
  }
  WIN32_FILE_ATTRIBUTE_DATA g{};
  GetFileAttributesExW((v.dir + L"\\GameAssembly.dll").c_str(), GetFileExInfoStandard, &g);
  string stamp =
      "classes 1 for " + std::to_string(g.nFileSizeLow);
  if (!classes(code) || readFile(code + L"\\made-for.txt") != stamp) {
    wipe(part);
    if (!copyAll(from + L"\\managed", part)) return FULL;
    if (!(bad = make(l, v, part, j)).empty()) {
      wipe(part);
      return bad;
    }
    writeFile(part + L"\\made-for.txt", stamp.data(), stamp.size());
    if (!(bad = put(part, code)).empty()) return bad;
  }
  moveIn(l, v);
  say(j, "Putting Nebula in");
  struct {
    int id;
    wstring to;
  } files[] = {{RES_RUNTIME, code + L"\\Nebula.Runtime.dll"},
               {RES_MOD, code + L"\\Nebula.dll"},
               {RES_LOADER, n + L"\\Nebula.Loader.dll"},
               {RES_LOADER, gate}};
  for (auto& f : files) {
    string s = resource(f.id), had = readFile(f.to);
    if (s == had) continue;
    if (f.to == gate && !had.empty() && !ours(had))
      MoveFileExW(gate.c_str(), before.c_str(), MOVEFILE_REPLACE_EXISTING);
    if (!writeFile(f.to, s.data(), s.size())) return "Close the game first, then try again.";
  }
  return "";
}

string enter(HANDLE game, DWORD id, const wstring& dll) {
  HANDLE ready =
      CreateEventW(nullptr, TRUE, FALSE, (L"Local\\NebulaReady" + std::to_wstring(id)).c_str());
  size_t n = (dll.size() + 1) * sizeof(wchar_t);
  void* p = VirtualAllocEx(game, nullptr, n, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
  HANDLE t = nullptr;
  if (p && WriteProcessMemory(game, p, dll.c_str(), n, nullptr))
    t = CreateRemoteThread(game, nullptr, 0,
                           (LPTHREAD_START_ROUTINE)(void*)GetProcAddress(
                               GetModuleHandleW(L"kernel32"), "LoadLibraryW"),
                           p, 0, nullptr);
  DWORD why = t ? 0 : GetLastError();
  if (t) {
    WaitForSingleObject(t, 120000);
    CloseHandle(t);
  }
  bool ok = ready && WaitForSingleObject(ready, 0) == WAIT_OBJECT_0;
  if (ready) CloseHandle(ready);
  if (ok) return "";
  return why ? "Windows didn't let Nebula into the game (error " + std::to_string(why) +
                   "). Your antivirus may be in the way."
             : "Nebula didn't start, so the game was closed. Nebula.log in the Nebula folder says "
               "why; without one, your antivirus may be in the way.";
}
