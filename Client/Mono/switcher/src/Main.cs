// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MonoSwitcher
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] a)
        {
            Func<string, string> arg = n => { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; };
            var picture = arg("--picture");
            bool first;
            using (var one = new Mutex(true, @"Local\MonoSwitcher" + (Environment.GetEnvironmentVariable("MONOSWITCHER_HOME") ?? "").Replace('\\', '/'), out first))
            {
                if (!first && picture == null)
                {
                    var there = FindWindow(null, "MonoSwitcher");
                    if (there != IntPtr.Zero)
                    {
                        ShowWindow(there, 9);
                        SetForegroundWindow(there);
                    }
                    return 0;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.DispatcherUnhandledException += (s, e) =>
                {
                    var log = Path.Combine(Path.GetTempPath(), "MonoSwitcher-error.txt");
                    try { File.WriteAllText(log, e.Exception.ToString()); } catch (Exception) { }
                    if (picture == null)
                        MessageBox.Show("Something went wrong: " + e.Exception.Message + "\n\nThe details are in " + log, "MonoSwitcher");
                    e.Handled = picture == null;
                };
                Library l;
                try { l = new Library(); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (picture == null)
                        MessageBox.Show("The list of versions couldn't be read or written: " + e.Message, "MonoSwitcher");
                    return 1;
                }
                var w = new Window1(l, arg("--pick"));
                if (picture != null)
                {
                    w.ShowActivated = w.ShowInTaskbar = false;
                    w.WindowStartupLocation = WindowStartupLocation.Manual;
                    w.Left = w.Top = -6000;
                    w.Ready += () =>
                    {
                        w.Demo(arg("--show"));
                        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                        t.Tick += (s, e) =>
                        {
                            t.Stop();
                            var c = (FrameworkElement)w.Content;
                            var r = new RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                            r.Render(c);
                            var p = new PngBitmapEncoder();
                            p.Frames.Add(BitmapFrame.Create(r));
                            using (var f = File.Create(picture))
                                p.Save(f);
                            w.Close();
                        };
                        t.Start();
                    };
                }
                return app.Run(w);
            }
        }

        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string n);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr w);
        [DllImport("user32")] static extern bool ShowWindow(IntPtr w, int how);
    }
}
