// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppTMPro;
using Il2CppVRC.UI.Core.Styles;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

namespace MonoVRC
{
    sealed class Kit
    {
        internal const float RowH = 92, Step = 96, FoldH = 64;

        internal readonly float X, W;
        Transform shelf;
        GameObject toggle, slider, fold, line, press;

        internal Kit(float x, float w)
        {
            X = x;
            W = w;
        }

        internal void Take(Transform keep, Transform toggleRow, Transform sliderRow, Transform foldRow, Transform button)
        {
            var o = new GameObject(Art.Mark + "Parts");
            o.SetActive(false);
            o.transform.SetParent(keep, false);
            shelf = o.transform;
            toggle = Copy(toggleRow, "Switch");
            slider = Copy(sliderRow, "Slider");
            fold = Copy(foldRow, "Fold");
            line = Copy(toggleRow.parent.Find("Separator"), "Line");
            foreach (var o2 in new[] { toggle, line })
                foreach (var s in o2.GetComponents<StyleElement>())
                    UnityEngine.Object.DestroyImmediate(s);
            press = button == null ? null : Copy(button, "Press");
        }

        internal GameObject Copy(Transform from, string name)
        {
            if (from == null)
                throw new MissingMemberException("the game's settings have no " + name);
            var o = UnityEngine.Object.Instantiate(from.gameObject, shelf);
            o.name = name;
            Strip(o);
            o.SetActive(true);
            return o;
        }

        internal static void Strip(GameObject o)
        {
            for (int round = 0; round < 2; round++)
                foreach (var m in o.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (m == null || m.TryCast<Graphic>() != null || m.TryCast<Selectable>() != null
                        || m.TryCast<LayoutGroup>() != null || m.TryCast<LayoutElement>() != null
                        || m.TryCast<ContentSizeFitter>() != null || m.TryCast<StyleElement>() != null
                        || m.TryCast<UnityEngine.EventSystems.BaseRaycaster>() != null
                        || m.TryCast<Mask>() != null || m.TryCast<RectMask2D>() != null
                        || m.TryCast<TMP_SubMeshUI>() != null)
                        continue;
                    UnityEngine.Object.DestroyImmediate(m);
                }
        }

        RectTransform Add(GameObject part, Transform to, string name, float x, float y, float w, float h)
        {
            var o = UnityEngine.Object.Instantiate(part, to);
            o.name = name;
            foreach (var t in o.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = Art.Layer;
            var r = o.GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        internal static void Word(Transform t, string s)
        {
            var m = t == null ? null : t.GetComponent<TextMeshProUGUI>();
            if (m == null)
                throw new MissingMemberException("a part of the game's settings has no text");
            m.richText = true;
            m.text = s;
            m.enableWordWrapping = false;
        }

        static void Name(RectTransform row, string s, float w)
        {
            var side = row.Find("LeftItemContainer");
            var l = side.GetComponent<LayoutGroup>();
            if (l != null)
                UnityEngine.Object.DestroyImmediate(l);
            var t = side.Find("Title").GetComponent<RectTransform>();
            t.SetParent(row, false);
            t.anchorMin = t.anchorMax = t.pivot = new Vector2(0, 1);
            t.anchoredPosition = new Vector2(32, 0);
            t.sizeDelta = new Vector2(w, RowH);
            Word(t, s);
            var m = t.GetComponent<TextMeshProUGUI>();
            m.alignment = TextAlignmentOptions.Left;
            m.margin = Vector4.zero;
        }

        internal RectTransform Panel(Transform to, float y)
        {
            var r = Art.Box(to, "Panel", X, y, W, RowH);
            Art.Fill(r, 12, Art.Card);
            return r;
        }

        internal void Line(Transform to, float y)
        {
            Add(line, to, "Line", X, y, W, 4);
        }

        internal void Fold(Transform to, float y, string what, bool open, Action act)
        {
            var r = Add(fold, to, "Fold " + what, 0, y, X + W, FoldH);
            var label = r.Find("Label");
            foreach (var s in label.GetComponents<StyleElement>())
                UnityEngine.Object.DestroyImmediate(s);
            Word(label, what);
            label.GetComponent<TextMeshProUGUI>().color = Art.Accent;
            r.Find("Arrow").localEulerAngles = new Vector3(0, 0, open ? 0 : 180);
            var t = r.GetComponentInChildren<Toggle>(true);
            Quiet(t);
            t.SetIsOnWithoutNotify(open);
            t.onValueChanged.AddListener(new Action<bool>(v => act()));
        }

        internal static void Hover(Selectable s, float w, float h)
        {
            var r = Art.Box(s.transform, "Hover", 0, 0, w, h);
            r.SetAsFirstSibling();
            s.targetGraphic = Art.Fill(r, 12, Art.Hex(Spec.Over));
            s.transition = Selectable.Transition.ColorTint;
            var c = s.colors;
            c.normalColor = c.selectedColor = c.disabledColor = new Color(1, 1, 1, 0);
            c.highlightedColor = c.pressedColor = Color.white;
            c.colorMultiplier = 1;
            s.colors = c;
        }

        static void Quiet(Toggle t)
        {
            var g = t.TryCast<Il2Cpp.TogglePublicIMoveHandlerIEventSystemHandlerIPointerDownHandlerIPointerUpHandlerIPointerEnterHandlerIPointerExitHandlerISelectHandlerIDeselectHandlerSt_cBo_sObToBoObStGaUnique>();
            if (g != null)
                g._sendAnalytics = false;
            t.group = null;
            t.onValueChanged = new Toggle.ToggleEvent();
        }

        sealed class Knob
        {
            internal Toggle T;
            internal CanvasGroup On, Off;
            internal RectTransform Handle;
            internal Func<bool> Get;
            internal float At, Next;
        }

        static readonly List<Knob> knobs = new List<Knob>();

        internal void Switch(Transform to, float y, string what, Func<bool> get, Action<bool> set)
        {
            var r = Add(toggle, to, "Switch " + what, X, y, W, RowH);
            Name(r, what, W - 220);
            var c = r.Find("RightItemContainer/Cell_MM_OnOffSwitch");
            var k = new Knob
            {
                T = r.GetComponent<Toggle>(), Get = get, At = get() ? 1 : 0,
                On = c.Find("On_Container").GetComponent<CanvasGroup>(),
                Off = c.Find("Off_Container").GetComponent<CanvasGroup>(),
                Handle = c.Find("Handle").GetComponent<RectTransform>()
            };
            Quiet(k.T);
            Hover(k.T, W, RowH);
            k.Handle.anchorMin = k.Handle.anchorMax = k.Handle.pivot = new Vector2(.5f, .5f);
            k.T.interactable = true;
            var g = r.GetComponent<CanvasGroup>();
            if (g != null)
                g.alpha = 1;
            k.T.SetIsOnWithoutNotify(k.At > 0);
            k.T.onValueChanged.AddListener(new Action<bool>(v => Menu.Guard(what, () => set(v))));
            Draw(k);
            knobs.Add(k);
        }

        static void Draw(Knob k)
        {
            float s = Mathf.SmoothStep(0, 1, k.At);
            k.On.alpha = s;
            k.Off.alpha = 1 - s;
            k.Handle.anchoredPosition = new Vector2(Mathf.Lerp(-30, 30, s), 0);
        }

        internal static void Tick()
        {
            Follow();
            for (int i = knobs.Count - 1; i >= 0; i--)
            {
                var k = knobs[i];
                if (k.T == null)
                {
                    knobs.RemoveAt(i);
                    continue;
                }

                if (Time.unscaledTime > k.Next)
                {
                    k.Next = Time.unscaledTime + .25f;
                    bool now = k.Get();
                    if (k.T.isOn != now)
                        k.T.SetIsOnWithoutNotify(now);
                }

                float to = k.T.isOn ? 1 : 0;
                if (k.At == to)
                    continue;
                k.At = Mathf.MoveTowards(k.At, to, Time.unscaledDeltaTime * 8);
                Draw(k);
            }
        }

        sealed class Track
        {
            internal Slider S;
            internal Transform N;
            internal Func<float> Now;
            internal Func<float, string> Say;
            internal float Was;
        }

        static readonly List<Track> tracks = new List<Track>();
        static float follow;

        static void Follow()
        {
            if (Time.unscaledTime < follow)
                return;
            follow = Time.unscaledTime + .3f;
            for (int i = tracks.Count - 1; i >= 0; i--)
            {
                var t = tracks[i];
                if (t.S == null)
                {
                    tracks.RemoveAt(i);
                    continue;
                }

                float now = t.Now();
                if (now == t.Was)
                    continue;
                t.Was = now;
                t.S.SetValueWithoutNotify(now);
                Word(t.N, t.Say(now));
            }
        }

        internal void Slide(
            Transform to, float y, string what, float min, float max, Func<float> now, Func<float, string> say,
            Action<float> set)
        {
            var r = Add(slider, to, "Slider " + what, X, y, W, RowH);
            Name(r, what, 300);
            var side = r.Find("RightItemContainer");
            for (int i = 0; i < side.childCount; i++)
            {
                var k = side.GetChild(i);
                k.gameObject.SetActive(k.name == "Slider" || k.name == "Text_MM_H3");
            }

            var n = side.Find("Text_MM_H3");
            Word(n, say(now()));
            foreach (var g in side.GetComponentsInChildren<CanvasGroup>(true))
                g.alpha = 1;
            var s = side.Find("Slider").GetComponentInChildren<Slider>(true);
            s.onValueChanged = new Slider.SliderEvent();
            s.interactable = true;
            s.wholeNumbers = false;
            s.minValue = min;
            s.maxValue = max;
            s.SetValueWithoutNotify(now());
            var track = new Track { S = s, N = n, Now = now, Say = say, Was = now() };
            tracks.Add(track);
            s.onValueChanged.AddListener(new Action<float>(v =>
            {
                Menu.Guard(what, () => set(v));
                track.Was = now();
                Word(n, say(v));
            }));
        }

        internal RectTransform Press(Transform to, float x, float y, float w, float h, string what, string icon, Action act,
            Color? tint = null, bool opens = false)
        {
            if (press == null)
                return null;
            var r = Add(press, to, "Press " + what, x, y, w, h);
            var row = r.GetComponent<LayoutGroup>();
            if (row != null)
                UnityEngine.Object.DestroyImmediate(row);
            Art.Stretch(r.Find("Background").GetComponent<RectTransform>());
            r.Find("Icon").gameObject.SetActive(false);
            var t = r.Find("Text_MM_H3").GetComponent<RectTransform>();
            Word(t, what);
            var m = t.GetComponent<TextMeshProUGUI>();
            t.anchorMin = Vector2.zero;
            t.anchorMax = Vector2.one;
            t.offsetMin = new Vector2(icon == null ? 16 : 84, 4);
            t.offsetMax = new Vector2(opens ? -44 : -16, -4);
            m.alignment = icon == null ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
            m.enableAutoSizing = true;
            m.fontSizeMin = 16;
            m.fontSizeMax = 28;
            if (icon != null)
                Art.Picture(r, icon, 24, (h - 44) / 2, 44, tint ?? Art.Accent);
            if (opens)
                Art.Picture(r, "corner", w - 34, 14, 16, Art.Accent);
            var b = r.GetComponent<GameButton>();
            b._sendAnalytics = false;
            b.interactable = true;
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(new Action(() => Menu.Guard(what, act)));
            return r;
        }
    }
}
