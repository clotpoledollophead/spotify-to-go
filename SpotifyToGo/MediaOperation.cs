using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;

namespace SpotifyToGo;

internal static class MediaOperation
{
    // Timed-out COM reads can finish late. Limit orphaned workers instead of
    // creating a new blocked thread on every recovery attempt.
    private static readonly SemaphoreSlim Workers = new(2, 2);

    public static async Task<T> ReadAsync<T>(Func<T> read, TimeSpan timeout)
    {
        if (!await Workers.WaitAsync(timeout)) throw new TimeoutException("Windows media reads are still busy.");
        var work = Task.Run(() =>
        {
            try { return read(); }
            finally { Workers.Release(); }
        });
        return await work.WaitAsync(timeout);
    }

    public static async Task<T> AwaitAsync<T>(IAsyncOperation<T> operation, TimeSpan timeout)
    {
        using var deadline = new CancellationTokenSource(timeout);
        try { return await operation.AsTask(deadline.Token); }
        catch (OperationCanceledException error) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException("Windows media operation timed out.", error);
        }
    }
}
