using System;
using System.IO;
using System.Text.Json;

namespace SpotifyToGo;

internal sealed class Settings
{
    public string Anchor { get; set; } = "Right";
    public double Offset { get; set; }
    public double Width { get; set; } = 270;
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpotifyToGo");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
            if (settings.Anchor is not ("Left" or "Center" or "Right")) settings.Anchor = "Right";
            if (!double.IsFinite(settings.Offset)) settings.Offset = 0;
            settings.Width = double.IsFinite(settings.Width) ? Math.Clamp(settings.Width, 180, 460) : 270;
            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { App.Log(e); }
    }
}
