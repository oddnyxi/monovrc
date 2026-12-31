// SPDX-License-Identifier: GPL-3.0-only
using System.IO;
using System.Linq;
using UnityEngine;

namespace MonoVRC
{
    static partial class Pages
    {
        const int ClipsAtOnce = 40;
        static int clipPage;

        static void BotClips()
        {
            Menu.Title("Animations");
            Menu.Line(() => Clips.Says);
            Menu.Watch(() => Clips.State);
            Menu.Tile("Stop", "stop", Clips.Stop);
            Menu.Toggle("Over and over", "loop", () => Clips.Way.Loop, v =>
            {
                Clips.Way.Loop = v;
                Clips.Tune();
            });
            Menu.Tile("Open folder", "folder", () => OpenFolder(Clips.Folder));
            Menu.Tile("Reload", "refresh", () =>
            {
                Clips.Forget();
                Menu.Refresh();
            });
            Menu.Toggle("With its song", "note", () => Settings.DanceSong.Value, Clips.Sing);
            Menu.Toggle("On the beat", "vinyl", () => Settings.DanceBeat.Value, v =>
            {
                Settings.Set(Settings.DanceBeat, v);
                Clips.Tune();
            });
            Menu.Slide("Song volume", 0, 1, () => (float)Bots.Mix.Volume, Percent, v =>
            {
                Bots.Mix.Volume = v;
                Soon("mix", Bots.SendMix);
            });
            Menu.Slide("Dances wait for the sound", 0, 1, () => Settings.DanceWait.Value, Hundredths, v =>
            {
                Settings.Set(Settings.DanceWait, Mathf.Round(v * 50) / 50);
                Soon("clip", Clips.Tune);
            });
            var song = Clips.Song;
            if (song != null)
                Menu.Slide("Only " + Text.OneLine(song.Name, 20) + ", later or earlier", -.5f, .5f,
                    () => (float)song.Later, Hundredths, v =>
                {
                    Clips.Later(Mathf.Round(v * 50) / 50);
                    Soon("later", Clips.KeepLater);
                });
            Menu.Slide("Speed", .1f, 4, () => (float)Clips.Way.Speed, v => v.ToString("0.0") + "x", v =>
            {
                Clips.Way.Speed = Tenth(v);
                Soon("clip", Clips.Tune);
            });
            Menu.Slide("How much of it", 0, 1, () => (float)Clips.Way.Strength, Percent, v =>
            {
                Clips.Way.Strength = v;
                Soon("clip", Clips.Tune);
            });
            Menu.Slide("From one bot to the next", 0, 3, () => (float)Clips.Way.Gap, Seconds, v =>
            {
                Clips.Way.Gap = Tenth(v);
                Soon("clip", Clips.Tune);
            });
            Menu.Info("Put humanoid .anim files from Unity in the folder, then press Reload.");
            Menu.Info("A .wav or .mp3 of the same name next to one is its song.");

            var l = Clips.Files();
            int pages = Mathf.Max(1, (l.Length + ClipsAtOnce - 1) / ClipsAtOnce);
            clipPage = Mathf.Clamp(clipPage, 0, pages - 1);
            Menu.Head(l.Length == 0 ? "No animations yet"
                : pages == 1 ? "Press one to play it" : "Page " + (clipPage + 1) + " of " + pages);
            foreach (var f in l.Skip(clipPage * ClipsAtOnce).Take(ClipsAtOnce))
            {
                var file = f;
                var from = Path.GetDirectoryName(f);
                var about = from.Length > Clips.Folder.Length ? Path.GetFileName(from) + ", " : "";
                Menu.Row(Text.OneLine(Path.GetFileNameWithoutExtension(f), 26),
                    Text.OneLine(about, 24) + (NebulaLocal.Core.Track.FileFor(f) != null ? "with a song" : "no song"),
                    f == Clips.Picked ? Spec.Accent : Spec.Bright, () => Clips.Play(file));
            }

            if (pages == 1)
                return;
            Menu.Tile("Previous\npage", "skipback", () => TurnClips(-1, pages));
            Menu.Tile("Next page", "skip", () => TurnClips(1, pages));
        }

        static string Hundredths(float v)
        {
            return v.ToString("0.00") + " s";
        }

        static void TurnClips(int by, int pages)
        {
            clipPage = (clipPage + by + pages) % pages;
            Menu.Refresh();
        }
    }
}
