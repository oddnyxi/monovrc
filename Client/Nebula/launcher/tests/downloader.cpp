#include <windows.h>
#include <cstdio>
#include <string>
using std::string; static void put(const string& p, const string& s) { DeleteFileA(p.c_str()); FILE* f = fopen(p.c_str(), "wb"); if (f) { fwrite(s.data(), 1, s.size(), f); fclose(f); } }
int main(int c, char** v)
{
    string dir, user, man; bool qr = false; for (int i = 1; i < c; i++) { string a = v[i]; if (a == "-dir") dir = v[i + 1]; if (a == "-username") user = v[i + 1]; if (a == "-manifest") man = v[i + 1]; if (a == "-qr") qr = true; } int slow = getenv("SLOW") ? atoi(getenv("SLOW")) : 1; auto say = [](const string& s) { printf("%s\r\n", s.c_str()); fflush(stdout); };
    say("Connecting to Steam3... Done!"); if (user == "expired") { printf("Enter account password for \"expired\": "); fflush(stdout); Sleep(60000); }
    if (qr) { say("Logging in with QR code..."); say("Use the Steam Mobile App to sign in with this QR code:"); FILE* f = fopen("qr.txt", "r"); char l[256]; while (f && fgets(l, 256, f)) { string s = l; while (!s.empty() && s.back() == '\n') s.pop_back(); string o; for (char k : s) o += k == '1' ? "\xDB\xDB" : "  "; say(o); } Sleep(2500 * slow); user = "owner"; }
    say("Logging '" + user + "' into Steam3... Done!"); say("Downloading depot 438101 manifest"); if (man == "111111111111111") { say("Encountered 401 for depot manifest 438101 111111111111111. Aborting."); say("\nUnable to download manifest"); return 1; }
    CreateDirectoryA((dir + "\\VRChat_Data").c_str(), 0); CreateDirectoryA((dir + "\\.DepotDownloader").c_str(), 0); for (int i = 1; i <= 40; i++) { char b[80]; snprintf(b, 80, " %05.2f%% x\\file%d", i * 2.5, i); put(dir + "\\VRChat_Data\\part" + std::to_string(i), string(1500000, (char)(i % 30 == 0 ? man[0] + i : i))); say(b); Sleep(60 * slow); }
    put(dir + "\\VRChat.exe", "exe"); put(dir + "\\VRChat_Data\\globalgamemanagers", man[0] == '1' ? "..2022.2.1p5-1207--Release" : "..2022.1.3-1180--Release"); put(dir + "\\.DepotDownloader\\depot.config", "c"); say("Total downloaded: 61234567 bytes (150000000 bytes uncompressed) from 1 depots"); return 0;
}
