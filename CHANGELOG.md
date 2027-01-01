# Home and playback update

- Home is the default view. Ctrl+K works from any page. Local music is in Settings and the More menu.
- Single-click starts playback. Ctrl and Shift preserve multi-selection. Playlists and albums open their track lists. Playback starts from the selected song.
- Added volume feedback, mute and restore, slider dragging, wheel support, keyboard seeking, device-aware volume availability and delayed state handling.
- Added a draggable compact player, window restoration, animated local LRC lyrics, lyric seeking, a Spotify handoff and a single-instance activation signal.
- Added repeatable desktop interaction, account and performance checks. The smaller package uses a separate optimized build of the Rust standard library.

# hush update

- Replaced the left navigation and desktop bottom bar with text tabs, a responsive playback column and a compact narrow layout.
- Added Spotify account setup, preconfigured client support, browser cancellation and callback validation tests. Live account verification outstanding.
- Moved directory enumeration to the Windows host, reduced Rust DLL size and separated end-of-track advance from network requests.
- Added Windows icon sizes 16 to 256, local cover.jpg support and visual test runner.
# Changelog

## 0.1.0 · Personal evaluation preview

- Introduced Rust folder scanning, fuzzy filtering, shuffle and artist spacing.
- Added Windows local audio, SQLite folder index, favorites, playlists, history, queue, six palettes, theme files, compact view and gaming controls.
- Added Spotify OAuth and Connect controller code with offline error-path tests. Live operation remains unverified.
- Added Windows build, self-test, performance probe, ZIP packaging and optional per-user installation script.


## Personal registration
- Verified the redirect in the developer dashboard, embedded the public identifier and tested the packaged resource.
- Added native Rust transport masks, accessibility names, and an explicit --login launch path.
- Added tests for mirrored transport geometry and exact output buffer sizes.

## Library and settings
- Use hush-next/SILENT.exe for the current build. Rust determines track layout, draws local file markers and supplies transport masks. WPF remains the native host.
- Settings groups account, theme, gaming, motion, global keys, import/export and shuffle options.
- Login now allows ten minutes. Automated callback validation uses a separate ephemeral port.

## Reference layout and TLS update
- Rust supplies player geometry and tint mixing. The desktop host positions controls, loads visible file properties, and draws the native text. WPF remains in use.
- Restored the reference header layout. Secondary views and advanced playback commands are under More beside the heading.
- Use TLS 1.2 for Windows Framework HTTP calls. The older system-default setting failed in this environment before token exchange. Live authorization still needs verification.

## Signed-in Spotify library
The hush-current build opens Spotify on Liked songs with visible navigation, device selection and paging. Fixed collection handling in JSON responses and non-JSON success bodies for player commands. Verified saved-session refresh, album art, two pages of liked tracks, playlists, history, queue, device enumeration and a pause/resume cycle. Tested the library UI at 1120 and 720 pixels.
