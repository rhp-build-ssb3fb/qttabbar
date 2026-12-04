using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace QTTabBarLib {
    /// <summary>
    /// Hosts a WebView2 control (Microsoft Edge WebView2, BSD-3-Clause SDK) inside the preview
    /// tooltip. WebView2 renders PDF files with the Edge PDF viewer: scrollable pages, zoom,
    /// page number, search, print.
    /// </summary>
    internal sealed class PdfPreviewHost : IDisposable {
        private readonly Control parent;
        private WebView2 web;
        private Panel titleBar;
        private Label titleLabel;
        private Button btnMax;
        private Button btnPin;
        private ToolTip titleTip;
        private Button btnClose;
        private string pendingUri;
        private bool coreReady;
        private bool failed;
        private static bool loaderPrepared;
        private static bool loaderStarting;
        private static readonly object loaderLock = new object();

        // Copying the loader out of the assembly and calling LoadLibrary costs real time on the
        // first PDF preview. Start it early on a worker thread so the first hover does not pay
        // for it on Explorer's UI thread.
        public static void WarmupAsync() {
            lock(loaderLock) {
                if(loaderPrepared || loaderStarting) return;
                loaderStarting = true;
            }
            try {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                    try {
                        EnsureLoader();
                    }
                    catch(Exception e) {
                        QTUtility2.MakeErrorLog(e, "PdfPreviewHost loader warmup");
                    }
                    finally {
                        lock(loaderLock) {
                            loaderStarting = false;
                        }
                    }
                });
            }
            catch(Exception e) {
                lock(loaderLock) {
                    loaderStarting = false;
                }
                QTUtility2.MakeErrorLog(e, "PdfPreviewHost loader warmup queue");
            }
        }

        private static void EnsureLoader() {
            lock(loaderLock) {
                if(loaderPrepared) return;
                PrepareLoader();
            }
        }

        public PdfPreviewHost(Control parent) {
            this.parent = parent;
        }

        public bool Failed {
            get { return failed; }
        }

        /// <summary>Raised by the title bar's maximize/restore button.</summary>
        public event Action ToggleMaximize;
        public event Action TogglePin;

        /// <summary>Raised by the title bar's close button.</summary>
        public event Action CloseRequested;

        public bool Show(string path) {
            if(failed) return false;
            try {
                if(web == null && !Create()) {
                    failed = true;
                    return false;
                }
                pendingUri = new Uri(path).AbsoluteUri;
                if(titleLabel != null) {
                    titleLabel.Text = Path.GetFileName(path);
                }
                if(titleBar != null) {
                    titleBar.Visible = true;
                    titleBar.BringToFront();
                }
                web.Visible = true;
                web.BringToFront();
                if(coreReady) {
                    web.CoreWebView2.Navigate(pendingUri);
                }
                return true;
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "PdfPreviewHost.Show");
                failed = true;
                return false;
            }
        }

        public void Clear() {
            pendingUri = null;
            if(web == null) return;
            try {
                web.Visible = false;
                if(titleBar != null) {
                    titleBar.Visible = false;
                }
                if(coreReady) {
                    web.CoreWebView2.Navigate("about:blank");
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "PdfPreviewHost.Clear");
            }
        }

        public void SetPinned(bool on) {
            if(btnPin != null) btnPin.Text = on ? "\u2605" : "\u2606";
        }

        private static Button MakeTitleButton(string glyph, EventHandler click) {
            Button b = new Button();
            b.Text = glyph;
            b.Width = 28;
            b.Dock = DockStyle.Right;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.ForeColor = Color.White;
            b.BackColor = Color.FromArgb(32, 32, 32);
            b.TabStop = false;
            b.Click += click;
            return b;
        }

        // The PDF preview gets the same chrome as the video player: a title bar with the file
        // name, a maximize/restore button and a close button.
        private void CreateTitleBar() {
            if(titleBar != null) return;
            titleBar = new Panel();
            titleBar.Dock = DockStyle.Top;
            titleBar.Height = 26;
            titleBar.BackColor = Color.FromArgb(32, 32, 32);
            titleLabel = new Label();
            titleLabel.Dock = DockStyle.Fill;
            titleLabel.ForeColor = Color.White;
            titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            titleLabel.Padding = new Padding(8, 0, 0, 0);
            titleLabel.AutoEllipsis = true;
            titleLabel.UseMnemonic = false;
            titleBar.Controls.Add(titleLabel);
            btnClose = MakeTitleButton("\u2715", delegate { if(CloseRequested != null) CloseRequested(); });
            btnMax = MakeTitleButton("\u2610", delegate { if(ToggleMaximize != null) ToggleMaximize(); });
            btnPin = MakeTitleButton("\u2606", delegate { if(TogglePin != null) TogglePin(); });
            if(titleTip == null) titleTip = new ToolTip();
            titleTip.SetToolTip(btnPin, "Keep this preview open (click outside to close)");
            titleBar.Controls.Add(btnClose);
            titleBar.Controls.Add(btnMax);
            titleBar.Controls.Add(btnPin);
            parent.Controls.Add(titleBar);
            titleBar.BringToFront();
        }

        private bool Create() {
            CreateTitleBar();
            EnsureLoader();
            string version = null;
            try {
                version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "PdfPreviewHost WebView2 runtime check");
            }
            if(string.IsNullOrEmpty(version)) {
                QTUtility2.log("PDF preview: WebView2 runtime not found");
                return false;
            }
            string userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QTTabBar", "WebView2");
            Directory.CreateDirectory(userData);

            web = new WebView2();
            web.Dock = DockStyle.Fill;
            web.AllowExternalDrop = false;
            web.CreationProperties = new CoreWebView2CreationProperties();
            web.CreationProperties.UserDataFolder = userData;
            web.CoreWebView2InitializationCompleted += OnInitializationCompleted;
            parent.Controls.Add(web);
            web.BringToFront();
            IntPtr forceHandle = web.Handle;
            web.EnsureCoreWebView2Async(null);
            return true;
        }

        private void OnInitializationCompleted(object sender, CoreWebView2InitializationCompletedEventArgs e) {
            if(!e.IsSuccess) {
                failed = true;
                QTUtility2.MakeErrorLog(e.InitializationException, "PdfPreviewHost init");
                return;
            }
            coreReady = true;
            try {
                CoreWebView2Settings settings = web.CoreWebView2.Settings;
                settings.IsStatusBarEnabled = false;
                settings.AreDevToolsEnabled = false;
                web.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs a) {
                    a.Handled = true;
                };
                if(pendingUri != null) {
                    web.CoreWebView2.Navigate(pendingUri);
                }
            }
            catch(Exception ex) {
                QTUtility2.MakeErrorLog(ex, "PdfPreviewHost init settings");
            }
        }

        private static void PrepareLoader() {
            if(loaderPrepared) return;
            string arch = IntPtr.Size == 8 ? "x64" : "x86";
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "QTTabBar", "WebView2Loader", arch);
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "WebView2Loader.dll");
            using(Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(
                    "QTTabBarLib.Resources.WebView2Loader_" + arch + ".dll")) {
                if(s == null) throw new FileNotFoundException("WebView2Loader resource missing");
                if(!File.Exists(file) || new FileInfo(file).Length != s.Length) {
                    try {
                        using(FileStream fs = File.Create(file)) {
                            s.CopyTo(fs);
                        }
                    }
                    catch(IOException) {
                        if(!File.Exists(file)) throw;
                    }
                }
            }
            LoadLibraryW(file);
            CoreWebView2Environment.SetLoaderDllFolderPath(dir);
            loaderPrepared = true;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryW(string fileName);

        public void Dispose() {
            if(web != null) {
                try {
                    web.Dispose();
                }
                catch { }
                web = null;
            }
        }
    }
}
