// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using Il2CppTMPro;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

namespace MonoVRC
{
    static class Alive
    {
        sealed class Letters
        {
            internal TextMeshProUGUI Text;
            internal float X;
            internal Vector2[] Corners;
            internal Il2CppStructArray<Color32> Paint;
        }

        const float gap = 34, reach = 12;

        static readonly List<Image> slices = new List<Image>();
        static readonly List<Letters> letters = new List<Letters>();
        static RectTransform level, body;
        static float again, half;
        static bool moving, broken;

        internal static void Sign(RectTransform button, string icon, float w, float h, float size)
        {
            slices.Clear();
            level = Center(Art.Box(button, "Level", 0, 0, size, size), w / 2, h / 2);
            body = Center(Art.Box(level, "Body", 0, 0, size, size), size / 2, size / 2);
            for (int i = 0; i < Shine.Slices; i++)
                slices.Add(Art.Picture(body, icon, 0, 0, size, Art.Accent));
            Rest();
        }

        static RectTransform Center(RectTransform r, float x, float y)
        {
            r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x, -y);
            return r;
        }

        internal static void Name(Transform to, Spot s, float size)
        {
            letters.Clear();
            half = 0;
            foreach (var what in new[] { Spec.Name, "[", "]" })
            {
                var t = Art.Text(to, what, s.X, s.Y, s.W, s.H, size, Art.Accent, TextAlignmentOptions.Center, true);
                if (letters.Count == 0)
                    t.characterSpacing = 5;
                letters.Add(new Letters { Text = t, X = t.rectTransform.anchoredPosition.x });
            }
        }

        internal static void Tick()
        {
            if (broken)
                return;
            try
            {
                Move();
            }
            catch (Exception)
            {
                broken = true;
                Rest();
                throw;
            }
        }

        static void Move()
        {
            if (body == null || letters.Count == 0 || !body.gameObject.activeInHierarchy)
                return;
            bool fresh = Time.unscaledTime >= again;
            if (fresh)
            {
                again = Time.unscaledTime + .5f;
                var s = level.parent.lossyScale;
                level.localScale = new Vector3(1, 1, Mathf.Abs(s.z) > 1e-9f ? Mathf.Abs(s.x / s.z) : 1);
                Brackets();
            }

            if (!Settings.Animate.Value)
            {
                if (moving)
                    Rest();
                return;
            }

            moving = true;
            double t = Time.unscaledTime;
            Turned(Shine.Turn(t), Shine.Nod(t));
            Spread(Shine.Open(t));
            float[] main = Three(Art.Accent), second = Paint.Hex(Palette.Glow);
            float wide = 2 * (half + gap + reach), left = letters[0].X + letters[0].Text.rectTransform.sizeDelta.x / 2 - wide / 2;
            foreach (var l in letters)
                Color(l, fresh, left, wide, t, main, second);
        }

        static float[] Three(Color c)
        {
            return new[] { c.r, c.g, c.b };
        }

        static void Turned(float turn, float nod)
        {
            body.localEulerAngles = new Vector3(nod, turn, 0);
            float[] face = Three(Art.Accent), side = Three(Art.Low);
            for (int i = 0; i < slices.Count; i++)
            {
                slices[i].rectTransform.localPosition = new Vector3(
                    -body.sizeDelta.x / 2, body.sizeDelta.y / 2, Shine.Depth(i, turn));
                var c = Shine.Slice(i, turn, face, side);
                slices[i].color = new Color(c[0], c[1], c[2], 1);
            }
        }

        static void Brackets()
        {
            float w = letters[0].Text.preferredWidth / 2;
            if (w <= 0 || Mathf.Abs(w - half) < .5f)
                return;
            half = w;
            Spread(.5f);
        }

        static void Spread(float open)
        {
            for (int i = 1; i < letters.Count; i++)
            {
                var r = letters[i].Text.rectTransform;
                letters[i].X = letters[0].X + (i == 1 ? -1 : 1) * (half + gap + reach * open);
                r.anchoredPosition = new Vector2(letters[i].X, r.anchoredPosition.y);
            }
        }

        static void Color(Letters l, bool fresh, float left, float wide, double t, float[] main, float[] second)
        {
            var m = l.Text.mesh;
            if (m == null)
                return;
            int n = m.vertexCount;
            if (n == 0)
                return;
            if (fresh || l.Corners == null || l.Corners.Length != n)
            {
                var v = m.vertices;
                if (l.Paint == null || l.Paint.Length != n)
                    l.Paint = new Il2CppStructArray<Color32>(n);
                l.Corners = new Vector2[n];
                for (int i = 0; i < n; i++)
                    l.Corners[i] = new Vector2(v[i].x, v[i].y);
            }

            for (int i = 0; i < n; i++)
            {
                float x = (l.X + l.Corners[i].x + l.Corners[i].y * .35f + 12 - left) / wide;
                var c = Shine.At(x, t, main, second);
                l.Paint[i] = new Color32((byte)(c[0] * 255), (byte)(c[1] * 255), (byte)(c[2] * 255), 255);
            }

            m.colors32 = l.Paint;
            l.Text.canvasRenderer.SetMesh(m);
        }

        static void Rest()
        {
            moving = false;
            if (body != null)
            {
                body.localEulerAngles = Vector3.zero;
                for (int i = 0; i < slices.Count; i++)
                {
                    slices[i].rectTransform.localPosition = new Vector3(-body.sizeDelta.x / 2, body.sizeDelta.y / 2, 0);
                    slices[i].color = Art.Accent;
                }
            }

            foreach (var l in letters)
                if (l.Text != null)
                    l.Text.SetVerticesDirty();
        }
    }
}
