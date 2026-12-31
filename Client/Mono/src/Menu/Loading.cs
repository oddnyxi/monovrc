// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace MonoVRC
{
    static class Loading
    {
        sealed class Sign
        {
            internal RectTransform Shape;
            internal Vector2 At;
        }

        sealed class Card
        {
            internal RawImage Photo;
            internal GameObject Empty;
            internal OldText World;
        }

        static readonly List<Sign> signs = new List<Sign>();
        static readonly List<Card> cards = new List<Card>();
        static readonly List<AudioSource> sounds = new List<AudioSource>();
        static readonly List<Material> boards = new List<Material>();
        static readonly List<Renderer> away = new List<Renderer>();
        static Transform popup, first;
        static float turn, look;
        static IntPtr had;
        static string from;
        static bool was, fresh, blind;

        internal static bool Up
        {
            get
            {
                return popup != null && popup.gameObject.activeInHierarchy
                    || first != null && first.gameObject.activeInHierarchy;
            }
        }

        internal static Transform First
        {
            get { return first; }
        }

        internal static void Build(Transform ui)
        {
            popup = ui.Find("MenuContent/Popups/LoadingPopup");
            first = ui.Find("LoadingBackground_TealGradient_Music");
            foreach (var t in new[] { popup, first })
            {
                if (t == null)
                    continue;
                foreach (var s in t.GetComponentsInChildren<AudioSource>(true))
                    sounds.Add(s);
                Part("sky", () => Sky(t));
                Part("lights", () => Lights(t));
                foreach (var p in t.GetComponentsInChildren<ParticleSystem>(true))
                    Part("snow", () => Snow(p));
            }

            if (popup == null)
                return;
            foreach (var n in new[] { "3DElements/LoadingInfoPanel", "MirroredElements/LoadingInfoPanel" })
            {
                var b = popup.Find(n);
                if (b != null)
                    Part("boards", () => Boards(b));
            }

            Part("panel", () => Panel(Need(popup, "ProgressPanel"), popup.Find("ButtonMiddle")));
            Part("panel behind you", () => Panel(
                Need(popup, "MirroredElements/ProgressPanel (1)"), popup.Find("MirroredElements/ButtonMiddle (1)")));
        }

        internal static void Part(string what, Action a)
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Loading screen, " + what + ": left as it was. " + e.Message);
            }
        }

        internal static void Paint(Material m, Color c, params string[] names)
        {
            foreach (var n in names)
                if (m != null && m.HasProperty(n))
                    m.SetColor(n, new Color(c.r, c.g, c.b, m.GetColor(n).a));
        }

        static void Sky(Transform t)
        {
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                if (r.gameObject.name.StartsWith("SkyCube"))
                    Paint(r.material, Color.black, "_Tint", "_Color");
        }

        static void Boards(Transform t)
        {
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name == "mainScreen")
                    boards.Add(r.material);
                away.Add(r);
                r.enabled = false;
            }

            foreach (var c in t.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
        }

        static void Lights(Transform t)
        {
            foreach (var l in t.GetComponentsInChildren<Light>(true))
                l.color = Color.white;
        }

        static void Snow(ParticleSystem p)
        {
            var o = p.gameObject;
            bool snow = o.name.ToLowerInvariant().Contains("snow"), on = o.activeSelf;
            o.SetActive(false);
            try
            {
                var main = p.main;
                var r = o.GetComponent<ParticleSystemRenderer>();
                Dye.With(() =>
                {
                    var now = p.main;
                    now.startColor = Art.Accent;
                    if (r != null)
                        Paint(r.material, Art.Accent, "_Color", "_TintColor", "_EmissionColor");
                });
                var life = p.colorOverLifetime;
                if (life.enabled)
                    life.enabled = false;
                if (!snow)
                    return;
                main.prewarm = true;
                main.loop = true;
                main.maxParticles = 1000;
                main.simulationSpeed = .3f;
                main.startSize = Between(0, .05f);
                main.startLifetime = Between(.0001f, 30);
                var trails = p.trails;
                trails.enabled = false;
                var stir = p.noise;
                stir.enabled = true;
                stir.frequency = 1;
                stir.strength = .3f;
                var push = p.forceOverLifetime;
                push.enabled = true;
                push.x = 0f;
                push.y = 0f;
                push.z = -.5f;
                var many = p.emission;
                many.rateOverTime = 50f;
                var where = p.shape;
                where.shapeType = ParticleSystemShapeType.Sphere;
                where.radius = 2;
            }
            finally
            {
                o.SetActive(on);
            }
        }

        internal static ParticleSystem.MinMaxCurve Between(float least, float most)
        {
            ParticleSystem.MinMaxCurve c = most;
            c.mode = ParticleSystemCurveMode.TwoConstants;
            c.constantMin = least;
            c.constantMax = most;
            return c;
        }

        internal static Transform Need(Transform t, string path)
        {
            var f = t.Find(path);
            if (f == null)
                throw new MissingMemberException("not there: " + path);
            return f;
        }

        static RectTransform Middle(RectTransform r, Spot s)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(s.X, s.Y);
            r.sizeDelta = new Vector2(s.W, s.H);
            r.localScale = Vector3.one;
            return r;
        }

        static RectTransform Put(Transform t, Spot s)
        {
            return Middle(t.GetComponent<RectTransform>(), s);
        }

        static void Hit(Transform t, float x, float y, float w, float h)
        {
            var b = t.GetComponent<BoxCollider>();
            if (b == null)
                return;
            b.center = new Vector3(x, y, 0);
            b.size = new Vector3(w, h, 1);
        }

        static OldText Letters(OldText x, int size, TextAnchor how, Color c)
        {
            Theme.Leave(x);
            if (Theme.Plain != null)
                x.font = Theme.Plain;
            x.fontStyle = FontStyle.Bold;
            x.color = c;
            x.resizeTextForBestFit = false;
            x.fontSize = size;
            x.alignment = how;
            x.verticalOverflow = VerticalWrapMode.Overflow;
            return x;
        }

        internal static OldText Words(Transform to, string s, Spot at, int size, TextAnchor how, Color c)
        {
            var x = Middle(Art.Box(to, "Words", 0, 0, 0, 0), at).gameObject.AddComponent<OldText>();
            x.raycastTarget = false;
            x.supportRichText = false;
            x.horizontalOverflow = HorizontalWrapMode.Wrap;
            x.text = s;
            return Letters(x, size, how, c);
        }

        static void Panel(Transform whole, Transform home)
        {
            var p = Need(whole, "Parent_Loading_Progress");
            foreach (var n in new[] { "Decoration_Left", "Decoration_Right" })
            {
                var d = p.Find(n);
                if (d != null)
                    Theme.Hide(d.GetComponent<Graphic>());
            }

            var all = Spec.LoadPanel;
            var back = Need(p, "Panel_Backdrop");
            Put(back, all);
            Hit(whole, all.X, all.Y, all.W, all.H);
            var i = back.GetComponent<Image>();
            if (i != null)
            {
                Theme.Leave(i);
                i.overrideSprite = Art.Shape(16, 0);
                i.type = Image.Type.Sliced;
                i.color = new Color(0, 0, 0, .9f);
            }

            var mine = Middle(Art.Box(p, "Card", 0, 0, 0, 0), all);
            mine.SetSiblingIndex(back.GetSiblingIndex() + 1);
            var c = new Card();
            var at = Spec.LoadPhoto;
            var place = Middle(Art.Box(mine, "Photo", 0, 0, 0, 0), at);
            Art.Fill(place, 10, Art.Hex(Spec.Back));
            const float moon = 150;
            c.Empty = Art.Picture(place, "mono", (at.W - moon) / 2, (at.H - moon) / 2, moon, Art.Low).gameObject;
            c.Photo = Art.Box(place, "World", 0, 0, at.W, at.H).gameObject.AddComponent<RawImage>();
            c.Photo.raycastTarget = false;
            c.Photo.enabled = false;
            Art.Ring(Art.Box(place, "Edge", 0, 0, at.W, at.H), 10, Art.Edge);
            Words(mine, "Traveling to", Spec.LoadTo, 24, TextAnchor.MiddleLeft, Art.Hex(Spec.Dim));
            c.World = Words(mine, "", Spec.LoadWorld, 40, TextAnchor.MiddleLeft, Color.white);
            cards.Add(c);

            var e = Need(p, "Loading Elements");
            foreach (var n in new[] { "LOADING_BAR_BG", "LOADING_BAR" })
            {
                var t = Need(e, n);
                Put(t, Spec.LoadBar);
                var bar = t.GetComponent<Image>();
                Theme.Leave(bar);
                bar.overrideSprite = Art.Pill((int)Spec.LoadBar.W * 2, (int)Spec.LoadBar.H * 2);
                bar.color = n == "LOADING_BAR" ? Art.Accent : Art.Edge;
            }

            Put(Need(e, "txt_Percent"), Spec.LoadLeft);
            Letters(Need(e, "txt_Percent").GetComponent<OldText>(), 26, TextAnchor.MiddleLeft, Art.Accent);
            Put(Need(e, "txt_LOADING_Size"), Spec.LoadRight);
            Letters(Need(e, "txt_LOADING_Size").GetComponent<OldText>(), 24, TextAnchor.MiddleRight, Art.Accent);
            var go = p.Find("GoButton");
            if (go != null)
            {
                Put(go, Spec.LoadGo);
                Hit(go, 0, 0, Spec.LoadGo.W, Spec.LoadGo.H);
                Dressed(go, true, 0);
            }

            if (home != null)
            {
                Hit(home, 0, 0, Spec.LoadHome.W, Spec.LoadHome.H);
                home.position = p.TransformPoint(new Vector3(Spec.LoadHome.X, Spec.LoadHome.Y, 0));
                var r = home.GetComponent<RectTransform>();
                r.sizeDelta = new Vector2(Spec.LoadHome.W, Spec.LoadHome.H);
                r.localScale = Vector3.one;
                home.SetAsLastSibling();
                Dressed(home, false, 0);
            }

            Turning(p, Spec.LoadSign);
        }

        static readonly Dictionary<string, Sprite> outlines = new Dictionary<string, Sprite>();

        static Sprite Outline(float room, bool full)
        {
            Sprite s;
            var key = room + "/" + full;
            if (outlines.TryGetValue(key, out s) && s != null)
                return s;
            const float radius = 24;
            int m = (int)(room * 2), i = (int)radius * 2 + 12;
            Func<byte[]> make = () =>
            {
                string inside = full ? Spec.Accent : "0d0d0f";
                return MonoVRC.Paint.Pad(MonoVRC.Paint.Panel(i, radius, 6, inside, inside, Spec.Accent), i, m);
            };
            s = outlines[key] = Art.Drawn(make(), i + 2 * m, i + 2 * m, radius + 2 + m, Art.Mark + "outline");
            Dye.Keep(s.texture, make);
            return s;
        }

        internal static void Dressed(Transform t, bool full, float room)
        {
            var i = t.GetComponent<Image>();
            var b = t.GetComponent<Button>();
            if (i == null || b == null)
                return;
            Theme.Leave(i);
            i.overrideSprite = Outline(room, full);
            i.type = Image.Type.Sliced;
            i.color = Color.white;
            var c = b.colors;
            c.normalColor = c.selectedColor = new Color(.92f, .92f, .92f, .95f);
            c.highlightedColor = Color.white;
            c.pressedColor = new Color(.6f, .6f, .6f, 1);
            c.disabledColor = new Color(.5f, .5f, .5f, .6f);
            c.colorMultiplier = 1;
            b.colors = c;
            i.canvasRenderer.SetColor(c.normalColor);
            var w = t.Find("Text");
            var x = w == null ? null : w.GetComponent<OldText>();
            if (x == null)
                return;
            Theme.Leave(x);
            if (Theme.Plain != null)
                x.font = Theme.Plain;
            x.fontStyle = FontStyle.Bold;
            x.color = full ? Color.white : Art.Accent;
            foreach (var s in w.GetComponents<Shadow>())
                s.enabled = false;
        }

        internal static void Turning(Transform to, Spot at)
        {
            var r = Middle(Art.Box(to, "Sign", 0, 0, 0, 0), at);
            var i = Art.Still(r);
            var s = Art.Asset("logo");
            i.sprite = s != null ? s : Art.Icon("mono");
            i.color = s != null ? Color.white : Art.Accent;
            i.preserveAspect = true;
            i.enabled = true;
            signs.Add(new Sign { Shape = r, At = r.anchoredPosition });
        }

        internal static void Tick()
        {
            Tune.Tick();
            bool up = Up;
            if (up != was)
            {
                was = up;
                bool ours = up && Settings.LoadingMusic.Value && Tune.Start();
                if (!up)
                    Tune.Stop();
                foreach (var s in sounds)
                    if (s != null)
                        s.mute = ours;
                if (up)
                    Leaving();
            }

            if (!up)
                return;
            if (!blind)
                try
                {
                    World();
                }
                catch (Exception e)
                {
                    blind = true;
                    MelonLogger.Warning("Loading screen, the world's name and picture: " + e.Message);
                }

            float t = Time.unscaledTime, level = Tune.Level, beat = Tune.Beat;
            turn = (turn + (36 + level * 90 + beat * 120) * Time.unscaledDeltaTime) % 360;
            float size = 1 + .03f * Mathf.Sin(t * 2.2f) + beat * .12f + level * .06f;
            foreach (var s in signs)
                if (s.Shape != null)
                {
                    float k = s.Shape.sizeDelta.y / Spec.LoadSign.H;
                    s.Shape.localEulerAngles = new Vector3(0, turn, 0);
                    s.Shape.localScale = new Vector3(size, size, 1);
                    s.Shape.anchoredPosition = s.At + new Vector2(0, (Mathf.Sin(t * 1.3f) * 10 + beat * 6) * k);
                }
        }

        static VRC.Core.ApiWorld Now
        {
            get { return GameRoom.field_Internal_Static_ApiWorld_0; }
        }

        static void Leaving()
        {
            fresh = false;
            var w = Now;
            from = w == null ? null : w.id;
            look = 0;
            foreach (var c in cards)
            {
                c.World.text = "Getting ready";
                if (c.Photo.enabled && c.Photo.texture != null)
                    had = c.Photo.texture.Pointer;
                c.Photo.enabled = false;
                c.Empty.SetActive(true);
            }
        }

        static void World()
        {
            if (Time.unscaledTime < look)
                return;
            look = Time.unscaledTime + .2f;
            foreach (var r in away)
                if (r != null && r.enabled)
                    r.enabled = false;
            var w = Now;
            if (!fresh && w != null && w.id != from && !string.IsNullOrEmpty(w.name))
            {
                fresh = true;
                foreach (var c in cards)
                    c.World.text = MonoVRC.Text.OneLine(w.name, 30);
            }

            Texture photo = null;
            foreach (var m in boards)
            {
                var t = m == null || !m.HasProperty("_MainTex") ? null : m.GetTexture("_MainTex");
                if (t != null && string.IsNullOrEmpty(t.name) && t.Pointer != had && t.TryCast<RenderTexture>() == null)
                    photo = t;
            }

            if (photo == null)
                return;
            float wide = Spec.LoadPhoto.W / Spec.LoadPhoto.H, is_ = (float)photo.width / photo.height;
            var part = is_ > wide
                ? new Rect((1 - wide / is_) / 2, 0, wide / is_, 1)
                : new Rect(0, (1 - is_ / wide) / 2, 1, is_ / wide);
            foreach (var c in cards)
                if (c.Photo != null && (!c.Photo.enabled || c.Photo.texture == null
                    || c.Photo.texture.Pointer != photo.Pointer))
                {
                    c.Photo.texture = photo;
                    c.Photo.uvRect = part;
                    c.Photo.enabled = true;
                    c.Empty.SetActive(false);
                }
        }
    }
}
