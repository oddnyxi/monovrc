using System; using System.IO; using System.Linq; using System.Text; using System.Threading;
static class Fake
{
    static int Main(string[] a)
    {
        Func<string, string> arg = n => { int i = Array.IndexOf(a, n); return i < 0 ? "" : a[i + 1]; };
        var o = Console.OpenStandardOutput();
        Action<string> say = s => { var b = Encoding.GetEncoding(28591).GetBytes(s + "\r\n"); o.Write(b, 0, b.Length); o.Flush(); };
        string dir = arg("-dir"), user = arg("-username"), man = arg("-manifest");
        say("Connecting to Steam3... Done!");
        if (user == "expired") { var b = Encoding.ASCII.GetBytes("Enter account password for \"expired\": "); o.Write(b, 0, b.Length); o.Flush(); Thread.Sleep(60000); }
        if (a.Contains("-qr"))
        {
            say("Logging in with QR code..."); say("Use the Steam Mobile App to sign in with this QR code:");
            for (int y = 0; y < 25; y++) say(string.Concat(Enumerable.Range(0, 25).Select(x => x > 0 && y > 0 && x * y % 3 == 0 ? "  " : man[0] == '3' ? "\u00E2\u0096\u0088\u00E2\u0096\u0088" : "\u00DB\u00DB")));
            Thread.Sleep(700); user = "owner";
        }
        say("Logging '" + user + "' into Steam3... Done!"); say("Downloading depot 438101 manifest");
        if (man == "111111111111111") { say("Encountered 401 for depot manifest 438101 111111111111111. Aborting."); return 1; }
        Directory.CreateDirectory(Path.Combine(dir, "VRChat_Data")); Directory.CreateDirectory(Path.Combine(dir, ".DepotDownloader"));
        Action<string, byte[]> put = (n, d) => { var p = Path.Combine(dir, n); if (File.Exists(p) && File.ReadAllBytes(p).SequenceEqual(d)) return; File.Delete(p); File.WriteAllBytes(p, d); };
        for (int i = 1; i <= 20; i++) { put("VRChat_Data\\part" + i, Enumerable.Repeat((byte)(i % 10 == 0 ? man[0] + i : i), 300000).ToArray()); say(" " + (i * 5).ToString("00") + (man[0] == '3' ? "," : ".") + "00% x\\file" + i); Thread.Sleep(man[0] == '9' ? 400 : 30); }
        put("VRChat.exe", new byte[] { 1 }); put("VRChat_Data\\globalgamemanagers", Encoding.ASCII.GetBytes(man[0] == '1' ? "..2022.2.1p6-1207--Release" : man[0] == '2' ? "..2022.2.1-1201--Release" : "x2022.3.22f1-9-..2025.1.1p1-1568-3188bdc7c1-Release"));
        put(".DepotDownloader\\depot.config", new byte[] { 1 }); say("Total downloaded: 61234567 bytes (150000000 bytes uncompressed) from 1 depots"); return 0;
    }
}
