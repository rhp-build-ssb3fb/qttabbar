//    This file is part of QTTabBar, a shell extension for Microsoft
//    Windows Explorer.
//    Copyright (C) 2007-2025  Quizo, Paul Accisano, indiff
//
//    QTTabBar is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    QTTabBar is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with QTTabBar.  If not, see <http://www.gnu.org/licenses/>.

using BandObjectLib;
using MultiLanguage;
using QTTabBarLib.Interop;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.IO.Compression;
using System.Text;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Forms.VisualStyles;
// using UtfUnknown;

namespace QTTabBarLib {
    /**
     * 预览窗口
     */
    internal sealed class ThumbnailTooltipForm : Form {
        private const string EMPTYFILE = "  *empty file";
        private bool fFontAsigned;
        private bool fIsShownByKey;
        private ImageCacheStore imageCacheStore;
        private const string IOERROR_CANNOTACCESS = "  *Access Error!";
        private static IOException ioException;
        private bool isShowing;
        private Label lblInfo;
        private Label lblText;
        private List<string> lstPathFailedThumbnail;
        private const int MAX_CACHE_LENGTH = 0x80;
        private const int MAX_TEXT_LENGTH = 0x400;
        public const int MAX_THUMBNAIL_HEIGHT = 0x4b0;
        public const int MAX_THUMBNAIL_WIDTH = 0x780;
        private int maxHeight = Config.Tips.PreviewMaxHeight;
        private int maxWidth = Config.Tips.PreviewMaxWidth;
        private PictureBox pictureBox1;
        private RichTextBox rtbCode;
        // Image preview zoom / pan (1.6.4.5)
        private Bitmap imageZoomSource;
        private Bitmap imageZoomBuffer;
        private PictureBoxSizeMode imageBaseMode = PictureBoxSizeMode.Zoom;
        private float imageZoom = 1f;
        private float imagePanX;
        private float imagePanY;
        private bool imagePanning;
        private Point imagePanStart;
        // Video preview player: a WPF MediaElement hosted in this borderless tooltip via ElementHost
        private ElementHost videoHost;
        private System.Windows.Controls.MediaElement videoPlayer;
        public event QEventHandler ThumbnailVisibleChanged;
       //  static readonly string BomMarkUtf8String = Encoding.UTF8.GetString(BomMarkUtf8);


        private  static byte[] _utf16BeBom =
        {
            0xFE,
            0xFF
        };

        private  static byte[] _utf16LeBom =
        {
            0xFF,
            0xFE
        };

        private  static byte[] _utf8Bom =
        {
            0xEF,
            0xBB,
            0xBF
        };

        /// <summary>
        /// static fields.
        /// </summary>
        private static string supportedImages;
        // 支持的视频格式
        private static string supportedMovies = ".asx;.dvr-ms;.mp2;.flv;..mkv;.ts;.3g2;.3gp;.3gp2;.3gpp;.amr;.amv;.asf;.avi;.bdmv;.bik;.d2v;.divx;.drc;.dsa;.dsm;.dss;.dsv;.evo;.f4v;.flc;.fli;.flic;.flv;.hdmov;.ifo;.ivf;.m1v;.m2p;.m2t;.m2ts;.m2v;.m4b;.m4p;.m4v;.mkv;.mp2v;.mp4;.mp4v;.mpe;.mpeg;.mpg;.mpls;.mpv2;.mpv4;.mov;.mts;.ogm;.ogv;.pss;.pva;.qt;.ram;.ratdvd;.rm;.rmm;.rmvb;.roq;.rpm;.smil;.smk;.swf;.tp;.tpr;.ts;.vob;.vp6;.webm;.wm;.wmp;.wmv";

        // 新增：支持的文档预览格式（依赖系统已安装的Office/PDF阅读器）
        private static string supportedDocuments = ".pdf;.doc;.docx;.xls;.xlsx;.ppt;.pptx;.odt;.ods;.odp";

        private static Encoding Encoding950 = Encoding.GetEncoding(950);
        private static Encoding Encoding936 = Encoding.GetEncoding(936);
        private static Encoding EncodingUTF16LeBom = (Encoding)new UnicodeEncoding(false, true);
        private static Encoding EncodingUTF16BeBom = (Encoding)new UnicodeEncoding(true, true);
        private static Encoding EncodingUTF16LeNoBom = (Encoding)new UnicodeEncoding(false, false);
        private static Encoding EncodingUTF16BeNoBom = (Encoding)new UnicodeEncoding(true, false);
        private static Encoding EncodingUTF8Bom = (Encoding)new UTF8Encoding(true);
        private static Encoding EncodingUTF8NoBom = (Encoding)new UTF8Encoding(false);
        static readonly byte[] BomMarkUtf8 = Encoding.UTF8.GetPreamble();
        private static bool _nullSuggestsBinary = true;
        private static double _utf16ExpectedNullPercent = 70;
        private static double _utf16UnexpectedNullPercent = 10;
        // 新增：记录当前是否正在预览视频，便于清理
        private bool isVideoPreviewActive = false;
        // Native (out-of-process) video: mpv.exe draws into this plain panel. See MpvVideoHost.
        private Panel mpvSurface;
        private MpvVideoHost mpvVideo;
        private bool isMpvPreviewActive;

        // PDF window state: the maximize button flips between the saved size and the working
        // area, and a manual resize is written back to the config so it survives a restart.
        private bool pdfMaximized;
        private Size pdfRestoreSize;

        // PDF preview: WebView2 (Edge PDF viewer) hosted in this tooltip
        private PdfPreviewHost pdfHost;
        private bool isPdfPreviewActive = false;
        private bool pdfUnavailable = false;
        private VideoPlayerPanel videoPanel;
        private int playerState = 0;
        private Rectangle playerRestoreBounds;
        private bool pdfBypassKeepAlive = false;
        // Pin: while pinned the preview ignores the normal "pointer left" hide and stays open
        // until the user clicks outside it. The last choice is remembered as the default.
        private bool previewPinned = false;
        // Folder preview navigation state: which line is which entry, so a click can go into a
        // subfolder (in place) or open a file.
        private bool isFolderPreviewActive;
        private string folderPreviewPath;
        private int folderPreviewLineHeight = 16;
        private int folderPreviewHotLine = -1;
        private readonly List<int> folderPreviewDirLines = new List<int>();
        private readonly List<string> folderPreviewDirPaths = new List<string>();
        private readonly List<int> folderPreviewFileLines = new List<int>();
        private readonly List<string> folderPreviewFilePaths = new List<string>();
        private readonly List<string> folderPreviewStack = new List<string>();
        private Timer pinWatchTimer;
        private DateTime pdfGraceUntil = DateTime.MinValue;
        private System.Windows.Forms.Timer pdfPollTimer;


        private static bool ExtIsPdf(string ext) {
            return ext == ".pdf" && Config.Tips.PreviewPdf;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private void PdfToggleMaximize() {
            try {
                Rectangle wa = Screen.FromPoint(Control.MousePosition).WorkingArea;
                if(pdfMaximized) {
                    pdfMaximized = false;
                    Size back = pdfRestoreSize.Width >= 480 && pdfRestoreSize.Height >= 360
                        ? pdfRestoreSize : new Size(900, 700);
                    PInvoke.SetWindowPos(Handle, (IntPtr)(-1), Left, Top, back.Width, back.Height, 0x10);
                    lastPdfWidth = back.Width;
                    lastPdfHeight = back.Height;
                }
                else {
                    pdfRestoreSize = new Size(Width, Height);
                    pdfMaximized = true;
                    int w = (int)(wa.Width * 0.92);
                    int h = (int)(wa.Height * 0.98);
                    PInvoke.SetWindowPos(Handle, (IntPtr)(-1), wa.Left + (wa.Width - w) / 2, wa.Top, w, h, 0x10);
                    lastPdfWidth = w;
                    lastPdfHeight = h;
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview PDF maximize");
            }
        }

        private void PdfCloseRequested() {
            try {
                HideToolTip();
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview PDF close");
            }
        }

        private bool CreatePdfPreview(string path, ref Size formSize) {
            try {
                FileInfo info = new FileInfo(path);
                if(!info.Exists || info.Length <= 0L) {
                    return false;
                }
                if(pdfUnavailable) {
                    return false;
                }
                Rectangle wa = Screen.FromPoint(Control.MousePosition).WorkingArea;
                // 1.6.4.13: a PDF page wants height. Start near the full working-area height
                // unless the user has already resized this preview, and let the edges resize it.
                int w;
                int h;
                if(lastPdfWidth >= 480 && lastPdfHeight >= 360) {
                    w = lastPdfWidth;
                    h = lastPdfHeight;
                }
                else if(Config.Tips.PreviewPdfWidth >= 480 && Config.Tips.PreviewPdfHeight >= 360) {
                    w = Config.Tips.PreviewPdfWidth;
                    h = Config.Tips.PreviewPdfHeight;
                }
                else {
                    int percent = Math.Max(40, Math.Min(100, Config.Tips.PreviewPdfHeightPercent));
                    w = Math.Min(Math.Max(Config.Tips.PreviewMaxWidth, 760), (int)(wa.Width * 0.6));
                    h = Math.Min(Math.Max(Config.Tips.PreviewMaxHeight, (int)(wa.Height * percent / 100.0)),
                        (int)(wa.Height * percent / 100.0));
                }
                w = Math.Min(w, Math.Max(480, wa.Width - 40));
                h = Math.Min(h, Math.Max(360, wa.Height - 40));
                formSize = new Size(w + 8, h + 8);
                SuspendLayout();
                if(pdfHost == null) {
                    pdfHost = new PdfPreviewHost(this);
                    pdfHost.ToggleMaximize += PdfToggleMaximize;
                    pdfHost.CloseRequested += PdfCloseRequested;
                    pdfHost.TogglePin += PreviewTogglePin;
                }
                if(!pdfHost.Show(path)) {
                    pdfUnavailable = pdfHost.Failed;
                    ResumeLayout(false);
                    return false;
                }
                isPdfPreviewActive = true;
                pdfGraceUntil = DateTime.MinValue;
                ResumeLayout(true);
                return true;
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "CreateThumbnail Pdf");
                isPdfPreviewActive = false;
                pdfUnavailable = true;
                return false;
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private void StopPdfPreview() {
            if(!isPdfPreviewActive) return;
            isPdfPreviewActive = false;
            pdfMaximized = false;
            if(pdfPollTimer != null) pdfPollTimer.Stop();
            if(pdfHost != null) pdfHost.Clear();
        }

        // The PDF viewer must stay open while the pointer moves from the file onto the viewer
        // (to scroll, zoom and search), so a hide request is deferred while the pointer is
        // over the viewer or has only just left it.
        private bool PdfShouldKeepAlive() {
            if(previewPinned && isShowing && !pdfBypassKeepAlive) {
                StartPinWatch();
                return true;
            }
            bool interactive = isPdfPreviewActive || (isVideoPreviewActive && Config.Tips.VideoPlayerUi);
            if(!interactive || !isShowing || pdfBypassKeepAlive) return false;
            if(isVideoPreviewActive && Config.Tips.VideoStayOpen) return true;
            if(PdfPointerInside()) {
                pdfGraceUntil = DateTime.UtcNow.AddMilliseconds(PdfGraceMs());
            }
            else if(pdfGraceUntil == DateTime.MinValue) {
                pdfGraceUntil = DateTime.UtcNow.AddMilliseconds(PdfGraceMs());
            }
            else if(DateTime.UtcNow >= pdfGraceUntil) {
                return false;
            }
            if(pdfPollTimer == null) {
                pdfPollTimer = new System.Windows.Forms.Timer();
                pdfPollTimer.Interval = 200;
                pdfPollTimer.Tick += PdfPollTick;
            }
            pdfPollTimer.Start();
            return true;
        }

        private static int PdfGraceMs() {
            return Config.Tips.PreviewWindowPlacement == 0 ? 900 : 2500;
        }

        // Custom window position for the PDF viewer and the video player window.
        // Mode 0 keeps the original behaviour (next to the pointer).
        private bool TryGetCustomPlacement(Size size, Point cursor, out Point result) {
            result = Point.Empty;
            if(!(isPdfPreviewActive || isVideoPreviewActive)) return false;
            int mode = Config.Tips.PreviewWindowPlacement;
            if(mode == 0) return false;
            Screen scr = Config.Tips.PreviewWindowScreen == 1 ? Screen.PrimaryScreen : Screen.FromPoint(cursor);
            Rectangle wa = scr.WorkingArea;
            int mx = Math.Max(0, Config.Tips.PreviewWindowOffsetX);
            int my = Math.Max(0, Config.Tips.PreviewWindowOffsetY);
            int x;
            int y;
            bool placed = false;
            x = wa.Left + mx;
            y = wa.Top + my;
            if(mode == 2 && Config.Tips.PreviewHasLast) {
                Point last = new Point(Config.Tips.PreviewLastX, Config.Tips.PreviewLastY);
                Rectangle probe = new Rectangle(last, new Size(Math.Min(size.Width, 64), Math.Min(size.Height, 64)));
                foreach(Screen s in Screen.AllScreens) {
                    if(s.WorkingArea.IntersectsWith(probe)) {
                        wa = s.WorkingArea;
                        x = last.X;
                        y = last.Y;
                        placed = true;
                        break;
                    }
                }
            }
            if(!placed) {
                switch(Config.Tips.PreviewWindowCorner) {
                    case 0:
                        x = wa.Left + mx;
                        y = wa.Top + my;
                        break;
                    case 2:
                        x = wa.Left + mx;
                        y = wa.Bottom - size.Height - my;
                        break;
                    case 3:
                        x = wa.Right - size.Width - mx;
                        y = wa.Bottom - size.Height - my;
                        break;
                    default:
                        x = wa.Right - size.Width - mx;
                        y = wa.Top + my;
                        break;
                }
            }
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - size.Width));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - size.Height));
            result = new Point(x, y);
            return true;
        }

        private bool PdfPointerInside() {
            return Bounds.Contains(Control.MousePosition)
                || (isVideoPreviewActive && videoPanel != null && videoPanel.IsBusy);
        }

        private void PlayerClose() {
            fIsShownByKey = false;
            pdfBypassKeepAlive = true;
            try {
                HideToolTip();
            }
            finally {
                pdfBypassKeepAlive = false;
            }
        }

        private void PlayerSetState(int newState) {
            if(newState == playerState) return;
            if(playerState == 0) {
                playerRestoreBounds = Bounds;
            }
            Rectangle target;
            if(newState == 0) {
                target = playerRestoreBounds;
            }
            else if(newState == 1) {
                target = Screen.FromRectangle(playerRestoreBounds).WorkingArea;
            }
            else if(newState == 2) {
                target = Screen.FromRectangle(playerRestoreBounds).Bounds;
            }
            else {
                target = new Rectangle(playerRestoreBounds.X, playerRestoreBounds.Y, playerRestoreBounds.Width, 40);
            }
            playerState = newState;
            PInvoke.SetWindowPos(Handle, (IntPtr)(-1), target.X, target.Y, target.Width, target.Height, 0x10);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "ReleaseCapture")]
        private static extern bool NativeReleaseCapture();

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr NativeSendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private void PlayerPin(bool on) {
            SetPinned(on);
            try {
                // -1 = HWND_TOPMOST, -2 = HWND_NOTOPMOST; keep position, size and activation
                PInvoke.SetWindowPos(Handle, (IntPtr)(on ? -1 : -2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "ThumbnailTooltipForm pin");
            }
        }

        private void PlayerDrag() {
            NativeReleaseCapture();
            NativeSendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            if(Config.Tips.PreviewWindowPlacement == 2 && playerState == 0) {
                Config.Tips.PreviewHasLast = true;
                Config.Tips.PreviewLastX = Bounds.X;
                Config.Tips.PreviewLastY = Bounds.Y;
                videoPanel.MarkDirty();
            }
        }

        private void PdfPollTick(object sender, EventArgs e) {
            if(!(isPdfPreviewActive || (isVideoPreviewActive && Config.Tips.VideoPlayerUi)) || !isShowing) {
                pdfPollTimer.Stop();
                return;
            }
            if(PdfPointerInside()) {
                pdfGraceUntil = DateTime.UtcNow.AddMilliseconds(PdfGraceMs());
                return;
            }
            if(DateTime.UtcNow < pdfGraceUntil) return;
            pdfPollTimer.Stop();
            fIsShownByKey = false;
            pdfBypassKeepAlive = true;
            try {
                HideToolTip();
            }
            finally {
                pdfBypassKeepAlive = false;
            }
        }

        // Every live preview registers itself so the "Preview on hover" toggle can close the
        // ones that are already open. Weak references keep a forgotten form from leaking.
        private static readonly List<WeakReference> openInstances = new List<WeakReference>();

        internal static void CloseAllOpen() {
            List<ThumbnailTooltipForm> alive = new List<ThumbnailTooltipForm>();
            lock(openInstances) {
                for(int i = openInstances.Count - 1; i >= 0; i--) {
                    ThumbnailTooltipForm form = openInstances[i].Target as ThumbnailTooltipForm;
                    if(form == null || form.IsDisposed || !form.IsHandleCreated) {
                        openInstances.RemoveAt(i);
                    }
                    else {
                        alive.Add(form);
                    }
                }
            }
            foreach(ThumbnailTooltipForm form in alive) {
                try {
                    form.BeginInvoke((MethodInvoker)delegate { form.HideToolTip(); });
                }
                catch {
                }
            }
        }

        public ThumbnailTooltipForm() {
            InitializeComponent();
            lock(openInstances) { openInstances.Add(new WeakReference(this)); }
            lstPathFailedThumbnail = new List<string>();
            imageCacheStore = new ImageCacheStore(0x80);
            pictureBox1.MouseDown += PictureZoomMouseDown;
            pictureBox1.MouseMove += PictureZoomMouseMove;
            pictureBox1.MouseUp += PictureZoomMouseUp;
            pictureBox1.DoubleClick += PictureZoomDoubleClick;
            pictureBox1.MouseWheel += PictureZoomWheel;

            lblText.MouseMove += FolderPreviewMouseMove;
            lblText.MouseUp += FolderPreviewMouseUp;
            lblText.MouseLeave += delegate { if(isFolderPreviewActive) Cursor = Cursors.Default; };

            rtbCode = new RichTextBox();
            rtbCode.ReadOnly = true;
            rtbCode.BorderStyle = BorderStyle.None;
            rtbCode.WordWrap = false;
            rtbCode.DetectUrls = false;
            rtbCode.TabStop = false;
            rtbCode.ScrollBars = RichTextBoxScrollBars.Vertical;
            rtbCode.BackColor = QTUtility.InNightMode ? Color.FromArgb(30, 30, 30) : SystemColors.Info;
            rtbCode.Visible = false;
            Controls.Add(rtbCode);

            // Video surface for the native player. It sits above the WPF host and stays empty
            // unless mpv is actually playing, so the in-process player is untouched.
            mpvSurface = new Panel();
            mpvSurface.Visible = false;
            mpvSurface.BackColor = Color.Black;
            mpvSurface.Dock = DockStyle.None;
            Controls.Add(mpvSurface);
            Controls.SetChildIndex(mpvSurface, 0);

            // WebView2's loader has to be copied out of the assembly and loaded into the process
            // before the first PDF preview; doing it here, off the UI thread, keeps that cost
            // from landing on the first hover.
            try {
                PdfPreviewHost.WarmupAsync();
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview WebView2 warmup");
            }
        }

        public void ClearCache() {
            imageCacheStore.Clear();
            ClearPreviewCaches();
        }

        /// <summary>
        /// 停止视频预览并释放资源
        /// </summary>
        private void StopVideoPreview()
        {
            if(isMpvPreviewActive)
            {
                try
                {
                    if(mpvVideo != null) mpvVideo.Stop();
                    if(mpvSurface != null) mpvSurface.Visible = false;
                }
                catch(Exception e)
                {
                    QTUtility2.MakeErrorLog(e, "StopVideoPreview native");
                }
                isMpvPreviewActive = false;
                isVideoPreviewActive = false;
                return;
            }
            if (!isVideoPreviewActive) return;
            try
            {
                videoPlayer.Stop();
                videoPlayer.Source = null;
                videoPanel.OnHidden();
                videoHost.Visible = false;
                isVideoPreviewActive = false;
            }
            catch (Exception e)
            {
                QTUtility2.MakeErrorLog(e, "StopVideoPreview");
            }
        }

        /// <summary>
        /// 将所有预览控件重置到统一的初始隐藏状态
        /// 必须在 CreateThumbnail 开头、以及 HideToolTip 中调用
        /// </summary>
        private void ResetAllPreviewControls()
        {
            isFolderPreviewActive = false;
            folderPreviewHotLine = -1;
            folderPreviewStack.Clear();
            folderPreviewDirLines.Clear();
            folderPreviewDirPaths.Clear();
            folderPreviewFileLines.Clear();
            folderPreviewFilePaths.Clear();
            try {
                Cursor = Cursors.Default;
            }
            catch {
            }
            StopPdfPreview();
            // 停止视频
            StopVideoPreview();

            SuspendLayout();

            // 统一隐藏所有预览载体
            ReleaseImageZoom();
            pictureBox1.Visible = false;
            if(rtbCode != null) {
                rtbCode.Visible = false;
                rtbCode.Dock = DockStyle.None;
                rtbCode.Rtf = string.Empty;
            }
            pictureBox1.Image = null;
            pictureBox1.Dock = DockStyle.None; // 解除 Dock 避免布局干扰

            videoHost.Visible = false;
            videoHost.Dock = DockStyle.None;
            if(mpvSurface != null) {
                mpvSurface.Visible = false;
            }

            lblText.Visible = false;
            lblText.Text = string.Empty;
            lblText.Dock = DockStyle.None;

            lblInfo.Visible = false;
            lblInfo.Text = string.Empty;
            lblInfo.Dock = DockStyle.None;

            ResumeLayout(false);
        }



        // ---- preview cost control -------------------------------------------------------
        // Explorer's UI thread runs this form's hover handler, so every file read, decode and
        // parser call in here freezes the whole window. Keep repeat hovers off the disk with a
        // small content cache, refuse absurdly large inputs, and let the heavy branches build
        // after the hover handler has returned (see ShowDeferredToolTip).
        private const long PreviewContentSizeLimit = 16L * 1024 * 1024;
        private const long PreviewImageSizeLimit = 48L * 1024 * 1024;
        private const int PreviewTextCacheLimit = 32;

        private sealed class PreviewTextCacheEntry {
            public long Length;
            public DateTime Modified;
            public string Text;
            public bool LoadedAll;
        }

        private static readonly Dictionary<string, PreviewTextCacheEntry> previewTextCache =
            new Dictionary<string, PreviewTextCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly object previewTextCacheLock = new object();

        private static bool TryGetFileStamp(string path, out long length, out DateTime modified) {
            length = 0L;
            modified = DateTime.MinValue;
            try {
                FileInfo fi = new FileInfo(path);
                if(!fi.Exists) return false;
                length = fi.Length;
                modified = fi.LastWriteTimeUtc;
                return true;
            }
            catch(Exception) {
                return false;
            }
        }

        private static void StorePreviewText(string path, long length, DateTime modified, string text, bool loadedAll) {
            lock(previewTextCacheLock) {
                if(previewTextCache.Count >= PreviewTextCacheLimit) previewTextCache.Clear();
                PreviewTextCacheEntry entry = new PreviewTextCacheEntry();
                entry.Length = length;
                entry.Modified = modified;
                entry.Text = text;
                entry.LoadedAll = loadedAll;
                previewTextCache[path] = entry;
            }
        }

        private static bool TryGetCachedPreviewText(string path, out long length, out DateTime modified,
            out string text, out bool loadedAll) {
            text = null;
            loadedAll = true;
            if(!TryGetFileStamp(path, out length, out modified)) return false;
            lock(previewTextCacheLock) {
                PreviewTextCacheEntry entry;
                if(previewTextCache.TryGetValue(path, out entry)
                    && entry.Length == length && entry.Modified == modified) {
                    text = entry.Text;
                    loadedAll = entry.LoadedAll;
                    return true;
                }
            }
            return false;
        }

        // plain text and code keep the original reader, cached per file version
        private static string GetCachedFileText(string path, out bool loadedAll) {
            long length;
            DateTime modified;
            string text;
            if(TryGetCachedPreviewText(path, out length, out modified, out text, out loadedAll)) {
                return text;
            }
            bool all = false;
            text = LoadTextFile3(path, out all);
            StorePreviewText(path, length, modified, text, all);
            loadedAll = all;
            return text;
        }

        // office and archive documents: cache the derived text, not the container bytes
        private static string GetCachedDerivedText(string path, Func<string> producer) {
            long length;
            DateTime modified;
            string text;
            bool loadedAll;
            if(TryGetCachedPreviewText(path, out length, out modified, out text, out loadedAll)) {
                return text;
            }
            text = producer();
            StorePreviewText(path, length, modified, text, true);
            return text;
        }

        private static bool IsOversizedForPreview(string path, long limit, string kind) {
            long length;
            DateTime modified;
            if(!TryGetFileStamp(path, out length, out modified)) return false;
            if(length <= limit) return false;
            QTUtility2.log("Preview skipped (" + kind + " too large: " + length + " bytes) path=" + path);
            return true;
        }

        public static void ClearPreviewCaches() {
            lock(previewTextCacheLock) {
                previewTextCache.Clear();
            }
        }

        private bool CreateThumbnail(string path, ref Size formSize) {
            // ✅ 关键修复：每次创建缩略图前，彻底重置所有控件状态
            ResetAllPreviewControls();
            previewPinned = Config.Tips.PreviewPinned;
            if(previewPinned) StartPinWatch();
            if(pdfHost != null) pdfHost.SetPinned(previewPinned);

            string ext = Path.GetExtension(path).ToLower();
            QTUtility2.log("Preview CreateThumbnail path=" + path + " ext=" + ext);

            if(IsFolderPath(path)) {
                return CreateFolderPreview(path, ref formSize);
            }
            if(ExtIsZip(ext)) {
                return CreateArchivePreview(path, ref formSize);
            }
            if(ExtIsOffice(ext)) {
                return CreateOfficePreview(path, ext, ref formSize);
            }
            if(ExtIsCode(ext)) {
                return CreateCodePreview(path, ext, ref formSize);
            }

            // ================= 新增：视频预览逻辑 =================
            // ================= 视频预览逻辑 =================
            if (ExtIsPdf(ext))
            {
                return CreatePdfPreview(path, ref formSize);
            }
            if (ExtIsVideo(ext))
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0L) {
                    QTUtility2.log("Preview video rejected: file missing or empty");
                    return false;
                }

                try
                {
                    bool ui = Config.Tips.VideoPlayerUi;
                    // Native player first: mpv decodes in its own process, so a heavy or broken
                    // file cannot freeze Explorer. Falls through to the WPF player if it is not
                    // installed or refuses to start.
                    if(MpvVideoHost.Available)
                    {
                        int nativeWidth = Math.Max(Config.Tips.PreviewMaxWidth, 640);
                        int nativeHeight = Math.Max(Config.Tips.PreviewMaxHeight, 360);
                        formSize = new Size(nativeWidth + 8, nativeHeight + 8);
                        playerState = 0;
                        SuspendLayout();
                        mpvSurface.Bounds = new Rectangle(0, 0, nativeWidth, nativeHeight);
                        mpvSurface.Visible = true;
                        mpvSurface.BringToFront();
                        ResumeLayout(true);
                        if(mpvVideo == null) mpvVideo = new MpvVideoHost();
                        if(mpvVideo.Open(path, mpvSurface.Handle,
                                Config.Tips.PreviewVideoVolume, Config.Tips.VideoStartMuted, Config.Tips.VideoSpeed))
                        {
                            isVideoPreviewActive = true;
                            isMpvPreviewActive = true;
                            QTUtility2.log("Preview video native path=" + path);
                            return true;
                        }
                        mpvSurface.Visible = false;
                        QTUtility2.log("Preview video falling back to WPF path=" + path);
                    }
                    int targetWidth = ui ? Math.Max(Config.Tips.PreviewMaxWidth, 640) : Config.Tips.PreviewMaxWidth;
                    int targetHeight = ui ? Math.Max(Config.Tips.PreviewMaxHeight, 360) : Config.Tips.PreviewMaxHeight;
                    int displayWidth = targetWidth;
                    int displayHeight = targetHeight;

                    formSize = new Size(displayWidth + 8, displayHeight + 8);
                    playerState = 0;
                    if (ui)
                    {
                        formSize.Height += (int)Math.Ceiling(VideoPlayerPanel.ChromeHeight());
                    }

                    SuspendLayout();

                    // ✅ 显式设置视频模式的控件状态
                    videoHost.Visible = true;
                    videoHost.Size = new Size(displayWidth, displayHeight);
                    videoHost.Dock = DockStyle.Fill;
                    videoHost.BringToFront();

                    if (Config.Tips.ShowPreviewInfo && !ui)
                    {
                        lblInfo.Text = $"{Path.GetFileName(path)}\r\n{FormatSize(info.Length)}\r\n{info.LastWriteTime}";
                        lblInfo.Dock = DockStyle.Bottom;
                        lblInfo.Visible = true;
                        lblInfo.BringToFront();
                        formSize.Height += lblInfo.Height > 0 ? lblInfo.Height : 50;
                    }

                    videoPanel.Open(path, ui);

                    isVideoPreviewActive = true;
                    ResumeLayout(true); // ✅ 强制立即执行布局
                    return true;
                }
                catch (Exception e)
                {
                    QTUtility2.MakeErrorLog(e, "CreateThumbnail Video");
                    isVideoPreviewActive = false;
                    return false;
                }
            }


            // ================= 图片预览逻辑 =================
            if (ExtIsImage(ext))
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0L) {
                    QTUtility2.log("Preview image rejected: file missing or empty");
                    return false;
                }

                // ... existing cache lookup logic unchanged ...
                bool flag = false;
                bool thumbnail = false;
                bool fCached = false;
                Bitmap bitmap = null;
                ImageData item = null;
                Size empty = Size.Empty;
                Size sizeActual = Size.Empty;
                string toolTipText = null;

                if ((maxWidth != Config.Tips.PreviewMaxWidth) || (maxHeight != Config.Tips.PreviewMaxHeight))
                {
                    maxWidth = Config.Tips.PreviewMaxWidth;
                    maxHeight = Config.Tips.PreviewMaxHeight;
                    imageCacheStore.Clear();
                    lstPathFailedThumbnail.Clear();
                }
                foreach (ImageData data2 in imageCacheStore)
                {
                    if (data2.Path.PathEquals(path))
                    {
                        if (data2.ModifiedDate == info.LastWriteTime)
                        {
                            bitmap = data2.Bitmap;
                            thumbnail = data2.Thumbnail;
                            empty = data2.RawSize;
                            sizeActual = data2.ZoomedSize;
                            toolTipText = data2.TooltipText;
                            flag = true;
                        }
                        else
                        {
                            item = data2;
                        }
                        break;
                    }
                }
                if (item != null) imageCacheStore.Remove(item);

                if (!flag)
                {
                    if (IsOversizedForPreview(path, PreviewImageSizeLimit, "image")) return false;
                    try
                    {
                        ImageData data3;
                        if (!ExtIsDefaultImage(ext))
                        {
                            if (lstPathFailedThumbnail.Contains(path)) return false;
                            thumbnail = true;
                            data3 = !QTUtility.IsXP
                                ? LoadThumbnail(path, info.LastWriteTime, out empty, out sizeActual, out toolTipText, out fCached)
                                : LoadThumbnail2(path, info.LastWriteTime, out empty, out sizeActual, out toolTipText, out fCached);
                        }
                        else
                        {
                            data3 = LoadImageFile(path, info.LastWriteTime, out empty, out sizeActual);
                        }
                        if (data3 == null)
                        {
                            lstPathFailedThumbnail.Add(path);
                            return false;
                        }
                        bitmap = data3.Bitmap;
                        imageCacheStore.Add(data3);
                    }
                    catch (Exception e)
                    {
                        QTUtility2.MakeErrorLog(e, "CreateThumbnail Image");
                        return false;
                    }
                }

                int width = Math.Max(0x9e, sizeActual.Width);
                bool noInfo = !Config.Tips.ShowPreviewInfo;

                if (Config.Tips.ShowPreviewInfo)
                {
                    string text = Path.GetFileName(path) + "\r\n";
                    if (thumbnail && toolTipText != null)
                    {
                        text += toolTipText;
                    }
                    else
                    {
                        bool sameSize = sizeActual == empty;
                        text += FormatSize(info.Length);
                        if (!thumbnail)
                            text += $"    ( {empty.Width} x {empty.Height} ){(sameSize ? "" : "*")}";
                        text += "\r\n" + info.LastWriteTime;
                    }
                    using (Graphics g = lblInfo.CreateGraphics())
                    {
                        SizeF ef = g.MeasureString(text, lblInfo.Font, width - 8);
                        lblInfo.Text = text;
                        lblInfo.Width = width;
                        lblInfo.Height = (int)(ef.Height + 8f);
                    }
                    formSize = new Size(width + 8, sizeActual.Height + lblInfo.Height + 8);
                }
                else
                {
                    formSize = new Size(width + 8, sizeActual.Height + 8);
                }

                try
                {
                    SuspendLayout();

                    // ✅ 显式设置图片模式的控件状态
                    pictureBox1.Visible = true;
                    pictureBox1.Dock = DockStyle.Fill;
                    imageBaseMode = (sizeActual != bitmap.Size)
                        ? PictureBoxSizeMode.Zoom : PictureBoxSizeMode.CenterImage;
                    pictureBox1.SizeMode = imageBaseMode;
                    pictureBox1.Image = bitmap;
                    pictureBox1.BringToFront();
                    // every image starts at 100% with no pan
                    imageZoomSource = bitmap;
                    imageZoom = 1f;
                    imagePanX = 0f;
                    imagePanY = 0f;
                    imagePanning = false;
                    pictureBox1.Cursor = Cursors.Default;

                    if (!noInfo)
                    {
                        lblInfo.Dock = DockStyle.Bottom;
                        lblInfo.Visible = true;
                        lblInfo.BringToFront();
                    }

                    ResumeLayout(true); // ✅ 强制立即执行布局
                    return true;
                }
                catch (Exception ex)
                {
                    QTUtility2.MakeErrorLog(ex, "CreateThumbnail Image Layout");
                    return false;
                }
            }

            // ================= 文本预览逻辑 =================
            if (ExtIsText(ext))
            {
                FileInfo textFileInfo = new FileInfo(path);
                if (!textFileInfo.Exists) {
                    QTUtility2.log("Preview text rejected: file missing");
                    return false;
                }

                try
                {
                    bool fLoadedAll = false;
                    bool isEmptyText = false;
                    string content;
                    ioException = null;

                    if (textFileInfo.Length > 0L)
                    {
                        content = GetCachedFileText(path, out fLoadedAll);
                    }
                    else
                    {
                        isEmptyText = true;
                        content = EMPTYFILE;
                    }

                    if(ExtIsMarkdown(ext)) {
                        content = RenderMarkdown(content);
                    }

                    Color normalColor = QTUtility.InNightMode ? Color.White : SystemColors.InfoText;
                    Color emptyColor = QTUtility.InNightMode ? Color.Gray : SystemColors.GrayText;
                    lblText.ForeColor = (ioException != null) ? Color.Red
                        : (isEmptyText ? emptyColor : normalColor);
                    try
                    {
                        lblText.Font = Config.Tips.PreviewFont;
                        fFontAsigned = true;
                    }
                    catch (Exception e)
                    {
                        QTUtility2.MakeErrorLog(e, "ExtIsText Font");
                        fFontAsigned = false;
                    }

                    int num2 = 0x100;
                    if (fFontAsigned)
                    {
                        num2 = Math.Max((int)(num2 * (Config.Tips.PreviewFont.SizeInPoints / DefaultFont.Size)), 0x80);
                    }
                    formSize.Width = num2;
                    ApplyDirection(lblText, content);

                    using (Graphics g = lblText.CreateGraphics())
                    {
                        SizeF sizeF = g.MeasureString(content, lblText.Font, num2);
                        formSize.Height = (sizeF.Height < 512f || fLoadedAll)
                            ? (int)(sizeF.Height + 8f) : 0x200;
                    }

                    SuspendLayout();

                    // ✅ 显式设置文本模式的控件状态
                    lblText.Visible = true;
                    lblText.Dock = DockStyle.Fill;
                    lblText.Text = content;
                    lblText.BringToFront();

                    // 文本模式不需要 lblInfo
                    lblInfo.Visible = false;
                    lblInfo.Dock = DockStyle.None;

                    ResumeLayout(true); // ✅ 强制立即执行布局
                    return true;
                }
                catch (Exception ex)
                {
                    QTUtility2.MakeErrorLog(ex, "CreateThumbnail Text");
                    QTUtility2.log("Preview rejected: unsupported extension " + ext);
                    return false;
                }
            }

            return false;
        }

       

        protected override void Dispose(bool disposing) {
            CancelDeferredPreview();
            if(mpvVideo != null) {
                try {
                    mpvVideo.Dispose();
                }
                catch(Exception) {
                }
                mpvVideo = null;
            }
            imageCacheStore.Clear();
            if(pdfPollTimer != null) { pdfPollTimer.Stop(); pdfPollTimer.Dispose(); pdfPollTimer = null; }
            if(pdfHost != null) { pdfHost.Dispose(); pdfHost = null; }
            ReleaseImageZoom();
            base.Dispose(disposing);
        }

        private static bool ExtIsDefaultImage(string ext) {
            return GetGDIPSupportedImages().Contains(ext.ToLower());
        }

        private static List<string> GetConfiguredImageExts() {
            return Config.Tips.ImageExt ?? MakeDefaultImgExts();
        }

        private static List<string> GetConfiguredVideoExts() {
            return Config.Tips.VideoExt ?? MakeDefaultVideoExts();
        }

        private static List<string> GetConfiguredTextExts() {
            return Config.Tips.TextExt ?? new Config._Tips().TextExt;
        }

        private static bool ExtIsImage(string ext) {
            return (ext.Length != 0 && GetConfiguredImageExts().Contains(ext.ToLower()) && ext != ".ico");
        }

        private static bool ExtIsVideo(string ext) {
            return (ext.Length != 0 && GetConfiguredVideoExts().Contains(ext.ToLower()));
        }
        private static bool ExtIsMarkdown(string ext) {
            return ext == ".md" || ext == ".markdown" || ext == ".mdown" || ext == ".mkd";
        }

        private static bool ExtIsArchive(string ext) {
            return ext == ".zip" || ext == ".tar" || ext == ".gz" || ext == ".tgz"
                || ext == ".7z" || ext == ".rar" || ext == ".bz2" || ext == ".xz";
        }

        // Kept for the existing call sites: the archive family now covers more than zip.
        private static bool ExtIsZip(string ext) {
            return ExtIsArchive(ext);
        }

        internal static bool IsFolderPath(string path) {
            if(string.IsNullOrEmpty(path)) return false;
            try {
                return Directory.Exists(path);
            }
            catch {
                return false;
            }
        }

        private static bool ExtIsOffice(string ext) {
            return ext == ".docx" || ext == ".pptx" || ext == ".xlsx";
        }

        private static bool ExtIsCode(string ext) {
            switch(ext) {
                case ".cs": case ".js": case ".ts": case ".jsx": case ".tsx": case ".json":
                case ".xml": case ".html": case ".htm": case ".css": case ".scss":
                case ".py": case ".java": case ".c": case ".h": case ".cpp": case ".hpp":
                case ".csx": case ".go": case ".rs": case ".rb": case ".php": case ".sql":
                case ".ps1": case ".psm1": case ".bat": case ".cmd": case ".sh": case ".yml":
                case ".yaml": case ".vb": case ".lua": case ".pl": case ".r":
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Plain-text rendering of a markdown file: headings, lists, quotes, rules and links are laid
        /// out so the preview reads like the document instead of showing the raw markers.
        /// </summary>
        private static string RenderMarkdown(string text) {
            if(text == null) return string.Empty;
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            StringBuilder sb = new StringBuilder();
            bool inFence = false;
            int blank = 0;
            foreach(string rawLine in lines) {
                string line = rawLine;
                if(line.TrimStart().StartsWith("```")) {
                    inFence = !inFence;
                    blank = 0;
                    continue;
                }
                if(inFence) {
                    sb.AppendLine("    " + line);
                    blank = 0;
                    continue;
                }
                if(line.Trim().Length == 0) {
                    blank++;
                    if(blank <= 1) sb.AppendLine();
                    continue;
                }
                blank = 0;
                string t = line.TrimEnd();
                int hashes = 0;
                while(hashes < t.Length && t[hashes] == '#') hashes++;
                if(hashes > 0 && hashes <= 6 && hashes < t.Length && t[hashes] == ' ') {
                    string head = t.Substring(hashes + 1).Trim();
                    sb.AppendLine(head);
                    sb.AppendLine(new string('=', Math.Min(60, Math.Max(4, head.Length))));
                    continue;
                }
                if(t.StartsWith("> ")) {
                    sb.AppendLine("| " + InlineMarkdown(t.Substring(2)));
                    continue;
                }
                if(t == "---" || t == "***" || t == "___") {
                    sb.AppendLine(new string('-', 40));
                    continue;
                }
                string trimmed = t.TrimStart();
                int indent = t.Length - trimmed.Length;
                if(trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("+ ")) {
                    sb.AppendLine(new string(' ', indent) + "\u2022 " + InlineMarkdown(trimmed.Substring(2)));
                    continue;
                }
                sb.AppendLine(InlineMarkdown(t));
            }
            return sb.ToString();
        }

        private static string InlineMarkdown(string s) {
            int guard = 0;
            while(guard++ < 200) {
                int open = s.IndexOf('[');
                if(open < 0) break;
                int mid = s.IndexOf("](", open);
                if(mid < 0) break;
                int close = s.IndexOf(')', mid + 2);
                if(close < 0) break;
                s = s.Substring(0, open) + s.Substring(open + 1, mid - open - 1) + " (" + s.Substring(mid + 2, close - mid - 2) + ")" + s.Substring(close + 1);
            }
            s = s.Replace("**", string.Empty).Replace("__", string.Empty);
            s = s.Replace("`", string.Empty);
            return s;
        }

        /// <summary>
        /// Lists the entries of a zip archive from its central directory, without extracting anything.
        /// </summary>
        private static int ReadFully(Stream stream, byte[] buffer, int count) {
            int total = 0;
            while(total < count) {
                int read = stream.Read(buffer, total, count - total);
                if(read <= 0) break;
                total += read;
            }
            return total;
        }

        private static string ListTarStream(Stream stream, string title) {
            byte[] header = new byte[512];
            List<string> lines = new List<string>();
            int count = 0;
            while(true) {
                if(ReadFully(stream, header, 512) != 512) break;
                bool blank = true;
                for(int i = 0; i < 512; i++) {
                    if(header[i] != 0) {
                        blank = false;
                        break;
                    }
                }
                if(blank) break;
                string name = Encoding.UTF8.GetString(header, 0, 100).TrimEnd('\0');
                if(header[257] == 'u' && header[258] == 's' && header[259] == 't' && header[260] == 'a' && header[261] == 'r') {
                    string prefix = Encoding.UTF8.GetString(header, 345, 155).TrimEnd('\0');
                    if(prefix.Length > 0) name = prefix + "/" + name;
                }
                long size = 0;
                try {
                    string sizeField = Encoding.ASCII.GetString(header, 124, 12).Trim('\0', ' ');
                    if(sizeField.Length > 0) size = Convert.ToInt64(sizeField, 8);
                }
                catch {
                }
                char type = (char)header[156];
                count++;
                if(lines.Count < 400) {
                    if(type == '5' || name.EndsWith("/")) lines.Add(name);
                    else lines.Add(name + "   " + FormatSize(size));
                }
                long skip = ((size + 511) / 512) * 512;
                if(skip > 0) {
                    if(stream.CanSeek) {
                        stream.Seek(skip, SeekOrigin.Current);
                    }
                    else {
                        long left = skip;
                        byte[] junk = new byte[8192];
                        while(left > 0) {
                            int read = stream.Read(junk, 0, (int)Math.Min(8192, left));
                            if(read <= 0) break;
                            left -= read;
                        }
                    }
                }
            }
            if(count == 0) return null;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("TAR archive: " + count + " entries");
            sb.AppendLine();
            foreach(string line in lines) {
                sb.AppendLine(line);
            }
            if(count > lines.Count) sb.AppendLine("... " + (count - lines.Count) + " more entries");
            return sb.ToString();
        }

        private static string ListGzipArchive(string path) {
            string name = Path.GetFileName(path);
            bool looksTar = path.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
            try {
                using(FileStream fs = File.OpenRead(path))
                using(GZipStream gz = new GZipStream(fs, CompressionMode.Decompress)) {
                    if(looksTar) return ListTarStream(gz, name);
                    long total = 0;
                    byte[] buffer = new byte[65536];
                    int read;
                    while((read = gz.Read(buffer, 0, buffer.Length)) > 0) {
                        total += read;
                        if(total > 67108864L) break;
                    }
                    return "GZIP archive: 1 entry\r\n\r\n" + name + "   " + FormatSize(total);
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview gzip listing");
                return null;
            }
        }

        // 7z, RAR, BZ2 and XZ come from SharpCompress (MIT), which is embedded in QTTabBar.dll
        // and loaded by the AssemblyResolve hook in QTUtility - no extra file is installed.
        private static string ListCompressedArchive(string path, string archiveExt) {
            try {
                using(SharpCompress.Archives.IArchive archive = SharpCompress.Archives.ArchiveFactory.Open(path)) {
                    StringBuilder sb = new StringBuilder();
                    int total = 0;
                    int shown = 0;
                    foreach(SharpCompress.Archives.IArchiveEntry entry in archive.Entries) {
                        if(entry.IsDirectory) continue;
                        total++;
                        if(shown < 400) {
                            long size = 0;
                            try {
                                size = entry.Size;
                            }
                            catch {
                            }
                            sb.AppendLine(entry.Key + "   " + FormatSize(size));
                            shown++;
                        }
                    }
                    if(total == 0) return null;
                    StringBuilder head = new StringBuilder();
                    head.AppendLine(archiveExt.Substring(1).ToUpper() + " archive: " + total + " entries");
                    head.AppendLine();
                    head.Append(sb);
                    if(total > shown) head.AppendLine("... " + (total - shown) + " more entries");
                    return head.ToString();
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview archive listing " + archiveExt);
                return null;
            }
        }

        private static string ListArchive(string path) {
            string archiveExt = Path.GetExtension(path).ToLower();
            if(archiveExt == ".tar") {
                try {
                    using(FileStream tarStream = File.OpenRead(path)) {
                        return ListTarStream(tarStream, Path.GetFileName(path));
                    }
                }
                catch(Exception e) {
                    QTUtility2.MakeErrorLog(e, "Preview tar listing");
                    return null;
                }
            }
            if(archiveExt == ".gz" || archiveExt == ".tgz") {
                return ListGzipArchive(path);
            }
            if(archiveExt == ".7z" || archiveExt == ".rar" || archiveExt == ".bz2" || archiveExt == ".xz") {
                return ListCompressedArchive(path, archiveExt);
            }
            byte[] tail = new byte[65536];
            using(FileStream fs = File.OpenRead(path)) {
                long total = fs.Length;
                if(total < 22) return null;
                int read = (int)Math.Min(65536L, total);
                fs.Seek(total - read, SeekOrigin.Begin);
                int got = fs.Read(tail, 0, read);
                if(got < 22) return null;
                int eocd = -1;
                for(int i = got - 22; i >= 0; i--) {
                    if(tail[i] == 0x50 && tail[i + 1] == 0x4b && tail[i + 2] == 0x05 && tail[i + 3] == 0x06) {
                        eocd = i;
                        break;
                    }
                }
                if(eocd < 0) return null;
                int count = BitConverter.ToUInt16(tail, eocd + 10);
                long cdOffset = BitConverter.ToUInt32(tail, eocd + 16);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("ZIP archive: " + count + " entries");
                sb.AppendLine();
                fs.Seek(cdOffset, SeekOrigin.Begin);
                byte[] head = new byte[46];
                int shown = 0;
                for(int i = 0; i < count && shown < 400; i++) {
                    if(fs.Read(head, 0, 46) != 46) break;
                    if(!(head[0] == 0x50 && head[1] == 0x4b && head[2] == 0x01 && head[3] == 0x02)) break;
                    int nameLen = BitConverter.ToUInt16(head, 28);
                    int extraLen = BitConverter.ToUInt16(head, 30);
                    int commentLen = BitConverter.ToUInt16(head, 32);
                    long uncompressed = BitConverter.ToUInt32(head, 24);
                    byte[] nameBytes = new byte[nameLen];
                    if(fs.Read(nameBytes, 0, nameLen) != nameLen) break;
                    string name = Encoding.UTF8.GetString(nameBytes);
                    fs.Seek(extraLen + commentLen, SeekOrigin.Current);
                    if(name.EndsWith("/")) {
                        sb.AppendLine(name);
                    }
                    else {
                        sb.AppendLine(name + "   " + FormatSize(uncompressed));
                    }
                    shown++;
                }
                if(count > shown) sb.AppendLine("... " + (count - shown) + " more entries");
                return sb.ToString();
            }
        }

        // ---- folder preview -------------------------------------------------------------
        // Hovering a folder lists what is inside it. Clicking a folder in the list goes into it
        // in place (with ".." to come back out), clicking a file opens it. Folders come first,
        // then files, each with a size; the list is capped so a huge folder cannot stall.
        private bool CreateFolderPreview(string path, ref Size formSize) {
            if(!Config.Tips.ShowFolderPreviews) return false;
            string content;
            try {
                content = BuildFolderListing(path);
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview folder listing");
                return false;
            }
            if(string.IsNullOrEmpty(content)) return false;
            isFolderPreviewActive = true;
            folderPreviewPath = path;
            if(!ShowTextBlock(content, ref formSize)) return false;
            try {
                folderPreviewLineHeight = Math.Max(10, TextRenderer.MeasureText("Wg", lblText.Font).Height);
            }
            catch {
                folderPreviewLineHeight = 16;
            }
            return true;
        }

        private string BuildFolderListing(string path) {
            folderPreviewDirLines.Clear();
            folderPreviewDirPaths.Clear();
            folderPreviewFileLines.Clear();
            folderPreviewFilePaths.Clear();
            List<string> dirs = new List<string>();
            List<string> files = new List<string>();
            try {
                foreach(string d in Directory.GetDirectories(path)) {
                    dirs.Add(d);
                }
                foreach(string f in Directory.GetFiles(path)) {
                    files.Add(f);
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview folder enumerate");
                return null;
            }
            dirs.Sort((a, b) => string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCultureIgnoreCase));
            files.Sort((a, b) => string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCultureIgnoreCase));
            int max = Math.Max(5, Config.Tips.FolderPreviewMaxItems);
            StringBuilder sb = new StringBuilder();
            string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if(string.IsNullOrEmpty(name)) name = path;
            sb.AppendLine(name);
            sb.AppendLine(dirs.Count + " folders, " + files.Count + " files");
            int line = 2;
            if(folderPreviewStack.Count > 0) {
                sb.AppendLine("..");
                folderPreviewDirLines.Add(line);
                folderPreviewDirPaths.Add("..");
                line++;
            }
            int shown = 0;
            foreach(string d in dirs) {
                if(shown >= max) break;
                sb.AppendLine("[dir]  " + Path.GetFileName(d));
                folderPreviewDirLines.Add(line);
                folderPreviewDirPaths.Add(d);
                line++;
                shown++;
            }
            foreach(string f in files) {
                if(shown >= max) break;
                long length = 0;
                try {
                    length = new FileInfo(f).Length;
                }
                catch {
                }
                sb.AppendLine("       " + Path.GetFileName(f) + "   " + FormatSize(length));
                folderPreviewFileLines.Add(line);
                folderPreviewFilePaths.Add(f);
                line++;
                shown++;
            }
            int total = dirs.Count + files.Count;
            if(total > shown) {
                sb.AppendLine("... " + (total - shown) + " more");
            }
            return sb.ToString();
        }

        private string FolderPreviewPathAtLine(int line) {
            for(int i = 0; i < folderPreviewDirLines.Count; i++) {
                if(folderPreviewDirLines[i] == line) return folderPreviewDirPaths[i];
            }
            return null;
        }

        private string FolderPreviewFileAtLine(int line) {
            for(int i = 0; i < folderPreviewFileLines.Count; i++) {
                if(folderPreviewFileLines[i] == line) return folderPreviewFilePaths[i];
            }
            return null;
        }

        private int FolderPreviewLineFromPoint(Point point) {
            if(folderPreviewLineHeight <= 0) return -1;
            int y = point.Y - lblText.Padding.Top;
            if(y < 0) return -1;
            return y / folderPreviewLineHeight;
        }

        private void FolderPreviewMouseMove(object sender, MouseEventArgs e) {
            if(!isFolderPreviewActive) return;
            int line = FolderPreviewLineFromPoint(e.Location);
            folderPreviewHotLine = line;
            Cursor = FolderPreviewPathAtLine(line) != null ? Cursors.Hand : Cursors.Default;
        }

        private void FolderPreviewMouseUp(object sender, MouseEventArgs e) {
            if(!isFolderPreviewActive || e.Button != MouseButtons.Left) return;
            int line = FolderPreviewLineFromPoint(e.Location);
            string dir = FolderPreviewPathAtLine(line);
            if(dir != null) {
                NavigateFolderPreview(dir);
                return;
            }
            string file = FolderPreviewFileAtLine(line);
            if(file != null) {
                try {
                    System.Diagnostics.Process.Start(file);
                }
                catch(Exception ex) {
                    QTUtility2.MakeErrorLog(ex, "Preview open file");
                }
            }
        }

        private void NavigateFolderPreview(string dir) {
            string target;
            if(dir == "..") {
                if(folderPreviewStack.Count == 0) return;
                target = folderPreviewStack[folderPreviewStack.Count - 1];
                folderPreviewStack.RemoveAt(folderPreviewStack.Count - 1);
            }
            else {
                folderPreviewStack.Add(folderPreviewPath);
                target = dir;
            }
            Size size = new Size(Width, Height);
            isFolderPreviewActive = false;
            if(!CreateFolderPreview(target, ref size)) {
                // Nothing readable in there: stay where we were.
                isFolderPreviewActive = true;
                return;
            }
            Rectangle work = Screen.FromPoint(Control.MousePosition).WorkingArea;
            int width = Math.Max(200, Math.Min(size.Width + 8, work.Width));
            int height = Math.Max(120, Math.Min(size.Height + 8, work.Height));
            ClientSize = new Size(width, height);
            if(Right > work.Right) Left = Math.Max(work.Left, work.Right - Width);
            if(Bottom > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height);
        }

        private bool CreateArchivePreview(string path, ref Size formSize) {
            if(IsOversizedForPreview(path, PreviewContentSizeLimit, "archive")) return false;
            string content;
            try {
                content = GetCachedDerivedText(path, delegate { return ListArchive(path); });
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview archive listing");
                return false;
            }
            if(string.IsNullOrEmpty(content)) {
                QTUtility2.log("Preview archive rejected: no central directory");
                return false;
            }
            return ShowTextBlock(content, ref formSize);
        }

        private bool ShowTextBlock(string content, ref Size formSize) {
            Color normalColor = QTUtility.InNightMode ? Color.White : SystemColors.InfoText;
            lblText.ForeColor = normalColor;
            try {
                lblText.Font = Config.Tips.PreviewFont;
                fFontAsigned = true;
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview text block font");
                fFontAsigned = false;
            }
            int num2 = 0x100;
            if(fFontAsigned) {
                num2 = Math.Max((int)(num2 * (Config.Tips.PreviewFont.SizeInPoints / DefaultFont.Size)), 0x80);
            }
            formSize.Width = num2;
            ApplyDirection(lblText, content);
            using(Graphics g = lblText.CreateGraphics()) {
                SizeF sizeF = g.MeasureString(content, lblText.Font, num2);
                formSize.Height = (sizeF.Height < 512f) ? (int)(sizeF.Height + 8f) : 0x200;
            }
            SuspendLayout();
            lblText.Visible = true;
            lblText.Dock = DockStyle.Fill;
            lblText.Text = content;
            lblText.BringToFront();
            lblInfo.Visible = false;
            lblInfo.Dock = DockStyle.None;
            ResumeLayout(true);
            return true;
        }

        // ---- text direction (Arabic / Hebrew) --------------------------------------------
        // The preview shows Arabic and Hebrew files, so every text surface has to choose a
        // paragraph direction. 0 = auto (per document), 1 = force left-to-right, 2 = force
        // right-to-left; the option lives in the preview settings.
        private static bool ContainsRtl(string text) {
            if(string.IsNullOrEmpty(text)) return false;
            for(int i = 0; i < text.Length; i++) {
                char c = text[i];
                if((c >= 0x0590 && c <= 0x05FF) || (c >= 0x0600 && c <= 0x06FF)
                    || (c >= 0x0700 && c <= 0x074F) || (c >= 0x0750 && c <= 0x077F)
                    || (c >= 0x08A0 && c <= 0x08FF) || (c >= 0xFB1D && c <= 0xFDFF)
                    || (c >= 0xFE70 && c <= 0xFEFF)) {
                    return true;
                }
            }
            return false;
        }

        private static int TextDirectionMode() {
            try {
                return Math.Max(0, Math.Min(2, Config.Tips.PreviewTextDirection));
            }
            catch(Exception) {
                return 0;
            }
        }

        private static bool IsRtlContent(string text) {
            int mode = TextDirectionMode();
            if(mode == 2) return true;
            if(mode == 1) return false;
            return ContainsRtl(text);
        }

        // Arabic and Hebrew need a family that carries the glyphs; the preview font keeps its
        // size, but its family may be a code font with no Arabic coverage.
        private static Font DirectionFont(Font current, bool rtl) {
            if(!rtl || current == null) return current;
            try {
                if(string.Equals(current.FontFamily.Name, "Segoe UI", StringComparison.OrdinalIgnoreCase)) {
                    return current;
                }
                return new Font("Segoe UI", current.SizeInPoints, current.Style);
            }
            catch(Exception) {
                return current;
            }
        }

        // Applies the chosen direction to a plain text surface.
        private static void ApplyDirection(Label label, string content) {
            bool rtl = IsRtlContent(content);
            try {
                label.RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
                label.TextAlign = rtl ? System.Drawing.ContentAlignment.TopRight : System.Drawing.ContentAlignment.TopLeft;
                label.Font = DirectionFont(label.Font, rtl);
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview text direction");
            }
        }

        private const int OfficeTextLimit = 20000;

        /// <summary>
        /// Reads one entry out of a zip container. Office documents are zips of XML, so the same
        /// reader that lists archives can pull out the document parts.
        /// </summary>
        private static byte[] ReadZipEntry(string path, string entryName, int maxBytes) {
            using(FileStream fs = File.OpenRead(path)) {
                long total = fs.Length;
                if(total < 22) return null;
                int readLen = (int)Math.Min(65536L, total);
                byte[] tail = new byte[readLen];
                fs.Seek(total - readLen, SeekOrigin.Begin);
                int got = fs.Read(tail, 0, readLen);
                if(got < 22) return null;
                int eocd = -1;
                for(int i = got - 22; i >= 0; i--) {
                    if(tail[i] == 0x50 && tail[i + 1] == 0x4b && tail[i + 2] == 0x05 && tail[i + 3] == 0x06) {
                        eocd = i;
                        break;
                    }
                }
                if(eocd < 0) return null;
                int count = BitConverter.ToUInt16(tail, eocd + 10);
                long cdOffset = BitConverter.ToUInt32(tail, eocd + 16);
                fs.Seek(cdOffset, SeekOrigin.Begin);
                byte[] head = new byte[46];
                for(int i = 0; i < count; i++) {
                    if(fs.Read(head, 0, 46) != 46) return null;
                    if(!(head[0] == 0x50 && head[1] == 0x4b && head[2] == 0x01 && head[3] == 0x02)) return null;
                    int method = BitConverter.ToUInt16(head, 10);
                    long compSize = BitConverter.ToUInt32(head, 20);
                    int nameLen = BitConverter.ToUInt16(head, 28);
                    int extraLen = BitConverter.ToUInt16(head, 30);
                    int commentLen = BitConverter.ToUInt16(head, 32);
                    long localOffset = BitConverter.ToUInt32(head, 42);
                    byte[] nameBytes = new byte[nameLen];
                    if(fs.Read(nameBytes, 0, nameLen) != nameLen) return null;
                    string name = Encoding.UTF8.GetString(nameBytes);
                    fs.Seek(extraLen + commentLen, SeekOrigin.Current);
                    if(!string.Equals(name, entryName, StringComparison.OrdinalIgnoreCase)) continue;
                    if(compSize <= 0 || compSize > maxBytes) return null;
                    fs.Seek(localOffset, SeekOrigin.Begin);
                    byte[] local = new byte[30];
                    if(fs.Read(local, 0, 30) != 30) return null;
                    int lNameLen = BitConverter.ToUInt16(local, 26);
                    int lExtraLen = BitConverter.ToUInt16(local, 28);
                    fs.Seek(lNameLen + lExtraLen, SeekOrigin.Current);
                    byte[] data = new byte[compSize];
                    if(fs.Read(data, 0, (int)compSize) != (int)compSize) return null;
                    if(method == 0) return data;
                    using(MemoryStream input = new MemoryStream(data))
                    using(DeflateStream inflate = new DeflateStream(input, CompressionMode.Decompress))
                    using(MemoryStream output = new MemoryStream()) {
                        inflate.CopyTo(output);
                        return output.ToArray();
                    }
                }
                return null;
            }
        }

        private static string[] ListZipEntryNames(string path) {
            byte[] tail = new byte[65536];
            using(FileStream fs = File.OpenRead(path)) {
                long total = fs.Length;
                if(total < 22) return new string[0];
                int read = (int)Math.Min(65536L, total);
                fs.Seek(total - read, SeekOrigin.Begin);
                int got = fs.Read(tail, 0, read);
                if(got < 22) return new string[0];
                int eocd = -1;
                for(int i = got - 22; i >= 0; i--) {
                    if(tail[i] == 0x50 && tail[i + 1] == 0x4b && tail[i + 2] == 0x05 && tail[i + 3] == 0x06) {
                        eocd = i;
                        break;
                    }
                }
                if(eocd < 0) return new string[0];
                int count = BitConverter.ToUInt16(tail, eocd + 10);
                long cdOffset = BitConverter.ToUInt32(tail, eocd + 16);
                fs.Seek(cdOffset, SeekOrigin.Begin);
                byte[] head = new byte[46];
                string[] names = new string[count];
                int found = 0;
                for(int i = 0; i < count && found < count; i++) {
                    if(fs.Read(head, 0, 46) != 46) break;
                    if(!(head[0] == 0x50 && head[1] == 0x4b && head[2] == 0x01 && head[3] == 0x02)) break;
                    int nameLen = BitConverter.ToUInt16(head, 28);
                    int extraLen = BitConverter.ToUInt16(head, 30);
                    int commentLen = BitConverter.ToUInt16(head, 32);
                    byte[] nameBytes = new byte[nameLen];
                    if(fs.Read(nameBytes, 0, nameLen) != nameLen) break;
                    names[found++] = Encoding.UTF8.GetString(nameBytes);
                    fs.Seek(extraLen + commentLen, SeekOrigin.Current);
                }
                return names;
            }
        }

        private static string StripXml(string xml, string paragraphBreak) {
            if(xml == null) return string.Empty;
            if(!string.IsNullOrEmpty(paragraphBreak)) {
                xml = xml.Replace(paragraphBreak, "\n");
            }
            StringBuilder sb = new StringBuilder(xml.Length);
            bool inTag = false;
            for(int i = 0; i < xml.Length; i++) {
                char c = xml[i];
                if(c == '<') {
                    inTag = true;
                    continue;
                }
                if(c == '>') {
                    inTag = false;
                    continue;
                }
                if(!inTag) sb.Append(c);
            }
            string text = sb.ToString();
            text = text.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'");
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            while(text.Contains("\n\n\n")) {
                text = text.Replace("\n\n\n", "\n\n");
            }
            text = text.Trim();
            if(text.Length > OfficeTextLimit) {
                text = text.Substring(0, OfficeTextLimit) + "\n... (preview truncated)";
            }
            return text;
        }

        private static string ExtractOfficeText(string path, string ext) {
            StringBuilder sb = new StringBuilder();
            if(ext == ".docx") {
                byte[] part = ReadZipEntry(path, "word/document.xml", 8 * 1024 * 1024);
                if(part == null) return null;
                sb.Append(StripXml(Encoding.UTF8.GetString(part), "</w:p>"));
            }
            else if(ext == ".pptx") {
                string[] names = ListZipEntryNames(path);
                int slide = 0;
                foreach(string name in names) {
                    if(name == null) continue;
                    if(!name.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase)) continue;
                    if(!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                    slide++;
                    byte[] part = ReadZipEntry(path, name, 4 * 1024 * 1024);
                    if(part == null) continue;
                    string text = StripXml(Encoding.UTF8.GetString(part), "</a:p>");
                    if(text.Length == 0) continue;
                    sb.AppendLine("Slide " + slide);
                    sb.AppendLine(text);
                    sb.AppendLine();
                    if(sb.Length > OfficeTextLimit) break;
                }
            }
            else if(ext == ".xlsx") {
                byte[] shared = ReadZipEntry(path, "xl/sharedStrings.xml", 8 * 1024 * 1024);
                if(shared != null) {
                    string text = StripXml(Encoding.UTF8.GetString(shared).Replace("</si>", "</si>\n"), null);
                    sb.AppendLine("Cells");
                    sb.AppendLine();
                    sb.AppendLine(text);
                }
                else {
                    sb.AppendLine("No shared text in this workbook (numbers only, or an empty sheet).");
                }
            }
            string result = sb.ToString().Trim();
            if(result.Length > OfficeTextLimit) {
                result = result.Substring(0, OfficeTextLimit) + "\n... (preview truncated)";
            }
            return result;
        }

        private bool CreateOfficePreview(string path, string ext, ref Size formSize) {
            if(IsOversizedForPreview(path, PreviewContentSizeLimit, "office")) return false;
            string content;
            try {
                content = GetCachedDerivedText(path, delegate { return ExtractOfficeText(path, ext); });
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview office text");
                return false;
            }
            if(string.IsNullOrEmpty(content)) {
                content = "No readable text found in this document.";
            }
            return ShowTextBlock(content, ref formSize);
        }

        private static readonly string[] CodeKeywords = {
            "abstract","as","async","await","base","bool","break","byte","case","catch","char","class","const",
            "continue","default","delegate","do","double","else","enum","event","explicit","extern","false",
            "finally","fixed","float","for","foreach","function","get","goto","if","implicit","in","int",
            "interface","internal","is","let","lock","long","namespace","new","null","object","operator","out",
            "override","params","private","protected","public","readonly","ref","return","sbyte","sealed","set",
            "short","sizeof","stackalloc","static","string","struct","switch","this","throw","true","try",
            "typeof","uint","ulong","unchecked","unsafe","ushort","using","var","virtual","void","volatile",
            "while","yield","def","elif","except","lambda","None","True","False","and","or","not","pass",
            "raise","with","print","import","from","export","extends","implements","instanceof","new","super",
            "select","update","insert","delete","where","join","group","order","by","limit","create","table",
            "begin","end","then","procedure","declare","set"
        };

        private static bool IsKeyword(string word) {
            for(int i = 0; i < CodeKeywords.Length; i++) {
                if(string.Equals(CodeKeywords[i], word, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static string RtfEscape(string text) {
            StringBuilder sb = new StringBuilder(text.Length + 8);
            foreach(char c in text) {
                switch(c) {
                    case '\\': sb.Append("\\\\"); break;
                    case '{': sb.Append("\\{"); break;
                    case '}': sb.Append("\\}"); break;
                    case '\t': sb.Append("\\tab "); break;
                    default:
                        if(c < 128) sb.Append(c);
                        else sb.Append("\\u" + ((int)c) + "?");
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Turns source code into RTF with comments, strings, keywords and numbers coloured. This is a
        /// small tokenizer written for the preview, not a full parser: it never changes the text.
        /// </summary>
        private static string BuildCodeRtf(string code, bool night, float points) {
            string normal = night ? "\\red255\\green255\\blue255" : "\\red0\\green0\\blue0";
            string comment = night ? "\\red106\\green153\\blue85" : "\\red0\\green128\\blue0";
            string strColor = night ? "\\red206\\green145\\blue120" : "\\red163\\green21\\blue21";
            string keyword = night ? "\\red86\\green156\\blue214" : "\\red0\\green0\\blue255";
            string number = night ? "\\red181\\green206\\blue168" : "\\red128\\green0\\blue128";
            StringBuilder rtf = new StringBuilder(code.Length * 2 + 512);
            rtf.Append("{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 Consolas;}}");
            rtf.Append("{\\colortbl;" + normal + ";" + comment + ";" + strColor + ";" + keyword + ";" + number + ";}");
            int half = (int)Math.Round(points * 2.0);
            if(half < 12) half = 12;
            rtf.Append("\\f0\\fs" + half + "\\cf1 ");
            if(IsRtlContent(code)) {
                rtf.Append("\\rtlpar ");
            }
            int i = 0;
            bool inBlock = false;
            while(i < code.Length) {
                char c = code[i];
                if(c == '\r') { i++; continue; }
                if(c == '\n') { rtf.Append("\\par\n"); i++; continue; }
                if(inBlock) {
                    int end = code.IndexOf("*/", i, StringComparison.Ordinal);
                    string part = end < 0 ? code.Substring(i) : code.Substring(i, end - i + 2);
                    rtf.Append("\\cf2 " + RtfEscape(part) + "\\cf1 ");
                    i += part.Length;
                    if(end >= 0) inBlock = false;
                    continue;
                }
                if(c == '/' && i + 1 < code.Length && code[i + 1] == '/') {
                    rtf.Append("\\cf2 " + RtfEscape(code.Substring(i)) + "\\cf1 ");
                    i = code.Length;
                    break;
                }
                if(c == '/' && i + 1 < code.Length && code[i + 1] == '*') {
                    inBlock = true;
                    continue;
                }
                if(c == '#' && (i == 0 || char.IsWhiteSpace(code[i - 1]))) {
                    rtf.Append("\\cf2 " + RtfEscape(code.Substring(i)) + "\\cf1 ");
                    i = code.Length;
                    break;
                }
                if(c == '"' || c == '\'') {
                    int j = i + 1;
                    while(j < code.Length && code[j] != c && code[j] != '\n') {
                        if(code[j] == '\\') j++;
                        j++;
                    }
                    if(j < code.Length && code[j] == c) j++;
                    rtf.Append("\\cf3 " + RtfEscape(code.Substring(i, Math.Min(j, code.Length) - i)) + "\\cf1 ");
                    i = j;
                    continue;
                }
                if(char.IsDigit(c)) {
                    int j = i;
                    while(j < code.Length && (char.IsDigit(code[j]) || code[j] == '.' || code[j] == 'x' ||
                          (code[j] >= 'a' && code[j] <= 'f') || (code[j] >= 'A' && code[j] <= 'F'))) j++;
                    rtf.Append("\\cf5 " + RtfEscape(code.Substring(i, j - i)) + "\\cf1 ");
                    i = j;
                    continue;
                }
                if(char.IsLetter(c) || c == '_') {
                    int j = i;
                    while(j < code.Length && (char.IsLetterOrDigit(code[j]) || code[j] == '_')) j++;
                    string word = code.Substring(i, j - i);
                    if(IsKeyword(word)) {
                        rtf.Append("\\cf4 " + RtfEscape(word) + "\\cf1 ");
                    }
                    else {
                        rtf.Append(RtfEscape(word));
                    }
                    i = j;
                    continue;
                }
                rtf.Append(RtfEscape(c.ToString()));
                i++;
            }
            rtf.Append("}");
            return rtf.ToString();
        }

        private bool CreateCodePreview(string path, string ext, ref Size formSize) {
            if(IsOversizedForPreview(path, PreviewContentSizeLimit, "code")) return false;
            try {
                bool loadedAll;
                string code = GetCachedFileText(path, out loadedAll);
                if(code == null) return false;
                Font font = Config.Tips.PreviewFont;
                int lines = 0;
                int longest = 0;
                foreach(string line in code.Replace("\r\n", "\n").Split('\n')) {
                    lines++;
                    if(line.Length > longest) longest = line.Length;
                }
                using(Graphics g = lblText.CreateGraphics()) {
                    SizeF one = g.MeasureString("W", font);
                    int width = (int)Math.Min(900, Math.Max(320, (longest + 2) * (one.Width * 0.62f)));
                    int lineHeight = (int)Math.Ceiling(one.Height);
                    int height = Math.Min(560, Math.Max(80, lines * lineHeight + 12));
                    formSize = new Size(width, height);
                }
                SuspendLayout();
                rtbCode.Bounds = new Rectangle(0, 0, formSize.Width, formSize.Height);
                rtbCode.Dock = DockStyle.Fill;
                rtbCode.Rtf = BuildCodeRtf(code, QTUtility.InNightMode, font.SizeInPoints);
                rtbCode.RightToLeft = IsRtlContent(code) ? RightToLeft.Yes : RightToLeft.No;
                rtbCode.Visible = true;
                rtbCode.BringToFront();
                lblInfo.Visible = false;
                lblInfo.Dock = DockStyle.None;
                ResumeLayout(true);
                return true;
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview code");
                return false;
            }
        }

        public static bool ExtIsSupported(string ext)
        {
            if (ExtIsPdf(ext) || ExtIsZip(ext) || ExtIsMarkdown(ext) || ExtIsOffice(ext) || ExtIsCode(ext))
            {
                return true;
            }
            if (!ExtIsImage(ext) && !ExtIsVideo(ext))
            {
                if (ExtIsText(ext)) return true;
                // Anything else: show it as text when the option is on. Files that turn out to
                // be binary are rejected by the text reader, so a wrong guess costs nothing.
                return Config.Tips.PreviewAllExtensions && ext.Length != 0;
            }
            return true;
        }

        private static bool ExtIsText(string ext) {
            return (ext.Length != 0 && GetConfiguredTextExts().Contains(ext.ToLower()));
        }


        private static string FormatSize(long size) {
            string str = size + " bytes";
            if(size >= 0x400L) {
                str = Math.Round(((size) / 1024.0), 1) + " KB";
            }
            if(size >= 0x100000L) {
                str = Math.Round(((size) / 1048576.0), 1) + " MB";
            }
            return str;
        }

        private static string GetGDIPSupportedImages() {
            if(supportedImages == null) {
                ImageCodecInfo[] imageDecoders = ImageCodecInfo.GetImageDecoders();
                StringBuilder builder = new StringBuilder();
                foreach(ImageCodecInfo info in imageDecoders) {
                    builder.Append(info.FilenameExtension + ";");
                }
                supportedImages = builder.ToString()
                    .ToLower()
                    .Replace("*", string.Empty)
                    .Replace(".ico;", string.Empty);
            }
            return supportedImages;
        }

        public bool HideToolTip2()
        {
            if(PdfShouldKeepAlive()) {
                return false;
            }
            StopPdfPreview();
            // 隐藏时务必停止视频
            StopVideoPreview();

            if (fIsShownByKey)
            {
                fIsShownByKey = false;
                return false;
            }
            isShowing = false;
            PInvoke.ShowWindow(Handle, 0);
            ReleaseImageZoom();
            pictureBox1.Image = null;

            if (ThumbnailVisibleChanged != null)
            {
                ThumbnailVisibleChanged(this, new QEventArgs(ArrowDirection.Down));
            }
            return true;
        }

        public bool HideToolTip() {
            if(PdfShouldKeepAlive()) {
                return false;
            }
            StopPdfPreview();

            // 隐藏时务必停止视频
            StopVideoPreview();

            if (fIsShownByKey) {
                fIsShownByKey = false;
                return false;
            }
            isShowing = false;
            PInvoke.ShowWindow(Handle, 0);
            ReleaseImageZoom();
            pictureBox1.Image = null;


            if (ThumbnailVisibleChanged != null) {
                ThumbnailVisibleChanged(this, new QEventArgs(ArrowDirection.Down));
            }
            return true;
        }

        private void InitializeComponent() {
            pictureBox1 = new PictureBox();
            // Video preview: WPF MediaElement hosted via ElementHost, borderless and fills the preview area
            videoPlayer = new System.Windows.Controls.MediaElement();
            videoPlayer.LoadedBehavior = System.Windows.Controls.MediaState.Manual;
            videoPlayer.UnloadedBehavior = System.Windows.Controls.MediaState.Manual;
            videoPlayer.ScrubbingEnabled = false;


            videoHost = new ElementHost();
            videoHost.Dock = DockStyle.None;
            videoHost.BackColor = Color.Black;
            videoPanel = new VideoPlayerPanel(videoPlayer);
            videoPanel.OnClose = PlayerClose;
            videoPanel.OnState = PlayerSetState;
            videoPanel.OnDrag = PlayerDrag;
            videoPanel.OnPin = PlayerPin;
            videoHost.Child = videoPanel;
            videoHost.Visible = false;
            lblText = new Label();
            lblInfo = new Label();
            ((ISupportInitialize)pictureBox1).BeginInit();
            SuspendLayout();
            Color foreColor = QTUtility.InNightMode ? Color.White : SystemColors.InfoText;
            Color backColor = QTUtility.InNightMode ? Color.FromArgb(32, 32, 32) : SystemColors.Info;
            lblInfo.ForeColor = foreColor;
            lblInfo.BackColor = Color.Transparent;
            lblInfo.Dock = DockStyle.Bottom;
            lblInfo.Padding = new Padding(4);
            lblInfo.Size = new Size(0x10, 50);
            lblInfo.UseMnemonic = false;
            pictureBox1.BackColor = Color.Transparent;
            pictureBox1.Dock = DockStyle.Fill;
            pictureBox1.Location = new Point(0, 0);
            pictureBox1.Padding = new Padding(4);
            pictureBox1.Size = new Size(0x100, 0x80);
            pictureBox1.SizeMode = PictureBoxSizeMode.CenterImage;
            pictureBox1.TabStop = false;
            lblText.AutoEllipsis = true;
            lblText.ForeColor = foreColor;
            lblText.BackColor = Color.Transparent;
            lblText.Dock = DockStyle.Fill;
            lblText.Location = new Point(0, 0);
            lblText.Padding = new Padding(4);
            lblText.Size = new Size(0x100, 0x80);
            lblText.UseMnemonic = false;
            AutoScaleDimensions = new SizeF(6f, 13f);
            AutoScaleMode = AutoScaleMode.Font;
            BackColor = backColor;
            ClientSize = new Size(0x100, 0x80);
            Controls.Add(lblText);
            Controls.Add(pictureBox1);
            Controls.Add(lblInfo);
            Controls.Add(videoHost);
            // Keep videoHost between pictureBox1 and lblInfo in the collection: WinForms
            // docks controls in reverse collection order, so the bottom info bar must be
            // added after the player to claim its strip before the player fills the rest.
            Controls.SetChildIndex(videoHost, Controls.IndexOf(lblInfo));
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ((ISupportInitialize)pictureBox1).EndInit();
            ResumeLayout(false);
        }

        private static ImageData LoadImageFile(string path, DateTime dtLastWriteTime, out Size sizeRaw, out Size sizeActual) {
            sizeRaw = sizeActual = Size.Empty;
            using(Bitmap bitmap = new Bitmap(path)) {
                if(bitmap != null) {
                    sizeRaw = bitmap.Size;
                    int width = sizeRaw.Width;
                    int height = sizeRaw.Height;
                    int maxWidth = Config.Tips.PreviewMaxWidth;
                    int maxHeight = Config.Tips.PreviewMaxHeight;
                    if((height > maxHeight) || (width > maxWidth)) {
                        if(height > maxHeight) {
                            width = (int)((maxHeight / ((double)height)) * width);
                            height = maxHeight;
                            if(width > maxWidth) {
                                height = (int)((maxWidth / ((double)width)) * height);
                                width = maxWidth;
                            }
                        }
                        else {
                            height = (int)((maxWidth / ((double)width)) * height);
                            width = maxWidth;
                        }
                        sizeActual = new Size(width, height);
                        if(ImageAnimator.CanAnimate(bitmap)) {
                            MemoryStream stream = new MemoryStream();
                            bitmap.Save(stream, bitmap.RawFormat);
                            stream.Position = 0;
                            var imgObj = new ImageData(new Bitmap(stream), stream, path, dtLastWriteTime, sizeRaw, sizeActual);
                            // ImageData owns the stream because Bitmap may read it lazily.
                            return imgObj;
                        }
                        return new ImageData(new Bitmap(bitmap, width, height), null, path, dtLastWriteTime, sizeRaw, sizeActual);
                    }
                    sizeActual = sizeRaw;
                    MemoryStream stream2 = new MemoryStream();
                    bitmap.Save(stream2, bitmap.RawFormat);
                    stream2.Position = 0;
                    var imgObj2 =  new ImageData(new Bitmap(stream2), stream2, path, dtLastWriteTime, sizeRaw, sizeRaw);
                    // ImageData owns the stream because Bitmap may read it lazily.
                    return imgObj2;
                }
            }
            return null;
        }

        /// <summary> 
        /// 给定文件的路径，读取文件的二进制数据，判断文件的编码类型 
        /// </summary> 
        /// <param name=“FILE_NAME“>文件路径</param> 
        /// <returns>文件的编码类型</returns> 
        public static System.Text.Encoding GetType(string FILE_NAME)
        {
            FileStream fs = new FileStream(FILE_NAME, FileMode.Open, FileAccess.Read);
            Encoding r = GetType(fs);
            fs.Close();
            return r;
        }


        // 仅读取前 4KB，足以判断 BOM 及常见编码特征，避免大文件内存溢出
        private const int HeaderSize = 4096;


        /// <summary> 
        /// 通过给定的文件流，判断文件的编码类型 
        /// </summary> 
        /// <param name=“fs“>文件流</param> 
        /// <returns>文件的编码类型</returns> 
        public static System.Text.Encoding GetType(FileStream fs)
        {
            byte[] Unicode = new byte[] { 0xFF, 0xFE, 0x41 };
            byte[] UnicodeBIG = new byte[] { 0xFE, 0xFF, 0x00 };
            byte[] UTF8 = new byte[] { 0xEF, 0xBB, 0xBF }; //带BOM 
            Encoding reVal = Encoding.Default;

            if (fs == null || fs.Length == 0)
            {
                return Encoding.Default;
            }

            // 1. 确保从文件头部开始读取
            if (fs.CanSeek && fs.Position != 0)
            {
                fs.Seek(0, SeekOrigin.Begin);
            }

            BinaryReader r = new BinaryReader(fs, System.Text.Encoding.Default);
            byte[] buffer = new byte[Math.Min(fs.Length, HeaderSize)];
            int bytesRead = fs.Read(buffer, 0, buffer.Length);
            if (bytesRead == 0)
            {
                return Encoding.Default;
            }
            if (IsUTF8Bytes(buffer) || (buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF))
            {
                reVal = Encoding.UTF8;
            }
            else if (buffer[0] == 0xFE && buffer[1] == 0xFF && buffer[2] == 0x00)
            {
                reVal = Encoding.BigEndianUnicode;
            }
            else if (buffer[0] == 0xFF && buffer[1] == 0xFE && buffer[2] == 0x41)
            {
                reVal = Encoding.Unicode;
            }

            // 使用 UTF.Unknown 进行智能检测
            /*
            if (Encoding.Default == reVal )
            {
                var result = CharsetDetector.DetectFromBytes(buffer);
                if (result.Detected != null && result.Detected.Encoding != null)
                {
                    reVal = result.Detected.Encoding;
                }
            }
            */

            if (r != null) {
                r.Close();
               // r.Dispose();
            }
            
           // QTUtility2.Close(streamReader);
            return reVal;

        } 

        /// <summary> 
        /// 判断是否带BOM的UTF8格式（估算方法）
        /// BOM：Byte Order Mark，定义字节顺序。
        /// UTF-8不需要BOM表明字节顺序，但用BOM来表示编码方式。
        /// Windows就是采用BOM来标记文本文件的编码方式的，
        /// 可以把UTF-8和ASCII等编码区分开来，
        /// 但在Windows之外（如，Linux ），会带来问题。
        /// </summary> 
        /// <param name="data"></param> 
        /// <returns></returns> 
        private static bool IsUTF8Bytes(byte[] data)
        {
            // 字节数
            int charByteCounter = 1;
            // 当前字节
            byte curByte;
            for (int i = 0; i < data.Length; i++)
            {
                curByte = data[i];
                if (charByteCounter == 1)
                {
                    if (curByte >= 0x80)
                    {
                        // 判断当前 
                        while (((curByte <<= 1) & 0x80) != 0)
                        {
                            charByteCounter++;
                        }
                        // 标记位首位若为非0 则至少以2个1开始
                        // 如:110XXXXX...........1111110X 
                        if (charByteCounter == 1 || charByteCounter > 6)
                        {
                            return false;
                        }
                    }
                }
                else
                {
                    // 若是UTF-8 此时第一位必须为1 
                    if ((curByte & 0xC0) != 0x80)
                    {
                        return false;
                    }
                    charByteCounter--;
                }
            }
            if (charByteCounter > 1)
            {
                throw new Exception("FileLoader.IsUTF8Bytes ERROR: UNEXPECTED byte FORMAT!");
            }
            return true;
        }
       

        private static string LoadTextFile(string path, int count, out bool fLoadedAll)
        {
            using (StreamReader sr = new StreamReader(path, GetType(path)))
            {
                char[] chars = new char[count];
                int readCnt = sr.Read(chars, 0, count);
                string text = new string(chars, 0 , readCnt );
                fLoadedAll = false;
                // QTUtility2.Close(sr);
                return text;
            }
        }

        private static string LoadTextFile(string path, out bool fLoadedAll)
        {
            using (StreamReader sr = new StreamReader(path, GetType(path)))
            {
                string textall = sr.ReadToEnd();
                fLoadedAll = true;
                // QTUtility2.Close(sr);
                return textall;
            }
        }

        private static string LoadTextFile3(string path, out bool fLoadedAll)
        {
            byte[] buffer = null;
            int count = MAX_TEXT_LENGTH;
            string str = string.Empty;
            fLoadedAll = false;
            Encoding detechted = null;
            try
            {
                // using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read))
                /*using (var reader = new StreamReader(path, Encoding.Default, true))
                {
                    if (reader.Peek() >= 0) // you need this!
                        reader.Read();

                    detechted = reader.CurrentEncoding;
                }*/
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read , count, FileOptions.Asynchronous))
                {
                    if (stream.Length < count)
                    {
                        fLoadedAll = true;
                        count = (int)stream.Length;
                    }
                    buffer = new byte[count];
                    stream.Read(buffer, 0, count);
                    // detechted = detechBytes(buffer, true);
                    // detechted = detechBytes2(buffer, true);
                }
            }
            catch (IOException exception)
            {
                ioException = exception;
                return "  *Access Error!";
            }
            if (buffer.Length <= 0)
            {
                return str;
            }

            detechted = TryGetEncoding(buffer);
            if (detechted != null)
            {
                QTUtility2.log(" try get encoding " + detechted.EncodingName + " " + detechted.CodePage);
                return detechted.GetString(buffer);
            }

            // detechted = DetectInputCodepage(buffer);
            detechted = DetectEncoding(buffer);
            if (detechted != null)
            {
                // QTUtility2.log(" try get DetectInputCodepage " + detechted.EncodingName + " " + detechted.CodePage);
                QTUtility2.log(" try get DetectEncoding " + detechted.EncodingName + " " + detechted.CodePage);
                return detechted.GetString(buffer);
            }
            return Encoding.Default.GetString(buffer);
        }

        public static Encoding DetectEncoding(byte[] bytes)
        {
            if ((bytes == null) || (bytes.Length == 0))
            {
                return Encoding.Default;
            }
            MultiLanguage.IMultiLanguage2 lang = new MultiLanguage.CMultiLanguageClass();
            // IMultiLanguage2 lang = (IMultiLanguage2)new MultiLanguage();
            int len = bytes.Length;
            DetectEncodingInfo info = new DetectEncodingInfo();
            int scores = 1;

            // bytes to IntPtr
            GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            IntPtr pbytes = Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0);

            try
            {
                // setup options (none)   
                MultiLanguage.MLDETECTCP options = MultiLanguage.MLDETECTCP.MLDETECTCP_NONE;
                lang.DetectInputCodepage(0, 0,  pbytes, ref len, out info, ref scores);
            }
            catch
            {
                info.nCodePage = (uint)Encoding.Default.CodePage;
            }
            finally
            {
                if (handle.IsAllocated)
                    handle.Free();
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(lang);
            }
            if (info.nCodePage == Encoding.ASCII.CodePage)
            {
                //ASCIIのときはUTF-8にする
                return Encoding.UTF8;
            }
            return Encoding.GetEncoding((int)info.nCodePage);
        }


        /// <summary>
        /// Detect the most probable codepage from an byte array
        /// </summary>
        /// <param name="input">array containing the raw data</param>
        /// <returns>the detected encoding or the default encoding if the detection failed</returns>
        public static Encoding DetectInputCodepage(byte[] input)
        {
            try
            {
                Encoding[] detected = DetectInputCodepages(input, 1);
                if (detected.Length > 0)
                    return detected[0];
                return Encoding.Default;
            }
            catch (COMException)
            {
                // return default codepage on error
                return Encoding.Default;
            }
        }

        /// <summary>
        /// Rerurns up to maxEncodings codpages that are assumed to be apropriate
        /// </summary>
        /// <param name="input">array containing the raw data</param>
        /// <param name="maxEncodings">maxiumum number of encodings to detect</param>
        /// <returns>an array of Encoding with assumed encodings</returns>
        public static Encoding[] DetectInputCodepages(byte[] input, int maxEncodings)
        {
            // StopWatch.Start("DetectInputCodepages_" + Thread.CurrentThread.ManagedThreadId);

            if (maxEncodings < 1)
                throw new ArgumentOutOfRangeException("at least one encoding must be returend", "maxEncodings");

            if (input == null)
                throw new ArgumentNullException("input");

            // empty strings can always be encoded as Default ASCII
            if (input.Length == 0)
                return new Encoding[] { Encoding.ASCII };

            // expand the string to be at least 256 bytes
            if (input.Length < 256)
            {
                byte[] newInput = new byte[256];
                int steps = 256 / input.Length;
                for (int i = 0; i < steps; i++)
                    Array.Copy(input, 0, newInput, input.Length * i, input.Length);

                int rest = 256 % input.Length;
                if (rest > 0)
                    Array.Copy(input, 0, newInput, steps * input.Length, rest);
                input = newInput;
            }

            List<Encoding> result = new List<Encoding>();

            // get the IMultiLanguage" interface
            MultiLanguage.IMultiLanguage2 multilang2 = new MultiLanguage.CMultiLanguageClass();
            if (multilang2 == null)
                throw new System.Runtime.InteropServices.COMException("Failed to get IMultilang2");
            try
            {
                MultiLanguage.DetectEncodingInfo[] detectedEncdings = new MultiLanguage.DetectEncodingInfo[maxEncodings];

                int scores = detectedEncdings.Length;
                int srcLen = input.Length;

                // setup options (none)   
                MultiLanguage.MLDETECTCP options = MultiLanguage.MLDETECTCP.MLDETECTCP_NONE;

                // finally... call to DetectInputCodepage
                multilang2.DetectInputCodepage(options, 0,
                    ref input[0], ref srcLen, ref detectedEncdings[0], ref scores);

                // get result
                if (scores > 0)
                {
                    for (int i = 0; i < scores; i++)
                    {
                        // add the result
                        result.Add(Encoding.GetEncoding((int)detectedEncdings[i].nCodePage));
                    }
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(multilang2);
            }
            // nothing found
            return result.ToArray();
        }

        /**
         * codepage=936 简体中文GBK
            codepage=950 繁体中文BIG5
            codepage=437 美国/加拿大英语
            codepage=932 日文
            codepage=949 韩文
            codepage=866 俄文
         */
        public static Encoding TryGetEncoding(byte[] bytes)
        {
            Encoding encoding = CheckBom(bytes);
            if (encoding != null)
            {
                return encoding;
            }

            // Now check for valid UTF8
            encoding = CheckUtf8(bytes);
            if (encoding != null)
            {
                return encoding;
            }

            // Now try UTF16 
            encoding = CheckUtf16NewlineChars(bytes);
            if (encoding != null)
            {
                return encoding;
            }

            encoding = CheckUtf16Ascii(bytes);
            if (encoding != null)
            {
                return encoding;
            }

            // ANSI or None (binary) then
            if (!DoesContainNulls(bytes))
            {
                return Encoding.Default;
            }
           
            if (bytes.Length > 4)
            {
                if (bytes[0] == (byte)0 && bytes[1] == (byte)0 && bytes[2] == (byte)254 && bytes[3] == byte.MaxValue)
                {
                    return (Encoding)new UTF32Encoding(true, true);
                }
                if (bytes[0] == byte.MaxValue && bytes[1] == (byte)254 && bytes[2] == (byte)0 && bytes[3] == (byte)0)
                {
                    return (Encoding)new UTF32Encoding(false, true);
                }
            }
            return null;
        }


        /// <summary>
        /// Checks if a buffer contains any nulls. Used to check for binary vs text data.
        /// </summary>
        /// <param name="buffer">The byte buffer.</param>
        /// <param name="size">The size of the byte buffer.</param>
        private static bool DoesContainNulls(byte[] buffer)
        {
            int size = buffer.Length;
            uint pos = 0;
            while (pos < size)
            {
                if (buffer[pos++] == 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        ///     Checks if a buffer contains text that looks like utf16. This is done based
        ///     on the use of nulls which in ASCII/script like text can be useful to identify.
        /// </summary>
        /// <param name="buffer">The byte buffer.</param>
        /// <returns>Encoding.none, Encoding.Utf16LeNoBom or Encoding.Utf16BeNoBom.</returns>
        private static Encoding CheckUtf16Ascii(byte[] buffer)
        {
            int size = buffer.Length;
            var numOddNulls = 0;
            var numEvenNulls = 0;

            // Get even nulls
            uint pos = 0;
            while (pos < size)
            {
                if (buffer[pos] == 0)
                {
                    numEvenNulls++;
                }

                pos += 2;
            }

            // Get odd nulls
            pos = 1;
            while (pos < size)
            {
                if (buffer[pos] == 0)
                {
                    numOddNulls++;
                }

                pos += 2;
            }

            double evenNullThreshold = numEvenNulls * 2.0 / size;
            double oddNullThreshold = numOddNulls * 2.0 / size;
            double expectedNullThreshold = _utf16ExpectedNullPercent / 100.0;
            double unexpectedNullThreshold = _utf16UnexpectedNullPercent / 100.0;

            // Lots of odd nulls, low number of even nulls
            if (evenNullThreshold < unexpectedNullThreshold && oddNullThreshold > expectedNullThreshold)
            {
                return EncodingUTF16LeNoBom;
            }

            // Lots of even nulls, low number of odd nulls
            if (oddNullThreshold < unexpectedNullThreshold && evenNullThreshold > expectedNullThreshold)
            {
                return EncodingUTF16BeNoBom;
            }

            // Don't know
            return null;
        }


        /// <summary>
        ///     Checks if a buffer contains text that looks like utf16 by scanning for
        ///     newline chars that would be present even in non-english text.
        /// </summary>
        /// <param name="buffer">The byte buffer.</param>
        /// <returns>Encoding.none, Encoding.Utf16LeNoBom or Encoding.Utf16BeNoBom.</returns>
        private static Encoding CheckUtf16NewlineChars(byte[] buffer)
        {
            int size = buffer.Length;
            if (size < 2)
            {
                return null;
            }

            // Reduce size by 1 so we don't need to worry about bounds checking for pairs of bytes
            size--;

            var leControlChars = 0;
            var beControlChars = 0;

            uint pos = 0;
            while (pos < size)
            {
                byte ch1 = buffer[pos++];
                byte ch2 = buffer[pos++];

                if (ch1 == 0)
                {
                    if (ch2 == 0x0a || ch2 == 0x0d)
                    {
                        ++beControlChars;
                    }
                }
                else if (ch2 == 0)
                {
                    if (ch1 == 0x0a || ch1 == 0x0d)
                    {
                        ++leControlChars;
                    }
                }

                // If we are getting both LE and BE control chars then this file is not utf16
                if (leControlChars > 0 && beControlChars > 0)
                {
                    return null;
                }
            }

            if (leControlChars > 0)
            {
                return EncodingUTF16LeNoBom;
            }

            return beControlChars > 0 ? EncodingUTF16BeNoBom : null;
        }

        /// <summary>
        ///     Checks if a buffer contains valid utf8.
        /// </summary>
        /// <param name="buffer">The byte buffer.</param>
        /// <param name="size">The size of the byte buffer.</param>
        /// <returns>
        ///     Encoding type of Encoding.None (invalid UTF8), Encoding.Utf8NoBom (valid utf8 multibyte strings) or
        ///     Encoding.ASCII (data in 0.127 range).
        /// </returns>
        /// <returns>2</returns>
        private static  Encoding CheckUtf8(byte[] buffer)
        {
            // UTF8 Valid sequences
            // 0xxxxxxx  ASCII
            // 110xxxxx 10xxxxxx  2-byte
            // 1110xxxx 10xxxxxx 10xxxxxx  3-byte
            // 11110xxx 10xxxxxx 10xxxxxx 10xxxxxx  4-byte
            //
            // Width in UTF8
            // Decimal      Width
            // 0-127        1 byte
            // 194-223      2 bytes
            // 224-239      3 bytes
            // 240-244      4 bytes
            //
            // Subsequent chars are in the range 128-191
            var onlySawAsciiRange = true;
            uint pos = 0;
            int size = buffer.Length;
            while (pos < size)
            {
                byte ch = buffer[pos++];

                if (ch == 0 && _nullSuggestsBinary)
                {
                    return null;
                }

                int moreChars;
                if (ch <= 127)
                {
                    // 1 byte
                    moreChars = 0;
                }
                else if (ch >= 194 && ch <= 223)
                {
                    // 2 Byte
                    moreChars = 1;
                }
                else if (ch >= 224 && ch <= 239)
                {
                    // 3 Byte
                    moreChars = 2;
                }
                else if (ch >= 240 && ch <= 244)
                {
                    // 4 Byte
                    moreChars = 3;
                }
                else
                {
                    return null; // Not utf8
                }

                // Check secondary chars are in range if we are expecting any
                while (moreChars > 0 && pos < size)
                {
                    onlySawAsciiRange = false; // Seen non-ascii chars now

                    ch = buffer[pos++];
                    if (ch < 128 || ch > 191)
                    {
                        return null; // Not utf8
                    }

                    --moreChars;
                }
            }

            // If we get to here then only valid UTF-8 sequences have been processed

            // If we only saw chars in the range 0-127 then we can't assume UTF8 (the caller will need to decide)
            return onlySawAsciiRange ? null : EncodingUTF8NoBom;
        }


        public static Encoding CheckBom(byte[] buffer)
        {
            int size = buffer.Length;
            // Check for BOM
            if (size >= 2 && buffer[0] == _utf16LeBom[0] && buffer[1] == _utf16LeBom[1])
            {
                return EncodingUTF16LeBom; ;
            }

            if (size >= 2 && buffer[0] == _utf16BeBom[0] && buffer[1] == _utf16BeBom[1])
            {
                return EncodingUTF16BeBom;
            }

            if (size >= 3 && buffer[0] == _utf8Bom[0] && buffer[1] == _utf8Bom[1] && buffer[2] == _utf8Bom[2])
            {
                return EncodingUTF8Bom;
            }

            return null;
        }


        public static Encoding GetEncoding2(byte[] bytes)
        {
            if ((bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF))
            {
                return Encoding.UTF8;
            }
            else if (bytes[0] == 0xFE && bytes[1] == 0xFF && bytes[2] == 0x00)
            {
                return Encoding.BigEndianUnicode;
            }
            else if (bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x41)
            {
                return Encoding.Unicode;
            }
            else if (IsTragetEncoding(bytes, Encoding.UTF8))
            {
                return Encoding.UTF8;
            }
            else if (IsTragetEncoding(bytes, Encoding.Unicode))
            {
                return Encoding.Unicode;
            }
            else if (IsTragetEncoding(bytes, Encoding936))
            {
                return Encoding936;
            }
            else if (IsTragetEncoding(bytes, Encoding950))
            {
                return Encoding950;
            }
            else
            {
                return Encoding.Default;
            }
        }

        private static byte[] UTF8Preamble = Encoding.UTF8.GetPreamble();

        private static bool IsUtf8Bom(byte[] buffer)
        {
            var isUtf8Bom = false;
            if (buffer != null && buffer.Length > 2)
            {
                if (buffer[0] == UTF8Preamble[0]
                    && buffer[1] == UTF8Preamble[1]
                    && buffer[2] == UTF8Preamble[2])
                {
                    isUtf8Bom = true;
                }
            }
            return isUtf8Bom;
        }

        private static byte[] RemoveBom(byte[] buffer)
        {
            if (buffer != null && buffer.Length > 2)
            {
                byte[] bomBuffer = Encoding.UTF8.GetPreamble();
                while (IsUtf8Bom(buffer))
                {
                    buffer = buffer.Skip(3).ToArray();
                }
            }
            return buffer;
        }

        public static bool IsTragetEncoding(byte[] bytes, Encoding targetEncoding)
        {
            //將byte[]轉為string再轉回byte[]看位元數是否有變
            var stringWithTragetEncoding = targetEncoding.GetString(bytes);
            var bytesWithTragetEncodingCount = targetEncoding.GetByteCount(stringWithTragetEncoding);
            return bytes.Length == bytesWithTragetEncodingCount;
        }

        /// <summary> 
        /// 判断文件流的编码类型 
        /// </summary> 
        /// <param name="filestream">文件流</param> 
        /// <returns>流的编码类型</returns> 
        private static Encoding GetStreamEncoding(byte[] ss)
        {
            try
            {
                byte[] Unicode = new byte[] { 0xFF, 0xFE, 0x41 };
                byte[] UnicodeBIG = new byte[] { 0xFE, 0xFF, 0x00 };
                //带BOM 
                byte[] UTF8 = new byte[] { 0xEF, 0xBB, 0xBF };
                Encoding reVal = Encoding.Default;
                if (IsUTF8Bytes(ss) || (ss[0] == 0xEF && ss[1] == 0xBB && ss[2] == 0xBF))
                {
                    reVal = Encoding.UTF8;
                }
                else if (ss[0] == 0xFE && ss[1] == 0xFF && ss[2] == 0x00)
                {
                    reVal = Encoding.BigEndianUnicode;
                }
                else if (ss[0] == 0xFF && ss[1] == 0xFE && ss[2] == 0x41)
                {
                    reVal = Encoding.Unicode;
                }
                return reVal;
            }
            catch (Exception ex)
            {
                throw new Exception("FileLoader.GetStreamEncoding ERROR:" + ex.Message);
            }
        }

        public static System.Text.Encoding detechBytes2(byte[] bytes, bool thorough)
        {
            if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF) // UTF32-BE 
                return System.Text.Encoding.GetEncoding("utf-32BE"); // UTF-32, big-endian 
            else if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00) // UTF32-LE
                return System.Text.Encoding.UTF32; // UTF-32, little-endian
            // https://en.wikipedia.org/wiki/Byte_order_mark#cite_note-14    
            else if (bytes.Length >= 4 && bytes[0] == 0x2b && bytes[1] == 0x2f && bytes[2] == 0x76 && (bytes[3] == 0x38 || bytes[3] == 0x39 || bytes[3] == 0x2B || bytes[3] == 0x2F)) // UTF7
                return System.Text.Encoding.UTF7;  // UTF-7
            else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) // UTF-8
                return System.Text.Encoding.UTF8;  // UTF-8
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) // UTF16-BE
                return System.Text.Encoding.BigEndianUnicode; // UTF-16, big-endian
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) // UTF16-LE
                return System.Text.Encoding.Unicode; // UTF-16, little-endian

            Encoding encoding = null;
            String text = null;
            // Test UTF8 with BOM. This check can easily be copied and adapted
            // to detect many other encodings that use BOMs.
            UTF8Encoding encUtf8Bom = new UTF8Encoding(true, true);
            Boolean couldBeUtf8 = true;
            Byte[] preamble = encUtf8Bom.GetPreamble();
            Int32 prLen = preamble.Length;
            if (bytes.Length >= prLen && preamble.SequenceEqual(bytes.Take(prLen)))
            {
                // UTF8 BOM found; use encUtf8Bom to decode.
                try
                {
                    // Seems that despite being an encoding with preamble,
                    // it doesn't actually skip said preamble when decoding...
                    return encUtf8Bom;
                }
                catch (ArgumentException)
                {
                    // Confirmed as not UTF-8!
                    couldBeUtf8 = false;
                }
            }
            // use boolean to skip this if it's already confirmed as incorrect UTF-8 decoding.
            if (couldBeUtf8 && encoding == null)
            {
                // test UTF-8 on strict encoding rules. Note that on pure ASCII this will
                // succeed as well, since valid ASCII is automatically valid UTF-8.
                UTF8Encoding encUtf8NoBom = new UTF8Encoding(false, true);
                try
                {
                    return encUtf8NoBom;
                }
                catch (ArgumentException)
                {
                    // Confirmed as not UTF-8!
                }
            }
            // fall back to default ANSI encoding.
            return Encoding.Default;
        }

        public static System.Text.Encoding detechBytes(byte[] b, bool thorough)
        {
            if (b.Length >= 4 && b[0] == 0x00 && b[1] == 0x00 && b[2] == 0xFE && b[3] == 0xFF) // UTF32-BE 
                return System.Text.Encoding.GetEncoding("utf-32BE"); // UTF-32, big-endian 
            else if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xFE && b[2] == 0x00 && b[3] == 0x00) // UTF32-LE
                return System.Text.Encoding.UTF32; // UTF-32, little-endian
            // https://en.wikipedia.org/wiki/Byte_order_mark#cite_note-14    
            else if (b.Length >= 4 && b[0] == 0x2b && b[1] == 0x2f && b[2] == 0x76 && (b[3] == 0x38 || b[3] == 0x39 || b[3] == 0x2B || b[3] == 0x2F)) // UTF7
                return System.Text.Encoding.UTF7;  // UTF-7
            else if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) // UTF-8
                return System.Text.Encoding.UTF8;  // UTF-8
            else if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) // UTF16-BE
                return System.Text.Encoding.BigEndianUnicode; // UTF-16, big-endian
            else if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) // UTF16-LE
                return System.Text.Encoding.Unicode; // UTF-16, little-endian

            // Maybe there is a future encoding ...
            // PS: The above yields more than this - this doesn't find UTF7 ...
            if (thorough)
            {
                System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<System.Text.Encoding, byte[]>> lsPreambles =
                    new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<System.Text.Encoding, byte[]>>();

                foreach (System.Text.EncodingInfo ei in System.Text.Encoding.GetEncodings())
                {
                    System.Text.Encoding enc = ei.GetEncoding();

                    byte[] preamble = enc.GetPreamble();

                    if (preamble == null)
                        continue;

                    if (preamble.Length == 0)
                        continue;

                    if (preamble.Length > b.Length)
                        continue;

                    System.Collections.Generic.KeyValuePair<System.Text.Encoding, byte[]> kvp =
                        new System.Collections.Generic.KeyValuePair<System.Text.Encoding, byte[]>(enc, preamble);

                    lsPreambles.Add(kvp);
                } // Next ei

                // li.Sort((a, b) => a.CompareTo(b)); // ascending sort
                // li.Sort((a, b) => b.CompareTo(a)); // descending sort
                lsPreambles.Sort(
                    delegate(
                        System.Collections.Generic.KeyValuePair<System.Text.Encoding, byte[]> kvp1,
                        System.Collections.Generic.KeyValuePair<System.Text.Encoding, byte[]> kvp2)
                    {
                        return kvp2.Value.Length.CompareTo(kvp1.Value.Length);
                    }
                );


                for (int j = 0; j < lsPreambles.Count; ++j)
                {
                    for (int i = 0; i < lsPreambles[j].Value.Length; ++i)
                    {
                        if (b[i] != lsPreambles[j].Value[i])
                        {
                            goto NEXT_J_AND_NOT_NEXT_I;
                        }
                    } // Next i 

                    return lsPreambles[j].Key;
                NEXT_J_AND_NOT_NEXT_I: continue;
                } // Next j 

            } // End if (thorough)

            return Encoding.Default;
        } // End Function BomInfo 


        private static string LoadTextFile2(string path, out bool fLoadedAll) {
            byte[] buffer;
            int count = MAX_TEXT_LENGTH;
            string str = string.Empty;
            fLoadedAll = false;
            try {
                using(FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read)) {
                    if(stream.Length < count) {
                        fLoadedAll = true;
                        count = (int)stream.Length;
                    }
                    buffer = new byte[count];
                    stream.Read(buffer, 0, count);
                    // QTUtility2.Close(stream);
                }
            }
            catch(IOException exception) {
                ioException = exception;
                return "  *Access Error!";
            }
            if(buffer.Length <= 0) {
                return str;
            }
            Encoding encoding = null;
            if(PluginManager.IEncodingDetector != null) {
                try {
                    encoding = PluginManager.IEncodingDetector.GetEncoding(ref buffer);
                }
                catch(Exception exception2) {
                    PluginManager.HandlePluginException(exception2, IntPtr.Zero, "Unknown IEncodingDetector", "Getting Encoding object.");
                    QTUtility2.MakeErrorLog(exception2);
                }
            }
            if(encoding == null) {
                encoding = TxtEnc.GetEncoding(ref buffer);

                QTUtility2.log("TxtEnc :" + encoding.EncodingName + " " + encoding.CodePage);

                if((encoding == null) ||
                   (((
                         (Encoding.Default.CodePage != 0x3a4) &&
                         (encoding.CodePage != 0xfde8)) && 
                     ((encoding.CodePage != 0xfde9) && 
                      (encoding.CodePage != 0x4b0))) 
                    && (encoding.CodePage != 0x2ee0))) {
                    encoding = Encoding.Default;
                }
            }
            QTUtility2.log("Final :" + encoding.EncodingName + " " + encoding.CodePage);
            return encoding.GetString(buffer);
        }

        private static ImageData LoadThumbnail(string path, DateTime dtLastWriteTime, out Size sizeRaw, out Size sizeActual, out string toolTipText, out bool fCached) {
            sizeRaw = sizeActual = Size.Empty;
            toolTipText = null;
            fCached = false;
            IntPtr zero = IntPtr.Zero;
            IShellItem ppsi = null;
            ISharedBitmap ppvThumb = null;
            LocalThumbnailCache o = null;
            try {
                zero = PInvoke.ILCreateFromPath(path);
                if((zero != IntPtr.Zero) && (PInvoke.SHCreateShellItem(IntPtr.Zero, null, zero, out ppsi) == 0)) {
                    o = new LocalThumbnailCache();
                    IThumbnailCache cache2 = (IThumbnailCache)o;
                    uint flags = 0;
                    uint pOutFlags = 0;
                    WTS_THUMBNAILID pThumbnailID = new WTS_THUMBNAILID();
                    uint cxyRequestedThumbSize = (uint)Math.Min(0x400, Math.Min(Config.Tips.PreviewMaxWidth, Config.Tips.PreviewMaxHeight));
                    if(cache2.GetThumbnail(ppsi, cxyRequestedThumbSize, flags, out ppvThumb, ref pOutFlags, ref pThumbnailID) == 0) {
                        IntPtr ptr2;
                        if((pOutFlags & 2) == 2) {
                            fCached = true;
                        }
                        if(ppvThumb.Detach(out ptr2) == 0) {
                            Bitmap bmp = Image.FromHbitmap(ptr2);
                            Size size = bmp.Size;
                            sizeRaw = sizeActual = size;
                            ImageData data = new ImageData(bmp, null, path, dtLastWriteTime, size, size);
                            data.Thumbnail = true;
                            try {
                                toolTipText = data.TooltipText = ShellMethods.GetShellInfoTipText(zero, false);
                            }
                            catch (Exception e)
                            {
                                QTUtility2.MakeErrorLog(e, "LoadThumbnail GetShellInfoTipText");
                            }
                            return data;
                        }
                    }
                }
            }
            catch(Exception exception) {
                QTUtility2.MakeErrorLog(exception);
            }
            finally {
                if(zero != IntPtr.Zero) {
                    PInvoke.CoTaskMemFree(zero);
                }
                if(ppsi != null) {
                    QTUtility2.log("ReleaseComObject ppsi");
                    Marshal.ReleaseComObject(ppsi);
                }
                if(ppvThumb != null) {
                    QTUtility2.log("ReleaseComObject ppvThumb");
                    Marshal.ReleaseComObject(ppvThumb);
                }
                if(o != null) {
                    QTUtility2.log("ReleaseComObject o");
                    Marshal.ReleaseComObject(o);
                }
            }
            return null;
        }

        private static ImageData LoadThumbnail2(string path, DateTime dtLastWriteTime, out Size sizeRaw, out Size sizeActual, out string toolTipText, out bool fCached) {
            sizeRaw = sizeActual = Size.Empty;
            toolTipText = null;
            fCached = false;
            IntPtr zero = IntPtr.Zero;
            IShellFolder ppv = null;
            object obj2 = null;
            try {
                IntPtr ptr3;
                zero = PInvoke.ILCreateFromPath(path);
                if((zero != IntPtr.Zero) && (PInvoke.SHBindToParent(zero, ExplorerGUIDs.IID_IShellFolder, out ppv, out ptr3) == 0)) {
                    uint rgfReserved = 0;
                    Guid riid = ExplorerGUIDs.IID_IExtractImage;
                    IntPtr[] apidl = new IntPtr[] { ptr3 };
                    if(ppv.GetUIObjectOf(IntPtr.Zero, 1, apidl, ref riid, ref rgfReserved, out obj2) == 0) {
                        IntPtr ptr2;
                        IExtractImage image = (IExtractImage)obj2;
                        StringBuilder pszPathBuffer = new StringBuilder(260);
                        int pdwPriority = 0;
                        Size prgSize = new Size(Config.Tips.PreviewMaxWidth, Config.Tips.PreviewMaxHeight);
                        int pdwFlags = 0x60;
                        if(((image.GetLocation(pszPathBuffer, pszPathBuffer.Capacity, ref pdwPriority, ref prgSize, 0x18, ref pdwFlags) == 0) && (image.Extract(out ptr2) == 0)) && (ptr2 != IntPtr.Zero)) {
                            Bitmap bmp = Image.FromHbitmap(ptr2);
                            Size size = bmp.Size;
                            sizeRaw = sizeActual = size;
                            ImageData data = new ImageData(bmp, null, path, dtLastWriteTime, size, size);
                            data.Thumbnail = true;
                            try {
                                toolTipText = data.TooltipText = ShellMethods.GetShellInfoTipText(zero, false);
                            }
                            catch (Exception e)
                            {
                                QTUtility2.MakeErrorLog(e, "GetShellInfoTipText");
                            }
                            return data;
                        }
                    }
                }
            }
            catch(Exception exception) {
                QTUtility2.MakeErrorLog(exception);
            }
            finally {
                if(zero != IntPtr.Zero) {
                    PInvoke.CoTaskMemFree(zero);
                }
                if(ppv != null) {
                    QTUtility2.log("ReleaseComObject ppv");
                    Marshal.ReleaseComObject(ppv);
                }
                if(obj2 != null) {
                    QTUtility2.log("ReleaseComObject obj2");
                    Marshal.ReleaseComObject(obj2);
                }
            }
            return null;
        }

        internal static List<string> MakeDefaultImgExts() {
            StringBuilder builder = new StringBuilder();
            builder.Append(GetGDIPSupportedImages());
            builder.Append(supportedMovies);
            var strs = builder.ToString();
            if (QTUtility.IsEmptyStr(strs))
            {
                return new List<string>();
            }
            return new List<string>(strs.Split(QTUtility.SEPARATOR_CHAR));
        }

        internal static List<string> MakeDefaultVideoExts() {
            if(QTUtility.IsEmptyStr(supportedMovies)) {
                return new List<string>();
            }
            return new List<string>(supportedMovies.Split(QTUtility.SEPARATOR_CHAR));
        }

        protected override void OnPaintBackground(PaintEventArgs e) {
            // The themed tooltip visual style is always light, so paint manually in dark mode.
            if(!QTUtility.IsXP && !QTUtility.InNightMode && VisualStyleRenderer.IsSupported) {
                new VisualStyleRenderer(VisualStyleElement.ToolTip.Standard.Normal).DrawBackground(e.Graphics, new Rectangle(0, 0, Width, Height));
            }
            else {
                base.OnPaintBackground(e);
                Pen borderPen = QTUtility.InNightMode ? new Pen(Color.FromArgb(83, 83, 83)) : SystemPens.InfoText;
                e.Graphics.DrawRectangle(borderPen, new Rectangle(0, 0, Width - 1, Height - 1));
                if(QTUtility.InNightMode) borderPen.Dispose();
            }
        }

        // Video, PDF, Office, archive and code previews start heavyweight machinery (WPF's
        // ElementHost, WebView2, zip/XML readers). Building that inside the hover handler
        // blocks Explorer's UI thread for the whole build, which is the freeze the user sees.
        // The frame is shown at once and the content is built on the next message-loop turn,
        // so the window keeps painting and input keeps flowing while it loads.
        private static bool ExtIsHeavyPreview(string ext, string path) {
            if(IsFolderPath(path)) return true;
            return ExtIsPdf(ext) || ExtIsVideo(ext) || ExtIsOffice(ext) || ExtIsZip(ext) || ExtIsCode(ext);
        }

        private string deferredPath;
        private Point deferredPoint;
        private int deferredGeneration;

        private void CancelDeferredPreview() {
            deferredGeneration++;
            deferredPath = null;
        }

        public bool ShowToolTip(string path, Point pnt) {
            string ext = Path.GetExtension(path).ToLower();
            if(ExtIsHeavyPreview(ext, path)) {
                return ShowDeferredToolTip(path, pnt);
            }
            CancelDeferredPreview();
            Size formSize = new Size(0x100, 0x80);
            if(!CreateThumbnail(path, ref formSize)) {
                return false;
            }
            ShowFrame(formSize, pnt, true);
            return true;
        }

        private bool ShowDeferredToolTip(string path, Point pnt) {
            deferredPath = path;
            deferredPoint = pnt;
            int generation = ++deferredGeneration;
            ResetAllPreviewControls();
            ShowFrame(new Size(0x168, 0xc8), pnt, true);
            if(!IsHandleCreated) return false;
            try {
                BeginInvoke(new MethodInvoker(delegate { BuildDeferredPreview(generation); }));
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview defer");
                return false;
            }
            return true;
        }

        private void BuildDeferredPreview(int generation) {
            if(IsDisposed || generation != deferredGeneration || !isShowing) return;
            string path = deferredPath;
            if(string.IsNullOrEmpty(path)) return;
            DateTime started = DateTime.UtcNow;
            Size formSize = new Size(0x100, 0x80);
            bool built = false;
            try {
                built = CreateThumbnail(path, ref formSize);
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview deferred build");
            }
            QTUtility2.log("Preview deferred build " + (int)(DateTime.UtcNow - started).TotalMilliseconds
                + "ms ok=" + built + " path=" + path);
            if(IsDisposed || generation != deferredGeneration || !isShowing) return;
            if(!built) {
                HideToolTip();
                return;
            }
            ShowFrame(formSize, deferredPoint, false);
        }

        // placement and show, shared by the immediate and the deferred path
        private void ShowFrame(Size formSize, Point pnt, bool raiseVisibleChanged) {
            Point customPos;
            if(TryGetCustomPlacement(formSize, pnt, out customPos)) {
                isShowing = true;
                PInvoke.SetWindowPos(Handle, (IntPtr)(-1), customPos.X, customPos.Y, formSize.Width, formSize.Height, 0x10);
                PInvoke.ShowWindow(Handle, 4);
                if(raiseVisibleChanged && ThumbnailVisibleChanged != null) {
                    ThumbnailVisibleChanged(this, new QEventArgs(ArrowDirection.Up));
                }
                return;
            }
            Rectangle workingArea = Screen.FromPoint(pnt).WorkingArea;
            int num = ((formSize.Width + pnt.X) - workingArea.Right) + 8;
            int num2 = ((formSize.Height + pnt.Y) - workingArea.Bottom) + 0x10;
            bool flag = (workingArea.Right - pnt.X) < (pnt.X - workingArea.Left);
            bool flag2 = (workingArea.Bottom - pnt.Y) < (pnt.Y - workingArea.Top);
            bool flag3 = false;
            if((num > 0) && (num2 > 0)) {
                if(flag) {
                    pnt.X -= ((formSize.Width + 0x18) + 0x20) + 0x10;
                }
                if(flag2) {
                    pnt.Y -= formSize.Height + 0x20;
                    flag3 = true;
                }
            }
            else if(num > 0) {
                if(flag) {
                    pnt.X -= num + 0x20;
                }
            }
            else if(num2 > 0) {
                pnt.Y -= num2 + 0x10;
                flag3 = true;
            }
            if(pnt.X < workingArea.X) {
                pnt.X = workingArea.X + 8;
                if(!flag3) {
                    pnt.Y += 8;
                }
            }
            isShowing = true;
            PInvoke.SetWindowPos(Handle, (IntPtr)(-1), pnt.X + 0x18, pnt.Y + 0x10, formSize.Width, formSize.Height, 0x10);
            PInvoke.ShowWindow(Handle, 4);
            if(raiseVisibleChanged && ThumbnailVisibleChanged != null) {
                ThumbnailVisibleChanged(this, new QEventArgs(ArrowDirection.Up));
            }
        }

        public bool ShowToolTip(string path, Rectangle rctMenuItem) {
            CancelDeferredPreview();
            Size formSize = new Size(0x100, 0x80);
            if(!CreateThumbnail(path, ref formSize)) {
                return false;
            }
            Point point = new Point(rctMenuItem.Right + 8, rctMenuItem.Bottom);
            Rectangle workingArea = Screen.FromPoint(rctMenuItem.Location).WorkingArea;
            bool flag = (workingArea.Right - point.X) < (point.X - workingArea.Left);
            bool flag2 = false;
            if(((((formSize.Width + point.X) - workingArea.Right) + 8) > 0) && flag) {
                point.X = (rctMenuItem.X - formSize.Width) - 8;
            }
            if((((formSize.Height + point.Y) - workingArea.Bottom) + 8) > 0) {
                point.Y = (workingArea.Bottom - formSize.Height) - 0x10;
                flag2 = true;
            }
            if(point.X < workingArea.X) {
                point.X = workingArea.X + 8;
                if(!flag2) {
                    point.Y += 8;
                }
            }
            isShowing = true;
            PInvoke.SetWindowPos(Handle, (IntPtr)(-1), point.X, point.Y, formSize.Width, formSize.Height, 0x10);
            PInvoke.ShowWindow(Handle, 4);
            return true;
        }


        // ---------------- image preview zoom / pan (1.6.4.5) ----------------

        private const int WM_MOUSEWHEEL = 0x020A;

        // Size the user last dragged the PDF preview to. Kept for the session so the next PDF
        // opens at the same size; the edges below are live only while a PDF is showing.
        private static int lastPdfWidth;
        private static int lastPdfHeight;

        private void StartPinWatch() {
            if(pinWatchTimer == null) {
                pinWatchTimer = new Timer();
                pinWatchTimer.Interval = 150;
                pinWatchTimer.Tick += PinWatchTick;
            }
            pinWatchTimer.Start();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        // Pinned previews close when the user clicks outside them, not when the pointer leaves.
        private void PinWatchTick(object sender, EventArgs e) {
            if(!previewPinned || !isShowing) {
                if(pinWatchTimer != null) pinWatchTimer.Stop();
                return;
            }
            if(Bounds.Contains(Control.MousePosition)) return;
            bool leftDown = (GetAsyncKeyState(0x01) & 0x8000) != 0;
            bool rightDown = (GetAsyncKeyState(0x02) & 0x8000) != 0;
            if(!leftDown && !rightDown) return;
            SetPinned(false);
            pdfBypassKeepAlive = true;
            try {
                HideToolTip();
            }
            finally {
                pdfBypassKeepAlive = false;
            }
        }

        private void SetPinned(bool on) {
            previewPinned = on;
            Config.Tips.PreviewPinned = on;
            if(on) StartPinWatch();
            else if(pinWatchTimer != null) pinWatchTimer.Stop();
            if(pdfHost != null) pdfHost.SetPinned(on);
            try {
                ConfigManager.WriteConfig();
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview pin config");
            }
        }

        private void PreviewTogglePin() {
            SetPinned(!previewPinned);
        }

        // The mouse's side buttons seek in the preview: back button rewinds, forward button
        // jumps ahead by the configured step. mpv gets an absolute seek command, the WPF player
        // moves its own position.
        private void SideButtonSeek(bool forward) {
            if(!isVideoPreviewActive) return;
            double step = Math.Max(1, Config.Tips.VideoSeekStep);
            if(!forward) step = -step;
            try {
                if(mpvVideo != null && mpvVideo.IsRunning) {
                    mpvVideo.Seek(step);
                }
                else if(videoPanel != null) {
                    videoPanel.SeekRelative(step);
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Preview side button seek");
            }
        }

        protected override void WndProc(ref Message m) {
            const int WM_NCHITTEST = 0x0084;
            const int WM_XBUTTONDOWN = 0x020B;
            if(m.Msg == WM_XBUTTONDOWN) {
                int button = (int)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                if(button == 1 || button == 2) {
                    SideButtonSeek(button == 2);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            const int WM_EXITSIZEMOVE = 0x0232;
            if(m.Msg == WM_NCHITTEST && isPdfPreviewActive) {
                base.WndProc(ref m);
                long lp = m.LParam.ToInt64();
                Point screen = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                Point client = PointToClient(screen);
                int edge = 8;
                bool right = client.X >= ClientSize.Width - edge && client.X >= 0;
                bool bottom = client.Y >= ClientSize.Height - edge && client.Y >= 0;
                if(right && bottom) {
                    m.Result = (IntPtr)17; // HTBOTTOMRIGHT
                }
                else if(right) {
                    m.Result = (IntPtr)11; // HTRIGHT
                }
                else if(bottom) {
                    m.Result = (IntPtr)15; // HTBOTTOM
                }
                return;
            }
            if(m.Msg == WM_EXITSIZEMOVE && isPdfPreviewActive) {
                try {
                    if(ClientSize.Width >= 480 && ClientSize.Height >= 360) {
                        lastPdfWidth = ClientSize.Width;
                        lastPdfHeight = ClientSize.Height;
                        Config.Tips.PreviewPdfWidth = ClientSize.Width;
                        Config.Tips.PreviewPdfHeight = ClientSize.Height;
                        ConfigManager.WriteConfig();
                    }
                }
                catch(Exception e) {
                    QTUtility2.MakeErrorLog(e, "Preview PDF size");
                }
            }
            if(m.Msg == WM_MOUSEWHEEL && isShowing && imageZoomSource != null && pictureBox1.Visible) {
                int delta = (short)((long)m.WParam >> 16);
                if(delta != 0) {
                    ZoomImage(delta > 0 ? 1 : -1);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if(isShowing && imageZoomSource != null && pictureBox1.Visible) {
                if(keyData == Keys.Oemplus || keyData == Keys.Add) { ZoomImage(1); return true; }
                if(keyData == Keys.OemMinus || keyData == Keys.Subtract) { ZoomImage(-1); return true; }
                if(keyData == Keys.D0 || keyData == Keys.NumPad0) {
                    imageZoom = 1f;
                    imagePanX = 0f;
                    imagePanY = 0f;
                    ResetImageZoom();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ReleaseImageZoom() {
            imageZoom = 1f;
            imagePanX = 0f;
            imagePanY = 0f;
            imagePanning = false;
            imageZoomSource = null;
            if(imageZoomBuffer != null) {
                try { imageZoomBuffer.Dispose(); }
                catch { }
                imageZoomBuffer = null;
            }
            try { pictureBox1.Cursor = Cursors.Default; }
            catch { }
        }

        private void ResetImageZoom() {
            imageZoom = 1f;
            imagePanX = 0f;
            imagePanY = 0f;
            imagePanning = false;
            if(imageZoomBuffer != null) {
                try { imageZoomBuffer.Dispose(); }
                catch { }
                imageZoomBuffer = null;
            }
            if(imageZoomSource != null && pictureBox1.Visible) {
                pictureBox1.SizeMode = imageBaseMode;
                pictureBox1.Image = imageZoomSource;
            }
        }

        private void ZoomImage(int direction) {
            if(imageZoomSource == null) return;
            float next = direction > 0 ? imageZoom * 1.25f : imageZoom / 1.25f;
            if(next < 1f) next = 1f;
            if(next > 8f) next = 8f;
            if(Math.Abs(next - imageZoom) < 0.001f) return;
            imageZoom = next;
            if(imageZoom <= 1.001f) {
                ResetImageZoom();
                return;
            }
            ApplyImageZoom();
        }

        private void ApplyImageZoom() {
            if(imageZoomSource == null || !pictureBox1.Visible) return;
            int boxW = pictureBox1.ClientSize.Width;
            int boxH = pictureBox1.ClientSize.Height;
            if(boxW <= 0 || boxH <= 0) return;
            float srcW = imageZoomSource.Width / imageZoom;
            float srcH = imageZoomSource.Height / imageZoom;
            float maxPanX = Math.Max(0f, (imageZoomSource.Width - srcW) / 2f);
            float maxPanY = Math.Max(0f, (imageZoomSource.Height - srcH) / 2f);
            if(imagePanX > maxPanX) imagePanX = maxPanX;
            if(imagePanX < -maxPanX) imagePanX = -maxPanX;
            if(imagePanY > maxPanY) imagePanY = maxPanY;
            if(imagePanY < -maxPanY) imagePanY = -maxPanY;
            float sx = (imageZoomSource.Width - srcW) / 2f + imagePanX;
            float sy = (imageZoomSource.Height - srcH) / 2f + imagePanY;
            Bitmap buffer = null;
            try {
                buffer = new Bitmap(boxW, boxH);
                using(Graphics g = Graphics.FromImage(buffer)) {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(imageZoomSource, new Rectangle(0, 0, boxW, boxH),
                        new RectangleF(sx, sy, srcW, srcH), GraphicsUnit.Pixel);
                }
                pictureBox1.SizeMode = PictureBoxSizeMode.Zoom;
                pictureBox1.Image = buffer;
                Bitmap old = imageZoomBuffer;
                imageZoomBuffer = buffer;
                if(old != null && !ReferenceEquals(old, buffer)) {
                    try { old.Dispose(); }
                    catch { }
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "ThumbnailTooltipForm image zoom");
                if(buffer != null) {
                    try { buffer.Dispose(); }
                    catch { }
                }
            }
        }

        private void PictureZoomMouseDown(object sender, MouseEventArgs e) {
            if(imageZoomSource == null) return;
            // A tooltip is shown without activation; a click makes it the active window so the
            // wheel and the + - 0 keys reach the preview instead of Explorer.
            if(!Focused) {
                try { Activate(); }
                catch { }
            }
            if(e.Button == MouseButtons.Left && imageZoom > 1.001f) {
                imagePanning = true;
                imagePanStart = e.Location;
                pictureBox1.Cursor = Cursors.SizeAll;
            }
        }

        private void PictureZoomMouseMove(object sender, MouseEventArgs e) {
            if(!imagePanning) return;
            imagePanX -= (e.X - imagePanStart.X) * imageZoom;
            imagePanY -= (e.Y - imagePanStart.Y) * imageZoom;
            imagePanStart = e.Location;
            ApplyImageZoom();
        }

        private void PictureZoomMouseUp(object sender, MouseEventArgs e) {
            if(!imagePanning) return;
            imagePanning = false;
            pictureBox1.Cursor = Cursors.Default;
        }

        private void PictureZoomDoubleClick(object sender, EventArgs e) {
            if(imageZoomSource == null) return;
            if(imageZoom > 1.001f) {
                ResetImageZoom();
            }
            else {
                imageZoom = 2f;
                ApplyImageZoom();
            }
        }

        private void PictureZoomWheel(object sender, MouseEventArgs e) {
            if(imageZoomSource == null) return;
            ZoomImage(e.Delta > 0 ? 1 : -1);
        }

        protected override CreateParams CreateParams {
            get {
                CreateParams createParams = base.CreateParams;
                createParams.ClassStyle |= 0x20000;
                return createParams;
            }
        }

        public bool IsShowing {
            get {
                return isShowing;
            }
        }

        public bool IsShownByKey {
            get {
                return fIsShownByKey;
            }
            set {
                fIsShownByKey = value;
            }
        }

        private sealed class ImageCacheStore : Collection<ImageData> {
            private const long MaxCacheBytes = 64L * 1024 * 1024;
            private int max_cache_length;
            private long cacheBytes;
            private object syncObject = new object();

            public ImageCacheStore(int max_cache_length) {
                this.max_cache_length = max_cache_length;
            }

            protected override void ClearItems() {
                lock(syncObject) {
                    foreach(ImageData data in this) {
                        data.Dispose();
                    }
                    cacheBytes = 0;
                    base.ClearItems();
                }
            }

            protected override void InsertItem(int index, ImageData item) {
                lock(syncObject) {
                    base.InsertItem(index, item);
                    cacheBytes += item.EstimatedBytes;
                    while(Count > max_cache_length || cacheBytes > MaxCacheBytes) {
                        ImageData oldest = base[0];
                        cacheBytes -= oldest.EstimatedBytes;
                        oldest.Dispose();
                        base.RemoveItem(0);
                    }
                }
            }

            protected override void RemoveItem(int index) {
                lock(syncObject) {
                    ImageData item = base[index];
                    cacheBytes -= item.EstimatedBytes;
                    item.Dispose();
                    base.RemoveItem(index);
                }
            }

            protected override void SetItem(int index, ImageData item) {
                lock(syncObject) {
                    ImageData oldItem = base[index];
                    cacheBytes -= oldItem.EstimatedBytes;
                    oldItem.Dispose();
                    base.SetItem(index, item);
                    cacheBytes += item.EstimatedBytes;
                }
            }
        }

        private sealed class ImageData : IDisposable {
            public Bitmap Bitmap;
            public DateTime ModifiedDate;
            public MemoryStream ms;
            public string Path;
            public Size RawSize;
            public bool Thumbnail;
            public string TooltipText;
            public Size ZoomedSize;
            public long EstimatedBytes;

            public ImageData(Bitmap bmp, MemoryStream memoryStream, string path, DateTime dtModified, Size sizeRaw, Size sizeZoomed) {
                Bitmap = bmp;
                ms = memoryStream;
                Path = path;
                ModifiedDate = dtModified;
                RawSize = sizeRaw;
                ZoomedSize = sizeZoomed;
                EstimatedBytes = bmp == null
                    ? 0
                    : Math.Max(1L, (long)bmp.Width * bmp.Height * 4);
            }

            public void Dispose() {
                try {
                    if(Bitmap != null) {
                        Bitmap.Dispose();
                        Bitmap = null;
                    }
                    if(ms != null) {
                        ms.Dispose();
                        ms = null;
                    }
                }
                catch(Exception exception) {
                    QTUtility2.MakeErrorLog(exception);
                }
            }
        }
    }
}
