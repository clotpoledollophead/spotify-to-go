using System;

namespace SpotifyToGo;

internal sealed record PlayerActions(
    Action OpenSpotify,
    Action Reconnect,
    Func<bool> StartsWithWindows,
    Action<bool> SetStartsWithWindows,
    Action Quit);
