<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/logo-lockup-dark.svg">
  <img src="docs/assets/logo-lockup-light.svg" alt="Spotify to go" width="460">
</picture>

# Spotify to go

A small native Windows player strip that shows Spotify's current song, artist, album art, elapsed time, playback state, and live progress directly over your taskbar, with visible play/pause and playback-mode buttons.

Version 1.3.0 adds Spotify volume controls, a more visible settings-window frame, reverse-direction vinyl swaps for Previous, and vinyl rotation while seeking. All previous monitor, locking, update, title-scrolling, and time-display options remain available.

Progress wraps clockwise around the capsule, starting at the top center. Its stroke picks a prominent color from the album art and enriches that hue for visibility against the pastel glass. The remaining-duration track uses a faint version of the same color; monochrome covers use slate.

Album artwork appears on the label of a miniature vinyl record with grooves and a center spindle. It spins during playback and holds its angle while paused.

A small stylus arm swings onto the record when playback starts and lifts into its parked position when paused. Its needle tip follows the album accent color.

Play/pause clicks update the button and record immediately, then reconcile with Spotify's reported state. Media-state reads run off the UI thread with a 250 ms polling fallback. Song metadata has a 500 ms fallback in addition to notifications; cover downloads do not block detecting the next song, and unchanged artwork is reused. Normal stylus movement takes 100 ms; a complete record swap takes about half a second after new metadata arrives.

On a song change, the stylus lifts, the old record slides out, the new record slides in, and playback resumes visually with the stylus lowered. If playback is paused, the stylus stays parked. Rapid skips resolve to the latest song, and artwork updates alone do not replay the swap.

The player has an iPhone-inspired glass capsule with a soft pastel tint from the current album artwork, luminous edges, and a reflection that follows the pointer. Per-pixel transparency keeps everything outside the capsule completely clear, without a rectangular Windows backdrop. The tint is roughly 65% opaque; text and artwork stay opaque. This is a translucent glass-style finish rather than native background blur. The progress accent also follows the cover; a neutral tint is used when artwork is unavailable.

## Run

### Download

Get the [latest release](https://github.com/clotpoledollophead/spotify-to-go/releases/latest):

Choose the **Setup-x64.exe** installer or **Portable-x64.zip** asset on the release page. The latest locally built version can be newer than the currently published release.

The installer is recommended for friends who want a Start-menu shortcut and a normal uninstall option. The portable version can be extracted and run directly.

For sharing with friends, use the files in `artifacts\releases`:

- `SpotifyToGo-1.3.0-Setup-x64.exe`: normal per-user Windows installer with a Start-menu shortcut, optional desktop shortcut, and uninstaller. No administrator account is needed.
- `SpotifyToGo-1.3.0-Portable-x64.zip`: unzip into a permanent folder and open `SpotifyToGo.exe`.
- `SpotifyToGo-1.3.0-SHA256.txt`: checksums for checking downloaded files.

Both packages include the runtime, a friend-facing guide, and third-party notices. They exclude personal settings, logs, source code, and debug symbols. The release is unsigned; Windows may show a publisher or download-reputation warning. These files are ready to send or upload to a file host; no public download URL is created automatically.

Open `artifacts\app\SpotifyToGo.exe`. The published x64 executable includes its .NET runtime; there is nothing else to install. Open Spotify for Windows and play a track. The strip automatically connects to Spotify's Windows media session without a Spotify login, developer account, API key, or Premium requirement.

- **Move / lock:** drag the strip horizontally, or enable **Lock position** in Player & appearance to prevent accidental movement.
- **Display:** choose a monitor under **Fit your taskbar**. It uses that display's horizontal taskbar; if the display or its taskbar is unavailable, it temporarily falls back to the primary display. Enable taskbars on all displays in Windows to use a secondary taskbar.
- **Spotify volume:** scroll over the widget for two-percentage-point steps, or use the Player section's slider and Mute/Unmute button. This controls Spotify's Windows volume-mixer sessions, including sessions on another active audio output; it does not change Windows master volume or other apps. Moving the slider above zero or scrolling up also unmutes Spotify. Audio controls are disabled until Spotify has an audio session and recover when outputs change.
- **Previous / next:** enable the optional buttons under **Playback & titles**. The minimum width becomes 230 px to leave room for them. Spotify controls whether each action is available. Previous slides the old record right and brings the new record from the left; Next keeps the forward direction.
- **Time:** left-click the song time to switch between elapsed and remaining time. The choice is saved immediately and also applies to seek previews; a minus sign marks remaining time.
- **Long titles:** hover over the title to scroll it back and forth after a reading pause. Leaving restores the beginning. Disable title scrolling separately, or turn off animations to stop it.
- **Updates:** the app checks public GitHub releases on launch by default. Disable this in **Updates**, or use **Check for updates** manually. A newer stable version exposes a Download button that opens the release page; no download or installation starts automatically.
- **Seek:** click or drag the capsule's progress outline, then release to seek. While dragging, elapsed time previews the destination. The center still moves the widget. When the progress control has keyboard focus, Left/Right moves five seconds, Ctrl+Left/Right moves fifteen, and Home/End goes to the start/end. Seeking is disabled if Spotify does not allow it, and a song change cancels an old-song gesture. Scrubbing turns the vinyl in the seek direction, even while paused; this respects the animation setting.
- **Appearance:** right-click the widget or tray icon to open **Player & appearance** directly. Preview taskbar position, width, opacity, text size, Album/Neutral/Dark themes, vinyl speed, and animation settings. The window follows the selected theme and album palette. Save persists them; Cancel restores the previous appearance. Existing settings files remain compatible.
- **Play/pause:** click the play or pause button beside the elapsed time.
- **Playback mode:** click the mode button to cycle through **repeat this song → repeat playlist → shuffle playlist**. Shuffle also enables playlist repeat. The button reflects changes made in Spotify, and its tooltip describes the current and next modes.
- **Options:** right-click the strip to open the separate Player & appearance window. Its Player section contains Open Spotify, Reconnect, and Start with Windows; Quit stays available at the bottom. Position and width are configured in the same window.
- **Start automatically:** enable **Start with Windows** in the Player section. Startup changes apply immediately; Save and Cancel apply to appearance and layout. This is off by default. Keep the executable in a stable location before enabling it.
- **Tray icon:** double-click to open Spotify; right-click for the same Player & appearance window. Windows may put the icon under its hidden-icons arrow.

## Taskbar behavior and limits

This is a separate, non-activating window positioned **over your selected display's horizontal taskbar**. It does not inject code into Explorer, register a legacy deskband, or reserve space among taskbar buttons. It may cover pinned apps on a crowded taskbar; drag it to an empty area or choose the narrower width. It follows taskbar geometry and display scaling, reconnects when Spotify opens or restarts, and hides while a fullscreen app covers that monitor or the taskbar auto-hides. Vertical taskbars are not supported; the settings window remains available from the tray.

The widget opts out of Windows Peek fading, so hovering other taskbar thumbnails or desktop previews does not fade it away. This applies only to the widget and does not change Windows' preview settings.

Spotify must publish a Windows media session. If the strip says “Play something in Spotify,” start playback in the Windows app. Browser Spotify sessions are deliberately excluded. If it says “Connection failed,” right-click and click **Reconnect** in the Player section. Timing and artwork are supplied by Spotify; missing duration is displayed as an empty progress bar and `–:––`. While playing, progress is interpolated from Spotify's timestamp and corrected by media-session updates. Paused progress stays fixed.

Connection errors and hung reads trigger automatic resubscription with a retry delay from 1 to 15 seconds. The widget also resyncs after sleep and stale end-of-track timing. CONNECT, SYNC, and RETRY status labels explain what is happening in their tooltip. A manual Reconnect creates a fresh media connection. Unsupported or unconfirmed seek/playback commands revert their temporary visual state and report the problem.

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

`test.ps1` runs 57 core checks covering timing, identity, placement, seeking, retry policy, preferences, remaining time, and safe update-version handling. It also renders a standalone progress preview. Results go to `artifacts\verification`. `-FullVisual` requests the older full-widget capture, which can return blank for a transparent WPF window on some configurations. These checks do not change Spotify playback.

`--core-tests --output <path.json>` runs the non-interactive timing, identity, placement, and capsule-perimeter checks and saves a standalone `progress-preview.png`. This avoids the full-widget capture, which can return blank for a transparent WPF window on some rendering configurations.

Optional diagnostics (run in your normal Windows desktop session, since a restricted sandbox may not expose media services):

```powershell
.\artifacts\app\SpotifyToGo.exe --diagnose --output .\artifacts\verification\sessions.json
```

`--diagnose` lists media application IDs and playback states without changing playback. `--demo` displays a clearly marked static sample instead of connecting to Spotify.

For a live integration check, launch with `--verify <absolute-output-path.json>`. After four seconds the app writes two playback samples and a PNG of its own player beside that JSON, then continues running. This can confirm that Spotify metadata is populated and progress advances without changing playback or capturing other windows.

`--check-controls --output <path.json>` explicitly tests play/pause and all three playback modes against the running Spotify app. It briefly changes playback and modes, then restores the original playback, shuffle, and repeat settings. It is never run automatically.

`--check-record-swap --output <path.json>` briefly previews the record-swap sequence with demo covers and checks ordering, rapid skips, thumbnail refreshes, and pausing during the transition. It does not change Spotify playback.

`--check-next-version --output <path.json>` checks appearance preview/reset/Save/Cancel, motion settings, seek interactions and accessibility, then probes a read-only Spotify reconnect. It never seeks, changes playback, or writes user preferences.

## Logo assets

The original record-and-motion mark is available as [SVG](docs/assets/logo.svg) and [PNG](docs/assets/logo.png), with light/dark wordmarks in `docs/assets`. The app and installer use `SpotifyToGo/Assets/App.ico`; the appearance panel uses `Assets/Logo.png`. Run `python scripts/make-icon.py` with Pillow installed to regenerate the matching assets.

Settings and a size-limited error log are stored in `%LOCALAPPDATA%\SpotifyToGo`. The app has no web server, analytics, or Spotify Web API dependency. Windows media integration uses Microsoft's [GlobalSystemMediaTransportControlsSessionManager](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager).

## Update-check privacy

Playback stays local through Windows media sessions. Update checks contact GitHub's public latest-release API using an app/version User-Agent; song titles, artwork, and playback state are not sent. Launch checks can be disabled, and manual checking remains available. Download opens the project's GitHub release page in your browser.

Spotify volume uses the Windows [session-volume API](https://learn.microsoft.com/en-us/windows/win32/coreaudio/session-volume-controls), filtered by Spotify process identity. It controls the Windows mixer level, which is separate from Spotify's own in-app slider. Popup volume changes apply immediately and are kept if appearance changes are canceled.
