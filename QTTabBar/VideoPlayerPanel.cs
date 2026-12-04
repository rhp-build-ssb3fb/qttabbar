using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace QTTabBarLib {
    /// <summary>
    /// Video preview player UI: title bar (file name, minimize / maximize / close), media area,
    /// and a control bar (play/pause, time, seek bar, mute, volume, speed, fullscreen, options menu).
    /// Pure WPF, built in code, hosted by the preview tooltip through an ElementHost.
    /// </summary>
    internal sealed class VideoPlayerPanel : Grid {
        private const double TitleHeight = 30;
        private const double BarHeight = 44;
        private static readonly double[] Speeds = { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 };

        private readonly MediaElement media;
        private readonly Grid titleBar;
        private readonly TextBlock titleText;
        private readonly Button btnMin;
        private readonly Button btnMax;
        private readonly Button btnClose;
        private readonly Grid controlBar;
        private readonly Button btnPlay;
        private readonly Button btnMute;
        private readonly Button btnSpeed;
        private readonly Button btnFull;
        private readonly Button btnMore;
        private readonly Slider seek;
        private readonly Slider volume;
        private readonly TextBlock timeText;
        private readonly DispatcherTimer timer;
        private readonly DispatcherTimer startTimer;
        private readonly DispatcherTimer saveTimer;
        private bool visibleNow;
        private bool updatingSeek;
        private bool updatingVolume;
        private bool dragSeek;
        private bool isPlaying;
        private bool dirty;
        private bool menuOpen;
        private bool mouseOver;
        private bool uiEnabled = true;
        private int state; // 0 normal, 1 maximized, 2 fullscreen, 3 minimized
        private string path;
        private readonly Button btnBack;
        private readonly Button btnFwd;
        private readonly Button btnPrev;
        private readonly Button btnNext;
        private readonly Button btnPin;
        private readonly Button btnShot;
        private bool pinOn;
        private int stretchIndex;
        private TimeSpan? loopA;
        private TimeSpan? loopB;

        public Action OnClose;
        public Action<int> OnState;
        public Action OnDrag;
        public Action<bool> OnPin;

        public static double ChromeHeight() {
            return BarHeight + (Config.Tips.VideoShowTitleBar ? TitleHeight : 0);
        }

        public bool IsBusy {
            get { return menuOpen || dragSeek; }
        }

        public int State {
            get { return state; }
        }

        public VideoPlayerPanel(MediaElement element) {
            media = element;
            Background = Brushes.Black;
            Focusable = true;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---- title bar ----
            titleBar = new Grid { Height = TitleHeight, Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)) };
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleText = new TextBlock {
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 8, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = 12
            };
            Grid.SetColumn(titleText, 0);
            titleBar.Children.Add(titleText);
            btnMin = MakeButton("\u2014", "Minimize (title bar only)", delegate { ToggleState(3); });
            btnMax = MakeButton("\u2610", "Maximize", delegate { ToggleState(1); });
            btnClose = MakeButton("\u2715", "Close", delegate { if(OnClose != null) OnClose(); });
            Grid.SetColumn(btnMin, 1);
            Grid.SetColumn(btnMax, 2);
            Grid.SetColumn(btnClose, 3);
            titleBar.Children.Add(btnMin);
            titleBar.Children.Add(btnMax);
            titleBar.Children.Add(btnClose);
            titleBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                if(e.ClickCount == 2) {
                    ToggleState(1);
                }
                else if(state == 0 && OnDrag != null) {
                    OnDrag();
                }
            };
            Grid.SetRow(titleBar, 0);
            Children.Add(titleBar);

            // ---- media ----
            media.Stretch = Stretch.Uniform;
            Grid.SetRow(media, 1);
            Children.Add(media);
            media.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) {
                Focus();
                TogglePlay();
                if(e.ClickCount == 2) {
                    TogglePlay();
                    ToggleState(2);
                }
            };
            media.MediaOpened += delegate {
                if(media.NaturalDuration.HasTimeSpan) {
                    seek.Maximum = Math.Max(0.1, media.NaturalDuration.TimeSpan.TotalSeconds);
                }
                UpdateTime();
            };
            media.MediaFailed += delegate(object s, ExceptionRoutedEventArgs e) {
                isPlaying = false;
                UpdatePlayGlyph();
                timeText.Text = "Cannot play this file";
                QTUtility2.log("Video preview failed: " + (e.ErrorException != null ? e.ErrorException.Message : "unknown"));
            };
            media.MediaEnded += delegate {
                if(Config.Tips.VideoLoop) {
                    media.Position = TimeSpan.Zero;
                    media.Play();
                    isPlaying = true;
                }
                else {
                    media.Pause();
                    isPlaying = false;
                }
                UpdatePlayGlyph();
            };

            // ---- control bar ----
            controlBar = new Grid { Height = BarHeight, Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)) };
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // play
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // back
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // forward
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // time
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // seek
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // previous file
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // next file
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // mute
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) }); // volume
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // speed
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // pin
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // screenshot
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // fullscreen
            controlBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // more
            btnPlay = MakeButton("\u25B6", "Play / pause (Space)", delegate { TogglePlay(); });
            timeText = new TextBlock {
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0),
                FontSize = 11,
                Text = "0:00 / 0:00"
            };
            seek = new Slider {
                Minimum = 0,
                Maximum = 1,
                IsMoveToPointEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 0),
                Focusable = false
            };
            seek.ValueChanged += delegate {
                if(updatingSeek) return;
                if(dragSeek) {
                    // only show the target time while dragging; seek once on release
                    TimeSpan total = media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan : TimeSpan.Zero;
                    timeText.Text = FormatTime(TimeSpan.FromSeconds(seek.Value)) + " / " + FormatTime(total);
                }
                else {
                    media.Position = TimeSpan.FromSeconds(seek.Value);
                    UpdateTime();
                }
            };
            seek.PreviewMouseLeftButtonDown += delegate { dragSeek = true; };
            seek.PreviewMouseLeftButtonUp += delegate { CommitSeek(); };
            seek.LostMouseCapture += delegate { CommitSeek(); };
            btnMute = MakeButton("\uD83D\uDD0A", "Mute (M)", delegate { ToggleMute(); });
            volume = new Slider {
                Minimum = 0,
                Maximum = 1,
                IsMoveToPointEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0),
                Focusable = false
            };
            volume.ValueChanged += delegate {
                if(updatingVolume) return;
                media.Volume = volume.Value;
                if(volume.Value > 0 && media.IsMuted) {
                    media.IsMuted = false;
                }
                if(Config.Tips.VideoRememberVolume) {
                    Config.Tips.PreviewVideoVolume = volume.Value;
                    dirty = true;
                }
                UpdateMuteGlyph();
            };
            btnSpeed = MakeButton("1x", "Playback speed", delegate { CycleSpeed(); });
            btnSpeed.Width = 44;
            btnSpeed.FontFamily = new FontFamily("Segoe UI");
            btnFull = MakeButton("\u26F6", "Fullscreen (F)", delegate { ToggleState(2); });
            btnMore = MakeButton("\u22EF", "More options", delegate { ShowMenu(); });
            btnBack = MakeButton("\u2212" + Config.Tips.VideoSeekStep + "s", "Back " + Config.Tips.VideoSeekStep + " seconds (Left arrow)", delegate { SeekBy(-Math.Max(1, Config.Tips.VideoSeekStep)); });
            btnBack.FontFamily = new FontFamily("Segoe UI");
            btnBack.FontSize = 12;
            btnBack.Width = 46;
            btnFwd = MakeButton("+" + Config.Tips.VideoSeekStep + "s", "Forward " + Config.Tips.VideoSeekStep + " seconds (Right arrow)", delegate { SeekBy(Math.Max(1, Config.Tips.VideoSeekStep)); });
            btnFwd.FontFamily = new FontFamily("Segoe UI");
            btnFwd.FontSize = 12;
            btnFwd.Width = 46;
            btnPrev = MakeButton("\u23EE", "Previous file in this folder (Page Up)", delegate { NavigateFile(-1); });
            btnNext = MakeButton("\u23ED", "Next file in this folder (Page Down)", delegate { NavigateFile(1); });
            btnPin = MakeButton("\uD83D\uDCCC", "Keep this window on top (P)", delegate { TogglePin(); });
            btnShot = MakeButton("\uD83D\uDCF7", "Save a picture of this frame (S)", delegate { SaveScreenshot(); });
            Grid.SetColumn(btnPlay, 0);
            Grid.SetColumn(btnBack, 1);
            Grid.SetColumn(btnFwd, 2);
            Grid.SetColumn(timeText, 3);
            Grid.SetColumn(seek, 4);
            Grid.SetColumn(btnPrev, 5);
            Grid.SetColumn(btnNext, 6);
            Grid.SetColumn(btnMute, 7);
            Grid.SetColumn(volume, 8);
            Grid.SetColumn(btnSpeed, 9);
            Grid.SetColumn(btnPin, 10);
            Grid.SetColumn(btnShot, 11);
            Grid.SetColumn(btnFull, 12);
            Grid.SetColumn(btnMore, 13);
            controlBar.Children.Add(btnPlay);
            controlBar.Children.Add(btnBack);
            controlBar.Children.Add(btnFwd);
            controlBar.Children.Add(timeText);
            controlBar.Children.Add(seek);
            controlBar.Children.Add(btnPrev);
            controlBar.Children.Add(btnNext);
            controlBar.Children.Add(btnMute);
            controlBar.Children.Add(volume);
            controlBar.Children.Add(btnSpeed);
            controlBar.Children.Add(btnPin);
            controlBar.Children.Add(btnShot);
            controlBar.Children.Add(btnFull);
            controlBar.Children.Add(btnMore);
            Grid.SetRow(controlBar, 2);
            Children.Add(controlBar);

            MouseEnter += delegate { mouseOver = true; ApplyChrome(); };
            MouseLeave += delegate { mouseOver = false; ApplyChrome(); };
            KeyDown += OnPanelKeyDown;
            // Wheel over the picture seeks; with Ctrl held it changes the volume instead, so a
            // hover preview can be scrubbed without touching the buttons.
            PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e) {
                if(!visibleNow) return;
                if((Keyboard.Modifiers & ModifierKeys.Control) != 0) {
                    double next = media.Volume + (e.Delta > 0 ? 0.05 : -0.05);
                    next = Math.Max(0.0, Math.Min(1.0, next));
                    media.Volume = next;
                    media.IsMuted = false;
                    volume.Value = next * 100.0;
                    Config.Tips.PreviewVideoVolume = next;
                    dirty = true;
                    UpdateMuteGlyph();
                }
                else {
                    int step = Math.Max(1, Config.Tips.VideoSeekStep);
                    SeekBy(e.Delta > 0 ? step : -step);
                }
                ApplyChrome();
                e.Handled = true;
            };

            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(500);
            timer.Tick += delegate {
                // A-B loop: jump back to A when B is reached
                if(loopA.HasValue && loopB.HasValue && media.Position >= loopB.Value) {
                    media.Position = loopA.Value;
                }
                if(!dragSeek && media.NaturalDuration.HasTimeSpan) {
                    updatingSeek = true;
                    try {
                        seek.Value = Math.Min(seek.Maximum, media.Position.TotalSeconds);
                    }
                    finally {
                        updatingSeek = false;
                    }
                }
                UpdateTime();
            };

            startTimer = new DispatcherTimer();
            startTimer.Tick += delegate {
                startTimer.Stop();
                if(visibleNow) DoStart();
            };
            saveTimer = new DispatcherTimer();
            saveTimer.Interval = TimeSpan.FromSeconds(4);
            saveTimer.Tick += delegate {
                saveTimer.Stop();
                if(visibleNow) {
                    saveTimer.Start();
                    return;
                }
                SaveConfigNow();
            };
        }

        private void SaveConfigNow() {
            if(!dirty) return;
            dirty = false;
            try {
                ConfigManager.WriteConfig();
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "VideoPlayerPanel save config");
            }
        }

        private void DoStart() {
            media.Source = new Uri(path, UriKind.Absolute);
            media.Play();
            isPlaying = true;
            UpdatePlayGlyph();
            timer.Start();
        }

        private void CommitSeek() {
            if(!dragSeek) return;
            dragSeek = false;
            media.Position = TimeSpan.FromSeconds(seek.Value);
            UpdateTime();
        }

        public void MarkDirty() {
            dirty = true;
        }

        private static Button MakeButton(string glyph, string tip, RoutedEventHandler click) {
            Button b = new Button {
                Content = glyph,
                ToolTip = tip,
                Width = 34,
                Height = 28,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontFamily = new FontFamily("Segoe UI Symbol"),
                FontSize = 14,
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center
            };
            b.Click += click;
            return b;
        }

        public void Open(string filePath, bool ui) {
            path = filePath;
            uiEnabled = ui;
            titleText.Text = Path.GetFileName(filePath);
            media.LoadedBehavior = MediaState.Manual;
            media.UnloadedBehavior = MediaState.Manual;
            double vol = Math.Max(0.0, Math.Min(1.0, Config.Tips.PreviewVideoVolume));
            media.Volume = vol;
            media.IsMuted = ui && Config.Tips.VideoStartMuted;
            media.SpeedRatio = ClampSpeed(Config.Tips.VideoSpeed);
            updatingVolume = true;
            volume.Value = vol;
            updatingVolume = false;
            btnSpeed.Content = FormatSpeed(media.SpeedRatio);
            state = 0;
            UpdateStateGlyphs();
            UpdateMuteGlyph();
            seek.Maximum = 1;
            updatingSeek = true;
            seek.Value = 0;
            updatingSeek = false;
            timeText.Text = "0:00 / 0:00";
            media.Stop();
            loopA = null;
            loopB = null;
            visibleNow = true;
            isPlaying = true;
            UpdatePlayGlyph();
            ApplyChrome();
            // Delay the start: sweeping the pointer over many files must not open a media
            // pipeline for each of them (this blocked Explorer's UI thread).
            int delay = Config.Tips.VideoStartDelayMs;
            startTimer.Stop();
            if(delay <= 0) {
                DoStart();
            }
            else {
                startTimer.Interval = TimeSpan.FromMilliseconds(delay);
                startTimer.Start();
            }
        }

        public void OnHidden() {
            visibleNow = false;
            startTimer.Stop();
            timer.Stop();
            menuOpen = false;
            dragSeek = false;
            if(dirty) {
                // never write the config while closing: save a few seconds later, when idle
                saveTimer.Stop();
                saveTimer.Start();
            }
        }

        public void SetState(int s) {
            state = s;
            UpdateStateGlyphs();
        }

        private void ToggleState(int target) {
            if(titleBar.Visibility != Visibility.Visible && target == 3) return;
            int next = state == target ? 0 : target;
            if(OnState != null) {
                OnState(next);
            }
            SetState(next);
        }

        private void UpdateStateGlyphs() {
            btnMax.Content = state == 1 ? "\u2750" : "\u2610";
            btnMax.ToolTip = state == 1 ? "Restore" : "Maximize";
            btnFull.ToolTip = state == 2 ? "Exit fullscreen (Esc)" : "Fullscreen (F)";
            btnMin.ToolTip = state == 3 ? "Restore" : "Minimize (title bar only)";
        }

        private void ApplyChrome() {
            bool title = uiEnabled && Config.Tips.VideoShowTitleBar;
            titleBar.Visibility = title ? Visibility.Visible : Visibility.Collapsed;
            controlBar.Visibility = uiEnabled ? Visibility.Visible : Visibility.Collapsed;
            bool show = !Config.Tips.VideoAutoHideControls || mouseOver || menuOpen || dragSeek || !isPlaying;
            controlBar.Opacity = show ? 1.0 : 0.0;
            controlBar.IsHitTestVisible = show;
        }

        private void TogglePlay() {
            if(isPlaying) {
                media.Pause();
                isPlaying = false;
            }
            else {
                if(media.NaturalDuration.HasTimeSpan && media.Position >= media.NaturalDuration.TimeSpan) {
                    media.Position = TimeSpan.Zero;
                }
                media.Play();
                isPlaying = true;
            }
            UpdatePlayGlyph();
            ApplyChrome();
        }

        private void UpdatePlayGlyph() {
            btnPlay.Content = isPlaying ? "\u23F8" : "\u25B6";
        }

        private void ToggleMute() {
            media.IsMuted = !media.IsMuted;
            UpdateMuteGlyph();
        }

        private void UpdateMuteGlyph() {
            btnMute.Content = (media.IsMuted || media.Volume <= 0.0) ? "\uD83D\uDD07" : "\uD83D\uDD0A";
        }

        private static double ClampSpeed(double v) {
            if(double.IsNaN(v) || v < 0.25) return 1.0;
            if(v > 4.0) return 4.0;
            return v;
        }

        private static string FormatSpeed(double v) {
            return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";
        }

        private void SetSpeed(double v) {
            v = ClampSpeed(v);
            media.SpeedRatio = v;
            Config.Tips.VideoSpeed = v;
            btnSpeed.Content = FormatSpeed(v);
            dirty = true;
        }

        private void CycleSpeed() {
            double cur = media.SpeedRatio;
            double next = Speeds[0];
            for(int i = 0; i < Speeds.Length; i++) {
                if(Speeds[i] > cur + 0.001) {
                    next = Speeds[i];
                    break;
                }
            }
            SetSpeed(next);
        }

        private static string FormatTime(TimeSpan t) {
            if(t.TotalHours >= 1) {
                return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            }
            return string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        private void UpdateTime() {
            TimeSpan total = media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan : TimeSpan.Zero;
            timeText.Text = FormatTime(media.Position) + " / " + FormatTime(total);
        }

        public void SeekRelative(double seconds) {
            if(!visibleNow) return;
            SeekBy(seconds);
            ApplyChrome();
        }

        private void SeekBy(double seconds) {
            double target = media.Position.TotalSeconds + seconds;
            double max = media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan.TotalSeconds : target;
            media.Position = TimeSpan.FromSeconds(Math.Max(0.0, Math.Min(max, target)));
            UpdateTime();
        }

        private void OnPanelKeyDown(object sender, KeyEventArgs e) {
            double step = Math.Max(1, Config.Tips.VideoSeekStep);
            // Shift + arrows step one frame
            if((e.Key == Key.Left || e.Key == Key.Right) && (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) {
                StepFrame(e.Key == Key.Right ? 1 : -1);
                e.Handled = true;
                return;
            }
            switch(e.Key) {
                case Key.Space:
                    TogglePlay();
                    break;
                case Key.Left:
                    SeekBy(-step);
                    break;
                case Key.Right:
                    SeekBy(step);
                    break;
                case Key.Up:
                    volume.Value = Math.Min(1.0, volume.Value + 0.05);
                    break;
                case Key.Down:
                    volume.Value = Math.Max(0.0, volume.Value - 0.05);
                    break;
                case Key.M:
                    ToggleMute();
                    break;
                case Key.F:
                    ToggleState(2);
                    break;
                case Key.PageUp:
                    NavigateFile(-1);
                    break;
                case Key.PageDown:
                    NavigateFile(1);
                    break;
                case Key.P:
                    TogglePin();
                    break;
                case Key.S:
                    SaveScreenshot();
                    break;
                case Key.A:
                    SetLoopA();
                    break;
                case Key.B:
                    SetLoopB();
                    break;
                case Key.C:
                    ClearLoop();
                    break;
                case Key.Escape:
                    if(state == 2 || state == 1) {
                        ToggleState(state);
                    }
                    else if(OnClose != null) {
                        OnClose();
                    }
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        private void StepFrame(int direction) {
            if(!media.NaturalDuration.HasTimeSpan) return;
            double total = media.NaturalDuration.TimeSpan.TotalSeconds;
            double target = media.Position.TotalSeconds + 0.033 * direction;
            if(target < 0) target = 0;
            if(target > total) target = total;
            media.Position = TimeSpan.FromSeconds(target);
            UpdateTime();
        }

        private void NavigateFile(int direction) {
            try {
                if(string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                string folder = Path.GetDirectoryName(path);
                string ext = Path.GetExtension(path);
                if(string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(ext)) return;
                string[] files = Directory.GetFiles(folder, "*" + ext);
                if(files.Length < 2) return;
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                int index = Array.FindIndex(files, f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
                if(index < 0) index = 0;
                int next = (index + direction + files.Length) % files.Length;
                Open(files[next], uiEnabled);
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "VideoPlayerPanel navigate file");
            }
        }

        private void TogglePin() {
            pinOn = !pinOn;
            btnPin.ToolTip = pinOn ? "Stop keeping this window on top (P)" : "Keep this window on top (P)";
            if(OnPin != null) OnPin(pinOn);
        }

        private void SaveScreenshot() {
            try {
                if(string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                int w = (int)Math.Max(1.0, media.ActualWidth);
                int h = (int)Math.Max(1.0, media.ActualHeight);
                if(w < 2 || h < 2) { w = 640; h = 360; }
                RenderTargetBitmap bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(media);
                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                string folder = Path.GetDirectoryName(path);
                string name = Path.GetFileNameWithoutExtension(path) + " - " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png";
                string target = Path.Combine(folder, name);
                using(FileStream fs = File.Create(target)) {
                    encoder.Save(fs);
                }
                titleText.Text = "Saved " + name;
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "VideoPlayerPanel screenshot");
                titleText.Text = "Could not save the picture";
            }
        }

        private void SetLoopA() {
            loopA = media.Position;
            if(loopB.HasValue && loopB.Value <= loopA.Value) loopB = null;
            titleText.Text = Path.GetFileName(path) + "  [A set]";
        }

        private void SetLoopB() {
            if(!loopA.HasValue) loopA = TimeSpan.Zero;
            loopB = media.Position;
            if(loopB.Value <= loopA.Value) {
                loopB = null;
                titleText.Text = Path.GetFileName(path) + "  [B must be after A]";
                return;
            }
            titleText.Text = Path.GetFileName(path) + "  [A-B loop]";
        }

        private void ClearLoop() {
            loopA = null;
            loopB = null;
            titleText.Text = Path.GetFileName(path);
        }

        private static readonly Stretch[] StretchModes = { Stretch.Uniform, Stretch.UniformToFill, Stretch.Fill };

        private void CycleStretch() {
            stretchIndex = (stretchIndex + 1) % StretchModes.Length;
            media.Stretch = StretchModes[stretchIndex];
            string name = stretchIndex == 0 ? "fit" : (stretchIndex == 1 ? "fill and crop" : "stretch");
            titleText.Text = Path.GetFileName(path) + "  [" + name + "]";
        }

        private static readonly int[] OffsetValues = { 0, 12, 24, 48, 96 };

        private static int OffsetIndex(int px) {
            int best = 0;
            for(int i = 0; i < OffsetValues.Length; i++) {
                if(Math.Abs(OffsetValues[i] - px) < Math.Abs(OffsetValues[best] - px)) best = i;
            }
            return best;
        }

        private MenuItem ChoiceMenu(string header, string[] names, Func<int> get, Action<int> set) {
            MenuItem parent = new MenuItem { Header = header };
            int current = get();
            for(int i = 0; i < names.Length; i++) {
                int index = i;
                MenuItem it = new MenuItem { Header = names[i], IsCheckable = true, IsChecked = index == current };
                it.Click += delegate {
                    set(index);
                    dirty = true;
                    foreach(object o in parent.Items) {
                        MenuItem other = o as MenuItem;
                        if(other != null) other.IsChecked = other == it;
                    }
                };
                parent.Items.Add(it);
            }
            return parent;
        }

        private MenuItem CheckItem(string header, bool isChecked, Action<bool> apply) {
            MenuItem item = new MenuItem { Header = header, IsCheckable = true, IsChecked = isChecked };
            item.Click += delegate {
                apply(item.IsChecked);
                dirty = true;
                ApplyChrome();
            };
            return item;
        }

        private void ShowMenu() {
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(CheckItem("Loop", Config.Tips.VideoLoop, v => Config.Tips.VideoLoop = v));
            menu.Items.Add(CheckItem("Start muted", Config.Tips.VideoStartMuted, v => Config.Tips.VideoStartMuted = v));
            menu.Items.Add(CheckItem("Remember volume", Config.Tips.VideoRememberVolume, v => Config.Tips.VideoRememberVolume = v));
            menu.Items.Add(CheckItem("Auto-hide controls", Config.Tips.VideoAutoHideControls, v => Config.Tips.VideoAutoHideControls = v));
            menu.Items.Add(CheckItem("Show title bar", Config.Tips.VideoShowTitleBar, v => Config.Tips.VideoShowTitleBar = v));
            menu.Items.Add(CheckItem("Keep open when pointer leaves", Config.Tips.VideoStayOpen, v => Config.Tips.VideoStayOpen = v));

            MenuItem speedMenu = new MenuItem { Header = "Speed" };
            foreach(double sp in Speeds) {
                double speedValue = sp;
                MenuItem it = new MenuItem {
                    Header = FormatSpeed(sp),
                    IsCheckable = true,
                    IsChecked = Math.Abs(media.SpeedRatio - sp) < 0.001
                };
                it.Click += delegate { SetSpeed(speedValue); };
                speedMenu.Items.Add(it);
            }
            menu.Items.Add(speedMenu);

            MenuItem stepMenu = new MenuItem { Header = "Arrow-key seek step" };
            foreach(int st in new[] { 5, 10, 30 }) {
                int stepValue = st;
                MenuItem it = new MenuItem {
                    Header = st + " s",
                    IsCheckable = true,
                    IsChecked = Config.Tips.VideoSeekStep == st
                };
                it.Click += delegate { Config.Tips.VideoSeekStep = stepValue; dirty = true; };
                stepMenu.Items.Add(it);
            }
            menu.Items.Add(stepMenu);
            menu.Items.Add(ChoiceMenu("Window position",
                new[] { "Next to the pointer", "Fixed corner", "Remember last position (drag title bar)" },
                () => Config.Tips.PreviewWindowPlacement, v => Config.Tips.PreviewWindowPlacement = v));
            menu.Items.Add(ChoiceMenu("Fixed corner",
                new[] { "Top left", "Top right", "Bottom left", "Bottom right" },
                () => Config.Tips.PreviewWindowCorner, v => Config.Tips.PreviewWindowCorner = v));
            menu.Items.Add(ChoiceMenu("Screen",
                new[] { "Screen under the pointer", "Primary screen" },
                () => Config.Tips.PreviewWindowScreen, v => Config.Tips.PreviewWindowScreen = v));
            menu.Items.Add(ChoiceMenu("Distance from screen edge",
                new[] { "0 px", "12 px", "24 px", "48 px", "96 px" },
                () => OffsetIndex(Config.Tips.PreviewWindowOffsetX),
                v => {
                    int px = OffsetValues[v];
                    Config.Tips.PreviewWindowOffsetX = px;
                    Config.Tips.PreviewWindowOffsetY = px;
                }));
            menu.Items.Add(new Separator());

            MenuItem open = new MenuItem { Header = "Open in default player" };
            open.Click += delegate {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
                catch(Exception e) { QTUtility2.MakeErrorLog(e, "VideoPlayerPanel open"); }
            };
            menu.Items.Add(open);
            MenuItem reveal = new MenuItem { Header = "Show in folder" };
            reveal.Click += delegate {
                try { Process.Start("explorer.exe", "/select,\"" + path + "\""); }
                catch(Exception e) { QTUtility2.MakeErrorLog(e, "VideoPlayerPanel reveal"); }
            };
            menu.Items.Add(reveal);
            MenuItem copy = new MenuItem { Header = "Copy file path" };
            copy.Click += delegate {
                try { Clipboard.SetText(path); }
                catch(Exception e) { QTUtility2.MakeErrorLog(e, "VideoPlayerPanel copy"); }
            };
            menu.Items.Add(copy);
            menu.Items.Add(new Separator());
            MenuItem plain = new MenuItem { Header = "Use plain preview (no player bar) from next preview" };
            plain.Click += delegate {
                Config.Tips.VideoPlayerUi = false;
                dirty = true;
            };
            menu.Items.Add(plain);

            menu.Items.Add(new Separator());
            MenuItem setA = new MenuItem { Header = "Set loop start (A)" };
            setA.Click += delegate { SetLoopA(); };
            menu.Items.Add(setA);
            MenuItem setB = new MenuItem { Header = "Set loop end (B)" };
            setB.Click += delegate { SetLoopB(); };
            menu.Items.Add(setB);
            MenuItem clearAB = new MenuItem { Header = "Clear A-B loop (C)" };
            clearAB.Click += delegate { ClearLoop(); };
            menu.Items.Add(clearAB);
            MenuItem aspect = new MenuItem { Header = "Aspect / zoom" };
            aspect.Click += delegate { CycleStretch(); };
            menu.Items.Add(aspect);
            MenuItem shot = new MenuItem { Header = "Save a picture of this frame (S)" };
            shot.Click += delegate { SaveScreenshot(); };
            menu.Items.Add(shot);
            MenuItem pin = new MenuItem { Header = "Keep on top (P)", IsCheckable = true, IsChecked = pinOn };
            pin.Click += delegate { TogglePin(); pin.IsChecked = pinOn; };
            menu.Items.Add(pin);
            menu.PlacementTarget = btnMore;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            menu.Opened += delegate { menuOpen = true; };
            menu.Closed += delegate { menuOpen = false; ApplyChrome(); };
            menu.IsOpen = true;
        }
    }
}
