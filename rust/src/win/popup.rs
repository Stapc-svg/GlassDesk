//! Our own menus on Windows: a small glass window for each, until something is chosen or you click somewhere else.
use super::*;
use crate::{menu::{self, Do, Key, Line, Sheet}, shell};

struct Level { hwnd: HWND, m: Sheet, /** the corner of the glass, without the room for its shadow */ x: i32, y: i32, live: Option<Pixmap>, /** the line its own menu opened from */ open: Option<usize> }
struct State { levels: Vec<Level>, s: f32, look: Look, out: Option<String>, done: bool, born: Instant, start: POINT, mouse: POINT, moved: bool, /** the mouse rests on a line: its menu opens, or the open one closes */ rest: Option<Instant>, front: isize, last: Instant, /** the window that was in front before the menu */ was: isize }
thread_local! { static NOW: RefCell<Option<State>> = const { RefCell::new(None) }; }
fn state<R>(f: impl FnOnce(&mut State) -> R) -> Option<R> { NOW.with(|n| n.try_borrow_mut().ok().and_then(|mut n| n.as_mut().map(f))) }

/// Shows a menu at the mouse and waits for an answer.
pub(super) fn show(owner: HWND, lines: Vec<Line>) -> Option<Option<String>> {
    // one that's still open closes first
    if state(|s| s.done = true).is_some() { return Some(None) }
    let look = app(|a| { let mut l = a.look.clone(); l.tint = l.tint.max(0.5); l })?; let mut p = POINT::default(); unsafe { let _ = GetCursorPos(&mut p); } let s = os::scale_at(p.x, p.y);
    NOW.with(|n| *n.borrow_mut() = Some(State { levels: vec![], s, look, out: None, done: false, born: Instant::now(), start: p, mouse: p, moved: false, rest: None, front: 0, last: Instant::now(), was: shell::front() }));
    let (_, wa) = os::screen_at(p.x, p.y); let m = Sheet::new(lines, (wa.bottom - wa.top) as f32 / s - 8.0); let (w, h) = ((m.w * s) as i32, (m.h * s) as i32);
    // like every menu: to the right of the mouse and below it, or the other way where there's no room
    let x = if p.x + w > wa.right { (p.x - w).max(wa.left) } else { p.x }; let y = if p.y + h > wa.bottom { if p.y - h >= wa.top { p.y - h } else { (wa.bottom - h).max(wa.top) } } else { p.y };
    if !add(m, x, y) { NOW.with(|n| *n.borrow_mut() = None); return None }
    let first = state(|s| s.levels[0].hwnd)?;
    unsafe {
        let _ = SetForegroundWindow(first); if shell::front() != first.0 as isize { shell::steal(first) } let _ = SetFocus(Some(first)); let front = shell::front(); state(|s| s.front = front); SetCapture(first); SetTimer(Some(first), 1, 40, None);
        let mut q = MSG::default();
        while state(|s| !s.done).unwrap_or(false) { if !GetMessageW(&mut q, None, 0, 0).as_bool() { PostQuitMessage(q.wParam.0 as i32); break } let _ = TranslateMessage(&q); DispatchMessageW(&q); }
        let Some(s) = NOW.with(|n| n.borrow_mut().take()) else { return Some(None) }; let _ = ReleaseCapture(); for l in s.levels.iter().rev() { let _ = DestroyWindow(l.hwnd); }
        // the keyboard goes back to where it was
        if s.out.is_none() && shell::front() == first.0 as isize && !owner.is_invalid() { let _ = SetForegroundWindow(owner); } Some(s.out)
    }
}
/// The window that was in front before the menu opened.
pub(super) fn before() -> HWND { shell::hw(state(|s| s.was).unwrap_or(0)) }
/// Opens one more window with a menu in it.
fn add(m: Sheet, x: i32, y: i32) -> bool {
    unsafe {
        let me = os::GetModuleHandle(); RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskMenu"), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() });
        let Some(s) = state(|s| s.s) else { return false }; let r = RECT { left: x, top: y, right: x + (m.w * s) as i32, bottom: y + (m.h * s) as i32 };
        let live = app(|a| if live::can(&a.cfg) && !live::sign(r).is_empty() { a.live_now(live::MENU, r) } else { None }).flatten();
        let Ok(h) = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | if state(|s| !s.levels.is_empty()).unwrap_or(false) { WS_EX_NOACTIVATE } else { Default::default() }, w!("GlassDeskMenu"), w!("GlassDesk menu"), WS_POPUP, x, y, 10, 10, None, None, Some(me), None) else { return false };
        state(|s| s.levels.push(Level { hwnd: h, m, x, y, live, open: None })); let n = state(|s| s.levels.len() - 1).unwrap_or(0); draw(n); let _ = SetWindowPos(h, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); true
    }
}
/// The picture of the windows behind a menu came in a moment later.
pub(super) fn live_in() {
    for i in 0..state(|s| s.levels.len()).unwrap_or(0) { let Some(r) = state(|s| { let (l, k) = (&s.levels[i], s.s); RECT { left: l.x, top: l.y, right: l.x + (l.m.w * k) as i32, bottom: l.y + (l.m.h * k) as i32 } }) else { return }; if let Some(p) = live::take(live::MENU, r) { state(|s| s.levels[i].live = Some(p)); draw(i); return } }
}
fn draw(n: usize) {
    let Some(Some((h, c, x, y))) = app(|a| state(|t| {
        let (l, s) = (t.levels.get(n)?, t.s); let round = Sheet::round(&t.look); let (w, h) = ((l.m.w * s) as i32, (l.m.h * s) as i32); let mut c = Canvas::new(l.m.w + 2.0 * menu::PAD, l.m.h + 2.0 * menu::PAD, s); (c.ox, c.oy) = (menu::PAD, menu::PAD); c.window_shadow(menu::PAD, round);
        let back = if t.look.solid { None } else if let Some(p) = &l.live { Some(glass::over(p, (w as f32, h as f32), [0.0, 0.0, w as f32, h as f32], &t.look, round * s, s)) } else { Some(a.back(RECT { left: l.x, top: l.y, right: l.x + w, bottom: l.y + h }, &t.look, round, s)) };
        l.m.draw(&mut c, &t.look, back.as_ref(), l.open); let p = (menu::PAD * s).round() as i32; Some((l.hwnd, c, l.x - p, l.y - p))
    })).map(Option::flatten) else { return };
    present(h, &c.px, x, y)
}
/// Closes every menu after this one.
fn cut(n: usize) {
    let Some(l) = state(|s| { let l: Vec<HWND> = if s.levels.len() > n + 1 { s.levels.drain(n + 1..).map(|l| l.hwnd).collect() } else { vec![] }; if let Some(l) = s.levels.get_mut(n) { l.open = None } l }) else { return };
    for h in l { unsafe { let _ = DestroyWindow(h); } } draw(n)
}
/// Opens the menu of a line, next to it.
fn open(n: usize, i: usize, keys: bool) {
    if state(|s| s.levels.get(n).is_some_and(|l| l.open == Some(i))).unwrap_or(false) { return } cut(n);
    let Some(Some((m, x, y))) = state(|t| {
        let (l, s) = (t.levels.get_mut(n)?, t.s); let (_, wa) = os::screen_at(l.x + 10, l.y + 10); let mut m = Sheet::new(l.m.lines[i].sub.clone()?, (wa.bottom - wa.top) as f32 / s - 8.0); l.open = Some(i); if keys { m.key(Key::Home, false); }
        let (w, h, r) = ((m.w * s) as i32, (m.h * s) as i32, l.m.row(i)); let (a, b) = (l.x + ((l.m.w - 4.0) * s) as i32, l.x - w + (4.0 * s) as i32); let x = if l.m.rtl { if b >= wa.left { b } else { a.min(wa.right - w) } } else if a + w <= wa.right { a } else { b.max(wa.left) };
        Some((m, x, (l.y + ((r[1] - 6.0) * s) as i32).min(wa.bottom - h).max(wa.top)))
    }) else { return };
    add(m, x, y); draw(n)
}
/// Which menu a place on the screen is in, and where in it.
fn at(p: POINT) -> Option<(usize, f32, f32)> { state(|s| s.levels.iter().enumerate().rev().find_map(|(i, l)| { let (x, y) = ((p.x - l.x) as f32 / s.s, (p.y - l.y) as f32 / s.s); l.m.inside(x, y).then_some((i, x, y)) })).flatten() }
fn end(out: Option<String>) { state(|s| { s.out = out; s.done = true }); }
fn over(p: POINT) {
    // Windows says "the mouse moved" also when a window under it changed. That's not a move, and the keyboard would lose its line
    if state(|s| std::mem::replace(&mut s.mouse, p) == p).unwrap_or(true) { return }
    state(|s| if (p.x - s.start.x).abs() + (p.y - s.start.y).abs() > 3 { s.moved = true });
    let new = match at(p) { Some((n, x, y)) => { let Some((old, now, open)) = state(|s| { let l = &mut s.levels[n]; let o = l.m.at; l.m.at = l.m.hit(x, y); (o, l.m.at, l.open) }) else { return }; if old != now { draw(n); state(|s| s.rest = Some(Instant::now())); } let _ = open; Some(n) } None => None };
    // a line isn't lit any more when the mouse left it, unless its own menu is open
    for i in 0..state(|s| s.levels.len()).unwrap_or(0) { if Some(i) != new && state(|s| { let l = &mut s.levels[i]; let was = l.m.at.is_some() && l.m.at != l.open; if was { l.m.at = l.open } was }).unwrap_or(false) { draw(i) } }
}
fn pick(d: Do, n: usize, keys: bool) { match d { Do::Nothing => draw(n), Do::Close => if n == 0 { end(None) } else { cut(n - 1) }, Do::Open(i) => open(n, i, keys), Do::Choose(c) => end(Some(c)) } }

extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        let here = || { let mut p = POINT { x: (lp.0 & 0xffff) as i16 as i32, y: (lp.0 >> 16 & 0xffff) as i16 as i32 }; let _ = ClientToScreen(h, &mut p); p };
        let last = || state(|s| s.levels.len().saturating_sub(1)).unwrap_or(0);
        match m {
            WM_MOUSEMOVE => { SetCursor(LoadCursorW(None, IDC_ARROW).ok()); over(here()) }
            WM_LBUTTONDOWN | WM_RBUTTONDOWN | WM_MBUTTONDOWN => { if at(here()).is_none() { end(None) } else { state(|s| s.moved = true); } }
            // the button that opened it may still go up: that isn't a choice yet
            WM_LBUTTONUP | WM_RBUTTONUP => if let Some((n, x, y)) = at(here()) { if state(|s| s.moved || s.born.elapsed().as_millis() > 400).unwrap_or(false) { if let Some(d) = state(|s| { let m = &s.levels[n].m; m.hit(x, y).map(|i| m.click(i)) }).flatten() { pick(d, n, false) } } },
            WM_MOUSEWHEEL => { let mut p = POINT::default(); let _ = GetCursorPos(&mut p); let d = (wp.0 >> 16) as i16 as f32; if let Some((n, _, _)) = at(p) { if state(|s| s.levels[n].m.wheel(-d / 120.0 * 60.0)).unwrap_or(false) { draw(n) } } }
            WM_KEYDOWN | WM_SYSKEYDOWN => {
                let n = last(); let rtl = state(|s| s.levels.first().is_some_and(|l| l.m.rtl)).unwrap_or(false); let k = match wp.0 { 27 => { if n == 0 { end(None) } else { cut(n - 1) } return LRESULT(0) } 18 | 91 | 92 | 93 | 121 => { end(None); return LRESULT(0) } 38 => Key::Up, 40 => Key::Down, 36 => Key::Home, 35 => Key::End, 13 | 32 => Key::Enter, 39 => if rtl { Key::Out } else { Key::In }, 37 => if rtl { Key::In } else { Key::Out }, _ => return LRESULT(0) };
                state(|s| s.rest = None); if let Some(d) = state(|s| s.levels.get_mut(n).map(|l| l.m.key(k, n == 0))).flatten() { pick(d, n, true) }
            }
            WM_CHAR => { let n = last(); if let Some(c) = char::from_u32(wp.0 as u32).filter(|c| c.is_alphanumeric()) { if let Some(d) = state(|s| s.levels.get_mut(n).map(|l| l.m.key(Key::Letter(c), n == 0))).flatten() { pick(d, n, true) } } }
            WM_TIMER => {
                // another app came to the front: a menu doesn't stay
                let f = shell::front(); if state(|s| f != s.front && !s.levels.iter().any(|l| l.hwnd.0 as isize == f)).unwrap_or(false) { end(None); return LRESULT(0) }
                // the dock and the bar are in front of everything too: the menus stay over them
                if state(|s| { let l = s.last.elapsed().as_millis() > 180; if l { s.last = Instant::now() } l }).unwrap_or(false) { for l in state(|s| s.levels.iter().map(|l| l.hwnd).collect::<Vec<_>>()).unwrap_or_default() { let _ = SetWindowPos(l, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } }
                // the mouse rested on a line for a moment
                let Some(true) = state(|s| s.rest.is_some_and(|t| t.elapsed().as_millis() > 170)) else { return LRESULT(0) }; state(|s| s.rest = None);
                let mut p = POINT::default(); let _ = GetCursorPos(&mut p); if let Some((n, _, _)) = at(p) { let Some((now, is, open_now)) = state(|s| { let l = &s.levels[n]; (l.m.at, l.m.at.is_some_and(|i| l.m.lines[i].sub.is_some()), l.open) }) else { return LRESULT(0) }; if now != open_now { if let Some(i) = now.filter(|_| is) { open(n, i, false) } else if open_now.is_some() && now.is_some() { cut(n) } } }
            }
            WM_ACTIVATE if wp.0 & 0xffff == 0 => { let to = lp.0; if state(|s| !s.levels.iter().any(|l| l.hwnd.0 as isize == to)).unwrap_or(false) { end(None); let _ = PostMessageW(Some(h), WM_NULL, WPARAM(0), LPARAM(0)); } }
            WM_CAPTURECHANGED => { let to = lp.0; if to != 0 && state(|s| !s.levels.iter().any(|l| l.hwnd.0 as isize == to)).unwrap_or(false) { end(None) } }
            WM_SETCURSOR => { SetCursor(LoadCursorW(None, IDC_ARROW).ok()); return LRESULT(1) }
            WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize),
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
