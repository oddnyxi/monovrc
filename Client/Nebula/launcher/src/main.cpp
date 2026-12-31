// SPDX-License-Identifier: GPL-3.0-only
#include "ui.h"
#include "resource.h"
#include <chrono>
#include <cmath>
#include <ctime>
#include <dwmapi.h>
#include <shlobj.h>
#include <thread>
#include <windowsx.h>

static const float W = 1180, H = 760, SX = 684, SW = W - 704;
static Ui ui;
static Library lib;
static Job job;
static std::thread worker;
static wstring chosen;
static string note;
static double noteTill = 0;
static bool noteBad = true;
static string armed;
static double armedTill = 0;
static bool adding = false;
static wstring addFor;
static string typed;
static int from = 0;
static double now() {
  static auto t = std::chrono::steady_clock::now();
  return std::chrono::duration<double>(std::chrono::steady_clock::now() - t).count();
}
static void say(const string& s, bool bad = true) {
  note = s;
  noteBad = bad;
  noteTill = now() + 9;
  InvalidateRect(ui.wnd, nullptr, FALSE);
}
static Version* cur() {
  auto v = lib.find(chosen);
  return v ? v : &lib.all[0];
}
static string ago(long long t) {
  if (!t) return "";
  long long d = time(nullptr) - t;
  auto many = [](long long n, const char* w) {
    return "used " + std::to_string(n) + " " + w + (n == 1 ? " ago" : "s ago");
  };
  return d < 300      ? "used just now"
         : d < 3600   ? many(d / 60, "minute")
         : d < 86400  ? many(d / 3600, "hour")
         : d < 172800 ? "used yesterday"
                      : many(d / 86400, "day");
}
static bool busy(const Version& v) {
  return job.running && job.id == v.id;
}

static wstring pick(const wchar_t* title) {
  wstring r;
  IFileOpenDialog* d;
  if (FAILED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_ALL, IID_IFileOpenDialog,
                              (void**)&d)))
    return r;
  DWORD o;
  d->GetOptions(&o);
  d->SetOptions(o | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM);
  d->SetTitle(title);
  if (SUCCEEDED(d->Show(ui.wnd))) {
    IShellItem* i;
    if (SUCCEEDED(d->GetResult(&i))) {
      PWSTR p;
      if (SUCCEEDED(i->GetDisplayName(SIGDN_FILESYSPATH, &p))) {
        r = p;
        CoTaskMemFree(p);
      }
      i->Release();
    }
  }
  d->Release();
  return r;
}
static void open(const wstring& p) {
  ShellExecuteW(ui.wnd, L"open", p.c_str(), nullptr, nullptr, SW_SHOW);
}
static void adopt() {
  auto d = pick(L"The folder with VRChat.exe in it");
  if (d.empty()) return;
  wstring id;
  auto bad = lib.adopt(d, id);
  if (!bad.empty()) return say(bad);
  chosen = id;
  adding = false;
  say("Added. It stays where it is", false);
}
static void add() {
  wstring id = addFor;
  auto bad = lib.add(typed, id);
  if (!bad.empty()) return say(bad);
  chosen = id;
  adding = false;
  typed.clear();
}
static void work(std::function<void()> f) {
  if (worker.joinable()) worker.join();
  worker = std::thread(f);
}
static void get() {
  auto v = cur();
  if (job.running) return say("One at a time: another version is still on its way");
  if (v->adopted) {
    v->adopted = false;
    v->dir = lib.root + L"\\" + v->id;
    look(*v);
    lib.save(*v);
  }
  job.id = v->id;
  job.stop = false;
  job.running = true;
  {
    std::lock_guard<std::mutex> g(job.m);
    job.trouble = job.done = "";
    job.text = "";
    job.percent = -1;
    job.rate = 0;
    job.qr = Qr();
  }
  wstring id = v->id;
  HWND w = ui.wnd;
  Library l = lib;
  work([l, id, w] { download(l, id, job, w); });
  note = "";
}
static void start() {
  auto v = cur();
  if (job.running) return say("One at a time: something is still on its way");
  job.id = v->id;
  job.stop = false;
  job.running = true;
  {
    std::lock_guard<std::mutex> g(job.m);
    job.trouble = job.done = "";
    job.text = "Starting";
    job.percent = -1;
    job.rate = 0;
  }
  Version c = *v;
  HWND w = ui.wnd;
  Library l = lib;
  work([l, c, w] {
    string bad = c.kind == Kind::Steam ? "" : prepare(l, c, job);
    if (bad.empty() && !job.stop) bad = play(l, c);
    {
      std::lock_guard<std::mutex> g(job.m);
      job.trouble = job.stop ? "" : bad;
      job.done = bad.empty() && !job.stop ? "Started" : "";
    }
    job.running = false;
    PostMessageW(w, WM_JOB, bad.empty() ? 2 : 1, 0);
  });
  note = "";
}
static bool twice(const string& id, const string& ask) {
  if (armed == id && now() < armedTill) {
    armed = "";
    return true;
  }
  armed = id;
  armedTill = now() + 4;
  say(ask);
  return false;
}

static void key(const string& id, const string& s, float x, float y, float w, float h,
                std::function<void()> act, bool main = false, const char* icon = nullptr) {
  float k = ui.area(id, x, y, w, h, act), size = main ? 23 : 18;
  ui.box(x, y, w, h, 10, main ? mix(hex(0xe2e2e6), White, k) : mix(hex(0x1d1d21), Over, k));
  Col c = main ? Back : White;
  float iw = icon ? 34 : 0;
  if (icon) {
    float tw = 0;
    {
      tw = std::min((float)s.size() * size * .53f, w - 60);
    }
    ui.icon(icon, x + (w - tw - iw) / 2, y + (h - 22) / 2, 22, c);
    ui.text(s, x + (w - tw - iw) / 2 + iw, y, w - (w - tw - iw) / 2 - iw, h, size, c, Left, 600);
  } else
    ui.text(s, x + 8, y, w - 16, h, size, c, Middle, 600);
}
static void flip(const string& id, float y, const string& s, const string& about, bool on, bool can,
                 std::function<void()> act) {
  float x = SX + 16, w = SW - 32, k = can ? ui.area(id, x, y, w, 76, act) : 0;
  ui.box(x, y, w, 76, 12, mix(hex(0x1f1f23, 0), hex(0x1f1f23), k));
  float a = can ? 1.f : .45f;
  auto f = [&](Col c) {
    c.a *= a;
    return c;
  };
  ui.text(s, x + 16, y + 11, w - 110, 28, 20, f(White), Left, 600);
  ui.text(about, x + 16, y + 40, w - 110, 24, 15, f(Dim));
  float t = ui.ease("f:" + id, on ? 1.f : 0.f, 16);
  ui.box(x + w - 80, y + 20, 62, 36, 18, f(mix(Edge, White, t)));
  ui.box(x + w - 75 + 26 * t, y + 25, 26, 26, 13, f(mix(Dim, Back, t)));
}
static void phaseTile(const Version& v, float x, float y, float s) {
  int n = 0, at = 0;
  for (auto& o : lib.all)
    if (o.kind != Kind::Steam) {
      n++;
      if (o.build < v.build) at++;
    }
  float p = v.kind == Kind::Steam ? 1
            : n < 2               ? .5f
                    : .18f + .64f * at / (n - 1);
  ui.box(x, y, s, s, s / 2, hex(0x202026));
  ui.moon(x + s / 2, y + s / 2, s * .3f, p, v.ready ? White : hex(0x6d6d77), hex(0x33333b));
}

static void rows() {
  const int most = 5;
  int n = (int)lib.all.size();
  float top = 148, x = 48;
  ui.text("Choose a version", x, top - 4, 300, 34, 19, Dim, Left, 600);
  if (from > std::max(0, n - most)) from = std::max(0, n - most);
  if (n > most)
    ui.text(std::to_string(from + 1) + " to " + std::to_string(std::min(n, from + most)) + " of " +
                std::to_string(n),
            x + 288, top - 4, 300, 34, 16, Dim, Right);
  float y = top + 40;
  for (int i = from; i < std::min(n, from + most); i++, y += 86) {
    auto& v = lib.all[i];
    wstring id = v.id;
    string k = "row" + narrow(id);
    bool on = cur()->id == id,
         can = v.kind != Kind::Steam && (v.ready || v.partial || v.kind == Kind::Mine) && !busy(v);
    float w = can ? 512 : 588;
    float h = ui.area(k, x, y, w, 76, [id] {
      chosen = id;
      note = "";
      armed = "";
    });
    float s = ui.ease("s" + k, on ? 1.f : 0.f);
    ui.box(x, y, w, 76, 10, mix(mix(Card, hex(0x1f1f23), s), Over, h));
    if (s > .01f) ui.edge(x, y, w, 76, 10, hex(0xf4f4f5, s * .85f), 2);
    phaseTile(v, x + 14, y + 11, 54);
    ui.text(v.name, x + 84, y + 12, w - 100, 30, 21, White, Left, 600);
    string sub;
    if (busy(v)) {
      std::lock_guard<std::mutex> g(job.m);
      sub = job.text + (job.percent >= 0 ? ", " + std::to_string((int)job.percent) + "%" : "");
    } else if (v.kind == Kind::Steam)
      sub = v.about;
    else {
      sub = !v.build                                       ? ""
            : v.name == "Build " + std::to_string(v.build) ? v.about
                                                           : "Build " + std::to_string(v.build);
      string t = v.ready              ? ago(v.used)
                 : v.partial          ? "partly downloaded"
                 : v.manifest.empty() ? "not here yet"
                                      : "not downloaded";
      if (!t.empty()) sub += (sub.empty() ? "" : ", ") + t;
      if (sub.empty()) sub = "Ready";
      sub[0] = (char)toupper(sub[0]);
    }
    ui.text(sub, x + 84, y + 41, w - 100, 24, 15, Dim);
    if (can) {
      float q = ui.area("x" + k, x + 520, y, 68, 76, [id] {
        auto v = lib.find(id);
        if (!v ||
            !twice("x" + narrow(id),
                   v->adopted ? "Press the cross again to take it off the list. The folder stays"
                   : v->ready || v->partial ? "Press the cross again to delete " + v->name
                                            : "Press the cross again to take it off the list"))
          return;
        if (busy(*v)) return say("Stop it first");
        if (chosen == id) chosen = L"steam";
        lib.remove(id);
        say("Gone", false);
      });
      ui.box(x + 520, y, 68, 76, 10, mix(Card, Over, q));
      ui.icon("close", x + 543, y + 27, 22, mix(Dim, White, q));
    }
  }
  key("add", "Add a version", 48, 634, 288, 64, [] {
    adding = true;
    addFor = L"";
    note = typed = "";
  });
  key("own", "Use a folder", 348, 634, 288, 64, adopt);
}

static void side() {
  ui.box(SX, 20, SW, H - 40, 14, Bar);
  auto v = cur();
  float x = SX + 32, w = SW - 64;
  ui.text(v->name, x, 40, w - 90, 44, 31, White, Left, 700);
  bool here = v->ready, b = busy(*v);
  string sub = v->kind == Kind::Steam ? "The one Steam keeps up to date"
               : v->build             ? (v->name == "Build " + std::to_string(v->build)
                                             ? "Summer 2022"
                                             : "Build " + std::to_string(v->build)) +
                                (v->build == 1201   ? ", works with Nebula"
                                 : v->build == 1207 ? ", the last one before anti-cheat"
                                                    : "")
                          : "You'll see its build once it's here";
  ui.text(sub, x, 84, w, 26, 16, Dim);
  float y = 134;
  if (b) {
    string text;
    double p;
    u64 rate;
    Qr qr;
    {
      std::lock_guard<std::mutex> g(job.m);
      text = job.text;
      p = job.percent;
      rate = job.rate;
      qr = job.qr;
    }
    if (qr.side) {
      float s = 300, m = s / qr.side, qx = x + (w - s) / 2, qy = 150;
      ui.box(qx - 14, qy - 14, s + 28, s + 28, 16, hex(0xffffff));
      for (int j = 0; j < qr.side; j++)
        for (int i = 0; i < qr.side; i++)
          if (qr.at(i, j)) {
            int e = i;
            while (e < qr.side && qr.at(e, j)) e++;
            ui.box(qx + i * m, qy + j * m, (e - i) * m + .3f, m + .3f, 0, hex(0x000000));
            i = e;
          }
      ui.text("Sign in to Steam", x, 484, w, 34, 22, White, Middle, 700);
      ui.text(
          "Open the Steam app on your phone, tap the shield, then \"Scan a QR code\". Your "
          "password never comes near this app.",
          x, 524, w, 70, 16, Dim, Middle, 400, true);
    } else {
      float k = ui.ease("bar", p < 0 ? 0.f : (float)p / 100, 6);
      if (p >= 0)
        ui.text(std::to_string((int)p) + "%", x, 250, w, 90, 72, White, Middle, 700);
      else {
        ui.moon(x + w / 2, 300, 34, (float)(.5 - .46 * cos(now() * 2.4)), White, hex(0x33333b));
        ui.moving = true;
      }
      ui.text(text.empty() ? "One moment" : text, x, 356, w, 32, 19, White, Middle, 600);
      ui.box(x, 408, w, 8, 4, Edge);
      ui.box(x, 408, std::max(p >= 0 ? 8.f : 0.f, w * k), 8, 4, White);
      if (rate > 50000 && p >= 0)
        ui.text(pretty((double)rate) + " a second", x, 426, w, 26, 15, Dim, Middle);
    }
    key("stop", "Stop", x, 652, w, 60, [] { job.stop = true; });
    return;
  }
  if (v->kind == Kind::Steam) {
    ui.text(
        "This opens VRChat the normal way, with its anti-cheat. Nothing here touches it, and mods "
        "stay out of it.",
        x, y, w, 90, 17, Dim, Left, 400, true);
    key("play", "Play", x, 640, w, 72, start, true, "play");
    return;
  }
  if (here) {
    wstring id = v->id;
    if (v->guarded)
      flip("mods", y, "Nebula",
           v->mods ? "Starts without EAC, on your server" : "Off: the real game, through EAC",
           v->mods, true, [id] {
             auto v = lib.find(id);
             v->mods = !v->mods;
             lib.save(*v);
           });
    else if (!fits(*v))
      flip("mods", y, "Nebula", "Fits 1201 and 1207, so this one runs without", false, false,
           nullptr);
    else
      flip("mods", y, "Nebula",
           v->mods ? "Starts with the game, without MelonLoader" : "Off: the game runs as it came",
           v->mods, true, [id] {
             auto v = lib.find(id);
             v->mods = !v->mods;
             lib.save(*v);
           });
    y += 80;
    flip("vr", y, "VR", "Off: on your screen", v->vr, true, [id] {
      auto v = lib.find(id);
      v->vr = !v->vr;
      lib.save(*v);
    });
    y += 100;
    ui.line(x, y, x + w, y, 1.5f, Rule);
    y += 22;
    ui.text("On your drive", x, y, w, 26, 16, Dim, Left, 600);
    y += 32;
    u64 same = v->size > v->own ? v->size - v->own : 0;
    float k = v->size ? (float)((double)v->own / v->size) : 1;
    ui.box(x, y, w, 10, 5, Edge);
    ui.box(x, y, std::max(10.f, w * k), 10, 5, White);
    y += 20;
    ui.text(sizeText(v->own) + " of its own", x, y, w, 26, 16, White);
    ui.text(same ? sizeText(same) + " shared" : "", x, y, w, 26, 16, Dim, Right);
    y += 28;
    if (same)
      ui.text("Shared files are on your drive once, for all versions.", x, y, w, 26, 15, Dim);
    key("mf", "Nebula folder", x, 564, (w - 12) / 2, 60, [id] {
      auto v = lib.find(id);
      makeDir(v->dir + L"\\Nebula");
      open(v->dir + L"\\Nebula");
    });
    key("gf", "Game folder", x + (w + 12) / 2, 564, (w - 12) / 2, 60,
        [id] { open(lib.find(id)->dir); });
    key("play", "Play", x, 640, w, 72, start, true, "play");
    return;
  }
  if (v->manifest.empty()) {
    y += ui.text(
             "Got this one already? Show me its folder and it's ready to play. It stays where it "
             "is.",
             x, y, w, 100, 17, White, Left, 400, true) +
         16;
    ui.text(
        "To get it from Steam I need its manifest number. SteamDB lists them by date once you sign "
        "in there: this build is from the summer of 2022.",
        x, y, w, 120, 17, Dim, Left, 400, true);
    key("db", "Open SteamDB", x, 488, w, 60,
        [] { open(L"https://steamdb.info/depot/438101/manifests/"); });
    key("num", "Enter its number", x, 564, w, 60, [] {
      adding = true;
      addFor = cur()->id;
      note = typed = "";
    });
    key("have", "Use a folder", x, 640, w, 72, adopt, true, "folder");
    return;
  }
  const Version* near_ = nullptr;
  for (auto& o : lib.all)
    if (o.kind != Kind::Steam && o.ready &&
        (!near_ || abs(o.build - v->build) < abs(near_->build - v->build)))
      near_ = &o;
  y += ui.text(v->partial ? "This one is partly here. It goes on where it stopped."
               : near_    ? "What's the same as in " + near_->name +
                             " is taken from there. Only the rest gets downloaded."
                       : "The first version comes whole, about a gigabyte. After that, others only "
                         "bring what's different.",
               x, y, w, 100, 17, White, Left, 400, true) +
       16;
  ui.text(lib.account.empty()
              ? "It comes from Steam, with your own account. You sign in by scanning a code."
              : "It comes from Steam, signed in as " + lib.account + ".",
          x, y, w, 80, 17, Dim, Left, 400, true);
  if (!lib.account.empty())
    key("who", "Use another Steam account", x, 564, w, 60, [] {
      lib.account = "";
      lib.keep("steam", "");
    });
  key("get", v->partial ? "Go on" : "Download", x, 640, w, 72, get, true, "down");
}

static void sheet() {
  float w = 560, h = 400, x = (W - w) / 2, y = (H - h) / 2;
  ui.area("veil", 0, 0, W, H, nullptr);
  ui.box(0, 0, W, H, 0, hex(0x000000, .62f));
  ui.box(x, y, w, h, 20, Bar);
  ui.edge(x, y, w, h, 20, Edge);
  ui.text(addFor.empty() ? "Add a version" : "The number of " + lib.find(addFor)->name, x + 48,
          y + 36, w - 96, 44, 31, White, Left, 700);
  ui.text("Every version on Steam has a manifest number. SteamDB lists them by date.", x + 48,
          y + 84, w - 96, 60, 17, Dim, Left, 400, true);
  ui.box(x + 48, y + 150, w - 96, 64, 10, Back);
  ui.edge(x + 48, y + 150, w - 96, 64, 10, White, 2);
  string s = typed;
  for (int i = (int)s.size() - 4; i > 0; i -= 4) s.insert(i, " ");
  if (typed.empty())
    ui.text("Manifest number, Ctrl+V to paste", x + 68, y + 150, w - 136, 64, 20, Dim);
  float tw = typed.empty() ? 0 : ui.text(s, x + 68, y + 150, w - 136, 64, 22, White, Left, 600);
  if (fmod(now(), 1.06) < .53) ui.box(x + 68 + tw + 2, y + 168, 2, 28, 1, White);
  key("db2", "SteamDB", x + 48, y + 232, 226, 56,
      [] { open(L"https://steamdb.info/depot/438101/manifests/"); });
  key("cancel", "Cancel", x + 286, y + 232, 226, 56, [] { adding = false; });
  key("ok", "Add", x + 48, y + 304, w - 96, 64, add, true);
  if (now() < noteTill && !note.empty()) ui.text(note, x, y + h + 10, w, 30, 17, Red, Middle);
}

static void draw() {
  static double was = now();
  double t = now();
  ui.dt = (float)std::min(.05, t - was);
  was = t;
  if (!ui.begin()) return;
  ui.edge(0, 0, W, H, 12, Rule, 1.5f);
  ui.moon(76, 72, 26, .32f, White, hex(0x26262b));
  ui.text("Nebula Versions", 124, 34, 520, 46, 33, White, Left, 700);
  int n = 0;
  for (auto& v : lib.all)
    if (v.kind != Kind::Steam && v.ready) n++;
  ui.text(n ? std::to_string(n) + (n == 1 ? " version, " : " versions, ") + sizeText(lib.disk) +
                  " on your drive"
            : "No versions here yet",
          124, 78, 520, 28, 17, Dim);
  rows();
  side();
  ui.icon("min", W - 104, 36, 20, mix(Dim, White, ui.area("min", W - 114, 26, 40, 40, [] {
            ShowWindow(ui.wnd, SW_MINIMIZE);
          })));
  ui.icon("close", W - 64, 36, 20, mix(Dim, White, ui.area("quit", W - 74, 26, 40, 40, [] {
            PostMessageW(ui.wnd, WM_CLOSE, 0, 0);
          })));
  if (!adding && !note.empty() && now() < noteTill)
    ui.text(note, 48, 708, 588, 28, 16, noteBad ? Red : Dim);
  if (adding) sheet();
  ui.end();
}

static LRESULT CALLBACK proc(HWND w, UINT m, WPARAM a, LPARAM l) {
  switch (m) {
    case WM_PAINT:
      draw();
      ValidateRect(w, nullptr);
      return 0;
    case WM_ERASEBKGND:
      return 1;
    case WM_SIZE:
      ui.size(LOWORD(l), HIWORD(l));
      return 0;
    case WM_NCHITTEST: {
      POINT p{GET_X_LPARAM(l), GET_Y_LPARAM(l)};
      ScreenToClient(w, &p);
      float x = p.x / ui.scale, y = p.y / ui.scale;
      return y < 26 || (y < 130 && x < 640) ? HTCAPTION : HTCLIENT;
    }
    case WM_MOUSEMOVE: {
      TRACKMOUSEEVENT t{sizeof t, TME_LEAVE, w, 0};
      TrackMouseEvent(&t);
      ui.mx = GET_X_LPARAM(l) / ui.scale;
      ui.my = GET_Y_LPARAM(l) / ui.scale;
      InvalidateRect(w, nullptr, FALSE);
      return 0;
    }
    case WM_MOUSELEAVE:
      ui.mx = ui.my = -1;
      InvalidateRect(w, nullptr, FALSE);
      return 0;
    case WM_SETCURSOR:
      if (LOWORD(l) == HTCLIENT) {
        SetCursor(LoadCursorW(
            nullptr, !ui.hot.empty() && ui.hot != "veil" ? (LPCWSTR)IDC_HAND : (LPCWSTR)IDC_ARROW));
        return TRUE;
      }
      break;
    case WM_LBUTTONDOWN:
      ui.mx = GET_X_LPARAM(l) / ui.scale;
      ui.my = GET_Y_LPARAM(l) / ui.scale;
      draw();
      ui.pressed = ui.hot;
      SetCapture(w);
      return 0;
    case WM_LBUTTONUP:
      ReleaseCapture();
      ui.click();
      ui.pressed = "";
      InvalidateRect(w, nullptr, FALSE);
      return 0;
    case WM_MOUSEWHEEL:
      from = std::max(0, from - (GET_WHEEL_DELTA_WPARAM(a) > 0 ? 1 : -1));
      InvalidateRect(w, nullptr, FALSE);
      return 0;
    case WM_CHAR:
      if (adding) {
        if (a == 22) {
          if (OpenClipboard(w)) {
            if (HANDLE h = GetClipboardData(CF_UNICODETEXT)) {
              if (auto p = (const wchar_t*)GlobalLock(h)) {
                string d;
                wstring s = p;
                size_t k = s.find_last_of(L" /");
                string whole;
                for (wchar_t c : s)
                  if (iswdigit(c)) whole += (char)c;
                if (k != wstring::npos)
                  for (wchar_t c : s.substr(k + 1))
                    if (iswdigit(c)) d += (char)c;
                typed = (d.size() >= 15 ? d : whole).substr(0, 20);
                GlobalUnlock(h);
              }
            }
            CloseClipboard();
          }
        } else if (a == 8) {
          if (!typed.empty()) typed.pop_back();
        } else if (a == 13)
          add();
        else if (a == 27)
          adding = false;
        else if (a >= '0' && a <= '9' && typed.size() < 20)
          typed += (char)a;
        InvalidateRect(w, nullptr, FALSE);
      }
      return 0;
    case WM_KEYDOWN:
      if (!adding && (a == VK_DOWN || a == VK_UP)) {
        for (size_t i = 0; i < lib.all.size(); i++)
          if (lib.all[i].id == cur()->id) {
            size_t j = a == VK_DOWN ? std::min(i + 1, lib.all.size() - 1) : i ? i - 1 : 0;
            chosen = lib.all[j].id;
            if ((int)j < from) from = (int)j;
            if ((int)j >= from + 5) from = (int)j - 4;
            break;
          }
        InvalidateRect(w, nullptr, FALSE);
      }
      return 0;
    case WM_JOB:
      if (a) {
        if (worker.joinable()) worker.join();
        string t, d;
        {
          std::lock_guard<std::mutex> g(job.m);
          t = job.trouble;
          d = job.done;
          if (!job.account.empty()) lib.account = job.account;
          job.account = "";
        }
        auto v = lib.find(job.id);
        if (v) {
          look(*v);
          if (a == 2) v->used = time(nullptr);
          if (v->kind != Kind::Steam || a == 2) lib.save(*v);
        }
        lib.measure();
        if (!t.empty())
          say(t);
        else if (a == 1 && !d.empty())
          say(d + ". Ready to play", false);
        if (a == 2) ShowWindow(w, SW_MINIMIZE);
      }
      InvalidateRect(w, nullptr, FALSE);
      return 0;
    case WM_TIMER:
      if (ui.moving || job.running || adding || (!note.empty() && now() < noteTill + .2))
        InvalidateRect(w, nullptr, FALSE);
      return 0;
    case WM_CLOSE:
      if (job.running && !twice("quit", "Something is still on its way. Close again to stop it"))
        return 0;
      job.stop = true;
      if (worker.joinable()) worker.join();
      DestroyWindow(w);
      return 0;
    case WM_DESTROY:
      PostQuitMessage(0);
      return 0;
  }
  return DefWindowProcW(w, m, a, l);
}
int WINAPI wWinMain(HINSTANCE me, HINSTANCE, PWSTR, int) {
  HANDLE one = CreateMutexW(nullptr, TRUE, L"NebulaVersions");
  if (one && GetLastError() == ERROR_ALREADY_EXISTS) {
    if (HWND w = FindWindowW(L"NebulaVersions", nullptr)) {
      ShowWindow(w, SW_RESTORE);
      SetForegroundWindow(w);
    }
    return 0;
  }
  if (auto f = (BOOL(WINAPI*)(HANDLE))(void*)GetProcAddress(GetModuleHandleW(L"user32"),
                                                            "SetProcessDpiAwarenessContext"))
    f((HANDLE)-4);
  else
    SetProcessDPIAware();
  CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
  lib.load();
  for (auto& v : lib.all)
    if (v.ready && v.kind != Kind::Steam && (chosen.empty() || v.used > lib.find(chosen)->used))
      chosen = v.id;
  if (chosen.empty()) chosen = L"1201";
  WNDCLASSEXW c{};
  c.cbSize = sizeof c;
  c.lpfnWndProc = proc;
  c.hInstance = me;
  c.hIcon = LoadIconW(me, MAKEINTRESOURCEW(RES_ICON));
  c.lpszClassName = L"NebulaVersions";
  RegisterClassExW(&c);
  HDC d = GetDC(nullptr);
  int dpi = GetDeviceCaps(d, LOGPIXELSX);
  ReleaseDC(nullptr, d);
  RECT a;
  SystemParametersInfoW(SPI_GETWORKAREA, 0, &a, 0);
  float most = std::min((a.right - a.left - 24) / W, (a.bottom - a.top - 24) / H);
  ui.scale = std::max(.55f, std::min(dpi / 96.f, most));
  int w = (int)(W * ui.scale), h = (int)(H * ui.scale);
  ui.wnd = CreateWindowExW(WS_EX_APPWINDOW, L"NebulaVersions", L"Nebula Versions",
                           WS_POPUP | WS_MINIMIZEBOX | WS_SYSMENU, (a.left + a.right - w) / 2,
                           (a.top + a.bottom - h) / 2, w, h, nullptr, nullptr, me, nullptr);
  DWORD dark = 1, corner = 2;
  DwmSetWindowAttribute(ui.wnd, 20, &dark, 4);
  DwmSetWindowAttribute(ui.wnd, 33, &corner, 4);
  ShowWindow(ui.wnd, SW_SHOW);
  SetTimer(ui.wnd, 1, 15, nullptr);
  MSG m;
  while (GetMessageW(&m, nullptr, 0, 0) > 0) {
    TranslateMessage(&m);
    DispatchMessageW(&m);
  }
  return 0;
}
