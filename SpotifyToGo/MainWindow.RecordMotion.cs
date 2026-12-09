using System;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SpotifyToGo;

public partial class MainWindow
{
    private int requestedRecordDirection = 1;
    private int recordSwapDirection = 1;
    private DateTimeOffset recordDirectionExpires;
    private double seekSpinOrigin, seekSpinAngle;

    private async Task SkipWithDirectionAsync(bool next)
    {
        await RunCommandAsync(async () =>
        {
            MarkRecordDirection(next);
            var accepted = await spotify.SkipAsync(next);
            if (!accepted) recordDirectionExpires = default;
            return accepted;
        });
    }
    private void MarkRecordDirection(bool next)
    {
        requestedRecordDirection = next ? 1 : -1;
        recordDirectionExpires = DateTimeOffset.UtcNow.AddSeconds(5);
    }
    private int TakeRecordDirection()
    {
        var direction = DateTimeOffset.UtcNow <= recordDirectionExpires ? requestedRecordDirection : 1;
        recordDirectionExpires = default;
        return direction;
    }
    private void FreezeSeekSpin()
    {
        var angle = SeekRotation.Angle;
        SeekRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        SeekRotation.Angle = angle;
    }
    private void StartSeekSpin(double fraction)
    {
        FreezeSeekSpin();
        seekSpinOrigin = fraction;
        seekSpinAngle = SeekRotation.Angle;
    }
    private void PreviewSeekSpin(double fraction)
    {
        if (!settings.AnimationsEnabled || !double.IsFinite(fraction)) return;
        var target = seekSpinAngle + (Math.Clamp(fraction, 0, 1) - seekSpinOrigin) * 720;
        var spin = new DoubleAnimation(SeekRotation.Angle, target, TimeSpan.FromMilliseconds(100));
        Timeline.SetDesiredFrameRate(spin, 30);
        SeekRotation.BeginAnimation(RotateTransform.AngleProperty, spin);
    }
}
