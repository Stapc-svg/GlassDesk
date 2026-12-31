//! When something goes wrong: a widget whose code freezes GlassDesk, or a crash. GlassDesk starts again by itself, and what wasn't saved in the editors comes back.
use super::*;
use std::path::Path;

fn list(home: &Path) -> PathBuf { home.join("frozen.txt") }
fn keep(home: &Path, l: &[u64]) { let _ = fs::write(list(home), l.iter().map(|m| format!("{m:016x}\r\n")).collect::<String>()); }
/// The code that froze GlassDesk before. It doesn't run again by itself.
pub(super) fn read(home: &Path) { *code::FROZEN.lock().unwrap() = fs::read_to_string(list(home)).unwrap_or_default().lines().filter_map(|l| u64::from_str_radix(l.trim(), 16).ok()).collect(); }
/// Someone turned this widget on: it may try again.
pub(super) fn forgive(home: &Path, d: &Design) { let mut l = code::FROZEN.lock().unwrap(); if l.is_empty() { return } let (m, n) = (d.mark(), l.len()); l.retain(|x| *x != m); if l.len() != n { keep(home, &l) } }

/// Starts GlassDesk again. The new one waits until this one is gone. Not more than three times in ten minutes, so it can't go on forever.
pub(super) fn again(why: &str) -> bool {
    let now = chrono::Utc::now().timestamp(); let mut l: Vec<i64> = std::env::var("GLASSDESK_AGAIN").unwrap_or_default().split(',').filter_map(|t| t.parse().ok()).filter(|t| (0..600).contains(&(now - t))).collect(); if l.len() >= 3 { return false } l.push(now);
    let Ok(exe) = std::env::current_exe() else { return false }; std::process::Command::new(exe).args(["--again", why]).env("GLASSDESK_AGAIN", l.iter().map(|t| t.to_string()).collect::<Vec<_>>().join(",")).env_remove("GLASSDESK_DO").spawn().is_ok()
}

/// Watches the code of widgets. The script engine stops code that takes too long, but it can't while it's in the middle of one huge step, and everything waits for it.
/// After about seven seconds this writes down which code it was, starts GlassDesk again without it, and ends this one.
pub(super) fn watch(home: PathBuf, main: isize) {
    std::thread::spawn(move || {
        let (mut last, mut n) = (0, 0);
        loop {
            std::thread::sleep(Duration::from_secs(1)); let r = code::RUNS.load(Ordering::Acquire); let who = code::WHOSE.load(Ordering::Relaxed); if r % 2 == 1 && r == last && who != 0 { n += 1 } else { n = 0 } last = r; if n < 7 { continue }
            if let Ok(mut l) = code::FROZEN.try_lock() { if !l.contains(&who) { l.push(who); let k = l.len().saturating_sub(50); keep(&home, &l[k..]) } }
            let _ = fs::write(home.join("error.log"), format!("A widget froze GlassDesk ({who:016x})."));
            if again("frozen") { let h = home.clone(); let t = std::thread::spawn(move || { restore(&h); let n = NOTIFYICONDATAW { cbSize: std::mem::size_of::<NOTIFYICONDATAW>() as u32, hWnd: HWND(main as *mut _), uID: 1, ..Default::default() }; unsafe { let _ = Shell_NotifyIconW(NIM_DELETE, &n); } }); for _ in 0..20 { if t.is_finished() { break } std::thread::sleep(Duration::from_millis(100)) } }
            unsafe { let _ = windows::Win32::System::Threading::TerminateProcess(windows::Win32::System::Threading::GetCurrentProcess(), 1); }
        }
    });
}
