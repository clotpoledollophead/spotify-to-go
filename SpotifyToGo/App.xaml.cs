using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace SpotifyToGo;

public partial class App : System.Windows.Application
{
    private Mutex? instance;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--check-next-version"))
        {
            using var preview = new MainWindow(demo: true);
            MainWindow = preview;
            preview.Show();
            var outputIndex = Array.IndexOf(e.Args, "--output");
            var output = outputIndex >= 0 ? e.Args[outputIndex + 1] : Path.Combine(AppContext.BaseDirectory, "next-version.json");
            try { WriteResult(e.Args, await preview.CheckNextVersionAsync(output)); Shutdown(0); }
            catch (Exception error) { WriteResult(e.Args, error.ToString()); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--check-record-swap"))
        {
            using var preview = new MainWindow(demo: true);
            MainWindow = preview;
            preview.Show();
            try { WriteResult(e.Args, await preview.CheckRecordSwapAsync()); Shutdown(0); }
            catch (Exception error) { WriteResult(e.Args, error.ToString()); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--check-controls"))
        {
            try { WriteResult(e.Args, await LiveControlTests.RunAsync()); Shutdown(0); }
            catch (Exception error) { WriteResult(e.Args, error.ToString()); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--self-test") || e.Args.Contains("--core-tests"))
        {
            try { SelfTests.Run(e.Args); Shutdown(0); }
            catch (Exception error) { WriteResult(e.Args, error.ToString()); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--diagnose"))
        {
            try
            {
                var manager = await global::Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                var sessions = manager.GetSessions().Select(s =>
                {
                    var playback = s.GetPlaybackInfo();
                    return new { App = s.SourceAppUserModelId, Spotify = PlaybackMath.IsSpotify(s.SourceAppUserModelId), State = playback.PlaybackStatus.ToString(), RepeatMode = playback.AutoRepeatMode?.ToString(), CanRepeat = playback.Controls.IsRepeatEnabled, CanSeek = playback.Controls.IsPlaybackPositionEnabled, CanPlay = playback.Controls.IsPlayEnabled, CanPause = playback.Controls.IsPauseEnabled };
                });
                WriteResult(e.Args, System.Text.Json.JsonSerializer.Serialize(sessions, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                Shutdown(0);
            }
            catch (Exception error) { WriteResult(e.Args, error.ToString()); Shutdown(1); }
            return;
        }
        instance = new Mutex(true, @"Local\SpotifyToGo.Desktop", out var firstInstance);
        if (!firstInstance) { Shutdown(); return; }
        DispatcherUnhandledException += (_, args) =>
        {
            Log(args.Exception);
            // Persist the failure and stop instead of continuing in a corrupt state.
            System.Windows.MessageBox.Show("Spotify to go encountered a problem. Restart it to reconnect.\n\nDetails: " + Settings.Folder + "\\app.log", "Spotify to go");
        };
        MainWindow = new MainWindow(e.Args.Contains("--demo"));
        MainWindow.Show();
        var verifyIndex = Array.IndexOf(e.Args, "--verify");
        if (verifyIndex >= 0 && verifyIndex + 1 < e.Args.Length)
        {
            try { await ((MainWindow)MainWindow).VerifyAsync(e.Args[verifyIndex + 1]); }
            catch (Exception error) { Log(error); }
        }
    }

    internal static void WriteResult(string[] args, string text)
    {
        var index = Array.IndexOf(args, "--output");
        var path = index >= 0 && index + 1 < args.Length ? args[index + 1] : Path.Combine(AppContext.BaseDirectory, "diagnostics.json");
        File.WriteAllText(path, text);
    }

    internal static void Log(Exception error)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            var path = Path.Combine(Settings.Folder, "app.log");
            if (File.Exists(path) && new FileInfo(path).Length > 1024 * 1024) File.Delete(path);
            File.AppendAllText(path, $"{DateTimeOffset.Now:O} {error}\n");
        }
        catch (Exception) { /* Logging must not bring down the player. */ }
    }

    internal static void OpenSpotify()
    {
        try { Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); }
        catch (Exception e) { Log(e); }
    }

    internal static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            using var stream = GetResourceStream(new Uri("pack://application:,,,/SpotifyToGo;component/Assets/App.ico")).Stream;
            using var icon = new System.Drawing.Icon(stream, 32, 32);
            return (System.Drawing.Icon)icon.Clone();
        }
        catch (Exception error)
        {
            Log(error);
            return (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        (MainWindow as MainWindow)?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
