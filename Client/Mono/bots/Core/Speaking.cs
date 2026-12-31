// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace NebulaLocal.Core
{
    public sealed partial class BotManager
    {
        private const int FrameMs = 20, LoopEveryMs = 50, SongEveryMs = 40;

        private abstract class Speech
        {
            public readonly int EveryMs;
            public volatile bool Paused;
            public double Late;

            protected Speech(int everyMs) => EveryMs = everyMs;

            public abstract List<byte[]> Next(int count);

            public virtual void Over()
            {
            }
        }

        private volatile Speech _speech;

        private void Speak(Speech what)
        {
            _tunes.Clear();
            _play++;
            _speech = what;
            new Thread(() => Run(what)) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        }

        private void Run(Speech what)
        {
            try
            {
                var clock = Stopwatch.StartNew();
                long sent = 0;
                int number = 0, zero = 0;
                for (long packet = 0; _speech == what; packet++)
                {
                    long wait = packet * what.EveryMs - clock.ElapsedMilliseconds;
                    if (wait > 0)
                        Thread.Sleep((int)wait);
                    else if (wait < -500)
                    {
                        clock.Restart();
                        packet = sent = zero = 0;
                    }

                    int count = (int)((packet + 1) * what.EveryMs / FrameMs - sent);
                    var bots = Speakers(what);
                    if (bots.Count == 0 || what.Paused)
                    {
                        sent += count;
                        continue;
                    }

                    what.Late = Math.Max(0, clock.Elapsed.TotalSeconds - packet * what.EveryMs / 1000.0);
                    var some = what.Next(count);
                    if (some == null)
                        break;
                    if (zero == 0)
                        zero = unchecked(bots[0].ServerTime - (int)sent * FrameMs);
                    int time = unchecked(zero + (int)sent * FrameMs);
                    foreach (var b in bots)
                        b.SendVoice(some, number, time);
                    sent += count;
                    number += some.Count;
                }
            }
            catch (Exception e)
            {
                Warn("The bots stopped playing", e.Message);
            }
            finally
            {
                if (_speech == what)
                    _speech = null;
                what.Over();
            }
        }

        private List<LocalBot> Speakers(Speech what) => what == null ? new List<LocalBot>() : InRoom().ToList();

        private sealed class SoundLoop : Speech
        {
            public volatile List<byte[]> Frames;
            private int _at;

            public SoundLoop() : base(LoopEveryMs)
            {
            }

            public override List<byte[]> Next(int count)
            {
                var frames = Frames;
                var some = new List<byte[]>(count);
                for (int i = 0; i < count; i++)
                    some.Add(frames[_at++ % frames.Count]);
                return some;
            }
        }

        private readonly object _soundGate = new();
        private Sound _sound = new();

        private static Sound SoundIn(JsonElement j) => new Sound
        {
            Shape = Str(j, "shape"),
            Pitch = Dbl(j, "pitch"),
            Volume = Dbl(j, "volume"),
            Seconds = Dbl(j, "seconds"),
            Slide = Dbl(j, "slide"),
            Wobble = Dbl(j, "wobble"),
            WobbleRate = Dbl(j, "wobbleRate"),
            Robot = Dbl(j, "robot"),
            Crush = Dbl(j, "crush"),
            Grit = Dbl(j, "grit"),
            Echo = Dbl(j, "echo"),
            Chop = Dbl(j, "chop")
        }.Tidy();

        private void SetSound(Sound s)
        {
            lock (_soundGate)
            {
                _sound = s;
                if (_speech is SoundLoop loop)
                    loop.Frames = Opus.Loop(s.Make());
            }
        }

        private void SayOnce()
        {
            List<byte[]> frames;
            lock (_soundGate)
                frames = Opus.Loop(_sound.Make());
            PlayFrames("a sound", frames, false, false);
        }

        private void LoopSound(bool on)
        {
            lock (_soundGate)
            {
                var now = _speech as SoundLoop;
                if (!on)
                {
                    if (now != null)
                        _speech = null;
                    return;
                }

                if (now == null && Need().Count > 0)
                    Speak(new SoundLoop { Frames = Opus.Loop(_sound.Make()) });
            }
        }

        private sealed class Playlist : Speech
        {
            private readonly BotManager _all;
            private readonly string[] _files;
            private readonly object _gate = new();
            private int _index;
            private Song _song;
            public volatile bool Repeat;

            public Playlist(BotManager all, string[] files, int index) : base(SongEveryMs)
            {
                _all = all;
                _files = files;
                _index = index;
                _song = new Song(files[index]);
            }

            public override List<byte[]> Next(int count)
            {
                lock (_gate)
                {
                    var some = new List<byte[]>(count);
                    while (some.Count < count)
                    {
                        var packet = _song.Next(_all._mix);
                        if (packet != null)
                            some.Add(packet);
                        else if (Repeat)
                            _song.Seek(0);
                        else if (!Turn(1))
                            return null;
                    }

                    return some;
                }
            }

            public bool Turn(int by)
            {
                lock (_gate)
                {
                    for (int tried = 0; tried < _files.Length; tried++)
                    {
                        _index = ((_index + by) % _files.Length + _files.Length) % _files.Length;
                        try
                        {
                            var next = new Song(_files[_index]);
                            _song.Dispose();
                            _song = next;
                            return true;
                        }
                        catch (Exception e)
                        {
                            _all.Log("panel", "warn", Path.GetFileName(_files[_index]) + ": " + e.Message);
                        }
                    }

                    return false;
                }
            }

            public void Skip(double seconds)
            {
                lock (_gate)
                    _song.Seek(_song.At + seconds);
            }

            public object Say()
            {
                lock (_gate)
                    return new
                    {
                        on = true,
                        paused = Paused,
                        name = _song.Name,
                        at = Math.Round(_song.At, 1),
                        of = Math.Round(_song.Seconds, 1)
                    };
            }

            public override void Over()
            {
                lock (_gate)
                    _song.Dispose();
            }
        }

        private volatile Mix _mix = new();

        private static Mix MixIn(JsonElement j) => new Mix
        {
            Volume = Dbl(j, "volume"),
            Speed = Dbl(j, "speed"),
            Pitch = Dbl(j, "pitch"),
            Bass = Dbl(j, "bass"),
            Echo = Dbl(j, "echo"),
            Grit = Dbl(j, "grit")
        }.Tidy();

        private void Music(JsonElement j)
        {
            var now = _speech as Playlist;
            switch (Str(j, "do"))
            {
                case "play":
                {
                    var files = j.TryGetProperty("files", out var l) && l.ValueKind == JsonValueKind.Array
                        ? l.EnumerateArray()
                        .Select(x => x.GetString() ?? "")
                        .Where(f => f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) && File.Exists(f))
                        .ToArray() : new string[0];
                    int index = Array.IndexOf(files, Str(j, "file"));
                    if (index < 0)
                        Warn("That song isn't there any more", "");
                    else if (Need().Count > 0)
                        try
                        {
                            Speak(new Playlist(this, files, index) { Repeat = Bool(j, "repeat") });
                        }
                        catch (Exception e)
                        {
                            Warn("That song can't be played", e.Message);
                        }

                    break;
                }

                case "stop" when _speech is Playlist or Backing:
                    _speech = null;
                    break;
                case "pause" when _speech is Playlist or Backing:
                    if (_speech is { } what)
                        what.Paused = Bool(j, "on");
                    break;
                case "next" when now != null:
                    now.Turn(1);
                    break;
                case "previous" when now != null:
                    now.Turn(-1);
                    break;
                case "skip" when now != null:
                    now.Skip(Dbl(j, "seconds"));
                    break;
                case "set" when now != null:
                    now.Repeat = Bool(j, "repeat");
                    break;
            }
        }

        private object SpeechMsg() => new { loop = _speech is SoundLoop, song = (_speech as Playlist)?.Say() ?? (_speech as Backing)?.Say() };
    }
}
