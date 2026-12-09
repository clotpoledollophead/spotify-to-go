using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpotifyToGo;

internal static class SelfTests
{
    internal static void Run(string[] args)
    {
        var checks = new List<string>();
        void Check(string name, bool pass)
        {
            if (!pass) throw new InvalidOperationException("FAILED: " + name);
            checks.Add(name);
        }
        var now = DateTimeOffset.UtcNow;
        var start = TimeSpan.Zero;
        var end = TimeSpan.FromMinutes(4);
        var position = TimeSpan.FromSeconds(45);
        Check("Playing progress advances from the media timestamp", PlaybackMath.Position(position, start, end, now.AddSeconds(-5), now, true, 1).TotalSeconds == 50);
        Check("Paused progress stays fixed", PlaybackMath.Position(position, start, end, now.AddSeconds(-60), now, false, 1) == position);
        Check("Progress never exceeds the track duration after sleep", PlaybackMath.Position(position, start, end, now.AddHours(-8), now, true, 1) == end);
        Check("Future media timestamps do not rewind playback", PlaybackMath.Position(position, start, end, now.AddSeconds(5), now, true, 1) == position);
        Check("Playback rate is respected", PlaybackMath.Position(position, start, end, now.AddSeconds(-5), now, true, 2).TotalSeconds == 55);
        Check("Missing timeline has no progress", PlaybackMath.Fraction(position, start, start) == 0);
        Check("Nonzero timeline origin is respected", PlaybackMath.Fraction(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)) == 0.5);
        Check("Long tracks display hours", PlaybackMath.Format(TimeSpan.FromSeconds(3723)) == "1:02:03");
        Check("Desktop Spotify recognized", PlaybackMath.IsSpotify("Spotify.exe"));
        Check("Store Spotify recognized", PlaybackMath.IsSpotify("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"));
        Check("Browser sessions are excluded", !PlaybackMath.IsSpotify("chrome.exe") && !PlaybackMath.IsSpotify("NotSpotify.exe") && !PlaybackMath.IsSpotify("Spotify fake"));
        var bar = new Native.Rect { Left = 0, Top = 1032, Right = 1920, Bottom = 1080 };
        var tray = new Native.Rect { Left = 1600, Top = 1032, Right = 1920, Bottom = 1080 };
        var placed = Native.Place(bar, tray, 308, 40, "Right", 0);
        Check("Default player sits before the system tray", placed.Right < tray.Left && placed.Top >= bar.Top && placed.Bottom <= bar.Bottom);
        var clamped = Native.Place(bar, tray, 308, 40, "Left", -10000);
        Check("Dragging cannot lose the player off screen", clamped.Left == bar.Left);
        var negativeBar = new Native.Rect { Left = -1920, Top = 0, Right = 0, Bottom = 48 };
        var negativePlaced = Native.Place(negativeBar, default, 308, 40, "Center", 0);
        Check("Negative monitor coordinates work", negativePlaced.Left == -1114 && negativePlaced.Top == 4);
        var overwide = Native.Place(new Native.Rect { Right = 200, Bottom = 48 }, default, 400, 40, "Right", 0);
        Check("Narrow taskbars constrain the player width", overwide.Width == 200);
        Check("Fullscreen windows detected", Native.Covers(new Native.Rect { Right = 1920, Bottom = 1080 }, new Native.Rect { Right = 1920, Bottom = 1080 }));
        Check("Maximized work-area windows keep the player visible", !Native.Covers(new Native.Rect { Right = 1920, Bottom = 1032 }, new Native.Rect { Right = 1920, Bottom = 1080 }));
        foreach (var width in new[] { 180d, 220d, 270d, 380d })
        {
            var valid = true;
            for (var i = 0; i <= 100; i++)
            {
                var fraction = i / 100d;
                var projection = CapsuleProgress.Project(width, 40, CapsuleProgress.PointOnPerimeter(width, 40, fraction));
                var error = Math.Abs(projection.Fraction - fraction);
                valid &= projection.Distance < 0.001 && Math.Min(error, 1 - error) < 0.001;
            }
            Check($"Seeking projects correctly around the whole capsule at {width}px", valid);
            Check($"The middle remains available for dragging at {width}px", CapsuleProgress.Project(width, 40, new Point(width / 2, 20)).Distance > 5);
        }
        Check("Seeking clamps to the track's seekable range", PlaybackMath.SeekTarget(0, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(110), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(90)) == TimeSpan.FromSeconds(20) && PlaybackMath.SeekTarget(1, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(110), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(90)) == TimeSpan.FromSeconds(90));
        Check("Seeking handles nonzero origins and missing maximum", PlaybackMath.SeekTarget(0.5, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(110), TimeSpan.Zero, TimeSpan.Zero) == TimeSpan.FromSeconds(60));
        Check("Invalid seek positions never produce an out-of-range command", PlaybackMath.SeekTarget(double.NaN, start, end, start, end) == start && PlaybackMath.SeekTarget(4, start, end, start, end) == end);
        var recovery = new ConnectionRecovery();
        recovery.Failure(); recovery.Failure();
        Check("A single transient failure does not force a reconnect", !recovery.NeedsReconnect);
        recovery.Failure();
        Check("Repeated failures trigger recovery", recovery.NeedsReconnect);
        recovery.Schedule(now);
        Check("Recovery waits before retrying", !recovery.CanRetry(now) && recovery.CanRetry(now.AddSeconds(1)));
        recovery.Schedule(now); recovery.Schedule(now); recovery.Schedule(now); recovery.Schedule(now); recovery.Schedule(now);
        Check("Reconnect backoff is bounded at fifteen seconds", recovery.RetryAt == now.AddSeconds(15));
        recovery.Succeeded();
        Check("A healthy connection resets the retry policy", recovery.Attempts == 0 && recovery.CanRetry(now));
        var legacySettings = JsonSerializer.Deserialize<Settings>("{\"Width\":220}")!;
        Check("Existing settings gain defaults without losing width", legacySettings.Width == 220 && legacySettings.BackgroundOpacity == 0.65 && legacySettings.AnimationsEnabled);
        var invalidSettings = new Settings { Width = -10, BackgroundOpacity = double.NaN, TextScale = 4, VinylSecondsPerTurn = 0, Theme = "invalid" };
        invalidSettings.Normalize();
        Check("Appearance settings reject invalid persisted values", invalidSettings.Width == 180 && invalidSettings.BackgroundOpacity == 0.65 && invalidSettings.TextScale == 1.15 && invalidSettings.VinylSecondsPerTurn == 3 && invalidSettings.Theme == "Album");
        var draft = legacySettings.Clone(); draft.Width = 380;
        Check("Live preview drafts do not mutate saved settings", legacySettings.Width == 220);
        var roundTrip = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { Theme = "Dark", BackgroundOpacity = 0.8, AnimationsEnabled = false, VinylSecondsPerTurn = 12 }))!;
        Check("Appearance choices survive serialization", roundTrip.Theme == "Dark" && roundTrip.BackgroundOpacity == 0.8 && !roundTrip.AnimationsEnabled && roundTrip.VinylSecondsPerTurn == 12);
        foreach (var width in new[] { 180d, 220d, 270d, 380d })
        {
            var first = CapsuleProgress.PointOnPerimeter(width, 40, 0);
            var quarter = CapsuleProgress.PointOnPerimeter(width, 40, 0.25);
            var half = CapsuleProgress.PointOnPerimeter(width, 40, 0.5);
            var full = CapsuleProgress.PointOnPerimeter(width, 40, 1);
            Check($"Progress follows capsule at {width}px, including both curves",
                Math.Abs(first.X - width / 2) < 0.001 && first.Y == 1.5 &&
                Math.Abs(quarter.X - (width - 1.5)) < 0.001 && Math.Abs(quarter.Y - 20) < 0.001 &&
                Math.Abs(half.X - width / 2) < 0.001 && Math.Abs(half.Y - 38.5) < 0.001 &&
                (full - first).Length < 0.001);
        }

        Check("Remaining time respects nonzero timeline origins", PlaybackMath.DisplayTime(TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(210), true) == "\u22122:00");
        Check("Elapsed time respects nonzero timeline origins", PlaybackMath.DisplayTime(TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(210), false) == "1:00");
        Check("Remaining time stops at zero instead of going negative", PlaybackMath.DisplayTime(TimeSpan.FromMinutes(8), TimeSpan.Zero, TimeSpan.FromMinutes(4), true) == "\u22120:00");
        Check("Unknown duration has no fabricated remaining time", PlaybackMath.DisplayTime(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, true) == "\u2014:\u2014");
        var compactControls = new Settings { Width = 180, ShowTrackButtons = true };
        compactControls.Normalize();
        Check("Track controls reserve a usable minimum width", compactControls.Width == 230);
        var features = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { PositionLocked = true, ShowTrackButtons = true, ScrollTitles = false, ShowRemainingTime = true, CheckUpdatesOnLaunch = false, MonitorDeviceName = "saved-monitor" }))!;
        Check("New preferences survive restart", features.PositionLocked && features.ShowTrackButtons && !features.ScrollTitles && features.ShowRemainingTime && !features.CheckUpdatesOnLaunch && features.MonitorDeviceName == "saved-monitor");
        Check("Updates compare versions numerically", UpdateChecker.Parse("{\"tag_name\":\"v1.10.0\"}", new Version(1, 9, 0)).Download != null);
        Check("Update checks never offer a downgrade", UpdateChecker.Parse("{\"tag_name\":\"v1.1.3\"}", new Version(1, 2, 0, 0)).Download == null);
        Check("Equal three-part and assembly versions are current", UpdateChecker.Parse("{\"tag_name\":\"v1.2.0\"}", new Version(1, 2, 0, 0)).Download == null);
        var safeUpdate = UpdateChecker.Parse("{\"tag_name\":\"v9.0.0\",\"html_url\":\"https://example.invalid\"}", new Version(1, 2, 0));
        Check("Update links stay on this repository's releases page", safeUpdate.Download!.AbsoluteUri == "https://github.com/clotpoledollophead/spotify-to-go/releases/latest");
        var rejectedPreview = false;
        try { UpdateChecker.Parse("{\"tag_name\":\"v9.0.0\",\"prerelease\":true}", new Version(1, 2, 0)); }
        catch (FormatException) { rejectedPreview = true; }
        Check("Pre-release updates are excluded", rejectedPreview);
        Check("Volume identity excludes browsers and system audio", SpotifyVolume.IsSpotifyProcess("Spotify") && SpotifyVolume.IsSpotifyProcess("spotify") && !SpotifyVolume.IsSpotifyProcess("chrome") && !SpotifyVolume.IsSpotifyProcess("System"));
        Check("Volume wheel steps clamp at full volume", SpotifyVolume.TargetLevel(0.99, new VolumeChange(Delta: 0.02)) == 1);
        Check("Volume wheel steps clamp at silence", SpotifyVolume.TargetLevel(0.01, new VolumeChange(Delta: -0.02)) == 0);
        Check("Absolute volume ignores an obsolete relative delta", Math.Abs(SpotifyVolume.TargetLevel(0.9, new VolumeChange(Level: 0.4, Delta: -0.1)) - 0.4) < 0.001);

        var outputIndex = Array.IndexOf(args, "--output");
        var folder = outputIndex >= 0 && outputIndex + 1 < args.Length ? Path.GetDirectoryName(Path.GetFullPath(args[outputIndex + 1]))! : AppContext.BaseDirectory;
        Directory.CreateDirectory(folder);
        if (args.Contains("--core-tests"))
        {
            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                context.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(223, 215, 244)), null, new Rect(0, 0, 270, 40), 20, 20);
                CapsuleProgress.Draw(context, 270, 40, 0.62, new SolidColorBrush(Color.FromRgb(82, 45, 110)));
            }
            var preview = new RenderTargetBitmap(810, 120, 288, 288, PixelFormats.Pbgra32);
            preview.Render(drawing);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(preview));
            using (var file = File.Create(Path.Combine(folder, "progress-preview.png"))) encoder.Save(file);
            var pixels = new byte[810 * 120 * 4];
            preview.CopyPixels(pixels, 810 * 4, 0);
            Check("Capsule progress drawing produces visible pixels", pixels.Count(p => p > 0) > 1000);
            App.WriteResult(args, JsonSerializer.Serialize(new { Passed = checks.Count, Checks = checks }, new JsonSerializerOptions { WriteIndented = true }));
            return;
        }
        using (var window = new MainWindow(true))
        {
            var surface = (FrameworkElement)window.Content;
            window.Content = null;
            surface.Measure(new Size(270, 40));
            surface.Arrange(new Rect(0, 0, 270, 40));
            window.ShowDemo();
            surface.UpdateLayout();
            var bitmap = new RenderTargetBitmap(810, 120, 288, 288, PixelFormats.Pbgra32);
            bitmap.Render(surface);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(folder, "player-preview.png"));
            png.Save(file);
            var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
            Check("All four corners outside the capsule are fully transparent",
                pixels[3] == 0 && pixels[(bitmap.PixelWidth - 1) * 4 + 3] == 0 &&
                pixels[(bitmap.PixelHeight - 1) * bitmap.PixelWidth * 4 + 3] == 0 && pixels[^1] == 0);
            var visiblePixels = pixels.Where((_, index) => index % 4 == 3).Count(alpha => alpha > 0);
            Check("WPF player renders visible pixels at high DPI", visiblePixels > 80000);
        }
        App.WriteResult(args, JsonSerializer.Serialize(new { Passed = checks.Count, Checks = checks }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
