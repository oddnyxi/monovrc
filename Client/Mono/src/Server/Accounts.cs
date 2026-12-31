// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MelonLoader;
using VRC.Core;

namespace MonoVRC
{
    sealed class Account
    {
        internal string Server, Id, Name, Icon, Key;
        internal DateTime Used;
    }

    static class Accounts
    {
        const string FileName = "NebulaAccounts.dat";
        const int Fields = 6;

        static readonly List<Account> all = new List<Account>();
        static bool requesting;
        static string current = "";

        internal static event Action SignedIn = delegate { };

        internal static event Action<string> KeyRefused = delegate { };

        static string FilePath => Path.Combine(MelonUtils.UserDataDirectory, FileName);

        internal static bool AnyHere => all.Any(a => a.Server == Rewriter.ApiRoot);

        internal static string Key
        {
            get
            {
                var user = Web.SignedIn ? APIUser.CurrentUser : null;
                return user == null ? null : Find(user.id)?.Key;
            }
        }

        static Account Find(string id) => all.Find(a => a.Server == Rewriter.ApiRoot && a.Id == id);

        internal static void Load()
        {
            all.Clear();
            if (!File.Exists(FilePath))
                return;
            try
            {
                var text = Encoding.UTF8.GetString(DataProtection.Unprotect(File.ReadAllBytes(FilePath)));
                foreach (var line in text.Split('\n'))
                {
                    var p = line.Split('\t');
                    long ticks;
                    if (p.Length == Fields && long.TryParse(p[5], out ticks))
                        all.Add(
                            new Account {
                                Server = p[0], Id = p[1], Name = p[2], Icon = p[3], Key = p[4],
                                Used = new DateTime(ticks, DateTimeKind.Utc)
                            });
                }
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Saved accounts can't be read, so you'll have to sign in again: " + e.Message);
            }
        }

        static void Save()
        {
            try
            {
                var lines = all.Select(
                    a => string.Join(
                        "\t",
                        new[] { a.Server, a.Id, a.Name, a.Icon, a.Key, a.Used.Ticks.ToString() }.Select(
                            x => (x ?? "").Replace('\t', ' ')).ToArray()));
                File.WriteAllBytes(
                    FilePath, DataProtection.Protect(Encoding.UTF8.GetBytes(string.Join("\n", lines.ToArray()))));
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Accounts not saved: " + e.Message);
            }
        }

        internal static void Tick()
        {
            var user = Web.SignedIn ? APIUser.CurrentUser : null;
            if (user == null || string.IsNullOrEmpty(user.id))
            {
                current = "";
                return;
            }

            if (requesting || current == user.id + Rewriter.ApiRoot)
                return;
            current = user.id + Rewriter.ApiRoot;
            Web.Forget();
            SignedIn();

            var account = Find(user.id);
            if (account == null)
            {
                RequestKey();
                return;
            }

            account.Name = Text.OneLine(user.displayName);
            account.Icon = user.userIcon;
            account.Used = DateTime.UtcNow;
            Save();
        }

        internal static void RenewKey()
        {
            var user = APIUser.CurrentUser;
            if (requesting || user == null)
                return;
            all.Remove(Find(user.id));
            Save();
            RequestKey();
        }

        static void RequestKey()
        {
            var user = APIUser.CurrentUser;
            var account = new Account
            {
                Server = Rewriter.ApiRoot,
                Id = user.id,
                Name = Text.OneLine(user.displayName),
                Icon = user.userIcon,
                Used = DateTime.UtcNow
            };
            requesting = true;
            Web.Send("POST", "/nebula/keys", Json.Object("name", Environment.MachineName), (status, answer) =>
            {
                requesting = false;
                account.Key = Json.Get(answer, "key");
                if (status != 200 || account.Key == "")
                {
                    KeyRefused(Web.Wrong(status, answer));
                    return;
                }

                all.Add(account);
                Save();
            });
        }
    }
}
