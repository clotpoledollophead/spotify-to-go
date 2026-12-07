using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpotifyToGo;

internal readonly record struct AlbumPalette(Color Background, Color Accent)
{
    public static AlbumPalette Default => new(Color.FromArgb(166, 218, 225, 231), Color.FromRgb(30, 108, 98));

    public static AlbumPalette FromArtwork(BitmapSource? artwork)
    {
        if (artwork == null || artwork.PixelWidth == 0 || artwork.PixelHeight == 0) return Default;
        // Sample a small thumbnail and group similar colors. This avoids muddy
        // whole-image averages and prevents tiny saturated details from winning.
        var scale = Math.Min(1, 40d / Math.Max(artwork.PixelWidth, artwork.PixelHeight));
        BitmapSource sample = scale < 1 ? new TransformedBitmap(artwork, new ScaleTransform(scale, scale)) : artwork;
        sample = new FormatConvertedBitmap(sample, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[sample.PixelWidth * sample.PixelHeight * 4];
        sample.CopyPixels(pixels, sample.PixelWidth * 4, 0);
        var weights = new double[512];
        var reds = new double[512];
        var greens = new double[512];
        var blues = new double[512];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 128) continue;
            var r = pixels[i + 2]; var g = pixels[i + 1]; var b = pixels[i];
            var max = Math.Max(r, Math.Max(g, b));
            var min = Math.Min(r, Math.Min(g, b));
            var saturation = max == 0 ? 0 : (max - min) / (double)max;
            var weight = (1 + 1.5 * saturation) * (max < 24 || min > 235 ? 0.2 : 1);
            var bin = (r >> 5) * 64 + (g >> 5) * 8 + (b >> 5);
            weights[bin] += weight;
            reds[bin] += r * weight;
            greens[bin] += g * weight;
            blues[bin] += b * weight;
        }
        var winner = 0;
        for (var i = 1; i < weights.Length; i++) if (weights[i] > weights[winner]) winner = i;
        if (weights[winner] == 0) return Default;
        var dominant = Color.FromRgb((byte)(reds[winner] / weights[winner]), (byte)(greens[winner] / weights[winner]), (byte)(blues[winner] / weights[winner]));
        // Lift the cover's hue into a pale tint rather than darkening it. Normalize
        // brightness first so dark covers can still produce a recognizable pastel.
        var brightest = Math.Max(1, (int)Math.Max(dominant.R, Math.Max(dominant.G, dominant.B)));
        byte Pastel(byte channel) => (byte)Math.Round(198 + channel / (double)brightest * 57);
        var background = Color.FromArgb(166, Pastel(dominant.R), Pastel(dominant.G), Pastel(dominant.B));
        // The progress ring can use a prominent colored detail even when the
        // overall cover is mostly neutral. Keep its hue, with more vivid chroma.
        var accentSource = dominant;
        var bestScore = 0d;
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] < weights[winner] * 0.08) continue;
            var color = Color.FromRgb((byte)(reds[i] / weights[i]), (byte)(greens[i] / weights[i]), (byte)(blues[i] / weights[i]));
            var high = Math.Max(color.R, Math.Max(color.G, color.B));
            var low = Math.Min(color.R, Math.Min(color.G, color.B));
            var saturation = high == 0 ? 0 : (high - low) / (double)high;
            var score = weights[i] * (0.15 + 3 * saturation);
            if (score > bestScore) { bestScore = score; accentSource = color; }
        }
        var accent = VividAccent(accentSource);
        return new(background, accent);
    }

    private static Color VividAccent(Color source)
    {
        var r = source.R / 255d; var g = source.G / 255d; var b = source.B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;
        if (delta < 0.025) return Color.FromRgb(73, 82, 95);
        var lightness = (max + min) / 2;
        var saturation = delta / (1 - Math.Abs(2 * lightness - 1));
        var hue = max == r ? ((g - b) / delta + 6) % 6 : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        // Fixed mid-dark lightness keeps the ring clear against pastel glass.
        var chroma = (1 - Math.Abs(2 * 0.39 - 1)) * Math.Clamp(0.45 + saturation * 0.4, 0.5, 0.85);
        var x = chroma * (1 - Math.Abs(hue % 2 - 1));
        var match = 0.39 - chroma / 2;
        var rgb = hue switch
        {
            < 1 => (chroma, x, 0d), < 2 => (x, chroma, 0d),
            < 3 => (0d, chroma, x), < 4 => (0d, x, chroma),
            < 5 => (x, 0d, chroma), _ => (chroma, 0d, x)
        };
        return Color.FromRgb((byte)Math.Round((rgb.Item1 + match) * 255),
            (byte)Math.Round((rgb.Item2 + match) * 255), (byte)Math.Round((rgb.Item3 + match) * 255));
    }
}
