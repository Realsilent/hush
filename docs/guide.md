# Using hush

## Controls

Hush starts on Liked songs. The sidebar links to playlists, recent tracks and settings. Use the queue and device icons in the player. Narrow windows show the sidebar icons only. Press Ctrl+F on Liked songs to filter and sort the currently loaded tracks. Clear the filter to continue loading. Single-click a row or select it and press Enter. Ctrl+K focuses search from any screen, including the compact player and lyrics. Search runs after a short pause. Press Enter to dismiss the search panel and use the results. Escape closes the panel. Clear the query to return to the previous view. Local views filter the current list. From the search field press Down to focus results. Space on a track row toggles playback.

Click the speaker to mute or restore volume. Click, drag, scroll or use the arrow keys over either slider. Some Spotify devices manage their own volume. Select a device from the player when no player is active. The compact player stays on top. Drag its background to move it. Press Escape or use the window icon to restore the previous size.

L, Ctrl+L or the microphone opens Lyrics. Local playback looks for a UTF-8 file with the same name as the audio and an .lrc extension. You can choose a different file. Click a timed line to seek. Lyrics controls appear only for the local player. See the [Spotify Developer Policy](https://developer.spotify.com/policy).

## Local music

Open Settings → Local music, then choose a folder. Use the three-dot More menu beside the heading to access secondary views and additional commands. Click a file to play the filtered list. Ctrl+K opens the filter. Ctrl or Shift selects multiple files. Create a named playlist in Playlists and use its + button in the library. Rescan after changing files. The index covers MP3, WAV, WMA, FLAC, M4A and AAC extensions. Actual playback depends on installed Windows codecs and media components. Windows N may need its Media Feature Pack.

Shuffle randomizes the current results. Smart shuffle also attempts to separate artists using the filename convention Artist - Title or the parent folder. Adjust the artist gap in Settings. Both replace the local queue. History records local starts, including failed decode attempts. Favorites are local. No audio is uploaded.

Settings includes motion, theme, artist spacing and gaming controls. Gaming mode stops scheduled Spotify synchronization and changes the one-second display timer to five seconds. Minimize to suspend that timer. Use Refresh on Liked songs for manual synchronization. The compact player stays on top. Optional global keys use Ctrl+Alt with Left, Space or Right for previous, toggle and next.

## Spotify

Select Liked songs and choose Log in with Spotify. Authorization runs in the system browser. A registered build embeds the public application ID from spotify.public. The public preview has no embedded registration. Set HUSH_SPOTIFY_CLIENT_ID to your own public client ID before the first launch. No client secret is needed. The callback is http://127.0.0.1:43821/callback. Spotify opens Liked songs. As you approach the bottom of the list, hush loads more results. Right-click a song or press Shift+F10 to queue it, add it to a playlist or change its saved state. Spotify appends songs to its queue and determines playback order. If the session predates library editing, use Settings → Edit access to authorize library and playlist writes in your browser. Use Settings → Sleep timer to pause playback once after 15, 30 or 60 minutes. Choose Devices and click a device to request transfer. Search returns up to five results per type. Artist links open Spotify. Albums and playlists open a track list where available. Play starts the collection. Selecting a song starts there and keeps the collection order. Outside collections the queue follows the visible order across loaded results, with up to five previous tracks and at most 50 tracks total. Hush keeps up to eight responses in memory for 45 seconds. Refresh bypasses the cache. Local and remote queues stay separate. Browsing Liked songs keeps your paused local track. Choose More → Use Spotify player to switch without selecting a song. When no device is active, clicking a track starts playback inside hush. The official Spotify Web Playback SDK runs in a dedicated Windows WebView2 controller. Close the sign-in browser after authorizing. A minute after you pause, hush unloads its built-in player. Press Play to reconnect at the saved position. If Spotify lost the queue, only the paused song is restored. If you see Enable hush playback, choose it once and grant the additional permissions. To move playback from another device, use Devices → Play on this PC. Use Local music → Use local player to return.

The app requests the Spotify Web Playback SDK permissions for streaming, email and private profile access. Hush does not display or save your email. It also requests playback read/control, saved library read/write, playlist read and modification, and recent history read. It sends Spotify queries and commands to Spotify directly. Browser authorization uses a temporary loopback listener. The refresh token is stored under SILENT/Spotify in Windows Credential Manager. Sign out deletes it locally. Revoke access separately in Spotify account settings. Delete %LOCALAPPDATA%/SILENT after closing to erase settings, backups, local paths and playlists. No telemetry, external control server or service. See [known issues](../KNOWN_ISSUES.md) before use.

## Themes and build

Settings imports and exports UTF-8 JSON arrays under 513 bytes. Supply six #RRGGBB values in background, panel, elevated, text, secondary text and accent order. For example

```json
["#1B1E26","#232733","#232733","#ECEDF2","#9BA1B0","#A9B8FF"]
```
