//! Widgets that move: every new picture in time, the mouse over them, and dragging something in them.
//! Nothing moves when nobody can see it: behind other windows, in a full-screen game, in low power mode, or with Windows' battery saver.
use super::*;
use crate::code::{Did, Mouse};
use std::sync::atomic::AtomicBool;

/// Widgets may move.
pub(super) static ON: AtomicBool = AtomicBool::new(true);
/// The PC runs on its battery: what moves all by itself moves less often.
static BATTERY: AtomicBool = AtomicBool::new(false);
pub(super) const TIMER: usize = 7;

/// When a widget is due for its next picture. `cost`: how many milliseconds one takes on this PC.
pub(super) struct Go { due: Instant, began: Instant, clock: bool, timer: bool, cost: f32, asleep: bool, pull: Option<(f32, f32)>, soon: bool }
impl Default for Go { fn default() -> Go { let t = Instant::now(); Go { due: t, began: t, clock: false, timer: false, cost: 4.0, asleep: false, pull: None, soon: false } } }

impl App {
    /// Every second: may things move, and which widgets can't be seen now?
    pub(super) fn motion_check(&mut self) {
        let (battery, saver) = os::power(); BATTERY.store(battery, Ordering::Relaxed); // people who turned off the animations in Windows get still widgets, unless they turn them on in the settings here
        let on = self.cfg.on("LiveWidgets", os::animations()) && !self.cfg.on("LowPower", false) && !saver;
        if ON.swap(on, Ordering::Relaxed) != on { for i in 0..self.wins.len() { if matches!(self.wins[i].body, Body::Widget(_)) { self.paint(i) } } }
        if !self.wins.iter().any(|w| matches!(&w.body, Body::Widget(x) if x.wants().is_some())) { return }
        let quiet = self.hidden || os::busy_screen(); let front = ABOVE.load(Ordering::Relaxed) || PEEK.load(Ordering::Relaxed); let over: Vec<RECT> = if quiet || front { vec![] } else { shell::windows().iter().map(|w| shell::bounds(shell::hw(w.h))).collect() };
        for i in 0..self.wins.len() { let r = self.wins[i].rect(); let s = quiet || self.wins[i].id != "pop" && over.iter().any(|o| o.left <= r.left && o.top <= r.top && o.right >= r.right && o.bottom >= r.bottom); if s != self.wins[i].go.asleep { self.wins[i].go.asleep = s; if !s { self.wins[i].go.soon = true } self.pace(i) } }
    }
    /// Decides when a widget gets its next picture.
    pub(super) fn pace(&mut self, i: usize) {
        let hidden = self.hidden; let many = self.wins.iter().filter(|w| !w.go.asleep && matches!(&w.body, Body::Widget(x) if x.wants().is_some_and(|m| m < 500.0))).count().max(1) as f32; let w = &mut self.wins[i]; let Body::Widget(x) = &w.body else { return }; let g = &mut w.go;
        let wants = if g.soon || g.pull.is_some() { Some(0.0) } else if ON.load(Ordering::Relaxed) { x.wants() } else { None }; let wants = wants.filter(|_| !hidden && !g.asleep && !w.roll);
        let Some(ms) = wants else { if g.clock { g.clock = false; frames::stop(w.hwnd) } if g.timer { g.timer = false; unsafe { let _ = KillTimer(Some(w.hwnd), TIMER); } } return };
        // everything that moves all by itself may only take a small part of one processor core together. What you do yourself gets what it needs
        let share = if ms <= 0.0 || x.mouse.is_some() { 2.2 } else { (9.0 + 4.0 * (many - 1.0)) * if BATTERY.load(Ordering::Relaxed) { 2.5 } else { 1.0 } }; let gap = ms.max(13.0).max(g.cost * share); g.due = g.began + Duration::from_secs_f32(gap / 1000.0); let left = g.due.saturating_duration_since(Instant::now()).as_millis() as u32;
        if left < 45 { if g.timer { g.timer = false; unsafe { let _ = KillTimer(Some(w.hwnd), TIMER); } } if !g.clock { g.clock = true; frames::start(w.hwnd) } }
        else { if g.clock { g.clock = false; frames::stop(w.hwnd) } g.timer = true; unsafe { SetTimer(Some(w.hwnd), TIMER, left, None); } }
    }
    /// A picture soon, because the mouse did something.
    fn poke(&mut self, i: usize) { self.wins[i].go.soon = true; if !self.wins[i].go.clock { self.wins[i].go.clock = true; frames::start(self.wins[i].hwnd) } }
    /// It may be time for the next picture.
    pub(super) fn step(&mut self, h: HWND) {
        let Some(i) = self.find(h) else { frames::stop(h); return }; let now = Instant::now(); let g = &mut self.wins[i].go; if !g.soon && g.pull.is_none() && now < g.due && now + Duration::from_millis(2) < g.due { return }
        // the mouse can be much faster than the screen
        if now.duration_since(g.began).as_millis() < 7 { return }
        g.began = now; g.soon = false; let pull = g.pull.take(); let mut acts = vec![]; let id = self.wins[i].id.clone();
        if let Body::Widget(x) = &mut self.wins[i].body { match pull { Some((a, b)) => x.go(None, Did::Pull(a, b)), None => if !x.only_fades() { x.frame() } } acts = vet(&id, x, std::mem::take(&mut *x.acts.borrow_mut())); }
        self.draw_again(i); let ms = now.elapsed().as_secs_f32() * 1000.0; let g = &mut self.wins[i].go; g.cost += (ms - g.cost) * 0.2; frames::note(&self.home, now, !matches!(&self.wins[i].body, Body::Widget(x) if x.wants() == Some(0.0))); self.soon(acts, pull.is_some()); self.pace(i)
    }
    /// The mouse is somewhere over a widget, or gone.
    pub(super) fn mouse_at(&mut self, i: usize, at: Option<(f32, f32)>, down: Option<bool>) {
        let Body::Widget(x) = &mut self.wins[i].body else { return }; let old = x.mouse; let was = old.map(|m| m.at);
        x.mouse = at.map(|at| Mouse { at, from: if down == Some(true) { at } else { old.map_or(at, |m| m.from) }, down: down.unwrap_or(old.is_some_and(|m| m.down)) });
        if x.cares(was, at) || old.map(|m| m.down) != x.mouse.map(|m| m.down) && !x.taps.is_empty() { self.poke(i) } else if was.is_some() != at.is_some() && x.wants().is_some() { self.pace(i) }
    }
    /// Something in a widget is taken, pulled or let go.
    pub(super) fn grab(&mut self, i: usize, x: f32, y: f32) -> Later { self.mouse_at(i, Some((x, y)), Some(true)); self.happen(i, Did::Grab(x, y)) }
    pub(super) fn pull(&mut self, i: usize, x: f32, y: f32) { if let Body::Widget(q) = &mut self.wins[i].body { if let Some(m) = &mut q.mouse { m.at = (x, y) } } self.wins[i].go.pull = Some((x, y)); self.poke(i) }
    pub(super) fn let_go(&mut self, i: usize, x: f32, y: f32) -> Later { self.wins[i].go.pull = None; self.mouse_at(i, Some((x, y)), Some(false)); self.happen(i, Did::Drop(x, y)) }
    /// Tells a widget what happened, and shows what it looks like now. The answer is what it wants to do.
    pub(super) fn happen(&mut self, i: usize, did: Did) -> Later {
        let w = self.world_for(i); let id = self.wins[i].id.clone(); let mut acts = vec![]; if let Body::Widget(x) = &mut self.wins[i].body { x.go(Some(&w), did); acts = vet(&id, x, std::mem::take(&mut *x.acts.borrow_mut())) }
        self.after(i); self.draw(i); self.pace(i); if acts.is_empty() { Later::Nothing } else { Later::Acts(acts) }
    }
    /// What a widget wants to do without a click: a message when a timer is done. It's done a moment later, when nothing else happens.
    pub(super) fn soon(&mut self, mut l: Vec<(String, String)>, all: bool) { l.retain(|a| all && !matches!(a.0.as_str(), "ask" | "choose") || matches!(a.0.as_str(), "notify" | "bell")); if l.is_empty() { return } self.wishes.extend(l); unsafe { let _ = PostMessageW(Some(self.main), WM_DO, WPARAM(16), LPARAM(0)); } }
    /// The answer to a question a widget asked.
    pub(super) fn answer(&mut self, id: &str, t: &str) -> Later { match self.by(id) { Some(i) => self.happen(i, Did::Answer(t)), None => Later::Nothing } }
}
/// Widgets from other people can only do these things. Everything says who asked.
pub(super) fn vet(id: &str, x: &code::Widget, l: Vec<(String, String)>) -> Vec<(String, String)> {
    // blocks can also turn the few things on and off that a switch or a slider in the Studio can have
    let pc = |k: &str, v: &str| x.plays() && k == "sys" && matches!(v.split(':').next(), Some("vol" | "bright" | "dark" | "mute" | "wifi" | "bt"));
    l.into_iter().filter(|k| x.ours || pc(&k.0, &k.1) || matches!(k.0.as_str(), "open" | "playPause" | "nextSong" | "go" | "ask" | "choose" | "notify" | "sound")).map(|(k, v)| if matches!(k.as_str(), "go" | "ask" | "choose" | "notify") { let v = format!("{id}|{v}"); (k, v) } else { (k, v) }).collect()
}
/// ask(): a window to type in, with the name of the widget over it. Then the widget gets the words.
pub(super) fn question(v: &str) {
    let Some((id, q)) = v.split_once('|') else { return }; let Ok(q) = serde_json::from_str::<Value>(q) else { return }; let name = app(|a| a.name_of(id)).unwrap_or_default();
    if let Some(t) = os::ask(if name.is_empty() { "Widget" } else { &name }, q[0].as_str().unwrap_or(""), q[1].as_str().unwrap_or(""), q[2] == true) { if let Some(l) = app(|a| a.answer(id, &t)) { later(l) } }
}
/// choose(): a menu at the mouse. `v`: the list, and what it is now.
pub(super) fn choice(h: HWND, v: &str) -> Option<String> { let q: Value = serde_json::from_str(v).ok()?; let l: Vec<&str> = q[0].as_array()?.iter().filter_map(|t| t.as_str()).collect(); let mut m = os::Menu::new(); for (i, t) in l.iter().enumerate() { m.add(t, &i.to_string(), q[1] == **t); } l.get(m.show(h)?.parse::<usize>().ok()?).map(|t| t.to_string()) }
pub(super) fn chosen(h: HWND, v: &str) { let Some((id, q)) = v.split_once('|') else { return }; if let Some(t) = choice(h, q) { if let Some(l) = app(|a| a.answer(id, &t)) { later(l) } } }
/// notify(): a message from Windows, once a minute at most.
pub(super) fn tell(v: &str) {
    let Some((id, q)) = v.split_once('|') else { return }; let Ok(q) = serde_json::from_str::<Value>(q) else { return }; let (id, t, w) = (id.to_string(), q[0].as_str().unwrap_or("").to_string(), q[1].as_str().unwrap_or("").to_string());
    app(|a| { if a.told.get(&id).is_some_and(|t| t.elapsed().as_secs() < 60) { return } a.told.insert(id.clone(), Instant::now()); let name = a.name_of(&id); a.balloon(&if name.is_empty() || name == t { t.clone() } else { format!("{name}: {t}") }, if w.is_empty() { &t } else { &w }) });
}
