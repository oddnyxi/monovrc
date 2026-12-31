// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using MelonLoader;
using NebulaLocal.Core;
using UnityEngine;

namespace MonoVRC
{
    static class Tapes
    {
        static Tape making, mine;
        static float began;
        static bool ofMe;
        static string whose;

        internal static readonly TapeWay Way = new TapeWay();
        internal static bool WithVoice = true;
        internal static string Picked = "";
        internal static int Version;

        internal static string Folder
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "MonoVRC", "Recordings"); }
        }

        internal static string[] Files()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                return new DirectoryInfo(Folder).GetFiles("*.tape").OrderByDescending(f => f.LastWriteTimeUtc)
                    .Select(f => f.FullName).ToArray();
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        internal static bool Making
        {
            get { return making != null; }
        }

        internal static bool Wants(bool own)
        {
            return making != null && ofMe == own;
        }

        internal static string Says
        {
            get
            {
                return making != null
                    ? "Recording " + whose + ": " + (int)(Time.unscaledTime - began) + " s, "
                        + making.Bits.Count(b => !b.Voice) + " movements"
                    : mine != null ? "You are playing " + mine.Name
                    : Bots.Playback != null ? "The bots are playing " + Bots.Playback : "Ready to record";
            }
        }

        internal static void Start(Person p)
        {
            if (p == null || !p.Here)
            {
                Toast.Say("Load into a world first");
                return;
            }

            making = new Tape { From = p.Id };
            ofMe = p.Me;
            whose = p.Me ? "you" : p.Name;
            began = Time.unscaledTime;
            Toast.Say("Recording " + whose);
        }

        internal static void Heard(int from, byte code, byte[] b)
        {
            if (making == null || from != making.From || code == 1 && !WithVoice)
                return;
            making.Add((int)((Time.unscaledTime - began) * 1000), code, b);
        }

        internal static void Finish()
        {
            var t = making;
            making = null;
            if (t == null)
                return;
            if (!t.Bits.Any(b => b.PoseAt >= 0))
            {
                Toast.Say("Nothing moved, so nothing was saved");
                return;
            }

            Directory.CreateDirectory(Folder);
            var name = new string((whose == "you" ? "Me" : whose)
                .Where(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) < 0).Take(24).ToArray()).Trim(' ', '.');
            Picked = Path.Combine(Folder, (name == "" ? "Someone" : name) + " " + DateTime.Now.ToString("MMM d HH.mm.ss") + ".tape");
            t.Save(Picked);
            Version++;
            Toast.Say("Saved, " + t.Length / 1000 + " seconds");
        }

        internal static void Delete(string file)
        {
            File.Delete(file);
            Version++;
        }

        internal static void ByBots(string file)
        {
            Bots.PlayTape(Tape.Load(file), Way);
        }

        internal static bool Mine
        {
            get { return mine != null; }
        }

        static double at;
        static int next;

        internal static void ByMe(string file)
        {
            if (People.Me == null)
            {
                Toast.Say("Load into a world first");
                return;
            }

            if (!Wire.Hooked)
            {
                Toast.Say("This needs the Photon hook, which isn't there. The log says why");
                return;
            }

            var t = Tape.Load(file);
            at = next = 0;
            mine = t;
            Toast.Say("The others now see the recording instead of you");
        }

        internal static void Stop()
        {
            mine = null;
            Bots.PlayTape(null, Way);
        }

        internal static void NewWorld()
        {
            making = mine = null;
        }

        internal static void Tick()
        {
            if (making != null && Time.unscaledTime - began > Tape.LongestMs / 1000f)
                Finish();
            if (mine == null)
                return;
            if (People.Me == null)
            {
                mine = null;
                return;
            }

            at += Math.Min(Time.unscaledDeltaTime, .5f) * 1000 * Way.Speed;
            if (at < mine.Length + 400)
                return;
            at = next = 0;
            if (Way.Loop)
                return;
            mine = null;
            Toast.Say("The recording is over: they see you again");
        }

        internal static bool Change(byte[] b, int place)
        {
            var l = mine.Bits;
            Tape.Bit now = null;
            for (int i = next; i < l.Count && l[i].At <= at; i++)
                if (l[i].PoseAt >= 0)
                    now = l[next = i];
            if (now == null)
                now = l.Find(x => x.PoseAt >= 0);
            if (now == null || now.Data.Length != b.Length || now.PoseAt != place)
                return false;
            var number = BitConverter.ToUInt16(b, place + 39);
            Buffer.BlockCopy(now.Data, 8, b, 8, b.Length - 8);
            BitConverter.GetBytes(number).CopyTo(b, place + 39);
            return true;
        }
    }
}
