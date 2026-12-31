// SPDX-License-Identifier: GPL-3.0-only
#include "core.h"
#include <algorithm>
#include <map>
#include <set>
#include <ctime>
#include <shlobj.h>

static string get(const wstring& ini, const wstring& sec, const wchar_t* k) {
  wchar_t b[2048];
  GetPrivateProfileStringW(sec.c_str(), k, L"", b, 2048, ini.c_str());
  return narrow(b);
}
static void put(const wstring& ini, const wstring& sec, const wchar_t* k, const string& v) {
  WritePrivateProfileStringW(sec.c_str(), k, wide(v).c_str(), ini.c_str());
}
static bool plain(const wstring& s) {
  return std::all_of(s.begin(), s.end(), [](wchar_t c) { return c < 127; });
}
static wstring ini(const Library& l) {
  return l.home + L"\\versions.ini";
}

void look(Version& v) {
  if (v.kind == Kind::Steam) {
    v.ready = true;
    return;
  }
  v.partial = exists(v.dir + L"\\.nebula-partial");
  v.ready = !v.partial && exists(v.dir + L"\\VRChat.exe");
  v.guarded = false;
  if (!v.ready) return;
  auto b = findBuild(readFile(v.dir + L"\\VRChat_Data\\globalgamemanagers", 32 << 20));
  if (b.number) {
    v.build = b.number;
    v.name = b.name;
  }
  v.guarded = v.build >= 1213 || exists(v.dir + L"\\EasyAntiCheat") ||
              exists(v.dir + L"\\start_protected_game.exe");
}
void Library::load() {
  if (home.empty()) {
    wchar_t e[MAX_PATH];
    if (GetEnvironmentVariableW(L"NEBULA_VERSIONS_HOME", e, MAX_PATH))
      home = e;
    else {
      PWSTR p = nullptr;
      SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &p);
      home = wstring(p ? p : L"C:") + L"\\NebulaVersions";
      CoTaskMemFree(p);
    }
  }
  makeDir(home);
  auto f = ini(*this);
  if (!exists(f)) {
    const unsigned char bom[] = {0xFF, 0xFE};
    writeFile(f, bom, 2);
  }
  root = wide(get(f, L"settings", L"library"));
  if (root.empty()) root = plain(home) ? home + L"\\library" : L"C:\\NebulaVersions";
  account = get(f, L"settings", L"steam");
  all.clear();
  Version s;
  s.id = L"steam";
  s.kind = Kind::Steam;
  s.name = "Current VRChat";
  s.about = "Opens through Steam, without mods";
  all.push_back(s);
  Version a;
  a.id = L"1201";
  a.kind = Kind::Known;
  a.name = "2022.2.1";
  a.build = 1201;
  a.about = "Works with Nebula";
  all.push_back(a);
  Version b;
  b.id = L"1207";
  b.kind = Kind::Known;
  b.name = "Build 1207";
  b.build = 1207;
  b.manifest = "1831754904438111685";
  b.about = "The last one before anti-cheat, works with Nebula";
  all.push_back(b);
  std::vector<wchar_t> names(32768);
  GetPrivateProfileSectionNamesW(names.data(), (DWORD)names.size(), f.c_str());
  for (wchar_t* p = names.data(); *p; p += wcslen(p) + 1) {
    wstring sec = p;
    if (sec.compare(0, 8, L"version ")) continue;
    wstring id = sec.substr(8);
    Version* v = find(id);
    if (!v) {
      Version n;
      n.id = id;
      all.push_back(n);
      v = &all.back();
    }
    auto t = get(f, sec, L"name");
    if (!t.empty()) v->name = t;
    t = get(f, sec, L"manifest");
    if (!t.empty()) v->manifest = t;
    if (int n = atoi(get(f, sec, L"build").c_str())) v->build = n;
    v->dir = wide(get(f, sec, L"folder"));
    v->adopted = !v->dir.empty();
    v->mods = get(f, sec, L"mods") != "0";
    v->vr = get(f, sec, L"vr") == "1";
    v->used = atoll(get(f, sec, L"used").c_str());
  }
  for (auto& v : all) {
    if (v.dir.empty() && v.kind != Kind::Steam) v.dir = root + L"\\" + v.id;
    look(v);
  }
  std::stable_sort(all.begin() + 1, all.end(),
                   [](const Version& x, const Version& y) { return x.build > y.build; });
  measure();
}
Version* Library::find(const wstring& id) {
  for (auto& v : all)
    if (v.id == id) return &v;
  return nullptr;
}
void Library::save(const Version& v) {
  auto f = ini(*this);
  wstring s = L"version " + v.id;
  put(f, s, L"name", v.name);
  put(f, s, L"manifest", v.manifest);
  put(f, s, L"build", std::to_string(v.build));
  put(f, s, L"folder", v.adopted ? narrow(v.dir) : "");
  put(f, s, L"mods", v.mods ? "1" : "0");
  put(f, s, L"vr", v.vr ? "1" : "0");
  put(f, s, L"used", std::to_string(v.used));
}
void Library::keep(const char* k, const string& v) {
  put(ini(*this), L"settings", wide(k).c_str(), v);
}

static bool info(const wstring& p, BY_HANDLE_FILE_INFORMATION& i) {
  HANDLE h = CreateFileW(p.c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                         nullptr, OPEN_EXISTING, 0, nullptr);
  if (h == INVALID_HANDLE_VALUE) return false;
  bool ok = GetFileInformationByHandle(h, &i);
  CloseHandle(h);
  return ok;
}
typedef std::pair<DWORD, u64> Same;
static Same same(const BY_HANDLE_FILE_INFORMATION& i) {
  return {i.dwVolumeSerialNumber, (u64)i.nFileIndexHigh << 32 | i.nFileIndexLow};
}
void Library::measure() {
  std::map<Same, std::pair<u64, int>> seen;
  std::map<wstring, std::set<Same>> of;
  disk = 0;
  for (auto& v : all) {
    v.size = v.own = 0;
    if (v.kind == Kind::Steam || !isDir(v.dir)) continue;
    auto& mine = of[v.id];
    eachFile(v.dir, [&](const wstring& r, u64 n) {
      BY_HANDLE_FILE_INFORMATION i;
      v.size += n;
      if (!info(v.dir + L"\\" + r, i)) {
        v.own += n;
        disk += n;
        return;
      }
      auto k = same(i);
      if (!mine.insert(k).second) return;
      auto& s = seen[k];
      s.first = n;
      s.second++;
    });
  }
  for (auto& s : seen) disk += s.second.first;
  for (auto& v : all)
    for (auto& k : of[v.id])
      if (seen[k].second == 1) v.own += seen[k].first;
}

bool partialMark(const wstring& dir, bool on) {
  wstring p = dir + L"\\.nebula-partial";
  if (on) {
    makeDir(dir);
    return writeFile(p, "1", 1);
  }
  return DeleteFileW(p.c_str()) || !exists(p);
}
static bool shared(const wstring& r) {
  size_t i = r.find(L'\\');
  if (i == wstring::npos)
    return r != L"version.dll" && r.compare(0, 12, L"version.dll.") && r != L".nebula-partial" &&
           r != L"steam_appid.txt";
  wstring d = r.substr(0, i);
  if (d == L".DepotDownloader") return false;
  for (auto n : {L"Nebula", L"MelonLoader", L"Mods", L"Plugins", L"UserData", L"UserLibs", L"Logs"})
    if (!_wcsicmp(d.c_str(), n)) return false;
  return true;
}
void seed(const Library& l, const Version& v) {
  makeDir(v.dir);
  const Version* from = nullptr;
  auto gap = [&](const Version& x) {
    return (v.build ? abs(x.build - v.build) : 0) + (x.adopted ? 5000 : 0);
  };
  for (auto& x : l.all)
    if (x.kind != Kind::Steam && x.id != v.id && x.ready && (!from || gap(x) < gap(*from)))
      from = &x;
  if (!from) return;
  bool list = exists(from->dir + L"\\.DepotDownloader\\depot.config");
  wstring c = from->dir + L"\\.DepotDownloader";
  eachFile(from->dir, [&](const wstring& r, u64) {
    if (!shared(r)) return;
    wstring a = from->dir + L"\\" + r, b = v.dir + L"\\" + r;
    makeDir(b.substr(0, b.find_last_of(L'\\')));
    if (!list || !CreateHardLinkW(b.c_str(), a.c_str(), nullptr))
      CopyFileW(a.c_str(), b.c_str(), FALSE);
  });
  if (list) {
    makeDir(v.dir + L"\\.DepotDownloader");
    eachFile(c, [&](const wstring& r, u64) {
      if (r.find(L'\\') == wstring::npos)
        CopyFileW((c + L"\\" + r).c_str(), (v.dir + L"\\.DepotDownloader\\" + r).c_str(), FALSE);
    });
  }
}
void unshare(const wstring& dir) {
  std::vector<wstring> f;
  eachFile(dir, [&](const wstring& r, u64) {
    BY_HANDLE_FILE_INFORMATION i;
    if (info(dir + L"\\" + r, i) && i.nNumberOfLinks > 1) f.push_back(dir + L"\\" + r);
  });
  for (auto& p : f) {
    wstring t = p + L".own";
    if (CopyFileW(p.c_str(), t.c_str(), FALSE))
      MoveFileExW(t.c_str(), p.c_str(), MOVEFILE_REPLACE_EXISTING);
  }
}
static bool equal(const wstring& a, const wstring& b) {
  HANDLE x = CreateFileW(a.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                         FILE_FLAG_SEQUENTIAL_SCAN, nullptr),
         y = CreateFileW(b.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                         FILE_FLAG_SEQUENTIAL_SCAN, nullptr);
  bool ok = x != INVALID_HANDLE_VALUE && y != INVALID_HANDLE_VALUE;
  static thread_local std::vector<char> p(1 << 20), q(1 << 20);
  DWORD n = 1, m = 1;
  while (ok) {
    if (!ReadFile(x, p.data(), 1 << 20, &n, nullptr) ||
        !ReadFile(y, q.data(), 1 << 20, &m, nullptr) || n != m)
      ok = false;
    else if (!n)
      break;
    else
      ok = !memcmp(p.data(), q.data(), n);
  }
  if (x != INVALID_HANDLE_VALUE) CloseHandle(x);
  if (y != INVALID_HANDLE_VALUE) CloseHandle(y);
  return ok;
}
void share(const Library& l, const Version& v) {
  std::vector<std::pair<wstring, u64>> f;
  eachFile(v.dir, [&](const wstring& r, u64 n) {
    if (n && shared(r)) f.push_back({r, n});
  });
  for (auto& e : f)
    for (auto& x : l.all) {
      if (x.kind == Kind::Steam || x.id == v.id || !x.ready || x.adopted) continue;
      wstring a = x.dir + L"\\" + e.first, b = v.dir + L"\\" + e.first;
      BY_HANDLE_FILE_INFORMATION i, k;
      if (!info(a, i) || !info(b, k) || ((u64)i.nFileSizeHigh << 32 | i.nFileSizeLow) != e.second)
        continue;
      if (same(i) == same(k)) break;
      if (!equal(a, b)) continue;
      wstring t = b + L".same";
      DeleteFileW(t.c_str());
      if (CreateHardLinkW(t.c_str(), a.c_str(), nullptr) &&
          !MoveFileExW(t.c_str(), b.c_str(), MOVEFILE_REPLACE_EXISTING))
        DeleteFileW(t.c_str());
      break;
    }
}

string Library::add(const string& typed, wstring& id) {
  Version* into = id.empty() ? nullptr : find(id);
  id.clear();
  string m;
  for (char c : typed)
    if (isdigit((unsigned char)c)) m += c;
  if (m.size() < 15 || m.size() > 20) return "A manifest number has 15 to 20 digits";
  for (auto& v : all)
    if (v.manifest == m) {
      id = v.id;
      return "";
    }
  if (into) {
    into->manifest = m;
    save(*into);
    id = into->id;
    return "";
  }
  id = L"m" + wide(m);
  Version v;
  v.id = id;
  v.name = "Version " + m.substr(0, 6) + "...";
  v.manifest = m;
  v.dir = root + L"\\" + id;
  all.push_back(v);
  save(v);
  return "";
}
string Library::adopt(const wstring& d, wstring& id) {
  wstring dir = d;
  if (!exists(dir + L"\\VRChat.exe")) return "There's no VRChat.exe in that folder";
  if (dir.find(L"\\steamapps\\common\\") != wstring::npos)
    return "That's the one Steam keeps up to date. Copy it somewhere else first";
  for (auto& v : all)
    if (!_wcsicmp(v.dir.c_str(), dir.c_str()) && v.ready) {
      id = v.id;
      return "";
    }
  Version v;
  v.dir = dir;
  v.adopted = true;
  look(v);
  if (!v.build) v.name = "VRChat";
  Version* known = v.build ? find(std::to_wstring(v.build)) : nullptr;
  if (known && !known->ready && !known->partial) {
    known->dir = dir;
    known->adopted = true;
    look(*known);
    save(*known);
    id = known->id;
    measure();
    return "";
  }
  id = L"f" + std::to_wstring((long long)time(nullptr));
  v.id = id;
  v.about = "Your own folder";
  all.push_back(v);
  save(v);
  measure();
  return "";
}
void Library::remove(const wstring& id) {
  Version* v = find(id);
  if (!v || v->kind == Kind::Steam) return;
  if (!v->adopted && isDir(v->dir) && v->dir.size() > root.size() + 1 &&
      !v->dir.compare(0, root.size(), root))
    wipe(v->dir);
  WritePrivateProfileStringW((L"version " + id).c_str(), nullptr, nullptr, ini(*this).c_str());
  if (v->kind == Kind::Known) {
    v->adopted = false;
    v->dir = root + L"\\" + id;
    look(*v);
  } else
    all.erase(all.begin() + (v - all.data()));
  measure();
}
bool Library::move(const wstring& to) {
  for (auto& v : all)
    if (!v.adopted && v.kind != Kind::Steam && (v.ready || v.partial)) return false;
  if (!plain(to)) return false;
  root = to;
  keep("library", narrow(to));
  for (auto& v : all)
    if (!v.adopted && v.kind != Kind::Steam) v.dir = root + L"\\" + v.id;
  return true;
}
