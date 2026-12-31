// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MonoVRC
{
    static class SignIn
    {
        static readonly string[] pages =
        {
            "LoginPrompt", "LoginUserPass", "StoreLoginPrompt", "Login2FA", "Login2FARecovery", "LoginCreateFromWebsite"
        };

        static GameObject path;
        static Transform menu;
        static Material glow;
        static float next;

        internal static void Build(Transform root)
        {
            menu = root;
            var all = root.Find("Screens/Authentication");
            if (all != null)
                foreach (var n in pages)
                {
                    var p = all.Find(n);
                    if (p != null)
                        Loading.Part("sign-in page " + n, () => Page(p));
                }

            if (Loading.First != null)
                Loading.Part("path", () => Path(Loading.First));
        }

        static void Page(Transform p)
        {
            var s = Spec.LoginPanel;
            var back = Art.Box(p, "Back", 0, 0, 0, 0);
            back.anchorMin = back.anchorMax = back.pivot = new Vector2(.5f, .5f);
            back.anchoredPosition = new Vector2(s.X, s.Y);
            back.sizeDelta = new Vector2(s.W, s.H);
            back.SetAsFirstSibling();
            Art.Fill(back, 16, new Color(0, 0, 0, .9f));
            Art.Ring(Art.Box(back, "Edge", 0, 0, s.W, s.H), 16, Art.Edge);

            for (int i = 0; i < p.childCount; i++)
            {
                var c = p.GetChild(i);
                if (!c.gameObject.name.StartsWith("VRChat_LOGO"))
                    continue;
                Theme.Hide(c.GetComponent<Graphic>());
                Loading.Turning(c, Spec.LoginSign);
                Loading.Words(c, Spec.Name, Spec.LoginWord, 62, TextAnchor.MiddleLeft, Art.Accent);
            }

            foreach (var b in p.GetComponentsInChildren<Button>(true))
            {
                var n = b.gameObject.name;
                if (!n.Contains("Button"))
                    continue;
                float h = b.GetComponent<RectTransform>().rect.height;
                Loading.Dressed(b.transform, n.StartsWith("ButtonDone"), h > 150 ? 22 : h > 100 ? 14 : 5);
            }
        }

        static void Path(Transform first)
        {
            var snow = first.GetComponentInChildren<ParticleSystemRenderer>(true);
            glow = snow == null ? null : new Material(snow.material);
            if (glow != null)
                Loading.Paint(glow, Color.white, "_Color", "_TintColor");
            var stone = new Material(Shader.Find("Standard"));
            stone.color = new Color(.035f, .03f, .045f, 1);
            stone.SetFloat("_Metallic", .55f);
            stone.SetFloat("_Glossiness", .72f);
            path = new GameObject(Art.Mark + "path");
            path.transform.SetParent(first, false);
            path.layer = first.gameObject.layer;
            var dice = new System.Random(7);
            Func<float, float, float> any = (a, b) => a + (float)dice.NextDouble() * (b - a);

            for (int i = 0; i < 8; i++)
            {
                float z = 1.5f + i * 1.45f;
                var size = new Vector3(any(1.3f, 1.8f), .16f, any(.95f, 1.2f));
                var s = Stone(stone, new Vector3(Mathf.Sin(i * .9f) * .4f, -.08f, z),
                    new Vector3(any(-2, 2), any(-16, 16), any(-2, 2)), size);
                if (z > 4)
                    Glow(s, size);
            }

            for (int i = 0; i < 12; i++)
            {
                float z = 1.9f + i / 2 * 1.5f, side = i % 2 == 0 ? 1 : -1;
                var size = new Vector3(any(1.1f, 1.6f), any(.2f, .5f), any(.9f, 1.2f));
                var s = Stone(stone, new Vector3(side * (1.75f + .42f * z + any(-.15f, .15f)), size.y / 2 - .16f, z),
                    new Vector3(any(-3, 3), any(-30, 30), any(-3, 3)), size);
                Flames(s, size, i < 6);
            }

            for (int i = 0; i < 10; i++)
            {
                float side = i % 2 == 0 ? 1 : -1, high = any(1.6f, 4.6f);
                Stone(stone, new Vector3(side * (3.4f + .5f * i + any(0, .8f)), high / 2 - .3f, 3 + i * 1.25f),
                    new Vector3(any(-7, 7), any(0, 80), any(-7, 7)), new Vector3(any(.7f, 1.3f), high, any(.6f, 1.1f)));
            }

            foreach (var z in new[] { 2.5f, 7f, 11.5f })
            {
                var o = new GameObject(Art.Mark + "glow");
                o.transform.SetParent(path.transform, false);
                o.transform.localPosition = new Vector3(0, .9f, z);
                var l = o.AddComponent<Light>();
                l.type = LightType.Point;
                Dye.With(() => l.color = Art.Accent);
                l.range = 9;
                l.intensity = 2.2f;
            }

            path.SetActive(false);
        }

        static Transform Stone(Material m, Vector3 at, Vector3 turned, Vector3 size)
        {
            var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
            o.name = Art.Mark + "stone";
            o.layer = path.layer;
            var hit = o.GetComponent<Collider>();
            if (hit != null)
                UnityEngine.Object.Destroy(hit);
            var t = o.transform;
            t.SetParent(path.transform, false);
            t.localPosition = at;
            t.localEulerAngles = turned;
            t.localScale = size;
            o.GetComponent<MeshRenderer>().material = m;
            return t;
        }

        static void Flames(Transform stone, Vector3 size, bool near)
        {
            if (glow == null)
                return;
            Func<Color> hot = () => Color.Lerp(Art.Accent, Color.white, .65f);
            Glow(stone, size);
            Fire(stone, size, "flames", () => Art.Accent, .75f, near ? 60 : 34, .45f, 1, .18f, .42f, .8f, 1.7f, .4f);
            Fire(stone, size, "embers", hot, 1, near ? 7 : 4, 1.5f, 3, .03f, .07f, 1.2f, 2.6f, .9f);
        }

        static void Glow(Transform stone, Vector3 size)
        {
            if (glow != null)
                Fire(stone, size, "bed", () => Art.Accent, .3f, 14, 1.2f, 2.2f, .55f, 1, .03f, .15f, .1f);
        }

        static void Fire(Transform stone, Vector3 size, string name, Func<Color> colour, float solid, float rate, float shortest,
            float longest, float least, float most, float slow, float fast, float stir)
        {
            var o = new GameObject(Art.Mark + name);
            o.layer = path.layer;
            o.SetActive(false);
            o.transform.SetParent(path.transform, false);
            o.transform.localPosition = stone.localPosition + new Vector3(0, size.y / 2 - .02f, 0);
            o.transform.localRotation = stone.localRotation;
            var p = o.AddComponent<ParticleSystem>();
            var main = p.main;
            Dye.With(() =>
            {
                var now = p.main;
                var c = colour();
                c.a = solid;
                now.startColor = c;
            });
            main.loop = true;
            main.prewarm = true;
            main.maxParticles = (int)(rate * longest) + 20;
            main.startLifetime = Loading.Between(shortest, longest);
            main.startSize = Loading.Between(least, most);
            main.startSpeed = 0f;
            var many = p.emission;
            many.rateOverTime = rate;
            var where = p.shape;
            where.shapeType = ParticleSystemShapeType.BoxEdge;
            where.scale = new Vector3(size.x, .05f, size.z);
            var rise = p.velocityOverLifetime;
            rise.enabled = true;
            rise.x = Loading.Between(0, 0);
            rise.z = Loading.Between(0, 0);
            rise.y = Loading.Between(slow, fast);
            var shrink = p.sizeOverLifetime;
            shrink.enabled = true;
            ParticleSystem.MinMaxCurve curve = 1f;
            curve.mode = ParticleSystemCurveMode.Curve;
            curve.curveMultiplier = 1;
            curve.curveMax = AnimationCurve.Linear(0, 1, 1, 0);
            shrink.size = curve;
            var noise = p.noise;
            noise.enabled = true;
            noise.strength = stir;
            noise.frequency = .8f;
            o.GetComponent<ParticleSystemRenderer>().material = glow;
            o.SetActive(true);
        }

        internal static void Tick(bool signingIn)
        {
            if (path == null || !path.transform.parent.gameObject.activeInHierarchy)
                return;
            if (!signingIn)
            {
                if (path.activeSelf)
                    path.SetActive(false);
                return;
            }

            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + 1;
            var eye = Camera.main;
            if (eye == null)
                return;
            var from = eye.transform.position;
            var way = menu.position - from;
            way.y = 0;
            if (way.sqrMagnitude < .01f)
                way = new Vector3(eye.transform.forward.x, 0, eye.transform.forward.z);
            var to = new Vector3(from.x, from.y - 1.45f, from.z);
            if (path.activeSelf && (path.transform.position - to).sqrMagnitude < .5f)
                return;
            var half = path.transform.parent.lossyScale.x;
            path.transform.localScale = Vector3.one / Mathf.Max(.001f, half);
            path.transform.position = to;
            path.transform.rotation = Quaternion.LookRotation(way, Vector3.up);
            path.SetActive(true);
        }
    }
}
