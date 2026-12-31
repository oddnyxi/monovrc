// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace Mono2018
{
    static class Loading
    {
        static VRCUiPageLoading page;
        static Transform sign, orbit;
        static Text title, world;
        static Image[] dots;
        static Transform[] boards;
        static Vector3[] sizes;
        static ParticleSystem[] dust;
        static ParticleSystem.MinMaxGradient[] dustWas;
        static readonly Dictionary<Renderer, Texture> skies = new Dictionary<Renderer, Texture>();
        static Texture oldSky;
        static Cubemap sky;
        static float[][] height;
        const int side = 64;
        static int round = -1;
        static bool on;

        internal static bool Open { get { return page != null && page.gameObject.activeInHierarchy; } }
        internal static bool Signed { get { return sign != null && sign.gameObject.activeInHierarchy; } }
        internal static bool OwnSky { get { return skies.Count > 0 && sky != null && skies.Keys.All(x => x == null || x.sharedMaterial.GetTexture("_sky") == sky); } }

        internal static void Build()
        {
            page = Resources.FindObjectsOfTypeAll<VRCUiPageLoading>().First(x => x.gameObject.scene.IsValid());
            boards = page.GetComponentsInChildren<Transform>(true).Where(x => x.name == "LoadingInfoPanel").ToArray();
            sizes = boards.Select(x => x.localScale).ToArray();
            dust = page.GetComponentsInChildren<ParticleSystem>(true);
            dustWas = dust.Select(x => x.main.startColor).ToArray();
            Paint.Add(page.transform.parent, true);

            sign = Kit.Empty(page.transform, "MONO", 0, 60, 10, 10);
            var p = sign.localPosition;
            p.z = 625;
            sign.localPosition = p;
            Kit.Icon(sign, "Icon_UserStatusDot", 0, 120, 470, new Color(.02f, .02f, .05f));
            Kit.Moon(sign, 0, 120, 1.15f);
            var ring = Kit.Dots(sign, 0, 120, 262, 60, 13, Color.white);
            dots = ring.GetComponentsInChildren<Image>();
            orbit = Kit.Dots(sign, 0, 120, 306, 8, 8, Color.white);
            title = Kit.Words(sign, "", 0, -212, 1000, 130, 104);
            world = Kit.Words(sign, "", 0, -296, 1000, 60, 42);
            Paint.Add(sign);
            foreach (var t in Resources.FindObjectsOfTypeAll<Text>())
                if (t.gameObject.scene.IsValid() && t.text.StartsWith("LOADING..."))
                    Paint.Add(t.transform, true);
            try
            {
                Sky();
            }
            catch (Exception e)
            {
                MelonLogger.Error("The old sky stays teal: " + e.Message);
                skies.Clear();
            }
        }

        static void Sky()
        {
            foreach (var r in Resources.FindObjectsOfTypeAll<Renderer>())
                if (r.gameObject.scene.IsValid() && r.sharedMaterial != null && r.sharedMaterial.shader.name.StartsWith("Shader Forge/skycube"))
                {
                    var c = r.sharedMaterial.GetTexture("_sky");
                    skies[r] = c;
                    if (c is Cubemap)
                        oldSky = c;
                    if (Trace.On)
                        MelonLogger.Msg("sky: " + r.transform.parent.name + "/" + r.name + ", " + r.sharedMaterial.shader.name + ", " + (c == null ? "no picture" : c.name + " " + c.GetType().Name)
                            + (r.sharedMaterial.HasProperty("_Tint") ? ", tint " + r.sharedMaterial.GetColor("_Tint") : ""));
                }

            height = new float[6][];
            for (int f = 0; f < 6; f++)
            {
                height[f] = new float[side * side];
                for (int i = 0; i < side * side; i++)
                {
                    float u = (i % side + .5f) / side * 2 - 1, v = (i / side + .5f) / side * 2 - 1;
                    float y = f == (int)CubemapFace.PositiveY ? 1 : f == (int)CubemapFace.NegativeY ? -1 : -v;
                    height[f][i] = y / Mathf.Sqrt(1 + u * u + v * v);
                }
            }

            sky = new Cubemap(side, TextureFormat.RGBAHalf, false) { filterMode = FilterMode.Bilinear };
        }

        static void Show()
        {
            bool dress = Settings.OwnLoading.Value;
            on = dress;
            sign.gameObject.SetActive(dress);
            for (int i = 0; i < boards.Length; i++)
                boards[i].localScale = dress ? Vector3.zero : sizes[i];
            bool own = dress && !Paint.Old;
            for (int i = 0; i < dust.Length; i++)
            {
                var m = dust[i].main;
                var a = Paint.Main;
                a.a = .22f;
                m.startColor = own ? new ParticleSystem.MinMaxGradient(a, new Color(1, 1, 1, .3f)) : dustWas[i];
            }

            if (skies.Count == 0)
                return;
            if (own)
            {
                Color deep = (Paint.Back * .5f).linear, high = Color.Lerp(Paint.Back, Paint.Main, .1f).linear, glow = (Paint.Main * .34f).linear;
                for (int f = 0; f < 6; f++)
                    sky.SetPixels(height[f].Select(y => Color.Lerp(deep, high, Mathf.SmoothStep(0, 1, (y + .7f) / 1.6f)) + glow * Mathf.Exp(-(y - .1f) * (y - .1f) * 9) * .55f).ToArray(), (CubemapFace)f);
                sky.Apply();
            }

            Hang();
        }

        static void Hang()
        {
            if (oldSky == null || sky == null)
                return;
            bool own = on && !Paint.Old;
            foreach (var s in skies)
            {
                var r = s.Key;
                var want = own ? sky : s.Value;
                if (r != null && r.sharedMaterial != null && r.sharedMaterial.GetTexture("_sky") != want)
                    r.material.SetTexture("_sky", want);
            }
        }

        internal static void Tick()
        {
            if (page == null)
                return;
            if (round != Paint.Round || on != Settings.OwnLoading.Value)
            {
                round = Paint.Round;
                Show();
            }

            Hang();
            if (!on || !Open)
                return;
            title.text = Paint.Shine("M O N O", 7);
            var r = RoomManagerBase.currentRoom;
            world.text = r == null ? "" : r.name;
            orbit.Rotate(0, 0, -22 * Time.unscaledDeltaTime);
            float full = Mathf.Clamp01(VRCUiPageLoading.Progress) * dots.Length;
            float glint = Mathf.Repeat(Time.unscaledTime * 26, dots.Length);
            for (int i = 0; i < dots.Length; i++)
            {
                int k = (dots.Length + dots.Length / 4 - i) % dots.Length;
                var c = k < full ? Paint.Main : new Color(1, 1, 1, .16f);
                float near = Mathf.Repeat(glint - k, dots.Length);
                dots[i].color = near < 9 ? Color.Lerp(Color.white, c, near / 9) : c;
            }
        }
    }
}
