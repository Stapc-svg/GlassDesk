//! The clock for everything that moves: a message for each new picture the screen shows, as often as the screen can.
//! (A timer of Windows comes 64 times a second at most, and late when a lot happens.)
use super::*;
use std::sync::Condvar;
use windows::Win32::Graphics::Dwm::DwmFlush;

pub(super) const WM_FRAME: u32 = WM_APP + 40;
/// Windows that move now, and whether their last message is still on its way.
static LIST: Mutex<Vec<(isize, bool)>> = Mutex::new(vec![]);
static WAKE: Condvar = Condvar::new();
pub(super) fn start(h: HWND) {
    static ON: std::sync::Once = std::sync::Once::new();
    ON.call_once(|| { std::thread::spawn(|| loop {
        { let mut l = LIST.lock().unwrap(); while l.is_empty() { l = WAKE.wait(l).unwrap() } }
        // waits until the screen shows the next picture. Without a screen (remote control) it comes back at once
        let t = Instant::now(); let ok = unsafe { DwmFlush() }.is_ok(); if !ok || t.elapsed().as_micros() < 2500 { std::thread::sleep(Duration::from_millis(7)) }
        for (h, sent) in LIST.lock().unwrap().iter_mut() { if !*sent { *sent = unsafe { PostMessageW(Some(shell::hw(*h)), WM_FRAME, WPARAM(0), LPARAM(0)) }.is_ok() } }
        LIST.lock().unwrap().retain(|l| unsafe { IsWindow(Some(shell::hw(l.0))) }.as_bool());
    }); });
    let mut l = LIST.lock().unwrap(); let k = h.0 as isize; if !l.iter().any(|x| x.0 == k) { l.push((k, false)); WAKE.notify_one(); }
}
pub(super) fn stop(h: HWND) { LIST.lock().unwrap().retain(|l| l.0 != h.0 as isize) }
/// The picture is done, so the next message may come. The mouse and the keyboard get their turn in between.
pub(super) fn done(h: HWND) { if let Some(l) = LIST.lock().unwrap().iter_mut().find(|l| l.0 == h.0 as isize) { l.1 = false } }

/// Only in tests: how many pictures a movement had, how far apart they were, and how long one took to draw.
pub(super) fn note(home: &std::path::Path, t0: Instant, end: bool) {
    static ON: std::sync::OnceLock<bool> = std::sync::OnceLock::new(); if !*ON.get_or_init(|| std::env::var_os("GLASSDESK_HOME").is_some_and(|h| !h.is_empty())) { return }
    thread_local! { static L: RefCell<Vec<(Instant, f32)>> = const { RefCell::new(vec![]) }; }
    L.with(|l| { let mut l = l.borrow_mut(); l.push((t0, t0.elapsed().as_secs_f32() * 1000.0)); if !end && l.len() < 4000 { return }
        let gaps: Vec<f32> = l.windows(2).map(|w| (w[1].0 - w[0].0).as_secs_f32() * 1000.0).collect(); let n = gaps.len().max(1) as f32;
        if gaps.len() > 5 { use std::io::Write; if let Ok(mut f) = fs::OpenOptions::new().create(true).append(true).open(home.join("frames.txt")) { let _ = writeln!(f, "{} pictures, {:.1} ms apart ({:.1} at most), {:.1} ms to draw ({:.1} at most)", l.len(), gaps.iter().sum::<f32>() / n, gaps.iter().copied().fold(0.0, f32::max), l.iter().map(|x| x.1).sum::<f32>() / l.len() as f32, l.iter().map(|x| x.1).fold(0.0, f32::max)); } } l.clear() })
}
