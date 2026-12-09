using System;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace SpotifyToGo;

internal sealed record UpdateResult(string Message, Uri? Download = null);

internal static class UpdateChecker
{
    internal const string Repository = "clotpoledollophead/spotify-to-go";
    internal static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version!;
    private static readonly HttpClient Client = CreateClient();
    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SpotifyToGo/" + Current.ToString(3));
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
    internal static UpdateResult Parse(string json, Version current)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean() ||
            root.TryGetProperty("prerelease", out var prerelease) && prerelease.GetBoolean())
            throw new FormatException("Expected a stable release.");
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) throw new FormatException("Invalid release version.");
        var installed = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
        var available = new Version(version.Major, version.Minor, Math.Max(0, version.Build));
        if (available <= installed) return new($"You're up to date · v{installed}");
        // Only open our repository's release page, never arbitrary URLs from a response.
        return new($"Version {available} is available", new Uri($"https://github.com/{Repository}/releases/latest"));
    }
    internal static async Task<UpdateResult> CheckAsync(HttpClient? client = null)
    {
        try { return Parse(await (client ?? Client).GetStringAsync($"https://api.github.com/repos/{Repository}/releases/latest"), Current); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException or FormatException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
        { return new("Couldn't check for updates. Try again later."); }
    }
}
