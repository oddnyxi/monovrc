// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using MelonLoader;
using MonoVRC;
using UnityEngine;

namespace Mono2025
{
    static class Show
    {
        static readonly string[] what = (Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--mono-show=")) ?? "=")
            .Split('=', 2)[1].Split(',', StringSplitOptions.RemoveEmptyEntries);
        static int at = -1;
        static bool shot;
        static float next;

        internal static void Tick()
        {
            if (what.Length == 0 || at >= what.Length || !MonoVRC.Menu.Ready || Time.unscaledTime < next)
                return;
            if (at < 0)
            {
                if (People.Me == null || !MonoVRC.Menu.Root.gameObject.activeInHierarchy)
                    return;
                if (Up())
                {
                    at = 0;
                    next = Time.unscaledTime + 1.5f;
                    return;
                }

                next = Time.unscaledTime + 4;
                MelonLogger.Msg("[Show] pressing Escape");
                var w = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                PostMessage(w, 0x100, 0x1B, 0x00010001);
                PostMessage(w, 0x101, 0x1B, unchecked((int)0xC0010001));
                return;
            }

            var n = what[at].Replace('+', ' ');
            if (!shot)
            {
                Open(n);
                shot = true;
                next = Time.unscaledTime + 2.5f;
                return;
            }

            if (later != null)
            {
                var l = later;
                later = null;
                l();
                next = Time.unscaledTime + 2f;
                return;
            }

            State(n);
            if (Environment.CommandLine.Contains("--mono-surfaces"))
                Surfaces(n);
            ScreenCapture.CaptureScreenshot(Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "show-" + (char)('a' + at) + "-" + n.Substring(n.LastIndexOfAny(new[] { '/', ':' }) + 1) + ".png"));
            shot = false;
            at++;
            next = Time.unscaledTime + .5f;
            if (at >= what.Length)
                MelonLogger.Msg("[Show] done");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr window, uint what, nint key, nint more);

        static Action later;

        static bool Large(out Transform big)
        {
            big = MonoVRC.Menu.Root.parent.Find("Canvas_MainMenu(Clone)");
            var p = big == null || !big.gameObject.activeInHierarchy ? null : big.GetComponent<UiPages>().field_Private_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
            return p != null && p.field_Private_Boolean_3;
        }

        static readonly System.Collections.Generic.HashSet<string> seen = new System.Collections.Generic.HashSet<string>();

        static void Surfaces(string where)
        {
            if (!Large(out var big))
                return;
            foreach (var i in big.GetComponentsInChildren<UnityEngine.UI.Image>(false))
            {
                var r = i.rectTransform.rect;
                if (r.width < 90 || r.height < 30 || !i.enabled || i.color.a < .02f || i.canvasRenderer.cull)
                    continue;
                var s = i.overrideSprite;
                var u = i.sprite;
                var par = i.transform.parent;
                var line = i.name + " in " + par.name + " | " + (s == null ? "-" : s.name) + " < " + (u == null ? "-" : u.name) + " | " + ((int)(i.color.r * 255)).ToString("x2") + ((int)(i.color.g * 255)).ToString("x2") + ((int)(i.color.b * 255)).ToString("x2") + ((int)(i.color.a * 255)).ToString("x2");
                if (seen.Add(line))
                    MelonLogger.Msg("[Surface] " + where + " | " + line + " | " + (int)r.width + "x" + (int)r.height);
            }
        }

        static bool Up()
        {
            var p = MonoVRC.Menu.Root.GetComponent<UiPages>().field_Private_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
            return p != null && p.field_Private_Boolean_3;
        }

        static void Open(string n)
        {
            MelonLogger.Msg("[Show] open " + n);
            if (n == "none")
                return;
            if (n.StartsWith("click:"))
            {
                var name = n.Substring(6);
                var from = Large(out var m0) ? m0 : MonoVRC.Menu.Root;
                foreach (var s in from.GetComponentsInChildren<UnityEngine.UI.Selectable>(false))
                {
                    var o = s.transform;
                    if (o.name != name && (o.parent == null || o.parent.name != name) && (o.parent?.parent == null || o.parent.parent.name != name))
                        continue;
                    var e0 = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
                    var sl = s.TryCast<UnityEngine.UI.Slider>();
                    if (sl != null)
                        sl.value = Mathf.Lerp(sl.minValue, sl.maxValue, .5f);
                    else
                        UnityEngine.EventSystems.ExecuteEvents.Execute(s.gameObject, e0, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
                    MelonLogger.Msg("[Show] clicked " + name + (s.TryCast<UnityEngine.UI.Toggle>() is { } t ? ", now " + t.isOn : ""));
                    MelonLogger.Msg("[Show] flying " + Moves.Flying + ", fly speed " + Settings.FlySpeed.Value + ", third " + Moves.Behind);
                    return;
                }

                MelonLogger.Msg("[Show] nothing to click: " + name);
                return;
            }

            if (n.StartsWith("big:"))
            {
                var m = Pages.Menus.FirstOrDefault(x => x.Name == n.Substring(4));
                if (MonoVRC.Menu.Root.gameObject.activeInHierarchy)
                {
                    Shell.BigMenu();
                    later = () => BigPage.Open(m?.Page);
                }
                else
                    BigPage.Open(m?.Page);
                return;
            }

            if (n == "launchpad")
            {
                Shell.Launchpad();
                return;
            }

            if (n.StartsWith("press:"))
            {
                var b = MonoVRC.Menu.Need(n.Substring(6));
                if (b.GetComponent<GameButton>() == null)
                {
                    b.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                    return;
                }

                b.GetComponent<GameButton>().OnPointerClick(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current));
                return;
            }

            var me = People.Local;
            switch (n)
            {
                case "photo":
                    Backgrounds.Again();
                    Backgrounds.Choose(Backgrounds.Quick, "test.png");
                    return;
                case "nophoto":
                    Backgrounds.Choose(Backgrounds.Quick, "");
                    return;
                case "bigphoto":
                    Backgrounds.Again();
                    Backgrounds.Choose(Backgrounds.Big, "test.png");
                    return;
                case "nobigphoto":
                    Backgrounds.Choose(Backgrounds.Big, "");
                    return;
                case "paint":
                    Dye.Apply("00c8ff", "2a1a6a");
                    return;
                case "unpaint":
                    Dye.Apply(Palette.UsualMain, Palette.UsualSecond);
                    return;
                case "fly":
                    Moves.Fly(true);
                    MelonLogger.Msg("[Show] flying " + Moves.Flying + ", gravity " + me.GetGravityStrength() + ", at " + me.GetPosition().ToString());
                    return;
                case "land":
                    Moves.Fly(false);
                    MelonLogger.Msg("[Show] flying " + Moves.Flying + ", gravity " + me.GetGravityStrength() + ", at " + me.GetPosition().ToString());
                    return;
                case "third":
                    Moves.Third(!Moves.Behind);
                    return;
                case "fast":
                    Moves.Speed = Moves.Speed == 1 ? 2 : 1;
                    MelonLogger.Msg("[Show] walking was " + me.GetWalkSpeed());
                    return;
            }

            var e = Pages.Menus.FirstOrDefault(x => x.Name == n);
            MonoVRC.Menu.Jump(e?.Page ?? (n == "Players" ? Pages.Players : n == "Colors" ? Pages.Colors : null));
        }

        static void State(string n)
        {
            var c0 = MonoVRC.Menu.Root.GetComponent<UiPages>();
            var now = c0.field_Private_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
            MelonLogger.Msg("[Show] " + n + ": index " + c0.field_Private_Int32_0 + ", page " + (now == null ? "none" : now.gameObject.name + " (" + now.field_Public_String_0
                + ") " + now.field_Public_Boolean_0 + now.field_Public_Boolean_1 + now.field_Public_Boolean_2 + " " + now.field_Private_Boolean_0 + now.field_Private_Boolean_1 + now.field_Private_Boolean_2 + now.field_Private_Boolean_3
                + " stack " + (now.field_Private_List_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0 == null ? -1 : now.field_Private_List_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0.Count)));
            if (at == 0)
            {
                foreach (var t in MonoVRC.Menu.Root.GetComponentsInChildren<UiTab>(true))
                    MelonLogger.Msg("[Show] tab " + t.gameObject.name + " = " + t._controlName);
                foreach (var x in c0.field_Public_Il2CppReferenceArray_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0)
                    MelonLogger.Msg("[Show] page " + (x == null ? "null" : x.gameObject.name + " = " + x.field_Public_String_0));
            }

            var pages = MonoVRC.Menu.Need("CanvasGroup/Container/Window/QMParent");
            for (int i = 0; i < pages.childCount; i++)
            {
                var k = pages.GetChild(i);
                if (!k.gameObject.activeSelf)
                    continue;
                var c = k.GetComponent<Canvas>();
                var g = k.GetComponent<CanvasGroup>();
                var r = k.GetComponent<RectTransform>();
                MelonLogger.Msg("[Show] " + n + ": " + k.gameObject.name + " canvas " + (c == null ? "-" : c.enabled + "/" + c.overrideSorting + "/" + c.sortingOrder)
                    + " group " + (g == null ? "-" : g.alpha + "/" + g.interactable) + " at " + r.anchoredPosition.ToString() + " size " + r.rect.size.ToString()
                    + " z " + r.localPosition.z + " children " + k.childCount);
            }
        }
    }
}
