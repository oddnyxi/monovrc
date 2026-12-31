// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace NebulaLocal.Core
{
    public sealed partial class BotManager
    {
        private const int LoopEveryMs = 50, FrameMs = 20;
        private readonly object _soundGate = new();
        private Sound _sound = new();
        private volatile List<byte[]> _loopFrames;
        private volatile int _loopRun, _loopVoices = 1;
        private volatile bool _looping;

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
                _loopFrames = _looping ? Opus.Loop(s.Make()) : null;
            }
        }

        private List<byte[]> SoundFrames()
        {
            lock (_soundGate)
                return _loopFrames ??= Opus.Loop(_sound.Make());
        }

        private void LoopSound(bool on, int voices)
        {
            _loopVoices = Math.Clamp(voices, 1, MostSpeaking);
            if (!on)
            {
                _looping = false;
                return;
            }

            if (_looping || Need().Count == 0)
                return;
            _tunes.Clear();
            _play++;
            lock (_soundGate)
            {
                SoundFrames();
                _looping = true;
            }

            int run = ++_loopRun;
            new Thread(() => RunLoop(run)) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        }

        private void RunLoop(int run)
        {
            var clock = Stopwatch.StartNew();
            long sent = 0;
            int at = 0, number = 0, zero = 0;
            for (long packet = 0; _looping && _loopRun == run; packet++)
            {
                long wait = packet * LoopEveryMs - clock.ElapsedMilliseconds;
                if (wait > 0)
                    Thread.Sleep((int)wait);
                else if (wait < -500)
                {
                    clock.Restart();
                    packet = sent = zero = 0;
                }

                try
                {
                    var bots = LoopBots();
                    var frames = _loopFrames;
                    int count = (int)((packet + 1) * LoopEveryMs / FrameMs - sent);
                    if (bots.Count == 0 || frames == null)
                    {
                        sent += count;
                        continue;
                    }

                    if (zero == 0)
                        zero = unchecked(bots[0].ServerTime - (int)sent * FrameMs);
                    var some = new List<byte[]>(count);
                    for (int i = 0; i < count; i++)
                        some.Add(frames[at++ % frames.Count]);
                    int time = unchecked(zero + (int)sent * FrameMs);
                    foreach (var b in bots)
                        b.SendVoice(some, number, time);
                    sent += count;
                    number += count;
                }
                catch (Exception e)
                {
                    Log("panel", "warn", "voice loop: " + e.Message);
                }
            }
        }

        private List<LocalBot> LoopBots() => _looping ? InRoom()
            .AsEnumerable()
            .Reverse()
            .Take(_loopVoices)
            .ToList() : new List<LocalBot>();

        private object SoundMsg() => new
        {
            on = _looping,
            voices = _loopVoices,
            shape = _sound.Shape,
            pitch = _sound.Pitch,
            volume = _sound.Volume,
            seconds = _sound.Seconds,
            slide = _sound.Slide,
            wobble = _sound.Wobble,
            wobbleRate = _sound.WobbleRate,
            robot = _sound.Robot,
            crush = _sound.Crush,
            grit = _sound.Grit,
            echo = _sound.Echo,
            chop = _sound.Chop
        };
    }
}
