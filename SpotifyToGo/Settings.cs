using System;
using System.IO;
using System.Text.Json;

namespace SpotifyToGo;

internal sealed class Settings
{
    public string Anchor { get; set; } = "Right";
    public double Offset { get; set; }
    public double Width { get; set; } = 270;
    public double BackgroundOpacity { get; set; } = 0.65;
    public double TextScale { get; set; } = 1;
    public double VinylSecondsPerTurn { get; set; } = 8;
    public bool AnimationsEnabled { get; set; } = true;
    public string Theme { get; set; } = "Album";
    public bool PositionLocked { get; set; }
    public bool ShowTrackButtons { get; set; }
    public bool ScrollTitles { get; set; } = true;
    public bool ShowRemainingTime { get; set; }
    public bool CheckUpdatesOnLaunch { get; set; } = true;
    public string MonitorDeviceName { get; set; } = "";
    public Settings Clone() => (Settings)MemberwiseClone();
    public void CopyAppearanceFrom(Settings other)
    {
        Width = other.Width;
        BackgroundOpacity = other.BackgroundOpacity;
        TextScale = other.TextScale;
        VinylSecondsPerTurn = other.VinylSecondsPerTurn;
        AnimationsEnabled = other.AnimationsEnabled;
        Theme = other.Theme;
        PositionLocked = other.PositionLocked;
        ShowTrackButtons = other.ShowTrackButtons;
        ScrollTitles = other.ScrollTitles;
        CheckUpdatesOnLaunch = other.CheckUpdatesOnLaunch;
        MonitorDeviceName = other.MonitorDeviceName;
        Normalize();
    }

    public void Normalize()
    {
        if (Anchor is not ("Left" or "Center" or "Right")) Anchor = "Right";
        if (!double.IsFinite(Offset)) Offset = 0;
        Width = FiniteRange(Width, ShowTrackButtons ? 230 : 180, 460, 270);
        MonitorDeviceName ??= "";
        BackgroundOpacity = FiniteRange(BackgroundOpacity, 0.35, 1, 0.65);
        TextScale = FiniteRange(TextScale, 0.9, 1.15, 1);
        VinylSecondsPerTurn = FiniteRange(VinylSecondsPerTurn, 3, 16, 8);
        if (Theme is not ("Album" or "Neutral" or "Dark")) Theme = "Album";
    }

    private static double FiniteRange(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpotifyToGo");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
            settings.Normalize();
            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        Normalize();
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { App.Log(e); }
    }
}
