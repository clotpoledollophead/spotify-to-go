using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SpotifyToGo;

public partial class MainWindow
{
    private double? timePreviewFraction;
    private string titleAnimationKey = "";
    private UpdateResult updateResult = new($"v{UpdateChecker.Current.ToString(3)} · Not checked yet");
    private Task<UpdateResult>? updateRequest;

    private void RenderTime(TimeSpan position)
    {
        Elapsed.Text = PlaybackMath.DisplayTime(position, spotify.Start, spotify.End, settings.ShowRemainingTime);
        TimeButton.ToolTip = settings.ShowRemainingTime ? "Time left · click for elapsed time" : "Elapsed time · click for time left";
        System.Windows.Automation.AutomationProperties.SetName(TimeButton, TimeButton.ToolTip + ": " + Elapsed.Text);
    }
    private void OnToggleTime(object sender, RoutedEventArgs e)
    {
        ToggleTimeDisplay(save: true);
        e.Handled = true;
    }
    private void ToggleTimeDisplay(bool save)
    {
        settings.ShowRemainingTime = !settings.ShowRemainingTime;
        if (save) SavePreferences();
        RenderTime(timePreviewFraction.HasValue
            ? spotify.Start + TimeSpan.FromSeconds(timePreviewFraction.Value * (spotify.End - spotify.Start).TotalSeconds)
            : spotify.Position);
    }
    private async void OnPrevious(object sender, RoutedEventArgs e) => await RunCommandAsync(() => spotify.SkipAsync(false));
    private async void OnNext(object sender, RoutedEventArgs e) => await RunCommandAsync(() => spotify.SkipAsync(true));

    private void OnTitleHover(object sender, System.Windows.Input.MouseEventArgs e) => UpdateTitleScrolling(force: true);
    private void OnTitleSizeChanged(object sender, SizeChangedEventArgs e) => UpdateTitleScrolling(force: true);
    private void UpdateTitleScrolling(bool force = false, bool? hoverForVerification = null)
    {
        if (disposed) return;
        var hovered = hoverForVerification ?? TitleViewport.IsMouseOver;
        var key = $"{TrackTitle.Text}|{TitleViewport.ActualWidth}|{TrackTitle.FontSize}|{hovered}|{settings.ScrollTitles}|{settings.AnimationsEnabled}";
        if (!force && key == titleAnimationKey) return;
        titleAnimationKey = key;
        TitleTranslation.BeginAnimation(TranslateTransform.XProperty, null);
        TitleTranslation.X = 0;
        TrackTitle.ToolTip = TrackTitle.Text;
        var text = new FormattedText(TrackTitle.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(TrackTitle.FontFamily, TrackTitle.FontStyle, TrackTitle.FontWeight, TrackTitle.FontStretch),
            TrackTitle.FontSize, TrackTitle.Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        TrackTitle.Width = Math.Ceiling(text.WidthIncludingTrailingWhitespace) + 2;
        var distance = Math.Max(0, TrackTitle.Width - TitleViewport.ActualWidth);
        if (!settings.ScrollTitles || !settings.AnimationsEnabled || !hovered || distance < 2 || TitleViewport.ActualWidth < 1) return;
        var travel = distance / 28;
        var animation = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1 + travel))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.2 + travel))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.2 + 2 * travel))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(3.2 + 2 * travel))));
        Timeline.SetDesiredFrameRate(animation, 30);
        TitleTranslation.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    private async Task<UpdateResult> CheckUpdatesAsync(bool notify = false)
    {
        if (updateRequest != null) return await updateRequest;
        updateRequest = UpdateChecker.CheckAsync();
        try
        {
            updateResult = await updateRequest;
            if (!disposed)
            {
                appearanceWindow?.SetUpdateResult(updateResult);
                if (notify && updateResult.Download != null) OnSessionNotice(updateResult.Message + ". Right-click the widget to download it.");
            }
            return updateResult;
        }
        finally { updateRequest = null; }
    }
    private void OpenUpdateDownload(Uri uri)
    {
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception error) { App.Log(error); OnSessionNotice("Couldn't open your browser. Visit the project's GitHub releases page."); }
    }
}
