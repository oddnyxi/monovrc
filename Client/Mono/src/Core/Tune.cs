// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MelonLoader;
using UnityEngine;

namespace MonoVRC
{
    static class Tune
    {
        const string Name = "monovrc_loading";

        internal const string Any = "*";

        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static readonly System.Random dice = new System.Random();
        static volatile bool want;
        static volatile string next;
        static Thread player;

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string what, StringBuilder answer, int most, IntPtr window);

        internal static string Folder
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "MonoVRC", "Loading music"); }
        }

        internal static string Before
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "NebulaMusic", "MenuMusic.mp3"); }
        }

        internal static string[] Files()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var l = Directory.GetFiles(Folder)
                    .Where(f => new[] { ".mp3", ".wav", ".wma" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (File.Exists(Before))
                    l.Add(Before);
                return l.ToArray();
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        internal static bool Start()
        {
            var pick = Settings.LoadingSong.Value ?? "";
            var l = pick == "" ? new string[0] : Files();
            if (pick != Any)
                l = l.Where(f => string.Equals(Path.GetFileName(f), pick, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (l.Length == 0)
                return Ours();
            next = l[dice.Next(l.Length)];
            want = true;
            if (player == null)
            {
                player = new Thread(Run) { IsBackground = true, Name = "MONO loading music" };
                player.SetApartmentState(ApartmentState.STA);
                player.Start();
            }

            wake.Set();
            return true;
        }

        internal static void Stop()
        {
            on = false;
            want = false;
            wake.Set();
        }

        static AudioSource source;
        static UnhollowerBaseLib.Il2CppStructArray<float> heard;
        static readonly float[] now = new float[256];
        static bool on, failed;
        static float loud, calm;

        internal static float Level, Beat;

        static bool Ours()
        {
            if (failed)
                return false;
            try
            {
                if (source == null)
                    Prepare();
                source.Stop();
                source.timeSamples = 0;
                loud = 0;
                source.volume = 0;
                source.Play();
                return on = true;
            }
            catch (Exception e)
            {
                failed = true;
                MelonLogger.Warning("Loading music: the game's own plays instead. " + e.Message);
                return false;
            }
        }

        static void Prepare()
        {
            int channels, rate;
            float[] wave;
            using (var r = typeof(Tune).Assembly.GetManifestResourceStream("music"))
                wave = Wave.Read(r, out channels, out rate);
            var all = new UnhollowerBaseLib.Il2CppStructArray<float>(wave.Length);
            Marshal.Copy(wave, 0, all.Pointer + 4 * IntPtr.Size, wave.Length);
            var clip = AudioClip.Create("MONO loading music", wave.Length / channels, channels, rate, false);
            clip.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            clip.SetData(all, 0);
            var o = new GameObject("MONO loading music");
            UnityEngine.Object.DontDestroyOnLoad(o);
            source = o.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0;
            source.bypassEffects = source.bypassReverbZones = source.bypassListenerEffects = true;
            source.ignoreListenerVolume = source.ignoreListenerPause = true;
            heard = new UnhollowerBaseLib.Il2CppStructArray<float>(now.Length);
        }

        internal static void Tick()
        {
            if (source == null || !on && loud <= 0)
                return;
            float d = Mathf.Min(.1f, Time.unscaledDeltaTime);
            loud = Mathf.Clamp01(loud + (on ? d : -d / 1.5f));
            source.volume = loud * Settings.LoadingLoud.Value;
            if (!on && loud <= 0)
            {
                source.Stop();
                Level = Beat = 0;
                return;
            }

            source.GetOutputData(heard, 0);
            Marshal.Copy(heard.Pointer + 4 * IntPtr.Size, now, 0, now.Length);
            float peak = 0;
            foreach (var v in now)
                peak = Mathf.Max(peak, Mathf.Abs(v));
            peak = Mathf.Clamp01(peak * 1.6f);
            Level += (peak - Level) * Mathf.Min(1, d * 14);
            calm += (peak - calm) * Mathf.Min(1, d * 2);
            Beat = Mathf.Max(Mathf.Clamp01((peak - calm) * 1.5f), Beat - d * 3);
        }

        static bool Tell(string what)
        {
            return mciSendString(what, null, 0, IntPtr.Zero) == 0;
        }

        static void Run()
        {
            while (true)
            {
                wake.WaitOne();
                try
                {
                    if (want)
                        Play(next);
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("Loading music: " + e.Message);
                }
            }
        }

        static void Play(string file)
        {
            if (!Tell("open \"" + file + "\" type mpegvideo alias " + Name))
            {
                MelonLogger.Warning("Loading music: Windows can't play " + Path.GetFileName(file));
                return;
            }

            try
            {
                float now = 0;
                int set = -1;
                Tell("setaudio " + Name + " volume to 0");
                Tell("play " + Name);
                for (int n = 0; want || now > 0; n++)
                {
                    now = Math.Max(0, Math.Min(1, now + (want ? .05f : -.035f)));
                    int v = (int)(1000 * now * Settings.LoadingLoud.Value);
                    if (v != set)
                        Tell("setaudio " + Name + " volume to " + (set = v));
                    if (n % 10 == 0)
                    {
                        var s = new StringBuilder(64);
                        mciSendString("status " + Name + " mode", s, 64, IntPtr.Zero);
                        if (s.ToString() == "stopped")
                            Tell("play " + Name + " from 0");
                    }

                    Thread.Sleep(50);
                }
            }
            finally
            {
                Tell("close " + Name);
            }

            if (want)
                wake.Set();
        }
    }

    public static class Wave
    {
        public static float[] Read(Stream s, out int channels, out int rate)
        {
            if (s == null)
                throw new FileNotFoundException("the music isn't in the DLL");
            var r = new BinaryReader(s);
            channels = rate = 0;
            r.ReadBytes(12);
            while (true)
            {
                var id = r.ReadBytes(4);
                if (id.Length < 4)
                    throw new InvalidDataException("no sound in it");
                var name = Encoding.ASCII.GetString(id);
                uint size = r.ReadUInt32();
                if (name == "fmt ")
                {
                    int kind = r.ReadUInt16();
                    channels = r.ReadUInt16();
                    rate = r.ReadInt32();
                    r.ReadBytes(6);
                    int bits = r.ReadUInt16();
                    if (kind != 1 || bits != 16)
                        throw new InvalidDataException("not 16 bits");
                    r.ReadBytes((int)size - 16);
                }
                else if (name == "data")
                {
                    var b = r.ReadBytes((int)Math.Min(size, int.MaxValue));
                    var f = new float[b.Length / 2 / channels * channels];
                    for (int i = 0; i < f.Length; i++)
                        f[i] = (short)(b[i * 2] | b[i * 2 + 1] << 8) / 32768f;
                    return f;
                }
                else
                    r.ReadBytes((int)(size + (size & 1)));
            }
        }
    }
}
