// SPDX-License-Identifier: GPL-3.0-only
#include "core.h"
#include <cstdio>
#include <cstdlib>
#include <cstring>

Built findBuild(const string& d) {
  auto num = [&](size_t& i) {
    size_t a = i;
    while (i < d.size() && isdigit((unsigned char)d[i])) i++;
    return i > a;
  };
  for (size_t p = d.find("20"); p != string::npos; p = d.find("20", p + 1)) {
    if (p && (isalnum((unsigned char)d[p - 1]) ||
              (d[p - 1] == '.' && p > 1 && isdigit((unsigned char)d[p - 2]))))
      continue;
    size_t i = p;
    if (!num(i) || i != p + 4 || d.compare(i, 1, ".")) continue;
    i++;
    if (!num(i) || d.compare(i, 1, ".")) continue;
    i++;
    if (!num(i)) continue;
    if (i < d.size() && d[i] == 'p') {
      i++;
      if (!num(i)) continue;
    }
    size_t end = i;
    if (i >= d.size() || d[i] != '-') continue;
    size_t b = ++i;
    if (!num(i) || i - b < 2 || i - b > 5 || i >= d.size() || d[i] != '-') continue;
    return {d.substr(p, end - p), atoi(d.substr(b, i - b).c_str())};
  }
  return {};
}
string pretty(double b) {
  char s[40];
  const char* u[] = {"bytes", "KB", "MB", "GB"};
  int i = 0;
  while (b >= 1000 && i < 3) {
    b /= 1000;
    i++;
  }
  snprintf(s, 40, i == 3 || (i == 2 && b < 10) ? "%.1f %s" : "%.0f %s", b, u[i]);
  return s;
}
string sizeText(u64 b) {
  return pretty((double)b);
}

void Heard::eat(const char* d, size_t n) {
  part.append(d, n);
  size_t p;
  while ((p = part.find('\n')) != string::npos) {
    string s = part.substr(0, p);
    part.erase(0, p + 1);
    while (!s.empty() && s.back() == '\r') s.pop_back();
    line(s);
  }
  if (part.find("Enter account password") != string::npos)
    wantsPassword = true;
}
static bool has(const string& s, const char* w) {
  return s.find(w) != string::npos;
}
static string between(const string& s, const char* a, const char* b) {
  size_t i = s.find(a);
  if (i == string::npos) return "";
  i += strlen(a);
  size_t j = s.find(b, i);
  return j == string::npos ? "" : s.substr(i, j - i);
}
void Heard::line(string s) {
  if (has(s, "sign in with this QR code")) {
    rows = 1;
    width = 0;
    grid.clear();
    return;
  }
  if (rows) {
    string g;
    for (size_t i = 0; i < s.size(); i++) {
      unsigned char c = s[i];
      if (c >= 0xE0 && i + 2 < s.size() && ((unsigned char)s[i + 1] & 0xC0) == 0x80 &&
          ((unsigned char)s[i + 2] & 0xC0) == 0x80) {
        g += '#';
        i += 2;
      } else
        g += c == ' ' ? ' ' : '#';
    }
    if (!width) {
      if (g.size() < 42) {
        if (!g.empty()) rows = 0;
        return;
      }
      width = (int)g.size();
    }
    g.resize(width, ' ');
    grid.push_back(g);
    int side = width / 2;
    if ((int)grid.size() < side) return;
    Qr q;
    q.side = side;
    q.dark.resize(side * side);
    bool ink = grid[0][0] != ' ';
    for (int y = 0; y < side; y++)
      for (int x = 0; x < side; x++)
        q.dark[y * side + x] = (grid[y][x * 2] != ' ') != ink;
    qr = q;
    rows = 0;
    status = "Scan it with the Steam app";
    return;
  }
  if (s.empty()) return;
  char* e;
  const char* c = s.c_str();
  while (*c == ' ') c++;
  string num;
  for (const char* k = c; isdigit((unsigned char)*k) || *k == '.' || *k == ','; k++)
    num += *k == ',' ? '.' : *k;
  if (!num.empty() && c[num.size()] == '%') {
    percent = strtod(num.c_str(), &e);
    status = "Downloading";
    qr.side = 0;
    return;
  }
  if (has(s, "Logging '")) {
    auto n = between(s, "Logging '", "' into");
    if (!n.empty()) {
      account = n;
      scanned = true;
      qr.side = 0;
    }
    status = "Signing in to Steam";
  } else if (has(s, "login with -username ")) {
    auto n = between(s, "-username ", " -remember");
    if (!n.empty()) account = n;
  } else if (has(s, "Logging in with QR"))
    status = "Asking Steam for a code";
  else if (has(s, "Connecting to Steam3"))
    status = "Connecting to Steam";
  else if (has(s, "Downloading depot")) {
    status = "Reading what's in this version";
    qr.side = 0;
  } else if (has(s, "Validating "))
    status = "Checking what's already here";
  else if (has(s, "Pre-allocating")) {
    status = "Making room";
    qr.side = 0;
  } else if (has(s, "Total downloaded:")) {
    total = true;
    fetched = strtoull(between(s, "Total downloaded: ", " bytes").c_str(), nullptr, 10);
  } else if (has(s, "not available from this account"))
    trouble =
        "This Steam account doesn't have VRChat yet. It's free: press Play on its Steam page once, "
        "then try again.";
  else if (has(s, "No manifest request code") || has(s, "Unable to download manifest") ||
           (has(s, "for depot manifest") && has(s, "Aborting"))) {
    if (trouble.empty())
      trouble = "Steam doesn't hand out this version any more, or the number isn't right.";
  } else if (has(s, "RateLimitExceeded"))
    trouble = "Steam wants a break after too many sign-ins. Try again in half an hour.";
  else if (has(s, "Unable to login to Steam3")) {
    trouble = "Steam didn't let you in. Try again and scan a new code.";
  } else if (has(s, "Failed to allocate") || has(s, "not enough space"))
    trouble = "There isn't enough room on this drive.";
  else if (has(s, "Failed to authenticate"))
    trouble = "The code wasn't used in time. Try again.";
}
