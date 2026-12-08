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
    private bool ready;
    private bool committed;
    private bool positionChanged;

    internal AppearanceWindow(Settings settings, Action<Settings, bool> apply, Action<string, double>? applyPosition = null, PlayerActions? actions = null)
    {
        original = settings.Clone();
        this.apply = apply;
        this.applyPosition = applyPosition;
        this.actions = actions;
        InitializeComponent();
        Height = Math.Min(760, SystemParameters.WorkArea.Height - 24);
        SetControls(original);
        PlayerCard.Visibility = actions == null ? Visibility.Collapsed : Visibility.Visible;
        QuitPlayerButton.Visibility = actions == null ? Visibility.Collapsed : Visibility.Visible;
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
        PositionPicker.SelectedIndex = settings.Anchor switch { "Left" => 0, "Center" => 1, _ => 2 };
        OpacitySlider.Value = settings.BackgroundOpacity * 100;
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
        SpeedSlider.IsEnabled = AnimationsToggle.IsChecked == true;
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (!ready) return;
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
    internal void ApplyTheme(AlbumPalette palette, string theme) => GlassTheme.Apply(Resources, palette, theme);
    internal void SetConnectionStatus(string message) => ConnectionStatus.Text = message;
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
