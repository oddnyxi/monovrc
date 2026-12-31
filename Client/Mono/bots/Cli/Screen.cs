// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace NebulaLocal.Cli
{
    public sealed class Screen
    {
        private readonly object _lock = new();
        private readonly StringBuilder _line = new();
        private readonly List<string> _past = new();
        private int _at, _back;
        private bool _open, _secret;
        private readonly bool _color;
        public string Prompt = "> ";
        public Func<string, IEnumerable<string>> Complete = _ => Array.Empty<string>();
        public bool Live { get; } = !Console.IsInputRedirected && !Console.IsOutputRedirected;

        public Screen()
        {
            _color = !Console.IsOutputRedirected && Environment.GetEnvironmentVariable("NO_COLOR") == null;
        }

        private static int Width
        {
            get
            {
                try
                {
                    return Math.Max(20, Console.WindowWidth);
                }
                catch
                {
                    return 80;
                }
            }
        }

        public void Print(string text, ConsoleColor? color = null)
        {
            lock (_lock)
            {
                if (_open)
                    Wipe();
                if (_color && color is ConsoleColor c)
                {
                    Console.ForegroundColor = c;
                    Console.WriteLine(text);
                    Console.ResetColor();
                }
                else
                    Console.WriteLine(text);
                if (_open)
                    Draw();
            }
        }

        private static void Wipe() => Console.Write("\r" + new string (' ', Width - 1) + "\r");

        private void Draw()
        {
            var s = _secret ? new string ('*', _line.Length) : _line.ToString();
            int room = Math.Max(5, Width - Prompt.Length - 1), from = Math.Max(0, _at - room + 1);
            var seen = s.Substring(from, Math.Min(room, s.Length - from));
            Wipe();
            Console.Write(Prompt + seen);
            int left = seen.Length - (_at - from);
            if (left > 0)
                Console.Write(new string ('\b', left));
        }

        public string Read(bool secret = false)
        {
            if (!Live)
                return Console.ReadLine();
            lock (_lock)
            {
                _line.Clear();
                _at = 0;
                _back = _past.Count;
                _secret = secret;
                _open = true;
                Draw();
            }

            while (true)
            {
                var k = Console.ReadKey(true);
                lock (_lock)
                {
                    switch (k.Key)
                    {
                        case ConsoleKey.Enter:
                            _open = false;
                            Console.WriteLine();
                            var done = _line.ToString();
                            if (
                                !secret
                                    && done.Trim() != ""
                                    && (_past.Count == 0 || _past[^1] != done)
                                    && !done.TrimStart()
                                    .StartsWith("login ") && !done.TrimStart()
                                    .StartsWith("register ") && !done.TrimStart()
                                    .StartsWith("key "))
                                _past.Add(done);
                            return done;
                        case ConsoleKey.Backspace:
                            if (_at > 0)
                                _line.Remove(--_at, 1);
                            break;
                        case ConsoleKey.Delete:
                            if (_at < _line.Length)
                                _line.Remove(_at, 1);
                            break;
                        case ConsoleKey.LeftArrow:
                            if (_at > 0)
                                _at--;
                            break;
                        case ConsoleKey.RightArrow:
                            if (_at < _line.Length)
                                _at++;
                            break;
                        case ConsoleKey.Home:
                            _at = 0;
                            break;
                        case ConsoleKey.End:
                            _at = _line.Length;
                            break;
                        case ConsoleKey.Escape:
                            _line.Clear();
                            _at = 0;
                            break;
                        case ConsoleKey.UpArrow:
                            if (!secret && _back > 0)
                                Put(_past[--_back]);
                            break;
                        case ConsoleKey.DownArrow:
                            if (!secret && _back < _past.Count)
                                Put(++_back == _past.Count ? "" : _past[_back]);
                            break;
                        case ConsoleKey.Tab:
                            if (!secret)
                                Tab();
                            break;
                        default:
                            if (k.Key == ConsoleKey.D && k.Modifiers == ConsoleModifiers.Control && _line.Length == 0)
                            {
                                _open = false;
                                Console.WriteLine();
                                return null;
                            }

                            if (k.KeyChar >= ' ')
                                _line.Insert(_at++, k.KeyChar);
                            break;
                    }

                    Draw();
                }
            }
        }

        private void Put(string s)
        {
            _line.Clear().Append(s);
            _at = s.Length;
        }

        private void Tab()
        {
            var typed = _line.ToString();
            var hits = Complete(typed).Where(x => x.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0)
                return;
            var same = hits[0];
            foreach (var h in hits)
                while (!h.StartsWith(same, StringComparison.OrdinalIgnoreCase))
                    same = same[..^1];
            if (hits.Count > 1 && same.Length <= typed.Length)
            {
                Wipe();
                Console.WriteLine(string.Join("  ", hits));
            }
            else
                Put(hits.Count == 1 ? hits[0] + " " : same);
        }
    }
}
