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
    private bool selecting;
    private int selectingGeneration = -1;
    private readonly ConnectionRecovery recovery = new();
    private DateTimeOffset nextSelection;
    private DateTimeOffset nextStaleRecovery;
    public string ConnectionState { get; private set; } = "Connecting";
    public string ConnectionMessage { get; private set; } = "Connecting to Spotify…";
    public string LastCommandError { get; private set; } = "";
    public event Action<string>? Notice;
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
    public bool CanSeek { get; private set; }
    public bool CanPrevious { get; private set; }
    public bool CanNext { get; private set; }
    public string Mode { get; private set; } = "Off";
    public TimeSpan Start { get; private set; }
    public TimeSpan End { get; private set; }
    private TimeSpan position;
    private DateTimeOffset updated;
    private double rate = 1;
    private TimeSpan minimumSeek, maximumSeek;
    private TimeSpan? requestedPosition;
    private DateTimeOffset seekRequestedAt;
    public TimeSpan Position => requestedPosition.HasValue
        ? PlaybackMath.Position(requestedPosition.Value, Start, End, seekRequestedAt, DateTimeOffset.UtcNow, Playing, rate)
        : PlaybackMath.Position(position, Start, End, updated, DateTimeOffset.UtcNow, Playing, rate);

    public async Task ConnectAsync()
    {
        if (disposed || manager != null || connecting) return;
        if (!recovery.CanRetry(DateTimeOffset.UtcNow)) return;
        var generation = revision;
        connecting = true;
        ConnectionState = recovery.Attempts > 0 ? "Reconnecting" : "Connecting";
        ConnectionMessage = "Connecting to Spotify…";
        Changed?.Invoke();
        try
        {
            var requested = await MediaOperation.AwaitAsync(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), TimeSpan.FromSeconds(3));
            if (disposed || generation != revision) return;
            manager = requested;
            manager.SessionsChanged += OnSessionsChanged;
            manager.CurrentSessionChanged += OnCurrentChanged;
            Failed = false;
            await SelectSessionAsync();
            await ReadPlaybackAsync();
        }
        catch (Exception e)
        {
            if (!disposed && generation == revision) Recover(e, "Spotify connection interrupted. Retrying automatically.");
        }
        finally { if (generation == revision) connecting = false; }
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args) => Dispatch(() => _ = SelectSessionAsync(true));
    private void OnCurrentChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args) => Dispatch(() => _ = SelectSessionAsync());
    private static void Dispatch(Action action) => System.Windows.Application.Current.Dispatcher.BeginInvoke(action);

    public void Refresh(bool reconnect = false)
    {
        if (disposed) return;
        if (reconnect)
        {
            ResetConnection();
            recovery.Succeeded();
            _ = ConnectAsync();
            return;
        }
        if (manager == null) { _ = ConnectAsync(); return; }
        if (session == null) _ = SelectSessionAsync();
        ReadPlayback();
    }

    public void PollPlayback()
    {
        if (disposed) return;
        if (manager == null) { _ = ConnectAsync(); return; }
        if (session == null)
        {
            if (DateTimeOffset.UtcNow >= nextSelection) { nextSelection = DateTimeOffset.UtcNow.AddSeconds(2); _ = SelectSessionAsync(); }
            return;
        }
        if (DateTimeOffset.UtcNow >= nextSelection)
        {
            nextSelection = DateTimeOffset.UtcNow.AddSeconds(5);
            _ = SelectSessionAsync(); // Recover if a session-list notification was missed.
        }
        if (confirmedPlaying && End > Start && updated != default && requestedPosition == null &&
            DateTimeOffset.UtcNow >= nextStaleRecovery &&
            position.TotalSeconds + Math.Max(0, (DateTimeOffset.UtcNow - updated).TotalSeconds) * rate > End.TotalSeconds + 8)
        {
            nextStaleRecovery = DateTimeOffset.UtcNow.AddSeconds(15);
            Recover(new TimeoutException("Spotify's playing timeline stopped updating."), "Resyncing a stale Spotify session…");
            return;
        }
        ReadPlayback();
        if (DateTimeOffset.UtcNow >= nextMetadataPoll)
        {
            nextMetadataPoll = DateTimeOffset.UtcNow.AddMilliseconds(500);
            _ = ReadMetadataAsync();
        }
    }

    private async Task SelectSessionAsync(bool sessionsChanged = false)
    {
        if (manager == null || disposed || selecting) return;
        var currentManager = manager;
        var generation = revision;
        selecting = true;
        selectingGeneration = generation;
        try
        {
            var next = await MediaOperation.ReadAsync(() =>
            {
                var candidates = currentManager.GetSessions().Where(s => PlaybackMath.IsSpotify(s.SourceAppUserModelId)).ToList();
                return candidates.FirstOrDefault(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    ?? candidates.FirstOrDefault();
            }, TimeSpan.FromSeconds(2));
            if (disposed || generation != revision || !ReferenceEquals(currentManager, manager)) return;
            // Keep a stable subscription across WinRT wrapper instances. A session-list
            // change forces a rebind, including when Spotify restarts with the same ID.
            if (!sessionsChanged && session != null && next != null && session.SourceAppUserModelId == next.SourceAppUserModelId) return;
            if (ReferenceEquals(session, next) && !sessionsChanged)
            {
                if (session == null) SetWaiting();
                return;
            }
            Detach();
            session = next;
            connecting = false;
            revision++;
            playbackReadInFlight = metadataReadInFlight = false;
            playbackReadAgain = metadataReadAgain = false;
            Artwork = null;
            TrackKey = "";
            artworkRequestKey = null;
            confirmedPlaying = false;
            requestedPlaying = null;
            requestedPosition = null;
            CanPlayPause = CanChangeMode = CanSeek = CanPrevious = CanNext = false;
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
            else SetWaiting();
            Changed?.Invoke();
        }
        catch (Exception e) { if (!disposed && generation == revision) Recover(e, "Spotify session unavailable. Retrying automatically."); }
        finally { if (selectingGeneration == generation) selecting = false; }
    }

    private void SetWaiting()
    {
        ConnectionState = "Waiting";
        nextSelection = DateTimeOffset.UtcNow.AddSeconds(2);
        ConnectionMessage = "Open Spotify for Windows and play a song.";
        Failed = false;
        recovery.Succeeded();
        Changed?.Invoke();
    }

    private void ResetConnection()
    {
        position = Position;
        updated = DateTimeOffset.UtcNow;
        revision++;
        metadataRevision++;
        Detach();
        if (manager != null)
        {
            try { manager.SessionsChanged -= OnSessionsChanged; manager.CurrentSessionChanged -= OnCurrentChanged; }
            catch (Exception error) { App.Log(error); }
            manager = null;
        }
        connecting = selecting = playbackReadInFlight = metadataReadInFlight = false;
        selectingGeneration = -1;
        playbackReadAgain = metadataReadAgain = metadataRefreshArtwork = false;
        requestedPlaying = null;
        requestedPosition = null;
        confirmedPlaying = false;
        CanPlayPause = CanChangeMode = CanSeek = CanPrevious = CanNext = false;
    }

    private void Recover(Exception error, string message)
    {
        if (disposed) return;
        App.Log(error);
        ResetConnection();
        recovery.Schedule(DateTimeOffset.UtcNow);
        Failed = true;
        ConnectionState = "Reconnecting";
        ConnectionMessage = message;
        Changed?.Invoke();
    }

    private void ReadFailed(Exception error, int generation)
    {
        if (disposed || generation != revision) return;
        recovery.Failure();
        if (error is TimeoutException || recovery.NeedsReconnect) Recover(error, "Spotify stopped responding. Reconnecting…");
        else
        {
            App.Log(error);
            CanPlayPause = CanChangeMode = CanSeek = CanPrevious = CanNext = false;
            ConnectionState = "Syncing";
            ConnectionMessage = "Checking Spotify's connection…";
            Changed?.Invoke();
        }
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

    private sealed record PlaybackSnapshot(bool Playing, bool Closed, bool CanPlayPause, bool CanChangeMode, bool CanSeek, bool CanPrevious, bool CanNext,
        string Mode, double Rate, TimeSpan? Start, TimeSpan? End, TimeSpan? Position, DateTimeOffset? Updated,
        TimeSpan? MinimumSeek, TimeSpan? MaximumSeek);

    private async Task ReadPlaybackLoopAsync()
    {
        playbackReadInFlight = true;
        var readerGeneration = revision;
        var reads = 0;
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
                    var snapshot = await MediaOperation.ReadAsync(() =>
                    {
                        var playback = source.GetPlaybackInfo();
                        if (playback == null) return null;
                        var controls = playback.Controls;
                        var playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        GlobalSystemMediaTransportControlsSessionTimelineProperties? timeline = null;
                        try { timeline = source.GetTimelineProperties(); }
                        catch (Exception error) { App.Log(error); }
                        return new PlaybackSnapshot(playing,
                            playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed,
                            controls != null && (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled),
                            controls != null && controls.IsRepeatEnabled && controls.IsShuffleEnabled,
                            controls?.IsPlaybackPositionEnabled == true,
                            controls?.IsPreviousEnabled == true, controls?.IsNextEnabled == true,
                            playback.AutoRepeatMode == MediaPlaybackAutoRepeatMode.Track ? "Song" : playback.IsShuffleActive == true ? "Shuffle" : playback.AutoRepeatMode == MediaPlaybackAutoRepeatMode.List ? "Playlist" : "Off",
                            playback.PlaybackRate ?? 1, timeline?.StartTime, timeline?.EndTime, timeline?.Position, timeline?.LastUpdatedTime,
                            timeline?.MinSeekTime, timeline?.MaxSeekTime);
                    }, TimeSpan.FromSeconds(2));
                    if (disposed || expectedRevision != revision) break;
                    if (snapshot == null) throw new InvalidOperationException("Spotify returned no playback information.");
                    if (snapshot.Closed)
                    {
                        Recover(new InvalidOperationException("Spotify closed its media session."), "Waiting for Spotify to reopen…");
                        break;
                    }
                    recovery.Succeeded();
                    Failed = false;
                    ConnectionState = "Connected";
                    ConnectionMessage = "Connected to Spotify";
                    confirmedPlaying = snapshot.Playing;
                    if (requestedPlaying.HasValue && requestedPlaying != confirmedPlaying && DateTimeOffset.UtcNow >= requestExpires)
                    {
                        LastCommandError = "Spotify did not confirm playback. Resyncing…";
                        Notice?.Invoke(LastCommandError);
                        Recover(new TimeoutException(LastCommandError), LastCommandError);
                        break;
                    }
                    if (requestedPlaying == confirmedPlaying || DateTimeOffset.UtcNow >= requestExpires) requestedPlaying = null;
                    CanPlayPause = snapshot.CanPlayPause;
                    CanChangeMode = snapshot.CanChangeMode;
                    CanPrevious = snapshot.CanPrevious;
                    CanNext = snapshot.CanNext;
                    CanSeek = snapshot.CanSeek && snapshot.End > snapshot.Start;
                    Mode = snapshot.Mode;
                    rate = snapshot.Rate;
                    if ((!requestedPlaying.HasValue || requestedPlaying == snapshot.Playing) && snapshot.Start.HasValue && snapshot.End.HasValue && snapshot.Position.HasValue && snapshot.Updated.HasValue)
                    {
                        Start = snapshot.Start.Value;
                        End = snapshot.End.Value;
                        position = snapshot.Position.Value;
                        updated = snapshot.Updated.Value;
                        minimumSeek = snapshot.MinimumSeek ?? Start;
                        maximumSeek = snapshot.MaximumSeek ?? End;
                    }
                    if (requestedPosition.HasValue)
                    {
                        var actual = PlaybackMath.Position(position, Start, End, updated, DateTimeOffset.UtcNow, Playing, rate);
                        if (Math.Abs((actual - Position).TotalSeconds) < 1.5) requestedPosition = null;
                        else if (DateTimeOffset.UtcNow - seekRequestedAt > TimeSpan.FromSeconds(3))
                        {
                            requestedPosition = null;
                            LastCommandError = "Spotify did not confirm the seek. The position was restored.";
                            Notice?.Invoke(LastCommandError);
                        }
                    }
                    Changed?.Invoke();
                }
                catch (Exception error) { ReadFailed(error, expectedRevision); }
            }
            while (playbackReadAgain && !disposed && readerGeneration == revision && ++reads < 2);
        }
        finally { if (readerGeneration == revision) playbackReadInFlight = false; }
    }

    public async Task<bool> TogglePlaybackAsync()
    {
        var source = session;
        if (source == null || !CanPlayPause) return false;
        var expectedRevision = revision;
        LastCommandError = "";
        var target = !Playing;
        position = Position;
        updated = DateTimeOffset.UtcNow;
        requestedPlaying = target;
        requestExpires = DateTimeOffset.UtcNow.AddSeconds(2);
        Changed?.Invoke();
        try
        {
            var success = await MediaOperation.AwaitAsync(target ? source.TryPlayAsync() : source.TryPauseAsync(), TimeSpan.FromSeconds(3));
            if (disposed || expectedRevision != revision) return false;
            if (!success) { requestedPlaying = null; LastCommandError = "Spotify is not allowing that playback command right now."; Changed?.Invoke(); }
            ReadPlayback();
            return success;
        }
        catch (Exception error)
        {
            if (!disposed && expectedRevision == revision) { requestedPlaying = null; Changed?.Invoke(); }
            App.Log(error);
            LastCommandError = "Spotify did not respond to the playback command.";
            if (!disposed && expectedRevision == revision) Recover(error, "Reconnecting after a playback error…");
            return false;
        }
    }

    public async Task<bool> SeekAsync(double fraction, string expectedTrackKey)
    {
        var source = session;
        if (disposed || source == null || !CanSeek || expectedTrackKey != TrackKey || !double.IsFinite(fraction)) return false;
        var generation = revision;
        var target = PlaybackMath.SeekTarget(fraction, Start, End, minimumSeek, maximumSeek);
        LastCommandError = "";
        requestedPosition = target;
        seekRequestedAt = DateTimeOffset.UtcNow;
        Changed?.Invoke();
        try
        {
            var accepted = await MediaOperation.AwaitAsync(source.TryChangePlaybackPositionAsync(target.Ticks), TimeSpan.FromSeconds(3));
            if (disposed || generation != revision || expectedTrackKey != TrackKey) return false;
            if (!accepted)
            {
                requestedPosition = null;
                LastCommandError = "Spotify is not allowing seeking for this track.";
                Changed?.Invoke();
            }
            ReadPlayback();
            return accepted;
        }
        catch (Exception error)
        {
            if (!disposed && generation == revision)
            {
                requestedPosition = null;
                LastCommandError = "Spotify did not respond to the seek command.";
                ReadFailed(error, generation);
                Changed?.Invoke();
            }
            return false;
        }
    }

    public async Task<bool> SkipAsync(bool next)
    {
        var source = session;
        var generation = revision;
        if (disposed || source == null || !(next ? CanNext : CanPrevious)) return false;
        LastCommandError = "";
        try
        {
            var accepted = await MediaOperation.AwaitAsync(next ? source.TrySkipNextAsync() : source.TrySkipPreviousAsync(), TimeSpan.FromSeconds(3));
            if (disposed || generation != revision) return false;
            if (!accepted) LastCommandError = "Spotify did not accept the track change.";
            else _ = ReadMetadataAsync(refreshArtwork: true);
            ReadPlayback();
            return accepted;
        }
        catch (Exception error)
        {
            if (!disposed && generation == revision)
            {
                LastCommandError = "Spotify did not respond to the track change.";
                ReadFailed(error, generation);
            }
            return false;
        }
    }

    public async Task<bool> CycleModeAsync()
    {
        var source = session;
        if (source == null || !CanChangeMode) return false;
        LastCommandError = "";
        var expectedRevision = revision;
        var next = Mode switch { "Song" => "Playlist", "Playlist" => "Shuffle", _ => "Song" };
        try
        {
            // Set both properties explicitly so repeat-one never retains shuffle.
            var shuffleChanged = await MediaOperation.AwaitAsync(source.TryChangeShuffleActiveAsync(next == "Shuffle"), TimeSpan.FromSeconds(3));
            if (!shuffleChanged || disposed || expectedRevision != revision) { ReadPlayback(); return false; }
            var success = await MediaOperation.AwaitAsync(source.TryChangeAutoRepeatModeAsync(next == "Song" ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.List), TimeSpan.FromSeconds(3));
            ReadPlayback();
            return success;
        }
        catch (Exception error)
        {
            LastCommandError = "Spotify did not respond to the playback-mode command.";
            ReadFailed(error, expectedRevision);
            ReadPlayback();
            return false;
        }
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
        var readerGeneration = revision;
        var reads = 0;
        try
        {
            do
            {
                metadataReadAgain = false;
                var refreshArtwork = metadataRefreshArtwork;
                metadataRefreshArtwork = false;
                await ReadMetadataCoreAsync(refreshArtwork);
            }
            while (metadataReadAgain && !disposed && readerGeneration == revision && ++reads < 2);
        }
        finally { if (readerGeneration == revision) metadataReadInFlight = false; }
    }

    private async Task ReadMetadataCoreAsync(bool refreshArtwork)
    {
        var source = session;
        var expectedRevision = revision;
        if (source == null) return;
        try
        {
            var properties = await MediaOperation.AwaitAsync(source.TryGetMediaPropertiesAsync(), TimeSpan.FromSeconds(3));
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
                requestedPosition = null;
                CanSeek = false;
                metadataRevision++; // Invalidate the previous song's pending cover.
                artworkRequestKey = null;
                Artwork = null;
                Changed?.Invoke();
                ReadPlayback();
            }
            if (properties.Thumbnail == null) return;
            artworkRequestKey = key;
            _ = LoadArtworkAsync(properties.Thumbnail, expectedRevision, ++metadataRevision);
        }
        catch (Exception e) { ReadFailed(e, expectedRevision); }
    }

    private async Task LoadArtworkAsync(IRandomAccessStreamReference thumbnail, int expectedRevision, int expectedMetadata)
    {
        try
        {
            // Artwork must not block reading the next song's title or identity.
            using var stream = await MediaOperation.AwaitAsync(thumbnail.OpenReadAsync(), TimeSpan.FromSeconds(5));
            // Bound allocations for artwork supplied by another process.
            if (stream.Size > 8 * 1024 * 1024) return;
            using var reader = new DataReader(stream);
            await MediaOperation.AwaitAsync(reader.LoadAsync((uint)stream.Size), TimeSpan.FromSeconds(5));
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
        var oldSession = session;
        session = null;
        try
        {
            oldSession.MediaPropertiesChanged -= OnMediaChanged;
            oldSession.PlaybackInfoChanged -= OnPlaybackChanged;
            oldSession.TimelinePropertiesChanged -= OnTimelineChanged;
        }
        catch (Exception error) { App.Log(error); }
    }

    public void Dispose()
    {
        disposed = true;
        ResetConnection();
    }
}
