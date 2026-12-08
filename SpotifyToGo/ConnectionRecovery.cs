using System;

namespace SpotifyToGo;

// Deterministic retry policy; the clock is supplied by the caller for testing.
internal sealed class ConnectionRecovery
{
    public int ConsecutiveFailures { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset RetryAt { get; private set; }
    public bool NeedsReconnect => ConsecutiveFailures >= 3;
    public void Failure() => ConsecutiveFailures++;
    public bool CanRetry(DateTimeOffset now) => now >= RetryAt;
    public void Schedule(DateTimeOffset now)
    {
        Attempts++;
        RetryAt = now.AddSeconds(Math.Min(15, Math.Pow(2, Math.Min(Attempts - 1, 4))));
        ConsecutiveFailures = 0;
    }
    public void Succeeded()
    {
        ConsecutiveFailures = Attempts = 0;
        RetryAt = default;
    }
}
