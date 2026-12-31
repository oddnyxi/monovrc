// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MonoVRC
{
    static class Plates
    {
        const float High = 60, IconHigh = 95, Gap = 4, Out = 9, LineHigh = 22, Pad = 10, Between = 8;
        const float GameLine = 32;
        const float VoiceWide = 62, VoiceHigh = 26;
        const float IconRoom = 60;
        const float Normal = 1.4f;
        static readonly Dictionary<int, Plate> plates = new Dictionary<int, Plate>();
        static readonly List<int> gone = new List<int>();
        static float next;
        static int building;

        sealed class Part
        {
            internal Image Icon;
            internal float Size;
            internal TextMeshProUGUI Word;
        }

        sealed class Line
        {
            internal RectTransform Box;
            internal Image Back;
            internal Part[] Parts;
        }

        sealed class Plate
        {
            internal Transform Contents, Main, Icon;
            internal GameObject Stats, Progress;
            internal RectTransform Status;
            internal readonly List<GameObject> Loud = new List<GameObject>();
            internal readonly List<GameObject> Ours = new List<GameObject>();
            internal readonly List<Image> Rings = new List<Image>();
            internal TMP_FontAsset Font;
            internal TextMeshProUGUI Name;
            internal RectTransform All, Voice, Bubble;
            internal Image Rise, VoiceBack;
            internal Line Top, Low;
            internal readonly Image[] Bars = new Image[5];
            internal TextMeshProUGUI Says;
            internal string Shown = "";
            internal bool Talking;
            internal float Level, Phase;
        }

        sealed class Facts
        {
            internal string Rank, Colour, Platform = "", Net = "", Avatar = "", Says = "";
            internal int Number, Quiet, Left;
            internal bool Master, Above, Below;

            public override string ToString()
            {
                return string.Join(
                    "\u0001", Rank, Colour, Platform, Net, Avatar, Says, Number + "/" + Quiet + "/" + Left,
                    Master + "" + Above + Below);
            }
        }

        internal static void NewWorld()
        {
            plates.Clear();
        }

        internal static void Tick()
        {
            if (Time.unscaledTime >= next)
            {
                next = Time.unscaledTime + .2f;
                building = 0;
                Forget();
                foreach (var person in People.All)
                    if (!person.Me && person.Here && person.UserId != null)
                        Visit(person);
            }

            foreach (var plate in plates.Values)
                if (plate.All != null && (plate.Talking || plate.Level > 0))
                    Dance(plate);
        }

        static void Visit(Person person)
        {
            Plate plate;
            if (!plates.TryGetValue(person.Id, out plate))
            {
                var contents = Find(person);
                if (contents == null)
                    return;
                plates[person.Id] = plate = Take(contents);
            }

            if (person.Renamed && plate.Name != null && plate.Name.text != person.Name)
                plate.Name.text = person.Name;
            Show(plate, person);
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
            var plate = new Plate
            {
                Contents = contents, Phase = contents.GetInstanceID() % 10, Main = contents.Find("Main/Background"),
                Icon = contents.Find("Icon/Background")
            };
            foreach (var path in new[] { "Main/Glow", "Main/Pulse", "Icon/Glow", "Icon/Pulse" })
            {
                var found = contents.Find(path);
                if (found != null)
                    plate.Loud.Add(found.gameObject);
            }

            var stats = contents.Find("Quick Stats");
            if (stats != null)
                plate.Stats = stats.gameObject;
            var status = contents.Find("Status Line");
            if (status != null)
                plate.Status = status.GetComponent<RectTransform>();
            var name = contents.Find("Main/Text Container/Name");
            var text = name == null ? null : name.GetComponent<TextMeshProUGUI>();
            plate.Name = text;
            if (text != null)
                plate.Font = text.font;
            var progress = contents.parent.parent == null ? null : contents.parent.parent.Find("Avatar Progress");
            if (progress != null)
                plate.Progress = progress.gameObject;
            return plate;
        }

        static void Show(Plate plate, Person person)
        {
            bool ours = Settings.Plates.Value;
            bool visible = ours && plate.Contents.gameObject.activeSelf;
            if (visible && plate.All == null)
            {
                if (building++ >= 4)
                    return;
                Build(plate);
            }

            if (plate.All == null)
                return;
            float size = ours ? Settings.PlateSize.Value / Normal : 1;
            foreach (var t in new[] { plate.Contents, plate.All })
                if (t.localScale.x != size)
                    t.localScale = new Vector3(size, size, 1);
            if (plate.All.gameObject.activeSelf != visible)
                plate.All.gameObject.SetActive(visible);
            foreach (var o in plate.Ours)
                if (o != null && o.activeSelf != ours)
                    o.SetActive(ours);
            plate.Talking = visible && Settings.PlateVoice.Value && plate.Loud.Exists(o => o != null && o.activeSelf);
            if (!visible)
                return;
            var facts = Read(plate, person);
            var key = facts.ToString() + Settings.PlateRanks.Value;
            if (key == plate.Shown)
                return;
            Write(plate, facts);
            plate.Shown = key;
        }

        static Facts Read(Plate plate, Person person)
        {
            var facts = new Facts
            {
                Rank = person.Friend ? "Friend" : person.Rank == "" ? "Visitor" : person.Rank,
                Master = person.Master,
                Left = plate.Icon != null && plate.Icon.gameObject.activeInHierarchy
                    ? (int)(IconRoom - plate.Contents.GetComponent<RectTransform>().rect.width / 2) : -9999,
                Above = plate.Stats != null && plate.Stats.activeSelf,
                Below = plate.Progress != null && plate.Progress.activeSelf
                    || plate.Status != null && plate.Status.gameObject.activeSelf && plate.Status.rect.width > 4
            };
            Card card;
            bool known = Rpc.Cards.TryGetValue(person.Id, out card), bot = known && card.Bot;
            if (bot)
                facts.Rank = "Bot";
            else if (known && card.Role != "user")
                facts.Rank = card.Role == "admin" ? "Admin" : "Staff";
            facts.Colour = Paint.Rank(facts.Rank);
            if (Settings.PlatePlatform.Value)
                facts.Platform = person.Mobile ? "Quest" : person.Vr ? "VR" : "Desktop";
            if (Settings.PlateNumber.Value)
                facts.Number = person.Id;
            if (Settings.PlateStats.Value)
                facts.Net = Paint.Net(person.Ping, person.Fps);
            if (Settings.PlateAvatar.Value)
                facts.Avatar = person.Release;
            float quiet = Guards.Quiet(person.Id);
            if (Settings.PlateLag.Value && !bot)
                facts.Quiet = quiet > 10 ? 2 : quiet > 2 ? 1 : 0;
            Extras.Said said;
            if (Extras.Bubbles.TryGetValue(person.Id, out said))
            {
                if (Time.unscaledTime < said.Until)
                    facts.Says = said.Text;
                else
                    Extras.Bubbles.Remove(person.Id);
            }

            return facts;
        }

        static void Build(Plate plate)
        {
            int layer = Art.Layer;
            var font = Art.Font;
            Art.Layer = plate.Contents.gameObject.layer;
            Art.Font = plate.Font ?? font;
            foreach (var o in plate.Ours)
                if (o != null)
                    UnityEngine.Object.Destroy(o);
            plate.Ours.Clear();
            plate.Rings.Clear();
            try
            {
                if (plate.Main != null)
                {
                    var ground = Art.Ground(plate.Main, High);
                    var c = Art.Hex(Spec.Back);
                    c.a = .82f;
                    ground.color = c;
                    plate.Ours.Add(ground.gameObject);
                    plate.Rise = Art.Rise(ground.transform, High);
                    plate.Ours.Add(plate.Rise.gameObject);
                    plate.Rings.Add(Art.Ring(plate.Rise.transform, High));
                }

                if (plate.Icon != null)
                    plate.Rings.Add(Art.Ring(plate.Icon, IconHigh));
                foreach (var ring in plate.Rings)
                    plate.Ours.Add(ring.gameObject);

                var all = Art.Box(plate.Contents.parent, "Plate", 0, 0, 0, High);
                all.anchorMin = all.anchorMax = all.pivot = new Vector2(.5f, .5f);
                all.anchoredPosition = Vector2.zero;
                plate.Top = Row(all, "", "", "star", null);
                plate.Low = Row(all, "", "", "");

                plate.Voice = Art.Box(all, "Voice", 0, 0, VoiceWide, VoiceHigh);
                plate.VoiceBack = Art.Fill(plate.Voice, VoiceHigh / 2, Color.clear);
                for (int i = 0; i < plate.Bars.Length; i++)
                {
                    var bar = Art.Box(plate.Voice, "Voice bar", 0, 0, 5, 5);
                    bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(.5f, .5f);
                    bar.anchoredPosition = new Vector2((i - 2) * 9, 0);
                    plate.Bars[i] = Art.Fill(bar, 2.5f, Color.clear);
                }

                plate.Voice.gameObject.SetActive(false);
                plate.Bubble = Art.Box(all, "Bubble", 0, 0, 100, 40);
                Art.Pane(plate.Bubble);
                plate.Says = Art.Text(
                    plate.Bubble, "", 0, 0, 100, 40, 17, Art.Bright, TextAlignmentOptions.Center, true, true);
                plate.Shown = "";
                plate.All = all;
            }
            finally
            {
                Art.Layer = layer;
                Art.Font = font;
            }
        }

        internal static List<Transform> Roots()
        {
            var r = new List<Transform>();
            foreach (var p in plates.Values)
                if (p.All != null && p.All.parent != null)
                    r.Add(p.All.parent);
            return r;
        }

        static Line Row(Transform to, params string[] icons)
        {
            var box = Art.Box(to, "Line", 0, 0, 100, LineHigh);
            var line = new Line { Box = box, Back = Art.Fill(box, LineHigh / 2, Color.white), Parts = new Part[icons.Length] };
            for (int i = 0; i < icons.Length; i++)
                line.Parts[i] = Words(box, 13, icons[i], icons[i] == "" ? 9 : 14, "ffffff");
            return line;
        }

        static Part Words(Transform to, float size, string icon, float iconSize, string colour)
        {
            var part = new Part { Size = icon == null ? 0 : iconSize };
            if (icon == "")
                part.Icon = Art.Fill(Art.Box(to, "Dot", 0, 0, iconSize, iconSize), iconSize / 2, Art.Hex(colour));
            else if (icon != null)
                part.Icon = Art.Picture(to, icon, 0, 0, iconSize, Art.Hex(colour));
            part.Word = Art.Text(to, "", 0, 0, 10, size + 12, size, Color.white, TextAlignmentOptions.Left, true);
            part.Word.richText = true;
            part.Word.overflowMode = TextOverflowModes.Overflow;
            return part;
        }

        static float Fill(Part part, string words)
        {
            bool on = !string.IsNullOrEmpty(words);
            part.Word.gameObject.SetActive(on);
            if (part.Icon != null)
                part.Icon.gameObject.SetActive(on);
            if (!on)
                return 0;
            part.Word.text = words;
            return (part.Size > 0 ? part.Size + 5 : 0) + Width(part.Word);
        }

        static void Put(Part part, float x, float middle, float wide)
        {
            if (wide <= 0)
                return;
            if (part.Icon != null)
                Place(part.Icon, x, middle - part.Size / 2, part.Size, part.Size);
            float skip = part.Size > 0 ? part.Size + 5 : 0, high = part.Word.fontSize * 1.8f;
            Place(part.Word, x + skip, middle - high / 2, wide - skip, high);
        }

        static void Set(Line line, float y, float left, Color back, params string[] words)
        {
            var widths = new float[line.Parts.Length];
            float all = 0;
            for (int i = 0; i < widths.Length; i++)
            {
                string colour = words[2 * i], text = words[2 * i + 1];
                if (line.Parts[i].Icon != null)
                    line.Parts[i].Icon.color = Art.Hex(colour);
                if ((widths[i] = Fill(line.Parts[i], text)) > 0)
                    all += widths[i] + (all > 0 ? Between : 0);
            }

            line.Box.gameObject.SetActive(all > 0);
            if (all <= 0)
                return;
            line.Back.color = back;
            Place(line.Box, Mathf.Max(left, -all / 2 - Pad), y, all + 2 * Pad, LineHigh);
            float x = Pad;
            for (int i = 0; i < widths.Length; i++)
            {
                Put(line.Parts[i], x, LineHigh / 2, widths[i]);
                x += widths[i] > 0 ? widths[i] + Between : 0;
            }
        }

        static void Write(Plate plate, Facts facts)
        {
            var tint = Settings.PlateRanks.Value ? Art.Hex(facts.Colour) : Art.Accent;
            foreach (var ring in plate.Rings)
                ring.color = tint;
            if (plate.Rise != null)
                plate.Rise.color = new Color(tint.r, tint.g, tint.b, .8f);

            var back = new Color(.03f, .03f, .08f, .72f);
            float top = -Out - Gap - LineHigh - (facts.Above ? GameLine : 0);
            Set(
                plate.Top, top, facts.Left, back, facts.Colour, Paint.C(facts.Colour, facts.Rank), "55cc55",
                Paint.Platform(facts.Platform), "f2d600", facts.Master ? Paint.C("f2d600", "Master") : "", "00ffec",
                facts.Number > 0 ? Paint.C("00ffec", "#" + facts.Number) : "");
            top -= 6 + VoiceHigh;
            Place(plate.Voice, -VoiceWide / 2, top, VoiceWide, VoiceHigh);
            Say(plate, facts.Says, top - 6);

            string free = facts.Avatar == "public" ? "00ff6e" : "ff3b3b", quiet = facts.Quiet > 1 ? "ff3b3b" : "ff8000";
            Set(
                plate.Low, High + Out + Gap + (facts.Below ? GameLine - Out : 0), facts.Left, back, "00cc00", facts.Net, free,
                facts.Avatar == "" ? "" : Paint.C(free, facts.Avatar == "public" ? "Public avatar" : "Private avatar"),
                quiet, facts.Quiet == 0 ? "" : Paint.C(quiet, facts.Quiet > 1 ? "Crashed" : "Lagging"));
        }

        static void Say(Plate plate, string words, float bottom)
        {
            plate.Bubble.gameObject.SetActive(words != "");
            if (words == "")
                return;
            plate.Says.text = words;
            float wide = Mathf.Min(plate.Says.GetPreferredValues(words, 9999, 0).x + 4, 320);
            float high = plate.Says.GetPreferredValues(words, wide, 0).y + 4;
            Place(plate.Bubble, -wide / 2 - 16, bottom - high - 16, wide + 32, high + 16);
            Place(plate.Says, 16, 8, wide, high);
        }

        static void Dance(Plate plate)
        {
            float t = Time.unscaledTime;
            plate.Level = Mathf.MoveTowards(
                plate.Level, plate.Talking ? 1 : 0, Time.unscaledDeltaTime * (plate.Talking ? 8 : 4));
            bool on = plate.Level > 0;
            if (plate.Voice.gameObject.activeSelf != on)
                plate.Voice.gameObject.SetActive(on);
            plate.VoiceBack.color = new Color(.1f, .11f, .16f, .75f * plate.Level);
            for (int i = 0; i < plate.Bars.Length; i++)
            {
                float wave = .5f + .5f * Mathf.Sin(t * (9 + i * 2.3f) + plate.Phase + i * 1.7f);
                float middle = 1 - Mathf.Abs(i - 2) / 5f;
                float high = 5 + 13 * plate.Level * Mathf.Lerp(.35f, 1, wave) * Mathf.Lerp(.6f, 1, middle);
                plate.Bars[i].rectTransform.sizeDelta = new Vector2(5, high);
                var c = Art.Accent;
                c.a = plate.Level;
                plate.Bars[i].color = c;
            }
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
