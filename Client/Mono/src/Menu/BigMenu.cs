// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace MonoVRC
{
    static class BigMenu
    {
        const string Tabs = "Backdrop/Header/Tabs/ViewPort/Content/";
        internal const float Width = 1526, Height = 1024;

        sealed class Tab
        {
            internal string[] Pages;
            internal Image Face;
            internal OldText Word;
        }

        static readonly string[][] tabPages =
        {
            new[] { "WorldsPageTab", "Worlds", "WorldInfo", "Playlists" }, new[] { "AvatarPageTab", "Avatar" },
            new[] { "SocialPageTab", "Social", "UserInfo" }, new[] { "SettingsPageTab", "Settings" },
            new[] { "SafetyPageTab", "Settings_Safety" }, new[] { "GalleryTab", "Gallery", "ImageDetails" },
            new[] { "VRC+PageTab", "VRC+" }
        };

        static readonly List<Tab> tabs = new List<Tab>();
        static Transform root;
        static GameObject back;
        static bool ready, sides;
        static float next;

        internal static Transform Need(string path)
        {
            var t = root.Find(path);
            if (t == null)
                throw new MissingMemberException("not in the big menu: " + path);
            return t;
        }

        internal static void Tick()
        {
            BigPage.Tick();
            LocalPortal.Tick();
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + (ready ? .1f : .25f);
            if (!ready)
            {
                var ui = GameObject.Find("UserInterface");
                root = ui == null ? null : ui.transform.Find("MenuContent");
                if (root == null)
                    return;
                ready = true;
                if (Settings.BigLook.Value)
                    Setup(ui.transform);
                return;
            }

            if (root == null || !Settings.BigLook.Value)
                return;
            if (!sides && Menu.Ready)
            {
                sides = true;
                Layered(() =>
                {
                    Loader.Try("Buttons beside the big menu", Sides);
                    Loader.Try("MONO tab", () => BigPage.Build(root));
                });
            }

            foreach (var s in said)
                if (s.Until > 0 && Time.unscaledTime > s.Until)
                {
                    s.Until = 0;
                    s.Word.text = s.Was;
                }

            ColorTabs();
            foreach (var c in columns)
                Reach(c);
            bool behind = !SigningIn();
            SignIn.Tick(!behind);
            if (back != null && back.activeSelf != behind)
                back.SetActive(behind);
        }

        static void Layered(Action a)
        {
            int layer = Art.Layer;
            Art.Layer = root.gameObject.layer;
            try
            {
                a();
            }
            finally
            {
                Art.Layer = layer;
            }
        }

        static void Setup(Transform ui)
        {
            foreach (var t in root.GetComponentsInChildren<OldText>(true))
                if (t.font != null && t.font.name == "NotoSans-Regular")
                {
                    Theme.Plain = t.font;
                    break;
                }

            Layered(() =>
            {
                Loader.Try("Loading screen", () => Loading.Build(ui));
                Loader.Try("Sign-in screen", () => SignIn.Build(root));
                Loader.Try("Big menu", Dress);
            });
            foreach (var part in new[] { "Popups", "Screens", "Backdrop" })
                Theme.Watch(Need(part).gameObject, true);
            MelonLogger.Msg("Big menu and loading screen ready.");
        }

        static bool SigningIn()
        {
            var page = root.Find("Screens/Authentication");
            if (page == null || !page.gameObject.activeInHierarchy)
                return false;
            for (int i = 0; i < page.childCount; i++)
                if (page.GetChild(i).gameObject.activeSelf)
                    return true;
            return false;
        }

        static void Dress()
        {
            var home = Need("Backdrop/Backdrop");
            var pane = Art.Box(home, "Back", 0, 0, Width, Height);
            var under = home.Find("Background");
            pane.SetSiblingIndex(under == null ? 0 : under.GetSiblingIndex() + 1);
            Backgrounds.Put(Backgrounds.Big, pane);
            back = pane.gameObject;

            foreach (var names in tabPages)
            {
                var tab = root.Find(Tabs + names[0]);
                var label = tab == null ? null : tab.Find("Button/Text");
                if (label == null)
                    continue;
                tabs.Add(new Tab
                {
                    Pages = names.Skip(1).ToArray(), Face = tab.GetComponent<Image>(), Word = label.GetComponent<OldText>()
                });
                var b = label.parent.GetComponent<Button>();
                if (b != null)
                    b.onClick.AddListener(new Action(BigPage.Close));
            }
        }

        static bool Shown(string page)
        {
            var t = root.Find("Screens/" + page);
            return t != null && t.gameObject.activeInHierarchy;
        }

        static void ColorTabs()
        {
            if (tabs.Count == 0 || tabs[0].Face == null || !tabs[0].Face.gameObject.activeInHierarchy)
                return;
            bool safety = Shown("Settings_Safety");
            foreach (var t in tabs)
            {
                bool on = !BigPage.Up && t.Pages.Any(Shown) && !(safety && t.Pages[0] == "Settings");
                if (t.Face != null)
                    Theme.Hold(t.Face, on ? Art.Accent : Art.Edge);
                if (t.Word != null)
                    Theme.Hold(t.Word, Art.Accent);
            }
        }

        sealed class Said
        {
            internal TextMeshProUGUI Word;
            internal string Was;
            internal float Until;
        }

        static readonly List<Said> said = new List<Said>();

        static void Sides()
        {
            var a = Side("Avatar", 2);
            Key(a, 0, "Save", () =>
            {
                var v = Chosen();
                if (v == null)
                    return "Pick one first";
                if (Settings.Avatars().Any(k => k.Key == v.id))
                {
                    Settings.DropAvatar(v.id);
                    return "Removed";
                }

                Settings.KeepAvatar(v.id, v.name);
                return "Saved";
            });
            Key(a, 1, "Copy ID", () => Copy(Chosen() == null ? null : Chosen().id));

            var u = Side("UserInfo", 4);
            Key(u, 0, "Teleport to", () =>
            {
                var p = Here();
                if (p == null)
                    return "Not here";
                Pages.ToThem(p);
                return "Done";
            });
            Key(u, 1, "Save\nAvatar", () =>
            {
                var p = Here();
                if (p == null)
                    return "Not here";
                if (Text.AvatarId(p.Avatar) == null)
                    return "Not loaded";
                var v = p.Game.prop_ApiAvatar_0;
                Settings.KeepAvatar(p.Avatar, v == null ? "" : v.name);
                return "Saved";
            });
            Key(u, 2, "Copy\nUser ID", () => Copy(Who()));
            Key(u, 3, "Copy\nAvatar ID", () => Here() == null ? "Not here" : Copy(Here().Avatar));

            var w = Side("WorldInfo", 3);
            Key(w, 2, "Photon\nPortal", () => LocalPortal.DropSelected());
            Key(w, 0, "Copy\nWorld ID", () =>
            {
                var v = Need("Screens/WorldInfo").GetComponent<WorldInfoPage>().field_Private_ApiWorld_0;
                return Copy(v == null ? null : v.id);
            });
            Key(w, 1, "Copy\nInstance ID", () =>
            {
                var v = Need("Screens/WorldInfo").GetComponent<WorldInfoPage>().field_Public_ApiWorldInstance_0;
                return Copy(v == null ? null : v.id);
            });
        }

        static VRC.Core.ApiAvatar Chosen()
        {
            var page = Need("Screens/Avatar").GetComponent<AvatarPage>();
            var show = page.field_Public_MonoBehaviourPublicSiGaRuGaAcRu4StAvObUnique_0;
            var v = show == null ? null : show.field_Internal_ApiAvatar_0;
            return v == null || string.IsNullOrEmpty(v.id) ? null : v;
        }

        static string Who()
        {
            var u = Need("Screens/UserInfo").GetComponent<UserInfoPage>().field_Private_APIUser_0;
            return u == null ? null : u.id;
        }

        static Person Here()
        {
            var id = Who();
            return id == null ? null : People.All.Find(p => p.Here && p.UserId == id);
        }

        static string Copy(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "Nothing yet";
            GUIUtility.systemCopyBuffer = s;
            return "Copied";
        }

        static readonly List<RectTransform> columns = new List<RectTransform>();
        static readonly HashSet<string> closed = new HashSet<string>();

        static void Reach(RectTransform column)
        {
            if (column == null || !column.gameObject.activeInHierarchy)
                return;
            BoxCollider box = null;
            for (var t = column.parent; t != null && box == null; t = t.parent)
                box = t.GetComponent<BoxCollider>();
            if (box == null)
            {
                if (closed.Add(column.parent.name))
                    MelonLogger.Warning("Nothing for the pointer to hit beside the page " + column.parent.name);
                return;
            }

            var at = column.TransformPoint(new Vector3(column.rect.xMin - 10, 0, 0));
            float half = box.center.x - box.transform.InverseTransformPoint(at).x;
            var size = box.size;
            if (size.x / 2 >= half - .5f)
                return;
            size.x = half * 2;
            box.size = size;
        }

        static RectTransform Side(string page, int keys)
        {
            const float w = 230;
            float h = 96 + keys * 102;
            var r = Art.Box(Need("Screens/" + page), "Side", 0, 0, w, h);
            r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
            r.pivot = new Vector2(1, 1);
            r.anchoredPosition = new Vector2(-Width / 2 - 14, 358);
            Art.Pane(r, true);
            columns.Add(r);
            Art.Text(r, Spec.Name, 0, 22, w, 44, 32, Art.Accent, TextAlignmentOptions.Center, true);
            return r;
        }

        static void Key(RectTransform to, int i, string what, Func<string> act)
        {
            var s = new Said { Was = what };
            s.Word = Art.Word(to, what, new Spot(16, 84 + i * 102, 198, 86), () =>
            {
                s.Word.text = act();
                s.Until = Time.unscaledTime + 1.5f;
            }, 26);
            said.Add(s);
        }
    }
}
