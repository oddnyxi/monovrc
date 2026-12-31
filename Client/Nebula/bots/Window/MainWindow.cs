// SPDX-License-Identifier: GPL-3.0-only
#if WINDOW
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace NebulaLocal.Window
{
    public sealed class MainWindow : Form
    {
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [
            DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr FindWindow(string cls, string title);
        private const string Caption = "Nebula Bots";
        private readonly string _url, _data, _place;
        private readonly WebView2 _web = new WebView2();

        public static void UseConsole()
        {
            if (!AttachConsole(-1)) return;
            Console.SetOut(
                new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true })
                ; Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
        }

        private static Mutex _one;
        public static bool OnlyOne()
        {
            bool first; _one = new Mutex(true, "NebulaBots.Panel", out first); if (first) return true;
            IntPtr w = FindWindow(null, Caption); if (w != IntPtr.Zero) SetForegroundWindow(w);
            return false;
        }

        public static void Run(string url, string dataDir, bool minimized = false)
        {
            Application.EnableVisualStyles();
            var w = new MainWindow(url, dataDir); if (minimized) w.WindowState = FormWindowState.Minimized;
            Application.Run(w);
        }

        private MainWindow(string url, string dataDir)
        {
            _url = url; _data = dataDir; _place = Path.Combine(dataDir, "window.txt");
            Text =
                Caption; BackColor =
                    Color.Black; MinimumSize =
                        new Size(760, 560); Size = new Size(1280, 860); StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Restore();
            _web.Dock = DockStyle.Fill; _web.DefaultBackgroundColor = BackColor; Controls.Add(_web);
            Load += async delegate { await Open(); };
            FormClosing += delegate { Remember(); };
        }
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e); int on = 1; try { DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
        }

        private async System.Threading.Tasks.Task Open()
        {
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(_data, "webview"));
                await _web.EnsureCoreWebView2Async(env);
                var s =
                    _web.CoreWebView2.Settings; s.AreDefaultContextMenusEnabled =
                        false; s.IsStatusBarEnabled =
                            false; s.IsZoomControlEnabled =
                                true; s.IsPasswordAutosaveEnabled = false; s.IsGeneralAutofillEnabled = false;
                _web.CoreWebView2.NewWindowRequested += delegate (
                    object o, CoreWebView2NewWindowRequestedEventArgs a) { a.Handled = true; };
                _web.CoreWebView2.NavigationStarting += delegate (
                    object o, CoreWebView2NavigationStartingEventArgs a)
                    { if (!a.Uri.StartsWith(_url)) a.Cancel = true; };
                _web.CoreWebView2.PermissionRequested += delegate (object o, CoreWebView2PermissionRequestedEventArgs a) {
                    a.State = a.PermissionKind == CoreWebView2PermissionKind.ClipboardRead
                        ? CoreWebView2PermissionState.Allow
                        : CoreWebView2PermissionState.Deny;
                };
                _web.CoreWebView2.NavigationCompleted += async delegate
                {
                    await System.Threading.Tasks.Task.Delay(3000);
                    try {
                        if (await _web.CoreWebView2.ExecuteScriptAsync("!!window.nebulaReady") != "true") MessageBox.Show(
                            this,
                            "The panel didn't load. Close this window and start it again; if it still happens, send a screenshot.",
                            Caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    } catch { }
                };
                _web.CoreWebView2.Navigate(_url);
            }
            catch (WebView2RuntimeNotFoundException) {
                Fail(
                    "The WebView2 runtime is missing. Install it from Microsoft (search for \"WebView2 Runtime\"), then start this again.");
            }
            catch (Exception e) { Fail("The window could not start: " + e.Message); }
        }
        private void Fail(string why) {
            MessageBox.Show(this, why, Caption, MessageBoxButtons.OK, MessageBoxIcon.Error); Close();
        }

        private void Remember()
        {
            try {
                var b = WindowState == FormWindowState.Normal
                    ? Bounds
                    : RestoreBounds; File.WriteAllText(
                        _place,
                        b.X + " " + b.Y + " " + b.Width + " " + b.Height + " "
                        + (WindowState == FormWindowState.Maximized ? 1 : 0));
            } catch { }
        }
        private void Restore()
        {
            try
            {
                var p = Array.ConvertAll(
                    File.ReadAllText(_place).Split(' '), int.Parse); var r = new Rectangle(p[0], p[1], p[2], p[3]);
                foreach (var scr in Screen.AllScreens) { var v = Rectangle.Intersect(scr.WorkingArea, r); if (v.Width < 200 || v.Height < 120) continue; StartPosition = FormStartPosition.Manual; Bounds = r; if (p[4] == 1) WindowState = FormWindowState.Maximized; break; }
            }
            catch { }
        }
    }
}
#endif
