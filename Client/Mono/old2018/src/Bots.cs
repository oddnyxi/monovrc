// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using MelonLoader;
using VRC.Core;

namespace Mono2018
{
    sealed class Bot
    {
        internal string Id, Name;
        internal int State;

        internal string Says { get { return State == 2 ? "in a world" : State == 1 ? "signed in" : "off"; } }
    }

    static class Bots
    {
        internal static Bot[] List = new Bot[0];
        internal static string Says = "", Song = "", Clip = "";
        internal static bool Paused, Follow, Elsewhere;
        internal static int Version;
        static bool on;
        static readonly object gate = new object();
        static readonly Queue<string> came = new Queue<string>(), going = new Queue<string>();
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static bool wanted, running;
        static string trouble;
        static float next, retry;
        static bool watched;

        internal static readonly string Folder = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "MonoVRC");

        static string Program
        {
            get { return Path.Combine(MelonLoader.Utils.MelonEnvironment.PluginsDirectory, "MonoBots.exe"); }
        }

        internal static bool Staff
        {
            get
            {
                var u = APIUser.CurrentUser;
                return u != null && (u.developerType == APIUser.DeveloperType.Internal || u.developerType == APIUser.DeveloperType.Moderator);
            }
        }

        internal static bool Ready { get { return on; } }
        internal static int InWorld { get { return List.Count(b => b.State == 2); } }

        internal static void Want()
        {
            wanted = true;
        }

        internal static bool Tell(string line)
        {
            if (!on)
            {
                Kit.Say(Elsewhere ? "Another Nebula Bots program has your bots. Close it first" : "The bots are still starting");
                return false;
            }

            Put(line);
            return true;
        }

        static void Put(string line)
        {
            lock (gate)
                going.Enqueue(line);
            wake.Set();
        }

        internal static bool Send(string cmd, params object[] more)
        {
            var b = new StringBuilder("{\"cmd\":").Append(Quote(cmd));
            bool ids = false;
            for (int i = 0; i + 1 < more.Length; i += 2)
            {
                ids |= (string)more[i] == "ids";
                b.Append(',').Append(Quote((string)more[i])).Append(':').Append(Value(more[i + 1]));
            }

            if (!ids)
                b.Append(",\"ids\":[]");
            return Tell("do\t" + cmd + "\t" + b.Append('}'));
        }

        internal static void Come(params string[] ids)
        {
            if (APIUser.CurrentUser != null && People.Me != null)
                Tell("come\t" + APIUser.CurrentUser.id + "\t" + Value(ids));
        }

        internal static void Play(string file, bool song, bool loop, float speed, float strength)
        {
            Tell("clip\t" + file + "\t" + (song ? "1" : "0") + "\t" + (loop ? "1" : "0") + "\t"
                + speed.ToString(CultureInfo.InvariantCulture) + "\t" + strength.ToString(CultureInfo.InvariantCulture));
        }

        static string Value(object v)
        {
            var many = v as string[];
            if (many != null)
                return "[" + string.Join(",", many.Select(x => Quote(x)).ToArray()) + "]";
            return v is bool ? (bool)v ? "true" : "false" : v is int || v is float ? Convert.ToString(v, CultureInfo.InvariantCulture) : Quote(v as string ?? "");
        }

        static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            foreach (var c in s)
                if (c == '"' || c == '\\')
                    b.Append('\\').Append(c);
                else if (c < ' ' || c > '~')
                    b.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    b.Append(c);
            return b.Append('"').ToString();
        }

        internal static void Tick()
        {
            for (;;)
            {
                string l;
                lock (gate)
                    l = came.Count == 0 ? null : came.Dequeue();
                if (l == null)
                    break;
                Hear(l.Split('\t'));
            }

            var bad = trouble;
            if (bad != null)
            {
                trouble = null;
                MelonLogger.Warning("The bots: " + bad);
                Says = "The bots couldn't start";
                Version++;
            }

            float now = UnityEngine.Time.unscaledTime;
            if (wanted && !running && now > retry && Staff)
            {
                retry = now + 20;
                Start();
            }

            if (!running || now < next)
                return;
            next = now + 2;
            bool look = Kit.Open && Pages.AtBots;
            if (look != watched)
                Put("watch\t" + ((watched = look) ? "1" : "0"));
            var key = APIUser.CurrentUser == null ? "" : ApiCredentials.GetAuthToken() ?? "";
            Put("me\t" + key + "\t" + Api + "\t" + Address.Photon);
        }

        static string Api
        {
            get
            {
                var other = Trace.On ? Environment.GetEnvironmentVariable("MONO_TEST_API") : null;
                return other != null && new Uri(other).IsLoopback ? other : Address.Api;
            }
        }

        static void Hear(string[] m)
        {
            switch (m[0])
            {
                case "state":
                    if (m.Length < 6)
                        return;
                    on = m[1] == "1" && m[2] == "on";
                    Elsewhere = m[2] == "elsewhere";
                    Says = m[1] == "0" ? "Only moderators and admins can run bots" : on ? m[3] : Elsewhere ? "Another program has your bots" : "The bots are starting";
                    Follow = m[4] == "1";
                    Clip = m[5];
                    Version++;
                    break;
                case "bots":
                    var x = m.Length < 2 || m[1] == "" ? new string[0] : m[1].Split('|');
                    List = Enumerable.Range(0, x.Length / 3).Select(i => new Bot { Id = x[i * 3], Name = x[i * 3 + 1], State = int.Parse(x[i * 3 + 2]) }).ToArray();
                    Version++;
                    break;
                case "song":
                    Song = m.Length > 1 ? m[1] : "";
                    Paused = m.Length > 2 && m[2] == "1";
                    Version++;
                    break;
                case "say":
                    Kit.Say(m[1]);
                    break;
                case "log":
                    MelonLogger.Msg("[Bots] " + m[1]);
                    break;
                case "gone":
                    running = on = watched = false;
                    List = new Bot[0];
                    Song = Clip = "";
                    Says = "The bots are off";
                    Version++;
                    break;
            }
        }

        static void Start()
        {
            if (!File.Exists(Program))
            {
                trouble = "MonoBots.exe isn't next to Mono2018.dll in the Plugins folder";
                wanted = false;
                return;
            }

            running = true;
            Says = "The bots are starting";
            var t = new Thread(Run) { IsBackground = true, Name = "MONO bots" };
            t.Start();
        }

        static void Run()
        {
            TcpListener door = null;
            try
            {
                door = new TcpListener(IPAddress.Loopback, 0);
                door.Start(1);
                var secret = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                var how = new ProcessStartInfo(Program) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Program) };
                how.EnvironmentVariables["MONO_BOTS_PORT"] = ((IPEndPoint)door.LocalEndpoint).Port.ToString();
                how.EnvironmentVariables["MONO_BOTS_SECRET"] = secret;
                using (Process.Start(how))
                {
                }

                for (int i = 0; !door.Pending(); i++)
                {
                    if (i > 150)
                        throw new TimeoutException("they didn't answer");
                    Thread.Sleep(100);
                }

                using (var line = door.AcceptTcpClient())
                {
                    door.Stop();
                    line.NoDelay = true;
                    var s = line.GetStream();
                    var read = new StreamReader(s, new UTF8Encoding(false));
                    if (read.ReadLine() != secret)
                        throw new InvalidOperationException("somebody else answered");
                    var end = false;
                    var write = new Thread(() =>
                    {
                        while (!end)
                        {
                            string l;
                            lock (gate)
                                l = going.Count == 0 ? null : going.Dequeue();
                            if (l == null)
                            {
                                wake.WaitOne(500, false);
                                continue;
                            }

                            var b = Encoding.UTF8.GetBytes(l.Replace('\n', ' ').Replace('\r', ' ') + "\n");
                            try
                            {
                                s.Write(b, 0, b.Length);
                            }
                            catch (Exception)
                            {
                                return;
                            }
                        }
                    }) { IsBackground = true, Name = "MONO bots, out" };
                    write.Start();
                    try
                    {
                        for (string l = read.ReadLine(); l != null; l = read.ReadLine())
                            lock (gate)
                                came.Enqueue(l);
                    }
                    finally
                    {
                        end = true;
                        wake.Set();
                    }
                }
            }
            catch (Exception e)
            {
                trouble = e.Message;
            }
            finally
            {
                if (door != null)
                    door.Stop();
                lock (gate)
                {
                    going.Clear();
                    came.Enqueue("gone");
                }
            }
        }
    }
}
