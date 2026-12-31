// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace Mono2025
{
    static class Tree
    {
        static readonly bool on = Environment.GetCommandLineArgs().Contains("--mono-tree");
        static float when;

        internal static void Tick()
        {
            if (!on || Time.unscaledTime < when)
                return;
            when = Time.unscaledTime + 5;
            var ui = GameObject.Find("UserInterface");
            if (ui == null)
                return;
            for (int i = 0; i < ui.transform.childCount; i++)
            {
                var k = ui.transform.GetChild(i);
                var b = new StringBuilder();
                Write(k, 0, b);
                File.WriteAllText(Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory,
                    "tree-" + string.Concat(k.name.Where(char.IsLetterOrDigit)) + ".txt"), b.ToString());
            }
        }

        static string Hex(Color c) => ((int)(c.r * 255)).ToString("x2") + ((int)(c.g * 255)).ToString("x2") + ((int)(c.b * 255)).ToString("x2") + ((int)(c.a * 255)).ToString("x2");

        static void Write(Transform t, int deep, StringBuilder b)
        {
            var o = t.gameObject;
            b.Append(' ', deep).Append(o.activeSelf ? "" : "(off) ").Append(t.name);
            var r = t.TryCast<RectTransform>();
            if (r != null)
                b.Append(" [").Append(r.anchoredPosition.x.ToString("0")).Append(',').Append(r.anchoredPosition.y.ToString("0"))
                    .Append(' ').Append(r.rect.width.ToString("0")).Append('x').Append(r.rect.height.ToString("0")).Append(']');
            foreach (var c in o.GetComponents<Component>())
            {
                if (c == null)
                    continue;
                var n = c.GetIl2CppType().Name;
                if (n == "RectTransform" || n == "Transform" || n == "CanvasRenderer")
                    continue;
                b.Append(" <").Append(n.Any(x => x > 126) ? Named(c) : n);
                var i = c.TryCast<Image>();
                if (i != null)
                    b.Append(' ').Append(i.sprite == null ? "-" : i.sprite.name).Append(i.overrideSprite != null && i.overrideSprite != i.sprite ? "/" + i.overrideSprite.name : "")
                        .Append(' ').Append(Hex(i.color)).Append(i.enabled ? "" : " off");
                var x2 = c.TryCast<Il2CppTMPro.TMP_Text>();
                if (x2 != null)
                    b.Append(" \"").Append((x2.text ?? "").Replace("\n", "\\n")).Append("\" ").Append(x2.fontSize.ToString("0")).Append(' ').Append(Hex(x2.color));
                b.Append('>');
            }

            b.Append('\n');
            for (int i = 0; i < t.childCount && deep < 24; i++)
                Write(t.GetChild(i), deep + 1, b);
        }

        static string Named(Component c)
        {
            names ??= typeof(Il2Cpp.PhotonPeer1PublicObInCoInOb2ByInPrCoUnique).Assembly.GetTypes().Concat(AppDomain.CurrentDomain.GetAssemblies()
                    .Where(a => a.GetName().Name.StartsWith("Il2CppVRC")).SelectMany(a => a.GetTypes()))
                .Select(t => (t, a: (Il2CppInterop.Common.Attributes.ObfuscatedNameAttribute)Attribute.GetCustomAttribute(t, typeof(Il2CppInterop.Common.Attributes.ObfuscatedNameAttribute))))
                .Where(x => x.a != null).GroupBy(x => x.a.ObfuscatedName).ToDictionary(g => g.Key, g => g.First().t.FullName);
            var n = c.GetIl2CppType().FullName;
            return names.TryGetValue(n, out var v) || names.TryGetValue("." + n, out v) || names.TryGetValue("Il2Cpp." + n, out v) ? v : "?";
        }

        static System.Collections.Generic.Dictionary<string, string> names;
    }
}
