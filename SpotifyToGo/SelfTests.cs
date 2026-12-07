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
