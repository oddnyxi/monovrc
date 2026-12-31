// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace MonoSwitcher
{
    public class Window1 : Window
    {
        readonly Library lib;
        readonly Grid all = new Grid(), side = new Grid(), sheet = new Grid { Visibility = Visibility.Collapsed };
        readonly StackPanel list = new StackPanel();
        readonly TextBlock said = Look.Text("", 15, null, false, true);
        readonly Border note;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }, quiet = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) }, watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        List<Row> rows = new List<Row>();
        string chosen, wanted, open = "";
        Job job;
        string starting;
        DateTime until;
        public event Action Ready;

        TextBlock jobPercent, jobText, jobRate;
        Border jobBar;
        Image jobCode;
        StackPanel jobScan;
        Code shownCode;

        public Window1(Library l, string pick)
        {
            lib = l;
            wanted = pick;
            Title = "MonoSwitcher";
            Width = Math.Min(1180, SystemParameters.WorkArea.Width - 20);
            Height = Math.Min(760, SystemParameters.WorkArea.Height - 20);
            MinWidth = 900;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            UseLayoutRounding = true;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 84, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            Icon = BitmapFrame.Create(new MemoryStream(Edition.Resource("icon")), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Look.Into(Resources);
            Background = Look.Of("Back");
            Foreground = Look.Bright;

            note = new Border { CornerRadius = new CornerRadius(8), Background = Look.Of("Top"), BorderBrush = Look.Of("Accent"), BorderThickness = new Thickness(1.5), Padding = new Thickness(18, 12, 18, 13), Child = said, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, MaxWidth = 620, Margin = new Thickness(0, 20, 0, 0), Opacity = 0, IsHitTestVisible = false };
            Build();
            Content = all;
            tick.Tick += (s, e) => Progress();
            quiet.Tick += (s, e) => { quiet.Stop(); Fade(note, 0); };
            watch.Tick += (s, e) => Watch();
            KeyDown += (s, e) => { if (e.Key == Key.Escape && sheet.Visibility == Visibility.Visible) Hide(); };
            Closing += (s, e) => { if (job != null) job.Stop = true; };
            Loaded += (s, e) => Begin();
        }

        async void Begin()
        {
            rows = lib.Rows();
            await Task.Run(() =>
            {
                foreach (var v in lib.All)
                    v.Look();
                lib.Live = Steam.Now();
            });
            foreach (var v in lib.All)
                lib.Keep(v);
            lib.Save();
            rows = lib.Rows();
            var r = wanted == null ? null : rows.FirstOrDefault(x => x.Key == wanted || x.Key == "b" + wanted);
            chosen = (r ?? rows.Where(x => !x.Steam && x.Now.Ready).OrderByDescending(x => x.Now.Used).FirstOrDefault() ?? rows[0]).Key;
            open = string.Join("|", Game.Running());
            Draw(false);
            watch.Start();
            Ready?.Invoke();
            await Task.Run(() => lib.Measure());
            if (job == null)
                Side();
        }

        Row Now { get { return rows.FirstOrDefault(r => r.Key == chosen) ?? rows.FirstOrDefault(); } }

        void Build()
        {
            all.Background = Look.Of("Back");
            all.RowDefinitions.Add(new RowDefinition { Height = new GridLength(84) });
            all.RowDefinitions.Add(new RowDefinition());
            all.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(408) });
            all.ColumnDefinitions.Add(new ColumnDefinition());

            var lines = new Canvas { ClipToBounds = true, IsHitTestVisible = false, Opacity = .16 };
            for (int i = 0; i < 26; i++)
            {
                var n = new Line { X1 = 1500 - i * 26, Y1 = -20, X2 = 1080 - i * 26, Y2 = 1400, StrokeThickness = 1.2, Stroke = Look.Of("Accent"), Opacity = 1 - i / 26.0 };
                lines.Children.Add(n);
            }
            Grid.SetColumnSpan(lines, 2);
            Grid.SetRowSpan(lines, 2);
            all.Children.Add(lines);

            var head = new DockPanel { LastChildFill = false }.At(28, 0, 14);
            Grid.SetColumnSpan(head, 2);
            all.Children.Add(head);
            head.Children.Add(Look.Sign);
            var word = Look.Text("M O N O", 27, null, true).At(12, 0);
            word.VerticalAlignment = VerticalAlignment.Center;
            word.Foreground = Look.Of("Accent");
            head.Children.Add(word);
            var rest = Look.Text("SWITCHER", 15, Look.Dim, true).At(16, 6);
            rest.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(rest);
            foreach (var x in new[] { new { S = "M1,1 L13,13 M13,1 L1,13", N = "Close", A = new Action(Close) }, new { S = "M1,7 L13,7", N = "Minimize", A = new Action(() => WindowState = WindowState.Minimized) } })
            {
                var b = new Button { Width = 46, Height = 40, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
                var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(x.S), StrokeThickness = 1.8, Width = 14, Height = 14 };
                p.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { Source = b });
                b.Content = p;
                b.SetResourceReference(StyleProperty, "Bare");
                System.Windows.Automation.AutomationProperties.SetName(b, x.N);
                WindowChrome.SetIsHitTestVisibleInChrome(b, true);
                var act = x.A;
                b.Click += (s, e) => act();
                DockPanel.SetDock(b, Dock.Right);
                head.Children.Add(b);
            }

            var left = new Grid().At(28, 8, 0, 28).In(all, 0, 1);
            left.RowDefinitions.Add(new RowDefinition());
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }.In(left);
            var keys = new Grid().At(0, 14).In(left, 0, 1);
            keys.ColumnDefinitions.Add(new ColumnDefinition());
            keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            keys.ColumnDefinitions.Add(new ColumnDefinition());
            Look.Key("Get a version", Adding).In(keys);
            Look.Key("Use a folder", Pick).In(keys, 2);

            var back = new Border { CornerRadius = new CornerRadius(14, 14, 14, 44), BorderThickness = new Thickness(1.5), BorderBrush = Look.Of("Edge") }.At(24, 8, 28, 28).In(all, 1, 1);
            var fill = new Grid();
            fill.Children.Add(new Border { CornerRadius = new CornerRadius(13, 13, 13, 43), Background = Look.Of("Deep"), Opacity = .82 });
            fill.Children.Add(side.At(36, 28, 36, 32));
            back.Child = fill;

            foreach (var x in new FrameworkElement[] { sheet, note })
            {
                Grid.SetColumnSpan(x, 2);
                Grid.SetRowSpan(x, 2);
                all.Children.Add(x);
            }
            var edge = new Border { BorderBrush = Look.Of("Edge"), BorderThickness = new Thickness(1), IsHitTestVisible = false };
            Grid.SetColumnSpan(edge, 2);
            Grid.SetRowSpan(edge, 2);
            all.Children.Add(edge);
        }

        static void Fade(UIElement e, double to, int ms = 180)
        {
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
        }

        void Say(string s)
        {
            said.Text = s;
            Fade(note, 1);
            quiet.Stop();
            quiet.Start();
        }

        void Draw(bool slowly = true)
        {
            list.Children.Clear();
            for (int i = 0; i < rows.Count; i++)
                list.Children.Add(Line(rows[i], i == 0, i == rows.Count - 1));
            Side();
            var v = Now.Now;
            Look.Wear(v == null ? "" : v.Main, v == null ? "" : v.Second, slowly);
        }

        UIElement Line(Row r, bool first, bool last)
        {
            var g = new Grid { Height = 82 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            new Rectangle { Width = 2, Fill = Look.Of("Edge"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, first ? 41 : 0, 12, last ? 41 : 0) }.In(g);
            bool on = !r.Steam && r.Now.Ready && r.Now.Edition != null && r.Now.Has != null && r.Now.Mono;
            var dot = new Ellipse { Width = 16, Height = 16, StrokeThickness = 2.5, Stroke = on ? Look.Of("Accent") : Look.Of("Low"), Fill = on ? Look.Of("Accent") : Look.Of("Back"), Margin = new Thickness(0, 0, 12, 0) }.In(g);
            if (IsOpen(r))
                dot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, .25, TimeSpan.FromMilliseconds(800)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            var words = new StackPanel();
            words.Children.Add(Look.Text(r.Steam ? "Newest VRChat" : r.Now.Name, 20, r.Steam || r.Now.Ready ? null : Look.Dim, true));
            words.Children.Add(Look.Text(Under(r), 14, Look.Dim).At(0, 2));
            var b = new RadioButton { Content = words, IsChecked = r.Key == chosen, GroupName = "versions", Height = 72, Cursor = Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(b, r.Steam ? "Newest VRChat" : r.Now.Name);
            b.SetResourceReference(StyleProperty, "Row");
            b.Checked += (s, e) =>
            {
                chosen = r.Key;
                Side();
                Look.Wear(r.Steam ? "" : r.Now.Main, r.Steam ? "" : r.Now.Second, true);
            };
            b.In(g, 1).At(0, 0, 10);
            return g;
        }

        string Under(Row r)
        {
            if (IsOpen(r))
                return "Open now";
            if (r.Steam)
                return lib.Live == "" ? "Through Steam, without MONO" : lib.Live;
            var v = r.Now;
            if (job != null && job.Of == v)
                return "On its way";
            if (v.Partial)
                return "Partly downloaded";
            if (!v.Ready)
                return "Not downloaded";
            return (v.Edition == null ? v.Nebula ? "Nebula" : "Without MONO" : v.Has == null ? "MONO isn't in it yet" : !v.Mono ? "MONO is off" : "MONO " + v.Has) + Ago(v.Used);
        }

        static string Ago(long at)
        {
            if (at == 0)
                return "";
            var d = (DateTime.Today - DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.Date).Days;
            return ", played " + (d <= 0 ? "today" : d == 1 ? "yesterday" : d < 31 ? d + " days ago" : d < 61 ? "last month" : d / 30 + " months ago");
        }

        bool IsOpen(Row r)
        {
            return !r.Steam && r.Copies.Any(IsOpen);
        }

        bool IsOpen(Version v)
        {
            return open.Split('|').Any(p => string.Equals(p, v.Exe, StringComparison.OrdinalIgnoreCase));
        }

        void Side()
        {
            side.Children.Clear();
            side.RowDefinitions.Clear();
            side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            side.RowDefinitions.Add(new RowDefinition());
            side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            jobPercent = null;
            var r = Now;
            if (r == null)
                return;
            var v = r.Now;
            var top = new StackPanel().In(side);
            top.Children.Add(Look.Text(r.Steam ? "Newest VRChat" : v.Name, 46, null, true));
            top.Children.Add(Look.Text(r.Steam ? lib.Live == "" ? "The one Steam keeps up to date" : lib.Live + ", kept up to date by Steam" : v.Build > 0 ? "Build " + v.Build : "Its build shows once it's here", 16, Look.Dim).At(2, 0));
            var mid = new StackPanel().At(0, 24, 0, 16);
            new ScrollViewer { Content = mid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }.In(side, 0, 1);
            var low = new Grid().In(side, 0, 2);

            if (r.Steam)
            {
                mid.Children.Add(Words("This opens VRChat the normal way, through Steam and with its anti-cheat. MonoSwitcher changes nothing in it."));
                Play(low, "Play", () => Try(Game.Live));
                return;
            }
            if (job != null && job.Of == v)
            {
                Working(mid, low);
                return;
            }
            if (!v.Ready)
            {
                Missing(v, mid, low);
                return;
            }

            var e = v.Edition;
            if (e != null)
            {
                mid.Children.Add(Look.Switch("MONO" + (v.Has != null ? " " + v.Has : ""), v.Mono ? v.Has != null ? "On, on your own server" : "Gets put in when you press the button below" : "Off, the game runs as it came", v.Mono, on => { v.Mono = on; Kept(v); }));
                if (v.Mono && e.Newer(v))
                    mid.Children.Add(Card("MONO " + e.Packed + " is ready for this version", "Your settings stay as they are", "Update", () => Work(v, j => e.Put(lib, v, j), "MONO " + e.Packed + " is in")));
            }
            else if (v.Nebula)
                mid.Children.Add(Look.Switch("Nebula", v.Mono ? "On. There's no MONO for this version" : "Off, the game runs as it came", v.Mono, on => { v.Mono = on; Kept(v); }));
            else
                mid.Children.Add(Card("No MONO for this version", v.Closed ? "The list of its game code can't be read the usual way" : "MONO is made for 2018.4.4p4, 2022.2.1 and 2025.1.1p1"));
            mid.Children.Add(Look.Switch("VR", v.Vr ? "On, in your headset" : "Off, on your screen", v.Vr, on => { v.Vr = on; Kept(v); }).At(0, 10));
            mid.Children.Add(Card(r.Copies.Count > 1 ? "Folder " + (r.Copies.IndexOf(v) + 1) + " of " + r.Copies.Count : "Folder", Short(v.Dir), r.Copies.Count > 1 ? "Change" : null, () => Folders(r)).At(0, 10));
            if (v.Size > 0)
                mid.Children.Add(Look.Text(Files.Size(v.Size) + " on your drive" + (v.Size - v.Alone > 1000000 ? ", " + Files.Size(v.Size - v.Alone) + " of it shared with other versions" : ""), 14, Look.Dim).At(2, 14));

            var how = Game.Will(v);
            low.ColumnDefinitions.Add(new ColumnDefinition());
            low.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            low.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (IsOpen(v))
                Play(low, "Go to the game", () => Game.Front(v));
            else if (starting == v.Dir && DateTime.Now < until)
                Play(low, "Starting…", null);
            else if (how == Game.How.Mono)
                Play(low, v.Has == null ? "Put MONO in and play" : "Play", () => Start(v));
            else if (how == Game.How.Nebula)
                Play(low, "Play", () => Start(v));
            else
                Play(low, "Play without MONO", () => Ask("Play without MONO?", "Then nothing points the game at your own server. It goes to VRChat's servers and may send them the sign-in it saved for yours.", "Play anyway", () => Start(v)));
            Look.Key("Open folder", () => Process.Start("explorer.exe", "\"" + v.Dir + "\""), false, 68).In(low, 1).At(10);
            Look.Key("Remove", () => Remove(v), false, 68).In(low, 2).At(10);
        }

        void Play(Grid low, string s, Action act)
        {
            var b = Look.Key(s, act ?? (() => { }), true, 68).In(low);
            b.IsEnabled = act != null && (job == null || job.Over);
        }

        static TextBlock Words(string s)
        {
            var t = Look.Text(s, 17, null, false, true);
            t.LineHeight = 26;
            return t;
        }

        static Border Card(string name, string about, string key = null, Action act = null)
        {
            var d = new DockPanel();
            if (key != null)
            {
                var b = Look.Key(key, act, false, 42).At(16);
                DockPanel.SetDock(b, Dock.Right);
                d.Children.Add(b);
            }
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Look.Text(name, 17, null, true));
            var t = Look.Text(about, 14, Look.Dim).At(0, 3);
            t.ToolTip = about;
            s.Children.Add(t);
            d.Children.Add(s);
            return new Border { CornerRadius = new CornerRadius(8), Background = Look.Of("Card"), Padding = new Thickness(20, 12, 20, 13), MinHeight = 74, Child = d };
        }

        static string Short(string p)
        {
            foreach (var x in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.UserProfile })
            {
                var d = Environment.GetFolderPath(x);
                if (d != "" && p.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase))
                    return (x == Environment.SpecialFolder.UserProfile ? "" : Path.GetFileName(d) + "\\") + p.Substring(d.Length + 1);
            }
            return p;
        }

        void Kept(Version v)
        {
            lib.Keep(v);
            lib.Save();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(170) };
            t.Tick += (s, e) => { t.Stop(); Draw(); };
            t.Start();
        }

        void Missing(Version v, StackPanel mid, Grid low)
        {
            if (v.Manifest == "")
            {
                mid.Children.Add(Words("Got this one already? Show me its folder and it's ready. It stays where it is."));
                Play(low, "Use a folder", Pick);
                return;
            }
            var near = lib.All.Where(x => x.Ready && x != v).OrderBy(x => Math.Abs(x.Build - v.Build)).FirstOrDefault();
            mid.Children.Add(Words(v.Partial ? "This one is partly here. It goes on where it stopped." : near != null ? "What's the same as in " + near.Name + " is taken from there. Only the rest gets downloaded." : "The first version comes whole, about a gigabyte. After that, others only bring what's different."));
            mid.Children.Add(Words(lib.Account == "" ? "It comes from Steam, with your own account. You sign in by scanning a code, never with a password." : "It comes from Steam, signed in as " + lib.Account + ".").At(0, 14));
            try { mid.Children.Add(Look.Text(Files.Size(new DriveInfo(Path.GetPathRoot(lib.Root)).AvailableFreeSpace) + " free on your drive", 14, Look.Dim).At(0, 16)); }
            catch (Exception e) when (e is IOException || e is ArgumentException) { }
            if (lib.Account != "")
                mid.Children.Add(Look.Key("Use another Steam account", () => { lib.Account = ""; lib.Set("steam", ""); Side(); }).At(0, 18));
            low.ColumnDefinitions.Add(new ColumnDefinition());
            low.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Play(low, v.Partial ? "Go on" : "Download", () => Work(v, j => Steam.Download(lib, v, j), null));
            Look.Key("Remove", () => Remove(v), false, 68).In(low, 1).At(10);
        }

        void Working(StackPanel mid, Grid low)
        {
            jobScan = new StackPanel { Visibility = Visibility.Collapsed };
            jobCode = new Image { Width = 200, Height = 200 };
            RenderOptions.SetBitmapScalingMode(jobCode, BitmapScalingMode.NearestNeighbor);
            jobScan.Children.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(12), Padding = new Thickness(18), HorizontalAlignment = HorizontalAlignment.Center, Child = jobCode });
            var t = Look.Text("Open the Steam app on your phone, tap the shield, then \"Scan a QR code\". Your password never comes near this program.", 15, Look.Dim, false, true).At(0, 14);
            t.TextAlignment = TextAlignment.Center;
            jobScan.Children.Add(t);
            mid.Children.Add(jobScan);
            jobPercent = Look.Text("", 76, null, true).At(0, 40);
            jobPercent.HorizontalAlignment = HorizontalAlignment.Center;
            mid.Children.Add(jobPercent);
            jobText = Look.Text("", 18, null, true, true).At(0, 10);
            jobText.TextAlignment = TextAlignment.Center;
            mid.Children.Add(jobText);
            var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Look.Of("Edge") }.At(0, 22);
            jobBar = new Border { CornerRadius = new CornerRadius(4), Background = Look.Of("Accent"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            track.Child = jobBar;
            mid.Children.Add(track);
            jobRate = Look.Text("", 14, Look.Dim).At(0, 10);
            jobRate.HorizontalAlignment = HorizontalAlignment.Center;
            mid.Children.Add(jobRate);
            shownCode = null;
            Look.Key("Stop", () => { job.Stop = true; job.Say("Stopping"); }, false, 68).In(low);
            Progress();
        }

        void Progress()
        {
            var j = job;
            if (j == null || jobPercent == null)
                return;
            var c = j.Code;
            double p = j.Percent;
            jobScan.Visibility = c != null ? Visibility.Visible : Visibility.Collapsed;
            jobPercent.Visibility = c == null && p >= 0 ? Visibility.Visible : Visibility.Collapsed;
            jobPercent.Text = (int)p + "%";
            jobText.Text = j.Text;
            jobText.Visibility = c == null ? Visibility.Visible : Visibility.Collapsed;
            jobRate.Text = p >= 0 && j.Rate > 50000 ? Files.Size(j.Rate) + " a second" : "";
            var track = (Border)jobBar.Parent;
            track.Visibility = c == null ? Visibility.Visible : Visibility.Collapsed;
            jobBar.Width = Math.Max(0, track.ActualWidth * Math.Min(100, Math.Max(0, p)) / 100);
            if (c == null || c == shownCode)
                return;
            shownCode = c;
            var b = new byte[c.Side * c.Side];
            for (int i = 0; i < b.Length; i++)
                b[i] = (byte)(c.Dark[i] ? 0 : 255);
            jobCode.Source = BitmapSource.Create(c.Side, c.Side, 96, 96, PixelFormats.Gray8, null, b, c.Side);
        }

        async void Work(Version v, Action<Job> act, string done, Action after = null)
        {
            if (job != null)
            {
                Say("One at a time: something is still on its way.");
                return;
            }
            var j = job = new Job { Of = v };
            Draw();
            tick.Start();
            string bad = null;
            try { await Task.Run(() => act(j)); }
            catch (OperationCanceledException) { bad = ""; }
            catch (Trouble e) { bad = e.Message; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { bad = "That didn't work: " + e.Message; }
            tick.Stop();
            job = null;
            j.Over = true;
            await Task.Run(() => v.Look());
            rows = lib.Rows();
            Draw();
            if (bad == null)
            {
                if (done != null || j.Done != null)
                    Say(done ?? j.Done);
                after?.Invoke();
            }
            else if (bad != "")
                Say(bad);
            await Task.Run(() => lib.Measure());
            if (job == null)
                Side();
        }

        void Start(Version v)
        {
            if (Game.Will(v) == Game.How.Mono)
                Work(v, j => v.Edition.Put(lib, v, j), null, () => Go(v));
            else
                Go(v);
        }

        void Go(Version v)
        {
            var other = lib.All.FirstOrDefault(x => x != v && IsOpen(x));
            Try(() =>
            {
                Game.Start(v);
                v.Used = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                lib.Keep(v);
                lib.Save();
                starting = v.Dir;
                until = DateTime.Now.AddSeconds(12);
                if (other != null)
                    Say(other.Name + " is open too. Two at once need a lot of memory.");
                else if (v.Edition != null && v.Edition.Build != 689 && v.Mono && !Directory.Exists(v.In(@"MelonLoader\Il2CppAssemblies")) && !Directory.Exists(v.In(@"MelonLoader\Managed")))
                    Say("The first start takes a few minutes while MelonLoader gets the game ready. Leave its window open.");
            });
            Draw();
        }

        void Try(Action a)
        {
            try { a(); }
            catch (Trouble e) { Say(e.Message); }
        }

        void Watch()
        {
            var now = string.Join("|", Game.Running());
            bool over = starting != null && DateTime.Now >= until;
            if (now == open && !over)
                return;
            open = now;
            starting = null;
            if (job == null)
                Draw();
        }

        void Pick()
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose the folder that has VRChat.exe in it", ShowNewFolderButton = false })
            {
                if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                    return;
                Try(() =>
                {
                    var v = lib.Adopt(d.SelectedPath);
                    rows = lib.Rows();
                    var r = rows.First(x => x.Copies.Contains(v));
                    lib.Choose(r, v);
                    r.Now = v;
                    chosen = r.Key;
                    Draw();
                    Say("Added. It stays where it is.");
                });
            }
        }

        StackPanel Sheet(string name, string about)
        {
            sheet.Children.Clear();
            var veil = new Border { Background = Brushes.Black, Opacity = .66 };
            veil.MouseLeftButtonDown += (s, e) => Hide();
            WindowChrome.SetIsHitTestVisibleInChrome(veil, true);
            sheet.Children.Add(veil);
            var p = new StackPanel();
            p.Children.Add(Look.Text(name, 28, null, true, true));
            p.Children.Add(Look.Text(about, 16, Look.Dim, false, true).At(0, 8, 0, 22));
            sheet.Children.Add(new Border { Width = 560, CornerRadius = new CornerRadius(14, 14, 14, 40), Background = Look.Of("Top"), BorderBrush = Look.Of("Accent"), BorderThickness = new Thickness(1.5), Padding = new Thickness(40, 34, 40, 36), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Child = p });
            sheet.Opacity = 0;
            sheet.Visibility = Visibility.Visible;
            Fade(sheet, 1, 130);
            KeyboardNavigation.SetTabNavigation(sheet, KeyboardNavigationMode.Cycle);
            return p;
        }

        new void Hide()
        {
            sheet.Visibility = Visibility.Collapsed;
        }

        Grid Pair(string no, string yes, Action act)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            Look.Key(no, Hide, false, 56).In(g);
            var b = Look.Key(yes, act, true, 56).In(g, 2);
            b.FontSize = 18;
            return g;
        }

        void Ask(string name, string about, string yes, Action act)
        {
            var p = Sheet(name, about);
            var g = Pair("Cancel", yes, () => { Hide(); act(); });
            p.Children.Add(g);
            g.Children[0].Focus();
        }

        void Remove(Version v)
        {
            if (IsOpen(v))
            {
                Say("Close the game first.");
                return;
            }
            if (job != null && job.Of == v)
                return;
            Action gone = () =>
            {
                try { lib.Remove(v); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { v.Look(); Say("Not everything could be deleted: " + e.Message); }
                rows = lib.Rows();
                Draw();
            };
            if (v.Own || !Directory.Exists(v.Dir))
                Ask("Take " + v.Name + " off the list?", v.Own ? "The folder stays where it is: " + Short(v.Dir) : "Nothing of it is on your drive.", "Take it off", gone);
            else
                Ask("Delete " + v.Name + "?", "This deletes the whole folder with its mods and settings, and can't be undone: " + Short(v.Dir), "Delete it", gone);
        }

        void Folders(Row r)
        {
            var p = Sheet("Which folder?", "You have this version more than once.");
            foreach (var c in r.Copies)
            {
                var v = c;
                var w = new StackPanel();
                w.Children.Add(Look.Text(v.Own ? Path.GetFileName(v.Dir) : "Downloaded copy", 16, null, true));
                w.Children.Add(Look.Text((v.Has != null ? "MONO " + v.Has : "Without MONO") + ", " + Short(v.Dir), 13, Look.Dim).At(0, 2));
                var b = new RadioButton { Content = w, Height = 66, IsChecked = v == r.Now, Cursor = Cursors.Hand }.At(0, 0, 0, 10);
                System.Windows.Automation.AutomationProperties.SetName(b, Path.GetFileName(v.Dir));
                b.SetResourceReference(StyleProperty, "Row");
                b.Checked += (s, e) =>
                {
                    r.Now = v;
                    lib.Choose(r, v);
                    Hide();
                    Draw();
                };
                p.Children.Add(b);
            }
            p.Children.Add(Look.Key("Close", Hide));
        }

        void Adding()
        {
            var p = Sheet("Get a version", "Every version on Steam has a manifest number. SteamDB lists them by date once you sign in there.");
            var box = new TextBox { FontSize = 20, Height = 54, Foreground = Look.Bright, CaretBrush = Look.Of("Accent"), SelectionBrush = Look.Of("Accent") };
            System.Windows.Automation.AutomationProperties.SetName(box, "Manifest number");
            p.Children.Add(box);
            var bad = Look.Text("", 14, Look.Of("Pale"), false, true).At(2, 8, 0, 12);
            p.Children.Add(bad);
            p.Children.Add(Look.Key("Open the list on SteamDB", () => Process.Start(new ProcessStartInfo("https://steamdb.info/depot/438101/manifests/") { UseShellExecute = true })).At(0, 0, 0, 12));
            Action add = () =>
            {
                try
                {
                    var v = lib.Add(box.Text);
                    v.Look();
                    rows = lib.Rows();
                    chosen = rows.First(r => r.Copies.Contains(v)).Key;
                    Hide();
                    Draw();
                }
                catch (Trouble e) { bad.Text = e.Message; }
            };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) add(); };
            p.Children.Add(Pair("Cancel", "Add it", add));
            box.Focus();
        }

        public void Demo(string what)
        {
            var r = Now;
            if (what == "add")
                Adding();
            else if (what == "folders" && !r.Steam)
                Folders(r);
            else if (what == "plain")
                Ask("Play without MONO?", "Then nothing points the game at your own server. It goes to VRChat's servers and may send them the sign-in it saved for yours.", "Play anyway", () => { });
            else if (what == "remove" && !r.Steam)
                Remove(r.Now);
            else if (what == "load" || what == "code")
            {
                job = new Job { Of = r.Now, Rate = 8400000 };
                job.Say(what == "load" ? "Downloading" : "Scan it with the Steam app", what == "load" ? 42 : -1);
                if (what == "code")
                    job.Code = new Code { Side = 25, Dark = Enumerable.Range(0, 625).Select(i => i * 7919 % 13 < 6).ToArray() };
                Draw();
                tick.Start();
            }
            else if (what == "missing")
            {
                r.Now.Ready = false;
                r.Now.Manifest = "1831754904438111685";
                Draw();
            }
        }
    }
}
