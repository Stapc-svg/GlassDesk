//! A widget in one of our windows: the code editor, the Studio and the marketplace. It moves, answers the mouse and lets you drag things in it, like on the desktop.
use crate::{code::{Design, Did, Mouse, Net, Widget, World}, gfx::*, sheet::Ev};
use std::{rc::Rc, time::Instant};
use tiny_skia::Pixmap;

#[derive(Clone, Copy)]
enum Held { No, Tap(f32, f32), Pull }
pub struct Player { pub w: Widget, /** the part of the page it's in, and the part that's painted again when it moves */ pub stage: [f32; 4], pub area: [f32; 4], /** its corner, and how big it is */ pub at: [f32; 3], held: Held, soon: bool, pull: Option<(f32, f32)>, pub last: Instant, /** how long a picture takes, in milliseconds */ pub cost: f32, /** what print() said since the last time, and how often */ pub said: Vec<(String, u32)>, /** how many pictures there were in the last second */ pub pace: f32, back: Option<([i32; 7], Pixmap)> }
impl Player {
    pub fn new(d: Design, net: Rc<dyn Net>) -> Player { Player { w: Widget::new(d, net), stage: [0.0; 4], area: [0.0; 4], at: [0.0, 0.0, 1.0], held: Held::No, soon: false, pull: None, last: Instant::now(), cost: 4.0, said: vec![], pace: 0.0, back: None } }
    fn go(&mut self, w: Option<&World>, d: Did) { self.w.go(w, d); self.hear() }
    /// Keeps what print() said. The same words again only count up.
    fn hear(&mut self) { for t in std::mem::take(&mut self.w.log) { match self.said.iter_mut().rev().take(6).find(|s| s.0 == t) { Some(s) => s.1 += 1, None => self.said.push((t, 1)) } } let n = self.said.len(); if n > 200 { self.said.drain(..n - 200); } }
    /// Puts it in the middle of a part of the page, `most` times as big at most, with this much room around it.
    pub fn place(&mut self, area: [f32; 4], most: f32, (mx, my): (f32, f32)) { let (w, h) = (self.w.d.w, self.w.d.h); let z = most.min((area[2] - mx) / w).min((area[3] - my) / h).max(0.1); self.stage = area; self.area = area; self.at = [(area[0] + (area[2] - w * z) / 2.0).round(), (area[1] + (area[3] - h * z) / 2.0).round(), z] }
    /// Only the widget itself is painted again, not what's around it.
    pub fn tight(&mut self) { let z = self.at[2]; self.area = [self.at[0], self.at[1], self.w.d.w * z, self.w.d.h * z] }
    /// A place on the page, seen from the widget.
    pub fn unit(&self, x: f32, y: f32) -> (f32, f32) { ((x - self.at[0]) / self.at[2], (y - self.at[1]) / self.at[2]) }
    pub fn over(&self, x: f32, y: f32) -> bool { let (a, b) = self.unit(x, y); a >= 0.0 && b >= 0.0 && a < self.w.d.w && b < self.w.d.h }
    /// Something under the mouse can be clicked or dragged.
    pub fn hand(&self, x: f32, y: f32) -> bool { let (a, b) = self.unit(x, y); self.over(x, y) && (self.w.hit(a, b) || self.w.grabs(a, b)) }
    /// Runs the code again, with what the PC looks like now.
    pub fn run(&mut self, world: &World) { self.go(Some(world), Did::Nothing); self.soon = true }
    fn mouse(&mut self, at: Option<(f32, f32)>, down: Option<bool>) {
        let old = self.w.mouse; let was = old.map(|m| m.at); self.w.mouse = at.map(|at| Mouse { at, from: if down == Some(true) { at } else { old.map_or(at, |m| m.from) }, down: down.unwrap_or(old.is_some_and(|m| m.down)) });
        if self.w.cares(was, at) || old.map(|m| m.down) != self.w.mouse.map(|m| m.down) && !self.w.taps.is_empty() { self.soon = true }
    }
    /// Follows the mouse. True: this was for the widget and for nothing else on the page.
    pub fn on(&mut self, v: Ev, world: &World) -> bool {
        match v {
            Ev::Over(x, y) => { let p = self.unit(x, y); let at = self.over(x, y).then_some(p); self.mouse(at, Some(false)); false }
            Ev::Leave => { self.mouse(None, Some(false)); false }
            Ev::Down(x, y, _) | Ev::Twice(x, y) => {
                if !self.over(x, y) { return false } let (a, b) = self.unit(x, y); self.mouse(Some((a, b)), Some(true));
                if self.w.grabs(a, b) { self.held = Held::Pull; self.go(Some(world), Did::Grab(a, b)); self.soon = true } else if self.w.hit(a, b) { self.held = Held::Tap(a, b) } else { self.held = Held::No; return false } true
            }
            Ev::Drag(x, y) => {
                let p = self.unit(x, y);
                match self.held {
                    Held::No => return false,
                    // a list is pulled by the things in it
                    Held::Tap(a, b) => { self.mouse(Some(p), None); if (p.0 - a).abs() + (p.1 - b).abs() > 6.0 && self.w.grabs_under(a, b) { self.held = Held::Pull; self.go(Some(world), Did::Grab(a, b)); self.pull = Some(p) } }
                    Held::Pull => { if let Some(m) = &mut self.w.mouse { m.at = p } self.pull = Some(p) }
                } true
            }
            Ev::Up(x, y) => {
                let p = self.unit(x, y); let held = std::mem::replace(&mut self.held, Held::No); let at = self.over(x, y).then_some(p); self.mouse(at, Some(false)); self.pull = None;
                match held { Held::No => return false, Held::Tap(a, b) => if (p.0 - a).abs() + (p.1 - b).abs() < 24.0 { self.go(Some(world), Did::Tap(a, b)) }, Held::Pull => self.go(Some(world), Did::Drop(p.0, p.1)) } self.soon = true; true
            }
            Ev::Wheel(x, y, by) => { let (a, b) = self.unit(x, y); let mine = self.over(x, y) && self.w.rolls(a, b); if mine { self.go(Some(world), Did::Wheel(a, b, by / 72.0)); self.soon = true } mine }
            _ => false,
        }
    }
    /// The answer to a question the widget asked.
    pub fn answer(&mut self, t: &str, world: &World) { self.go(Some(world), Did::Answer(t)); self.soon = true }
    /// What it wants to do since the last time: open a page, ask something.
    pub fn acts(&mut self) -> Vec<(String, String)> { std::mem::take(&mut *self.w.acts.borrow_mut()) }
    /// In how many milliseconds it needs another picture. None: it stays the way it is.
    pub fn wants(&self) -> Option<f32> { if self.soon || self.pull.is_some() { return Some(0.0) } let ms = self.w.wants()?.max(13.0).max(self.cost * 1.7); Some((ms - self.last.elapsed().as_secs_f32() * 1000.0).max(0.0)) }
    /// The next moment, if it's time for it. Then it has to be painted.
    pub fn step(&mut self) -> bool {
        if self.wants().is_none_or(|ms| ms > 2.5) { return false } let gap = self.last.elapsed().as_secs_f32(); self.pace += ((1.0 / gap.max(0.001)).min(240.0) - self.pace) * if gap > 0.5 { 1.0 } else { 0.1 }; self.last = Instant::now(); self.soon = false;
        match self.pull.take() { Some(p) => self.go(None, Did::Pull(p.0, p.1)), None => if !self.w.only_fades() { self.go(None, Did::Nothing) } } true
    }
    /// The widget, and what's behind it. `back` paints that in the page's own places; it only has to when the size changes.
    pub fn paint(&mut self, c: &mut Canvas, world: &World, back: &dyn Fn(&mut Canvas)) {
        let t0 = Instant::now(); let (a, z, s) = (self.area, self.at[2], c.s); let key = [a[2] * s, a[3] * s, s * 1000.0, self.w.d.w * z * 10.0, self.w.d.h * z * 10.0, self.at[0] - a[0], self.stage[2]].map(|v| v as i32);
        if self.back.as_ref().is_none_or(|b| b.0 != key) { let mut t = Canvas::new(a[2], a[3], s); t.ox = -a[0]; t.oy = -a[1]; back(&mut t); self.back = Some((key, t.px)) }
        let to = |c: &Canvas, x: f32, y: f32| (((x + c.ox) * s).round() as i32, ((y + c.oy) * s).round() as i32); let (x, y) = to(c, a[0], a[1]); c.stamp(&self.back.as_ref().unwrap().1, x, y);
        let mut t = Canvas::new(self.w.d.w, self.w.d.h, s * z); self.w.draw(&mut t, world); let (x, y) = to(c, self.at[0], self.at[1]); c.px.draw_pixmap(x, y, t.px.as_ref(), &Default::default(), Default::default(), None);
        let ms = t0.elapsed().as_secs_f32() * 1000.0; self.cost += (ms - self.cost) * 0.25
    }
    /// The same on your wallpaper, for the editors.
    pub fn show(&mut self, c: &mut Canvas, world: &World, wall: Option<&Pixmap>) {
        let ([x, y, w, h], [a, b, z]) = (self.area, self.at); let (ww, hh) = (self.w.d.w * z, self.w.d.h * z);
        self.paint(c, world, &|c| { match wall { Some(p) => c.image(p, x, y, w, h, 0.0, false, 1.0), None => c.rect(x, y, w, h, 0.0, &Brush::across(vec![[60.0, 66.0, 140.0, 1.0], [150.0, 80.0, 150.0, 1.0]], 60.0, x, y, w, h)) } c.shadow(a, b, ww, hh, 24.0 * z, 15.0, 0.4) })
    }
}
