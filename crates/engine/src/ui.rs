use alloc::{format, string::String};
const TABS: &str = "Spotify Connect\nSettings\nLocal music";
pub fn navigation(page: &str) -> String {
    let (active, children) = match page {
        "Settings" => ("Settings", ""),
        "Spotify Connect" | "Liked songs" | "My playlists" | "Recently played" | "Collection"
        | "Search Spotify" | "Devices" | "Spotify queue" => (
            "Spotify Connect",
            "Liked songs\nMy playlists\nRecently played\nDevices\nSpotify queue",
        ),
        _ => ("Local music", "Favorites\nQueue\nHistory\nPlaylists"),
    };
    format!("{active}\n{TABS}\n{children}")
}
#[test]
fn routes() {
    assert!(navigation("Devices").starts_with("Spotify Connect\n"));
    assert!(navigation("List / Jazz").starts_with("Local music\n"));
    assert!(!navigation("Settings").contains("Queue"));
}

// Render anti-aliased transport masks once at startup. A single-channel mask
// lets the host recolor controls for focus, disabled and high-contrast states.
fn covers(icon: u32, x: i32, y: i32) -> bool {
    let dy = (y - 96).abs();
    match icon {
        0 => (56..156).contains(&x) && dy * 10 < (156 - x) * 7,
        1 => ((42..80).contains(&x) || (112..150).contains(&x)) && dy < 65,
        2 | 3 => {
            let x = if icon == 2 { 191 - x } else { x };
            ((38..130).contains(&x) && dy * 10 < (130 - x) * 6)
                || ((132..153).contains(&x) && dy < 56)
        }
        4 => {
            ((16..176).contains(&x) && dy < 62 && (!(30..162).contains(&x) || dy >= 48))
                || ((88..149).contains(&x) && (96..132).contains(&y))
        }
        _ => false,
    }
}
/// # Safety
/// The caller provides a writable mask of exactly 48 by 48 bytes.
#[no_mangle]
pub unsafe extern "C" fn transport_mask(icon: u32, ptr: *mut u8, size: usize) -> bool {
    if size != 48 * 48 || ptr.is_null() || icon > 4 {
        return false;
    }
    let pixels = core::slice::from_raw_parts_mut(ptr, size);
    for (i, pixel) in pixels.iter_mut().enumerate() {
        let x = (i % 48) as i32 * 4;
        let y = (i / 48) as i32 * 4;
        let mut count = 0;
        for dx in 0..4 {
            for dy in 0..4 {
                if covers(icon, x + dx, y + dy) {
                    count += 1;
                }
            }
        }
        *pixel = (count * 255 / 16) as u8;
    }
    true
}
#[test]
fn transport() {
    let mut a = [0; 2304];
    let mut b = a;
    unsafe {
        assert!(transport_mask(2, a.as_mut_ptr(), a.len()));
        assert!(transport_mask(3, b.as_mut_ptr(), b.len()));
        assert!(!transport_mask(0, b.as_mut_ptr(), 1));
    }
    assert!(a.contains(&255));
    for i in 0..a.len() {
        assert_eq!(a[i], b[i / 48 * 48 + 47 - i % 48]);
    }
}

/// Logical pixels for the virtualized list, independent of Windows scaling.
#[repr(C)]
pub struct TrackLayout {
    pub art: i32,
    pub title: i32,
    pub title_width: i32,
    pub album: i32,
    pub album_width: i32,
    pub time: i32,
}
#[no_mangle]
pub extern "C" fn track_layout(width: i32) -> TrackLayout {
    let width = width.clamp(180, 16384);
    let time = width - 48;
    let title = 96;
    let album = if width >= 400 {
        (title + (time - title) * 2 / 3).max(216)
    } else {
        time
    };
    TrackLayout {
        art: 44,
        title,
        title_width: album - title - 12,
        album,
        album_width: (time - album - 12).max(0),
        time,
    }
}

/// A geometric file marker for local folders with no cover image. It never
/// replaces Spotify artwork. Rendered once per marker, not during scrolling.
/// # Safety
/// Output must point to length writable BGRA pixels.
#[no_mangle]
pub unsafe extern "C" fn folder_tile(seed: u32, ptr: *mut u32, length: usize) -> bool {
    if ptr.is_null() || !matches!(length, 6400 | 230400) {
        return false;
    }
    let colors = [
        (0xe5a647, 0x215955),
        (0x928de5, 0x39336a),
        (0xd96f56, 0x582940),
        (0x93bfc7, 0x264060),
        (0xc5cc91, 0x435841),
        (0xe0accc, 0x66418d),
    ];
    let scale: i32 = if length == 6400 { 1 } else { 6 };
    let side = 80 * scale;
    let (a, b) = colors[seed as usize % colors.len()];
    let pixels = core::slice::from_raw_parts_mut(ptr, length);
    for (i, p) in pixels.iter_mut().enumerate() {
        let x = i as i32 % side;
        let y = i as i32 / side;
        let front = match (seed / 6) % 4 {
            0 => x + y < side,
            1 => (x - side / 2).pow(2) + (y - side / 2).pow(2) < 900 * scale * scale,
            2 => (x - y + side) % (32 * scale) < 15 * scale,
            _ => (x - side).pow(2) + y * y < 4600 * scale * scale,
        };
        *p = 0xff000000 | if front { a } else { b };
    }
    true
}
#[test]
fn aligned() {
    for width in 320..2000 {
        let r = track_layout(width);
        assert!(r.title + r.title_width < r.album && r.album + r.album_width <= r.time);
    }
}

/// Layout of the desktop and compact player in device-independent pixels.
#[repr(C)]
pub struct PlayerLayout {
    pub width: i32,
    pub inset: i32,
    pub art: i32,
    pub play: i32,
    pub gap: i32,
    pub title: i32,
}
#[no_mangle]
pub extern "C" fn deck_layout(width: i32, height: i32) -> PlayerLayout {
    let width = crate::player_width(width, height);
    if width == 0 {
        return PlayerLayout {
            width,
            inset: 12,
            art: 0,
            play: 44,
            gap: 6,
            title: 16,
        };
    }
    PlayerLayout {
        width,
        inset: 24,
        art: (height - 352).clamp(160, width - 48),
        play: 48,
        gap: 12,
        title: 20,
    }
}

#[test]
fn reference_panel() {
    assert_eq!(deck_layout(1100, 740).art, 272);
    assert_eq!(deck_layout(600, 680).play, 44);
}

fn stamp(tag: &str) -> Option<u32> {
    let (m, tail) = tag.split_once(':')?;
    let (sec, part) = tail.split_once('.').unwrap_or((tail, ""));
    let seconds = sec.parse::<u32>().ok()?;
    if seconds >= 60 || part.len() > 3 || !part.bytes().all(|b| b.is_ascii_digit()) {
        return None;
    }
    let fraction = part.parse::<u32>().unwrap_or(0) * 10u32.pow(3 - part.len() as u32);
    m.parse::<u32>()
        .ok()?
        .checked_mul(60000)?
        .checked_add(seconds * 1000 + fraction)
}
/// LRC is only accepted for user-owned local audio. Multiple time tags
/// may share one line. Bound expansion for malformed or oversized input.
pub fn timed_lines(input: &str) -> String {
    use alloc::vec::Vec;
    use core::fmt::Write;
    let mut entries = Vec::new();
    let mut offset = 0i32;
    for raw in input.lines() {
        let mut line = raw.trim_start_matches('\u{feff}').trim();
        let mut times = Vec::new();
        while let Some((tag, rest)) = line.strip_prefix('[').and_then(|s| s.split_once(']')) {
            if let Some(value) = tag.strip_prefix("offset:") {
                offset = value.parse().unwrap_or(0);
            }
            if let Some(at) = stamp(tag) {
                times.push(at);
            }
            line = rest;
            if times.len() > 32 {
                return String::new();
            }
        }
        if line.len() > 1000 || line.is_empty() {
            continue;
        }
        for time in times {
            entries.push((time, line.trim()));
        }
        if entries.len() > 1200 {
            return String::new();
        }
    }
    entries.sort_unstable_by_key(|x| x.0);
    let mut result = String::new();
    for (ms, text) in entries {
        let at = (ms as i64 - offset as i64).clamp(0, i32::MAX as i64);
        let _ = writeln!(&mut result, "{at}\t{text}");
    }
    result
}
#[test]
fn lyric_timing() {
    assert_eq!(
        timed_lines("[offset:100]\n[00:02.25][00:01.5]B\n[00:00]A\n[00:61]bad"),
        "0\tA\n1400\tB\n2150\tB\n"
    );
    assert!(timed_lines("[500000:02]invalid").is_empty());
}

/// Compute the saturation-weighted mean from a separate 32×32 BGRA sample.
/// # Safety
/// The caller must supply 4096 readable bytes or a null pointer.
#[no_mangle]
pub unsafe extern "C" fn cover_color(sample: *const u8, len: usize) -> u32 {
    if sample.is_null() || len != 4096 {
        return 0x191414;
    }
    let mut sums = [0u32; 3];
    let mut total = 0u32;
    for px in core::slice::from_raw_parts(sample, len).as_chunks::<4>().0 {
        let weight = (px[0].max(px[1]).max(px[2]) - px[0].min(px[1]).min(px[2])) as u32 + 8;
        total += weight;
        for i in 0..3 {
            sums[i] += weight * px[i] as u32;
        }
    }
    (sums[2] / total) << 16 | (sums[1] / total) << 8 | (sums[0] / total)
}
#[test]
fn weighted_art() {
    let mut pixels = [128u8; 4096];
    unsafe {
        assert_eq!(cover_color(pixels.as_ptr(), 4096), 0x808080);
        for p in pixels[..2048].as_chunks_mut::<4>().0 {
            p.copy_from_slice(&[0, 0, 255, 255]);
        }
        assert!(cover_color(pixels.as_ptr(), 4096) >> 16 > 245);
        assert_eq!(cover_color(core::ptr::null(), 0), 0x191414);
    }
}
