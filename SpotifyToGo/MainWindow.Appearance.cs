using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SpotifyToGo;

public partial class MainWindow
{
    private AppearanceWindow? appearanceWindow;
    private Settings? appearanceBeforePreview;

    private void ShowAppearance()
    {
        if (appearanceWindow != null) { appearanceWindow.Activate(); return; }
        appearanceBeforePreview = settings.Clone();
        appearanceWindow = new AppearanceWindow(settings, ApplyAppearance) { Owner = this };
        appearanceWindow.Closed += (_, _) => { appearanceWindow = null; appearanceBeforePreview = null; };
        appearanceWindow.Show();
    }

    private void ApplyAppearance(Settings draft, bool save)
    {
        if (disposed) return;
        draft.Normalize();
        // Appearance preview must not overwrite a position changed by dragging.
        settings.CopyAppearanceFrom(draft);
        Width = settings.Width;
        TrackTitle.FontSize = 11.5 * settings.TextScale;
        TrackArtist.FontSize = Elapsed.FontSize = 10 * settings.TextScale;
        PlaybackState.FontSize = 7 * settings.TextScale;
        if (recordClock.Controller != null) recordClock.Controller.SpeedRatio = 8 / settings.VinylSecondsPerTurn;
        if (!settings.AnimationsEnabled) FinishRecordSwapImmediately();
        ApplyPalette(AlbumPalette.FromArtwork(paletteArtwork));
        UpdateRecordSpin(RecordPlaybackActive, force: true);
        ContextMenu = BuildMenu();
        PositionWindow();
        if (save) settings.Save();
    }

    private void SavePreferences()
    {
        var persisted = settings.Clone();
        if (appearanceBeforePreview != null) persisted.CopyAppearanceFrom(appearanceBeforePreview);
        persisted.Save();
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
