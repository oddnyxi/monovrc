// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using MelonLoader;
using VRC.Core;

namespace NebulaLoader
{
    sealed class Account
    {
        internal string Server, Id, Name, Icon, Key;
        internal DateTime Used;
    }

    sealed class Server
    {
        internal string Name, Api, Photon;
    }

    static class Accounts
    {
        internal static readonly List<Account> All = new List<Account>();
        internal static readonly List<Server> Servers = new List<Server>();
        static bool asking;
        static string seen = "";

        internal static event Action SignedIn = delegate { };

        internal static event Action<string> KeyRefused = delegate { };

        internal static string Key
        {
            get
            {
                var user = Web.SignedIn ? APIUser.CurrentUser : null;
                return user == null ? null : Mine(user.id)?.Key;
            }
        }

        static Account Mine(string id) => All.Find(a => a.Server == Rewriter.ApiRoot && a.Id == id);

        internal static void RenewKey()
        {
            var user = APIUser.CurrentUser;
            if (asking || user == null)
                return;
            Drop(Mine(user.id));
            RequestKey();
        }

        static string Place(string f)
        {
            return Path.Combine(MelonUtils.UserDataDirectory, f);
        }

        internal static IEnumerable<Account> Here
        {
            get
            {
                return All.Where(a => a.Server == Rewriter.ApiRoot).OrderByDescending(a => a.Used);
            }
        }

        internal static Server Now
        {
            get
            {
                return Servers.Find(s => s.Api == Rewriter.ApiRoot);
            }
        }

        internal static void Load()
        {
            All.Clear();
            Servers.Clear();
            try
            {
                var f = Place("NebulaAccounts.dat");
                if (File.Exists(f))
                    foreach (var l in Encoding.UTF8.GetString(Lock(File.ReadAllBytes(f), false)).Split('\n'))
                    {
                        var p = l.Split('\t');
                        long t;
                        if (p.Length == 6 && long.TryParse(p[5], out t))
                            All.Add(
                                new Account {
                                    Server = p[0], Id = p[1], Name = p[2], Icon = p[3], Key = p[4],
                                    Used = new DateTime(t, DateTimeKind.Utc)
                                });
                    }
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Saved accounts can't be read, so you'll have to sign in again: " + e.Message);
            }

            try
            {
                var f = Place("NebulaServers.txt");
                if (File.Exists(f))
                    foreach (var l in File.ReadAllLines(f))
                    {
                        var p = l.Split('|');
                        if (p.Length == 3 && !l.StartsWith("#"))
                            try
                            {
                                Servers.Add(
                                    new Server {
                                        Name = Text.OneLine(p[0], 24), Api = Rewriter.CleanApi(p[1]),
                                        Photon = Rewriter.CleanPhoton(p[2])
                                    });
                            }
                            catch (FormatException)
                            {
                                MelonLogger.Warning("Not a usable server in NebulaServers.txt: " + l);
                            }
                    }
            }
            catch (Exception e)
            {
                MelonLogger.Warning("NebulaServers.txt can't be read: " + e.Message);
            }

            if (Now == null)
                Servers.Insert(
                    0,
                    new Server {
                        Name = new Uri(Rewriter.ApiRoot).IsLoopback ? "This PC" : "Nebulaware", Api = Rewriter.ApiRoot,
                        Photon = Endpoint.Photon
                    });
        }

        static void Save()
        {
            try
            {
                File.WriteAllBytes(
                    Place("NebulaAccounts.dat"),
                    Lock(
                        Encoding.UTF8.GetBytes(
                            string.Join(
                                "\n",
                                All.Select(
                                    a => string.Join(
                                        "\t",
                                        new[] {
                                            a.Server, a.Id, a.Name.Replace('\t', ' '), a.Icon ?? "", a.Key,
                                            a.Used.Ticks.ToString()
                                        })).ToArray())),
                        true));
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Accounts not saved: " + e.Message);
            }
        }

        internal static void SaveServers()
        {
            try
            {
                File.WriteAllLines(
                    Place("NebulaServers.txt"),
                    new[] { "# name|web address|photon address" }.Concat(
                        Servers.Select(s => s.Name.Replace('|', ' ') + "|" + s.Api + "|" + s.Photon)).ToArray());
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Servers not saved: " + e.Message);
            }
        }

        internal static void Tick()
        {
            var u = Web.SignedIn ? APIUser.CurrentUser : null;
            if (u == null || string.IsNullOrEmpty(u.id))
            {
                seen = "";
                return;
            }

            if (asking || seen == u.id + Rewriter.ApiRoot)
                return;
            seen = u.id + Rewriter.ApiRoot;
            Web.Forget();
            Login.In();
            SignedIn();
            var account = Mine(u.id);
            if (account == null)
            {
                RequestKey();
                return;
            }

            account.Name = Text.OneLine(u.displayName);
            account.Icon = u.userIcon ?? "";
            account.Used = DateTime.UtcNow;
            Save();
        }

        static void RequestKey()
        {
            var user = APIUser.CurrentUser;
            var account = new Account
            {
                Server = Rewriter.ApiRoot,
                Id = user.id,
                Name = Text.OneLine(user.displayName),
                Icon = user.userIcon ?? "",
                Used = DateTime.UtcNow
            };
            asking = true;
            Web.Send("POST", "/nebula/keys", Json.Object("name", Environment.MachineName), (status, answer) =>
            {
                asking = false;
                account.Key = Json.Get(answer, "key");
                if (status != 200 || account.Key == "")
                {
                    KeyRefused(Web.Wrong(status, answer));
                    return;
                }

                All.Add(account);
                Save();
            });
        }

        internal static void Drop(Account a)
        {
            All.Remove(a);
            Save();
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Blob
        {
            internal int Size;
            internal IntPtr Data;
        }

        [DllImport("crypt32", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(
            ref Blob from, string what, IntPtr salt, IntPtr none, IntPtr ask, int flags, ref Blob to);

        [DllImport("crypt32", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptUnprotectData(
            ref Blob from, IntPtr what, IntPtr salt, IntPtr none, IntPtr ask, int flags, ref Blob to);

        [DllImport("kernel32")]
        static extern IntPtr LocalFree(IntPtr p);

        static byte[] Lock(byte[] b, bool on)
        {
            var from = new Blob { Size = b.Length, Data = Marshal.AllocHGlobal(Math.Max(1, b.Length)) };
            var to = new Blob();
            try
            {
                Marshal.Copy(b, 0, from.Data, b.Length);
                const int quiet = 1;
                if (
                    !(
                        on
                            ? CryptProtectData(
                                ref from, "Nebula Loader", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, quiet, ref to)
                            : CryptUnprotectData(
                                ref from, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, quiet, ref to)))
                    throw new InvalidOperationException("Windows refused (" + Marshal.GetLastWin32Error() + ")");
                var r = new byte[to.Size];
                Marshal.Copy(to.Data, r, 0, to.Size);
                return r;
            }
            finally
            {
                Marshal.FreeHGlobal(from.Data);
                if (to.Data != IntPtr.Zero)
                    LocalFree(to.Data);
            }
        }
    }
}
