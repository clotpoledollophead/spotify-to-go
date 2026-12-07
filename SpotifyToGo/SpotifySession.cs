using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Media;
using Windows.Storage.Streams;

namespace SpotifyToGo;

internal sealed class SpotifySession : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? session;
    private int revision;
    private int metadataRevision;
    private bool disposed;
    private bool connecting;
    public event Action? Changed;
    public string Title { get; private set; } = "Spotify to go";
    public string Artist { get; private set; } = "Play something in Spotify";
    public BitmapSource? Artwork { get; private set; }
    public string TrackKey { get; private set; } = "";
    public bool Connected => session != null;
    private bool confirmedPlaying;
    private bool? requestedPlaying;
    private DateTimeOffset requestExpires;
    public bool Playing => requestedPlaying ?? confirmedPlaying;
    internal bool ConfirmedPlaying => confirmedPlaying;
    private bool playbackReadInFlight;
    private bool playbackReadAgain;
    private Task playbackReadTask = Task.CompletedTask;
    private bool metadataReadInFlight;
    private bool metadataReadAgain;
    private bool metadataRefreshArtwork;
    private Task metadataReadTask = Task.CompletedTask;
    private DateTimeOffset nextMetadataPoll;
    private string? artworkRequestKey;
    public bool Failed { get; private set; }
    public bool CanPlayPause { get; private set; }
    public bool CanChangeMode { get; private set; }
    public string Mode { get; private set; } = "Off";
    public TimeSpan Start { get; private set; }
    public TimeSpan End { get; private set; }
    private TimeSpan position;
    private DateTimeOffset updated;
    private double rate = 1;
    public TimeSpan Position => PlaybackMath.Position(position, Start, End, updated, DateTimeOffset.UtcNow, Playing, rate);

    public async Task ConnectAsync()
    {
        if (disposed || manager != null || connecting) return;
        connecting = true;
        try
        {
            var requested = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (disposed) return;
            manager = requested;
            manager.SessionsChanged += OnSessionsChanged;
            manager.CurrentSessionChanged += OnCurrentChanged;
            Failed = false;
            SelectSession();
            await ReadPlaybackAsync();
        }
        catch (Exception e)
        {
            Failed = true;
            Artist = "Connection failed · right-click to retry";
            App.Log(e);
            Changed?.Invoke();
        }
        finally { connecting = false; }
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args) => Dispatch(() => SelectSession(true));
    private void OnCurrentChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) => Dispatch(() => SelectSession());
    private static void Dispatch(Action action) => System.Windows.Application.Current.Dispatcher.BeginInvoke(action);

    public void Refresh(bool reconnect = false)
    {
        if (disposed) return;
        if (manager == null) { _ = ConnectAsync(); return; }
        if (session == null || reconnect) SelectSession(reconnect);
        ReadPlayback();
    }

    public void PollPlayback()
    {
        if (disposed || session == null) return;
        ReadPlayback();
        if (DateTimeOffset.UtcNow >= nextMetadataPoll)
        {
            nextMetadataPoll = DateTimeOffset.UtcNow.AddMilliseconds(500);
            _ = ReadMetadataAsync();
        }
    }

    private void SelectSession(bool sessionsChanged = false)
    {
        if (manager == null || disposed) return;
        try
        {
            var candidates = manager.GetSessions().Where(s => PlaybackMath.IsSpotify(s.SourceAppUserModelId)).ToList();
            var next = candidates.FirstOrDefault(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                ?? candidates.FirstOrDefault();
            // Keep a stable subscription across WinRT wrapper instances. A session-list
            // change forces a rebind, including when Spotify restarts with the same ID.
            if (!sessionsChanged && session != null && next != null && session.SourceAppUserModelId == next.SourceAppUserModelId) return;
            if (ReferenceEquals(session, next)) return;
            Detach();
            session = next;
            revision++;
            Artwork = null;
            TrackKey = "";
            artworkRequestKey = null;
            confirmedPlaying = false;
            requestedPlaying = null;
            CanPlayPause = CanChangeMode = false;
            Mode = "Off";
            Start = End = position = TimeSpan.Zero;
            Title = "Spotify to go";
            Artist = "Play something in Spotify";
            if (session != null)
            {
                session.MediaPropertiesChanged += OnMediaChanged;
                session.PlaybackInfoChanged += OnPlaybackChanged;
                session.TimelinePropertiesChanged += OnTimelineChanged;
                ReadPlayback();
                _ = ReadMetadataAsync();
            }
            Changed?.Invoke();
        }
        catch (Exception e) { App.Log(e); }
    }

    private void OnMediaChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
        // WinRT can deliver an equivalent session through a different wrapper.
        // Always refresh the active session rather than dropping that notification.
        Dispatch(() => _ = ReadMetadataAsync(refreshArtwork: true));
    private void OnPlaybackChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) =>
        Dispatch(ReadPlayback);
    private void OnTimelineChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args) =>
        Dispatch(ReadPlayback);

    private void ReadPlayback() => _ = ReadPlaybackAsync();

    private Task ReadPlaybackAsync()
    {
        if (disposed || session == null) return Task.CompletedTask;
        playbackReadAgain = true;
        if (!playbackReadInFlight) playbackReadTask = ReadPlaybackLoopAsync();
        return playbackReadTask;
    }

    private sealed record PlaybackSnapshot(bool Playing, bool CanPlayPause, bool CanChangeMode,
        string Mode, double Rate, TimeSpan? Start, TimeSpan? End, TimeSpan? Position, DateTimeOffset? Updated);

    private async Task ReadPlaybackLoopAsync()
    {
        playbackReadInFlight = true;
        try
        {
            do
            {
                playbackReadAgain = false;
                var source = session;
                var expectedRevision = revision;
                if (source == null || disposed) break;
                try
                {
                    // These media-session COM reads can stall. Capture primitive
                    // values on a worker so input and animation stay responsive.
                    var snapshot = await Task.Run(() =>
                    {
                        var playback = source.GetPlaybackInfo();
                        if (playback == null) return null;
                        var controls = playback.Controls;
                        var playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline = null;
                        try { timeline = source.GetTimelineProperties(); }
                        catch (Exception error) { App.Log(error); }
                        return new PlaybackSnapshot(playing,
                            controls != null && (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled),
                            controls != null && controls.IsRepeatEnabled && controls.IsShuffleEnabled,
                            playback.AutoRepeatMode == MediaPlaybackAutoRepeatMode.Track ? "Song" : playback.IsShuffleActive == true ? "Shuffle" : playback.AutoRepeatMode == MediaPlaybackAutoRepeatMode.List ? "Playlist" : "Off",
                            playback.PlaybackRate ?? 1, timeline?.StartTime, timeline?.EndTime, timeline?.Position, timeline?.LastUpdatedTime);
                    });
                    if (disposed || expectedRevision != revision || snapshot == null) continue;
                    confirmedPlaying = snapshot.Playing;
                    if (requestedPlaying == confirmedPlaying || DateTimeOffset.UtcNow >= requestExpires) requestedPlaying = null;
                    CanPlayPause = snapshot.CanPlayPause;
                    CanChangeMode = snapshot.CanChangeMode;
                    Mode = snapshot.Mode;
                    rate = snapshot.Rate;
                    if ((!requestedPlaying.HasValue || requestedPlaying == snapshot.Playing) && snapshot.Start.HasValue && snapshot.End.HasValue && snapshot.Position.HasValue && snapshot.Updated.HasValue)
                    {
                        Start = snapshot.Start.Value;
                        End = snapshot.End.Value;
                        position = snapshot.Position.Value;
                        updated = snapshot.Updated.Value;
                    }
                    Changed?.Invoke();
                }
                catch (Exception error) { App.Log(error); }
            }
            while (playbackReadAgain && !disposed);
        }
        finally { playbackReadInFlight = false; }
    }

    public async Task<bool> TogglePlaybackAsync()
    {
        var source = session;
        if (source == null || !CanPlayPause) return false;
        var expectedRevision = revision;
        var target = !Playing;
        position = Position;
        updated = DateTimeOffset.UtcNow;
        requestedPlaying = target;
        requestExpires = DateTimeOffset.UtcNow.AddSeconds(2);
        Changed?.Invoke();
        try
        {
            var success = target ? await source.TryPlayAsync() : await source.TryPauseAsync();
            if (disposed || expectedRevision != revision) return false;
            if (!success) requestedPlaying = null;
            ReadPlayback();
            return success;
        }
        catch (Exception error)
        {
            if (!disposed && expectedRevision == revision) { requestedPlaying = null; Changed?.Invoke(); }
            App.Log(error);
            return false;
        }
    }

    public async Task<bool> CycleModeAsync()
    {
        var source = session;
        if (source == null || !CanChangeMode) return false;
        var expectedRevision = revision;
        var next = Mode switch { "Song" => "Playlist", "Playlist" => "Shuffle", _ => "Song" };
        try
        {
            // Set both properties explicitly so repeat-one never retains shuffle.
            var shuffleChanged = await source.TryChangeShuffleActiveAsync(next == "Shuffle");
            if (!shuffleChanged || disposed || expectedRevision != revision) { ReadPlayback(); return false; }
            var success = await source.TryChangeAutoRepeatModeAsync(next == "Song" ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.List);
            ReadPlayback();
            return success;
        }
        catch (Exception error) { App.Log(error); ReadPlayback(); return false; }
    }

    private Task ReadMetadataAsync(bool refreshArtwork = false)
    {
        if (disposed || session == null) return Task.CompletedTask;
        metadataReadAgain = true;
        metadataRefreshArtwork |= refreshArtwork;
        if (!metadataReadInFlight) metadataReadTask = ReadMetadataLoopAsync();
        return metadataReadTask;
    }

    private async Task ReadMetadataLoopAsync()
    {
        metadataReadInFlight = true;
        try
        {
            do
            {
                metadataReadAgain = false;
                var refreshArtwork = metadataRefreshArtwork;
                metadataRefreshArtwork = false;
                await ReadMetadataCoreAsync(refreshArtwork);
            }
            while (metadataReadAgain && !disposed);
        }
        finally { metadataReadInFlight = false; }
    }

    private async Task ReadMetadataCoreAsync(bool refreshArtwork)
    {
        var source = session;
        var expectedRevision = revision;
        if (source == null) return;
        try
        {
            var properties = await source.TryGetMediaPropertiesAsync();
            if (disposed || expectedRevision != revision) return;
            // Spotify may briefly publish empty metadata between songs. Do not
            // animate a placeholder record before the real song arrives.
            if (string.IsNullOrWhiteSpace(properties.Title)) return;
            var key = $"{properties.Title}\u001f{properties.Artist}\u001f{properties.AlbumTitle}";
            var trackChanged = key != TrackKey;
            if (!trackChanged && !refreshArtwork && (Artwork != null || artworkRequestKey == key)) return;
            Title = string.IsNullOrWhiteSpace(properties.Title) ? "Spotify" : properties.Title;
            Artist = string.IsNullOrWhiteSpace(properties.Artist) ? "Spotify" : properties.Artist;
            TrackKey = key;
            if (trackChanged)
            {
                metadataRevision++; // Invalidate the previous song's pending cover.
                artworkRequestKey = null;
                Artwork = null;
                Changed?.Invoke();
            }
            if (properties.Thumbnail == null) return;
            artworkRequestKey = key;
            _ = LoadArtworkAsync(properties.Thumbnail, expectedRevision, ++metadataRevision);
        }
        catch (Exception e) { App.Log(e); }
    }

    private async Task LoadArtworkAsync(IRandomAccessStreamReference thumbnail, int expectedRevision, int expectedMetadata)
    {
        try
        {
            // Artwork must not block reading the next song's title or identity.
            using var stream = await thumbnail.OpenReadAsync();
            // Bound allocations for artwork supplied by another process.
            if (stream.Size > 8 * 1024 * 1024) return;
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[(int)stream.Size];
            reader.ReadBytes(bytes);
            using var memory = new System.IO.MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 96;
            bitmap.StreamSource = memory;
            bitmap.EndInit();
            bitmap.Freeze();
            if (disposed || expectedRevision != revision || expectedMetadata != metadataRevision) return;
            Artwork = bitmap;
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            if (!disposed && expectedRevision == revision && expectedMetadata == metadataRevision) artworkRequestKey = null;
            App.Log(e);
        }
    }

    private void Detach()
    {
        if (session == null) return;
        session.MediaPropertiesChanged -= OnMediaChanged;
        session.PlaybackInfoChanged -= OnPlaybackChanged;
        session.TimelinePropertiesChanged -= OnTimelineChanged;
        session = null;
    }

    public void Dispose()
    {
        disposed = true;
        revision++;
        Detach();
        if (manager != null)
        {
            manager.SessionsChanged -= OnSessionsChanged;
            manager.CurrentSessionChanged -= OnCurrentChanged;
            manager = null;
        }
    }
}
