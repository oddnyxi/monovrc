// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Threading;
using MelonLoader;
using NebulaLocal.Core;

namespace MonoVRC
{
    static class Clips
    {
        sealed class Read
        {
            public string File;
            public Clip Clip;
            public string Wrong, NoSong;
            public Track Song;
        }

        static volatile Read done;
        static string reading, had, wanted;
        static Clip clip;
        static Track song;

        internal static readonly ClipWay Way = new ClipWay();

        internal static Track Song
        {
            get { return song; }
        }

        internal static string Picked = "";
        internal static int Version;

        internal static string Folder
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "MonoVRC", "Animations"); }
        }

        internal static string[] Files()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                return Directory.GetFiles(Folder, "*.anim", SearchOption.AllDirectories)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        internal static string Says
        {
            get
            {
                var c = Bots.Moving;
                return reading != null ? "Reading " + Path.GetFileNameWithoutExtension(reading)
                    : c == null ? "Ready to play"
                    : c.Still ? "The bots hold " + c.Name
                    : "The bots are playing " + c.Name + (Sings ? " with its song" : ", " + c.Seconds.ToString("0.0") + " s");
            }
        }

        internal static int State
        {
            get { return Version * 4 + (reading != null ? 1 : 0) + (Bots.Moving != null ? 2 : 0); }
        }

        internal static void Play(string file)
        {
            if (reading != null)
                return;
            Picked = file;
            Version++;
            var tune = Track.FileFor(file);
            wanted = file + When(file) + tune + When(tune);
            if (clip != null && had == wanted)
            {
                Begin();
                return;
            }

            reading = file;
            new Thread(() =>
            {
                var r = new Read { File = file };
                try
                {
                    r.Clip = Clip.Load(file);
                }
                catch (Exception e)
                {
                    r.Wrong = e.Message;
                }

                if (r.Clip != null && tune != null)
                    try
                    {
                        r.Song = Track.Load(tune);
                    }
                    catch (Exception e)
                    {
                        r.NoSong = e.Message;
                    }

                done = r;
            }) { IsBackground = true, Name = "MONO animation" }.Start();
        }

        internal static void Tick()
        {
            var r = done;
            if (r == null)
                return;
            done = null;
            reading = null;
            if (r.Clip == null)
            {
                var name = Path.GetFileNameWithoutExtension(r.File);
                MelonLogger.Warning("Can't play " + name + ".anim: " + r.Wrong);
                Toast.Say("Can't play " + name + ": " + r.Wrong);
                return;
            }

            had = wanted;
            clip = r.Clip;
            song = r.Song;
            if (r.NoSong != null)
            {
                MelonLogger.Warning("The song of " + clip.Name + " can't be played: " + r.NoSong);
                Toast.Say("Its song can't be played: " + r.NoSong);
            }

            Begin();
        }

        static string When(string file)
        {
            try
            {
                return file == null ? "" : "|" + File.GetLastWriteTimeUtc(file).Ticks + "|";
            }
            catch (Exception)
            {
                return "";
            }
        }

        static bool Sings
        {
            get { return song != null && Settings.DanceSong.Value; }
        }

        static void Begin()
        {
            Suit();
            Bots.PlayClip(clip, Way, Sings ? song : null);
            Version++;
        }

        static void Suit()
        {
            Way.Fit = Settings.DanceBeat.Value;
            Way.Wait = Settings.DanceWait.Value;
        }

        internal static void Sing(bool on)
        {
            Settings.Set(Settings.DanceSong, on);
            if (clip != null && song != null && Bots.Moving == clip)
                Begin();
        }

        internal static void Later(float by)
        {
            if (song != null)
                song.Later = by;
        }

        internal static void KeepLater()
        {
            try
            {
                if (song != null)
                    song.Save();
            }
            catch (Exception e)
            {
                Toast.Say("That couldn't be saved: " + e.Message);
            }
        }

        internal static void Forget()
        {
            had = null;
        }

        internal static void Stop()
        {
            Bots.PlayClip(null, Way);
            Version++;
        }

        internal static void Tune()
        {
            Suit();
            Bots.TuneClip(Way);
        }
    }
}
