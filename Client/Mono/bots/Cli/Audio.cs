// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace NebulaLocal.Cli
{
    public static class Audio
    {
        public static async Task<List<byte[]>> LoadAsync(string file, double volume)
        {
            var tool = Find();
            if (tool == null)
            {
                try
                {
                    var p = Packets(File.ReadAllBytes(file));
                    if (p.Count > 0 && volume == 1 && p.TrueForAll(Fits))
                        return p;
                }
                catch (InvalidDataException)
                {
                }

                throw new Exception(
                    "this needs ffmpeg to read music files. " + (
                        OperatingSystem.IsWindows()
                            ? "Run: winget install Gyan.FFmpeg   then open a new window"
                            : "Install it with your package manager, for example: apt install ffmpeg"));
            }

            var si = new ProcessStartInfo(tool)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var a in new[]
            {
                "-nostdin",
                "-v",
                "error",
                "-i",
                Path.GetFullPath(file),
                "-map",
                "0:a:0",
                "-t",
                "3600",
                "-ac",
                "2",
                "-ar",
                "48000",
                "-af",
                "volume=" + volume.ToString("0.##"),
                "-c:a",
                "libopus",
                "-b:a",
                "128k",
                "-frame_duration",
                "20",
                "-f",
                "ogg",
                "pipe:1"
            }

            )
                si.ArgumentList.Add(a);
            using var run = Process.Start(si);
            using var ms = new MemoryStream();
            var err = run.StandardError.ReadToEndAsync();
            await run.StandardOutput.BaseStream.CopyToAsync(ms);
            await run.WaitForExitAsync();
            var why = (await err).Trim();
            if (run.ExitCode != 0)
                throw new Exception(
                    "ffmpeg couldn't read that file" + (why == "" ? "" : ": " + why.Split('\n')[^1].Trim()));
            return Packets(ms.ToArray());
        }

        private static string Find()
        {
            var name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
            var dirs = new List<string> { AppContext.BaseDirectory, Directory.GetCurrentDirectory() };
            dirs.AddRange(
                (Environment.GetEnvironmentVariable("PATH") ?? "").Split(
                    Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
            foreach (var d in dirs)
                try
                {
                    var f = Path.Combine(d.Trim('"'), name);
                    if (File.Exists(f))
                        return f;
                }
                catch (ArgumentException)
                {
                }

            return null;
        }

        private static bool Fits(byte[] p)
        {
            if (p.Length is 0 or > 640 || (p[0] & 3) != 0)
                return false;
            int c = p[0] >> 3;
            return c < 12 ? c % 4 == 1 : c < 16 ? c % 2 == 1 : c % 4 == 3;
        }

        public static List<byte[]> Packets(byte[] b)
        {
            var all = new List<byte[]>();
            using var part = new MemoryStream();
            int o = 0;
            while (o + 27 <= b.Length)
            {
                if (Encoding.ASCII.GetString(b, o, 4) != "OggS")
                    throw new InvalidDataException("not an Ogg file");
                int n = b[o + 26], at = o + 27 + n;
                if (at > b.Length)
                    break;
                for (int i = 0; i < n; i++)
                {
                    int len = b[o + 27 + i];
                    if (at + len > b.Length)
                        return Done(all);
                    part.Write(b, at, len);
                    at += len;
                    if (len < 255)
                    {
                        all.Add(part.ToArray());
                        part.SetLength(0);
                    }
                }

                o = at;
            }

            return Done(all);
        }

        private static List<byte[]> Done(List<byte[]> all)
        {
            if (all.Count < 2 || all[0].Length < 8 || Encoding.ASCII.GetString(all[0], 0, 8) != "OpusHead")
                throw new InvalidDataException("not an Opus file");
            all.RemoveRange(0, 2);
            all.RemoveAll(p => p.Length is 0 or > 640);
            return all;
        }
    }
}
