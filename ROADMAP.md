# Roadmap

## Completed in the Home update

Verified saved-session access, library paging, device discovery, playlist browsing, search and a live volume round trip. Split transport from browsing. Added single-click playback, timed local lyrics, compact mode and faster row rendering. The next checks are uninterrupted multi-hour playback, physical device transfers and native Rust windowing. The WPF host remains in use.


1. **Foundation in preview.** Complete live PKCE, refresh, sign-out and Connect tests with a registered Premium account. Test codec errors, device loss and concurrent commands. Add redacted structured logs.
2. **Player and library.** Move more application logic into Rust. Add paged queries, metadata, bounded artwork cache, album and artist detail, playlist editing and reordering, tags, undo, local statistics, richer shuffle history and local file management. Gate remote features on scopes and policy.
3. **Gaming and customization.** Add foreground profiles, notification controls, accessible resizing, navigation customization, tray and system media controls. Assess local-only authenticated automation separately.
4. **Performance.** Profile WPF allocation and library growth under sustained playback, test a Rust-native shell and compare startup and rendering on multiple Windows systems.
5. **Release.** Verify privacy, branding, permissions, dependency licenses, signing, installer upgrade and uninstall. No public launch scheduled.
