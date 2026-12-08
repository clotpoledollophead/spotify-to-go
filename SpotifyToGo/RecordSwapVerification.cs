using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpotifyToGo;

public partial class MainWindow
{
    // Explicit animation check uses demo records and never controls Spotify.
    internal async Task<string> CheckRecordSwapAsync()
    {
        await Task.Delay(100);
        var animationSettings = settings.Clone();
        animationSettings.AnimationsEnabled = true;
        ApplyAppearance(animationSettings, false);
        var checks = new List<string>();
        void Check(string name, bool passed)
        {
            if (!passed) throw new InvalidOperationException(name);
            checks.Add(name);
        }
        static BitmapSource Cover(byte r, byte g, byte b) => BitmapSource.Create(1, 1, 96, 96,
            PixelFormats.Bgra32, null, new byte[] { b, g, r, 255 }, 4);
        async Task SettleAsync()
        {
            for (var i = 0; i < 200 && recordSwapping; i++) await Task.Delay(25);
            Check("Record swap completes without hanging", !recordSwapping);
            await Task.Delay(StylusMoveMilliseconds + 80);
        }
        var first = Cover(200, 80, 100);
        var second = Cover(80, 150, 210);
        var third = Cover(140, 90, 210);
        UpdateRecordArtwork("first", first, true);
        Check("Initial song loads without a swap", recordSwapCount == 0 && ReferenceEquals(ArtworkBrush.ImageSource, first));
        demoPlaying = true;
        UpdateRecordSpin(true);
        await Task.Delay(400);
        recordSwapTrace = new List<string>();
        var swapTiming = Stopwatch.StartNew();
        UpdateRecordArtwork("second", second, true);
        Check("Stylus lifts before old artwork is replaced", recordSwapping && !recordSpinning && recordSwapPhase == "Lifting stylus" && ReferenceEquals(ArtworkBrush.ImageSource, first));
        await Task.Delay(100);
        UpdateRecordArtwork("third", third, true);
        await SettleAsync();
        Check("Song switch settles in under one second", swapTiming.ElapsedMilliseconds < 1000);
        Check("Rapid skips load the latest cover in one swap", recordSwapCount == 1 && recordTrackKey == "third" && ReferenceEquals(ArtworkBrush.ImageSource, third));
        Check("Swap order is lift, slide out, slide in, finish", recordSwapTrace.SequenceEqual(new[] { "Lifting stylus", "Sliding out", "Sliding in", "Idle" }));
        Check("Playing ends with centered spinning record and lowered stylus", Math.Abs(RecordSlide.X) < 0.01 && recordSpinning && Math.Abs(StylusRotation.Angle) < 0.1);
        UpdateRecordArtwork("third", second, true);
        Check("Artwork refresh does not restart the animation", recordSwapCount == 1 && !recordSwapping && ReferenceEquals(ArtworkBrush.ImageSource, second));
        // Pausing during a swap must win over the state at the beginning.
        UpdateRecordArtwork("fourth", first, true);
        await Task.Delay(150);
        demoPlaying = false;
        UpdateRecordSpin(false);
        await SettleAsync();
        Check("Pausing mid-swap leaves the stylus parked and record stopped", !recordSpinning && Math.Abs(StylusRotation.Angle + 35) < 0.1 && recordTrackKey == "fourth");
        recordSwapTrace = null;
        return JsonSerializer.Serialize(new { Passed = checks.Count, Checks = checks }, new JsonSerializerOptions { WriteIndented = true });
    }
}
