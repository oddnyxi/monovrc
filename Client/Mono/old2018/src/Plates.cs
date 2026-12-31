// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Mono2018
{
    static class Plates
    {
        sealed class Tag
        {
            internal Person Who;
            internal Transform Root, Ring, Low;
            internal Text Line, Name, Drop, Rank;
            internal Image Star;
            internal Image[] Lit;
            internal Font Was;
            internal Color Shown;
        }

        static readonly List<Tag> tags = new List<Tag>();
        static float next;

        internal static int Count { get { return tags.Count(x => x.Root != null); } }

        internal static bool Seen { get { return tags.Any(x => x.Root != null && x.Root.gameObject.activeInHierarchy); } }

        internal static void Tick()
        {
            if (!Kit.Built)
                return;
            foreach (var t in tags)
                if (t.Root != null && t.Who.Here)
                    Turn(t);
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + .25f;
            for (int i = tags.Count - 1; i >= 0; i--)
                if (tags[i].Root == null || !tags[i].Who.Here || !Settings.Tags.Value)
                {
                    Remove(tags[i]);
                    tags.RemoveAt(i);
                }

            if (!Settings.Tags.Value)
                return;
            foreach (var p in People.All)
                if (!p.Me && p.Here && p.Game.vrcPlayer.namePlate != null && tags.All(x => x.Who != p))
                    tags.Add(Make(p));
            foreach (var t in tags)
                Write(t);
        }

        static Tag Make(Person p)
        {
            var plate = p.Game.vrcPlayer.namePlate;
            var canvas = plate.transform.parent;
            var t = new Tag { Who = p, Name = plate.mainText, Drop = plate.dropShadow, Shown = p.Rank };
            var root = Kit.Empty(canvas, "MONO", 0, 0, 10, 10);
            root.SetAsFirstSibling();
            t.Root = root;
            Kit.Box(root, "UI_RoundedBox_Bifrost", 0, 0, 908, 160, Shade());

            var moon = Kit.Empty(root, "Sign", -575, 0, 10, 10);
            Kit.Icon(moon, "Icon_UserStatusDot", 0, 0, 236, new Color(.03f, .03f, .06f));
            Kit.Moon(moon, 0, 0, .6f);
            t.Ring = Kit.Dots(moon, 0, 0, 126, 15, 11, Color.white);
            t.Lit = t.Ring.GetComponentsInChildren<Image>();

            t.Low = Kit.Empty(root, "Line", 0, -140, 10, 10);
            Kit.Box(t.Low, "UI_RoundedBox_Bifrost", 0, 0, 700, 88, Shade());
            t.Line = Kit.Words(t.Low, "", 0, 0, 660, 80, 54);
            t.Star = Kit.Icon(t.Low, "FavoriteStar-yellow-outline-512", -400, 0, 84, Color.white);

            foreach (var g in root.GetComponentsInChildren<Graphic>(true))
                g.material = null;
            Paint.Add(root);

            t.Was = t.Name.font;
            t.Name.font = t.Line.font;
            t.Drop.enabled = false;
            var rank = canvas.Find("Panel - Badges/TrustRankText");
            if (rank != null)
            {
                t.Rank = rank.GetComponent<Text>();
                foreach (var x in rank.GetComponentsInChildren<Text>(true))
                    x.enabled = false;
            }

            p.Game.vrcPlayer.SetNamePlateColor(p.Rank);
            return t;
        }

        static Color Shade()
        {
            return new Color(.03f, .03f, .07f, .92f);
        }

        static void Write(Tag t)
        {
            var g = t.Who.Game.vrcPlayer;
            bool seen = g.namePlate.gameObject.activeInHierarchy && g.namePlate.FJGEDCNFMDF.enabled;
            if (t.Root.gameObject.activeSelf != seen)
                t.Root.gameObject.SetActive(seen);
            int far = t.Who.Away();
            t.Low.gameObject.SetActive(far < 20);
            t.Who.Rank = VRCPlayer.GetColorForSocialRank(t.Who.User);
            if (t.Shown != t.Who.Rank)
                g.SetNamePlateColor(t.Shown = t.Who.Rank);
            t.Star.enabled = t.Who.Friend;
            t.Line.text = "<color=#" + ColorUtility.ToHtmlStringRGB(Color.Lerp(t.Who.Rank, Color.white, .25f)) + ">" + g.GetFriendlyDetailedNameForSocialRank(t.Who.User) + "</color>   "
                + far + " m   " + g.GCFGNKEEHHG + " ms";
        }

        static void Turn(Tag t)
        {
            bool talks = t.Who.Talking;
            if (Settings.Moving.Value && t.Who.Away() < 12)
                t.Ring.Rotate(0, 0, (talks ? -170 : -18) * Time.unscaledDeltaTime);
            var c = talks ? Color.white : Paint.Main;
            c.a = talks ? 1 : .75f;
            if (t.Lit[0].color != c)
                foreach (var i in t.Lit)
                    i.color = c;
        }

        static void Remove(Tag t)
        {
            if (t.Root != null)
                Object.Destroy(t.Root.gameObject);
            if (t.Name != null)
                t.Name.font = t.Was;
            if (t.Drop != null)
                t.Drop.enabled = true;
            if (t.Rank != null)
                foreach (var x in t.Rank.GetComponentsInChildren<Text>(true))
                    x.enabled = true;
            if (t.Who.Here)
                t.Who.Game.vrcPlayer.RestoreNamePlateColor();
        }
    }
}
