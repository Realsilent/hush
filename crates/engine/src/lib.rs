#![cfg_attr(all(feature = "compact", not(test)), no_std)]
extern crate alloc;
mod ui;
use alloc::{
    collections::{BTreeSet, VecDeque},
    ffi::CString,
    string::String,
    vec,
    vec::Vec,
};
#[cfg(all(feature = "compact", not(test)))]
mod runtime {
    use core::alloc::{GlobalAlloc, Layout};
    struct Heap;
    #[link(name = "msvcrt")]
    extern "C" {
        fn _aligned_malloc(size: usize, alignment: usize) -> *mut u8;
        fn _aligned_free(ptr: *mut u8);
        fn abort() -> !;
    }
    // Pair all allocations with the same Windows CRT, including over-aligned layouts.
    unsafe impl GlobalAlloc for Heap {
        unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
            _aligned_malloc(layout.size(), layout.align().max(8))
        }
        unsafe fn dealloc(&self, p: *mut u8, _: Layout) {
            _aligned_free(p)
        }
    }
    #[global_allocator]
    static ALLOC: Heap = Heap;
    // Abort-only DLL. Never unwind through the FFI boundary.
    #[no_mangle]
    pub extern "C" fn rust_eh_personality() -> ! {
        unsafe { abort() }
    }
    #[panic_handler]
    fn panic(_: &core::panic::PanicInfo) -> ! {
        unsafe { abort() }
    }
}
fn near(a: &str, b: &str) -> bool {
    let mut a = a.chars().peekable();
    let mut b = b.chars().peekable();
    let mut changed = false;
    while a.peek().is_some() || b.peek().is_some() {
        if a.peek() == b.peek() {
            a.next();
            b.next();
            continue;
        }
        if changed {
            return false;
        }
        changed = true;
        match a.clone().count().cmp(&b.clone().count()) {
            core::cmp::Ordering::Greater => {
                a.next();
            }
            core::cmp::Ordering::Less => {
                b.next();
            }
            _ => {
                a.next();
                b.next();
            }
        }
    }
    true
}
fn search<'a>(items: impl Iterator<Item = &'a str>, q: &str) -> Vec<&'a str> {
    let query = q.to_lowercase();
    let mut exact = vec![];
    let mut fuzzy = vec![];
    for item in items {
        let s = item.to_lowercase();
        if query.split_whitespace().all(|w| s.contains(w)) {
            exact.push(item)
        } else if query.chars().count() >= 4
            && s.split(|c: char| !c.is_alphanumeric())
                .any(|w| near(w, &query))
        {
            fuzzy.push(item)
        }
    }
    exact.extend(fuzzy);
    exact
}
fn artist(s: &str) -> String {
    let (folder, file) = s.rsplit_once(['\\', '/']).unwrap_or(("", s));
    file.split_once(" - ")
        .map_or(folder, |x| x.0)
        .to_lowercase()
}
fn shuffle(v: &mut [&str], mut seed: u64, gap: usize) {
    for i in (1..v.len()).rev() {
        seed ^= seed << 13;
        seed ^= seed >> 7;
        seed ^= seed << 17;
        v.swap(i, seed as usize % (i + 1))
    }
    if gap == 0 {
        return;
    }
    let mut recent = VecDeque::new();
    for i in 0..v.len() {
        if let Some(j) = (i..v.len().min(i + 64)).find(|&j| !recent.contains(&artist(v[j]))) {
            v.swap(i, j)
        }
        recent.push_back(artist(v[i]));
        if recent.len() > gap {
            recent.pop_front();
        }
    }
}
fn run(op: u32, input: &str, seed: u64) -> String {
    let (arg, list) = input.split_once('\n').unwrap_or((input, ""));
    let mut seen = BTreeSet::new();
    match op {
        3 => ui::navigation(arg),
        4 => ui::timed_lines(list),
        1 => search(list.lines(), arg).join("\n"),
        2 => {
            let mut v: Vec<_> = list
                .lines()
                .filter(|x| seen.insert(x.to_lowercase()))
                .collect();
            shuffle(
                &mut v,
                seed.max(1),
                arg.parse::<usize>().unwrap_or(0).min(20),
            );
            v.join("\n")
        }
        _ => String::new(),
    }
}
/// # Safety
/// Input must reference len readable bytes for this call. Release the result once with release.
#[no_mangle]
pub unsafe extern "C" fn engine(
    op: u32,
    data: *const u8,
    len: usize,
    seed: u64,
) -> *mut core::ffi::c_char {
    let s = String::from_utf8_lossy(core::slice::from_raw_parts(data, len));
    CString::new(run(op, &s, seed))
        .unwrap_or_default()
        .into_raw()
}
/// # Safety
/// ptr must be a live pointer returned by engine.
#[no_mangle]
pub unsafe extern "C" fn release(ptr: *mut core::ffi::c_char) {
    drop(CString::from_raw(ptr))
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn typo() {
        assert_eq!(run(1, "silnt\nsilent.wav\nother.wav", 0), "silent.wav")
    }
    #[test]
    fn large() {
        let s = (0..12000)
            .map(|i| format!("{} - {i}", i % 50))
            .collect::<Vec<_>>()
            .join("\n");
        let result = run(2, &format!("3\n{s}\n0 - 0"), 42);
        assert_eq!(result.lines().collect::<BTreeSet<_>>().len(), 12000);
        let a = result.lines().take(100).map(artist).collect::<Vec<_>>();
        assert!(a
            .windows(4)
            .all(|w| w.iter().collect::<BTreeSet<_>>().len() == 4))
    }
    #[test]
    fn repeatable() {
        assert_eq!(run(2, "0\na\nb\nc", 123), run(2, "0\na\nb\nc", 123))
    }
}

#[no_mangle]
pub extern "C" fn player_width(width: i32, height: i32) -> i32 {
    if width < 820 || height < 550 {
        0
    } else {
        320
    }
}
#[test]
fn responsive() {
    assert_eq!(player_width(720, 700), 0);
    assert_eq!(player_width(1120, 700), 320);
    assert_eq!(player_width(1100, 420), 0);
}
