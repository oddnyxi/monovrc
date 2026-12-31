// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using Il2CppVRC.SDK3.Video.Components.Base;
using Il2CppVRC.SDKBase;
using Mono2025;

namespace MonoVRC
{
    static class Moves
    {
        internal static bool Flying, AirJump, Behind;
        internal static float Speed = 1;
        static float gravity = 1, walk, run, strafe, applied = 1;
        static bool known, passing;
        static float tryAt;
        static readonly HashSet<string> noAxis = new HashSet<string>();

        static float Axis(string n)
        {
            if (noAxis.Contains(n))
                return 0;
            try
            {
                return Input.GetAxis(n);
            }
            catch (Exception)
            {
                noAxis.Add(n);
                return 0;
            }
        }

        internal static void Fly(bool on)
        {
            var me = People.Local;
            if (me == null)
            {
                Flying = false;
                if (on)
                    Toast.Say("Load into a world first");
                return;
            }

            if (on == Flying)
                return;
            if (on && !known)
            {
                Toast.Say("One moment, the world is still loading");
                return;
            }

            Flying = on;
            if (on)
            {
                gravity = me.GetGravityStrength();
                me.SetGravityStrength(0);
                me.SetVelocity(Vector3.zero);
                Body(me);
            }
            else
            {
                me.SetGravityStrength(gravity);
                passing = false;
                var c = me.gameObject.GetComponent<CharacterController>();
                if (c != null)
                    c.enabled = true;
                me.SetVelocity(Vector3.zero);
            }
        }

        internal static void Body(VRCPlayerApi me)
        {
            if (!Flying || me == null)
                return;
            passing = Settings.NoClip.Value;
            var c = me.gameObject.GetComponent<CharacterController>();
            if (c != null)
                c.enabled = !passing;
        }

        internal static void Tick()
        {
            if (Input.GetKey(KeyCode.LeftControl))
            {
                if (Input.GetKeyDown(KeyCode.F))
                    Fly(!Flying);
                if (Input.GetKeyDown(KeyCode.T))
                    Third(!Behind);
                if (Input.GetKeyDown(KeyCode.G))
                    ToLook();
            }

            var me = People.Local;
            if (me == null)
            {
                Flying = false;
                known = false;
                if (Behind)
                    Third(false);
                return;
            }

            if (!known && Time.unscaledTime > tryAt)
            {
                tryAt = Time.unscaledTime + 1;
                try
                {
                    walk = me.GetWalkSpeed();
                    run = me.GetRunSpeed();
                    strafe = me.GetStrafeSpeed();
                    known = true;
                    applied = 1;
                }
                catch (Exception)
                {
                }
            }

            if (!known)
                return;
            if (known && Speed != applied)
            {
                me.SetWalkSpeed(walk * Speed);
                me.SetRunSpeed(run * Speed);
                me.SetStrafeSpeed(strafe * Speed);
                applied = Speed;
            }

            if (AirJump && !Flying && (Input.GetKeyDown(KeyCode.Space) || Pressed("Jump")) && !me.IsPlayerGrounded())
            {
                var v = me.GetVelocity();
                v.y = Mathf.Max(3, me.GetJumpImpulse());
                me.SetVelocity(v);
            }

            if (Flying)
                Glide(me);
        }

        static bool Pressed(string b)
        {
            if (noAxis.Contains(b))
                return false;
            try
            {
                return Input.GetButtonDown(b);
            }
            catch (Exception)
            {
                noAxis.Add(b);
                return false;
            }
        }

        static void Glide(VRCPlayerApi me)
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            var t = cam.transform;
            float s = Settings.FlySpeed.Value * (Input.GetKey(KeyCode.LeftShift) ? 3 : 1);
            var d = t.forward * Mathf.Clamp(Axis("Vertical"), -1, 1) + t.right * Mathf.Clamp(Axis("Horizontal"), -1, 1);
            d += Vector3.up * ((Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0));
            if (me.IsUserInVR())
                d += Vector3.up * Axis("Oculus_CrossPlatform_SecondaryThumbstickVertical");
            if (passing)
            {
                me.gameObject.transform.position += d * s * Mathf.Min(Time.deltaTime, .1f);
                me.SetVelocity(Vector3.zero);
            }
            else
                me.SetVelocity(d * s);
        }

        internal static void ToLook()
        {
            var me = People.Local;
            var cam = Camera.main;
            if (me == null || cam == null)
                return;
            RaycastHit hit;
            var from = cam.transform.position + cam.transform.forward * .5f;
            if (Physics.Raycast(from, cam.transform.forward, out hit, 1000))
                me.TeleportTo(hit.point + hit.normal * .1f, me.GetRotation());
            else
                Toast.Say("There's nothing to land on there");
        }

        static GameObject third;

        const int OwnBody = 10, MirrorBody = 18;

        internal static void Third(bool on)
        {
            Behind = false;
            if (third != null)
                UnityEngine.Object.Destroy(third);
            third = null;
            if (!on)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;
            if (People.Local != null && People.Local.IsUserInVR())
            {
                Toast.Say("Third person is for desktop");
                return;
            }

            third = new GameObject("Nebula camera");
            var c = third.AddComponent<Camera>();
            c.CopyFrom(cam);
            c.targetTexture = null;
            c.depth = cam.depth + 1;
            c.stereoTargetEye = StereoTargetEyeMask.None;
            c.cullingMask = c.cullingMask & ~(1 << OwnBody) | 1 << MirrorBody;
            third.tag = "Untagged";
            Behind = true;
        }

        internal static void LateTick()
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            if (Settings.Fov.Value != 60 && !cam.stereoEnabled && cam.fieldOfView != Settings.Fov.Value)
                cam.fieldOfView = Settings.Fov.Value;
            if (!Behind || third == null)
                return;
            var t = cam.transform;
            var from = t.position;
            var back = -t.forward;
            float far = 2.4f;
            RaycastHit h;
            if (Physics.SphereCast(from + back * .4f, .15f, back, out h, far, 1 << 0 | 1 << 11))
                far = Mathf.Max(.5f, h.distance + .3f);
            third.transform.position = from + back * far + Vector3.up * .25f;
            third.transform.rotation = t.rotation;
            third.GetComponent<Camera>().fieldOfView = cam.fieldOfView;
        }

        internal static void ResetFov()
        {
            var cam = Camera.main;
            if (cam != null && !cam.stereoEnabled)
                cam.fieldOfView = 60;
        }

        internal static void Frames(int n)
        {
            Settings.Set(Settings.Frames, n);
            Apply();
        }

        internal static void Apply()
        {
            if (Settings.Frames.Value > 0)
                Application.targetFrameRate = Settings.Frames.Value;
        }

        internal static void NewWorld()
        {
            Flying = false;
            known = false;
            Behind = false;
            if (third != null)
                UnityEngine.Object.Destroy(third);
            third = null;
        }
    }

    static class Scenery
    {
        internal static bool Pickups, Chairs, Videos, Glow, Mirrors;
        static readonly Dictionary<string, List<Action>> undo = new Dictionary<string, List<Action>>();

        static void Do(string what, bool on, Action<List<Action>> hide)
        {
            List<Action> u;
            if (undo.TryGetValue(what, out u))
            {
                foreach (var a in u)
                    try
                    {
                        a();
                    }
                    catch (Exception)
                    {
                    }

                undo.Remove(what);
            }

            if (on)
                hide(undo[what] = new List<Action>());
        }

        static void Off<T>(List<Action> back)
            where T : Behaviour
        {
            foreach (var x in UnityEngine.Object.FindObjectsOfType<T>())
            {
                var b = x;
                if (!b.enabled)
                    continue;
                b.enabled = false;
                back.Add(() =>
                {
                    if (b != null)
                        b.enabled = true;
                });
            }
        }

        internal static void SetPickups(bool on)
        {
            Pickups = on;
            Do("pickups", on, back =>
            {
                foreach (var p in UnityEngine.Object.FindObjectsOfType<VRC_Pickup>())
                    foreach (var r in p.GetComponentsInChildren<Renderer>())
                    {
                        var x = r;
                        if (!x.enabled)
                            continue;
                        x.enabled = false;
                        back.Add(() =>
                        {
                            if (x != null)
                                x.enabled = true;
                        });
                    }
            });
        }

        internal static void SetChairs(bool on)
        {
            Chairs = on;
            Do("chairs", on, back =>
            {
                foreach (var s in UnityEngine.Object.FindObjectsOfType<VRCStation>())
                    foreach (var c in s.GetComponents<Collider>())
                    {
                        var x = c;
                        if (!x.enabled)
                            continue;
                        x.enabled = false;
                        back.Add(() =>
                        {
                            if (x != null)
                                x.enabled = true;
                        });
                    }
            });
        }

        internal static void SetVideos(bool on)
        {
            Videos = on;
            Do("videos", on, back =>
            {
                foreach (var v in UnityEngine.Object.FindObjectsOfType<BaseVRCVideoPlayer>())
                {
                    var g = v.gameObject;
                    if (!g.activeSelf)
                        continue;
                    g.SetActive(false);
                    back.Add(() =>
                    {
                        if (g != null)
                            g.SetActive(true);
                    });
                }
            });
        }

        internal static void SetGlow(bool on)
        {
            Glow = on;
            Do("glow", on, Off<PostProcessVolume>);
        }

        internal static void SetMirrors(bool on)
        {
            Mirrors = on;
            Do("mirrors", on, Off<VRC_MirrorReflection>);
        }

        internal static void NewWorld()
        {
            undo.Clear();
            Pickups = Chairs = Videos = Glow = Mirrors = false;
        }
    }
}
