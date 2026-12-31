using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NebulaLocal.Core;

namespace Mono.Player
{
    sealed class Asked : IDisposable
    {
        private readonly string _file;
        private Process _p;
        public Asked(string file) => _file = file;

        public string[] Ask(params string[] line)
        {
            lock (this)
            {
                if (_p == null || _p.HasExited)
                    _p = Process.Start(new ProcessStartInfo(_file)
                    {
                        RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
                        StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false)
                    });
                _p.StandardInput.WriteLine(string.Join("\t", line.Select(x => Regex.Replace(x, @"[\t\r\n]+", " "))));
                _p.StandardInput.Flush();
                var got = (_p.StandardOutput.ReadLine() ?? "error\tthe speech program stopped").Split('\t');
                if (got[0] == "error")
                    throw new Exception(got[1]);
                return got;
            }
        }

        public void Dispose()
        {
            try
            {
                _p?.Kill();
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    static class Ffmpeg
    {
        public static readonly string At = Find();

        private static string Find()
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                if (d != "" && File.Exists(Path.Combine(d, "ffmpeg.exe")))
                    return Path.Combine(d, "ffmpeg.exe");
            var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
            return Directory.Exists(winget) ? Directory.EnumerateFiles(winget, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault() : null;
        }

        private const int LongestMs = 60000;
        private static volatile Process _now;

        public static void Stop() => Stop(_now);

        private static void Stop(Process p)
        {
            try
            {
                p?.Kill();
            }
            catch (Exception)
            {
            }
        }

        public static (byte[] output, string said) Run(string folder, params string[] a)
        {
            if (At == null)
                throw new Exception("ffmpeg isn't on this PC");
            var i = new ProcessStartInfo(At) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder };
            foreach (var x in new[] { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" }.Concat(a))
                i.ArgumentList.Add(x);
            using var p = Process.Start(i);
            _now = p;
            using var end = new Timer(_ => Stop(p), null, LongestMs, Timeout.Infinite);
            var err = p.StandardError.ReadToEndAsync();
            using var ms = new MemoryStream();
            p.StandardOutput.BaseStream.CopyTo(ms);
            p.WaitForExit();
            _now = null;
            if (p.ExitCode != 0)
                throw new Exception("ffmpeg: " + (err.Result.Trim() is { Length: > 0 } e ? e : "took too long"));
            return (ms.ToArray(), err.Result);
        }
    }

    sealed class Mouth
    {
        private const int EveryMs = 40;
        private readonly string _dir;
        private readonly Asked _speech;
        private readonly BlockingCollection<(long turn, string text)> _say = new();
        private static readonly SortedSet<long> Turns = new();
        private static long _turns;

        public static int Waiting
        {
            get
            {
                lock (Turns)
                    return Turns.Count;
            }
        }

        public static Func<bool> Busy = () => false;

        public string Voice = "David";
        public int Rate = 1;
        public double Pitch = 1;
        public volatile bool Shut;
        public Func<LocalBot> Bot;
        public Action<float[], string> Starts = (_, _) => { };
        public Action<string> Tell = _ => { };

        public Mouth(string dir, Asked speech)
        {
            (_dir, _speech) = (dir, speech);
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
        }

        public void Say(string s)
        {
            lock (Turns)
            {
                Turns.Add(++_turns);
                _say.Add((_turns, s));
            }
        }

        private static void Done(long turn)
        {
            lock (Turns)
                Turns.Remove(turn);
        }

        private void MyTurn(long turn)
        {
            var clock = Stopwatch.StartNew();
            while (!Shut)
            {
                lock (Turns)
                    if (Turns.Min == turn && !(Busy() && clock.Elapsed.TotalSeconds < 40))
                        return;
                Thread.Sleep(60);
            }
        }

        public void Hush()
        {
            while (_say.TryTake(out var x))
                Done(x.turn);

            Shut = true;
        }

        public short[] Make(string text)
        {
            if (Regex.Match(text, @"^\*hums for (\d+) seconds\*$") is { Success: true } m)
                return Hum(int.Parse(m.Groups[1].Value), new Random());
            var wav = Path.Combine(_dir, "say.wav");
            _speech.Ask("say", wav, Voice, Rate.ToString(), text);
            var how = (Math.Abs(Pitch - 1) > .01 ? $"rubberband=pitch={Pitch.ToString("0.00", CultureInfo.InvariantCulture)}:formant=shifted," : "")
                + "highpass=f=90,acompressor=threshold=0.12:ratio=2.5:makeup=1.6,alimiter=limit=0.8";
            var raw = Ffmpeg.Run(_dir, "-i", "say.wav", "-af", how, "-ar", "48000", "-ac", "1", "-f", "s16le", "-").output;
            var pcm = new short[(raw.Length / 2 + Opus.Frame - 1) / Opus.Frame * Opus.Frame + Opus.Frame * 5];
            Buffer.BlockCopy(raw, 0, pcm, 0, raw.Length / 2 * 2);
            return pcm;
        }

        public static short[] Hum(int seconds, Random dice)
        {
            var pcm = new short[Math.Clamp(seconds, 1, 20) * 48000 / Opus.Frame * Opus.Frame + Opus.Frame * 5];
            int[] steps = { 0, 2, 4, 7, 9, 12 };
            int at = 2, end = pcm.Length - Opus.Frame * 5;
            double phase = 0;
            for (int from = 0; from < end;)
            {
                int length = Math.Min(end - from, 48000 * new[] { 25, 25, 38, 50 }[dice.Next(4)] / 100);
                at = Math.Clamp(at + dice.Next(-2, 3), 0, steps.Length - 1);
                double tone = 220 * Math.Pow(2, steps[at] / 12.0);
                for (int i = 0; i < length; i++)
                {
                    phase += 2 * Math.PI * tone * (1 + .004 * Math.Sin(i / 48000.0 * 2 * Math.PI * 5.5)) / 48000;
                    double fade = Math.Min(1, Math.Min(i / 1900.0, (length - i) / 2900.0));
                    pcm[from + i] = (short)(7000 * fade * (Math.Sin(phase) + .35 * Math.Sin(2 * phase) + .12 * Math.Sin(3 * phase)) / 1.47);
                }

                from += length;
            }

            return pcm;
        }

        public static float[] Loud(short[] pcm)
        {
            var l = new float[pcm.Length / Opus.Frame];
            for (int i = 0; i < l.Length; i++)
            {
                double sum = 0;
                for (int k = 0; k < Opus.Frame; k++)
                    sum += Math.Pow(pcm[i * Opus.Frame + k] / 32768.0, 2);
                l[i] = (float)Math.Min(1, Math.Sqrt(sum / Opus.Frame) * 5);
            }

            return l;
        }

        private void Run()
        {
            foreach (var (turn, text) in _say.GetConsumingEnumerable())
                try
                {
                    Shut = false;
                    var pcm = Make(text);
                    var opus = new Opus(Opus.ForVoice);
                    var all = new List<byte[]>();
                    for (int at = 0; at < pcm.Length; at += Opus.Frame)
                        all.Add(opus.Encode(pcm, at));
                    var bot = Bot();
                    MyTurn(turn);
                    if (!bot.InRoom || Shut)
                        continue;
                    Starts(Loud(pcm), text);
                    var clock = Stopwatch.StartNew();
                    int zero = bot.ServerTime;
                    for (int i = 0; i < all.Count && bot.InRoom && !Shut; i += 2)
                    {
                        int wait = i * 20 - (int)clock.ElapsedMilliseconds;
                        if (wait > 0)
                            Thread.Sleep(wait);
                        bot.SendVoice(all.Skip(i).Take(2).ToList(), i, unchecked(zero + i * 20));
                    }

                    Thread.Sleep(350);
                }
                catch (Exception e)
                {
                    Tell("couldn't speak: " + e.Message);
                }
                finally
                {
                    Done(turn);
                }
        }
    }

    sealed class Ears
    {
        private const int Pause = 600, Longest = 14000, Shortest = 300;
        private readonly string _dir;
        private readonly Asked _speech;
        private readonly object _gate = new();
        private List<byte[]> _now = new();
        private long _last, _first;
        private readonly BlockingCollection<List<byte[]>> _done = new();
        public Action<string, double> Heard = (_, _) => { };
        public Action Started = () => { };
        public Action<string> Tell = _ => { };
        public string Model => Directory.Exists(Models) ? Directory.EnumerateFiles(Models, "ggml-*.bin").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault() : null;
        public string Models;
        public volatile bool Gpu = true;

        public Ears(string dir, Asked speech)
        {
            (_dir, _speech) = (dir, speech);
            new Thread(Watch) { IsBackground = true }.Start();
            new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        public void Warm() => new Thread(() =>
        {
            try
            {
                lock (_one)
                    Understand(Enumerable.Repeat(new byte[] { 0xf8, 0xff, 0xfe }, 50).ToList());
            }
            catch (Exception e)
            {
                Tell("couldn't listen: " + e.Message);
            }
        }) { IsBackground = true }.Start();

        private readonly object _one = new();

        private static bool Nothing(string s) => Regex.IsMatch(s, @"^\W*(you|thanks for watching|bye|so|the)?\W*$", RegexOptions.IgnoreCase);

        public void Take(byte[] b)
        {
            bool starts;
            lock (_gate)
            {
                starts = _now.Count == 0;
                _last = Environment.TickCount64;
                if (starts)
                    _first = _last;
                for (int o = 8; o + 4 < b.Length;)
                {
                    int n = BitConverter.ToUInt16(b, o + 2);
                    if (n == 0 || o + 4 + n > b.Length)
                        break;
                    _now.Add(b[(o + 4)..(o + 4 + n)]);
                    o += 4 + n;
                }
            }

            if (starts)
                Started();
        }

        private void Watch()
        {
            while (true)
            {
                Thread.Sleep(50);
                lock (_gate)
                {
                    long now = Environment.TickCount64;
                    if (_now.Count == 0 || now - _last < Pause && now - _first < Longest)
                        continue;
                    if (_done.Count < 4)
                        _done.Add(_now);
                    _now = new List<byte[]>();
                }
            }
        }

        private void Work()
        {
            foreach (var frames in _done.GetConsumingEnumerable())
                try
                {
                    if (frames.Sum(f => Samples(f)) < Shortest * 48)
                        continue;
                    string text;
                    double sure;
                    lock (_one)
                        (text, sure) = Understand(frames);
                    if (!Nothing(text))
                        Heard(text, sure);
                }
                catch (Exception e)
                {
                    Tell("couldn't listen: " + e.Message);
                }
        }

        public (string text, double sure) Understand(List<byte[]> frames)
        {
            File.WriteAllBytes(Path.Combine(_dir, "heard.ogg"), Ogg(frames));
            var model = Model;
            const string Clean = "highpass=f=80,aresample=16000";
            if (model != null)
            {
                var rel = Path.GetRelativePath(_dir, model).Replace('\\', '/');
                var got = Ffmpeg.Run(_dir, "-i", "heard.ogg", "-af", $"{Clean},apad=pad_dur=1,whisper=model={rel}:language=en:queue=20:use_gpu={(Gpu ? "true" : "false")}:destination=-:format=text", "-f", "null", "-");
                var said = Regex.Replace(Encoding.UTF8.GetString(got.output), @"\[[^\]]*\]|\([^)]*\)|\s+", " ").Trim();
                return (Regex.IsMatch(said, @"\w") ? said : "", 1);
            }

            Ffmpeg.Run(_dir, "-i", "heard.ogg", "-af", Clean + ",apad=pad_dur=0.6,loudnorm=I=-18", "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le", "heard.wav");
            var r = _speech.Ask("hear", Path.Combine(_dir, "heard.wav"));
            return (r[1], double.Parse(r[0], CultureInfo.InvariantCulture));
        }

        public static int Samples(byte[] f)
        {
            int kind = f[0] >> 3, count = (f[0] & 3) switch { 0 => 1, 3 => f.Length > 1 ? f[1] & 63 : 1, _ => 2 };
            int one = kind < 12 ? new[] { 480, 960, 1920, 2880 }[kind & 3] : kind < 16 ? (kind & 1) == 0 ? 480 : 960 : 120 << (kind & 3);
            return one * count;
        }

        private static readonly uint[] Table = Enumerable.Range(0, 256).Select(i =>
        {
            uint r = (uint)i << 24;
            for (int k = 0; k < 8; k++)
                r = (r & 0x80000000) != 0 ? r << 1 ^ 0x04c11db7 : r << 1;
            return r;
        }).ToArray();

        public static byte[] Ogg(List<byte[]> frames)
        {
            using var ms = new MemoryStream();
            int page = 0;
            void Page(byte kind, long at, byte[] data)
            {
                var b = new List<byte>(Encoding.ASCII.GetBytes("OggS")) { 0, kind };
                b.AddRange(BitConverter.GetBytes(at));
                b.AddRange(BitConverter.GetBytes(1));
                b.AddRange(BitConverter.GetBytes(page++));
                b.AddRange(new byte[4]);
                int parts = data.Length / 255 + 1;
                b.Add((byte)parts);
                for (int i = 0; i < parts; i++)
                    b.Add((byte)Math.Min(255, data.Length - i * 255));
                b.AddRange(data);
                var all = b.ToArray();
                uint crc = 0;
                foreach (var x in all)
                    crc = crc << 8 ^ Table[(crc >> 24 ^ x) & 255];
                BitConverter.GetBytes(crc).CopyTo(all, 22);
                ms.Write(all);
            }

            var head = new List<byte>(Encoding.ASCII.GetBytes("OpusHead")) { 1, 1 };
            head.AddRange(new byte[] { 0, 0, 0x80, 0xbb, 0, 0, 0, 0, 0 });
            Page(2, 0, head.ToArray());
            var tags = new List<byte>(Encoding.ASCII.GetBytes("OpusTags"));
            tags.AddRange(new byte[] { 4, 0, 0, 0, (byte)'m', (byte)'o', (byte)'n', (byte)'o', 0, 0, 0, 0 });
            Page(0, 0, tags.ToArray());
            long at = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                at += Samples(frames[i]);
                Page((byte)(i == frames.Count - 1 ? 4 : 0), at, frames[i]);
            }

            return ms.ToArray();
        }
    }
}
