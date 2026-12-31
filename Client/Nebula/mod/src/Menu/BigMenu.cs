// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using OldText = UnityEngine.UI.Text;

namespace NebulaLoader
{
    static class BigMenu
    {
        const string Tabs = "Backdrop/Header/Tabs/ViewPort/Content/";
        const float Width = 1526;
        const float Height = 1024;

        sealed class Tab
        {
            internal string[] Pages;
            internal Image Fill;
            internal OldText Word;
            internal bool? On;
        }

        sealed class Visit
        {
            internal string Name, Tab, Page;
            internal Action Open;
            internal int Tries;
            internal float Next;
        }

        static readonly string[][] tabPages =
        {
            new[] { "WorldsPageTab", "Worlds", "WorldInfo", "Playlists" },
            new[] { "AvatarPageTab", "Avatar" },
            new[] { "SocialPageTab", "Social", "UserInfo" },
            new[] { "SettingsPageTab", "Settings" },
            new[] { "SafetyPageTab", "Settings_Safety" },
            new[] { "GalleryTab", "Gallery", "ImageDetails" },
            new[] { "VRC+PageTab", "VRC+" }
        };

        static readonly List<Tab> tabs = new List<Tab>();
        static CanvasGroup group;
        static GameObject back;
        static Visit visit;
        static bool ready;
        static float nextLook;
        internal static Transform Root;

        internal static bool Open
        {
            get
            {
                return group != null && group.gameObject.activeInHierarchy && group.alpha > .01f;
            }
        }

        internal static Transform Need(string path)
        {
            var found = Root.Find(path);
            if (found == null)
                throw new MissingMemberException("not in the big menu: " + path);
            return found;
        }

        internal static void Tick()
        {
            if (ready)
            {
                if (Root == null)
                    return;
                Visiting();
                ColorTabs();
                bool behind = !SigningIn();
                if (back != null && back.activeSelf != behind)
                    back.SetActive(behind);
                return;
            }

            if (Time.unscaledTime < nextLook)
                return;
            nextLook = Time.unscaledTime + .25f;
            var ui = GameObject.Find("UserInterface");
            Root = ui == null ? null : ui.transform.Find("MenuContent");
            if (Root == null)
                return;
            ready = true;
            Setup(ui.transform);
        }

        static void Setup(Transform ui)
        {
            int layer = Ui.Layer;
            Ui.Layer = Root.gameObject.layer;
            try
            {
                foreach (var text in Root.GetComponentsInChildren<OldText>(true))
                {
                    if (text.font == null || text.font.name != "NotoSans-Regular")
                        continue;
                    Theme.Plain = text.font;
                    break;
                }

                Loader.Try("Login", () => Login.Build(Need("Screens/Authentication")));
                Loader.Try("Popups", () => Panels.Build(Root));
                Loader.Try("Big menu", Dress);
                foreach (var part in new[] { "Popups", "Screens", "Backdrop" })
                    Theme.Watch(Need(part).gameObject, true);
                var hud = ui.Find("UnscaledUI/HudContent");
                if (hud != null)
                    Theme.Watch(hud.gameObject, false);
            }
            finally
            {
                Ui.Layer = layer;
            }

            MelonLogger.Msg("Big menu and sign-in ready.");
        }

        internal static void Show(string name, Action shortcut, Action open)
        {
            string tab, page;
            switch (name)
            {
                case "Worlds":
                    tab = "WorldsPageTab";
                    page = "Worlds";
                    break;
                case "Avatars":
                    tab = "AvatarPageTab";
                    page = "Avatar";
                    break;
                case "Social":
                    tab = "SocialPageTab";
                    page = "Social";
                    break;
                default:
                    tab = "SafetyPageTab";
                    page = "Settings_Safety";
                    break;
            }

            visit = new Visit { Name = name, Tab = tab, Page = page, Open = open, Next = Time.unscaledTime + .5f };
            try
            {
                shortcut();
            }
            catch (Exception)
            {
                visit.Next = Time.unscaledTime + .1f;
            }
        }

        static void Visiting()
        {
            if (visit == null || Time.unscaledTime < visit.Next)
                return;
            if (Shown(visit.Page))
            {
                visit = null;
                return;
            }

            visit.Tries++;
            visit.Next = Time.unscaledTime + .6f;
            if (visit.Tries > 4)
            {
                MelonLogger.Warning(visit.Name + " didn't open.");
                Toast.Say(visit.Name + " didn't open. Try it from the main menu");
                visit = null;
                return;
            }

            var tab = Root.Find(Tabs + visit.Tab + "/Button");
            try
            {
                if (tab != null && tab.gameObject.activeInHierarchy)
                    tab.GetComponent<Button>().onClick.Invoke();
                else
                    visit.Open();
            }
            catch (Exception e)
            {
                MelonLogger.Warning(visit.Name + ", try " + visit.Tries + ": " + e.Message.Split('\n')[0]);
            }
        }

        static bool Shown(string page)
        {
            var found = Root.Find("Screens/" + page);
            return found != null && found.gameObject.activeInHierarchy;
        }

        static bool SigningIn()
        {
            var page = Root.Find("Screens/Authentication");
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
            group = home.GetComponent<CanvasGroup>();
            foreach (var part in new[] { "Background", "Image" })
            {
                var old = home.Find(part);
                if (old != null)
                    Theme.Hide(old.GetComponent<Image>());
            }

            var pane = Ui.Box(home, "Back", 0, 0, Width, Height);
            pane.SetAsFirstSibling();
            Shell.Pane(pane, Width, Height, false, 24);
            back = pane.gameObject;
            foreach (var names in tabPages)
            {
                var tab = Root.Find(Tabs + names[0]);
                if (tab != null)
                    DressTab(tab, names.Skip(1).ToArray());
            }
        }

        static void DressTab(Transform tab, string[] pages)
        {
            Clear(tab.GetComponent<Image>());
            var badge = tab.Find("Image_NEW");
            if (badge != null)
                Theme.Hide(badge.GetComponent<Image>());
            var hit = tab.Find("Button");
            if (hit == null)
                return;
            foreach (var graphic in hit.gameObject.GetComponents<Graphic>())
                Clear(graphic);
            var box = Ui.Box(hit, "Fill", 0, 0, 0, 0);
            box.SetAsFirstSibling();
            Ui.Stretch(box);
            var fill = Ui.Fill(box, 12, Color.white);
            var button = hit.GetComponent<Button>();
            if (button != null)
            {
                button.targetGraphic = fill;
                var colors = button.colors;
                colors.normalColor = colors.selectedColor = new Color(.86f, .86f, .86f, 1);
                colors.highlightedColor = Color.white;
                colors.pressedColor = new Color(.7f, .7f, .7f, 1);
                colors.colorMultiplier = 1;
                button.colors = colors;
            }

            var label = hit.Find("Text");
            var word = label == null ? null : label.GetComponent<OldText>();
            if (word != null)
            {
                Theme.Leave(word);
                if (Theme.Plain != null)
                    word.font = Theme.Plain;
                word.fontStyle = FontStyle.Bold;
                word.resizeTextForBestFit = false;
                word.horizontalOverflow = HorizontalWrapMode.Overflow;
                word.fontSize = 24;
                word.alignment = TextAnchor.MiddleCenter;
            }

            tabs.Add(new Tab { Pages = pages, Fill = fill, Word = word });
        }

        static void Clear(Graphic graphic)
        {
            if (graphic == null)
                return;
            Theme.Leave(graphic);
            graphic.color = new Color(0, 0, 0, 0);
        }

        static void ColorTabs()
        {
            bool safety = Shown("Settings_Safety");
            foreach (var tab in tabs)
            {
                if (tab.Fill == null)
                    continue;
                bool on = tab.Pages.Any(Shown) && !(safety && tab.Pages[0] == "Settings");
                if (tab.On == on)
                    continue;
                tab.On = on;
                tab.Fill.color = on ? Theme.Colour : Ui.Over;
                if (tab.Word != null)
                    tab.Word.color = on ? Ui.OnAccent : Ui.Bright;
            }
        }
    }
}
