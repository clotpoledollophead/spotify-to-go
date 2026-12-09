SPOTIFY TO GO - @VERSION@

A small Spotify companion that lives over your Windows taskbar.

INSTALL
Run SpotifyToGo-@VERSION@-Setup-x64.exe and follow the setup wizard.
The app installs for your Windows account. Administrator access and a separate
.NET installation are not required. Launch it from the Start menu afterward.

PORTABLE VERSION
Extract the entire ZIP into a permanent folder, then run SpotifyToGo.exe.
Do not run it directly from the ZIP. Keep it in the same location if you enable
Start with Windows.

GET STARTED
1. Open Spotify for Windows and play a song.
2. Spotify to go automatically shows the song and a spinning vinyl record.
3. Drag the widget to an empty area of your taskbar.

CONTROLS
- Play/pause: use the small button beside the song time.
- Playback mode: the second button cycles repeat song, repeat playlist, shuffle.
- Progress: the colored line wraps clockwise around the capsule.
- Seek: click or drag the progress outline, then release to jump to that time.
  The center of the widget still works as a drag handle. Seeking is only active
  when Spotify permits it; a song change cancels a gesture on the old song.
- Right-click the widget or tray icon to open Player & appearance in a separate
  window. Its Player section contains Open Spotify, Reconnect, and Start with
  Windows. Quit is always available at the bottom.
- Appearance: change position, opacity, width, text size, color theme, vinyl
  speed, and animations in that window. Changes preview live; Save keeps them
  and Cancel restores the previous appearance and position. Startup changes
  apply immediately and are kept even if you cancel appearance changes.
- Volume: scroll over the widget for 2% steps, or use the Player section's slider
  and Mute/Unmute button. This adjusts Spotify in Windows volume mixer, separately
  from Spotify's own slider. It leaves system volume and other apps unchanged.
  Volume changes apply immediately. Play a song if no audio session is available.
- Vinyl motion: Previous swaps the disc in the opposite direction from Next.
  Seeking turns the vinyl forward/backward even while paused. Turning animations
  off also disables these motions.
- Popup frame: a stronger colored edge and inner highlight separate it from
  the desktop while keeping the same glass theme.
- Optional previous/next: enable the buttons in Playback & titles. They need a
  widget width of at least 230 px and are disabled when Spotify disallows them.
- Lock position: enable it under Fit your taskbar to stop accidental dragging.
- Display: select the screen in Fit your taskbar. Windows must show a horizontal
  taskbar there. If unavailable, the player temporarily uses the primary display.
- Long titles: hover to scroll. Leaving restores the start. Scrolling respects
  the title-scrolling option and the main animation setting.
- Time: left-click the time to switch elapsed / remaining. The choice is saved
  immediately; remaining time has a minus sign.
- Updates: check in the Updates card, or let the app check at launch (on by
  default, can be disabled). Download opens GitHub; nothing installs automatically.
- Tray icon: double-click to open Spotify; right-click for Player & appearance.

CONNECTION RECOVERY
The widget reconnects automatically after transient errors, Spotify restarts,
and wake from sleep. RETRY means it is reconnecting; hover the status text for
details. Repeated failures use a short increasing delay to avoid busy retries.
Right-click, then use Reconnect in the Player section for a fresh connection. Commands that Spotify does
not confirm are rolled back instead of leaving incorrect progress or state.

REQUIREMENTS AND LIMITS
64-bit Windows 10 (version 1809 or later) or Windows 11, plus the Spotify Windows
app. Spotify needs to publish a Windows media session. No Spotify login, API
key, developer account, or Premium subscription is required by this companion.
Browser Spotify sessions are not used.

The widget overlays the selected display's horizontal taskbar and does not reserve space
among pinned apps. It hides during fullscreen apps or taskbar auto-hide.
Use a narrower width or drag it if it overlaps something. Vertical taskbars
are not supported. Only one copy can run per Windows session.

WINDOWS PUBLISHER WARNING
This release is unsigned, so Windows may show an unknown-publisher or download
reputation warning. Obtain it from the person who shared this app with you.
Do not turn off Windows security protections to run it.

UNINSTALL
Installed version: Windows Settings > Apps > Installed apps > Spotify to go.
Portable version: quit the widget, turn off Start with Windows if enabled,
then delete its extracted folder.
Preferences and the app's error log are kept in %LOCALAPPDATA%\SpotifyToGo.
The installer leaves those preferences in place when uninstalling.

PRIVACY
The companion reads and controls Spotify's Windows media session locally.
It does not include analytics or require a web account. Update checks contact
GitHub's public release API with the app version; they do not send song metadata.
Launch checks can be disabled in the Updates section. Runtime extraction
may use Windows' temporary folder. No personal settings, playback history,
or development files are included in this download.

Independent companion app. Not affiliated with or endorsed by Spotify.
Third-party runtime license notices are in the licenses folder.
