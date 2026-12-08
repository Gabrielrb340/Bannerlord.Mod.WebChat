using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Statecraft.Config;
using Statecraft.Infrastructure;

namespace Statecraft.DevPanel
{
    /// <summary>
    /// Borderless WinForms window with a WebView2, glued to the right edge of the game window.
    ///
    /// Why this shape (Bannerlord specifics):
    ///  - The game renders with its own engine; there is no way to draw a browser INSIDE its frame. The usual trick
    ///    (also what AIInfluence ships: WebView2 WinForms) is a separate top-level window OWNED by the game window,
    ///    so it stays above it, moves with it and never shows in the taskbar. It does not appear in exclusive fullscreen.
    ///  - WinForms needs an STA thread with its own message loop; the game's main thread already runs the engine loop,
    ///    so the panel gets its own thread. Campaign data is ALWAYS read through MainThread.Post (see DataFor).
    ///  - The page is served from Module/DevPanel/wwwroot through a virtual host (no web server, no open port).
    /// </summary>
    internal static class DevPanelHost
    {
        private static Thread _thread;
        private static PanelForm _form;

        public static string Toggle(IntPtr gameWindow)
        {
            var form = _form;
            if (form != null && !form.IsDisposed)
            {
                form.BeginInvoke((Action)(() => { if (form.Visible) form.Hide(); else form.ShowPanel(); }));
                return "Dev panel toggled.";
            }

            _thread = new Thread(() =>
            {
                try
                {
                    _form = new PanelForm(gameWindow);
                    Application.Run(_form);
                }
                catch (Exception ex)
                {
                    ModLog.Error("DevPanel: window thread failed.", ex);
                }
                finally
                {
                    _form = null;
                }
            })
            {
                IsBackground = true, // never keeps the game process alive
                Name = "Statecraft.DevPanel",
            };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            return "Dev panel opening...";
        }

        public static void Shutdown()
        {
            var form = _form;
            if (form == null || form.IsDisposed) return;
            try { form.BeginInvoke((Action)form.Close); } catch { /* window already gone */ }
        }

        private sealed class PanelForm : Form
        {
            private const string VirtualHost = "statecraft.devpanel";

            private readonly IntPtr _gameWindow;
            private readonly WebView2 _web;
            private readonly System.Windows.Forms.Timer _follow;

            public PanelForm(IntPtr gameWindow)
            {
                _gameWindow = gameWindow;
                Text = "Statecraft - Dev";
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                BackColor = Color.FromArgb(24, 22, 20);

                _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
                Controls.Add(_web);

                _follow = new System.Windows.Forms.Timer { Interval = 250 };
                _follow.Tick += (s, e) => FollowGameWindow();
            }

            /// <summary>Shown without stealing focus from the game (it only takes focus when clicked).</summary>
            protected override bool ShowWithoutActivation => true;

            protected override async void OnLoad(EventArgs e)
            {
                base.OnLoad(e);
                if (_gameWindow != IntPtr.Zero) Native.SetOwner(Handle, _gameWindow);
                FollowGameWindow();
                _follow.Start();

                try
                {
                    try { CoreWebView2Environment.SetLoaderDllFolderPath(Path.Combine(ModPaths.BinDirectory, "runtimes", "win-x64", "native")); }
                    catch (Exception ex) { ModLog.Debug("DevPanel: loader path already set (another mod uses WebView2?): " + ex.Message); }

                    var userData = Path.Combine(ModPaths.UserDataDirectory, "WebView2");
                    var env = await CoreWebView2Environment.CreateAsync(null, userData);
                    await _web.EnsureCoreWebView2Async(env);

                    var root = Path.Combine(ModPaths.ModuleDirectory, "DevPanel", "wwwroot");
                    var core = _web.CoreWebView2;
                    core.SetVirtualHostNameToFolderMapping(VirtualHost, root, CoreWebView2HostResourceAccessKind.Deny);
                    core.Settings.IsStatusBarEnabled = false;
                    core.Settings.AreDefaultContextMenusEnabled = true;
                    // Only our own pages: anything else (a link in a log message, etc.) is blocked.
                    core.NavigationStarting += (s, a) =>
                    {
                        if (!a.Uri.StartsWith("https://" + VirtualHost + "/", StringComparison.OrdinalIgnoreCase)) a.Cancel = true;
                    };
                    core.NewWindowRequested += (s, a) => a.Handled = true;
                    core.WebMessageReceived += OnWebMessage;
                    core.Navigate("https://" + VirtualHost + "/index.html");
                    ModLog.Info("DevPanel: opened (WebView2 " + env.BrowserVersionString + ").");
                }
                catch (Exception ex)
                {
                    ModLog.Error("DevPanel: WebView2 failed to initialize (is the Edge WebView2 Runtime installed?).", ex);
                    Controls.Remove(_web);
                    Controls.Add(new Label
                    {
                        Dock = DockStyle.Fill,
                        ForeColor = Color.Gainsboro,
                        Text = "WebView2 não pôde iniciar.\n\n" + ex.Message + "\n\nInstale o Microsoft Edge WebView2 Runtime.",
                        TextAlign = ContentAlignment.MiddleCenter,
                    });
                }
            }

            public void ShowPanel()
            {
                FollowGameWindow();
                Show();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                _follow.Stop();
                _follow.Dispose();
                base.OnFormClosed(e);
            }

            /// <summary>Right edge of the game's client area, Dev.PanelWidthPercent wide; hidden while the game is minimized.</summary>
            private void FollowGameWindow()
            {
                if (_gameWindow == IntPtr.Zero) return;
                if (Native.IsIconic(_gameWindow))
                {
                    if (Visible) Hide();
                    return;
                }
                var client = Native.ClientRectOnScreen(_gameWindow);
                if (client.Width <= 0 || client.Height <= 0) return;
                var percent = Math.Max(10, Math.Min(90, SafeWidthPercent()));
                var width = client.Width * percent / 100;
                var bounds = new Rectangle(client.Right - width, client.Top, width, client.Height);
                if (Bounds != bounds) Bounds = bounds;
            }

            private static int SafeWidthPercent()
            {
                try { return StatecraftConfig.Dev.PanelWidthPercent; } catch { return 35; }
            }

            // ── Page ⇄ host messages (JSON). Requests: {type:"logs",since:N} | {type:"activity"} | {type:"state"} | {type:"config"} | {type:"clear"} ──

            private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
            {
                try
                {
                    var request = JObject.Parse(e.WebMessageAsJson);
                    var type = (string)request["type"];
                    switch (type)
                    {
                        case "logs":
                            // LogBuffer is thread-safe: answered right here, on the panel thread.
                            var since = (long?)request["since"] ?? 0;
                            var entries = LogBuffer.Since(since, 2000);
                            Post(new { type = "logs", entries, refreshMs = SafeRefreshMs() });
                            break;
                        case "clear":
                            LogBuffer.Clear();
                            Post(new { type = "cleared" });
                            break;
                        case "activity":
                        case "state":
                        case "config":
                            // Campaign/config data: built on the game's main thread, then sent back on this thread.
                            MainThread.Post(() =>
                            {
                                var payload = PanelData.Build(type);
                                if (!IsDisposed) BeginInvoke((Action)(() => Post(payload)));
                            });
                            break;
                    }
                }
                catch (Exception ex)
                {
                    ModLog.Error("DevPanel: bad message from the page.", ex);
                }
            }

            private void Post(object payload)
            {
                if (IsDisposed || _web.CoreWebView2 == null) return;
                _web.CoreWebView2.PostWebMessageAsJson(JsonConvert.SerializeObject(payload));
            }

            private static int SafeRefreshMs()
            {
                try { return StatecraftConfig.Dev.RefreshMs; } catch { return 1000; }
            }
        }

        private static class Native
        {
            private const int GwlpHwndParent = -8;

            [StructLayout(LayoutKind.Sequential)]
            private struct Rect { public int Left, Top, Right, Bottom; }

            [StructLayout(LayoutKind.Sequential)]
            private struct Point { public int X, Y; }

            [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
            [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out Rect rect);
            [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref Point point);
            [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

            /// <summary>Makes the game window the OWNER: the panel stays above it and minimizes with it.</summary>
            public static void SetOwner(IntPtr panel, IntPtr owner) => SetWindowLongPtr(panel, GwlpHwndParent, owner);

            public static Rectangle ClientRectOnScreen(IntPtr hWnd)
            {
                if (!GetClientRect(hWnd, out var r)) return Rectangle.Empty;
                var topLeft = new Point { X = 0, Y = 0 };
                ClientToScreen(hWnd, ref topLeft);
                return new Rectangle(topLeft.X, topLeft.Y, r.Right - r.Left, r.Bottom - r.Top);
            }
        }
    }
}
