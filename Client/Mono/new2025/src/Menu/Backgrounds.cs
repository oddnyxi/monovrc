// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using MelonLoader;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

namespace MonoVRC
{
    sealed class Backing
    {
        internal readonly string Key, Name, Icon;
        internal readonly float W, H, Line, Round;
        internal MelonPreferences_Entry<string> File;
        internal MelonPreferences_Entry<float> Solid, Dim, Blur, Zoom, X, Y;

        internal readonly List<Image> Shows = new List<Image>();
        internal Sprite Made;
        internal int Wanted = 1, Done;

        internal Backing(string key, string name, string icon, float w, float h, float line, float round)
        {
            Key = key;
            Name = name;
            Icon = icon;
            W = w;
            H = h;
            Line = line;
            Round = round;
        }

        internal IEnumerable<MelonPreferences_Entry<float>> Numbers
        {
            get { return new[] { Solid, Dim, Blur, Zoom, X, Y }; }
        }
    }

    static class Backgrounds
    {
        internal static readonly Backing[] All =
        {
            new Backing("QuickMenu", "Quick menu", "bgmenu", Spec.Size, Spec.Size, 4, Spec.Round),
            new Backing("PlayerList", "Player list", "bglist", Spec.ListW, Spec.ListH, 3.5f, 12),
            new Backing("Stats", "Stats", "bgstats", Spec.StatW, Spec.StatH, 3.5f, 12),
            new Backing("BigMenu", "Main menu", "bgbig", BigPage.Whole, BigPage.High, 4, 14)
        };

        internal static readonly Backing Quick = All[0], List = All[1], Stats = All[2], Big = All[3];

        const int Largest = 2048;
        static readonly float[] usual = { 1, .35f, 0, 1, .5f, .5f };

        sealed class Shot
        {
            internal byte[] Px;
            internal int W, H;
            internal float Used;
        }

        static readonly Dictionary<string, Shot> shots = new Dictionary<string, Shot>();
        static readonly Dictionary<string, Sprite> small = new Dictionary<string, Sprite>();
        static readonly HashSet<string> broken = new HashSet<string>();
        static readonly List<KeyValuePair<string, Image>> waiting = new List<KeyValuePair<string, Image>>();
        static readonly List<string> files = new List<string>();

        static volatile byte[] ready;
        static volatile bool busy;
        static Action<byte[]> then;

        internal static string Folder
        {
            get { return Path.Combine(MelonUtils.UserDataDirectory, "MonoVRC", "Backgrounds"); }
        }

        internal static void Load(MelonPreferences_Category c)
        {
            foreach (var p in All)
            {
                var k = "Background" + p.Key;
                p.File = c.CreateEntry(k + "Picture", "");
                p.Solid = c.CreateEntry(k + "Opacity", usual[0]);
                p.Dim = c.CreateEntry(k + "Dim", usual[1]);
                p.Blur = c.CreateEntry(k + "Blur", usual[2]);
                p.Zoom = c.CreateEntry(k + "Zoom", usual[3]);
                p.X = c.CreateEntry(k + "X", usual[4]);
                p.Y = c.CreateEntry(k + "Y", usual[5]);
            }
        }

        internal static IList<string> Files
        {
            get { return files; }
        }

        internal static void Look()
        {
            files.Clear();
            try
            {
                Directory.CreateDirectory(Folder);
                files.AddRange(Directory.GetFiles(Folder)
                    .Where(f => new[] { ".png", ".jpg", ".jpeg" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .Select(Path.GetFileName)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Backgrounds folder: " + e.Message);
            }
        }

        internal static void Again()
        {
            shots.Clear();
            broken.Clear();
            foreach (var s in small.Values)
                Drop(s);
            small.Clear();
            Look();
            foreach (var p in All)
                p.Wanted++;
        }

        internal static void Open()
        {
            Directory.CreateDirectory(Folder);
            System.Diagnostics.Process.Start("explorer.exe", "\"" + Path.GetFullPath(Folder) + "\"");
        }

        internal static void Choose(Backing p, string file)
        {
            Settings.Set(p.File, file);
            Changed(p);
        }

        internal static void Changed(Backing p)
        {
            p.Wanted++;
        }

        internal static void Reset(Backing p)
        {
            int i = 0;
            foreach (var n in p.Numbers)
                Settings.Set(n, usual[i++]);
            Changed(p);
        }

        internal static void Everywhere(Backing from)
        {
            foreach (var p in All)
            {
                if (p == from)
                    continue;
                Settings.Set(p.File, from.File.Value);
                foreach (var n in p.Numbers.Zip(from.Numbers, (a, b) => new { To = a, From = b }))
                    Settings.Set(n.To, n.From.Value);
                Changed(p);
            }
        }

        internal static void Put(Backing p, Transform panel)
        {
            Show(p, Art.Box(panel, "Background", p.Line, p.Line, p.W - 2 * p.Line, p.H - 2 * p.Line));
        }

        internal static void Show(Backing p, RectTransform r)
        {
            var i = Art.Still(r);
            p.Shows.RemoveAll(x => x == null);
            p.Shows.Add(i);
            Paint(p, i);
        }

        static void Paint(Backing p, Image i)
        {
            bool on = p.Made != null && p.File.Value != "";
            if (i.enabled != on)
                i.enabled = on;
            if (!on)
                return;
            i.sprite = p.Made;
            Tint(p, i);
        }

        static void Tint(Backing p, Image i)
        {
            float v = 1 - Mathf.Clamp01(p.Dim.Value);
            i.color = new Color(v, v, v, Mathf.Clamp01(p.Solid.Value));
        }

        internal static void Tinted(Backing p)
        {
            foreach (var i in p.Shows)
                if (i != null)
                    Tint(p, i);
        }

        internal static void Small(string file, Image to)
        {
            Sprite s;
            if (small.TryGetValue(file, out s) && s != null)
            {
                to.sprite = s;
                to.enabled = true;
            }
            else
                waiting.Add(new KeyValuePair<string, Image>(file, to));
        }

        internal static void Tick()
        {
            if (busy)
            {
                if (ready == null)
                    return;
                var px = ready;
                var use = then;
                ready = null;
                then = null;
                busy = false;
                if (px.Length > 0)
                    use(px);
                return;
            }

            foreach (var p in All)
                if (p.Done != p.Wanted && p.Shows.Any(x => x != null))
                {
                    Make(p);
                    return;
                }

            if (waiting.Count > 0)
            {
                var w = waiting[0];
                waiting.RemoveAt(0);
                if (w.Value == null)
                    return;
                if (small.ContainsKey(w.Key))
                    Small(w.Key, w.Value);
                else
                    Make(w.Key, w.Value);
                return;
            }

            foreach (var s in shots)
                if (Time.unscaledTime > s.Value.Used + 45)
                {
                    shots.Remove(s.Key);
                    return;
                }
        }

        static void Make(Backing p)
        {
            int now = p.Wanted;
            p.Done = now;
            var s = p.File.Value == "" ? null : Read(p.File.Value);
            if (s == null)
            {
                Take(p, null);
                return;
            }

            int w = Mathf.RoundToInt(p.W - 2 * p.Line), h = Mathf.RoundToInt(p.H - 2 * p.Line);
            float zoom = p.Zoom.Value, x = p.X.Value, y = p.Y.Value, blur = p.Blur.Value, round = p.Round - p.Line;
            Work(() => Photo.Fit(s.Px, s.W, s.H, w, h, zoom, x, y, blur, round), b => Take(p, Sprite(b, w, h)));
        }

        static void Take(Backing p, Sprite s)
        {
            var old = p.Made;
            p.Made = s;
            foreach (var i in p.Shows)
                if (i != null)
                    Paint(p, i);
            Drop(old);
        }

        static void Make(string file, Image to)
        {
            const int w = 270, h = 156;
            bool had = shots.ContainsKey(file);
            var s = Read(file);
            if (s == null)
                return;
            if (!had)
                shots.Remove(file);
            Work(() => Photo.Fit(s.Px, s.W, s.H, w, h, 1, .5f, .5f, 0, 12), b =>
            {
                small[file] = Sprite(b, w, h);
                if (to != null)
                    Small(file, to);
            });
        }

        static void Work(Func<byte[]> make, Action<byte[]> use)
        {
            busy = true;
            then = use;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    ready = make();
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("Background: " + e.Message);
                    ready = new byte[0];
                }
            });
        }

        static void Drop(Sprite s)
        {
            if (s == null)
                return;
            var t = s.texture;
            UnityEngine.Object.Destroy(s);
            if (t != null)
                UnityEngine.Object.Destroy(t);
        }

        static IntPtr Inside(Il2CppObjectBase a)
        {
            return a.Pointer + 4 * IntPtr.Size;
        }

        static Sprite Sprite(byte[] b, int w, int h)
        {
            var px = new Il2CppStructArray<Color32>(w * h);
            Marshal.Copy(b, 0, Inside(px), b.Length);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            t.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            var s = UnityEngine.Sprite.Create(
                t, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, Vector4.zero, false);
            s.name = Art.Mark + "background";
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return s;
        }

        static Shot Read(string file)
        {
            Shot s;
            if (shots.TryGetValue(file, out s))
            {
                s.Used = Time.unscaledTime;
                return s;
            }

            if (broken.Contains(file))
                return null;
            Texture2D whole = null, copy = null;
            RenderTexture over = null;
            var before = RenderTexture.active;
            try
            {
                whole = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!ImageConversion.LoadImage(whole, File.ReadAllBytes(Path.Combine(Folder, file))))
                    throw new InvalidOperationException("the game can't read this picture");
                float k = Mathf.Min(1, (float)Largest / Mathf.Max(whole.width, whole.height));
                int w = Mathf.Max(1, Mathf.RoundToInt(whole.width * k)),
                    h = Mathf.Max(1, Mathf.RoundToInt(whole.height * k));
                over = RenderTexture.GetTemporary(
                    w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(whole, over);
                RenderTexture.active = over;
                copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                Il2CppStructArray<Color32> px = copy.GetPixels32();
                s = new Shot { Px = new byte[w * h * 4], W = w, H = h, Used = Time.unscaledTime };
                Marshal.Copy(Inside(px), s.Px, 0, s.Px.Length);
                return shots[file] = s;
            }
            catch (Exception e)
            {
                broken.Add(file);
                MelonLogger.Warning("Background " + file + ": " + e.Message);
                Toast.Say("Background " + file + " can't be used. The log says why.");
                return null;
            }
            finally
            {
                RenderTexture.active = before;
                if (over != null)
                    RenderTexture.ReleaseTemporary(over);
                foreach (var t in new[] { whole, copy })
                    if (t != null)
                        UnityEngine.Object.Destroy(t);
            }
        }
    }
}
