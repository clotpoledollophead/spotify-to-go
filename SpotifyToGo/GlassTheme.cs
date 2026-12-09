using System.Windows;
using System.Windows.Media;

namespace SpotifyToGo;

internal static class GlassTheme
{
    internal static void Apply(ResourceDictionary resources, AlbumPalette palette, string theme)
    {
        var dark = theme == "Dark";
        var tint = theme switch { "Dark" => Color.FromRgb(30, 35, 44), "Neutral" => Color.FromRgb(218, 225, 231), _ => palette.Background };
        Color Mix(Color a, Color b, double amount) => Color.FromRgb((byte)(a.R + (b.R - a.R) * amount), (byte)(a.G + (b.G - a.G) * amount), (byte)(a.B + (b.B - a.B) * amount));
        void Brush(string key, Color color) => resources[key] = new SolidColorBrush(color);
        Brush("GlassBase", Mix(tint, dark ? Colors.Black : Colors.White, dark ? 0.05 : 0.38));
        Brush("GlassCard", Mix(tint, Colors.White, dark ? 0.06 : 0.7));
        Brush("GlassText", dark ? Color.FromRgb(243, 246, 248) : Color.FromRgb(32, 41, 51));
        Brush("GlassMuted", dark ? Color.FromRgb(181, 194, 207) : Color.FromRgb(83, 101, 117));
        Brush("GlassLine", dark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(75, 255, 255, 255));
        Brush("GlassFrame", dark ? Color.FromRgb(137, 164, 187) : Mix(tint, Color.FromRgb(45, 76, 100), 0.6));
        Brush("GlassHover", dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(130, 255, 255, 255));
        Brush("GlassTrack", dark ? Color.FromRgb(78, 88, 103) : Mix(tint, Color.FromRgb(100, 120, 136), 0.28));
        var accent = dark ? Mix(palette.Accent, Colors.White, 0.55) : palette.Accent;
        Brush("GlassAccent", accent);
        Brush("GlassAccentText", dark ? Color.FromRgb(23, 30, 37) : Colors.White);
    }
}
