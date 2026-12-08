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
        var panel = new AppearanceWindow(original, Preview, ApplyPosition) { Owner = this, ShowActivated = false };
        try
        {
            panel.Show();
            await Task.Delay(100);
            var headers = new List<string>();
            foreach (var entry in ContextMenu.Items)
                if (entry is MenuItem item && item.Header is string header) headers.Add(header);
            Check("Layout controls appear only in Appearance", !headers.Contains("Position on taskbar") && !headers.Contains("Player width") && headers.Exists(h => h.StartsWith("Appearance")));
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
            Capture((FrameworkElement)panel.Content, Path.ChangeExtension(output, ".png"));
            var selector = (ComboBox)panel.FindName("ThemePicker");
            selector.IsDropDownOpen = true;
            await Task.Delay(50);
            var popup = (System.Windows.Controls.Primitives.Popup)selector.Template.FindName("PART_Popup", selector);
            Check("Custom theme selector opens a usable dropdown", popup.IsOpen && popup.Child is FrameworkElement);
            Capture((FrameworkElement)popup.Child, Path.ChangeExtension(output, ".dropdown.png"));
            selector.IsDropDownOpen = false;
            ContextMenu.PlacementTarget = this;
            ContextMenu.IsOpen = true;
            await Task.Delay(50);
            Check("Context menu shares the dark widget theme", ((SolidColorBrush)ContextMenu.FindResource("GlassBase")).Color.R < 40);
            var menuSource = (System.Windows.Interop.HwndSource)PresentationSource.FromVisual(ContextMenu);
            var taskbarHandle = Native.FindWindow("Shell_TrayWnd", null);
            Check("Right-click menu stays at least 24 DIP above the taskbar",
                Native.GetWindowRect(menuSource.Handle, out var menuBounds) &&
                Native.GetWindowRect(taskbarHandle, out var taskbarBounds) &&
                taskbarBounds.Top - menuBounds.Bottom >= 24 * VisualTreeHelper.GetDpi(this).DpiScaleY - 1);
            Capture(ContextMenu, Path.ChangeExtension(output, ".menu.png"));
            ContextMenu.IsOpen = false;
            ((Button)panel.FindName("ResetAppearanceButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Appearance reset restores defaults", settings.Theme == "Album" && settings.Width == 270 && settings.BackgroundOpacity == 0.65 && settings.AnimationsEnabled);
            panel.ApplyTheme(AlbumPalette.Default, "Album");
            Capture((FrameworkElement)panel.Content, Path.ChangeExtension(output, ".light.png"));
            panel.Close();
            Check("Cancel restores the previous appearance", settings.Theme == original.Theme && settings.Width == original.Width && settings.BackgroundOpacity == original.BackgroundOpacity && settings.AnimationsEnabled == original.AnimationsEnabled && !lastSave);
            Check("Cancel restores position and drag offset", settings.Anchor == original.Anchor && settings.Offset == original.Offset);

            var savePanel = new AppearanceWindow(original, Preview, ApplyPosition) { Owner = this, ShowActivated = false };
            try
            {
                savePanel.Show();
                ((ComboBox)savePanel.FindName("PositionPicker")).SelectedIndex = 1;
                ((Slider)savePanel.FindName("WidthSlider")).Value = 300;
                ((Button)savePanel.FindName("SaveAppearanceButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check("Save commits the preview instead of reverting it", lastSave && settings.Width == 300 && settings.Anchor == "Center" && settings.Offset == 0);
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
            connection.ConnectionMessage,
            SpotifyPlaybackChanged = false,
            UserPreferencesWritten = false
        }, new JsonSerializerOptions { WriteIndented = true });
    }
}
