# Spotify to go

A small native Windows player strip that shows Spotify's current song, artist, album art, elapsed time, playback state, and live progress directly over your taskbar, with visible play/pause and playback-mode buttons.

Progress wraps clockwise around the capsule, starting at the top center. Its stroke picks a prominent color from the album art and enriches that hue for visibility against the pastel glass. The remaining-duration track uses a faint version of the same color; monochrome covers use slate.

Album artwork appears on the label of a miniature vinyl record with grooves and a center spindle. It spins during playback and holds its angle while paused.

A small stylus arm swings onto the record when playback starts and lifts into its parked position when paused. Its needle tip follows the album accent color.

Play/pause clicks update the button and record immediately, then reconcile with Spotify's reported state. Media-state reads run off the UI thread with a 250 ms polling fallback. Song metadata has a 500 ms fallback in addition to notifications; cover downloads do not block detecting the next song, and unchanged artwork is reused. Normal stylus movement takes 100 ms; a complete record swap takes about half a second after new metadata arrives.

On a song change, the stylus lifts, the old record slides out, the new record slides in, and playback resumes visually with the stylus lowered. If playback is paused, the stylus stays parked. Rapid skips resolve to the latest song, and artwork updates alone do not replay the swap.

The player has an iPhone-inspired glass capsule with a soft pastel tint from the current album artwork, luminous edges, and a reflection that follows the pointer. Per-pixel transparency keeps everything outside the capsule completely clear, without a rectangular Windows backdrop. The tint is roughly 65% opaque; text and artwork stay opaque. This is a translucent glass-style finish rather than native background blur. The progress accent also follows the cover; a neutral tint is used when artwork is unavailable.

## Run

### Download

Get the [latest release](https://github.com/clotpoledollophead/spotify-to-go/releases/latest):

- [Windows installer](https://github.com/clotpoledollophead/spotify-to-go/releases/latest/download/SpotifyToGo-1.0.0-Setup-x64.exe)
- [Portable ZIP](https://github.com/clotpoledollophead/spotify-to-go/releases/latest/download/SpotifyToGo-1.0.0-Portable-x64.zip)

The installer is recommended for friends who want a Start-menu shortcut and a normal uninstall option. The portable version can be extracted and run directly.

For sharing with friends, use the files in `artifacts\releases`:

- `SpotifyToGo-1.0.0-Setup-x64.exe`: normal per-user Windows installer with a Start-menu shortcut, optional desktop shortcut, and uninstaller. No administrator account is needed.
- `SpotifyToGo-1.0.0-Portable-x64.zip`: unzip into a permanent folder and open `SpotifyToGo.exe`.
- `SpotifyToGo-1.0.0-SHA256.txt`: checksums for checking downloaded files.

Both packages include the runtime, a friend-facing guide, and third-party notices. They exclude personal settings, logs, source code, and debug symbols. The release is unsigned; Windows may show a publisher or download-reputation warning. These files are ready to send or upload to a file host; no public download URL is created automatically.

Open `artifacts\app\SpotifyToGo.exe`. The published x64 executable includes its .NET runtime; there is nothing else to install. Open Spotify for Windows and play a track. The strip automatically connects to Spotify's Windows media session without a Spotify login, developer account, API key, or Premium requirement.

- **Move:** drag the strip horizontally to a free part of your taskbar.
- **Play/pause:** click the play or pause button beside the elapsed time.
- **Playback mode:** click the mode button to cycle through **repeat this song → repeat playlist → shuffle playlist**. Shuffle also enables playlist repeat. The button reflects changes made in Spotify, and its tooltip describes the current and next modes.
- **Options:** right-click the strip to choose left/center/right placement, change its width, reconnect, or quit.
- **Start automatically:** enable **Start with Windows** in that menu. This is off by default. Keep the executable in a stable location before enabling it.
- **Tray icon:** double-click to open Spotify; right-click for player options or to quit. Windows may put the icon under its hidden-icons arrow.

## Taskbar behavior and limits

This is a separate, non-activating window positioned **over the primary horizontal taskbar**. It does not inject code into Explorer, register a legacy deskband, or reserve space among taskbar buttons. It may cover pinned apps on a crowded taskbar; drag it to an empty area or choose the narrower width. It follows taskbar geometry and display scaling, reconnects when Spotify opens or restarts, and hides while a fullscreen app covers that monitor or the taskbar auto-hides. Vertical taskbars are not supported; the tray menu remains available.

The widget opts out of Windows Peek fading, so hovering other taskbar thumbnails or desktop previews does not fade it away. This applies only to the widget and does not change Windows' preview settings.

Spotify must publish a Windows media session. If the strip says “Play something in Spotify,” start playback in the Windows app. Browser Spotify sessions are deliberately excluded. If it says “Connection failed,” right-click and choose **Reconnect**. Timing and artwork are supplied by Spotify; missing duration is displayed as an empty progress bar and `–:––`. While playing, progress is interpolated from Spotify's timestamp and corrected by media-session updates. Paused progress stays fixed.

## Build and verify

Requires Windows 10 1809 or later / Windows 11 and the .NET 10 SDK. The application targets x64 when published.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Publish
```

The build script uses `.tools\dotnet\dotnet.exe` when available, otherwise your installed SDK. The execution-policy flag applies only to that PowerShell process.

To rebuild the shareable packages, install the official Inno Setup compiler and run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\package.ps1 -InnoCompiler .\.tools\inno\ISCC.exe
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test-package.ps1
```

Packaging publishes into a separate staging directory, so building downloads does not replace the running development copy. `test-package.ps1` verifies the ZIP manifest, runs the extracted and installed apps, and tests install/uninstall in a fresh workspace subfolder. It temporarily restarts a running development copy. It refuses to overwrite an already installed copy. Installer definitions and the bundled getting-started guide live in `packaging`.

`test.ps1` checks progress interpolation, pause behavior, timeline bounds, Spotify identity filtering, taskbar placement and fullscreen detection, and renders a high-DPI preview. Results and the preview go to `artifacts\verification`. These checks do not change Spotify playback.

`--core-tests --output <path.json>` runs the non-interactive timing, identity, placement, and capsule-perimeter checks and saves a standalone `progress-preview.png`. This avoids the full-widget capture, which can return blank for a transparent WPF window on some rendering configurations.

Optional diagnostics (run in your normal Windows desktop session, since a restricted sandbox may not expose media services):

```powershell
.\artifacts\app\SpotifyToGo.exe --diagnose --output .\artifacts\verification\sessions.json
```

`--diagnose` lists media application IDs and playback states without changing playback. `--demo` displays a clearly marked static sample instead of connecting to Spotify.

For a live integration check, launch with `--verify <absolute-output-path.json>`. After four seconds the app writes two playback samples and a PNG of its own player beside that JSON, then continues running. This can confirm that Spotify metadata is populated and progress advances without changing playback or capturing other windows.

`--check-controls --output <path.json>` explicitly tests play/pause and all three playback modes against the running Spotify app. It briefly changes playback and modes, then restores the original playback, shuffle, and repeat settings. It is never run automatically.

`--check-record-swap --output <path.json>` briefly previews the record-swap sequence with demo covers and checks ordering, rapid skips, thumbnail refreshes, and pausing during the transition. It does not change Spotify playback.

Settings and a size-limited error log are stored in `%LOCALAPPDATA%\SpotifyToGo`. The app has no web server, analytics, or Spotify Web API dependency. Windows media integration uses Microsoft's [GlobalSystemMediaTransportControlsSessionManager](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager).
