using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Diagnostics;
using Windows.Media;
using Windows.Media.Control;

namespace SpotifyToGo;

internal static class LiveControlTests
{
    // Explicit developer check. Restore Spotify's initial settings even on failure.
    internal static async Task<string> RunAsync()
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var source = manager.GetSessions().First(s => PlaybackMath.IsSpotify(s.SourceAppUserModelId));
        var original = source.GetPlaybackInfo();
        var wasPlaying = original.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var repeat = original.AutoRepeatMode;
        var shuffle = original.IsShuffleActive;
        var checks = new List<string>();
        using var spotify = new SpotifySession();
        await spotify.ConnectAsync();
        async Task ExpectAsync(string label, Func<bool> predicate)
        {
            for (var i = 0; i < 30; i++)
            {
                spotify.Refresh();
                if (predicate()) { checks.Add(label); return; }
                await Task.Delay(100);
            }
            throw new InvalidOperationException(label);
        }
        try
        {
            var feedback = Stopwatch.StartNew();
            var command = spotify.TogglePlaybackAsync();
            if (spotify.Playing == wasPlaying) throw new InvalidOperationException("Play/pause feedback waited for Spotify");
            feedback.Stop();
            checks.Add($"Play/pause feedback updates before waiting for Spotify ({feedback.ElapsedMilliseconds} ms)");
            if (!await command) throw new InvalidOperationException("Play/pause rejected");
            await ExpectAsync("Play/pause command changes confirmed Spotify state", () => spotify.ConfirmedPlaying != wasPlaying);
            if (!await spotify.TogglePlaybackAsync()) throw new InvalidOperationException("Play/pause restore rejected");
            await ExpectAsync("Second play/pause command restores confirmed playback", () => spotify.ConfirmedPlaying == wasPlaying);
            for (var i = 0; i < 3; i++)
            {
                var expected = spotify.Mode switch { "Song" => "Playlist", "Playlist" => "Shuffle", _ => "Song" };
                if (!await spotify.CycleModeAsync()) throw new InvalidOperationException("Mode change rejected");
                await ExpectAsync("Spotify confirms mode: " + expected, () => spotify.Mode == expected);
                var state = source.GetPlaybackInfo();
                if (expected == "Shuffle" && (state.IsShuffleActive != true || state.AutoRepeatMode != MediaPlaybackAutoRepeatMode.List))
                    throw new InvalidOperationException("Shuffle must also repeat the playlist");
                if (expected != "Shuffle" && state.IsShuffleActive == true)
                    throw new InvalidOperationException("Repeat modes must disable shuffle");
            }
        }
        finally
        {
            if (shuffle.HasValue && !await source.TryChangeShuffleActiveAsync(shuffle.Value)) throw new InvalidOperationException("Could not restore Spotify shuffle state");
            if (repeat.HasValue && !await source.TryChangeAutoRepeatModeAsync(repeat.Value)) throw new InvalidOperationException("Could not restore Spotify repeat state");
            // Restore explicitly even if the service's status report is delayed.
            var restored = wasPlaying ? await source.TryPlayAsync() : await source.TryPauseAsync();
            if (!restored) throw new InvalidOperationException("Could not restore Spotify playback state");
        }
        return JsonSerializer.Serialize(new { Passed = checks.Count, Checks = checks, RestoredOriginalSettings = true }, new JsonSerializerOptions { WriteIndented = true });
    }
}
