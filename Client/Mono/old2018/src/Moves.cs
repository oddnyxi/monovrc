// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using VRCSDK2;

namespace Mono2018
{
    static class Moves
    {
        internal static bool Flying, Behind;
        internal static float Speed = 1;
        static float applied = 1, walk, run, strafe;
        static LocomotionInputController legs;
        static VRCPlayer body;
        static Vector3 spot;
        static string spotRoom = "";

        static CharacterController Hull { get { return body == null ? null : body.GetComponent<CharacterController>(); } }
        static VRCMotionState Motion { get { return body == null ? null : body.GetComponent<VRCMotionState>(); } }

        internal static bool Ready { get { return body != null && legs != null; } }

        internal static void Tick()
        {
            if (People.Me != body)
            {
                Third(false);
                Flying = false;
                body = People.Me;
                legs = null;
                Scenery.NewWorld();
            }

            if (body == null)
                return;
            if (legs == null)
            {
                legs = body.GetComponent<LocomotionInputController>();
                if (legs == null)
                    return;
                walk = legs.walkSpeed;
                run = legs.runSpeed;
                strafe = legs.strafeSpeed;
                applied = 1;
            }

            if (Speed != applied)
            {
                legs.walkSpeed = walk * Speed;
                legs.runSpeed = run * Speed;
                legs.strafeSpeed = strafe * Speed;
                applied = Speed;
            }

            if (photo != null && Time.unscaledTime > photoAt)
            {
                var f = photo;
                photo = null;
                ScreenCapture.CaptureScreenshot(f);
                People.Note("Photo saved");
            }

            var on = UnityEngine.EventSystems.EventSystem.current;
            var field = on == null || on.currentSelectedGameObject == null ? null : on.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>();
            if (field != null && field.isFocused)
                return;
            if (Input.GetKey(KeyCode.LeftControl))
            {
                if (Input.GetKeyDown(KeyCode.F))
                    Fly(!Flying);
                if (Input.GetKeyDown(KeyCode.T))
                    Third(!Behind);
                if (Input.GetKeyDown(KeyCode.G))
                    ToLook();
            }

            if (Settings.AirJump.Value && !Flying && Input.GetKeyDown(KeyCode.Space) && !Motion.BPJJOALLANP)
            {
                var v = Motion.LHBHCLOMIBP;
                v.y = 4;
                Motion.LHBHCLOMIBP = v;
            }

            if (Flying)
                Glide();
        }

        internal static void Fly(bool on)
        {
            if (on == Flying)
                return;
            if (!Ready)
            {
                Kit.Say("Load into a world first");
                return;
            }

            Flying = on;
            var m = Motion;
            m.LHBHCLOMIBP = Vector3.zero;
            m.enabled = !on;
            Walls();
        }

        internal static void Walls()
        {
            var h = Hull;
            if (h != null)
                h.enabled = !(Flying && Settings.Walls.Value);
        }

        static string photo;
        static float photoAt;

        internal static void Photo()
        {
            var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "VRChat");
            System.IO.Directory.CreateDirectory(d);
            photo = System.IO.Path.Combine(d, "MONO_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".png");
            photoAt = Time.unscaledTime + 2;
            Kit.Say("Photo in two seconds, into Pictures/VRChat");
        }

        internal static Vector3 Test;

        static void Glide()
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            var t = cam.transform;
            var d = t.forward * Input.GetAxis("Vertical") + t.right * Input.GetAxis("Horizontal")
                + Vector3.up * ((Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0)) + Test;
            d *= Settings.FlySpeed.Value * (Input.GetKey(KeyCode.LeftShift) ? 3 : 1) * Mathf.Min(Time.deltaTime, .1f);
            var h = Hull;
            if (h != null && h.enabled)
                h.Move(d);
            else
                body.transform.position += d;
        }

        internal static void Go(Vector3 where)
        {
            if (body == null)
                return;
            Kit.Close();
            body.TeleportTo(where, body.transform.rotation, VRC_SceneDescriptor.SpawnOrientation.Default, false);
        }

        internal static void ToLook()
        {
            var cam = Camera.main;
            if (body == null || cam == null)
                return;
            var hit = Physics.RaycastAll(cam.transform.position, cam.transform.forward, 1000)
                .Where(x => !x.collider.isTrigger && !x.collider.transform.IsChildOf(body.transform) && x.collider.GetComponentInParent<Canvas>() == null)
                .OrderBy(x => x.distance).ToArray();
            if (hit.Length == 0)
                Kit.Say("There's nothing to land on there");
            else
                Go(hit[0].point + hit[0].normal * .35f);
        }

        internal static void Mark()
        {
            if (body == null)
                return;
            spot = body.transform.position;
            spotRoom = People.Room;
            Kit.Say("Spot marked");
        }

        internal static void Back()
        {
            if (spotRoom == "" || spotRoom != People.Room)
                Kit.Say("Mark a spot in this world first");
            else
                Go(spot);
        }

        static Camera third;

        const int OwnBody = 10, MirrorBody = 18;

        internal static void Third(bool on)
        {
            Behind = false;
            if (third != null)
                UnityEngine.Object.Destroy(third.gameObject);
            third = null;
            var cam = Camera.main;
            if (!on || cam == null || body == null)
                return;
            if (cam.stereoEnabled)
            {
                Kit.Say("Third person is for desktop");
                return;
            }

            third = new GameObject("MONO camera").AddComponent<Camera>();
            third.CopyFrom(cam);
            third.targetTexture = null;
            third.depth = cam.depth + 1;
            third.cullingMask = third.cullingMask & ~(1 << OwnBody) | 1 << MirrorBody;
            Behind = true;
        }

        internal static void LateTick()
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            if (Settings.Fov.Value != 60 && !cam.stereoEnabled)
                cam.fieldOfView = Settings.Fov.Value;
            if (third == null)
                return;
            third.enabled = !Kit.AnyMenu;
            var t = cam.transform;
            float far = 2.4f;
            RaycastHit h;
            if (Physics.SphereCast(t.position - t.forward * .4f, .15f, -t.forward, out h, far, 1 << 0 | 1 << 11, QueryTriggerInteraction.Ignore))
                far = Mathf.Max(.5f, h.distance + .3f);
            third.transform.position = t.position - t.forward * far + Vector3.up * .25f;
            third.transform.rotation = t.rotation;
            third.fieldOfView = cam.fieldOfView;
        }

        internal static void ResetFov()
        {
            if (Camera.main != null && !Camera.main.stereoEnabled)
                Camera.main.fieldOfView = 60;
        }

        internal static void Frames()
        {
            if (Settings.Frames.Value == 0)
            {
                Application.targetFrameRate = -1;
                return;
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Settings.Frames.Value;
        }
    }

    static class Scenery
    {
        static readonly Dictionary<string, List<Action>> undo = new Dictionary<string, List<Action>>();

        internal static bool Off(string what)
        {
            return undo.ContainsKey(what);
        }

        internal static int Set(string what, bool off)
        {
            List<Action> back;
            if (undo.TryGetValue(what, out back))
            {
                foreach (var a in back)
                    a();
                undo.Remove(what);
            }

            if (!off)
                return 0;
            back = undo[what] = new List<Action>();
            switch (what)
            {
                case "pickups":
                    foreach (var p in UnityEngine.Object.FindObjectsOfType<VRC_Pickup>())
                        foreach (var r in p.GetComponentsInChildren<Renderer>())
                            Hide(back, r);
                    break;
                case "chairs":
                    foreach (var s in UnityEngine.Object.FindObjectsOfType<VRC_Station>())
                        foreach (var c in s.GetComponents<Collider>())
                            Hide(back, c);
                    break;
                case "mirrors":
                    foreach (var m in UnityEngine.Object.FindObjectsOfType<VRC_MirrorReflection>())
                    {
                        Hide(back, m);
                        Hide(back, m.GetComponent<Renderer>());
                    }

                    break;
                case "videos":
                    foreach (var v in UnityEngine.Object.FindObjectsOfType<VRC_SyncVideoPlayer>().Cast<Component>()
                        .Concat(UnityEngine.Object.FindObjectsOfType<VRC_SyncVideoStream>().Cast<Component>())
                        .Concat(UnityEngine.Object.FindObjectsOfType<UnityEngine.Video.VideoPlayer>().Cast<Component>()).ToArray())
                        Away(back, v.gameObject);
                    break;
                case "glow":
                    foreach (var g in UnityEngine.Object.FindObjectsOfType<PostProcessVolume>())
                        Hide(back, g);
                    break;
            }

            return back.Count;
        }

        static void Hide(List<Action> back, Component c)
        {
            var r = c as Renderer;
            var h = c as Collider;
            var b = c as Behaviour;
            if (r != null && r.enabled)
            {
                r.enabled = false;
                back.Add(() => { if (r != null) r.enabled = true; });
            }
            else if (h != null && h.enabled)
            {
                h.enabled = false;
                back.Add(() => { if (h != null) h.enabled = true; });
            }
            else if (b != null && b.enabled)
            {
                b.enabled = false;
                back.Add(() => { if (b != null) b.enabled = true; });
            }
        }

        static void Away(List<Action> back, GameObject g)
        {
            if (!g.activeSelf)
                return;
            g.SetActive(false);
            back.Add(() => { if (g != null) g.SetActive(true); });
        }

        internal static void NewWorld()
        {
            undo.Clear();
        }
    }
}
