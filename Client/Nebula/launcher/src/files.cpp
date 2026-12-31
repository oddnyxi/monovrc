// SPDX-License-Identifier: GPL-3.0-only
#include "core.h"
#include <winhttp.h>
#include <bcrypt.h>
#include "../vendor/miniz.h"

wstring wide(const string& s) {
  int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
  wstring w(n, 0);
  MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n);
  return w;
}
string narrow(const wstring& s) {
  int n = WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0, nullptr, nullptr);
  string w(n, 0);
  WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n, nullptr, nullptr);
  return w;
}
bool exists(const wstring& p) {
  return GetFileAttributesW(p.c_str()) != INVALID_FILE_ATTRIBUTES;
}
bool isDir(const wstring& p) {
  DWORD a = GetFileAttributesW(p.c_str());
  return a != INVALID_FILE_ATTRIBUTES && a & FILE_ATTRIBUTE_DIRECTORY;
}
void makeDir(const wstring& p) {
  if (p.size() < 3 || isDir(p)) return;
  size_t i = p.find_last_of(L"\\/");
  if (i != wstring::npos) makeDir(p.substr(0, i));
  CreateDirectoryW(p.c_str(), nullptr);
}
void eachFile(const wstring& dir, const std::function<void(const wstring&, u64)>& f,
              const wstring& sub) {
  WIN32_FIND_DATAW d;
  HANDLE h = FindFirstFileW((dir + L"\\" + sub + L"*").c_str(), &d);
  if (h == INVALID_HANDLE_VALUE) return;
  std::vector<wstring> in;
  do {
    wstring n = d.cFileName;
    if (n == L"." || n == L".." || d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) continue;
    if (d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)
      in.push_back(n);
    else
      f(sub + n, (u64)d.nFileSizeHigh << 32 | d.nFileSizeLow);
  } while (FindNextFileW(h, &d));
  FindClose(h);
  for (auto& n : in) eachFile(dir, f, sub + n + L"\\");
}
bool wipe(const wstring& dir) {
  WIN32_FIND_DATAW d;
  HANDLE h = FindFirstFileW((dir + L"\\*").c_str(), &d);
  if (h == INVALID_HANDLE_VALUE) return !exists(dir);
  bool ok = true;
  do {
    wstring n = d.cFileName, p = dir + L"\\" + n;
    if (n == L"." || n == L"..") continue;
    if (d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY &&
        !(d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT))
      ok &= wipe(p);
    else if (d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)
      ok &= !!RemoveDirectoryW(p.c_str());
    else {
      if (d.dwFileAttributes & FILE_ATTRIBUTE_READONLY)
        SetFileAttributesW(p.c_str(), FILE_ATTRIBUTE_NORMAL);
      ok &= !!DeleteFileW(p.c_str());
    }
  } while (FindNextFileW(h, &d));
  FindClose(h);
  return RemoveDirectoryW(dir.c_str()) && ok;
}
string readFile(const wstring& p, u64 most) {
  HANDLE h = CreateFileW(p.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                         OPEN_EXISTING, 0, nullptr);
  if (h == INVALID_HANDLE_VALUE) return "";
  LARGE_INTEGER n;
  GetFileSizeEx(h, &n);
  string s((size_t)std::min<u64>(n.QuadPart, most), 0);
  size_t at = 0;
  DWORD got;
  while (at < s.size() &&
         ReadFile(h, &s[at], (DWORD)std::min<size_t>(s.size() - at, 1 << 20), &got, nullptr) && got)
    at += got;
  s.resize(at);
  CloseHandle(h);
  return s;
}
bool writeFile(const wstring& p, const void* d, size_t n) {
  wstring t = p + L".new";
  HANDLE h = CreateFileW(t.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
  if (h == INVALID_HANDLE_VALUE) return false;
  size_t at = 0;
  DWORD put = 0;
  bool ok = true;
  while (ok && at < n) {
    ok = WriteFile(h, (const char*)d + at, (DWORD)std::min<size_t>(n - at, 1 << 20), &put,
                   nullptr) &&
         put;
    at += put;
  }
  CloseHandle(h);
  if (ok) ok = MoveFileExW(t.c_str(), p.c_str(), MOVEFILE_REPLACE_EXISTING);
  if (!ok) DeleteFileW(t.c_str());
  return ok;
}
string sha256(const string& data) {
  BCRYPT_ALG_HANDLE a;
  BCRYPT_HASH_HANDLE h;
  unsigned char o[32];
  if (BCryptOpenAlgorithmProvider(&a, BCRYPT_SHA256_ALGORITHM, nullptr, 0)) return "";
  BCryptCreateHash(a, &h, nullptr, 0, nullptr, 0, 0);
  BCryptHashData(h, (PUCHAR)data.data(), (ULONG)data.size(), 0);
  BCryptFinishHash(h, o, 32, 0);
  BCryptDestroyHash(h);
  BCryptCloseAlgorithmProvider(a, 0);
  string s;
  for (auto c : o) {
    s += "0123456789abcdef"[c >> 4];
    s += "0123456789abcdef"[c & 15];
  }
  return s;
}
string fetch(const wstring& url, const string& sha, string& out,
             const std::function<void(u64, u64)>& tell, const std::atomic<bool>& stop) {
  URL_COMPONENTS u{};
  wchar_t host[256], path[2048];
  u.dwStructSize = sizeof u;
  u.lpszHostName = host;
  u.dwHostNameLength = 256;
  u.lpszUrlPath = path;
  u.dwUrlPathLength = 2048;
  if (!WinHttpCrackUrl(url.c_str(), 0, 0, &u) || u.nScheme != INTERNET_SCHEME_HTTPS)
    return "That address isn't right.";
  out.clear();
  HINTERNET s =
      WinHttpOpen(L"NebulaVersions/1", WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, nullptr, nullptr, 0);
  if (!s)
    s = WinHttpOpen(L"NebulaVersions/1", WINHTTP_ACCESS_TYPE_DEFAULT_PROXY, nullptr, nullptr, 0);
  HINTERNET c = s ? WinHttpConnect(s, host, u.nPort, 0) : nullptr;
  HINTERNET r =
      c ? WinHttpOpenRequest(c, L"GET", path, nullptr, nullptr, nullptr, WINHTTP_FLAG_SECURE)
        : nullptr;
  string bad = "GitHub isn't answering. Check your connection and try again.";
  if (r && WinHttpSendRequest(r, nullptr, 0, nullptr, 0, 0, 0) &&
      WinHttpReceiveResponse(r, nullptr)) {
    DWORD code = 0, n = 4, all = 0;
    WinHttpQueryHeaders(r, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, nullptr, &code,
                        &n, nullptr);
    n = 4;
    WinHttpQueryHeaders(r, WINHTTP_QUERY_CONTENT_LENGTH | WINHTTP_QUERY_FLAG_NUMBER, nullptr, &all,
                        &n, nullptr);
    if (code == 200) {
      bad = "";
      std::vector<char> b(1 << 16);
      DWORD got;
      while (true) {
        if (stop) {
          bad = "Stopped.";
          break;
        }
        if (!WinHttpReadData(r, b.data(), (DWORD)b.size(), &got)) {
          bad = "The download broke off. Try again.";
          break;
        }
        if (!got) break;
        out.append(b.data(), got);
        if (out.size() > 300u << 20) {
          bad = "That file is far too big.";
          break;
        }
        tell(out.size(), all);
      }
      if (bad.empty() && sha256(out) != sha)
        bad = "What came isn't the file it should be, so it wasn't used.";
    }
  }
  if (r) WinHttpCloseHandle(r);
  if (c) WinHttpCloseHandle(c);
  if (s) WinHttpCloseHandle(s);
  return bad;
}
bool unzip(const string& zip, const wstring& to) {
  mz_zip_archive z{};
  if (!mz_zip_reader_init_mem(&z, zip.data(), zip.size(), 0)) return false;
  bool ok = true;
  for (mz_uint i = 0; ok && i < mz_zip_reader_get_num_files(&z); i++) {
    mz_zip_archive_file_stat f;
    if (!mz_zip_reader_file_stat(&z, i, &f)) {
      ok = false;
      break;
    }
    if (f.m_is_directory) continue;
    string n = f.m_filename;
    for (auto& c : n)
      if (c == '/') c = '\\';
    if (n.find("..") != string::npos || n.find(':') != string::npos || n[0] == '\\') {
      ok = false;
      break;
    }
    size_t len;
    void* d = mz_zip_reader_extract_to_heap(&z, i, &len, 0);
    wstring p = to + L"\\" + wide(n);
    makeDir(p.substr(0, p.find_last_of(L'\\')));
    ok = d && writeFile(p, d, len);
    mz_free(d);
  }
  mz_zip_reader_end(&z);
  return ok;
}
