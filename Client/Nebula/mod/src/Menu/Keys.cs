// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace NebulaLoader
{
    sealed class Field
    {
        internal string Value = "", Hint = "";
        internal bool Secret;
        internal int Max = 64;
        internal float Wide;
        internal RectTransform Box;
        internal OldText T;
        internal Image Ring;
        internal Action<string> Changed;
        internal Action Enter;
        internal Field Next;
        internal string Shown;
    }

    static class Keys
    {
        internal static Field Now;
        static RectTransform board;
        static bool shift, marks;
        static bool still;

        internal static bool Vr
        {
            get
            {
                try
                {
                    return UnityEngine.XR.XRSettings.isDeviceActive;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        internal static Field Make(
            Transform to, float x, float y, float w, float h, string hint, string value, Action<string> changed,
            Action enter, int max = 64, bool secret = false, string icon = null, float round = 10)
        {
            var f = new Field
            {
                Value = value ?? "",
                Hint = hint,
                Changed = changed,
                Enter = enter,
                Max = max,
                Secret = secret
            };
            float left = icon == null ? 20 : 56;
            f.Wide = w - left - 20;
            var r = f.Box = Ui.Press(to, "Type here", x, y, w, h, () => Focus(f), round);
            if (icon != null)
                Ui.Icon(r, icon, 18, h / 2 - 12, 24, Ui.Dim);
            f.T = Ui.Words(r, "", left, 0, f.Wide, h, 22, Ui.Bright);
            f.Ring = Ui.Ring(r, w, h, round, Ui.Edge2, 4);
            Show(f);
            return f;
        }

        internal static void Focus(Field f)
        {
            if (Now == f)
                return;
            Drop();
            Now = f;
            f.Ring.color = Ui.Bright;
            Hold(true);
            if (Vr)
                Board(f);
            Show(f);
        }

        internal static void Drop()
        {
            var f = Now;
            if (f == null)
                return;
            Now = null;
            Hold(false);
            if (board != null)
                UnityEngine.Object.Destroy(board.gameObject);
            board = null;
            if (f.Ring != null)
            {
                f.Ring.color = Ui.Edge2;
                Show(f);
            }
        }

        static void Hold(bool on)
        {
            if (still == on)
                return;
            still = on;
            var me = People.Local;
            if (me != null)
                me.Immobilize(on || Extras.Frozen);
        }

        internal static void Tick()
        {
            var f = Now;
            if (f == null)
                return;
            if (f.Box == null || !f.Box.gameObject.activeInHierarchy)
            {
                Drop();
                return;
            }

            var typed = Input.inputString ?? "";
            if (
                (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.V))
            {
                typed = "";
                Put(f, Text.OneLine(GUIUtility.systemCopyBuffer ?? "", 400));
            }

            if (Input.GetKeyDown(KeyCode.Tab) && f.Next != null)
            {
                Focus(f.Next);
                return;
            }

            foreach (var c in typed)
            {
                if (c == '\b')
                    Back(f);
                else if (c == '\n' || c == '\r')
                {
                    Enter(f);
                    break;
                }
                else if (!char.IsControl(c))
                    Put(f, c.ToString());
            }

            if (typed != "")
                Input.ResetInputAxes();
            if (Now != null)
                Show(Now);
        }

        static void Put(Field f, string s)
        {
            if (s == "")
                return;
            var v = f.Value + s;
            if (v.Length > f.Max)
                v = v.Substring(0, f.Max);
            if (v == f.Value)
                return;
            f.Value = v;
            Show(f);
            if (f.Changed != null)
                f.Changed(v);
        }

        static void Back(Field f)
        {
            if (f.Value == "")
                return;
            int n = f.Value.Length - 1;
            if (n > 0 && char.IsLowSurrogate(f.Value[n]))
                n--;
            f.Value = f.Value.Substring(0, n);
            Show(f);
            if (f.Changed != null)
                f.Changed(f.Value);
        }

        static void Enter(Field f)
        {
            if (f.Next != null && f.Next.Value == "")
                Focus(f.Next);
            else
            {
                Drop();
                if (f.Enter != null)
                    Menu.Guard(f.Hint, f.Enter);
            }
        }

        static void Show(Field f)
        {
            bool on = Now == f, none = f.Value == "" && !on;
            var s = none
                ? f.Hint
                : (f.Secret ? new string ('\u2022', f.Value.Length) : f.Value)
                + (on && Time.unscaledTime % 1 < .55f ? "|" : "");
            if (s == f.Shown || f.T == null)
                return;
            f.Shown = s;
            f.T.color = none ? Ui.Dim : Ui.Bright;
            f.T.text = s;
            for (int i = 0; i < 200 && s.Length > 4 && f.T.preferredWidth > f.Wide; i++)
            {
                s = s.Substring(Math.Max(1, s.Length / 24));
                f.T.text = "\u2026" + s;
            }
        }

        static readonly string[] letters = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" };

        static readonly string[] others =
        {
            "1234567890",
            "!@#$%&*()?",
            "-_=+:;/'\"",
            ".,~<>[]"
        };

        static void Board(Field f)
        {
            Transform top = f.Box;
            while (
                top.parent != null
                    && !top.gameObject.name.StartsWith(Ui.Mark + "Main")
                    && !top.gameObject.name.StartsWith(Ui.Mark + "Sheet"))
                top = top.parent;
            int layer = Ui.Layer;
            Ui.Layer = f.Box.gameObject.layer;
            float deep = 0;
            for (Transform t = f.Box; t != top; t = t.parent)
                deep -= t.GetComponent<RectTransform>().anchoredPosition.y;
            if (board != null)
                UnityEngine.Object.Destroy(board.gameObject);
            const float key = 72, gap = 8, w = 10 * key + 9 * gap + 48;
            const float h = 5 * key + 4 * gap + 48;
            var size = top.GetComponent<RectTransform>().sizeDelta;
            board = Ui.Box(top, "Keyboard", (size.x - w) / 2, At(size.y, deep, f.Box.sizeDelta.y, h), w, h);
            board.SetAsLastSibling();
            Ui.Fill(board, 16, Ui.Bar, false, true);
            Ui.Ring(board, w, h, 16, Ui.Edge2);
            var rows = marks ? others : letters;
            for (int j = 0; j < 4; j++)
            {
                float x = 24 + (10 - rows[j].Length) * (key + gap) / 2;
                foreach (var c in rows[j])
                {
                    var k = shift && !marks ? c.ToString().ToUpperInvariant() : c.ToString();
                    Key(k, x, 24 + j * (key + gap), key, () =>
                    {
                        Put(f, k);
                        if (shift)
                        {
                            shift = false;
                            Board(f);
                        }
                    });
                    x += key + gap;
                }
            }

            float y = 24 + 4 * (key + gap);
            Key("Shift", 24, y, 112, () =>
            {
                shift = !shift;
                marks = false;
                Board(f);
            });
            Key(marks ? "abc" : "#+=", 144, y, 92, () =>
            {
                marks = !marks;
                Board(f);
            });
            Key("Space", 244, y, w - 244 - 24 - 112 - 112 - 2 * gap, () => Put(f, " "));
            Key("Delete", w - 24 - 232, y, 112, () => Back(f));
            Key("Done", w - 24 - 112, y, 112, () => Enter(f));
            Ui.Layer = layer;
        }

        static float At(float all, float deep, float field, float h)
        {
            float y = deep + field + 14;
            return y + h < all - 4 ? y : deep - h - 14;
        }

        static void Key(string s, float x, float y, float w, Action act)
        {
            var r = Ui.Press(board, "Key", x, y, w, 72, act);
            Ui.Words(r, s, 0, 0, w, 72, s.Length > 1 ? 20 : 28, Ui.Bright, TextAnchor.MiddleCenter, true);
        }
    }
}
