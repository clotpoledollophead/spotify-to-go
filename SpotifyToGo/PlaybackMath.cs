using System;

namespace SpotifyToGo;

internal static class PlaybackMath
{
    public static string DisplayTime(TimeSpan position, TimeSpan start, TimeSpan end, bool remaining) =>
        end <= start ? "—:—" : remaining
            ? "−" + Format(TimeSpan.FromTicks(Math.Clamp((end - position).Ticks, 0, (end - start).Ticks)))
            : Format(TimeSpan.FromTicks(Math.Clamp((position - start).Ticks, 0, (end - start).Ticks)));
    public static TimeSpan SeekTarget(double fraction, TimeSpan start, TimeSpan end,
        TimeSpan minimum, TimeSpan maximum)
    {
        if (!double.IsFinite(fraction) || end <= start) return start;
        var low = Math.Clamp(minimum.Ticks, start.Ticks, end.Ticks);
        var high = Math.Clamp(maximum > minimum ? maximum.Ticks : end.Ticks, low, end.Ticks);
        var ticks = start.Ticks + Math.Clamp(fraction, 0, 1) * (end.Ticks - start.Ticks);
        return TimeSpan.FromTicks((long)Math.Clamp(ticks, low, high));
    }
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
