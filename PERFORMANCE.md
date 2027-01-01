# Performance measurements

## Spotify streaming inside hush · 0.3.1.1 development

**Playback on this PC.** With Spotify already playing on another device, the official Web API transferred the same song and queue to the SDK device in hush. Spotify reported the same track advancing, an automatic track transition and advancing progress on the next song. No external Spotify or browser player was used for output. Unrelated browser windows were open. The user session was left playing.

| Measurement | Result |
| --- | ---: |
| Initial private resident memory while starting playback, spot sample | 178.0 MiB |
| Private resident memory, minimum / sample mean / peak over 127.7 s | 67.63 / 96.41 / 122.44 MiB |
| Private committed memory, mean / peak | 289.13 / 294.20 MiB |
| CPU across the process tree, one logical core | 3.982% |
| CPU as a fraction of 16 logical processors | 0.249% |
| Processes | 1 hush + 9 WebView2 helpers |

[Raw samples](docs/spotify-memory.csv) on Windows x64, Ryzen 9 5900HX. The sampling window started after startup and included the first track change. A later spot check reached 130.2 MiB private resident and 296.0 MiB committed. The WebView2 protected audio service grew from 3.1 to 29.7 MiB resident at the transition and held 68.4 MiB committed. Rendering processes also grew as the SDK ran. The old 0.3.0.1 player was observed at 209–216.5 MiB resident, and 0.3.1.0 at 176–178 MiB early in playback and 36–38 MiB after pausing for over a minute. These are observations at different ages, not a controlled comparison or sustained guarantees.

The measured build requested WebView2 low-memory mode eight seconds after audio began. This can reduce resident pages without reducing committed allocations. The final package additionally restores normal memory policy for a new song and requests low mode after it settles. The event behavior was tested offline. The live figures above predate that final change. No periodic working-set clearing or security changes. The data does not establish a sustained 75 MiB target, a 100 MiB ceiling or a two-hour Spotify result.

Reproduce with PowerShell 7 while playing Spotify in hush. Run `./tests/Measure-Spotify.ps1 -Seconds 120`. Supply `-PlayerId` if multiple hush processes are running. The script samples private working set and private commit for the selected process and all observed descendants, including browser, rendering, audio and protected media processes. It rejects missing counters. It does not inspect credentials, titles, or URLs. CPU uses deltas of user and kernel time across observed processes. Short-lived processes that start and exit between samples may be missed. The tool does not control playback.

## Built-in Spotify playback · 0.3.0.1

The extracted Windows x64 package passed the live Premium test with Spotify closed and no standalone browser windows open. The test selected a saved track, matched the SDK device ID against Spotify's active device, confirmed the WebView2 audio indicator and advancing playhead, sought to ten seconds, minimized the window and paused. The UI created no streaming controller until track selection.

The portable ZIP is 437,662 bytes. The application, native Rust engine, WebView2 binding and loader together are 1,247,936 bytes. The shared WebView2 runtime is a separate Windows dependency. Its child processes consume additional memory during streaming. The older local WAV benchmark below does not measure these processes.

## hush 0.2.4.0

[Raw JSON](docs/benchmark.json) · [Reproduce the benchmark](#reproduce)

Revision `8aa9bbb` includes the native caption, context menus, browser discovery action and new hover rendering. The hardware and isolated benchmark procedure are the same as below. Spotify desktop was running during the final measurement. Its resource usage is excluded from process CPU and memory, though competing workloads can change the timings.

| Metric | 0.2.3.0 | 0.2.4.0 |
| --- | ---: | ---: |
| Alternating launches, median of seven per build | 433.6 ms | 447.3 ms |
| Separate benchmark, first render | 446.2 ms | 417.7 ms |
| 200 wide jumps | 68 ms | 66 ms |
| 200 narrow jumps | 64 ms | 58 ms |
| Idle working set | 80.25 MiB | 77.84 MiB |
| WAV working set | 111.32 MiB | 108.56 MiB |
| Idle CPU, one logical core | 0.624% | 0.156% |
| WAV CPU, one logical core | 1.249% | 1.405% |
| EXE and DLL combined | 315 KiB | 326 KiB |

The paired comparison showed a 13.7 ms startup regression. In each pair the old build ran first. The seven older timings were 416.8, 418.1, 423.1, 449.9, 495.9, 433.6 and 453.3 ms. The new timings were 449.1, 447.3, 430.1, 456.4, 435.5, 440.6 and 454.9 ms. Separate capture runs varied. This test does not measure the browser's resource use, live audio streaming or animation frame timing.

## hush 0.2.3.0

[Raw measurements](docs/benchmark-785a83f.json) · [Benchmark script](tests/Benchmark.ps1) · [Desktop test suite](tests/Check-Desktop.ps1)

The release candidate used the compact Rust build with the native Windows desktop shell at revision `785a83f`. The machine ran Windows build 26300 on a Ryzen 9 5900HX with 16 logical processors. Rendering was in software. The benchmark used a fresh, isolated session with no saved account or library.

| Test | Result | Sampling |
| --- | ---: | --- |
| First rendered window | 446.2 ms | Median of 7 processes, range 411.4–485.7 ms |
| 200 jumps at 1120 px | 68 ms | Median of 79, 68, 66 |
| 200 jumps at 720 px | 64 ms | Median of 65, 64, 64 |
| Idle working set | 80.25 MiB | At the end of 10 seconds |
| Playing working set | 111.32 MiB | At the end of 10 seconds |
| Idle CPU | 0.624% | One logical core |
| Playing CPU | 1.249% | One logical core |
| Executable and native DLL | 322,560 bytes | Excludes Windows components and installer |

## Reproduce

Run in PowerShell 7 on a Windows x64 desktop with the [build requirements](README.md#build-from-source). Close other copies of hush first.

```powershell
./build.ps1 -Small
./tests/Benchmark.ps1
```

The script prints JSON and saves it in `.tools/metrics/results.json`. It records CPU model and OS build. The sample file contains no user names, library paths, artwork or Spotify responses.

Startup measures process creation through WPF ContentRendered in a harness. It excludes account lookup and network time. Scrolling exercises 10,000 synthetic paths by jumping 45 rows at a time and forcing layout after each jump. Frame pacing and album downloads need separate tests.

Playback uses a silent 30-second mono PCM file at 44.1 kHz. The test pauses, seeks to three seconds, resumes, and checks the final position. This run reached 12.99 seconds. Idle performed one layout pass and playback performed ten. The CPU result is higher than the earlier 0.625% playback sample. Short runs vary and the latest startup sample alone does not establish parity with the earlier 386 ms baseline. No sustained CPU or startup improvement is claimed.

## Startup variability

[The preceding gallery build](docs/benchmark-38d8682.json) measured 388.2 ms in a separate session. The single-session benchmark above used the final 0.2.3.0 build. The harness bypasses account loading and the desktop session marker. Changes between runs cannot be attributed solely to the new recovery logic.

In a separate comparison on the same machine, each pair launched the pre-sidebar build followed by 0.2.3.0. The median difference between the two sets was 32 ms. This remains a regression.

| Build | First rendered window in ms, in launch order | Median |
| --- | --- | ---: |
| Pre-sidebar | 413.8, 457.9, 419.2, 434.4, 431.8, 421.9, 426.0 | 426.0 |
| 0.2.3.0 | 457.6, 462.5, 450.3, 460.1, 440.3, 438.4, 461.3 | 457.6 |

## Previous sidebar comparison

Compared the saved pre-sidebar package and a clean extraction of the current Windows x64 package on this PC. Both ran with software rendering and the official Spotify application closed. Seven launches of each package alternated using the isolated visual harness. The longer benchmark used silent PCM audio. The script `./tests/Check-Desktop.ps1 -AllSaved -Benchmark` includes read-only account access. Add `-Profile` to compare background rendering costs in a separate silent session.

| Measurement | Pre-sidebar | Current |
|---|---:|---:|
| Median time to first rendered client area | 386 ms | 407 ms |
| Wide list, 200 jumps | 77 ms | 68 ms |
| Narrow list, 200 jumps | 68 ms | 57 ms |
| Idle working set | 75.84 MiB | 75.02 MiB |
| WAV working set | 107.36 MiB | 106.55 MiB |
| Idle CPU, one logical core | 0.312% | 0.312% |
| WAV CPU, one logical core | 0.781% | 0.625% |
| EXE and DLL | 390,656 bytes | 317,952 bytes |

Startup regressed by 21 ms in this comparison. A separate individual launch from the WAV test took 374 ms. Ten-second CPU samples varied, so the table does not establish a sustained improvement. The UI made zero idle layout passes and ten during the WAV measurement. The track reached 12.99 seconds after seek and resume. Scroll figures are medians of three samples of 200 programmatic jumps over 10,000 generated file paths. They measure list layout work.

The ZIP was 176,172 bytes. All five files matched the build output byte for byte, and the extracted self-test passed. Account checks loaded 770 library entries, 11 playlists, a 16-item playlist, recent history and 17 search results. No device was listed with Spotify closed. Playback writes and device reconnection were simulated. The 61 desktop checks also include real local playback of silent audio.

## Earlier releases

# Home and playback update

Windows x64 on this PC, WPF software rendering, hush-current versus hush-desktop built with `./build.ps1 -Small`. Results vary across runs.

| Measurement | Previous | New |
|---|---:|---:|
| Median first render, seven alternating launches | 442 ms | 435 ms |
| 1120 × 700 scroll | 349 ms | 80 ms |
| 720 × 700 scroll | 281 ms | 73 ms |
| Retained managed heap increase on loading 10,000 rows, wide | 5,180 KiB | 2,255 KiB |
| Idle working set | 85.42 MiB | 78.38 MiB |
| Silent WAV working set | 109.51 MiB | 109.77 MiB |
| Idle CPU, one core | 0.000% | 0.312% |
| WAV CPU, one core | 0.937% | 1.093% |
| EXE and DLL combined | 392,192 bytes | 390,656 bytes |

The first visual harness launch in the comparison was 426 ms versus 620 ms. Subsequent values ranged from 419 to 451 ms for the previous version and 428 to 468 ms for the new version. The median improved slightly. This does not establish faster cold startup. The measurement is process start to first rendered window with isolated settings. Spotify account loading continues asynchronously. A separate single WAV benchmark started in 468 versus 447 ms. CPU and memory are single ten-second samples and showed small playback regressions. End position after seek and resume was 12.98 seconds.

The scroll medians cover three samples of 200 programmatic jumps of 45 records each, forcing layout, across 10,000 generated paths in tests/Visual.cs. This is a measure of virtualized list work. It does not measure displayed frame rate. The heap delta uses GC.GetTotalMemory(true) before creating the index and after binding with initial layout. Rendering visible rows can retain more data as scrolling continues.

AccountView read an existing session. In the last test the first Home request took 1,544 ms, Playlists took 194 ms and reopening Playlists took 4 ms. Search returned 17 items. No device was active at the end, although one was listed. Timings include network variability. A separate live volume test observed the requested decrease at about 1.8 seconds and later confirmed restoration.

Run `./tests/Check-Desktop.ps1 -Account -Benchmark` with an existing session. For launch comparisons, compile the visual harness via the same script, then alternate `.tools/Visual.exe .tools/qa <path-to-exe> --startup` with the corresponding DLL folder first on PATH. The ZIP is 206,430 bytes and contains the two binaries, installation script, README and known issues.

## Previous measurements

# hush redesign measurements

Three alternating runs of the original dist and revised release assemblies via tests/Visual.cs on the same Windows host, software rendering, isolated empty settings. Time from process start to WPF ContentRendered in milliseconds was 435, 542, 488 before and 1156, 451, 478 after. Median 488 to 478. Worst startup regressed. These are test harness launches, not a controlled cold-cache study. The separate release benchmark reached first render in 474 ms.

The scroll test uses 10,000 generated filename records. Each sample jumps 45 items at a time for 200 ScrollIntoView and UpdateLayout calls. Median of nine samples, milliseconds per 200 jumps at 1120×700 was 503 to 452 and at 720×700 was 468 to 373. This measures virtualized layout work, not frame rate or input latency. Test PNGs capture the client area and exclude OS chrome. Signed-out Spotify routes all show sign-in. No remote content was fabricated.

Executable plus DLL went from 992,256 to 358,400 bytes. The release WAV probe reached 12.99 seconds after seek and resume. Idle and playback working sets were 82.64 and 108.60 MiB. Private memory was 68.80 and 78.10 MiB. CPU consumed 0.000% and 0.781% of one logical core over ten seconds each. Memory goals remain unmet and working sets increased versus the previous package. No sustained playback, signed-in session or GPU profile yet.
# Windows x64 preview measurements

Optimized .NET Framework WPF host, software rendering, Rust release DLL, extracted ZIP, visible default window, empty local library, no Spotify login. One run per configuration. Each CPU sample uses process CPU time divided by ten seconds of wall time, expressed relative to one logical processor. Memory is an end-of-interval snapshot. Zero indicates no measured CPU ticks within the interval.

| Sample | First render | Idle working set | WAV working set | Idle CPU | WAV CPU |
| --- | ---: | ---: | ---: | ---: | ---: |
| Initial host only, default rendering | 715 ms | 122.15 MiB | 148.10 MiB | 0.311% | 2.811% |
| Software rendering, engine loaded | 355 ms | 79.98 MiB | 105.40 MiB | 0.156% | 0.625% |
| Packaged preview | 367 ms | 79.99 MiB | 105.51 MiB | 0.000% | 0.937% |

The initial host run skipped library initialization. These runs are observations, not a controlled renderer comparison. Final private memory was 68.89 MiB idle and 77.98 MiB active. Both working set goals were missed. CPU samples met the 0.5% and 2% targets. EXE plus DLL were 992,256 bytes excluding OS components. First render beat one second but missed 300 ms. Filesystem cache was uncontrolled, so cold and warm startup remain unverified.

Run the README benchmark command. The test creates a temporary 30-second mono silent PCM WAV at 44.1 kHz, checks advancing playback, pauses, seeks to 3 seconds and resumes. Final observed position was 12.98 seconds. This does not verify audible fidelity. No Spotify, GPU, high-refresh, long-run memory, game contention or populated-library performance measurements yet.

Reference UI pass, one isolated test harness launch at 399 ms. Median of three 200-jump samples was 371 ms wide and 273 ms narrow. The new 56px rows reduce visible row count. No animation frame-time or live Spotify measurements.

## Registered Windows build
First render was 443 ms in the visual harness. Three wide scroll samples measured 367, 386 and 364 ms. Narrow samples measured 303, 272 and 267 ms. Combined binaries were 365,056 bytes. The ~6.7 KB increase compared with the previous 358,400-byte preview includes the new controls, registration support and test changes. The same empty-library and synthetic list limitations apply. This measurement does not isolate animation overhead.

## Artwork and settings update
The hush-next build uses Rust geometry and geometric fallback images for local files. WPF draws shaped text, handles input, and recycles the visible row elements. The most recent visual harness measured first render at 406 ms, wide scrolling at 412/386/386 ms and narrow at 334/356/326 ms. This is slower than the 367 and 272 ms medians for the earlier registered build. Image requests are deferred and the decoded thumbnail map is capped at 80 entries. The test data contains synthetic paths and no real network artwork. Spotify performance is unverified.

## Reference layout and local tag reading
The visual runner measured first render at 452 ms and medians of 427 ms wide and 363 ms narrow for 200 scroll jumps. These are slower than the previous 386/334 ms sample. The separate local WAV run rendered in 466 ms. Idle working set 84.74 MiB, playback 109.34 MiB. CPU on one logical core was 0.312% idle and 0.781% playing. The Windows property reader reported 0:30 for the test file. Position reached 12.99 seconds after seek and resume. These are short tests without an authenticated Spotify library.
