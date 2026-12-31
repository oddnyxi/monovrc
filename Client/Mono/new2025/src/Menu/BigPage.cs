// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Mono2025;

namespace MonoVRC
{
    static class BigPage
    {
        internal const string Id = "MainMenuMonoVRC", Name = "Menu_MM_MonoVRC";
        internal const float Whole = 1696, High = 1064;
        const float SideW = 368, Wide = Whole - SideW, Top = 112;
        const string From = "Container/MMParent/Menu_Settings/Menu_MM_DynamicSidePanel/";

        sealed class Cell
        {
            internal Action Page;
            internal Image Back, Lit;
            internal bool On;
        }

        static readonly List<Cell> cells = new List<Cell>();
        static Menu.Host host;
        static GameObject back;

        static Transform Need(Transform root, string path)
        {
            var t = root.Find(path);
            if (t == null)
                throw new MissingMemberException("not in the big menu: " + path);
            return t;
        }

        static Transform Row(Transform list, Func<Transform, bool> fits)
        {
            foreach (var t in list.GetComponentsInChildren<Transform>(true))
                if (fits(t))
                    return t;
            return null;
        }

        internal static void Build(Transform root)
        {
            var pages = root.GetComponent<UiPages>();
            var known = pages.field_Private_Dictionary_2_String_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0;
            var from = Need(root, "Container/MMParent/Menu_MM_ArticleView").gameObject;
            var list = Need(root, From + "Panel_SectionList/ScrollRect_Navigation_Container/ScrollRect_Content/Viewport/VerticalLayoutGroup");
            GameObject page = null, tab = null, shelf = null;
            try
            {
                shelf = new GameObject(Art.Mark + "Shelf");
                shelf.SetActive(false);
                shelf.transform.SetParent(root, false);
                page = UnityEngine.Object.Instantiate(from, shelf.transform);
                page.name = Name;
                for (int i = page.transform.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.DestroyImmediate(page.transform.GetChild(i).gameObject);
                Kit.Strip(page);
                foreach (var x in page.GetComponents<UiPage>())
                    UnityEngine.Object.DestroyImmediate(x);
                foreach (var x in page.GetComponents<RectMask2D>())
                    UnityEngine.Object.DestroyImmediate(x);
                page.GetComponent<Canvas>().enabled = true;
                page.GetComponent<GraphicRaycaster>().enabled = true;
                page.SetActive(false);
                page.transform.SetParent(from.transform.parent, false);

                var p = page.AddComponent<UiPage>();
                p.field_Public_String_0 = Id;
                p.field_Private_Boolean_1 = true;
                p.field_Protected_MonoBehaviourPublicObTrBoLiOb1Di2StObUnique_0 = pages;
                var one = new Il2CppSystem.Collections.Generic.List<UiPage>();
                one.Add(p);
                p.field_Private_List_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0 = one;

                var kit = new Kit(80, 1168);
                kit.Take(
                    shelf.transform, Need(list, "UserInterface/GeneralUISettings/Settings_Panel_1/VerticalLayoutGroup/ShowTooltips"),
                    Need(list, "AudioAndVoice/AudioVolume/Settings_Panel_1/VerticalLayoutGroup/MasterVolume"),
                    Need(list, "UserInterface/GeneralUISettings/MM_Foldout"),
                    Row(list, t => t.name == "Cell_MM_Button" && t.GetComponent<Button>() != null));
                host = new Menu.Host
                {
                    Page = page, Pages = pages, Big = true, Layer = from.layer, Kit = kit, Left = 80, Wide = 1168
                };
                int layer = Art.Layer;
                Art.Layer = from.layer;
                try
                {
                    Side(root, page.transform, kit);
                    Content(root, page.transform, kit);
                    tab = Key(root, pages);
                }
                finally
                {
                    Art.Layer = layer;
                }

                known.Add(Id, p);
                var all = pages.field_Public_Il2CppReferenceArray_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0.ToList();
                all.Add(p);
                pages.field_Public_Il2CppReferenceArray_1_MonoBehaviourPublicStBoLiBo1ObBoSiObEaUnique_0 = all.ToArray();
                Menu.Begin(host, Pages.Menus[0].Page, true);
                MelonLogger.Msg("MONO is in the big menu too.");
            }
            catch (Exception)
            {
                foreach (var o in new[] { tab, page, shelf })
                    if (o != null)
                        UnityEngine.Object.Destroy(o);
                throw;
            }
        }

        internal static void Ground(Transform root)
        {
            var under = Need(root, "Container/MMParent/BackgroundLayer01");
            int layer = Art.Layer;
            Art.Layer = under.gameObject.layer;
            try
            {
                var r = Art.Box(under.parent, "Ground", 0, 0, 0, 0);
                Art.Stretch(r);
                r.SetSiblingIndex(under.GetSiblingIndex() + 1);
                Art.Fill(r, 14, Art.Hex(Spec.Back));
                const float line = 4;
                var clip = Art.Box(r, "Clip", line, line, Whole - 2 * line, High - 2 * line);
                clip.gameObject.AddComponent<RectMask2D>();
                var lines = Art.Box(clip, "Lines", -24, (High - Whole) / 2 - 24, Whole + 48, Whole + 48);
                Art.Back(lines);
                lines.GetComponent<Image>().raycastTarget = false;
                Backgrounds.Put(Backgrounds.Big, r);
                var edge = Art.Box(r, "Edge", 0, 0, 0, 0);
                Art.Stretch(edge);
                Art.Ring(edge, 14, Art.Edge);
            }
            finally
            {
                Art.Layer = layer;
            }
        }

        static void Side(Transform root, Transform page, Kit kit)
        {
            var side = Art.Box(page, "Side", 0, 0, SideW, High);
            var theirs = Need(root, From + "Panel_SectionList");
            foreach (var n in new[] { "Background_Info", "Background_Gradient" })
            {
                var t = theirs.Find(n);
                if (t != null)
                    Art.Stretch(UnityEngine.Object.Instantiate(kit.Copy(t, n), side).GetComponent<RectTransform>());
            }

            Art.Picture(side, "mono", 32, 16, 88, Art.Accent);
            Art.Text(side, Spec.Name, 136, 22, 220, 76, 40, Art.Accent, TextAlignmentOptions.Left, true);
            var cell = kit.Copy(
                Need(theirs, "ScrollRect_Navigation_Container/ScrollRect_Navigation/Viewport/VerticalLayoutGroup/Cell_MM_Graphics"),
                "Cell");
            float y = 124;
            foreach (var m in Pages.Menus)
            {
                var to = m.Page;
                var r = UnityEngine.Object.Instantiate(cell, side).GetComponent<RectTransform>();
                r.gameObject.name = "Cell " + m.Name;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
                r.anchoredPosition = new Vector2(16, -y);
                r.sizeDelta = new Vector2(336, 82);
                y += 97;
                foreach (var n in new[] { "Button_MM_Sidebar_Badge_New", "Text_Subtitle", "Count_BG" })
                    if (r.Find(n) != null)
                        r.Find(n).gameObject.SetActive(false);
                Kit.Word(r.Find("Mask/Text_Name"), m.Name);
                var icon = Plain(r.Find("Icon"));
                icon.sprite = icon.overrideSprite = Art.Icon(m.Icon);
                icon.color = Art.Accent;
                var b = r.GetComponent<GameButton>();
                b._sendAnalytics = false;
                b.interactable = true;
                Kit.Hover(b, 336, 100);
                var over = b.targetGraphic.transform;
                over.SetParent(r.Find("Mask"), false);
                over.SetSiblingIndex(1);
                b.onClick = new Button.ButtonClickedEvent();
                b.onClick.AddListener(new Action(() => Menu.Begin(host, to)));
                var c = new Cell { Page = to, Back = Plain(r.Find("Mask/Background")), Lit = Plain(r.Find("Background_SelectedState")) };
                Mark(c, false);
                cells.Add(c);
            }
        }

        static Image Plain(Transform t)
        {
            foreach (var s in t.GetComponents<Il2CppVRC.UI.Core.Styles.StyleElement>())
                UnityEngine.Object.DestroyImmediate(s);
            return t.GetComponent<Image>();
        }

        static readonly Color grey = new Color(.855f, .855f, .855f, 1);

        static void Mark(Cell c, bool on)
        {
            c.On = on;
            c.Lit.color = on ? Art.Accent : new Color(1, 1, 1, 0);
            c.Back.color = on ? Art.Accent : grey;
        }

        static void Content(Transform root, Transform page, Kit kit)
        {
            var all = Art.Box(page, "Content", SideW, 0, Wide, High);
            var head = Art.Box(all, "Head", 0, 0, Wide, 96);
            var theirs = root.Find(From + "Panel_SectionList/ScrollRect_Navigation_Container/ScrollRect_Content/Header_MM_H2/HeaderBackground")
                ?? root.Find(From + "Header_MM_H2/HeaderBackground");
            if (theirs != null)
                Art.Stretch(UnityEngine.Object.Instantiate(kit.Copy(theirs, "HeadBack"), head).GetComponent<RectTransform>());
            back = Art.Bare(head, "Back", "goback", new Spot(22, 14, 68, 68), 56, Menu.Back).gameObject;
            host.Title = Art.Text(head, "", 104, 10, 1000, 76, 44, Art.Accent, TextAlignmentOptions.Left, true);

            var view = Art.Box(all, "View", 0, Top, Wide, High - Top - 16);
            Art.Fill(view, 0, new Color(0, 0, 0, 0), true);
            view.gameObject.AddComponent<RectMask2D>();
            host.Body = Art.Box(view, "Body", 0, 0, Wide, High);
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = host.Body.GetComponent<RectTransform>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 60;
            var bar = root.Find(From + "Panel_SectionList/ScrollRect_Navigation_Container/ScrollRect_Content/Scrollbar");
            if (bar == null)
                return;
            var r = UnityEngine.Object.Instantiate(kit.Copy(bar, "Bar"), all).GetComponent<RectTransform>();
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(Wide - 48, -Top);
            r.sizeDelta = new Vector2(24, High - Top - 32);
            var g = r.GetComponent<CanvasGroup>();
            if (g != null)
            {
                g.alpha = 1;
                g.blocksRaycasts = g.interactable = true;
            }

            scroll.verticalScrollbar = r.GetComponent<Scrollbar>();
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        static GameObject Key(Transform root, UiPages pages)
        {
            var bar = Need(root, "Container/PageButtons").GetComponent<RectTransform>();
            var row = Need(bar, "HorizontalLayoutGroup");
            var tab = UnityEngine.Object.Instantiate(Need(row, "Page_Settings").gameObject, row);
            tab.name = "Page_MonoVRC";
            tab.transform.SetSiblingIndex(Need(row, "Page_Dashboard").GetSiblingIndex() + 1);
            var t = tab.GetComponent<UiTab>();
            t._controlName = Id;
            t._sendAnalytics = false;
            t.field_Private_MonoBehaviourPublicObTrBoLiOb1Di2StObUnique_0 = pages;
            foreach (var tip in tab.GetComponents<UiTip>())
                UnityEngine.Object.DestroyImmediate(tip);
            var icon = Need(tab.transform, "Icon").GetComponent<Image>();
            icon.sprite = icon.overrideSprite = Art.Icon("mono");
            icon.color = Art.Accent;
            face = icon;
            const float w = 112;
            bar.sizeDelta += new Vector2(w, 0);
            var box = bar.GetComponent<BoxCollider>();
            if (box != null)
                box.size += new Vector3(w, 0, 0);
            tab.SetActive(true);
            return tab;
        }

        static Image face;

        internal static void Tick()
        {
            if (host == null)
                return;
            if (face != null && face.overrideSprite != Art.Icon("mono"))
                face.overrideSprite = Art.Icon("mono");
            if (!host.Page.activeInHierarchy)
                return;
            foreach (var c in cells)
                if (c.On != (c.Page == host.First))
                    Mark(c, !c.On);
            if (back.activeSelf != host.Stack.Count > 1)
                back.SetActive(host.Stack.Count > 1);
        }

        internal static void Open(Action page)
        {
            host.Pages.Method_Public_Void_String_Boolean_Boolean_PDM_0(Id, false, false);
            if (page != null)
                Menu.Begin(host, page);
        }
    }
}
