// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace MonoVRC
{
    static class Dye
    {
        sealed class Cloth
        {
            internal Texture2D To;
            internal Func<byte[]> Make;
        }

        sealed class Wet
        {
            internal Cloth On;
            internal byte[] Dots;
        }

        static readonly List<Cloth> cloths = new List<Cloth>();
        static readonly List<Action> also = new List<Action>();
        static readonly ConcurrentQueue<Wet> done = new ConcurrentQueue<Wet>();
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        static volatile bool working;
        static string[] again;

        internal static void Load()
        {
            Palette.Choose(Settings.MainColor.Value, Settings.SecondColor.Value);
            Art.Mix();
            Theme.Mix();
        }

        internal static void Keep(Texture2D t, Func<byte[]> make)
        {
            cloths.Add(new Cloth { To = t, Make = make });
        }

        internal static void With(Action a)
        {
            a();
            also.Add(a);
        }

        internal static void Apply(string main, string second)
        {
            Settings.Set(Settings.MainColor, main);
            Settings.Set(Settings.SecondColor, second);
            if (working || !done.IsEmpty)
            {
                again = new[] { main, second };
                return;
            }

            var names = Palette.Choose(main, second);
            var was = new List<KeyValuePair<Color, Color>>();
            foreach (var n in names)
                if (n.Key != n.Value)
                    was.Add(new KeyValuePair<Color, Color>(Art.Hex(n.Key), Art.Hex(n.Value)));
            if (was.Count == 0)
                return;
            Art.Mix();
            Art.Renamed(names);
            Theme.Mix();
            Theme.Again(c => Now(was, c));
            foreach (var r in Roots())
                Loader.Try("Colours of " + r.name, () => Walk(r, was));
            also.RemoveAll(a =>
            {
                try
                {
                    a();
                    return false;
                }
                catch (Exception)
                {
                    return true;
                }
            });

            cloths.RemoveAll(c => c.To == null);
            var all = cloths.ToArray();
            working = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    foreach (var c in all)
                        done.Enqueue(new Wet { On = c, Dots = c.Make() });
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("Pictures weren't recoloured: " + e.Message);
                }
                finally
                {
                    working = false;
                }
            });
        }

        static IEnumerable<Transform> Roots()
        {
            var ui = GameObject.Find("UserInterface");
            if (ui != null)
                yield return ui.transform;
            if (Hud.Root != null)
                yield return Hud.Root;
            foreach (var p in Plates.Roots())
                yield return p;
        }

        static bool Same(Color a, Color b)
        {
            const float near = .0015f;
            return Mathf.Abs(a.r - b.r) < near && Mathf.Abs(a.g - b.g) < near && Mathf.Abs(a.b - b.b) < near;
        }

        static Color Now(List<KeyValuePair<Color, Color>> was, Color c)
        {
            foreach (var w in was)
                if (Same(w.Key, c))
                    return new Color(w.Value.r, w.Value.g, w.Value.b, c.a);
            return c;
        }

        static void Walk(Transform root, List<KeyValuePair<Color, Color>> was)
        {
            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
            {
                if (g == null || Theme.Knows(g))
                    continue;
                Color c = g.color, to = Now(was, c);
                if (!Same(c, to))
                    g.color = to;
            }

            foreach (var s in root.GetComponentsInChildren<Selectable>(true))
            {
                if (s == null)
                    continue;
                var c = s.colors;
                Color a = Now(was, c.normalColor), b = Now(was, c.highlightedColor), d = Now(was, c.pressedColor);
                Color e = Now(was, c.selectedColor), f = Now(was, c.disabledColor);
                if (Same(a, c.normalColor) && Same(b, c.highlightedColor) && Same(d, c.pressedColor)
                    && Same(e, c.selectedColor) && Same(f, c.disabledColor))
                    continue;
                c.normalColor = a;
                c.highlightedColor = b;
                c.pressedColor = d;
                c.selectedColor = e;
                c.disabledColor = f;
                s.colors = c;
            }
        }

        internal static void Tick()
        {
            if (done.IsEmpty)
            {
                if (again != null && !working)
                {
                    var a = again;
                    again = null;
                    Apply(a[0], a[1]);
                }

                return;
            }

            clock.Reset();
            clock.Start();
            Wet w;
            while (clock.ElapsedMilliseconds < 6 && done.TryDequeue(out w))
                if (w.On.To != null)
                    Art.Put(w.On.To, w.Dots);
        }
    }
}
