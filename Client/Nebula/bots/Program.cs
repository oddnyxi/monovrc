// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NebulaLocal.Config;
using NebulaLocal.Core;
using NebulaLocal.Control;
using System.IO;

static class Program
{
    static async Task<int> Main(string[] argv)
    {
        var(mode, opt) = Parse(argv);
#if WINDOW
        if (mode != "panel") NebulaLocal.Window.MainWindow.UseConsole();
#endif
        if (mode == "panel")
            return await Panel(opt);
        List<(string u, string p)> accounts = (opt.GetValueOrDefault("bots") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s =>
        {
            var i = s.IndexOf(':');
            return (s[..i], s[(i + 1)..]);
        }).ToList();
        if (accounts.Count == 0)
        {
            Console.Error.WriteLine("need --bots user:pass[,user2:pass2]");
            return 2;
        }

        BotConfig Cfg(string u, string p) => new()
        {
            Host = opt.GetValueOrDefault("host", "127.0.0.1"),
            ApiPort = int.Parse(opt.GetValueOrDefault("api", "8088")),
            PhotonPort = int.Parse(opt.GetValueOrDefault("photon", "5055")),
            World = opt.GetValueOrDefault("world", "home"),
            Instance = opt.GetValueOrDefault("instance", "12345"),
            Region = opt.GetValueOrDefault("region", "us"),
            Encrypt = !opt.ContainsKey("no-encrypt"),
            Username = u,
            Password = p,
        };
        return mode == "selftest" ? await SelfTest(accounts, Cfg) : await Run(accounts, Cfg, opt);
    }

    static LocalBot Make(string u, string p, Func<string, string, BotConfig> cfg, bool print)
    {
        var bot = new LocalBot(cfg(u, p));
        if (print)
            bot.OnLog += (lvl, msg) =>
            {
                var c = lvl switch
                {
                    "success" => ConsoleColor.Green,
                    "error" => ConsoleColor.Red,
                    "warn" => ConsoleColor.Yellow,
                    "chat" => ConsoleColor.Magenta,
                    _ => ConsoleColor.Cyan
                };
                Console.ForegroundColor = c;
                Console.WriteLine($"[{u}] {msg}");
                Console.ResetColor();
            };
        return bot;
    }

    static async Task<int> Run(
        List<(string u, string p)> accounts, Func<string, string, BotConfig> cfg, Dictionary<string, string> opt)
    {
        var bots = new List<LocalBot>();
        foreach (var(u, p)in accounts)
        {
            var bot = Make(u, p, cfg, true);
            try
            {
                await bot.JoinAsync();
                bots.Add(bot);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[{u}] could not join: {e.Message}");
            }

            await Task.Delay(400);
        }

        if (bots.Count == 0)
            return 1;
        int chatEvery = int.Parse(opt.GetValueOrDefault("chat", "15"));
        using var quit = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            quit.Cancel();
        };
        Console.WriteLine($"\n{bots.Count} bot(s) in the instance. Ctrl+C to leave.\n");
        int tick = 0;
        while (!quit.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(1000, quit.Token);
            }
            catch
            {
                break;
            }

            if (chatEvery > 0 && ++tick % chatEvery == 0)
                bots[0].Say($"hello from {bots[0].Name} ({DateTime.Now:HH:mm:ss})");
        }

        foreach (var b in bots)
            b.Leave();
        Console.WriteLine("left the instance.");
        return 0;
    }

    static async Task<int> Panel(Dictionary<string, string> opt)
    {
#if WINDOW
        if (!opt.ContainsKey("no-open") && !NebulaLocal.Window.MainWindow.OnlyOne()) return 0;
#endif
        using var mine = BotManager.Claim(opt.GetValueOrDefault("data"));
        if (mine == null)
        {
            const string busy =
                "The bots are already running, probably from the command line. Close that first: two copies would sign the same bots in twice.";
#if WINDOW
            if (!opt.ContainsKey("no-open")) { System.Windows.Forms.MessageBox.Show(busy, "Nebula Bots"); return 3; }
#endif
            Console.Error.WriteLine(busy);
            return 3;
        }

        var server = opt.TryGetValue("server", out var sv)
            ? sv
            : opt.ContainsKey("host") || opt.ContainsKey("api") || opt.ContainsKey("photon")
            ? ""
            : null;
        var mgr = new BotManager(opt.GetValueOrDefault("data"), server)
        {
            Host = opt.GetValueOrDefault("host", "127.0.0.1"),
            ApiPort = int.Parse(opt.GetValueOrDefault("api", "8088")),
            PhotonPort = int.Parse(opt.GetValueOrDefault("photon", "5055")),
            World = opt.GetValueOrDefault("world", "home"),
            Instance = opt.GetValueOrDefault("instance", "12345"),
        };
        int port = int.Parse(opt.GetValueOrDefault("control", "8090"));
        var webRoot = Path.Combine(AppContext.BaseDirectory, "Control", "web");
        if (!Directory.Exists(webRoot))
            webRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Control", "web"));
        ControlServer host = null;
        for (int k = 0;; k++)
            try
            {
                host = new ControlServer(mgr, port + k, webRoot);
                host.Start();
                port += k;
                break;
            }
            catch (System.Net.HttpListenerException)when (k < 20 && !opt.ContainsKey("control"))
            {
            }

        var url = $"http://127.0.0.1:{port}";
        mgr.LeaveNote(port);
#if WINDOW
        if (!opt.ContainsKey("no-open"))
        {
            var ui = new Thread(
                () => NebulaLocal.Window.MainWindow.Run(url, mgr.DataDir, opt.ContainsKey("minimized")))
                ; ui.SetApartmentState(ApartmentState.STA); ui.Start();
            await Task.Run(ui.Join); mgr.LeaveNote(0); mgr.StopAll(); host.Stop(); await Task.Delay(400);
            return 0;
        }
#endif
        Console.WriteLine(
            $"\n  Nebula Bots control panel → {url}\n  (Server: {mgr.ServerName}. Ctrl+C to stop.)\n  Saved accounts: {mgr.DataDir}\n");
        if (!opt.ContainsKey("no-open"))
            TryOpen(url);
        var quit = new TaskCompletionSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            quit.TrySetResult();
        };
        await quit.Task;
        mgr.LeaveNote(0);
        mgr.StopAll();
        host.Stop();
        return 0;
    }

    static void TryOpen(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
        }
    }

    static async Task<int> SelfTest(List<(string u, string p)> accounts, Func<string, string, BotConfig> cfg)
    {
        if (accounts.Count < 3)
        {
            Console.Error.WriteLine("selftest needs 3 accounts");
            return 2;
        }

        int fail = 0;
        void Check(string name, bool ok)
        {
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {name}");
            if (!ok)
                fail++;
        }

        async Task<bool> Until(Func<bool> f, int ms = 6000)
        {
            int w = 0;
            while (w < ms)
            {
                if (f())
                    return true;
                await Task.Delay(100);
                w += 100;
            }

            return f();
        }

        var a = Make(accounts[0].u, accounts[0].p, cfg, false);
        var b = Make(accounts[1].u, accounts[1].p, cfg, false);
        bool aGotChat = false;
        a.OnEventCode += (code, _) =>
        {
            if (code == 43)
                aGotChat = true;
        };
        await a.JoinAsync();
        Check("bot A joined and got an actor number", a.InRoom && a.Actor > 0);
        await b.JoinAsync();
        Check("bot B joined", b.InRoom && b.Actor > 0 && b.Actor != a.Actor);
        Check("A sees B in the roster", await Until(() => a.Players.Any(p => p.Actor == b.Actor)));
        Check("B sees A in the roster", await Until(() => b.Players.Any(p => p.Actor == a.Actor)));
        b.Say("hello from B");
        Check("A receives B's chat message (event 43 relayed)", await Until(() => aGotChat));
        Check("A receives B's movement and tracks a position (event 12 relayed)", await Until(() =>
        {
            var p = a.Players.FirstOrDefault(x => x.Actor == b.Actor);
            return p != null && p.LastUpdate > 0;
        }));
        var c = Make(accounts[2].u, accounts[2].p, cfg, false);
        await c.JoinAsync();
        Check(
            "late joiner C sees both A and B already present",
            await Until(() => c.Players.Any(p => p.Actor == a.Actor) && c.Players.Any(p => p.Actor == b.Actor)));
        a.Leave();
        Check("B sees A leave", await Until(() => !b.Players.Any(p => p.Actor == a.Actor)));
        b.Leave();
        c.Leave();
        Console.WriteLine(fail == 0 ? "\nALL PASS" : $"\n{fail} FAILED");
        return fail == 0 ? 0 : 1;
    }

    static (string, Dictionary<string, string>) Parse(string[] argv)
    {
        string mode = "panel";
        var opt = new Dictionary<string, string>();
        var flags = new HashSet<string> { "no-encrypt", "no-open", "minimized" };
        for (int i = 0; i < argv.Length; i++)
        {
            if (argv[i].StartsWith("--"))
            {
                var k = argv[i][2..];
                if (flags.Contains(k))
                    opt[k] = "1";
                else if (i + 1 < argv.Length)
                    opt[k] = argv[++i];
            }
            else
                mode = argv[i];
        }

        return (mode, opt);
    }
}
