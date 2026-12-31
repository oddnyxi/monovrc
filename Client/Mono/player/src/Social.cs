using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mono.Player
{
    public sealed class Memory
    {
        public sealed class Seen1
        {
            public string Place, Name;
            public int Times;
            public float High;
            public int Many;
            public Thing Thing;
        }

        private readonly string _file;
        private readonly int _who;
        public readonly List<Seen1> All = new();

        public (int who, string name) Tip = (0, null);

        public Memory(string file, int who)
        {
            (_file, _who) = (file, who);
            foreach (var x in File.Exists(file) ? File.ReadAllLines(file).Select(l => l.Split('\t')).Where(x => x.Length == 5) : Enumerable.Empty<string[]>())
                All.Add(new Seen1 { Place = x[0], Name = x[1], Times = int.Parse(x[2]), High = float.Parse(x[3], CultureInfo.InvariantCulture), Many = int.Parse(x[4]) });
        }

        public Seen1 Find(string place, string name) => All.Find(x => x.Place == place && x.Name == name);

        public bool Learn(string place, Thing t, IEnumerable<Thing> around)
        {
            if (Words(t.Name) is not string name)
                return false;
            var s = Find(place, name);
            bool fresh = s == null;
            if (fresh)
                All.Add(s = new Seen1 { Place = place, Name = name });
            (s.Times, s.High, s.Thing) = (s.Times + 1, t.Hi.Y - t.Lo.Y, t);
            s.Many = around.Count(x => Words(x.Name) == name);
            File.WriteAllLines(_file, All.Select(x => string.Join("\t", x.Place, x.Name, x.Times, x.High.ToString("0.00", CultureInfo.InvariantCulture), x.Many)));
            return fresh;
        }

        public int Likes(string name)
        {
            uint h = 2166136261;
            foreach (char c in name + _who)
                h = (h ^ c) * 16777619;
            return (int)((h >> 8) % 5);
        }

        private static readonly HashSet<string> Junk = new("quad cube plane mesh sphere cylinder object group lod collider default new material mat obj polygon geo empty model root prefab text icon image panel canvas combined static batch glow bezier circle curve bool cutter shape face".Split(' '));

        public static string Words(string name)
        {
            name = Regex.Replace(name, @"\(.*?\)|\d+", " ");
            name = Regex.Replace(name, @"(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();
            var w = Regex.Split(name, @"[^a-z]+").Where(x => x.Length > 1).ToList();
            if (w.Count == 0 || w.Any(Junk.Contains))
                return null;
            var s = string.Join(" ", w.Take(3)).Replace("beertap", "beer tap").Replace("blackcat", "black cat").Replace("posterlight", "poster light");
            if (s.StartsWith("button"))
                s = "button";
            return s.Length < 3 || !s.Any("aeiouy".Contains) ? null : s;
        }

        public static bool Several(string name) => name.EndsWith("s") && !name.EndsWith("ss") || name.EndsWith("dice");
    }

    public static class Talk
    {
        public sealed record Line(bool First, string Text);

        private static readonly string[][] Minds =
        {
            new[] { "I love {it}.", "{It} {is} my favorite so far.", "I could look at {it} all day." },
            new[] { "{It} {is} nice.", "I like {it}.", "Good shape. I like that." },
            new[] { "{It} {is} a bit strange.", "I don't know what {it} {is} for.", "{It} looked back at me, I think." },
            new[] { "I walked past {it} at first.", "{It} {is} fine, I guess.", "I expected more." },
            new[] { "Not for me.", "{It} make{s} me nervous.", "I would put {it} somewhere else." }
        };

        private static string Fill(string s, string name)
        {
            bool n = Memory.Several(name);
            s = s.Replace("{It} looked", (n ? "They" : "It") + " looked").Replace("{It}", n ? "They" : "It").Replace("{is}", n ? "are" : "is").Replace("{s}", n ? "" : "s");
            return Regex.Replace(s, @"\{it\}(?= (are|is)\b)", n ? "they" : "it").Replace("{it}", n ? "them" : "it");
        }

        private static string Mind(Memory m, string name, Random dice)
        {
            var l = Minds[m.Likes(name)];
            return Fill(l[dice.Next(l.Length)], name);
        }

        private static string Fact(Memory.Seen1 x, Random dice)
        {
            int cm = (int)Math.Round(x.High * 20) * 5;
            var l = new List<string>();
            if (x.Many > 1)
                l.Add($"There are {x.Many} of them. I counted.");
            if (cm >= 5)
                l.Add(Fill($"{{It}} {{is}} about {(cm < 100 ? cm + " centimeters" : (cm / 100f).ToString("0.#", CultureInfo.InvariantCulture) + " meters")} high.", x.Name));
            return l.Count == 0 ? "" : l[dice.Next(l.Count)];
        }

        public static (List<Line> lines, Memory.Seen1 about, bool go)? Make(Memory a, int aWho, Memory b, int bWho, string place, HashSet<string> told, Random dice, Func<string, string> nice)
        {
            Line A(string s) => new(true, s.Trim());
            Line B(string s) => new(false, s.Trim());
            if (a.Tip.who == bWho && a.Find(place, a.Tip.name) is { } went)
            {
                a.Tip = (0, null);
                bool same = Math.Abs(a.Likes(went.Name) - b.Likes(went.Name)) < 2;
                return (new() { A($"I went to see the {went.Name}, like you said. {Mind(a, went.Name, dice)}"), B(same ? "See? I knew it." : "Oh. I see that differently.") }, went, false);
            }

            foreach (var x in a.All.OrderBy(x => x.Place == place ? 1 : b.Find(x.Place, x.Name) == null ? 0 : 2).ThenBy(_ => dice.Next()))
            {
                string key = aWho + ">" + bWho + ":" + x.Place + x.Name;
                if (told.Contains(key))
                    continue;
                told.Add(key);
                var y = b.Find(x.Place, x.Name);
                if (x.Place != place)
                {
                    if (y != null)
                        return (new() { A($"Do you remember the {x.Name} at {nice(x.Place)}?"), B("I do. " + Mind(b, x.Name, dice)) }, x, false);
                    return (new() { A($"At {nice(x.Place)} I saw {(Memory.Several(x.Name) ? "" : "aeiou".Contains(x.Name[0]) ? "an " : "a ")}{x.Name}. {Fact(x, dice)}"),
                        B((b.All.Any(z => z.Place == x.Place)
                            ? new[] { "I was there too, and I missed it!", "I must have walked right past it.", "Next time you show me." }
                            : new[] { "I want to see that too.", "Really? Take me there one day.", "And I was here the whole time." })[dice.Next(3)]) }, x, false);
                }

                if (y == null)
                    return (new() { A($"{new[] { "Have you seen", "Did you find", "Did you look at" }[dice.Next(3)]} the {x.Name} yet? {Fact(x, dice)}"),
                        B(new[] { "Not yet. I will go and look.", "No! Where? I am going.", "I missed that. Let me see." }[dice.Next(3)]) }, x, true);
                told.Add(bWho + ">" + aWho + ":" + x.Place + x.Name);
                bool one = Math.Abs(a.Likes(x.Name) - b.Likes(x.Name)) < 2;
                return (new() { A($"What do you think of the {x.Name}?"), B(Mind(b, x.Name, dice)),
                    A(one ? new[] { "Same here.", "I think so too.", "We agree, then." }[dice.Next(3)] : "Really? " + Mind(a, x.Name, dice)) }, x, false);
            }

            return null;
        }
    }
}
