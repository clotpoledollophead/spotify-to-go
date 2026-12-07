using System;

namespace SpotifyToGo;

internal static class PlaybackMath
{
    public static TimeSpan Position(TimeSpan position, TimeSpan start, TimeSpan end,
        DateTimeOffset updated, DateTimeOffset now, bool playing, double rate)
    {
        var seconds = position.TotalSeconds;
        if (playing && updated != default)
            seconds += Math.Max(0, (now - updated).TotalSeconds) * Math.Max(0, rate);
        return TimeSpan.FromSeconds(Math.Clamp(seconds, start.TotalSeconds, Math.Max(start.TotalSeconds, end.TotalSeconds)));
    }

    public static double Fraction(TimeSpan position, TimeSpan start, TimeSpan end) =>
        end <= start ? 0 : Math.Clamp((position - start).TotalSeconds / (end - start).TotalSeconds, 0, 1);

    public static string Format(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
        : $"{(int)Math.Max(0, time.TotalMinutes)}:{Math.Max(0, time.Seconds):00}";

    // Desktop and Microsoft Store Spotify publish different application IDs.
    // Match the app identity, never a title that a browser tab could imitate.
    public static bool IsSpotify(string id) =>
        id.Equals("Spotify.exe", StringComparison.OrdinalIgnoreCase) ||
        id.Equals("Spotify", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith("SpotifyAB.SpotifyMusic_", StringComparison.OrdinalIgnoreCase);
}
