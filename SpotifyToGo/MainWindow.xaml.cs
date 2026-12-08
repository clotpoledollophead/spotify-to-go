using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace SpotifyToGo;

public partial class MainWindow : Window, IDisposable
{
    private readonly Settings settings = Settings.Load();
    private readonly SpotifySession spotify = new();
    private readonly DispatcherTimer timer;
    private readonly Forms.NotifyIcon tray;
    private readonly bool demo;
    private IntPtr handle;
    private int ticks;
    private double fraction;
    private bool dragging;
    private Native.Point dragOrigin;
    private double offsetOrigin;
    private double dpi = 1;
    private bool disposed;
    private string trayText = "Spotify to go";
    private BitmapSource? paletteArtwork;
    private bool commandBusy;
    private readonly AnimationClock recordClock;
    private bool recordSpinning;
    private bool stylusEngaged;
    private bool seekBusy;
    private string seekTrackKey = "";
    private bool recordSwapping;
    private string? recordTrackKey;
    private string? nextRecordTrackKey;
    private BitmapSource? nextRecordArtwork;
    private CancellationTokenSource? recordSwapCancellation;
    private int recordSwapCount;
    private string recordSwapPhase = "Idle";
    private bool peekExcluded;
    private bool demoPlaying;
    private List<string>? recordSwapTrace;
    private bool RecordPlaybackActive => demo ? demoPlaying : spotify.Playing;
    private const int StylusMoveMilliseconds = 100;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public MainWindow(bool demo = false)
    {
        this.demo = demo;
        InitializeComponent();
        var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(8)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(spin, 30);
        recordClock = spin.CreateClock();
        RecordRotation.ApplyAnimationClock(RotateTransform.AngleProperty, recordClock);
        recordClock.Controller?.Begin();
        recordClock.Controller?.Pause();
        ProgressRing.SeekStarted += () => seekTrackKey = spotify.TrackKey;
        ProgressRing.SeekPreview += value =>
        {
            Elapsed.Text = PlaybackMath.Format(TimeSpan.FromSeconds(value * (spotify.End - spotify.Start).TotalSeconds));
            PlaybackState.Text = "SEEK";
        };
        ProgressRing.SeekCanceled += UpdateProgress;
        ProgressRing.SeekRequested += OnSeekRequested;
        Width = settings.Width;
        spotify.Changed += UpdateTrack;
        spotify.Notice += OnSessionNotice;
        if (!demo) SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SourceInitialized += OnSourceInitialized;
        Closed += (_, _) => System.Windows.Application.Current.Shutdown();
        ContextMenu = BuildMenu();
        tray = new Forms.NotifyIcon
        {
            Icon = App.LoadTrayIcon(),
            Text = "Spotify to go",
            Visible = true
        };
        tray.DoubleClick += (_, _) => App.OpenSpotify();
        tray.MouseUp += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Right) return;
            Dispatcher.Invoke(() =>
            {
                ContextMenu.PlacementTarget = this;
                ContextMenu.Placement = PlacementMode.Custom;
                ContextMenu.IsOpen = true;
                if (PresentationSource.FromVisual(ContextMenu) is HwndSource popupSource)
                    Native.SetForegroundWindow(popupSource.Handle);
            });
        };
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += OnTick;
        Loaded += async (_, _) =>
        {
            peekExcluded = Native.ExcludeFromPeek(handle);
            PositionWindow();
            if (!demo) await spotify.ConnectAsync();
            else ShowDemo();
            timer.Start();
        };
        ApplyAppearance(settings.Clone(), false);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        handle = new WindowInteropHelper(this).Handle;
        // Tool window + no activation: the strip never steals focus from the active app.
        var style = Native.GetWindowLongPtr(handle, -20).ToInt64();
        Native.SetWindowLongPtr(handle, -20, new IntPtr(style | 0x08000000L | 0x80L));
        peekExcluded = Native.ExcludeFromPeek(handle);
        HwndSource.FromHwnd(handle)?.AddHook(WindowProc);
    }

    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x21) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE
        if (message is 0x007E or 0x02E0) Dispatcher.BeginInvoke(PositionWindow); // display / DPI change
        if (message == 0x031E) peekExcluded = Native.ExcludeFromPeek(handle); // compositor restarted
        return IntPtr.Zero;
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu
        {
            PlacementTarget = this,
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = (menuSize, playerSize, _) =>
            {
                // WPF otherwise positions near the pointer, which is inside the
                // taskbar. Anchor the entire popup above its actual top edge.
                var taskbarTop = 0d;
                var taskbar = Native.FindWindow("Shell_TrayWnd", null);
                if (Native.GetWindowRect(taskbar, out var bounds) && bounds.Width > bounds.Height)
                    taskbarTop = PointFromScreen(new System.Windows.Point(bounds.Left, bounds.Top)).Y;
                return new[]
                {
                    new CustomPopupPlacement(
                        new System.Windows.Point((playerSize.Width - menuSize.Width) / 2, taskbarTop - menuSize.Height - 24),
                        PopupPrimaryAxis.None)
                };
            }
        };
        menu.Opened += (_, _) =>
        {
            var current = AlbumPalette.FromArtwork(paletteArtwork);
            GlassTheme.Apply(menu.Resources, current, settings.Theme);
        };
        menu.Items.Add(new MenuItem
        {
            Header = new TextBlock { Text = "Spotify to go", FontSize = 14, FontWeight = FontWeights.SemiBold },
            Icon = new System.Windows.Controls.Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/Logo.png")), Width = 20, Height = 20 },
            IsEnabled = false
        });
        menu.Items.Add(new Separator { Style = (Style)System.Windows.Application.Current.FindResource(typeof(Separator)) });
        void Add(string label, Action action)
        {
            var item = new MenuItem { Header = label };
            var glyph = label.StartsWith("Open") ? "\uE8D6" : label.StartsWith("Reconnect") ? "\uE72C" : label.StartsWith("Appearance") ? "\uE790" : "\uE8BB";
            item.Icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("Open Spotify", App.OpenSpotify);
        Add("Reconnect", () => spotify.Refresh(true));
        Add("Appearance…", ShowAppearance);
        menu.Items.Add(new Separator { Style = (Style)System.Windows.Application.Current.FindResource(typeof(Separator)) });
        var startup = new MenuItem { Header = "Start with Windows", IsCheckable = true, IsChecked = StartsWithWindows() };
        startup.Icon = new TextBlock { Text = "\uE7F4", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13 };
        startup.Click += (_, _) =>
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (startup.IsChecked) key.SetValue("SpotifyToGo", $"\"{Environment.ProcessPath}\"");
                else key.DeleteValue("SpotifyToGo", false);
            }
            catch (Exception error) { App.Log(error); startup.IsChecked = StartsWithWindows(); }
        };
        menu.Items.Add(startup);
        menu.Items.Add(new Separator { Style = (Style)System.Windows.Application.Current.FindResource(typeof(Separator)) });
        Add("Quit Spotify to go", () => System.Windows.Application.Current.Shutdown());
        return menu;
    }

    private static bool StartsWithWindows()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("SpotifyToGo") != null; }
        catch (Exception error) { App.Log(error); return false; }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        ticks++;
        if (ticks % 4 == 0) PositionWindow();
        // Events carry metadata. Polling recovers playback state after sleep or a missed event.
        if (!demo && ticks % 20 == 0) spotify.Refresh();
        else if (!demo) spotify.PollPlayback();
        if (!demo) UpdateProgress();
    }

    private void UpdateTrack()
    {
        if (disposed || demo) return;
        TrackTitle.Text = spotify.Title;
        TrackArtist.Text = spotify.Artist;
        UpdateRecordArtwork(spotify.TrackKey, spotify.Artwork, spotify.Connected);
        UpdateRecordSpin(spotify.Playing);
        if (!ReferenceEquals(paletteArtwork, spotify.Artwork))
        {
            paletteArtwork = spotify.Artwork;
            ApplyPalette(AlbumPalette.FromArtwork(paletteArtwork));
        }
        PlaybackState.Text = ProgressRing.IsSeeking ? "SEEK" : spotify.ConnectionState switch
        {
            "Connected" => spotify.Playing ? "PLAYING" : "PAUSED",
            "Connecting" => "CONNECT", "Reconnecting" => "RETRY", "Syncing" => "SYNC", _ => "READY"
        };
        PlaybackState.ToolTip = spotify.ConnectionMessage;
        UpdateControls();
        var label = spotify.Connected ? $"{spotify.Title} — {spotify.Artist}" : "Spotify to go · Play something in Spotify";
        System.Windows.Automation.AutomationProperties.SetName(this, label);
        if (trayText != label)
        {
            trayText = label;
            tray.Text = label.Length > 63 ? label[..60] + "…" : label;
        }
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (disposed) return;
        if (ProgressRing.IsSeeking && seekTrackKey != spotify.TrackKey) ProgressRing.CancelSeek();
        if (ProgressRing.IsSeeking || seekBusy) return;
        var position = spotify.Position;
        fraction = PlaybackMath.Fraction(position, spotify.Start, spotify.End);
        Elapsed.Text = spotify.End > spotify.Start ? PlaybackMath.Format(position - spotify.Start) : "–:––";
        ProgressRing.Progress = fraction;
    }

    private void ApplyPalette(AlbumPalette palette)
    {
        var color = settings.Theme switch
        {
            "Neutral" => Color.FromRgb(218, 225, 231),
            "Dark" => Color.FromRgb(30, 35, 44), _ => palette.Background
        };
        color.A = (byte)Math.Round(settings.BackgroundOpacity * 255);
        Surface.Background = new SolidColorBrush(color);
        var lightText = settings.Theme == "Dark" || settings.BackgroundOpacity < 0.55;
        var primary = new SolidColorBrush(lightText ? Color.FromRgb(244, 246, 245) : Color.FromRgb(32, 41, 51));
        var secondary = new SolidColorBrush(lightText ? Color.FromRgb(216, 224, 219) : Color.FromRgb(53, 66, 77));
        TrackTitle.Foreground = PlayPauseButton.Foreground = ModeButton.Foreground = primary;
        TrackArtist.Foreground = Elapsed.Foreground = PlaybackState.Foreground = secondary;
        var accent = palette.Accent;
        if (lightText) accent = Color.FromRgb((byte)(accent.R * 0.45 + 255 * 0.55), (byte)(accent.G * 0.45 + 255 * 0.55), (byte)(accent.B * 0.45 + 255 * 0.55));
        ProgressRing.Accent = new SolidColorBrush(accent);
        StylusTip.Fill = ProgressRing.Accent;
        GlassTheme.Apply(System.Windows.Application.Current.Resources, palette, settings.Theme);
        if (ContextMenu != null) GlassTheme.Apply(ContextMenu.Resources, palette, settings.Theme);
        appearanceWindow?.ApplyTheme(palette, settings.Theme);
        UpdateControls();
    }

    private void UpdateRecordSpin(bool playing, bool force = false)
    {
        var engaged = playing && !recordSwapping;
        var shouldSpin = engaged && settings.AnimationsEnabled;
        if (recordSpinning != shouldSpin || force)
        {
            recordSpinning = shouldSpin;
            if (shouldSpin) recordClock.Controller?.Resume();
            else recordClock.Controller?.Pause();
        }
        if (stylusEngaged == engaged && !force) return;
        stylusEngaged = engaged;
        if (!settings.AnimationsEnabled)
        {
            StylusRotation.BeginAnimation(RotateTransform.AngleProperty, null);
            StylusRotation.Angle = engaged ? 0 : -35;
            return;
        }
        StylusRotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation
        {
            From = StylusRotation.Angle,
            To = engaged ? 0 : -35,
            Duration = TimeSpan.FromMilliseconds(StylusMoveMilliseconds),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        });
    }

    private void UpdateRecordArtwork(string key, BitmapSource? artwork, bool connected)
    {
        if (!connected)
        {
            recordSwapCancellation?.Cancel();
            recordSwapCancellation = null;
            recordSwapping = false;
            recordSwapPhase = "Idle";
            RecordSlide.BeginAnimation(TranslateTransform.XProperty, null);
            RecordSlide.X = 0;
            recordTrackKey = nextRecordTrackKey = null;
            nextRecordArtwork = null;
            ArtworkBrush.ImageSource = null;
            return;
        }
        // Playback notifications can precede metadata during reconnects.
        if (string.IsNullOrEmpty(key)) return;
        nextRecordTrackKey = key;
        nextRecordArtwork = artwork;
        if (!settings.AnimationsEnabled)
        {
            FinishRecordSwapImmediately();
            recordTrackKey = key;
            ArtworkBrush.ImageSource = artwork;
            return;
        }
        if (recordTrackKey == null)
        {
            // Initial connection loads directly; only actual song changes swap records.
            recordTrackKey = key;
            ArtworkBrush.ImageSource = artwork;
            return;
        }
        if (recordTrackKey == key)
        {
            // A thumbnail may arrive after the title. Enrich the correct record
            // without starting another swap or clearing the old cover mid-flight.
            if (artwork != null) ArtworkBrush.ImageSource = artwork;
            return;
        }
        if (!recordSwapping) _ = SwapRecordAsync();
    }

    private async Task SwapRecordAsync()
    {
        var cancellation = new CancellationTokenSource();
        recordSwapCancellation = cancellation;
        var token = cancellation.Token;
        recordSwapping = true;
        recordSwapCount++;
        try
        {
            SetRecordSwapPhase("Lifting stylus");
            UpdateRecordSpin(RecordPlaybackActive);
            await Task.Delay(StylusMoveMilliseconds, token);
            do
            {
                SetRecordSwapPhase("Sliding out");
                await SlideRecordAsync(-32, 120, token);
                // Pick the latest requested song here, coalescing rapid skips.
                recordTrackKey = nextRecordTrackKey;
                ArtworkBrush.ImageSource = nextRecordArtwork;
                recordClock.Controller?.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
                RecordSlide.X = 32;
                SetRecordSwapPhase("Sliding in");
                await SlideRecordAsync(0, 160, token);
            }
            while (recordTrackKey != nextRecordTrackKey);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { App.Log(error); }
        finally
        {
            if (!disposed && ReferenceEquals(recordSwapCancellation, cancellation))
            {
                recordSwapCancellation = null;
                recordSwapping = false;
                RecordSlide.BeginAnimation(TranslateTransform.XProperty, null);
                RecordSlide.X = 0;
                SetRecordSwapPhase("Idle");
                // Latest playback state wins if the user paused during the swap.
                UpdateRecordSpin(RecordPlaybackActive);
            }
            cancellation.Dispose();
        }
    }

    private void SetRecordSwapPhase(string phase)
    {
        recordSwapPhase = phase;
        recordSwapTrace?.Add(phase);
    }

    private async Task SlideRecordAsync(double destination, int milliseconds, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slide = new DoubleAnimation(RecordSlide.X, destination, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };
        slide.Completed += (_, _) => completed.TrySetResult(true);
        using var registration = token.Register(() => completed.TrySetCanceled(token));
        RecordSlide.BeginAnimation(TranslateTransform.XProperty, slide);
        await completed.Task;
        token.ThrowIfCancellationRequested();
        RecordSlide.BeginAnimation(TranslateTransform.XProperty, null);
        RecordSlide.X = destination;
    }

    private void UpdateControls()
    {
        PlayPauseButton.IsEnabled = !commandBusy && !seekBusy && spotify.CanPlayPause;
        PlayPauseGlyph.Text = spotify.Playing ? "\uE769" : "\uE768";
        PlayPauseButton.ToolTip = spotify.Connected ? spotify.Playing ? "Pause" : "Play" : "Play something in Spotify";
        System.Windows.Automation.AutomationProperties.SetName(PlayPauseButton, spotify.Playing ? "Pause Spotify" : "Play Spotify");
        ModeButton.IsEnabled = !commandBusy && !seekBusy && spotify.CanChangeMode;
        ProgressRing.DurationSeconds = Math.Max(0, (spotify.End - spotify.Start).TotalSeconds);
        ProgressRing.CanSeek = !commandBusy && !seekBusy && spotify.CanSeek;
        if (!ProgressRing.CanSeek) ProgressRing.ToolTip = spotify.Connected ? "Spotify is not allowing seeking for this track." : spotify.ConnectionMessage;
        ModeGlyph.Text = spotify.Mode switch { "Song" => "\uE8ED", "Shuffle" => "\uE8B1", _ => "\uE8EE" };
        var description = spotify.Mode switch
        {
            "Song" => "Repeating this song · click to repeat playlist",
            "Playlist" => "Repeating playlist · click to shuffle playlist",
            "Shuffle" => "Shuffling playlist · click to repeat this song",
            _ => "Repeat off · click to repeat this song"
        };
        ModeButton.ToolTip = spotify.CanChangeMode ? description : "Spotify is not allowing repeat and shuffle controls";
        System.Windows.Automation.AutomationProperties.SetName(ModeButton, description);
    }

    private async Task RunCommandAsync(Func<Task<bool>> command)
    {
        if (commandBusy) return;
        commandBusy = true;
        UpdateControls();
        try
        {
            if (!await command())
                OnSessionNotice(string.IsNullOrEmpty(spotify.LastCommandError) ? "Spotify did not accept the command. Try again in a moment." : spotify.LastCommandError);
        }
        finally { commandBusy = false; UpdateControls(); }
    }

    private async void OnPlayPause(object sender, RoutedEventArgs e) => await RunCommandAsync(spotify.TogglePlaybackAsync);
    private async void OnCycleMode(object sender, RoutedEventArgs e) => await RunCommandAsync(spotify.CycleModeAsync);

    private async void OnSeekRequested(double fraction)
    {
        var key = seekTrackKey;
        if (disposed || commandBusy || seekBusy || key != spotify.TrackKey) { UpdateProgress(); return; }
        seekBusy = true;
        UpdateControls();
        try
        {
            if (!await spotify.SeekAsync(fraction, key) && !disposed && key == spotify.TrackKey)
                OnSessionNotice(string.IsNullOrEmpty(spotify.LastCommandError) ? "Seeking is unavailable for this track." : spotify.LastCommandError);
        }
        finally { seekBusy = false; if (!disposed) { UpdateControls(); UpdateProgress(); } }
    }

    private void OnSessionNotice(string message)
    {
        if (disposed) return;
        tray.ShowBalloonTip(3000, "Spotify to go", message, Forms.ToolTipIcon.Info);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(() => { if (!disposed) spotify.Refresh(true); });
    }

    private void PositionWindow()
    {
        if (disposed || handle == IntPtr.Zero || dragging) return;
        var taskbar = Native.FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero || !Native.GetWindowRect(taskbar, out var bar))
        {
            Opacity = 0;
            IsHitTestVisible = false;
            return;
        }
        dpi = Math.Max(1, Native.GetDpiForWindow(taskbar) / 96d);
        var monitor = new Native.MonitorInfo { Size = Marshal.SizeOf<Native.MonitorInfo>() };
        if (!Native.GetMonitorInfo(Native.MonitorFromWindow(taskbar, 2), ref monitor)) return;
        var foreground = Native.GetForegroundWindow();
        var desktop = Native.FindWindow("Progman", null);
        var worker = Native.FindWindow("WorkerW", null);
        var fullscreen = foreground != IntPtr.Zero && foreground != handle && foreground != taskbar && foreground != desktop && foreground != worker &&
            Native.GetWindowRect(foreground, out var front) && Native.Covers(front, monitor.Monitor);
        var horizontal = bar.Width > bar.Height;
        var visibleHeight = Math.Min(bar.Bottom, monitor.Monitor.Bottom) - Math.Max(bar.Top, monitor.Monitor.Top);
        var show = horizontal && visibleHeight > 8 * dpi && Native.IsWindowVisible(taskbar) && !fullscreen;
        Opacity = show ? 1 : 0;
        IsHitTestVisible = show;
        if (!show) return;
        var trayHandle = Native.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        Native.GetWindowRect(trayHandle, out var trayRect);
        var height = Math.Min((int)(40 * dpi), Math.Max(16, bar.Height - (int)(6 * dpi)));
        var placement = Native.Place(bar, trayRect, (int)(settings.Width * dpi), height, settings.Anchor, (int)(settings.Offset * dpi));
        Native.SetWindowPos(handle, new IntPtr(-1), placement.Left, placement.Top, placement.Width, placement.Height, 0x0010);
    }

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        for (var element = e.OriginalSource as DependencyObject; element != null; element = VisualTreeHelper.GetParent(element))
            if (element is ButtonBase) return;
        Native.GetCursorPos(out dragOrigin);
        offsetOrigin = settings.Offset;
        dragging = true;
        CaptureMouse();
    }

    private void OnDragMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (settings.AnimationsEnabled && Surface.ActualWidth > 0)
        {
            var pointer = e.GetPosition(Surface);
            var light = new System.Windows.Point(Math.Clamp(pointer.X / Surface.ActualWidth, 0, 1), 0.12);
            GlassReflection.Center = light;
            GlassReflection.GradientOrigin = light;
        }
        if (!dragging || e.LeftButton != MouseButtonState.Pressed) return;
        Native.GetCursorPos(out var current);
        settings.Offset = offsetOrigin + (current.X - dragOrigin.X) / dpi;
        dragging = false;
        PositionWindow();
        dragging = true;
    }

    private void OnDragEnd(object sender, MouseButtonEventArgs e)
    {
        if (!dragging) return;
        dragging = false;
        ReleaseMouseCapture();
        SavePreferences();
        PositionWindow();
    }

    internal void ShowDemo()
    {
        TrackTitle.Text = "Midnight City";
        TrackArtist.Text = "M83";
        Elapsed.Text = "1:42";
        PlaybackState.Text = "DEMO";
        fraction = 0.42;
        ProgressRing.Progress = fraction;
    }

    // Developer verification captures only this app's visual and media state.
    internal async Task VerifyAsync(string output)
    {
        var samples = new List<object>();
        for (var sample = 0; sample < 2; sample++)
        {
            await Task.Delay(2000);
            UpdateLayout();
            Native.GetWindowRect(handle, out var bounds);
            samples.Add(new
            {
                CapturedAt = DateTimeOffset.UtcNow,
                spotify.Connected, spotify.Playing,
                spotify.ConnectionState, spotify.ConnectionMessage, spotify.CanSeek,
                ConfirmedPlaying = spotify.ConfirmedPlaying,
                Title = TrackTitle.Text, Artist = TrackArtist.Text,
                PositionSeconds = spotify.Position.TotalSeconds,
                DurationSeconds = (spotify.End - spotify.Start).TotalSeconds,
                Progress = fraction,
                Background = ((SolidColorBrush)Surface.Background).Color.ToString(),
                ArtworkLoaded = ArtworkBrush.ImageSource != null,
                RecordSpinning = recordSpinning,
                RecordAngle = RecordRotation.Angle,
                StylusAngle = StylusRotation.Angle,
                RecordSwapping = recordSwapping,
                RecordSwapCount = recordSwapCount,
                RecordSwapPhase = recordSwapPhase,
                RecordSlideOffset = RecordSlide.X,
                spotify.Mode, spotify.CanPlayPause, spotify.CanChangeMode,
                Opacity,
                // This DWM attribute is set-only; report whether Windows accepted it.
                ExcludedFromPeek = peekExcluded,
                Bounds = new { bounds.Left, bounds.Top, bounds.Width, bounds.Height }
            });
        }
        var surface = (FrameworkElement)Content;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth * 3), (int)Math.Ceiling(surface.ActualHeight * 3), 288, 288, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create(Path.ChangeExtension(output, ".png"))) png.Save(file);
        File.WriteAllText(output, JsonSerializer.Serialize(samples, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        appearanceWindow?.Close();
        ProgressRing.CancelSeek();
        if (!demo) SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        timer.Stop();
        recordSwapCancellation?.Cancel();
        recordSwapCancellation = null;
        RecordSlide.BeginAnimation(TranslateTransform.XProperty, null);
        recordClock.Controller?.Remove();
        RecordRotation.ApplyAnimationClock(RotateTransform.AngleProperty, null);
        StylusRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        spotify.Changed -= UpdateTrack;
        spotify.Notice -= OnSessionNotice;
        spotify.Dispose();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
    }
}
