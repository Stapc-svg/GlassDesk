//! Windows with a page in them: the marketplace, the code editor, the Widget Studio, tidying up and the news. Here is what they share.
//! No Windows code: a page draws itself, gets what the mouse and the keys do, and answers with words ("copy:…") that `win/sheets.rs` does.
use crate::{cfg::Cfg, code::{Net, World}, fence::Look, gfx::*};
use std::rc::Rc;
use tiny_skia::Pixmap;

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Ev { Over(f32, f32), Drag(f32, f32), Down(f32, f32, bool), Up(f32, f32), Twice(f32, f32), Right(f32, f32), Wheel(f32, f32, f32), Key(u32, bool, bool), Letter(char), Leave, Tick, /** pressed with Ctrl */ Ctrl(f32, f32) }
/// The arrows with Alt come as keys of their own.
pub const ALT: u32 = 0x1000;
pub struct Host<'a> { pub dark: bool, pub accent: Rgba, pub look: &'a Look, /** the soft wallpaper behind the window */ pub behind: Option<&'a Pixmap>, pub cfg: &'a Cfg, pub icon: &'a dyn Fn(&str) -> Option<Rc<Pixmap>>, pub wall: Option<&'a Pixmap>, pub net: Rc<dyn Net>, pub world: &'a World }
pub trait Sheet {
    fn name(&self) -> String;
    /// How big it opens, and the smallest it can be.
    fn size(&self) -> [f32; 4];
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host);
    /// Something happened. True: draw it again. The words are for the app.
    fn on(&mut self, v: Ev, e: &Host) -> (bool, Vec<String>);
    /// 0 an arrow, 1 a hand, 2 for text, 3 for moving, 4 and 5 for making wider or taller.
    fn cursor(&self) -> u8 { 0 }
    /// The app's answer to something the page asked for.
    fn tell(&mut self, _what: &str, _value: &str, _e: &Host) {}
    /// Unsaved work: a question to ask before the window closes.
    fn unsaved(&self) -> Option<String> { None }
    /// For the editors: the widget's file name (empty: a new one) and the file, if nothing is wrong with it.
    fn doc(&self) -> (String, Option<String>) { (String::new(), None) }
    /// Unsaved work, as a file: it's kept every moment, so it comes back when GlassDesk or Windows closed without asking.
    fn draft(&self) -> Option<String> { None }
    fn entries(&self) -> Vec<crate::tidy::Entry> { vec![] }
    /// How often it wants to be woken up, in milliseconds.
    fn every(&self) -> u32 { 0 }
    /// In how many milliseconds something on it moves again. None: nothing moves.
    fn wants(&self) -> Option<f32> { None }
    /// Moves it, when it's time. The answer is the part of the page that has to be painted again, with `part`.
    fn step(&mut self) -> Option<[f32; 4]> { None }
    fn part(&mut self, _c: &mut Canvas, _e: &Host) {}
    /// It shows the volume, dark mode or something else of the PC.
    fn pc(&self) -> bool { false }
}

/// Colors of a page, and which button the mouse is on.
pub struct Kit { pub dark: bool, pub back: Rgba, pub side: Rgba, pub line: Rgba, pub ink: Rgba, pub sub: Rgba, pub fill: Rgba, pub blue: Rgba, pub on_blue: Rgba, pub red: Rgba, pub spots: Vec<([f32; 4], String)>, pub mouse: (f32, f32), held: Option<String>, clip: Option<[f32; 4]>, /** only a part of the page is painted again: its places are known already */ pub again: bool }
impl Default for Kit { fn default() -> Kit { let mut k = Kit { dark: true, back: WHITE, side: WHITE, line: WHITE, ink: WHITE, sub: WHITE, fill: WHITE, blue: WHITE, on_blue: WHITE, red: WHITE, spots: vec![], mouse: (-1.0, -1.0), held: None, clip: None, again: false }; k.start(&Look::plain(true, [124.0, 156.0, 255.0, 1.0])); k } }
fn inside(r: &[f32; 4], x: f32, y: f32) -> bool { x >= r[0] && y >= r[1] && x < r[0] + r[2] && y < r[1] + r[3] }
#[derive(Clone, Copy, PartialEq)]
pub enum Pill { Main, Plain, Red }
impl Kit {
    /// Takes over the colors of the theme.
    pub fn start(&mut self, l: &Look) {
        let p = |s: &str| hex(s).unwrap(); let (b, o) = crate::ui::deep(l.accent); let c = l.page(); (self.dark, self.blue, self.on_blue) = (l.dark, b, o); (self.back, self.side, self.line, self.fill) = (c.back, c.side, c.line, c.fill);
        (self.ink, self.sub, self.red) = if l.dark { (p("#F4F6FC"), p("#FFFFFFA8"), p("#FF6961")) } else { (p("#171A24"), p("#1C2238B0"), p("#D70015")) }; self.spots.clear(); self.clip = None
    }
    /// The same, and paints the back of the window.
    pub fn page(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) { self.start(e.look); e.look.ground(c, w, h, e.behind) }
    /// Spots from here on only count inside this box.
    pub fn within(&mut self, r: Option<[f32; 4]>) { self.clip = r }
    pub fn hot(&self, r: [f32; 4]) -> bool { inside(&r, self.mouse.0, self.mouse.1) && self.clip.is_none_or(|c| inside(&c, self.mouse.0, self.mouse.1)) }
    pub fn spot(&mut self, r: [f32; 4], cmd: &str) -> bool {
        if self.again { return self.hot(r) }
        let r = match self.clip { Some(c) => { let (x, y) = (r[0].max(c[0]), r[1].max(c[1])); [x, y, (r[0] + r[2]).min(c[0] + c[2]) - x, (r[1] + r[3]).min(c[1] + c[3]) - y] } None => r }; if r[2] <= 0.0 || r[3] <= 0.0 { return false }
        self.spots.push((r, cmd.into())); self.hot(r)
    }
    pub fn at(&self, x: f32, y: f32) -> Option<&str> { self.spots.iter().rev().find(|s| inside(&s.0, x, y)).map(|s| s.1.as_str()) }
    pub fn hand(&self) -> bool { self.at(self.mouse.0, self.mouse.1).is_some_and(|s| !s.is_empty()) }
    /// Follows the mouse. When a button was clicked: its command.
    pub fn on(&mut self, v: Ev) -> (bool, Option<String>) {
        match v {
            Ev::Over(x, y) | Ev::Drag(x, y) => { let a = self.at(self.mouse.0, self.mouse.1).map(str::to_string); self.mouse = (x, y); (a.as_deref() != self.at(x, y), None) }
            Ev::Leave => { self.mouse = (-1.0, -1.0); (true, None) }
            Ev::Down(x, y, _) | Ev::Twice(x, y) => { self.mouse = (x, y); self.held = self.at(x, y).map(str::to_string); (true, None) }
            Ev::Up(x, y) => { self.mouse = (x, y); let h = self.held.take(); (true, h.filter(|h| !h.is_empty() && self.at(x, y) == Some(h))) }
            _ => (false, None),
        }
    }

    // ---------- drawing ----------
    pub fn say(&self, c: &mut Canvas, s: &str, size: f32, face: Face, ink: Rgba, x: f32, y: f32, w: f32) { c.text(crate::lang::t(s), x, y, w, size * 1.4, Put::new(size, face).middle(), &ink.into()) }
    /// A paragraph. Gives back how high it is.
    pub fn para(&self, c: &mut Canvas, s: &str, size: f32, ink: Rgba, x: f32, y: f32, w: f32) -> f32 { let s = crate::lang::t(s); let h = text_lines(s, size, Face::Text, w) as f32 * size * 1.21 + 4.0; c.text(s, x, y, w, h, Put::new(size, Face::Text).wrap(), &ink.into()); h }
    pub fn pill_wide(s: &str) -> f32 { text_width(crate::lang::t(s), 13.0, Face::TextBold) + 30.0 }
    /// A button with its right edge at x. Gives back its left edge.
    pub fn pill(&mut self, c: &mut Canvas, s: &str, right: f32, y: f32, kind: Pill, cmd: &str) -> f32 { let w = Self::pill_wide(s); self.pill_at(c, s, [right - w, y, w, 32.0], kind, cmd); right - w }
    pub fn pill_at(&mut self, c: &mut Canvas, s: &str, r: [f32; 4], kind: Pill, cmd: &str) {
        let hot = !cmd.is_empty() && self.spot(r, cmd); let (b, i) = match kind { Pill::Main => (self.blue, self.on_blue), Pill::Red => (alpha(self.red, 0.18), self.red), Pill::Plain => (self.fill, if cmd.is_empty() { self.sub } else { self.ink }) };
        c.rect(r[0], r[1], r[2], r[3], r[3] / 2.0, &b.into()); if hot { c.rect(r[0], r[1], r[2], r[3], r[3] / 2.0, &[255.0, 255.0, 255.0, if self.dark || kind == Pill::Main { 0.12 } else { 0.0 }].into()); if !self.dark && kind != Pill::Main { c.rect(r[0], r[1], r[2], r[3], r[3] / 2.0, &[0.0, 0.0, 0.0, 0.06].into()) } }
        c.text(crate::lang::t(s), r[0] + 6.0, r[1], r[2] - 12.0, r[3], Put::new(13.0, Face::TextBold).center().middle(), &i.into());
    }
    /// Words you can click.
    pub fn link(&mut self, c: &mut Canvas, s: &str, x: f32, y: f32, cmd: &str) -> f32 { let s = crate::lang::t(s); let w = text_width(s, 13.0, Face::TextBold); let hot = self.spot([x - 4.0, y - 5.0, w + 8.0, 28.0], cmd); let k = if hot { self.ink } else { self.tone() }; self.say(c, s, 13.0, Face::TextBold, k, x, y, w + 4.0); w }
    /// The accent color, bright or dark enough to read as letters.
    pub fn tone(&self) -> Rgba { if self.dark { let b = self.blue; [b[0] + (255.0 - b[0]) * 0.45, b[1] + (255.0 - b[1]) * 0.45, b[2] + (255.0 - b[2]) * 0.45, 1.0] } else { self.blue } }
    pub fn switch(&mut self, c: &mut Canvas, x: f32, y: f32, on: bool, cmd: &str) { self.spot([x - 6.0, y - 6.0, 54.0, 36.0], cmd); c.rect(x, y, 42.0, 24.0, 12.0, &if on { self.blue } else { alpha(self.ink, 0.22) }.into()); c.circle(x + if on { 30.0 } else { 12.0 }, y + 12.0, 9.5, &WHITE.into()) }
    pub fn tick(&mut self, c: &mut Canvas, x: f32, y: f32, on: bool) { if on { c.rect(x, y, 18.0, 18.0, 5.5, &self.blue.into()); if let Some(p) = crate::code::curve(&[(x + 4.6, y + 9.4), (x + 7.8, y + 12.6), (x + 13.4, y + 5.8)], false, false) { c.stroke(&p, &self.on_blue.into(), 2.0, false) } } else { c.frame(x + 0.75, y + 0.75, 16.5, 16.5, 5.0, &alpha(self.ink, 0.45).into(), 1.5) } }
    /// A field to type in. `typing`: the caret is in it.
    pub fn field(&mut self, c: &mut Canvas, r: [f32; 4], s: &str, hint: &str, typing: bool, cmd: &str) {
        let hint = crate::lang::t(hint); self.spot(r, cmd); c.rect(r[0], r[1], r[2], r[3], 10.0, &self.fill.into()); if typing { c.frame(r[0] + 1.0, r[1] + 1.0, r[2] - 2.0, r[3] - 2.0, 9.0, &self.blue.into(), 2.0) }
        let w = r[2] - 24.0; let tw = text_width(s, 13.5, Face::Text); let (t, x) = if s.is_empty() { (hint, r[0] + 12.0) } else { (s, r[0] + 12.0) };
        // while you type the end has to be seen; otherwise the beginning
        if tw > w && typing { let mut t: Vec<char> = s.chars().collect(); while text_width(&t.iter().collect::<String>(), 13.5, Face::Text) > w - 4.0 { t.remove(0); } let t: String = t.into_iter().collect(); c.text(&t, x, r[1], w + 4.0, r[3], Put::new(13.5, Face::Text).middle(), &self.ink.into()) } else { c.text(t, x, r[1], w + if tw > w { 0.0 } else { 4.0 }, r[3], Put::new(13.5, Face::Text).middle(), &if s.is_empty() { self.sub } else { self.ink }.into()) }
        if typing { c.rect(x + if s.is_empty() { -1.0 } else { tw.min(w) + 1.0 }, r[1] + r[3] / 2.0 - 8.5, 1.5, 17.0, 0.0, &self.blue.into()) }
    }
    /// The thin bar that shows how far a list is scrolled.
    pub fn bar(&self, c: &mut Canvas, r: [f32; 4], all: f32, at: f32) { if all > r[3] + 1.0 { let t = (r[3] * r[3] / all).max(30.0); c.rect(r[0] + r[2] - 9.0, r[1] + 4.0 + (r[3] - 8.0 - t) * at / (all - r[3]), 5.0, t, 2.5, &alpha(self.ink, 0.24).into()) } }
}
/// Draws part of a page on its own picture, so nothing sticks out of it. The page's own coordinates keep working in it.
pub fn part(c: &mut Canvas, r: [f32; 4], f: impl FnOnce(&mut Canvas)) {
    if r[2] < 1.0 || r[3] < 1.0 { return } let mut t = Canvas::new(r[2], r[3], c.s); let (x, y) = ((r[0] * c.s).round(), (r[1] * c.s).round()); t.ox = -x / c.s; t.oy = -y / c.s; f(&mut t);
    c.px.draw_pixmap(x as i32 + (c.ox * c.s) as i32, y as i32 + (c.oy * c.s) as i32, t.px.as_ref(), &Default::default(), Default::default(), None)
}
/// The kinds a widget can be, with their pictures.
pub const KINDS: [(&str, &str); 9] = [("Time", "clock"), ("Productivity", "check"), ("System", "chip"), ("Weather", "cloud"), ("Finance", "chart"), ("News", "list"), ("Health", "heart"), ("Fun", "game"), ("Other", "gear")];
