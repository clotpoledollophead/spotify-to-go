using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SpotifyToGo;

public partial class MainWindow
{
    private AppearanceWindow? appearanceWindow;
    private Settings? appearanceBeforePreview;

    private void ShowAppearance()
    {
        if (appearanceWindow != null)
        {
            if (appearanceWindow.WindowState == System.Windows.WindowState.Minimized)
                appearanceWindow.WindowState = System.Windows.WindowState.Normal;
            appearanceWindow.Activate();
            return;
        }
        appearanceBeforePreview = settings.Clone();
        var actions = new PlayerActions(App.OpenSpotify, () => spotify.Refresh(true), StartsWithWindows,
            SetStartsWithWindows, () => System.Windows.Application.Current.Shutdown());
        appearanceWindow = new AppearanceWindow(settings, ApplyAppearance, ApplyPosition, actions,
            new UpdateActions(() => CheckUpdatesAsync(), OpenUpdateDownload),
            new VolumeActions(RequestVolumeLevel, RequestVolumeMute)) { Owner = this };
        appearanceWindow.ApplyTheme(AlbumPalette.FromArtwork(paletteArtwork), settings.Theme);
        appearanceWindow.SetConnectionStatus(spotify.ConnectionMessage);
        appearanceWindow.SetUpdateResult(updateResult);
        appearanceWindow.SetVolumeState(volumeState);
        appearanceWindow.Closed += (_, _) => { appearanceWindow = null; appearanceBeforePreview = null; };
        appearanceWindow.Show();
        RefreshVolume();
    }

    private void ApplyAppearance(Settings draft, bool save)
    {
        if (disposed) return;
        draft.Normalize();
        // Appearance preview must not overwrite a position changed by dragging.
        settings.CopyAppearanceFrom(draft);
        Width = settings.Width;
        PreviousButton.Visibility = NextButton.Visibility = settings.ShowTrackButtons ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (settings.PositionLocked && dragging) { dragging = false; ReleaseMouseCapture(); }
        TrackTitle.FontSize = 11.5 * settings.TextScale;
        TitleViewport.Height = TrackTitle.FontSize * 1.4;
        TrackArtist.FontSize = Elapsed.FontSize = 10 * settings.TextScale;
        PlaybackState.FontSize = 7 * settings.TextScale;
        if (recordClock.Controller != null) recordClock.Controller.SpeedRatio = 8 / settings.VinylSecondsPerTurn;
        if (!settings.AnimationsEnabled) { FinishRecordSwapImmediately(); FreezeSeekSpin(); }
        ApplyPalette(AlbumPalette.FromArtwork(paletteArtwork));
        UpdateRecordSpin(RecordPlaybackActive, force: true);
        PositionWindow();
        UpdateTitleScrolling(force: true);
        if (save) settings.Save();
    }

    private void SavePreferences()
    {
        var persisted = settings.Clone();
        if (appearanceBeforePreview != null) persisted.CopyAppearanceFrom(appearanceBeforePreview);
        if (appearanceBeforePreview != null && appearanceWindow?.PositionEdited == true)
        {
            persisted.Anchor = appearanceBeforePreview.Anchor;
            persisted.Offset = appearanceBeforePreview.Offset;
        }
        persisted.Save();
    }

    private void ApplyPosition(string anchor, double offset)
    {
        settings.Anchor = anchor;
        settings.Offset = offset;
        PositionWindow();
    }

    private void FinishRecordSwapImmediately()
    {
        if (!recordSwapping) return;
        recordSwapCancellation?.Cancel();
        recordSwapCancellation = null;
        recordSwapping = false;
        recordSwapPhase = "Idle";
        RecordSlide.BeginAnimation(TranslateTransform.XProperty, null);
        RecordSlide.X = 0;
        recordTrackKey = nextRecordTrackKey;
        ArtworkBrush.ImageSource = nextRecordArtwork;
    }
}
