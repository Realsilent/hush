<h1><img src="docs/images/mark.svg" width="36" height="36" align="absmiddle" alt=""> hush</h1>

A compact Windows music player by [silent](https://github.com/Realsilent). Play Spotify Premium and local files, search with Ctrl+K, or keep the mini player above your work.

**Windows 11 x64** · **Preview** · Rust engine with a WPF desktop interface

[Install](#install) · [Keyboard controls](#keyboard-controls) · [Benchmarks](PERFORMANCE.md) · [User guide](docs/guide.md) · [Known issues](KNOWN_ISSUES.md)

[![Hush by The Marías selected in CINEMA, with the album cover and playback controls](docs/images/library.png)](https://open.spotify.com/track/4zXZ5Mq2L6jnsOsTssgRh8)

## Install

[Download the Windows preview](https://github.com/Realsilent/hush/releases/tag/v0.3.1.2) or [build from source](#build-from-source). Local playback works immediately. Spotify requires Premium and your own Spotify developer registration.

### Spotify setup

Create an app in the [Spotify developer dashboard](https://developer.spotify.com/dashboard) with Web API and Web Playback SDK access. Register the exact redirect URI `http://127.0.0.1:43821/callback`. Launch the portable player from PowerShell in the extracted folder with your public client ID.

```powershell
$env:HUSH_SPOTIFY_CLIENT_ID = 'your-public-client-id'
./hush.exe
```

Choose **Log in with Spotify**. The app remembers the registration with the saved session in Windows Credential Manager. Never use a client secret here.

### Windows packages

| Package | Getting started |
| --- | --- |
| ClickOnce setup | Extract the entire setup ZIP into a stable folder. Open `hush.application`. Windows manages the Start menu entry and uninstall. |
| Portable | Extract `hush-portable.zip` and launch `hush.exe` from the extracted folder. Replace all packaged files together to upgrade. |

ClickOnce checks its installation source daily in the background. The local preview is unsigned and has no hosted update feed. Windows may block it. Use the portable build if that happens. [Packaging and updates](packaging/README.md)

## Play music

**Local files** — Open Settings → Local music → Choose folder. Select a track to start playback. Put a UTF-8 file such as `Driftwood.lrc` beside `Driftwood.wav` for synchronized lyrics. Click a timed line to seek.

**Spotify Premium** — Sign in once, close the sign-in tab and click a track. With no active device, hush starts its own player. For an existing remote session choose **Devices → Play on this PC**. Older sign-ins may see **Enable hush playback** once. Windows needs the [WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/). The Spotify desktop client and a standalone browser window can stay closed. After a minute on pause, hush releases the playback engine to save memory. Resuming may take a few seconds.

| Narrow library | Search |
| --- | --- |
| ![Narrow library with icon navigation and compact controls](docs/images/narrow.png) | ![Search results for The Marías with Hush and the CINEMA artwork](docs/images/search.png) |

### Compact player

Keep playback controls above other windows. Drag the background to move the player. Press Escape to restore the library.

![Compact player with progress, transport and volume](docs/images/mini.png)

Featured track · [Hush by The Marías from CINEMA on Spotify](https://open.spotify.com/track/4zXZ5Mq2L6jnsOsTssgRh8). Screenshots show the running app with Spotify catalog metadata, album artwork and a simulated playback position. Music and artwork belong to their respective rights holders. The project is independent of Spotify and The Marías.

## Keyboard controls

| Keys | Action |
| --- | --- |
| Ctrl+K | Search the current source |
| Ctrl+F | Filter loaded Liked songs |
| Enter | Play the selected track |
| Space | Play or pause |
| ← / → | Seek |
| L | Open local lyrics |
| Shift+F10 | Open track actions |
| Escape | Close the active panel or exit compact mode |

## Performance

The [Spotify playback measurements](PERFORMANCE.md) include the entire hush process tree. The new build requests low memory after Spotify starts and after each track transition. Run `./tests/Measure-Spotify.ps1` while playing to measure your machine.

The following numbers cover the previous 0.2.4.0 build. They exclude the embedded streaming runtime and should not be used to estimate Spotify playback memory.

| First render | 200 list jumps | Idle memory | Playing memory | EXE + DLL |
| ---: | ---: | ---: | ---: | ---: |
| 418 ms | 66 ms wide · 58 ms narrow | 77.84 MiB | 108.56 MiB | 326 KiB |

Measured on a Ryzen 9 5900HX with 10,000 generated paths and silent WAV playback. Startup is the median of seven isolated launches. In a separate alternating test this build took about 14 ms longer than 0.2.3.0. [Method, limitations and earlier results](PERFORMANCE.md) · [Raw JSON](docs/benchmark.json)

### Live playback check

Close Spotify and browser windows, then run `./tests/Check-Playback.ps1 -Play` in a signed-in build. It plays a saved track briefly, verifies audio and the device identifier, seeks, checks playback while minimized and pauses. This opt-in test affects playback and the Spotify queue. The ordinary offline suite never starts Spotify playback.

## Recovery and privacy

hush stores local settings in `%LOCALAPPDATA%\SILENT`. A one-byte session marker detects unclean exits. On restart hush explains where to find your saved queue and leaves local playback paused. After an interrupted save it checks the pending file and backup. It keeps the damaged original when repairing the main file. If no copy is usable, settings open read-only. Close hush and restore a known good `settings.json` before making further changes.

Spotify refresh credentials live in Windows Credential Manager. Sign out in Settings to remove the saved credential. Local audio stays on your computer. Keep account screenshots, personal registrations and credentials out of commits.

## Build from source

Extract [Microsoft.Web.WebView2 1.0.4402.50](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50) into `.tools/websdk` with `lib`, `runtimes`, `LICENSE.txt` and `NOTICE.txt` at its root. Use PowerShell 7, .NET Framework 4.8, stable x64 Rust, Clippy and rustfmt. The smaller build also needs nightly Rust with rust-src and the Windows GNU target.

```powershell
./build.ps1
./tests/Check-Desktop.ps1
./packaging/Build-Installer.ps1 -Version 0.3.1.2
```

For the benchmark build use `./build.ps1 -Small` and run `./tests/Benchmark.ps1`. For a developer Spotify build, use your own registered public client ID in the ignored `spotify.public` file before building. Register `http://127.0.0.1:43821/callback` as the redirect. Never embed a client secret. Local playback works without registration.

[Architecture](ARCHITECTURE.md) · [Roadmap](ROADMAP.md) · [Release preparation](packaging/README.md)
