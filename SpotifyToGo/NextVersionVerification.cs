using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;

namespace SpotifyToGo;

public partial class MainWindow
{
    // Uses demo artwork and a read-only connection probe; never seeks or changes Spotify playback.
    internal async Task<string> CheckNextVersionAsync(string output)
    {
        await Task.Delay(100);
        var checks = new List<string>();
        void Check(string name, bool passed)
        {
            if (!passed) throw new InvalidOperationException(name);
            checks.Add(name);
        }
        var original = settings.Clone();
        var lastSave = false;
        var callbacks = 0;
        void Preview(Settings draft, bool save)
        {
            callbacks++;
            lastSave = save;
            ApplyAppearance(draft, false); // Verification never writes user preferences.
        }
        var click = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Right)
        { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent };
        RaiseEvent(click);
        var firstWindow = appearanceWindow;
        Check("Right-click opens the separate settings window without a context menu", click.Handled && ContextMenu == null && firstWindow?.IsVisible == true);
        ShowAppearance();
        Check("Repeated right-click reuses the open settings window", ReferenceEquals(firstWindow, appearanceWindow));
        firstWindow!.Close();
        var opened = 0;
        var reconnected = 0;
        var quit = 0;
        var startupEnabled = true;
        var startupWrites = 0;
        var actions = new PlayerActions(() => opened++, () => reconnected++, () => startupEnabled,
            enabled => { startupWrites++; startupEnabled = enabled; }, () => quit++);
        var pendingUpdate = new TaskCompletionSource<UpdateResult>();
        var updateChecks = 0;
        Uri? downloaded = null;
        var updateActions = new UpdateActions(() => { updateChecks++; return pendingUpdate.Task; }, uri => downloaded = uri);
        var volumeRequests = new List<double>();
        bool? requestedMute = null;
        var volumeActions = new VolumeActions(level => volumeRequests.Add(level), muted => requestedMute = muted);
        var panel = new AppearanceWindow(original, Preview, ApplyPosition, actions, updateActions, volumeActions) { Owner = this, ShowActivated = false };
        try
        {
            panel.Show();
            await Task.Delay(100);
            Check("Startup state loads without changing Windows settings", ((CheckBox)panel.FindName("StartupToggle")).IsChecked == true && startupWrites == 0);
            ((Button)panel.FindName("OpenSpotifyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)panel.FindName("ReconnectButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)panel.FindName("QuitPlayerButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Player actions are available in the appearance window", opened == 1 && reconnected == 1 && quit == 1);
            ((CheckBox)panel.FindName("StartupToggle")).IsChecked = false;
            Check("Startup applies immediately without saving appearance", !startupEnabled && startupWrites == 1 && callbacks == 0);
            panel.SetVolumeState(new VolumeState(true, 0.63, false, "Spotify volume"));
            Check("Volume refresh shows the level without issuing a write", volumeRequests.Count == 0 && ((Slider)panel.FindName("VolumeSlider")).Value == 63 && ((TextBlock)panel.FindName("VolumeLabel")).Text == "63%");
            ((Slider)panel.FindName("VolumeSlider")).Value = 48;
            Check("Volume slider submits a Spotify-only level independently from appearance", volumeRequests.Count == 1 && Math.Abs(volumeRequests[0] - 0.48) < 0.001 && callbacks == 0);
            ((Button)panel.FindName("MuteSpotifyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Mute submits a separate audio action", requestedMute == true);
            panel.SetVolumeState(new VolumeState(true, 0.48, true, "Spotify volume"));
            ((Button)panel.FindName("MuteSpotifyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Muted state offers unmute without changing the slider", requestedMute == false && ((Button)panel.FindName("MuteSpotifyButton")).Content.ToString() == "Unmute");
            panel.SetVolumeState(VolumeState.Missing());
            Check("Missing audio disables volume controls", !((Slider)panel.FindName("VolumeSlider")).IsEnabled && !((Button)panel.FindName("MuteSpotifyButton")).IsEnabled);
            panel.SetVolumeState(new VolumeState(true, 0.63, false, "Spotify volume"));
            await CheckFeatureControlsAsync(panel, Check);
            ((Button)panel.FindName("CheckUpdatesButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Update checking disables duplicate clicks while a request is pending", updateChecks == 1 && !((Button)panel.FindName("CheckUpdatesButton")).IsEnabled);
            pendingUpdate.SetResult(new UpdateResult("A new version is available", new Uri("https://github.com/clotpoledollophead/spotify-to-go/releases/latest")));
            await Task.Delay(50);
            Check("Available updates expose an explicit download button", ((Button)panel.FindName("DownloadUpdateButton")).Visibility == Visibility.Visible && ((Button)panel.FindName("CheckUpdatesButton")).IsEnabled);
            ((Button)panel.FindName("DownloadUpdateButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Downloads open only after the user chooses them", downloaded?.Host == "github.com");
            panel.SetUpdateResult(new UpdateResult("Up to date"));
            Check("No update leaves no stale download action", ((Button)panel.FindName("DownloadUpdateButton")).Visibility == Visibility.Collapsed);
            ((ComboBox)panel.FindName("PositionPicker")).SelectedIndex = original.Anchor == "Left" ? 1 : 0;
            Check("Position previews live and clears the old drag offset", settings.Anchor != original.Anchor && settings.Offset == 0 && !lastSave);
            settings.Offset = 17;
            ((Slider)panel.FindName("OpacitySlider")).Value = 85;
            Check("Opacity previews live without saving", callbacks > 0 && !lastSave && Math.Abs(((SolidColorBrush)Surface.Background).Color.A - 217) <= 1);
            ((ComboBox)panel.FindName("ThemePicker")).SelectedIndex = 2;
            Check("Dark theme keeps toggle and title colors matched", settings.Theme == "Dark" && ((SolidColorBrush)TrackTitle.Foreground).Color == ((SolidColorBrush)ModeButton.Foreground).Color);
            ((Slider)panel.FindName("SpeedSlider")).Value = 4;
            await Task.Delay(80); // WPF applies interactive clock speed on its next tick.
            Check("Vinyl speed updates without restarting the animation", Math.Abs(recordClock.Controller!.SpeedRatio - 2) < 0.001);
            ((Slider)panel.FindName("TextSizeSlider")).Value = 110;
            Check("Text size previews on the widget", Math.Abs(TrackTitle.FontSize - 12.65) < 0.01);
            Check("Changing appearance preserves a newly dragged position", settings.Offset == 17);
            ((CheckBox)panel.FindName("AnimationsToggle")).IsChecked = false;
            demoPlaying = true;
            UpdateRecordSpin(true);
            Check("Motion can be disabled while the stylus still reflects playback", !recordSpinning && Math.Abs(StylusRotation.Angle) < 0.01);
            var count = recordSwapCount;
            UpdateRecordArtwork("preview-first", null, true);
            UpdateRecordArtwork("preview-second", null, true);
            Check("Reduced motion changes records without sliding", !recordSwapping && recordSwapCount == count && RecordSlide.X == 0);
            panel.UpdateLayout();
            void Capture(FrameworkElement visual, string path)
            {
                visual.UpdateLayout();
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth * 2), (int)Math.Ceiling(visual.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                var drawing = new DrawingVisual();
                using (var context = drawing.RenderOpen())
                    context.DrawRectangle(new VisualBrush(visual), null, new Rect(0, 0, visual.ActualWidth, visual.ActualHeight));
                bitmap.Render(drawing);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var file = File.Create(path);
                encoder.Save(file);
            }
            panel.ApplyTheme(AlbumPalette.Default, "Dark");
            Check("Appearance uses the widget's dark text palette", ((SolidColorBrush)panel.FindResource("GlassText")).Color.R == 243);
            var frame = (Border)panel.FindName("WindowFrame");
            var edge = ((SolidColorBrush)frame.BorderBrush).Color;
            var surfaceColor = ((SolidColorBrush)frame.Background).Color;
            Check("Popup has a stronger visible frame in dark mode", frame.BorderThickness.Left == 2 && Math.Abs(edge.R - surfaceColor.R) + Math.Abs(edge.G - surfaceColor.G) + Math.Abs(edge.B - surfaceColor.B) > 150);
            Capture((FrameworkElement)panel.Content, Path.ChangeExtension(output, ".png"));
            var selector = (ComboBox)panel.FindName("ThemePicker");
            selector.IsDropDownOpen = true;
            await Task.Delay(50);
            var popup = (System.Windows.Controls.Primitives.Popup)selector.Template.FindName("PART_Popup", selector);
            Check("Custom theme selector opens a usable dropdown", popup.IsOpen && popup.Child is FrameworkElement);
            Capture((FrameworkElement)popup.Child, Path.ChangeExtension(output, ".dropdown.png"));
            selector.IsDropDownOpen = false;
            ((FrameworkElement)panel.FindName("PlaybackOptionsCard")).BringIntoView();
            await Task.Delay(50);
            Capture((FrameworkElement)panel.Content, Path.ChangeExtension(output, ".playback-options.png"));
            ((FrameworkElement)panel.FindName("UpdatesCard")).BringIntoView();
            await Task.Delay(50);
            Capture((FrameworkElement)panel.Content, Path.ChangeExtension(output, ".updates.png"));
            ((Button)panel.FindName("ResetAppearanceButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Appearance reset restores defaults", settings.Theme == "Album" && settings.Width == 270 && settings.BackgroundOpacity == 0.65 && settings.AnimationsEnabled && !settings.PositionLocked && !settings.ShowTrackButtons && settings.ScrollTitles && settings.CheckUpdatesOnLaunch && settings.MonitorDeviceName == "");
            panel.ApplyTheme(AlbumPalette.Default, "Album");
            edge = ((SolidColorBrush)frame.BorderBrush).Color;
            surfaceColor = ((SolidColorBrush)frame.Background).Color;
            Check("Popup frame remains visible in pastel mode", Math.Abs(edge.R - surfaceColor.R) + Math.Abs(edge.G - surfaceColor.G) + Math.Abs(edge.B - surfaceColor.B) > 150);
            Capture((FrameworkElement)panel.Content, Path.ChangeExtension(output, ".light.png"));
            panel.Close();
            Check("Cancel restores the previous appearance", settings.Theme == original.Theme && settings.Width == original.Width && settings.BackgroundOpacity == original.BackgroundOpacity && settings.AnimationsEnabled == original.AnimationsEnabled && settings.MonitorDeviceName == original.MonitorDeviceName && settings.PositionLocked == original.PositionLocked && settings.ShowTrackButtons == original.ShowTrackButtons && settings.ScrollTitles == original.ScrollTitles && !lastSave);
            Check("Cancel restores position and drag offset", settings.Anchor == original.Anchor && settings.Offset == original.Offset);
            Check("Appearance reset and cancel preserve applied startup choice", !startupEnabled && startupWrites == 1);

            var savePanel = new AppearanceWindow(original, Preview, ApplyPosition) { Owner = this, ShowActivated = false };
            try
            {
                savePanel.Show();
                ((ComboBox)savePanel.FindName("PositionPicker")).SelectedIndex = 1;
                ((Slider)savePanel.FindName("WidthSlider")).Value = 300;
                ((CheckBox)savePanel.FindName("LockPositionToggle")).IsChecked = true;
                ((CheckBox)savePanel.FindName("TrackButtonsToggle")).IsChecked = true;
                ((Button)savePanel.FindName("SaveAppearanceButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check("Save commits the preview instead of reverting it", lastSave && settings.Width == 300 && settings.Anchor == "Center" && settings.Offset == 0 && settings.PositionLocked && settings.ShowTrackButtons);
            }
            finally { savePanel.Close(); }

            var ring = new CapsuleProgress { CanSeek = true, DurationSeconds = 120 };
            var starts = 0;
            var requests = 0;
            var requested = -1d;
            ring.SeekStarted += () => starts++;
            ring.SeekRequested += value => { requests++; requested = value; };
            ring.RequestSeek(0.75);
            Check("Seeking requests only the chosen release position", starts == 1 && requests == 1 && requested == 0.75);
            var peer = UIElementAutomationPeer.CreatePeerForElement(ring)!;
            var range = (IRangeValueProvider)peer.GetPattern(PatternInterface.RangeValue)!;
            range.SetValue(30);
            Check("Accessible seeking uses seconds rather than a percentage", Math.Abs(requested - 0.25) < 0.001 && range.SmallChange == 5);
            ring.CanSeek = false;
            ring.RequestSeek(0.5);
            Check("Unavailable seeking cannot submit a command", range.IsReadOnly && requests == 2);
            ring.CanSeek = true;
            ring.RequestSeek(double.NaN);
            Check("Invalid seek gestures cannot submit a command", requests == 2);
        }
        finally
        {
            panel.Close();
            ApplyPosition(original.Anchor, original.Offset);
            settings.ShowRemainingTime = original.ShowRemainingTime;
            ApplyAppearance(original, false);
        }

        using (var release = new ManualResetEventSlim())
        {
            async Task<bool> ExpectTimeout(Task<int> work)
            {
                try { await work; return false; }
                catch (TimeoutException) { return true; }
            }
            var firstRead = MediaOperation.ReadAsync(() => { release.Wait(); return 1; }, TimeSpan.FromMilliseconds(80));
            var secondRead = MediaOperation.ReadAsync(() => { release.Wait(); return 2; }, TimeSpan.FromMilliseconds(80));
            var extraReadStarted = false;
            try
            {
                await Task.WhenAll(ExpectTimeout(firstRead), ExpectTimeout(secondRead));
                var thirdTimedOut = await ExpectTimeout(MediaOperation.ReadAsync(() => { extraReadStarted = true; return 3; }, TimeSpan.FromMilliseconds(40)));
                Check("Hung media reads cannot spawn unlimited worker threads", thirdTimedOut && !extraReadStarted);
            }
            finally { release.Set(); }
            Check("Media workers recover when blocked reads finish", await MediaOperation.ReadAsync(() => 42, TimeSpan.FromSeconds(2)) == 42);
        }

        using var connection = new SpotifySession();
        await connection.ConnectAsync();
        connection.Refresh(reconnect: true);
        for (var i = 0; i < 100 && connection.ConnectionState is not ("Connected" or "Waiting"); i++)
        {
            connection.PollPlayback();
            await Task.Delay(50);
        }
        return JsonSerializer.Serialize(new
        {
            Passed = checks.Count, Checks = checks,
            ReadOnlyReconnect = connection.ConnectionState,
            ReadOnlyVolume = await SpotifyVolume.QueryAsync(),
            ReadOnlyUpdateCheck = (await UpdateChecker.CheckAsync()).Message,
            ConnectedDisplays = System.Windows.Forms.Screen.AllScreens.Length,
            connection.ConnectionMessage,
            SpotifyPlaybackChanged = false,
            UserPreferencesWritten = false
        }, new JsonSerializerOptions { WriteIndented = true });
    }
}
