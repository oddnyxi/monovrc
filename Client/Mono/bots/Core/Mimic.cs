// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using NebulaLocal.Photon;
using NebulaLocal.Protocol;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public sealed partial class BotManager
    {
        private const int CopyTickMs = 10;
        private const int AvatarCheckMs = 1000;
        private const int TargetCacheMs = 250;

        private const int FastTotal = 200, FastestMs = 50, ActingMs = 80, NormalMs = 250;

        private sealed class Copying
        {
            public string Target = "";
            public bool Body, Voice, Emoji, Chat, Avatar;
            public bool Trail;
            public bool Echo;
            public int DelayMs;
            public bool Any => Body || Voice || Emoji || Chat || Avatar;
        }

        private volatile Copying _copying = new();
        private readonly Dictionary<LocalBot, Queue<(long due, Action act)>> _later = new();
        private Timer _copyTimer;
        private long _targetAt, _avatarAt, _saidAt, _listenAt;
        private string _targetRoom, _copiedAvatar = "", _saidLast;
        private int _targetActor;
        private bool _fast;
        private int _ticking;

        private void Mimic(JsonElement j)
        {
            var c = new Copying
            {
                Target = Str(j, "target"),
                Body = Bool(j, "body"),
                Voice = Bool(j, "voice"),
                Emoji = Bool(j, "emoji"),
                Chat = Bool(j, "chat"),
                Avatar = Bool(j, "avatar"),
                Trail = Bool(j, "trail"),
                Echo = Bool(j, "echo"),
                DelayMs = (int)(Sys.Clamp(Dbl(j, "delay"), 0, 5) * 1000)
            };
            bool was = _copying.Any;
            _copying = c;
            _targetAt = 0;
            _copiedAvatar = "";
            lock (_later)
                _later.Clear();
            _listenAt = 0;
            foreach (var b in InRoom())
            {
                b.Trailing = c.Body && c.Trail;
                if (!c.Voice)
                    b.Repeats(0, false);
            }

            _copyTimer?.Dispose();
            _copyTimer = c.Any ? new Timer(_ => CopyTick(), null, CopyTickMs, CopyTickMs) : null;
            if (c.Any != was)
                Log("panel", "info", c.Any ? "copying" : "copying stopped");
        }

        private void Fast(bool on)
        {
            _fast = on;
            SetRates();
            Log("panel", "info", on ? "bots move at the fast rate" : "bots move at the game's own rate");
        }

        private void SetRates()
        {
            var bots = InRoom();
            for (int i = 0; i < bots.Count; i++)
            {
                bots[i].Row = i;
                bots[i].Acting = _acting;
            }

            int most = _fast || _acting?.Clip != null ? FastestMs : _acting != null ? ActingMs : NormalMs;
            int ms = most == NormalMs ? NormalMs : Sys.Clamp(bots.Count * 1000 / FastTotal, most, NormalMs);
            foreach (var b in bots)
                b.SetRate(ms);
        }

        private object CopyingMsg()
        {
            var c = _copying;
            return new
            {
                target = c.Target,
                body = c.Body,
                voice = c.Voice,
                emoji = c.Emoji,
                chat = c.Chat,
                avatar = c.Avatar,
                trail = c.Trail,
                echo = c.Echo,
                delay = c.DelayMs / 1000.0
            };
        }

        private void CopyEvent(LocalBot ear, int sender, byte code, PV data)
        {
            var c = _copying;
            if (!c.Any || data == null || sender != TargetIn(ear, c))
                return;
            var bots = InRoom().Where(b => b.Room == ear.Room).ToList();
            var bytes = data.Kind == "byte[]" ? data.Bytes : null;
            switch (code)
            {
                case Ev.Voice when c.Voice && bytes?.Length > 12:
                {
                    int time = BitConverter.ToInt32(bytes, Dialect.VoiceTime) + c.DelayMs;
                    if (_speech is { Paused: false })
                        break;
                    foreach (var b in bots)
                        After(b, c.DelayMs, () => b.RepeatVoice(bytes, time, c.Echo ? 0 : sender));
                    break;
                }

                case 6 when c.Emoji && bytes != null && Rpc.IsEmoji(bytes):
                    foreach (var b in bots)
                        After(b, c.DelayMs, () => b.RepeatCall(bytes, sender));
                    break;
                case Ev.ChatBoxMessage when c.Chat:
                    CopyChat(bots, c, data.S);
                    break;
                case Ev.NebulaCall when c.Chat:
                    CopyChat(bots, c, ChatIn(data.S));
                    break;
                default:
                    if (c.Body)
                        CopyBody(bots, c, Mirror.Observe(sender, code, data));
                    break;
            }
        }

        private void CopyBody(List<LocalBot> bots, Copying c, Mirror.Packet p)
        {
            if (p == null || p.PoseAt < 0 && p.Part == 1)
                return;
            for (int i = 0; i < bots.Count; i++)
            {
                var b = bots[i];
                if (c.Trail)
                {
                    var spot = p.PoseAt >= 0 ? PoseReader.Read(p.Data, p.PoseAt).Item1 : b.Position;
                    After(b, c.DelayMs + (i + 1) * 700, () => b.MirrorNow(p, spot));
                }
                else
                    After(b, c.DelayMs, () => b.MirrorNow(p, Drive(b).Item1));
            }
        }

        private void CopyChat(List<LocalBot> bots, Copying c, string text)
        {
            long now = Sys.TickCount64;
            if (string.IsNullOrWhiteSpace(text) || text == _saidLast && now - _saidAt < 500)
                return;
            _saidLast = text;
            _saidAt = now;
            foreach (var b in bots)
                After(b, c.DelayMs, () => b.Say(text.Length > 144 ? text[..144] : text));
        }

        private static string ChatIn(string call)
        {
            using var d = JsonDocument.Parse(call ?? "null");
            var r = d.RootElement;
            return r.ValueKind == JsonValueKind.Object && Str(r, "n") == "chat" && r.TryGetProperty("d", out var said)
                ? Str(said, "text")
                : null;
        }

        private void After(LocalBot bot, int ms, Action act)
        {
            if (ms <= 0)
            {
                act();
                return;
            }

            lock (_later)
            {
                if (!_later.TryGetValue(bot, out var q))
                    _later[bot] = q = new();
                q.Enqueue((Sys.TickCount64 + ms, act));
            }
        }

        private void CopyTick()
        {
            if (Interlocked.Exchange(ref _ticking, 1) == 1)
                return;
            long now = Sys.TickCount64;
            List<Action> due = null;
            lock (_later)
                foreach (var q in _later.Values)
                    while (q.Count > 0 && q.Peek().due <= now)
                        (due ??= new()).Add(q.Dequeue().act);
            try
            {
                due?.ForEach(act => act());
                Listen(_copying, now);
                if (_copying.Avatar && now - Interlocked.Read(ref _avatarAt) > AvatarCheckMs)
                {
                    Interlocked.Exchange(ref _avatarAt, now);
                    CopyAvatar(_copying);
                }
            }
            catch (Exception e)
            {
                Log("panel", "warn", "copying: " + e.Message);
            }
            finally
            {
                Volatile.Write(ref _ticking, 0);
            }
        }

        private void Listen(Copying c, long now)
        {
            if (!c.Voice || now - _listenAt < TargetCacheMs)
                return;
            _listenAt = now;
            foreach (var bots in InRoom().GroupBy(b => b.Room))
            {
                var ear = bots.FirstOrDefault(IsObserver);
                int who = ear == null ? 0 : TargetIn(ear, c);
                foreach (var b in bots)
                    b.Repeats(who, b == ear);
            }
        }

        private void CopyAvatar(Copying c)
        {
            var ear = InRoom().FirstOrDefault();
            if (ear == null)
                return;
            int actor = TargetIn(ear, c);
            var id = ear.Players.FirstOrDefault(p => p.Actor == actor)?.AvatarId;
            if (string.IsNullOrEmpty(id) || id == _copiedAvatar)
                return;
            _copiedAvatar = id;
            _ = WearOne(id, Running());
        }

        private int TargetIn(LocalBot ear, Copying c)
        {
            long now = Sys.TickCount64;
            if (now - _targetAt < TargetCacheMs && _targetRoom == ear.Room)
                return _targetActor;
            var who = c.Target != "" ? c.Target : _set.meId;
            _targetActor = who != "" && Center(ear, who, out _, out _, out var actor) && !Ours(ear).Contains(actor)
                ? actor
                : 0;
            _targetRoom = ear.Room;
            _targetAt = now;
            return _targetActor;
        }
    }
}
