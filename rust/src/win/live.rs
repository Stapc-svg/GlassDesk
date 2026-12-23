//! Live glass: when a window is behind the dock or behind something that opened, Windows itself blurs it. GlassDesk never sees what's on your screen.
use super::*;
use windows::Win32::System::LibraryLoader::GetProcAddress;

pub(super) struct Back { hwnd: HWND, said: String }
#[repr(C)] struct Accent { state: u32, flags: u32, color: u32, step: u32 }
#[repr(C)] struct Data { what: u32, data: *mut Accent, size: usize }
type Set = unsafe extern "system" fn(HWND, *mut Data) -> BOOL;
fn set() -> Option<Set> { thread_local! { static F: Option<Set> = unsafe { GetModuleHandleW(w!("user32.dll")).ok().and_then(|l| GetProcAddress(l, s!("SetWindowCompositionAttribute"))).map(|f| std::mem::transmute::<unsafe extern "system" fn() -> isize, Set>(f)) } } F.with(|f| *f) }
use windows::Win32::System::LibraryLoader::GetModuleHandleW;

impl Back {
    fn new() -> Option<Back> {
        let f = set()?;
        unsafe {
            let me = os::GetModuleHandle(); RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskBack"), hbrBackground: HBRUSH(GetStockObject(BLACK_BRUSH).0), ..Default::default() });
            let h = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TRANSPARENT, w!("GlassDeskBack"), w!("GlassDesk glass"), WS_POPUP, 0, 0, 1, 1, None, None, Some(me), None).ok()?;
            let mut a = Accent { state: 3, flags: 0, color: 0, step: 0 }; let ok = f(h, &mut Data { what: 19, data: &mut a, size: std::mem::size_of::<Accent>() }).as_bool(); let b = Back { hwnd: h, said: String::new() }; ok.then_some(b)
        }
    }
    /// Puts it right under a window, in the shape of these rounded boxes (in its pixels).
    fn put(&mut self, over: HWND, at: (i32, i32), size: (i32, i32), parts: &[[i32; 5]]) {
        let sign = format!("{at:?}{size:?}{parts:?}"); if sign == self.said { return } let new = self.said.is_empty(); self.said = sign;
        unsafe {
            let all = CreateRectRgn(0, 0, 0, 0); for p in parts { let one = CreateRoundRectRgn(p[0], p[1], p[2] + 1, p[3] + 1, p[4] * 2, p[4] * 2); CombineRgn(Some(all), Some(all), Some(one), RGN_OR); let _ = DeleteObject(one.into()); }
            SetWindowRgn(self.hwnd, Some(all), true); // the region belongs to Windows now
            let _ = SetWindowPos(self.hwnd, Some(over), at.0, at.1, size.0, size.1, SWP_NOACTIVATE | if new { SWP_SHOWWINDOW } else { Default::default() });
        }
    }
    fn hide(&mut self) { if !self.said.is_empty() { self.said.clear(); unsafe { let _ = ShowWindow(self.hwnd, SW_HIDE); } } }
}
impl std::ops::Drop for Back { fn drop(&mut self) { unsafe { let _ = DestroyWindow(self.hwnd); } } }
extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT { match m { WM_MOUSEACTIVATE => LRESULT(MA_NOACTIVATE as isize), WM_NCHITTEST => LRESULT(HTTRANSPARENT as isize), _ => unsafe { DefWindowProcW(h, m, wp, lp) } } }

/// Is this kind of glass there? Windows' "Transparency effects" have to be on, and the setting too.
pub(super) fn can(c: &crate::cfg::Cfg) -> bool {
    static LOOKED: Mutex<Option<(Instant, bool)>> = Mutex::new(None);
    if !c.on("RealGlass", true) || set().is_none() { return false }
    let mut l = LOOKED.lock().unwrap(); if let Some((_, b)) = l.filter(|l| l.0.elapsed().as_secs() < 20) { return b }
    let b = os::see_through(); *l = Some((Instant::now(), b)); b
}
/// Are any windows behind this part of the screen? Only then is the live glass needed: the wallpaper is known already.
pub(super) fn covered(r: RECT) -> bool { crate::shell::windows().iter().any(|w| !w.small && { let q = crate::shell::bounds(crate::shell::hw(w.h)); q.left < r.right - 2 && q.right > r.left + 2 && q.top < r.bottom - 2 && q.bottom > r.top + 2 }) }
/// Shows it under a window, or puts it away. False when it isn't there, so the wallpaper has to be used.
pub(super) fn sync(b: &mut Option<Back>, want: bool, over: HWND, at: (i32, i32), size: (i32, i32), parts: &[[i32; 5]]) {
    if !want || parts.is_empty() { if let Some(b) = b { b.hide() } return }
    if b.is_none() { *b = Back::new() } if let Some(b) = b { b.put(over, at, size, parts) }
}
/// A picture with nothing in it: the glass is behind the window.
pub(super) fn empty() -> Pixmap { Pixmap::new(1, 1).unwrap() }
/// A box in the window's own units as a part for the glass, a bit smaller so its hard edge hides under the bright line.
pub(super) fn part(r: [f32; 4], round: f32, s: f32) -> [i32; 5] { [(r[0] * s).ceil() as i32 + 1, (r[1] * s).ceil() as i32 + 1, ((r[0] + r[2]) * s).floor() as i32 - 1, ((r[1] + r[3]) * s).floor() as i32 - 1, ((round.min(r[2].min(r[3]) / 2.0)) * s) as i32 - 1] }
