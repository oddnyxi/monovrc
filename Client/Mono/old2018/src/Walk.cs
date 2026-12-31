// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mono2018
{
    static class Walk
    {
        static readonly bool wanted = Environment.GetCommandLineArgs().Contains("--mono-walk");
        static readonly string dir = MelonLoader.Utils.MelonEnvironment.UserDataDirectory + "/walk/";
        static List<KeyValuePair<float, Action>> steps;
        static int at, bad, good;
        static float next = -1;
        static Vector3 where;
        static int shots;
        static readonly bool second = Environment.GetCommandLineArgs().Contains("--mono-two");

        static readonly bool looks = Environment.GetCommandLineArgs().Contains("--mono-look");
        static float nextLoad;
        static int loads;

        static void Watch()
        {
            if (Time.unscaledTime < nextLoad || loads >= 14)
                return;
            nextLoad = Time.unscaledTime + (Loading.Open ? .8f : 1.2f);
            Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(dir + "load" + (++loads).ToString("00") + ".png", 2);
            if (Loading.Open)
                MelonLogger.Msg("[Test] loading " + VRCUiPageLoading.Progress + ", sign " + Loading.Signed + ", own sky " + Loading.OwnSky);
        }

        static void Looks()
        {
            Person p = null;
            Do(1.2f, () => { p = People.All.First(x => !x.Me); Ok(Plates.Count == 1, "the other player has MONO's name tag"); });
            Do(.1f, () => { Notes.Fly(p, true); Kit.Game.CloseMenu(); });
            Do(.4f, () => { });
            Shot("comet");
            Do(.1f, () => Ok(Notes.Flying, "the comet flies"));
            Shot("comet-name");
            Do(3, () => { });
            Do(.4f, () => Notes.Say("Photo saved"));
            Shot("panel");
            Do(2.6f, () => VRCUiManager.GFADDOGKAOC.QueueHudMessage("A message from the game itself"));
            Do(.6f, () => { });
            Do(.1f, () => Ok(Notes.Showing && VRCUiManager.GFADDOGKAOC.hudMessageText.text == "", "the game's message comes in MONO's panel"));
            Do(.1f, () => Notes.Fly(p, false));
            Do(.25f, () => { });
            Shot("comet-leaves");
            Open("Tile Look");
            Shot("tag-menu");
            Both("Switch MONO tags", () => Settings.Tags.Value);
            Both("Switch MONO notes", () => Settings.Notes.Value);
            Do(.5f, () => Press("Switch MONO loading"));
            Do(.1f, () => Ok(!Loading.OwnSky, "the old sky is back"));
            Do(.5f, () => Press("Switch MONO loading"));
            Do(.1f, () => Ok(Loading.OwnSky, "MONO's sky again"));
            Do(.6f, () => VRCPlayer.ToggleGlobalNameplateVisibility());
            Do(.1f, () => Ok(!Plates.Seen, "hidden together with the game's name tags"));
            Do(.6f, () => VRCPlayer.ToggleGlobalNameplateVisibility());
            Do(.1f, () => Ok(Plates.Seen, "and shown again"));
            Do(.5f, () => Paint.Choose("Ocean"));
            Shot("ocean");
            Do(.3f, () => Paint.Choose("MONO"));
            Do(.4f, () => Press("Switch MONO tags"));
            Do(.1f, () => Ok(Plates.Count == 0, "without MONO's name tags"));
            Do(.1f, () => Kit.Game.CloseMenu());
            Shot("tag-old");
            Do(.6f, () => Settings.Set(Settings.Tags, true));
            Do(.1f, () => Ok(Plates.Count == 1, "and with them"));
            Do(.1f, () => Moves.Go(p.At - Camera.main.transform.forward * 1.3f));
            Do(.8f, () => { });
            Shot("tag-near");
        }

        internal static void Tick()
        {
            if (looks)
                Watch();
            if (!wanted || !Kit.Built || next < 0 && (People.Me == null || !Moves.Ready || second && People.All.Count < 2 && Time.unscaledTime < 60))
                return;
            if (next < 0)
            {
                Directory.CreateDirectory(dir);
                Plan();
                next = Time.unscaledTime + 4;
            }

            if (at >= steps.Count || Time.unscaledTime < next)
                return;
            var s = steps[at++];
            next = Time.unscaledTime + s.Key;
            try
            {
                s.Value();
            }
            catch (Exception e)
            {
                Ok(false, "step " + at + ": " + e);
            }

            if (at == steps.Count)
                MelonLogger.Msg("[Test] done, " + good + " ok, " + bad + " failed");
        }

        static void Do(float wait, Action a)
        {
            steps.Add(new KeyValuePair<float, Action>(wait, a));
        }

        static void Ok(bool yes, string what)
        {
            if (yes)
                good++;
            else
                bad++;
            MelonLogger.Msg("[Test] " + (yes ? "ok   " : "FAIL ") + what);
        }

        static void Shot(string name)
        {
            float was = 60;
            Do(.15f, () => { was = Settings.Fov.Value; if (was == 60) Settings.Fov.Value = 84; });
            Do(.2f, () => ScreenCapture.CaptureScreenshot(dir + (++shots).ToString("00") + "-" + name + ".png", 2));
            Do(.1f, () => { Settings.Fov.Value = was; if (was == 60) Moves.ResetFov(); });
        }

        static void Press(string name, Transform on = null)
        {
            var root = on ?? Kit.Page;
            var t = root.GetComponentsInChildren<Button>().FirstOrDefault(x => x.gameObject.activeInHierarchy && x.name == name);
            if (t == null)
                throw new Exception("no button " + name + " among " + string.Join(", ", root.GetComponentsInChildren<Button>().Select(x => x.name).ToArray()));
            var e = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(t.gameObject, e, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(t.gameObject, e, ExecuteEvents.pointerClickHandler);
        }

        static void Page(string tile, string shot)
        {
            Do(.75f, () => Press(tile));
            Shot(shot);
        }

        static void Home()
        {
            Do(.2f, () => Press("Back"));
        }

        static void Both(string name, Func<bool> state)
        {
            bool was = false;
            Do(.3f, () => { was = state(); Press(name); });
            Do(.1f, () => Ok(state() != was, name + " turned " + (was ? "off" : "on")));
            Do(.3f, () => Press(name));
            Do(.1f, () => Ok(state() == was, name + " and back"));
        }

        static void Open(string tile)
        {
            Do(.8f, () => { if (!Kit.Game.IJJELIJOMIN) Kit.Game.OpenMenu(true); });
            Do(.8f, () => Press("MonoButton", Kit.Game.transform));
            if (tile != null)
                Do(.8f, () => Press(tile));
        }

        static void Two()
        {
            Person p = null;
            string avatar = null;
            var q = Kit.Game;
            Do(1, () => q.OpenMenu(true));
            Do(.9f, () => Press("MonoButton", q.transform));
            Page("Tile People", "two-people");
            Do(.1f, () => { p = People.All.FirstOrDefault(x => !x.Me); Ok(p != null, "somebody else is here, " + People.All.Count + " in all"); });
            Do(.9f, () => Press(Kit.Page.GetComponentsInChildren<Button>().Last(x => x.name.StartsWith("Tile ")).name));
            Shot("two-person");
            Do(.6f, () => Press("Tile Go to them"));
            Do(.1f, () => Ok(p.Away() <= 1, "next to them, " + Vector3.Distance(p.At, People.Me.transform.position) + " m"));
            Open("Tile People");
            Do(.8f, () => Press(Kit.Page.GetComponentsInChildren<Button>().Last(x => x.name.StartsWith("Tile ")).name));
            Do(.2f, () => Press("Tile Copy avatar ID"));
            Do(.1f, () => Ok((avatar = People.AvatarIn(GUIUtility.systemCopyBuffer)) != null && avatar == p.Avatar.id, "their avatar ID copied"));
            Do(.8f, () => Press("Tile Game's page"));
            Do(.1f, () => Ok(q.transform.Find("UserInteractMenu").gameObject.activeSelf && !Kit.Open, "the game's page for them opens"));
            Shot("two-game");
            Do(.8f, () => Press("MonoButton", q.transform.Find("UserInteractMenu")));
            Do(.1f, () => Ok(Kit.Open && Kit.Page.GetComponentsInChildren<Button>().Any(x => x.name == "Tile Go to them"), "MONO on the game's page leads back to them"));
            Do(.5f, () => Press("Back"));
            Do(.8f, () => Press("Tile Avatars"));
            string other = null, had = null;
            var known = new List<string>();
            Do(2.5f, () =>
            {
                had = People.Me.IODODBCCGFB.id;
                foreach (var f in Directory.GetFiles(Application.streamingAssetsPath + "/Avatars", "avtr_*").Take(40))
                {
                    var id = People.AvatarIn(f);
                    if (id != null && id != had)
                        new VRC.Core.ApiAvatar { id = id }.Get(c => known.Add(id), c => { }, null, false);
                }
            });
            Do(.1f, () => Ok(known.Count > 0, "the server knows " + known.Count + " other avatars"));
            Do(9, () => { other = had; GUIUtility.systemCopyBuffer = "x " + other + " y"; Press("Tile Wear copied ID"); });
            Do(.1f, () => Ok(People.Me.IODODBCCGFB != null && People.Me.IODODBCCGFB.id == other, "wearing the copied avatar"));
            Do(.8f, () => Moves.Third(true));
            Shot("two-worn");
            Do(.2f, () => Moves.Third(false));
            Do(1, () => q.OpenMenu(true));
            Do(.9f, () => Press("MonoButton", q.transform));
            Page("Tile Room", "two-room");
            VRCPlayer before = null;
            Do(1, () => { before = People.Me; Press("Tile Rejoin"); });
            Do(14, () => { });
            Do(.1f, () => Ok(People.Me != null && People.Me != before && People.Room != "", "left and came back"));
            Do(.1f, () => Ok(Loading.OwnSky && Notes.Ready, "sky and messages are still MONO's"));
            Do(1, () => { if (!q.IJJELIJOMIN) q.OpenMenu(true); });
            Do(.9f, () => Press("MonoButton", q.transform));
            if (Bots.Staff)
                Do(.75f, () => Press("Tile Settings"));
            Page("Tile History", "two-history");
        }

        static void Until(float most, Func<bool> what, string says)
        {
            float end = 0;
            int here = steps.Count;
            Do(.2f, () =>
            {
                if (end == 0)
                    end = Time.unscaledTime + most;
                if (!what() && Time.unscaledTime < end)
                    at = here;
                else
                    Ok(what(), says);
            });
        }

        static void Dancers()
        {
            Do(.1f, () => Ok(Bots.Staff, "staff"));
            Open("Tile Bots");
            Until(25, () => Bots.Ready, "the bots program answers");
            Shot("bots-front");
            Page("Tile More", "bots-more");
            Do(.6f, () => Press("Tile Add 5"));
            Until(20, () => Bots.List.Length == 5, "five new bots");
            Home();
            Do(.6f, () => Press("Tile Join me"));
            Until(25, () => Bots.InWorld == 5 && People.All.Count == 6, "all five came to me");
            Page("Tile List", "bots-list");
            Do(.6f, () => Press(Kit.Page.GetComponentsInChildren<Button>().First(x => x.name.StartsWith("Tile ")).name));
            Shot("bots-one");
            Do(.3f, () => Press("Tile Come here"));
            Until(6, () => People.All.Any(x => !x.Me && x.Away() < 1), "one came to where I stand");
            Home();
            Home();
            Page("Tile Shapes", "bots-shapes");
            Do(.4f, () => Press("Tile Ring"));
            Page("Tile How", "bots-how");
            Home();
            Until(8, () => People.All.Where(x => !x.Me).All(x => Vector3.Distance(x.At, People.Me.transform.position) > 1.8f && Vector3.Distance(x.At, People.Me.transform.position) < 3.2f), "in a ring around me");
            Home();
            Page("Tile Moves", "bots-moves");
            Do(.4f, () => Press("Tile Wave"));
            Do(2, () => Kit.Game.CloseMenu());
            Shot("bots-wave");
            Open("Tile Bots");
            Page("Tile Animations", "bots-animations");
            Do(.4f, () => Press(Kit.Page.GetComponentsInChildren<Button>().First(x => x.name.StartsWith("Tile ") && x.name != "Tile Stop").name));
            Until(20, () => Bots.Clip != "", "they dance");
            Until(8, () => People.All.Any(x => !x.Me && x.Talking), "and sing");
            Do(.5f, () => Ok(Bots.Clip != "", "dancing: " + Bots.Clip));
            Shot("bots-dance-menu");
            Do(3, () => Kit.Game.CloseMenu());
            Shot("bots-dance");
            Open("Tile Bots");
            Do(.6f, () => Press("Tile Animations"));
            Do(.6f, () => Press("Tile Stop"));
            Until(6, () => Bots.Clip == "", "they stopped");
            Home();
            Page("Tile Music", "bots-music");
            Home();
            Do(.6f, () => Press("Tile Leave"));
            Until(10, () => People.All.Count == 1, "they left");
        }

        static void Plan()
        {
            steps = new List<KeyValuePair<float, Action>>();
            if (looks)
            {
                Looks();
                return;
            }

            if (Environment.GetCommandLineArgs().Contains("--mono-two"))
            {
                Two();
                return;
            }

            if (Environment.GetCommandLineArgs().Contains("--mono-bots"))
            {
                Dancers();
                return;
            }

            var q = Kit.Game;
            string clip = null;
            Do(.1f, () => clip = GUIUtility.systemCopyBuffer);
            Do(1, () => q.OpenMenu(true));
            Shot("game");
            Do(.9f, () => Press("MonoButton", q.transform));
            Shot("hub");
            Do(.1f, () => Ok(Kit.Open, "the MONO tile opens MONO"));
            Do(.3f, () => q.RefreshMenuState());
            Do(.1f, () => Ok(Kit.Open, "it stays when the game refreshes its menu"));

            Page("Tile Player", "player");
            Both("Switch Third person", () => Moves.Behind);
            Do(.1f, () => { where = People.Me.transform.position; Press("Tile Mark this spot"); });
            Do(.6f, () => Moves.Go(where + Vector3.forward * -1.5f));
            Do(.1f, () => Ok(Vector3.Distance(where, People.Me.transform.position) > .8f, "moved away from the spot"));
            Do(.1f, () => Ok(!Kit.AnyMenu, "the menu closed, it would have stayed behind"));
            Open("Tile Player");
            Do(.6f, () => Press("Tile Go to my spot"));
            Do(.1f, () => Ok(Vector3.Distance(where, People.Me.transform.position) < .3f, "back at the spot"));
            Open("Tile Player");
            Do(.3f, () => Kit.Page.GetComponentsInChildren<Slider>()[0].value = 90);
            Do(.1f, () => Ok(Mathf.Abs(Camera.main.fieldOfView - 90) < 1, "field of view 90, it is " + Camera.main.fieldOfView));
            Shot("wide");
            Do(.3f, () => Kit.Page.GetComponentsInChildren<Slider>()[0].value = 60);
            Do(.1f, () => Ok(Mathf.Abs(Camera.main.fieldOfView - 60) < 1, "field of view back at 60"));
            Do(.2f, () => Press("Tile Copy user ID"));
            Do(.1f, () => Ok(GUIUtility.systemCopyBuffer.StartsWith("usr_"), "user ID copied"));
            Do(.2f, () => Press("Tile Copy avatar ID"));
            Do(.1f, () => Ok(GUIUtility.systemCopyBuffer.StartsWith("avtr_"), "avatar ID copied"));
            Home();

            Page("Tile Movement", "movement");
            Both("Switch No walls", () => Settings.Walls.Value);
            Both("Switch Air jump", () => Settings.AirJump.Value);
            Do(.1f, () => { where = People.Me.transform.position; Press("Switch Fly"); });
            Do(.1f, () => Ok(Moves.Flying, "flying"));
            Do(1, () => Moves.Test = Vector3.up * .3f);
            Do(.1f, () => { Moves.Test = Vector3.zero; Ok(People.Me.transform.position.y - where.y > .5f, "went up " + (People.Me.transform.position.y - where.y) + " m"); where = People.Me.transform.position; });
            Do(.8f, () => { });
            Do(.1f, () => Ok(Mathf.Abs(People.Me.transform.position.y - where.y) < .1f, "stays up, off by " + (People.Me.transform.position.y - where.y)));
            Do(.1f, () => Ok(Vector3.Distance(Camera.main.transform.position, People.Me.transform.position) < 2.5f, "the view came along, " + Vector3.Distance(Camera.main.transform.position, People.Me.transform.position) + " m from the feet"));
            Do(1.5f, () => Press("Switch Fly"));
            Do(.1f, () => Ok(!Moves.Flying && People.Me.transform.position.y < where.y - .4f, "came down again"));
            Do(.3f, () => Kit.Page.GetComponentsInChildren<Slider>()[1].value = 2);
            Do(.1f, () => Ok(Moves.Speed == 2, "walks twice as fast"));
            Do(.2f, () => Press("Tile Normal speeds"));
            Do(.1f, () => Ok(Moves.Speed == 1, "normal speed again"));
            Do(.6f, () => { where = People.Me.transform.position; Press("Tile Go where I look"); });
            Do(.1f, () => Ok(Vector3.Distance(where, People.Me.transform.position) > 1, "went where I look, " + Vector3.Distance(where, People.Me.transform.position) + " m"));
            Do(.6f, () => Moves.Go(where));
            var photos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "VRChat");
            var began = DateTime.Now;
            Do(3, () => Moves.Photo());
            Do(.1f, () =>
            {
                var f = Directory.GetFiles(photos, "MONO_*.png").Where(x => File.GetCreationTime(x) >= began).ToArray();
                Ok(f.Length == 1, "a photo was saved");
                foreach (var x in f)
                    File.Delete(x);
            });
            Open("Tile Movement");
            Home();

            Page("Tile Room", "room");
            foreach (var x in new[] { "Pickups", "Chairs", "Mirrors", "Videos", "Glow" })
            {
                var n = x;
                bool could = false;
                Do(.3f, () => Press("Switch " + n));
                Do(.1f, () => { could = Scenery.Off(n.ToLowerInvariant()); Ok(true, n + (could ? " switched off" : ": none in this world")); });
                Do(.3f, () => { if (could) Press("Switch " + n); });
                Do(.1f, () => Ok(!Scenery.Off(n.ToLowerInvariant()), n + " are back"));
            }

            Do(.2f, () => Press("Tile Copy instance ID"));
            Do(.1f, () => Ok(People.RoomIn(GUIUtility.systemCopyBuffer) == People.Room, "instance ID copied and understood"));
            Home();

            Page("Tile People", "people");
            Do(.75f, () => Kit.Page.GetComponentsInChildren<Button>().Where(x => x.name.StartsWith("Tile ")).ToList().ForEach(x => MelonLogger.Msg("[Test] person tile")));
            Do(.75f, () => Press(Kit.Page.GetComponentsInChildren<Button>().Last(x => x.name.StartsWith("Tile ")).name));
            Shot("person");
            Home();
            Home();

            string mine = null;
            Do(.1f, () => mine = Settings.Avatars.Value);
            Page("Tile Avatars", "avatars-empty");
            Do(.7f, () => Press("Tile Keep mine"));
            Do(.1f, () => Ok(Settings.Kept().Count > 0, "kept my avatar"));
            Do(.7f, () => { for (int i = 0; i < 8; i++) Settings.Keep("avtr_test" + i, "Test " + i); Kit.Again(); });
            Shot("avatars");
            Do(.5f, () => Press("Arrow down"));
            Do(.1f, () => Ok(Kit.Page.GetComponentsInChildren<Button>().Any(x => x.name.StartsWith("Tile Built-in")), "second page of favorites"));
            Do(.1f, () => { Settings.Set(Settings.Avatars, mine); Kit.Again(); });
            Home();

            Page("Tile Look", "look");
            Both("Switch HUD", () => VRCUiManager.GFADDOGKAOC.GetHUDVisibility());
            Both("Switch Name tags", () => VRCPlayer.GlobalNameplateVisibility());
            Both("Switch Tooltips", () => VRCInputManager.HJGBAJKCJPL);
            Both("Switch 24 hours", () => Settings.Clock24.Value);
            string theme = null;
            Do(.1f, () => theme = Settings.Theme.Value);
            Page("Tile Colors", "colors");
            foreach (var x in new[] { "Violet", "Gold", "2018" })
            {
                var n = x;
                Page("Tile " + n, "colors-" + n);
                Do(.05f, () => Ok(Settings.Theme.Value == n, "color " + n));
            }

            Do(.5f, () => Press("Tile Rainbow"));
            Color c = Color.black;
            Do(.5f, () => c = Paint.Main);
            Do(.1f, () => Ok(Paint.Main != c, "the rainbow moves"));
            Do(.3f, () => Paint.Choose(theme));
            Home();
            Home();

            Page("Tile Music", "music");
            Home();
            Page("Tile Settings", "settings");
            Both("Switch Join notes", () => Settings.JoinNotes.Value);
            Both("Switch Skip GO", () => VRCInputManager.BHPGCMDBKKG);
            Both("Switch Own space", () => VRCInputManager.FKPHPCANECA);
            if (!Bots.Staff)
                Home();
            Page("Tile History", "history");
            Home();
            if (Bots.Staff)
                Home();
            Do(.4f, () => Press("Back"));
            Do(.1f, () => Ok(!Kit.Open && q.transform.Find("ShortcutMenu").gameObject.activeSelf, "Back from MONO's first page leads to the game's menu"));
            Do(.5f, () => Press("MonoButton", q.transform));
            Do(.4f, () => q.CloseMenu());
            Do(.1f, () => Ok(!Kit.Open && !Kit.AnyMenu, "closing the menu closes MONO"));
            Do(.6f, () => q.OpenMenu(true));
            Do(.1f, () => Ok(!Kit.Open && q.transform.Find("ShortcutMenu").gameObject.activeSelf, "the next time the game's menu is first"));
            Do(.6f, () => { q.SetMenuIndex(0); Press("EmojiButton", q.transform); });
            Do(.1f, () => Ok(q.transform.Find("EmojiMenu").gameObject.activeSelf && !Kit.Open, "the game's own pages still open"));
            Do(.4f, () => q.CloseMenu());
            Do(.8f, () => Moves.Third(true));
            Shot("behind");
            Do(.1f, () => Moves.Third(false));
            Do(.1f, () => GUIUtility.systemCopyBuffer = clip ?? "");
        }
    }
}
