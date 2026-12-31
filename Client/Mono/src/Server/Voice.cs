// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MelonLoader;
using NebulaLocal.Core;
using UnityEngine;

namespace MonoVRC
{
    static class Voice
    {
        const int PerPacket = 2, Ahead = 15, Rate = 48000, Lead = Rate / 5;

        struct Piece
        {
            internal byte[] Opus;
            internal short[] Wave;
        }

        static readonly ConcurrentQueue<Piece> ready = new ConcurrentQueue<Piece>();
        static readonly Stopwatch clock = new Stopwatch();
        static volatile Func<Piece?> source;
        static volatile bool over;
        static Thread maker;
        static long sent;
        static int zero, number;

        internal static readonly Mix Mix = new Mix();
        internal static Sound Sound = new Sound();
        internal static bool Hear = true, Paused;
        internal static volatile bool Repeat;
        internal static volatile string Name;
        internal static bool Looping;

        internal static bool On
        {
            get { return source != null && !Paused; }
        }

        internal static bool Busy
        {
            get { return source != null; }
        }

        static readonly object gate = new object();
        static NebulaLocal.Core.Song song;
        static string[] list = new string[0];
        static int index;

        internal static string Says
        {
            get
            {
                if (source == null)
                    return "Your own voice, as always";
                if (Looping)
                    return "Everyone hears your sound" + (Paused ? ", paused" : "");
                lock (gate)
                    return song == null ? "Opening " + Name : Name + "   " + Time_(song.At) + " / " + Time_(song.Seconds)
                        + (Paused ? "   paused" : "");
            }
        }

        static string Time_(double s)
        {
            return (int)s / 60 + ":" + ((int)s % 60).ToString("00");
        }

        internal static void Play(string[] files, string file)
        {
            if (People.Me == null)
            {
                Toast.Say("Load into a world first");
                return;
            }

            Stop();
            Name = Text.OneLine(Path.GetFileNameWithoutExtension(file), 40);
            bool open = false;
            Begin(() =>
            {
                lock (gate)
                {
                    if (!open)
                    {
                        open = true;
                        song = new NebulaLocal.Core.Song(file);
                        list = files;
                        index = Array.IndexOf(files, file);
                    }

                    while (song != null)
                    {
                        var p = song.Next(Mix);
                        if (p != null)
                            return new Piece { Opus = p, Wave = (short[])song.Heard.Clone() };
                        if (Repeat)
                            song.Seek(0);
                        else if (!Turn(1, false))
                            break;
                    }

                    return null;
                }
            });
        }

        static bool Turn(int by, bool around)
        {
            for (int i = index + by; around || i >= 0 && i < list.Length; i += by)
            {
                if (list.Length == 0 || i == index + by * (list.Length + 1))
                    return false;
                int k = (i % list.Length + list.Length) % list.Length;
                try
                {
                    var n = new NebulaLocal.Core.Song(list[k]);
                    song.Dispose();
                    song = n;
                    index = k;
                    Name = Text.OneLine(n.Name, 40);
                    return true;
                }
                catch (Exception e)
                {
                    MelonLogger.Warning(Path.GetFileName(list[k]) + " can't be played: " + e.Message);
                }
            }

            return false;
        }

        internal static void Skip(int by)
        {
            lock (gate)
                if (song != null)
                    Turn(by, true);
        }

        internal static void Forward(double seconds)
        {
            lock (gate)
                if (song != null)
                    song.Seek(song.At + seconds);
        }

        static volatile List<Piece> loop;

        internal static void SetSound()
        {
            if (Looping)
                ThreadPool.QueueUserWorkItem(_ => loop = Make());
        }

        static List<Piece> Make()
        {
            var pcm = Sound.Make();
            var opus = Opus.Loop(pcm);
            return opus.Select((o, i) =>
            {
                var w = new short[Opus.Frame];
                Array.Copy(pcm, i * Opus.Frame, w, 0, w.Length);
                return new Piece { Opus = o, Wave = w };
            }).ToList();
        }

        internal static void Say(bool again)
        {
            if (People.Me == null)
            {
                Toast.Say("Load into a world first");
                return;
            }

            Stop();
            loop = null;
            Name = "Your sound";
            Looping = true;
            int i = 0;
            Begin(() =>
            {
                var l = loop ?? (loop = Make());
                return !again && i >= l.Count ? (Piece?)null : l[i++ % l.Count];
            });
        }

        static void Begin(Func<Piece?> what)
        {
            Piece p;
            while (ready.TryDequeue(out p))
            {
            }

            over = false;
            Paused = false;
            sent = 0;
            zero = Rpc.ServerTime;
            clock.Restart();
            source = what;
            if (maker != null)
                return;
            maker = new Thread(Run) { IsBackground = true, Name = "MONO voice" };
            maker.Start();
        }

        internal static void Stop()
        {
            source = null;
            Looping = false;
            lock (gate)
            {
                if (song != null)
                    song.Dispose();
                song = null;
            }

            Silence();
        }

        static void Run()
        {
            while (true)
            {
                var from = source;
                if (from == null || over || ready.Count >= Ahead)
                {
                    Thread.Sleep(8);
                    continue;
                }

                try
                {
                    var p = from();
                    if (source != from)
                        continue;
                    if (p == null)
                        over = true;
                    else
                        ready.Enqueue(p.Value);
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("Playing through your voice stopped: " + e.Message);
                    Toast.Say("That can't be played: " + e.Message);
                    over = true;
                }
            }
        }

        internal static void Tick()
        {
            if (source == null)
                return;
            if (People.Me == null || over && ready.IsEmpty)
            {
                Stop();
                return;
            }

            if (Paused)
            {
                clock.Reset();
                clock.Start();
                sent = 0;
                zero = Rpc.ServerTime;
                Silence();
                return;
            }

            long due = clock.ElapsedMilliseconds / VoicePacket.FrameMs;
            if (due - sent > 25)
            {
                clock.Restart();
                sent = 0;
                zero = Rpc.ServerTime;
                due = PerPacket;
            }

            while (due - sent >= PerPacket && (ready.Count >= PerPacket || over && !ready.IsEmpty))
            {
                var some = new List<byte[]>();
                Piece p;
                while (some.Count < PerPacket && ready.TryDequeue(out p))
                {
                    some.Add(p.Opus);
                    if (Hear)
                        Loud(p.Wave);
                }

                Rpc.Raw(
                    1, VoicePacket.Write(
                        People.Me.Id, unchecked(zero + (int)sent * VoicePacket.FrameMs), number, some), false);
                sent += PerPacket;
                number += some.Count;
            }
        }

        static AudioSource speaker;
        static AudioClip clip;
        static UnhollowerBaseLib.Il2CppStructArray<float> part;
        static int write;

        static void Loud(short[] wave)
        {
            if (speaker == null)
            {
                var o = new GameObject("MONO voice");
                UnityEngine.Object.DontDestroyOnLoad(o);
                speaker = o.AddComponent<AudioSource>();
                clip = AudioClip.Create("MONO voice", Rate, 1, Rate, false);
                clip.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                speaker.clip = clip;
                speaker.loop = true;
                speaker.spatialBlend = 0;
                part = new UnhollowerBaseLib.Il2CppStructArray<float>(Opus.Frame);
            }

            if (!speaker.isPlaying)
            {
                Empty();
                speaker.timeSamples = 0;
                speaker.Play();
                write = Lead;
            }

            int gap = ((write - speaker.timeSamples) % Rate + Rate) % Rate;
            if (gap < Lead / 5 || gap > Rate / 2)
                write = (speaker.timeSamples + Lead) / Opus.Frame * Opus.Frame % Rate;
            for (int i = 0; i < wave.Length; i++)
                part[i] = wave[i] / 32768f;
            clip.SetData(part, write);
            write = (write + Opus.Frame) % Rate;
        }

        static void Empty()
        {
            clip.SetData(new UnhollowerBaseLib.Il2CppStructArray<float>(Rate), 0);
        }

        internal static void Silence()
        {
            if (speaker != null && speaker.isPlaying)
                speaker.Stop();
        }
    }
}
