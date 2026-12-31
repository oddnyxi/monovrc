// SPDX-License-Identifier: GPL-3.0-only
// (github.com/SteamRE/DepotDownloader) does the download and signs in with a QR code, so this
#include "core.h"
#include <chrono>
#include <ctime>
#include <shellapi.h>

static const wchar_t* DD_URL =
    L"https://github.com/SteamRE/DepotDownloader/releases/download/DepotDownloader_3.4.0/"
    L"DepotDownloader-windows-x64.zip";
static const char* DD_SHA = "41c9e9f0df54b3ad02e67a11726756e5c73283bd7c2e1b04acfa5ae4c2ed3767";

void say(Job& j, const string& t, double p) {
  std::lock_guard<std::mutex> g(j.m);
  j.text = t;
  j.percent = p;
}
string tool(const Library& l, Job& j, const wchar_t* name, const wchar_t* there, const wchar_t* url,
            const char* sha, const char* what) {
  wstring dir = l.tools() + L"\\" + name;
  if (exists(dir + L"\\" + there)) return "";
  string zip, bad = fetch(
                  url, sha, zip,
                  [&](u64 n, u64 all) {
                    say(j, string(what) + ", " + sizeText(n), all ? 100. * n / all : -1);
                  },
                  j.stop);
  if (!bad.empty()) return bad;
  wstring t = dir + L".part";
  wipe(t);
  makeDir(t);
  if (!unzip(zip, t)) {
    wipe(t);
    return "Unpacking it didn't work. Is the drive full?";
  }
  wipe(dir);
  return MoveFileW(t.c_str(), dir.c_str())
             ? ""
             : "Windows didn't let " + string(what) + " be put in place.";
}

static bool run(const Library& l, const Version& v, Job& j, Heard& h, HWND tell, bool qr) {
  SECURITY_ATTRIBUTES sa{sizeof sa, nullptr, TRUE};
  HANDLE r, w;
  if (!CreatePipe(&r, &w, &sa, 1 << 16)) return false;
  SetHandleInformation(r, HANDLE_FLAG_INHERIT, 0);
  HANDLE none = CreateFileW(L"NUL", GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, &sa,
                            OPEN_EXISTING, 0, nullptr);
  wstring exe = l.tools() + L"\\DepotDownloader\\DepotDownloader.exe",
          c = L"\"" + exe + L"\" -app 438100 -depot 438101 -manifest " + wide(v.manifest) +
              L" -dir \"" + v.dir + L"\" -remember-password -max-downloads 12 -loginid 1313164629" +
              (qr ? L" -qr" : L" -username \"" + wide(l.account) + L"\"");
  STARTUPINFOW si{};
  si.cb = sizeof si;
  si.dwFlags = STARTF_USESTDHANDLES;
  si.hStdOutput = si.hStdError = w;
  si.hStdInput = none;
  PROCESS_INFORMATION p{};
  HANDLE box = CreateJobObjectW(nullptr, nullptr);
  JOBOBJECT_EXTENDED_LIMIT_INFORMATION lim{};
  lim.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
  SetInformationJobObject(box, JobObjectExtendedLimitInformation, &lim, sizeof lim);
  bool ok =
      CreateProcessW(exe.c_str(), &c[0], nullptr, nullptr, TRUE,
                     CREATE_NO_WINDOW | CREATE_SUSPENDED, nullptr, l.tools().c_str(), &si, &p);
  CloseHandle(w);
  CloseHandle(none);
  if (!ok) {
    CloseHandle(r);
    CloseHandle(box);
    h.trouble = "Windows didn't let the downloader start. Your antivirus may have moved it away.";
    return false;
  }
  AssignProcessToJobObject(box, p.hProcess);
  ResumeThread(p.hThread);
  auto at = std::chrono::steady_clock::now();
  u64 was = 0;
  char b[4096];
  bool open = true;
  while (open) {
    DWORD have = 0;
    if (!PeekNamedPipe(r, nullptr, 0, nullptr, &have, nullptr))
      open = false;
    else if (have) {
      DWORD n = 0;
      if (ReadFile(r, b, sizeof b, &n, nullptr) && n) h.eat(b, n);
    } else
      Sleep(40);
    if (j.stop || h.wantsPassword) {
      TerminateProcess(p.hProcess, 1);
      break;
    }
    IO_COUNTERS io{};
    auto now = std::chrono::steady_clock::now();
    double s = std::chrono::duration<double>(now - at).count();
    {
      std::lock_guard<std::mutex> g(j.m);
      j.text = h.status;
      j.percent = h.percent;
      j.qr = h.qr;
      if (s > 1 && GetProcessIoCounters(p.hProcess, &io)) {
        if (was) j.rate = (u64)((io.WriteTransferCount - was) / s);
        was = io.WriteTransferCount;
        at = now;
      }
    }
    if (!have) PostMessageW(tell, WM_JOB, 0, 0);
  }
  WaitForSingleObject(p.hProcess, 10000);
  CloseHandle(p.hThread);
  CloseHandle(p.hProcess);
  CloseHandle(r);
  CloseHandle(box);
  return true;
}
void download(Library l, wstring id, Job& j, HWND tell) {
  Version v = *l.find(id);
  auto end = [&](const string& bad, const string& good) {
    {
      std::lock_guard<std::mutex> g(j.m);
      j.trouble = bad;
      j.done = good;
      j.qr.side = 0;
    }
    j.running = false;
    PostMessageW(tell, WM_JOB, 1, 0);
  };
  say(j, "Getting the downloader");
  string bad = tool(l, j, L"DepotDownloader", L"DepotDownloader.exe", DD_URL, DD_SHA,
                    "Getting the downloader");
  if (!bad.empty()) return end(j.stop ? "" : bad, "");
  if (v.partial) {
    say(j, "Going on where it stopped");
    unshare(v.dir);
  } else {
    say(j, "Taking over what's the same");
    wipe(v.dir);
    partialMark(v.dir, true);
    seed(l, v);
  }
  Heard h;
  run(l, v, j, h, tell, l.account.empty());
  if (h.wantsPassword && !j.stop) {
    say(j, "Steam wants you to sign in again");
    h = Heard();
    run(l, v, j, h, tell, true);
  }
  if (!h.account.empty() && h.account != l.account) {
    l.account = h.account;
    l.keep("steam", h.account);
    std::lock_guard<std::mutex> g(j.m);
    j.account = h.account;
  }
  if (j.stop) return end("", "");
  if (!h.total || !h.trouble.empty() || !exists(v.dir + L"\\VRChat.exe"))
    return end(h.trouble.empty()
                   ? "The download didn't finish. Press Download to go on where it stopped."
                   : h.trouble,
               "");
  say(j, "Putting it in order");
  partialMark(v.dir, false);
  share(l, v);
  end("", "Downloaded " + sizeText(h.fetched));
}

string play(const Library&, const Version& v) {
  if (v.kind == Kind::Steam)
    return (INT_PTR)ShellExecuteW(nullptr, L"open", L"steam://rungameid/438100", nullptr, nullptr,
                                  SW_SHOW) > 32
               ? ""
               : "Steam isn't installed here";
  bool eac = exists(v.dir + L"\\start_protected_game.exe");
  if (!eac && !exists(v.dir + L"\\steam_appid.txt"))
    writeFile(v.dir + L"\\steam_appid.txt", "438100",
              6);
  bool nebula = v.mods && !eac && fits(v), mel = v.mods && v.guarded;
  bool protect =
      eac &&
      !mel;
  wstring exe = v.dir + (protect ? L"\\start_protected_game.exe" : L"\\VRChat.exe"),
          c = L"\"" + exe + L"\"" + (v.vr ? L"" : L" --no-vr") +
              (nebula || mel ? L"" : L" --no-mods");
  STARTUPINFOW si{};
  si.cb = sizeof si;
  PROCESS_INFORMATION p{};
  SetEnvironmentVariableW(
      L"__COMPAT_LAYER", nullptr);
  if (!CreateProcessW(exe.c_str(), &c[0], nullptr, nullptr, FALSE, nebula ? CREATE_SUSPENDED : 0,
                      nullptr, v.dir.c_str(), &si, &p))
    return "Windows didn't let the game start";
  string bad =
      nebula ? enter(p.hProcess, p.dwProcessId, v.dir + L"\\Nebula\\Nebula.Loader.dll") : "";
  if (!bad.empty())
    TerminateProcess(p.hProcess, 1);
  else if (nebula)
    ResumeThread(p.hThread);
  CloseHandle(p.hThread);
  CloseHandle(p.hProcess);
  return bad;
}
