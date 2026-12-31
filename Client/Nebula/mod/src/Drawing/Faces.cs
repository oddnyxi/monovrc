// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

namespace NebulaLoader
{
    static class Faces
    {
        const int Size = 128;

        sealed class Face
        {
            internal Sprite S;
            internal bool Asked;
        }

        static readonly Dictionary<string, Face> all = new Dictionary<string, Face>();

        internal static Sprite Of(string link)
        {
            if (string.IsNullOrEmpty(link))
                return null;
            Face f;
            if (!all.TryGetValue(link, out f))
                all[link] = f = new Face();
            if (f.S != null || f.Asked)
                return f.S;
            f.Asked = true;
            Web.Picture(link, b =>
            {
                var t = Open(b);
                if (t == null)
                    return;
                try
                {
                    f.S = Theme.Picture(Paint.Round(t.GetPixels32(), t.width, t.height, Size), Size, Size);
                    f.S.name = "Nebula face";
                }
                finally
                {
                    UnityEngine.Object.Destroy(t);
                }
            });
            return null;
        }

        static Texture2D Open(byte[] b)
        {
            if (b == null || b.Length < 32)
                return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (ImageConversion.LoadImage(t, b) && t.width >= 8 && t.height >= 8)
            {
                t.wrapMode = TextureWrapMode.Clamp;
                return t;
            }

            UnityEngine.Object.Destroy(t);
            return null;
        }
    }
}
