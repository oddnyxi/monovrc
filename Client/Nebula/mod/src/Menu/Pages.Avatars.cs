// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using UnityEngine;
using VRC.Core;
using VRC.SDKBase;

namespace NebulaLoader
{
    static partial class Pages
    {
        static void ListAvatars(Page page)
        {
            page.Clear();
            page.Header("Wear");
            page.Button("Wear copied ID", "Copy an avatar ID or link first", "shirt", () =>
            {
                var id = Text.AvatarId(Clip);
                if (id == null)
                    Toast.Say("Copy an avatar ID first. It looks like avtr_ and a long code");
                else
                    Wear(id);
            });
            page.Button(
                "Copy my ID", "Copies the ID of what you're wearing", "copy",
                () => Copy(NebulaLoader.People.Me == null ? "" : NebulaLoader.People.Me.Avatar, "avatar ID"));
            page.Button("Keep mine", "Adds the avatar you're wearing to this list", "star", () =>
            {
                var me = NebulaLoader.People.Me;
                if (me == null || Text.AvatarId(me.Avatar) == null)
                {
                    Toast.Say("Load into a world first");
                    return;
                }

                var a = me.Game.prop_ApiAvatar_0;
                Settings.KeepAvatar(me.Avatar, a == null ? "" : a.name);
                Menu.Show(Avatars);
            });
            var kept = Settings.Avatars();
            page.Header(kept.Count == 0 ? "Avatars you keep appear here" : "Kept");
            foreach (var k in kept)
            {
                var id = k.Key;
                var name = k.Value;
                page.Button(name, "Wear " + name, "shirt", () => Wear(id));
            }

            if (kept.Count > 0)
            {
                page.Header("Tidy up");
                page.Button("Remove copied ID", "Takes the avatar whose ID you copied off this list", "stop", () =>
                {
                    var id = Text.AvatarId(Clip);
                    if (id == null)
                        Toast.Say("Copy the avatar's ID first");
                    else
                    {
                        Settings.DropAvatar(id);
                        Menu.Show(Avatars);
                    }
                });
            }
        }

        internal static void Wear(string id)
        {
            var ui = GameObject.Find("UserInterface");
            var t = ui == null ? null : ui.transform.Find("MenuContent/Screens/Avatar");
            var page = t == null ? null : t.GetComponent<AvatarPage>();
            if (page == null)
                throw new MissingMemberException("the avatar page isn't there");
            page.field_Public_MonoBehaviourPublicSiGaRuGaAcRu4StAvObUnique_0.field_Internal_ApiAvatar_0 = new ApiAvatar
            {
                id = id
            };
            page.ChangeToSelectedAvatar();
            Toast.Say("Changing avatar");
        }
    }
}
