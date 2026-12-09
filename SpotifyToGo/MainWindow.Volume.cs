using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace SpotifyToGo;

public partial class MainWindow
{
    private VolumeState volumeState = VolumeState.Missing();
    private bool volumeWorking, volumeQueued;
    private double? pendingVolumeLevel;
    private double pendingVolumeDelta;
    private bool? pendingVolumeMute;
    private bool volumeFeedbackRequested;
    private DateTimeOffset volumeFeedbackUntil;
    private string volumeFeedbackText = "";

    private void OnVolumeWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        var delta = Math.Clamp(e.Delta / 120d * 0.02, -1, 1);
        if (pendingVolumeLevel.HasValue) pendingVolumeLevel = Math.Clamp(pendingVolumeLevel.Value + delta, 0, 1);
        else pendingVolumeDelta = Math.Clamp(pendingVolumeDelta + delta, -1, 1);
        if (delta > 0) pendingVolumeMute = false;
        volumeFeedbackRequested = true;
        volumeQueued = true;
        _ = PumpVolumeAsync();
    }
    private void RequestVolumeLevel(double level)
    {
        if (!double.IsFinite(level)) return;
        pendingVolumeLevel = Math.Clamp(level, 0, 1);
        pendingVolumeDelta = 0;
        if (level > 0) pendingVolumeMute = false;
        volumeQueued = true;
        _ = PumpVolumeAsync();
    }
    private void RequestVolumeMute(bool muted)
    {
        pendingVolumeMute = muted;
        volumeQueued = true;
        _ = PumpVolumeAsync();
    }
    private void RefreshVolume()
    {
        if (disposed || demo || volumeWorking) return;
        volumeQueued = true;
        _ = PumpVolumeAsync();
    }
    private async Task PumpVolumeAsync()
    {
        if (volumeWorking || disposed) return;
        volumeWorking = true;
        try
        {
            while (volumeQueued && !disposed)
            {
                volumeQueued = false;
                var change = pendingVolumeLevel.HasValue || pendingVolumeDelta != 0 || pendingVolumeMute.HasValue
                    ? new VolumeChange(pendingVolumeLevel, pendingVolumeDelta, pendingVolumeMute) : null;
                pendingVolumeLevel = null;
                pendingVolumeDelta = 0;
                pendingVolumeMute = null;
                var state = await SpotifyVolume.QueryAsync(change);
                if (disposed) return;
                volumeState = state;
                if (!volumeQueued || !state.Available) appearanceWindow?.SetVolumeState(state);
                if (volumeFeedbackRequested)
                {
                    volumeFeedbackUntil = DateTimeOffset.UtcNow.AddSeconds(1.5);
                    volumeFeedbackText = state.Available ? "VOL " + state.Label : "NO AUDIO";
                    PlaybackState.Text = volumeFeedbackText;
                    PlaybackState.ToolTip = state.Message;
                    if (!volumeQueued) volumeFeedbackRequested = false;
                }
            }
        }
        finally { volumeWorking = false; }
    }
}
