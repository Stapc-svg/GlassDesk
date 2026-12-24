//! Live glass: when windows are behind the dock or behind something that opened, the glass is made from them too, not only from your wallpaper.
//! Each window is asked to draw itself small, beside the app. Nothing is kept or sent, and pictures of the screen are never taken.
use super::*;
use std::sync::atomic::AtomicBool;

pub(super) const DOCK: u8 = 0;
pub(super) const OVER: u8 = 1;
const SMALL: f32 = 4.0; // the glass is blurred anyway
type Done = (u8, RECT, Pixmap);
static OUT: Mutex<Vec<Done>> = Mutex::new(vec![]);
static BUSY: [AtomicBool; 2] = [AtomicBool::new(false), AtomicBool::new(false)];

/// Is this kind of glass wanted?
pub(super) fn can(c: &Cfg) -> bool { c.on("RealGlass", true) && !c.on("LowPower", false) }
/// The windows over a part of the screen, the one in front first, and nothing that another one hides completely.
fn over(r: RECT) -> Vec<(isize, RECT)> {
    let mut l = vec![];
    for w in shell::windows() { if w.small { continue } let q = shell::bounds(shell::hw(w.h)); if q.left < r.right - 2 && q.right > r.left + 2 && q.top < r.bottom - 2 && q.bottom > r.top + 2 { l.push((w.h, q)); if q.left <= r.left && q.right >= r.right && q.top <= r.top && q.bottom >= r.bottom || l.len() == 5 { break } } }
    l
}
/// What stands there now, as a word. When it changes, the glass has to be made again.
pub(super) fn sign(r: RECT) -> String { over(r).iter().map(|w| format!("{}:{:?};", w.0, w.1)).collect() }
fn make(back: Pixmap, area: RECT) -> Pixmap {
    let mut out = back; let z = |v: i32| v as f32 / SMALL;
    for (h, r) in over(area).into_iter().rev() {
        let h = shell::hw(h); if unsafe { IsHungAppWindow(h) }.as_bool() { continue } let Some(p) = os::window_picture(h, 640) else { continue };
        let (sx, sy) = (z(r.right - r.left) / p.width() as f32, z(r.bottom - r.top) / p.height() as f32); let (x, y) = (z(r.left - area.left), z(r.top - area.top));
        let clip = tiny_skia::Rect::from_ltrb(z(r.left - area.left), z(r.top - area.top), z(r.right - area.left), z(r.bottom - area.top)); let Some(clip) = clip else { continue };
        let paint = tiny_skia::Paint { shader: tiny_skia::Pattern::new(p.as_ref(), tiny_skia::SpreadMode::Pad, tiny_skia::FilterQuality::Bilinear, 1.0, tiny_skia::Transform::from_row(sx, 0.0, 0.0, sy, x, y)), ..Default::default() }; out.fill_rect(clip, &paint, tiny_skia::Transform::identity(), None);
    }
    gfx::blur(&mut out, 6); out
}
impl App {
    /// Starts making the glass for a place on the screen. The answer comes with a message.
    pub(super) fn live_ask(&self, who: u8, area: RECT) -> bool {
        if BUSY[who as usize].swap(true, Ordering::Relaxed) { return false }
        let full = self.glass(area); let (w, h) = ((full.width() as f32 / SMALL).ceil().max(1.0) as u32, (full.height() as f32 / SMALL).ceil().max(1.0) as u32); let back = gfx::shrink(&full, 0, 0, full.width(), full.height(), w, h); let main = self.main.0 as isize;
        std::thread::spawn(move || { let p = make(back, area); { let mut o = OUT.lock().unwrap(); o.retain(|d| d.0 != who); o.push((who, area, p)); } BUSY[who as usize].store(false, Ordering::Relaxed); unsafe { let _ = PostMessageW(Some(shell::hw(main)), WM_DO, WPARAM(15), LPARAM(0)); } }); true
    }
    /// The finished glass for a place, as big as it.
    fn live_take(who: u8, area: RECT) -> Option<Pixmap> { let mut o = OUT.lock().unwrap(); let i = o.iter().position(|d| d.0 == who)?; let d = o.remove(i); (d.1 == area).then(|| gfx::shrink(&d.2, 0, 0, d.2.width(), d.2.height(), (area.right - area.left) as u32, (area.bottom - area.top) as u32)) }
    /// Waits a moment for it, so what opens has the right glass from the start.
    pub(super) fn live_now(&self, who: u8, area: RECT) -> Option<Pixmap> { if !self.live_ask(who, area) { return None } let t = Instant::now(); while t.elapsed().as_millis() < 90 { if !BUSY[who as usize].load(Ordering::Relaxed) { return Self::live_take(who, area) } std::thread::sleep(Duration::from_millis(3)) } None }
    pub(super) fn live_in(&mut self) {
        if let Some(a) = self.dock.as_ref().map(|k| k.area()) { if let Some(p) = Self::live_take(DOCK, a) { if let Some(k) = &mut self.dock { let new = k.live.as_ref().is_none_or(|o| o.data() != p.data()); k.live = Some(p); k.calm = !new; if new { self.dock_wake() } } } }
        if let Some(a) = self.over.as_ref().map(|o| o.area()) { if let Some(p) = Self::live_take(OVER, a) { if let Some(o) = &mut self.over { o.live = Some(p); o.fresh() } self.over_draw() } }
    }
}
/// A picture with nothing in it: you look right through the glass.
pub(super) fn empty() -> Pixmap { Pixmap::new(1, 1).unwrap() }
