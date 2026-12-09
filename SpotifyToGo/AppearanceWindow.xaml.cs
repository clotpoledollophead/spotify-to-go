using System;
using System.Windows;
using System.Windows.Input;

namespace SpotifyToGo;

public partial class AppearanceWindow : Window
{
    private readonly Settings original;
    private readonly Action<Settings, bool> apply;
    private readonly Action<string, double>? applyPosition;
    private readonly PlayerActions? actions;
    private readonly UpdateActions? updates;
    private readonly VolumeActions? volume;
    private bool updatingVolume;
    private VolumeState volumeState = VolumeState.Missing();
    private Uri? updateDownload;
    private bool ready;
    private bool committed;
    private bool positionChanged;

    internal AppearanceWindow(Settings settings, Action<Settings, bool> apply, Action<string, double>? applyPosition = null, PlayerActions? actions = null, UpdateActions? updates = null, VolumeActions? volume = null)
    {
        original = settings.Clone();
        this.apply = apply;
        this.applyPosition = applyPosition;
        this.actions = actions;
        this.updates = updates;
        this.volume = volume;
        InitializeComponent();
        MonitorPicker.ItemsSource = Taskbars.Choices(original.MonitorDeviceName);
        Height = Math.Min(760, SystemParameters.WorkArea.Height - 24);
        SetControls(original);
        PlayerCard.Visibility = actions == null ? Visibility.Collapsed : Visibility.Visible;
        QuitPlayerButton.Visibility = actions == null ? Visibility.Collapsed : Visibility.Visible;
        UpdatesCard.Visibility = updates == null ? Visibility.Collapsed : Visibility.Visible;
        VolumeControls.Visibility = volume == null ? Visibility.Collapsed : Visibility.Visible;
        SetVolumeState(volumeState);
        StartupToggle.IsChecked = actions?.StartsWithWindows() == true;
        ready = true;
        UpdateLabels();
        Closed += (_, _) =>
        {
            if (committed) return;
            if (positionChanged) applyPosition?.Invoke(original.Anchor, original.Offset);
            apply(original.Clone(), false);
        };
    }

    private void SetControls(Settings settings)
    {
        var wasReady = ready;
        ready = false;
        ThemePicker.SelectedIndex = settings.Theme switch { "Neutral" => 1, "Dark" => 2, _ => 0 };
        foreach (MonitorChoice choice in MonitorPicker.Items)
            if (choice.DeviceName == settings.MonitorDeviceName) { MonitorPicker.SelectedItem = choice; break; }
        LockPositionToggle.IsChecked = settings.PositionLocked;
        TrackButtonsToggle.IsChecked = settings.ShowTrackButtons;
        ScrollTitlesToggle.IsChecked = settings.ScrollTitles;
        UpdateOnLaunchToggle.IsChecked = settings.CheckUpdatesOnLaunch;
        PositionPicker.SelectedIndex = settings.Anchor switch { "Left" => 0, "Center" => 1, _ => 2 };
        OpacitySlider.Value = settings.BackgroundOpacity * 100;
        WidthSlider.Minimum = settings.ShowTrackButtons ? 230 : 180;
        WidthSlider.Value = settings.Width;
        TextSizeSlider.Value = settings.TextScale * 100;
        SpeedSlider.Value = settings.VinylSecondsPerTurn;
        AnimationsToggle.IsChecked = settings.AnimationsEnabled;
        ready = wasReady;
    }

    private Settings ReadControls()
    {
        var draft = original.Clone();
        draft.Theme = ThemePicker.SelectedIndex switch { 1 => "Neutral", 2 => "Dark", _ => "Album" };
        draft.MonitorDeviceName = (MonitorPicker.SelectedItem as MonitorChoice)?.DeviceName ?? original.MonitorDeviceName;
        draft.PositionLocked = LockPositionToggle.IsChecked == true;
        draft.ShowTrackButtons = TrackButtonsToggle.IsChecked == true;
        draft.ScrollTitles = ScrollTitlesToggle.IsChecked == true;
        draft.CheckUpdatesOnLaunch = UpdateOnLaunchToggle.IsChecked == true;
        draft.BackgroundOpacity = OpacitySlider.Value / 100;
        draft.Width = WidthSlider.Value;
        draft.TextScale = TextSizeSlider.Value / 100;
        draft.VinylSecondsPerTurn = SpeedSlider.Value;
        draft.AnimationsEnabled = AnimationsToggle.IsChecked == true;
        draft.Normalize();
        return draft;
    }

    private void UpdateLabels()
    {
        OpacityLabel.Text = $"{OpacitySlider.Value:0}%";
        WidthLabel.Text = $"{WidthSlider.Value:0} px";
        TextSizeLabel.Text = $"{TextSizeSlider.Value:0}%";
        SpeedLabel.Text = $"{SpeedSlider.Value:0} s / turn";
        PositionHint.Text = LockPositionToggle.IsChecked == true ? "Unlock to drag" : "Drag to fine-tune";
        SpeedSlider.IsEnabled = AnimationsToggle.IsChecked == true;
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        ready = false;
        WidthSlider.Minimum = TrackButtonsToggle.IsChecked == true ? 230 : 180;
        ready = true;
        UpdateLabels();
        apply(ReadControls(), false);
    }
    private void OnPositionChanged(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
        positionChanged = true;
        applyPosition?.Invoke(PositionPicker.SelectedIndex switch { 0 => "Left", 1 => "Center", _ => "Right" }, 0);
        OnChanged(sender, e);
    }
    internal bool PositionEdited => positionChanged;
    internal void RefreshMonitors()
    {
        var selected = (MonitorPicker.SelectedItem as MonitorChoice)?.DeviceName ?? original.MonitorDeviceName;
        var wasReady = ready;
        ready = false;
        MonitorPicker.ItemsSource = Taskbars.Choices(selected);
        foreach (MonitorChoice choice in MonitorPicker.Items)
            if (choice.DeviceName == selected) { MonitorPicker.SelectedItem = choice; break; }
        ready = wasReady;
    }
    internal void ApplyTheme(AlbumPalette palette, string theme) => GlassTheme.Apply(Resources, palette, theme);
    internal void SetConnectionStatus(string message) => ConnectionStatus.Text = message;
    internal void SetVolumeState(VolumeState state)
    {
        volumeState = state;
        updatingVolume = true;
        try
        {
            VolumeSlider.IsEnabled = MuteSpotifyButton.IsEnabled = state.Available;
            if (!VolumeSlider.IsMouseCaptureWithin) VolumeSlider.Value = state.Level * 100;
            VolumeLabel.Text = state.Available ? state.Label : "Unavailable";
            MuteSpotifyButton.Content = state.Muted ? "Unmute" : "Mute";
            VolumeStatus.Text = state.Available ? "Scroll over the widget to adjust Spotify's Windows mixer level." : state.Message;
        }
        finally { updatingVolume = false; }
    }
    private void OnVolumeChanged(object sender, RoutedEventArgs e)
    {
        if (!ready || updatingVolume || !volumeState.Available) return;
        VolumeLabel.Text = $"{VolumeSlider.Value:0}%";
        volume?.SetLevel(VolumeSlider.Value / 100);
    }
    private void OnMuteSpotify(object sender, RoutedEventArgs e)
    {
        if (volumeState.Available) volume?.SetMuted(!volumeState.Muted);
    }
    internal void SetMonitorStatus(string message) => MonitorStatus.Text = message;
    internal void SetUpdateResult(UpdateResult result)
    {
        UpdateStatus.Text = result.Message;
        updateDownload = result.Download;
        DownloadUpdateButton.Visibility = updateDownload == null ? Visibility.Collapsed : Visibility.Visible;
    }
    private async void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        if (updates == null) return;
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Text = "Checking GitHub releases...";
        try { SetUpdateResult(await updates.Check()); }
        finally { CheckUpdatesButton.IsEnabled = true; }
    }
    private void OnDownloadUpdate(object sender, RoutedEventArgs e)
    {
        if (updateDownload != null) updates?.OpenDownload(updateDownload);
    }
    private void OnOpenSpotify(object sender, RoutedEventArgs e) => actions?.OpenSpotify();
    private void OnReconnect(object sender, RoutedEventArgs e)
    {
        SetConnectionStatus("Reconnecting to Spotify...");
        actions?.Reconnect();
    }
    private void OnQuit(object sender, RoutedEventArgs e) => actions?.Quit();
    private void OnStartupChanged(object sender, RoutedEventArgs e)
    {
        if (!ready || actions == null) return;
        try { actions.SetStartsWithWindows(StartupToggle.IsChecked == true); }
        catch (Exception error)
        {
            App.Log(error);
            ready = false;
            try { StartupToggle.IsChecked = actions.StartsWithWindows(); }
            finally { ready = true; }
            SetConnectionStatus("Couldn't change startup. Please try again.");
        }
    }
    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
    private void OnReset(object sender, RoutedEventArgs e)
    {
        SetControls(new Settings());
        positionChanged = true;
        applyPosition?.Invoke("Right", 0);
        UpdateLabels();
        apply(ReadControls(), false);
    }
    private void OnSave(object sender, RoutedEventArgs e)
    {
        apply(ReadControls(), true);
        committed = true;
        Close();
    }
    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
