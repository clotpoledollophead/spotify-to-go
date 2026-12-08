using System;
using System.Windows;

namespace SpotifyToGo;

public partial class AppearanceWindow : Window
{
    private readonly Settings original;
    private readonly Action<Settings, bool> apply;
    private bool ready;
    private bool committed;

    internal AppearanceWindow(Settings settings, Action<Settings, bool> apply)
    {
        original = settings.Clone();
        this.apply = apply;
        InitializeComponent();
        SetControls(original);
        ready = true;
        UpdateLabels();
        Closed += (_, _) => { if (!committed) apply(original.Clone(), false); };
    }

    private void SetControls(Settings settings)
    {
        var wasReady = ready;
        ready = false;
        ThemePicker.SelectedIndex = settings.Theme switch { "Neutral" => 1, "Dark" => 2, _ => 0 };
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
    private void OnReset(object sender, RoutedEventArgs e)
    {
        SetControls(new Settings());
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
