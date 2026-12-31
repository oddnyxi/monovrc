// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NebulaLoader
{
    /// BetterNameplateStats by Foonix.
    static class Plates
    {
        const float High = 74, Disc = 96, Round = 14;
        const float TextLeft = Disc + 12, MarkWide = 30, RowHigh = 30;
        static readonly string[] markIcons = { "mute", "crown", "moon" };
        static readonly Dictionary<int, Plate> plates = new Dictionary<int, Plate>();
        static readonly List<int> gone = new List<int>();
        static float next;

        sealed class Plate
        {
            internal Transform Contents;
            internal CanvasGroup Game;
            internal GameObject Mute;
            internal readonly List<GameObject> Loud = new List<GameObject>();
            internal TMP_FontAsset Font;
            internal RectTransform All, Body, Strip, Bubble;
            internal Image Glow, Ring, Face, Tag;
            internal Image[] Marks;
            internal TextMeshProUGUI Name, Line, Letter, Stats, Role, Says;
            internal string Shown = "", Pictured = "";
        }

        sealed class Facts
        {
            internal string Name, Line, Rank, Icon, Role = "user", Stats = "", Says = "";
            internal bool Muted, Host, Loader, Talking;

            public override string ToString()
            {
                return string.Join("\u0001", Name, Line, Rank, Role, Stats, Says, Muted + "" + Host + Loader);
            }
        }

        internal static void NewWorld()
        {
            plates.Clear();
        }

        internal static void Tick()
        {
            if (Time.unscaledTime < next)
                return;
            next = Time.unscaledTime + .2f;
            Forget();
            foreach (var person in People.All)
            {
                if (person.Me || !person.Here || person.UserId == null)
                    continue;
                Plate plate;
                if (!plates.TryGetValue(person.Id, out plate))
                {
                    var contents = Find(person);
                    if (contents == null)
                        continue;
                    plates[person.Id] = plate = Take(contents);
                }

                Show(plate, person);
            }
        }

        static void Forget()
        {
            gone.Clear();
            foreach (var pair in plates)
                if (pair.Value.Contents == null)
                    gone.Add(pair.Key);
            foreach (int id in gone)
                plates.Remove(id);
        }

        static Transform Find(Person person)
        {
            var player = person.Game._vrcplayer;
            var plate = player == null ? null : player.field_Public_MonoBehaviourPublicSiCoSiGaCoTeGrCoGaHoUnique_0;
            return plate == null
                ? person.Game.transform.Find("Player Nameplate/Canvas/Nameplate/Contents")
                : plate.transform.Find("Contents");
        }

        static Plate Take(Transform contents)
        {
            var plate = new Plate { Contents = contents, Font = Ui.Font };
            plate.Game = contents.GetComponent<CanvasGroup>();
            if (plate.Game == null)
                plate.Game = contents.gameObject.AddComponent<CanvasGroup>();
            foreach (var path in new[] { "Main/Glow", "Main/Pulse", "Icon/Glow", "Icon/Pulse" })
            {
                var found = contents.Find(path);
                if (found != null)
                    plate.Loud.Add(found.gameObject);
            }

            var mute = contents.Find("Status Line/Status Icons/Self Muted");
            if (mute != null)
                plate.Mute = mute.gameObject;
            var name = contents.Find("Main/Text Container/Name");
            var text = name == null ? null : name.GetComponent<TextMeshProUGUI>();
            if (text != null && text.font != null)
                plate.Font = text.font;
            var progress = contents.parent.Find("Avatar Progress");
            if (progress != null)
            {
                var bar = progress.GetComponent<RectTransform>();
                bar.anchoredPosition = new Vector2(bar.anchoredPosition.x, -62);
            }

            return plate;
        }

        static void Show(Plate plate, Person person)
        {
            bool ours = Settings.Plates.Value;
            bool visible = ours && plate.Contents.gameObject.activeSelf;
            float alpha = ours ? 0 : 1;
            if (plate.Game.alpha != alpha)
                plate.Game.alpha = alpha;
            if (visible && plate.All == null)
                Build(plate);
            if (plate.All == null)
                return;
            if (plate.All.gameObject.activeSelf != visible)
                plate.All.gameObject.SetActive(visible);
            if (!visible)
                return;
            var facts = Read(plate, person);
            if (plate.Glow.enabled != facts.Talking)
                plate.Glow.enabled = facts.Talking;
            Picture(plate, facts.Icon);
            var key = facts.ToString();
            if (key == plate.Shown)
                return;
            plate.Shown = key;
            Write(plate, facts);
        }

        static Facts Read(Plate plate, Person person)
        {
            var facts = new Facts
            {
                Name = person.Name,
                Line = person.Status,
                Rank = person.Rank,
                Icon = person.Icon,
                Host = person.Master,
                Muted = plate.Mute != null && plate.Mute.activeSelf
            };
            Card card;
            if (Rpc.Cards.TryGetValue(person.Id, out card))
            {
                facts.Role = card.Bot ? "bot" : card.Role;
                facts.Loader = card.Version != "" && !card.Bot;
                if (card.Line != "")
                    facts.Line = card.Line;
                if (card.Icon != null)
                    facts.Icon = card.Icon;
            }

            if (Guards.Quiet(person.Id) > 5)
                facts.Line = "Not responding";
            if (string.IsNullOrEmpty(facts.Line))
                facts.Line = facts.Rank == "Trusted" || facts.Rank == "Known" ? facts.Rank + " user" : facts.Rank;
            if (Settings.PlateStats.Value)
            {
                string platform = person.Mobile ? "Quest" : person.Vr ? "VR" : "PC";
                facts.Stats = platform + "    " + Number(person.Ping, "ms", person.Ping > 150, person.Ping > 90)
                + "    " + Number(person.Fps, "fps", person.Fps < 20, person.Fps < 36);
            }

            Extras.Said said;
            if (Extras.Bubbles.TryGetValue(person.Id, out said))
            {
                if (Time.unscaledTime < said.Until)
                    facts.Says = said.Text;
                else
                    Extras.Bubbles.Remove(person.Id);
            }

            foreach (var sign in plate.Loud)
                if (sign != null && sign.activeSelf)
                    facts.Talking = true;
            return facts;
        }

        static string Number(int value, string unit, bool bad, bool poor)
        {
            string text = (value > 0 ? value.ToString() : "-") + " " + unit;
            return bad || poor ? "<color=#" + (bad ? "ff7b7b" : "ffd66b") + ">" + text + "</color>" : text;
        }

        static void Build(Plate plate)
        {
            int layer = Ui.Layer;
            var font = Ui.Font;
            Ui.Layer = plate.Contents.gameObject.layer;
            Ui.Font = plate.Font ?? font;
            try
            {
                plate.All = Ui.Box(plate.Contents.parent, "Plate", 0, 0, 300, High);
                plate.All.anchorMin = plate.All.anchorMax = plate.All.pivot = new Vector2(.5f, .5f);
                plate.All.anchoredPosition = Vector2.zero;
                plate.Body = Ui.Box(plate.All, "Body", 0, 0, 300, High);
                var glow = Ui.Box(plate.Body, "Glow", 0, 0, 0, 0);
                Ui.Stretch(glow, 5);
                plate.Glow = Ui.Fill(glow, Round + 5, Ui.Bright);
                plate.Glow.enabled = false;
                var back = Ui.Box(plate.Body, "Back", 0, 0, 0, 0);
                Ui.Stretch(back);
                Ui.Fill(back, Round, Ui.Thin(Ui.Back, .94f));
                plate.Ring = Ui.Fill(Ui.Box(plate.All, "Ring", 0, (High - Disc) / 2, Disc, Disc), Disc / 2, Ui.Bright);
                const float rim = 5, inner = Disc - rim * 2;
                var face = Ui.Box(plate.Ring.transform, "Face", rim, rim, inner, inner);
                plate.Face = Ui.Fill(face, inner / 2, Ui.Card);
                plate.Letter = Ui.Text(
                    face, "", 0, 0, inner, inner, inner * .44f, Ui.Bright, TextAlignmentOptions.Center, true);
                plate.Name = Ui.Text(plate.All, "", 0, 0, 300, 40, 31, Ui.Bright, TextAlignmentOptions.Left, true);
                plate.Line = Ui.Text(plate.All, "", 0, 0, 300, 28, 19, Ui.Dim, TextAlignmentOptions.Left, true);
                plate.Marks = new Image[markIcons.Length];
                for (int i = 0; i < markIcons.Length; i++)
                    plate.Marks[i] = Ui.Icon(plate.All, markIcons[i], 0, 0, 24, i == 0 ? Ui.C("ff6b6b") : Ui.Bright);
                plate.Strip = Ui.Box(plate.All, "Strip", 0, 0, 200, RowHigh);
                Ui.Fill(plate.Strip, 9, Ui.Thin(Ui.Back, .94f));
                plate.Stats = Ui.Text(
                    plate.Strip, "", 0, 0, 200, RowHigh, 18, Ui.Bright, TextAlignmentOptions.Center, true);
                plate.Stats.richText = true;
                plate.Tag = Ui.Fill(Ui.Box(plate.All, "Tag", 0, 0, 80, RowHigh), 9, Ui.Bright);
                plate.Role = Ui.Text(
                    plate.Tag.transform, "", 0, 0, 80, RowHigh, 18, Ui.Back, TextAlignmentOptions.Center, true);
                plate.Bubble = Ui.Box(plate.All, "Bubble", 0, 0, 100, 50);
                Ui.Fill(plate.Bubble, 16, Ui.Bright);
                plate.Says = Ui.Text(
                    plate.Bubble, "", 0, 0, 100, 50, 25, Ui.Back, TextAlignmentOptions.Left, true, true);
            }
            finally
            {
                Ui.Layer = layer;
                Ui.Font = font;
            }
        }

        static void Write(Plate plate, Facts facts)
        {
            var rank = Settings.PlateRanks.Value ? Ui.C(Paint.Rank(facts.Rank)) : Ui.Edge2;
            plate.Ring.color = plate.Glow.color = rank;
            if (plate.Pictured == "")
                plate.Face.color = new Color(rank.r * .4f, rank.g * .4f, rank.b * .4f, 1);
            plate.Letter.text = facts.Name == "" ? "?" : facts.Name.Substring(0, 1).ToUpperInvariant();
            plate.Name.text = facts.Name;
            plate.Line.text = facts.Line;
            bool[] marks = { facts.Muted, facts.Host, facts.Loader };
            float name = Mathf.Min(Width(plate.Name), 400);
            float line = Mathf.Min(Width(plate.Line), 440);
            float at = TextLeft + name + 8;
            for (int i = 0; i < marks.Length; i++)
            {
                plate.Marks[i].gameObject.SetActive(marks[i]);
                if (!marks[i])
                    continue;
                Place(plate.Marks[i], at, 13, 24, 24);
                at += MarkWide;
            }

            float words = Mathf.Max(at, Mathf.Max(TextLeft + line, TextLeft + 110));
            float row = Row(plate, facts);
            float all = Mathf.Max(words + 24, Disc + row);
            const float body = Disc / 2 - 6;
            plate.All.sizeDelta = new Vector2(all, High);
            Place(plate.Body, body, 0, all - body, High);
            Place(plate.Name, TextLeft, 2, name, 47);
            Place(plate.Line, TextLeft, 40, line, 29);
            Say(plate, facts.Says);
        }

        static float Row(Plate plate, Facts facts)
        {
            const float top = -RowHigh - 6;
            float at = Disc;
            bool staff = facts.Role != "user";
            plate.Tag.gameObject.SetActive(staff);
            if (staff)
            {
                plate.Role.text = facts.Role == "admin" ? "Admin" : facts.Role == "bot" ? "Bot" : "Staff";
                float wide = Width(plate.Role) + 24;
                Place(plate.Tag, at, top, wide, RowHigh);
                Place(plate.Role, 0, 0, wide, RowHigh);
                at += wide + 6;
            }

            bool stats = facts.Stats != "";
            plate.Strip.gameObject.SetActive(stats);
            if (stats)
            {
                plate.Stats.text = facts.Stats;
                float wide = Width(plate.Stats) + 24;
                Place(plate.Strip, at, top, wide, RowHigh);
                Place(plate.Stats, 0, 0, wide, RowHigh);
                at += wide;
            }

            return at - Disc;
        }

        static void Say(Plate plate, string words)
        {
            plate.Bubble.gameObject.SetActive(words != "");
            if (words == "")
                return;
            plate.Says.text = words;
            float wide = Mathf.Min(plate.Says.GetPreferredValues(words, 9999, 0).x + 4, 460);
            float high = plate.Says.GetPreferredValues(words, wide, 0).y + 22;
            Place(plate.Bubble, Disc + 4, -high - RowHigh - 18, wide + 40, high);
            Place(plate.Says, 20, 11, wide, high - 22);
        }

        static void Picture(Plate plate, string link)
        {
            var sprite = Settings.PlateFaces.Value ? Faces.Of(link) : null;
            string now = sprite == null ? "" : link;
            if (now == plate.Pictured)
                return;
            plate.Pictured = now;
            plate.Letter.gameObject.SetActive(sprite == null);
            plate.Face.sprite = sprite ?? Ui.Shape(Disc / 2 - 5, false);
            plate.Face.type = sprite == null ? Image.Type.Sliced : Image.Type.Simple;
            plate.Face.color = Color.white;
            plate.Shown = "";
        }

        static void Place(Component part, float x, float y, float w, float h)
        {
            var box = part.GetComponent<RectTransform>();
            box.anchoredPosition = new Vector2(x, -y);
            box.sizeDelta = new Vector2(w, h);
        }

        static float Width(TextMeshProUGUI text)
        {
            return Mathf.Ceil(text.GetPreferredValues(text.text).x) + 4;
        }
    }
}
