using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SpotifyToGo;

public partial class MainWindow
{
    private async Task CheckFeatureControlsAsync(AppearanceWindow panel, Action<string, bool> check)
    {
        var saved = settings.Clone();
        var title = TrackTitle.Text;
        var lockToggle = (CheckBox)panel.FindName("LockPositionToggle");
        var tracksToggle = (CheckBox)panel.FindName("TrackButtonsToggle");
        var scrollToggle = (CheckBox)panel.FindName("ScrollTitlesToggle");
        var monitors = (ComboBox)panel.FindName("MonitorPicker");
        try
        {
            lockToggle.IsChecked = true;
            var offset = settings.Offset;
            OnDragStart(this, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent, Source = TrackTitle });
            check("Position lock blocks drag capture and keeps the saved offset", settings.PositionLocked && !dragging && settings.Offset == offset);
            tracksToggle.IsChecked = true;
            ((Slider)panel.FindName("WidthSlider")).Value = 180;
            UpdateLayout();
            check("Optional track buttons appear without shrinking below a usable width", PreviousButton.Visibility == Visibility.Visible && NextButton.Visibility == Visibility.Visible && Width >= 230);
            check("Unavailable Spotify track commands stay disabled", !PreviousButton.IsEnabled && !NextButton.IsEnabled);
            check("Time and playback buttons remain inside the compact capsule", TimeButton.TransformToAncestor(Surface).Transform(new Point()).X >= 0 && NextButton.TransformToAncestor(Surface).Transform(new Point(NextButton.ActualWidth, 0)).X <= Surface.ActualWidth);
            var wasRemaining = settings.ShowRemainingTime;
            ToggleTimeDisplay(save: false);
            check("Time display toggles independently from dragging and appearance", settings.ShowRemainingTime != wasRemaining && !dragging);
            ToggleTimeDisplay(save: false);

            monitors.SelectedIndex = monitors.Items.Count > 1 ? 1 : 0;
            var chosen = ((MonitorChoice)monitors.SelectedItem).DeviceName;
            check("Monitor selection previews without discarding the selected device", settings.MonitorDeviceName == chosen);
            var primary = Native.FindWindow("Shell_TrayWnd", null);
            var fallback = Taskbars.Find("disconnected-test-display", out var fellBack);
            check("Disconnected displays fall back to the primary taskbar", fellBack && fallback == primary);
            var placedDisplays = 0;
            foreach (MonitorChoice display in monitors.Items)
            {
                if (display.DeviceName == "") continue;
                var barHandle = Taskbars.Find(display.DeviceName, out var missingTaskbar);
                if (missingTaskbar || barHandle == IntPtr.Zero) continue;
                monitors.SelectedItem = display;
                PositionWindow();
                await Task.Delay(100); // Let WPF finish a possible per-monitor DPI change.
                PositionWindow();
                check($"Widget fits the selected taskbar on display {++placedDisplays}",
                    Native.GetWindowRect(handle, out var playerBounds) && Native.GetWindowRect(barHandle, out var barBounds) &&
                    playerBounds.Left >= barBounds.Left && playerBounds.Right <= barBounds.Right && playerBounds.Top >= barBounds.Top && playerBounds.Bottom <= barBounds.Bottom);
            }
            foreach (MonitorChoice display in monitors.Items)
                if (display.DeviceName == saved.MonitorDeviceName) { monitors.SelectedItem = display; break; }
            await Task.Delay(100);

            settings.AnimationsEnabled = true;
            scrollToggle.IsChecked = true;
            timer.Stop(); // Keep the real pointer poll from replacing the simulated hover.
            TrackTitle.Text = "A deliberately long song title that must scroll inside a very compact Spotify player";
            UpdateLayout();
            UpdateTitleScrolling(force: true, hoverForVerification: true);
            check("Long titles animate on hover inside a clipped viewport", TitleViewport.ClipToBounds && TrackTitle.Width > TitleViewport.ActualWidth && TitleTranslation.HasAnimatedProperties);
            await Task.Delay(1200);
            check("Title animation advances after its reading pause", TitleTranslation.X < 0);
            UpdateTitleScrolling(force: true, hoverForVerification: false);
            check("Leaving a title restores its starting position", !TitleTranslation.HasAnimatedProperties && TitleTranslation.X == 0);
            scrollToggle.IsChecked = false;
            UpdateTitleScrolling(force: true, hoverForVerification: true);
            check("Title scrolling can be disabled", !TitleTranslation.HasAnimatedProperties);
            scrollToggle.IsChecked = true;
            settings.AnimationsEnabled = false;
            UpdateTitleScrolling(force: true, hoverForVerification: true);
            check("Reduced motion also stops title scrolling", !TitleTranslation.HasAnimatedProperties);

            using var rateLimited = new HttpClient(new UpdateResponse(HttpStatusCode.TooManyRequests));
            var failed = await UpdateChecker.CheckAsync(rateLimited);
            check("Rate-limited update checks offer retry without a download", failed.Download == null && failed.Message.Contains("Try again"));
            using var offline = new HttpClient(new UpdateResponse(null));
            check("Offline update checks do not interrupt the player", (await UpdateChecker.CheckAsync(offline)).Download == null);
        }
        finally
        {
            TrackTitle.Text = title;
            lockToggle.IsChecked = saved.PositionLocked;
            tracksToggle.IsChecked = saved.ShowTrackButtons;
            scrollToggle.IsChecked = saved.ScrollTitles;
            foreach (MonitorChoice choice in monitors.Items)
                if (choice.DeviceName == saved.MonitorDeviceName) { monitors.SelectedItem = choice; break; }
            ((Slider)panel.FindName("WidthSlider")).Value = saved.Width;
            settings.ShowRemainingTime = saved.ShowRemainingTime;
            settings.AnimationsEnabled = saved.AnimationsEnabled;
            ApplyAppearance(saved, false);
            timer.Start();
        }
    }

    private sealed class UpdateResponse(HttpStatusCode? status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            status.HasValue ? Task.FromResult(new HttpResponseMessage(status.Value) { Content = new StringContent("{}") })
                : Task.FromException<HttpResponseMessage>(new HttpRequestException("Offline test"));
    }
}
