// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <windows.h>
#include <atomic>
#include <functional>
#include <mutex>
#include <string>
#include <vector>
using std::string;
using std::wstring;
typedef unsigned long long u64;

wstring wide(const string& s);
string narrow(const wstring& s);
bool exists(const wstring& p);
bool isDir(const wstring& p);
void makeDir(const wstring& p);
bool wipe(const wstring& dir);
string readFile(const wstring& p, u64 most = ~0ull);
bool writeFile(const wstring& p, const void* d, size_t n);
void eachFile(const wstring& dir, const std::function<void(const wstring& rel, u64 size)>& f,
              const wstring& sub = L"");
string sha256(const string& data);
string fetch(const wstring& url, const string& sha, string& out,
             const std::function<void(u64 now, u64 all)>& tell, const std::atomic<bool>& stop);
bool unzip(const string& zip, const wstring& to);
string sizeText(u64 b);
string pretty(double b);

struct Built {
  string name;
  int number = 0;
};
Built findBuild(const string& data);
struct Qr {
  int side = 0;
  std::vector<char> dark;
  bool at(int x, int y) const { return dark[y * side + x]; }
};
struct Heard {
  double percent = -1;
  string status, trouble, account;
  Qr qr;
  bool wantsPassword = false, total = false, scanned = false;
  u64 fetched = 0;
  void eat(const char* d, size_t n);
  void line(string s);

 private:
  string part;
  int rows = 0, width = 0;
  std::vector<string> grid;
};

enum class Kind { Steam, Known, Mine };
struct Version {
  wstring id;
  Kind kind = Kind::Mine;
  string name, about, manifest;
  int build = 0;
  wstring dir;
  bool ready = false, partial = false, guarded = false, adopted = false, mods = true, vr = false;
  long long used = 0;
  u64 size = 0, own = 0;
};
struct Library {
  wstring home, root;
  string account;
  std::vector<Version> all;
  u64 disk = 0;
  void load();
  void save(const Version& v);
  void keep(const char* key, const string& value);
  void measure();
  Version* find(const wstring& id);
  string add(const string& manifest, wstring& id);
  string adopt(const wstring& dir, wstring& id);
  void remove(const wstring& id);
  bool move(const wstring& to);
  wstring tools() const { return home + L"\\tools"; }
};
void seed(const Library& l, const Version& v);
void unshare(const wstring& dir);
void share(const Library& l, const Version& v);
bool partialMark(const wstring& dir, bool on);
void look(Version& v);

struct Job {
  std::mutex m;
  std::atomic<bool> stop{false}, running{false};
  wstring id;
  string text, trouble, done, account;
  double percent = -1;
  Qr qr;
  u64 fetched = 0, rate = 0;
};
void say(Job& j, const string& text, double percent = -1);
string tool(const Library& l, Job& j, const wchar_t* name, const wchar_t* there, const wchar_t* url,
            const char* sha, const char* what);
void download(Library l, wstring id, Job& j, HWND tell);
inline bool fits(const Version& v) {
  return !v.guarded && (v.build == 1201 || v.build == 1207);
}
string prepare(const Library& l, const Version& v, Job& j);
string enter(HANDLE game, DWORD id, const wstring& dll);
string play(const Library& l, const Version& v);
enum { WM_JOB = WM_APP + 1 };
