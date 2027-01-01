//! The glass windows that open over everything: search, all apps, and Control Center. What's in them, how they look, what a click does.
//! No Windows code: a click gives back a command in words ("app:…", "vol:40") and `win/over.rs` does it.
use crate::{dock::{self, Style}, gfx::*, ui::Key};
use serde_json::Value;
use std::{collections::HashMap, rc::Rc};
use tiny_skia::Pixmap;

pub struct Env<'a> { pub st: &'a Style, pub icon: &'a dyn Fn(&str) -> Option<Rc<Pixmap>>, pub data: &'a Value, pub glass: &'a dyn Fn([f32; 4], f32) -> Option<crate::glass::Back>, /** changes with the glass; 0: draw everything every time */ pub stamp: u64 }
pub type Answer = (bool, Option<String>); // (draw again, command)
pub trait View {
    fn size(&self) -> (f32, f32);
    fn draw(&mut self, c: &mut Canvas, e: &Env);
    fn over(&mut self, _x: f32, _y: f32, _held: bool) -> Answer { (false, None) }
    fn press(&mut self, _x: f32, _y: f32) -> Answer { (false, None) }
    fn click(&mut self, x: f32, y: f32, right: bool) -> Answer;
    fn key(&mut self, _k: Key) -> Answer { (false, None) }
    fn letter(&mut self, _c: char) -> bool { false }
    fn wheel(&mut self, _by: f32) -> bool { false }
    /// Icons it wants to show.
    fn wants(&self) -> Vec<String> { vec![] }
    fn learn(&mut self, _i: &Rc<Index>) {}
    /// Something in it is still moving.
    fn moving(&self) -> bool { false }
    /// Pictures of your widgets, for the panel that shows them: (id, picture, width, height).
    fn pictures(&mut self, _l: Vec<(String, Rc<Pixmap>, f32, f32)>) {}
}
#[derive(Clone, Debug, Default)]
pub struct Entry { pub name: String, pub sub: String, pub icon: String, pub cmd: String, pub kind: u8 }
pub const APP: u8 = 0; pub const FILE: u8 = 1; pub const ACTION: u8 = 2; pub const CLIP: u8 = 3;
/// Everything the search can find, and how often you opened it.
#[derive(Default)]
pub struct Index { pub all: Vec<Entry>, pub used: HashMap<String, u32> }

/// How well a name fits what was typed. 0: not at all.
pub fn fit(name: &str, q: &str) -> u32 {
    let (n, q) = (name.to_lowercase(), q.trim().to_lowercase()); if q.is_empty() { return 1 }
    if n == q { return 1000 } if n.starts_with(&q) { return 800 - (n.len() as u32).min(200) }
    let words: Vec<&str> = n.split(|c: char| !c.is_alphanumeric()).filter(|w| !w.is_empty()).collect();
    if words.iter().any(|w| w.starts_with(&q)) { return 560 - (n.len() as u32).min(200) }
    if q.split_whitespace().count() > 1 && q.split_whitespace().all(|p| words.iter().any(|w| w.starts_with(p))) { return 480 }
    let first: String = words.iter().filter_map(|w| w.chars().next()).collect(); if q.len() > 1 && first.starts_with(&q) { return 420 }
    if n.contains(&q) { return 300 - (n.len() as u32).min(200) }
    0
}
/// "12*(3+4)", "15% of 80", "sqrt(2)": a sum and its answer.
pub fn calculate(s: &str) -> Option<f64> {
    let t = s.to_lowercase().replace("% of ", "/100*").replace(['×', 'x'], "*").replace('÷', "/").replace(',', "").replace(' ', "");
    if !t.contains(|c: char| c.is_ascii_digit()) && !t.contains("pi") || !t.contains(['+', '-', '*', '/', '^', '%', '(']) { return None }
    struct P<'a> { s: &'a [u8], i: usize, deep: u32 }
    impl P<'_> {
        fn eat(&mut self, c: u8) -> bool { let y = self.s.get(self.i) == Some(&c); if y { self.i += 1 } y }
        fn sum(&mut self) -> Option<f64> { self.deep += 1; if self.deep > 60 { return None } let mut v = self.mul()?; loop { if self.eat(b'+') { v += self.mul()? } else if self.eat(b'-') { v -= self.mul()? } else { self.deep -= 1; return Some(v) } } }
        fn mul(&mut self) -> Option<f64> { let mut v = self.pow()?; loop { if self.eat(b'*') { v *= self.pow()? } else if self.eat(b'/') { v /= self.pow()? } else { return Some(v) } } }
        fn pow(&mut self) -> Option<f64> { if self.eat(b'-') { return Some(-self.pow()?) } let mut v = self.one()?; while self.eat(b'%') { v /= 100.0 } if self.eat(b'^') { self.deep += 1; if self.deep > 60 { return None } let p = self.pow()?; self.deep -= 1; v = v.powf(p) } Some(v) }
        fn one(&mut self) -> Option<f64> {
            if self.eat(b'(') { let v = self.sum()?; return self.eat(b')').then_some(v) }
            for (n, f) in [("sqrt(", f64::sqrt as fn(f64) -> f64), ("sin(", |v| v.to_radians().sin()), ("cos(", |v| v.to_radians().cos()), ("tan(", |v| v.to_radians().tan()), ("log(", f64::log10), ("ln(", f64::ln), ("abs(", f64::abs), ("round(", f64::round)] { if self.s[self.i..].starts_with(n.as_bytes()) { self.i += n.len(); let v = self.sum()?; return self.eat(b')').then(|| f(v)) } }
            if self.s[self.i..].starts_with(b"pi") { self.i += 2; return Some(std::f64::consts::PI) }
            let a = self.i; while self.s.get(self.i).is_some_and(|c| c.is_ascii_digit() || *c == b'.') { self.i += 1 }
            std::str::from_utf8(&self.s[a..self.i]).ok()?.parse().ok()
        }
    }
    let mut p = P { s: t.as_bytes(), i: 0, deep: 0 }; let v = p.sum()?;
    (p.i == t.len() && v.is_finite()).then_some(v)
}
pub fn number(v: f64) -> String { let r = (v * 1e10).round() / 1e10; if r.abs() < 1e15 { let s = format!("{r:.10}"); s.trim_end_matches('0').trim_end_matches('.').to_string() } else { format!("{r:e}") } }
fn encode(s: &str) -> String { s.bytes().map(|b| if b.is_ascii_alphanumeric() || b"-_.~".contains(&b) { (b as char).to_string() } else { format!("%{b:02X}") }).collect() }

fn inside(r: &[f32; 4], x: f32, y: f32) -> bool { x >= r[0] && y >= r[1] && x < r[0] + r[2] && y < r[1] + r[3] }
fn glass(c: &mut Canvas, e: &Env, r: [f32; 4], round: f32) {
    let mut s = e.st.clone(); s.radius = round;
    let make = |c: &mut Canvas| { c.shadow(r[0], r[1], r[2], r[3], round, 14.0, 0.3); let g = (e.glass)(r, round); dock::panel(c, &s, r, g.as_ref()) };
    if e.stamp == 0 { return make(c) }
    // a finished piece of glass is kept while the window is open: drawing it again takes longer than everything on it
    let key = format!("{r:?}{round}{}{}", c.s, e.stamp); let (x, y) = (((r[0] - 24.0) * c.s).floor() as i32, ((r[1] - 24.0) * c.s).floor() as i32);
    let p = KEPT.with(|k| k.borrow().iter().find(|k| k.0 == key).map(|k| k.1.clone())).unwrap_or_else(|| { let mut t = Canvas::new(r[2] + 50.0, r[3] + 52.0, c.s); t.ox = -x as f32 / c.s; t.oy = -y as f32 / c.s; make(&mut t); let p = Rc::new(t.px); KEPT.with(|k| { let mut k = k.borrow_mut(); if k.len() > 14 { k.remove(0); } k.push((key, p.clone())) }); p });
    c.px.draw_pixmap(x + (c.ox * c.s).round() as i32, y + (c.oy * c.s).round() as i32, (*p).as_ref(), &Default::default(), Default::default(), None)
}
thread_local! { static KEPT: std::cell::RefCell<Vec<(String, Rc<Pixmap>)>> = const { std::cell::RefCell::new(vec![]) }; }
pub fn forget() { KEPT.with(|k| k.borrow_mut().clear()) }
/// An app's icon, or one of our own ("glyph:gear").
fn picture(c: &mut Canvas, e: &Env, icon: &str, name: &str, x: f32, y: f32, d: f32) {
    if let Some(g) = icon.strip_prefix("glyph:") { let mut k = g.split('/'); let g = k.next().unwrap_or("gear"); let col = hex(k.next().unwrap_or("#6b7080")).unwrap_or(e.st.accent); c.rect(x, y, d, d, d * 0.23, &Brush::across(vec![col, [col[0] * 0.78, col[1] * 0.78, col[2] * 0.78, 1.0]], 90.0, x, y, d, d)); c.icon(g, x + d * 0.22, y + d * 0.22, d * 0.56, &WHITE.into()); return }
    match (e.icon)(icon) { Some(p) => c.image(&p, x, y, d, d, 0.0, true, 1.0), None => { let h = name.bytes().fold(7u32, |h, b| h.wrapping_mul(31).wrapping_add(b as u32)); let k = hex(["#5E9BFF", "#A078FF", "#EC4899", "#FF7A45", "#EAAA1E", "#22BE82", "#14B0C4"][h as usize % 7]).unwrap(); c.rect(x, y, d, d, d * 0.23, &k.into()); let l: String = name.chars().next().unwrap_or('?').to_uppercase().collect(); c.text(&l, x, y, d, d, Put::new(d * 0.5, Face::DisplayBold).center().middle(), &WHITE.into()) } }
}

// ---------- search ----------
pub struct Search { pub text: String, only: Option<u8>, hits: Vec<Entry>, at: usize, top: usize, hover: Option<usize>, index: Rc<Index> }
const ROWS: usize = 8;
impl Search {
    pub fn new(index: Rc<Index>, text: &str) -> Search { let mut s = Search { text: text.into(), only: None, hits: vec![], at: 0, top: 0, hover: None, index }; s.find(); s }
    fn find(&mut self) {
        let q = self.text.trim().to_string(); self.at = 0; self.top = 0;
        if q.is_empty() && self.only.is_none() { self.hits.clear(); return }
        let mut l: Vec<(u32, &Entry)> = self.index.all.iter().filter(|e| self.only.is_none_or(|k| k == e.kind) && (e.kind != CLIP || self.only == Some(CLIP))).filter_map(|e| {
            let f = fit(&e.name, &q); let f = if f == 0 && e.kind == ACTION { fit(&e.sub, &q) / 3 } else { f }; if f == 0 { return None }
            Some((f + self.index.used.get(&e.cmd).copied().unwrap_or(0).min(20) * 14 + match e.kind { APP => 90, ACTION => 30, _ => 0 }, e)).map(|x| if e.cmd.starts_with("sys:") && x.0 < 900 { (x.0 / 3, x.1) } else { x }) // nobody should put the PC to sleep with one letter
           
        }).collect();
        if !(q.is_empty() && self.only == Some(CLIP)) { l.sort_by(|a, b| b.0.cmp(&a.0).then_with(|| a.1.name.len().cmp(&b.1.name.len())).then_with(|| a.1.name.cmp(&b.1.name))) }
        self.hits = l.into_iter().take(60).map(|x| x.1.clone()).collect();
        if self.only.is_none() {
            if let Some(v) = calculate(&q) { let n = number(v); self.hits.insert(0, Entry { name: n.clone(), sub: crate::lang::f("{0} =   Enter copies it", &q), icon: "glyph:chart/#FF9500".into(), cmd: format!("copy:{n}"), kind: ACTION }) }
            if !q.is_empty() { let web = Entry { name: crate::lang::f("Search the web for “{0}”", &q), sub: "Google".into(), icon: "glyph:globe/#0A84FF".into(), cmd: format!("url:https://www.google.com/search?q={}", encode(&q)), kind: ACTION }; let n = self.hits.len().min(7); self.hits.insert(n, web) }
        }
    }
    fn chips(&self) -> Vec<([f32; 4], u8, &'static str, &'static str)> { [(APP, "Apps", "home"), (FILE, "Files", "folder"), (ACTION, "Actions", "bolt"), (CLIP, "Clipboard", "note")].iter().enumerate().map(|(i, k)| ([554.0 + 62.0 * i as f32, 20.0, 54.0, 54.0], k.0, k.1, k.2)).collect() }
    fn row(&self, i: usize) -> [f32; 4] { [28.0, 98.0 + 48.0 * (i - self.top) as f32, 764.0, 48.0] }
    fn shown(&self) -> std::ops::Range<usize> { self.top..self.hits.len().min(self.top + ROWS) }
}
impl View for Search {
    fn size(&self) -> (f32, f32) { (820.0, 98.0 + 48.0 * ROWS as f32 + 28.0) }
    fn wants(&self) -> Vec<String> { self.shown().map(|i| self.hits[i].icon.clone()).filter(|i| !i.starts_with("glyph:")).collect() }
    fn learn(&mut self, i: &Rc<Index>) { self.index = i.clone(); let (a, t) = (self.at, self.top); self.find(); if a < self.hits.len() { self.at = a; self.top = t } }
    fn draw(&mut self, c: &mut Canvas, e: &Env) {
        let (ink, sub) = (e.st.ink(), alpha(e.st.ink(), 0.6));
        glass(c, e, [20.0, 20.0, 522.0, 54.0], 27.0);
        c.arc(48.0, 46.0, 7.5, 0.0, 360.0, 2.2, &ink.into()); c.line((53.8, 51.8), (58.5, 56.5), &ink.into(), 2.2, false);
        if self.text.is_empty() { c.text(match self.only { Some(APP) => "Search apps", Some(FILE) => "Search files", Some(ACTION) => "Search actions and settings", Some(_) => "Search what you copied", _ => "Search" }, 74.0, 20.0, 440.0, 54.0, Put::new(21.0, Face::Display).middle(), &sub.into()) } else { c.text(&self.text, 74.0, 20.0, 452.0, 54.0, Put::new(21.0, Face::Display).middle(), &ink.into()) }
        let x = 75.0 + if self.text.is_empty() { 0.0 } else { text_width(&self.text, 21.0, Face::Display).min(452.0) }; c.line((x, 35.0), (x, 59.0), &e.st.accent.into(), 2.0, false);
        for (r, k, _, icon) in self.chips() { glass(c, e, r, 27.0); if self.only == Some(k) { c.circle(r[0] + 27.0, r[1] + 27.0, 26.0, &alpha(e.st.accent, 0.9).into()) } c.icon(icon, r[0] + 16.0, r[1] + 16.0, 22.0, &if self.only == Some(k) { WHITE } else { ink }.into()); }
        if self.hits.is_empty() {
            if self.text.is_empty() && self.only.is_none() { return }
            glass(c, e, [20.0, 88.0, 780.0, 66.0], 22.0); return c.text(if self.only == Some(CLIP) { "Nothing copied yet. GlassDesk keeps this in memory only, and never saves it" } else { "Nothing found" }, 20.0, 88.0, 780.0, 66.0, Put::new(14.0, Face::Text).center().middle(), &sub.into())
        }
        let n = self.shown().len(); glass(c, e, [20.0, 88.0, 780.0, 48.0 * n as f32 + 20.0], 22.0);
        for i in self.shown() {
            let (h, r) = (&self.hits[i], self.row(i)); let on = i == self.at; let (fill, letter) = crate::ui::deep(e.st.accent);
            if on { c.rect(r[0], r[1], r[2], r[3], 14.0, &fill.into()) } else if self.hover == Some(i) { c.rect(r[0], r[1], r[2], r[3], 14.0, &alpha(ink, 0.08).into()) }
            picture(c, e, &h.icon, &h.name, r[0] + 10.0, r[1] + 8.0, 32.0);
            let k = if on { letter } else { ink };
            c.text(&h.name.replace('\n', " "), r[0] + 54.0, r[1] + 6.0, r[2] - 150.0, 19.0, Put::new(14.0, Face::TextBold), &k.into()); c.text(&h.sub, r[0] + 54.0, r[1] + 25.0, r[2] - 150.0, 17.0, Put::new(12.0, Face::Text), &alpha(k, 0.72).into());
            if on { c.text("Enter", r[0] + r[2] - 84.0, r[1], 70.0, r[3], Put::new(12.0, Face::Text).right().middle(), &alpha(k, 0.8).into()) }
        }
    }
    fn over(&mut self, x: f32, y: f32, _: bool) -> Answer { let h = self.shown().find(|i| inside(&self.row(*i), x, y)); let new = h != self.hover; self.hover = h; (new, None) }
    fn click(&mut self, x: f32, y: f32, right: bool) -> Answer {
        if let Some(k) = self.chips().iter().find(|k| inside(&k.0, x, y)) { self.only = if self.only == Some(k.1) { None } else { Some(k.1) }; self.find(); return (true, None) }
        if let Some(i) = self.shown().find(|i| inside(&self.row(*i), x, y)) { let c = &self.hits[i].cmd; return (true, Some(if right && self.hits[i].kind <= FILE { format!("menu:{c}") } else { c.clone() })) }
        if inside(&[20.0, 20.0, 522.0, 54.0], x, y) || !self.hits.is_empty() && y > 88.0 && y < 108.0 + 48.0 * self.shown().len() as f32 && x > 20.0 && x < 800.0 { (false, None) } else { (false, Some("close:".into())) }
    }
    fn key(&mut self, k: Key) -> Answer {
        let n = self.hits.len();
        match k {
            Key::Esc => { if self.text.is_empty() { return (false, Some("close:".into())) } self.text.clear(); self.find(); (true, None) }
            Key::Enter => (false, self.hits.get(self.at).map(|h| h.cmd.clone())),
            Key::Up | Key::Down | Key::PageUp | Key::PageDown if n > 0 => { let by = match k { Key::Up => -1i32, Key::Down => 1, Key::PageUp => -(ROWS as i32), _ => ROWS as i32 }; self.at = (self.at as i32 + by).clamp(0, n as i32 - 1) as usize; if self.at < self.top { self.top = self.at } if self.at >= self.top + ROWS { self.top = self.at + 1 - ROWS } (true, None) }
            Key::Tab(b) => { let o = [None, Some(APP), Some(FILE), Some(ACTION), Some(CLIP)]; let i = o.iter().position(|x| *x == self.only).unwrap_or(0); self.only = o[(i + if b { 4 } else { 1 }) % 5]; self.find(); (true, None) }
            _ => (false, None),
        }
    }
    fn letter(&mut self, c: char) -> bool { if c == '\u{8}' { self.text.pop(); } else if c.is_control() { return false } else if self.text.chars().count() < 120 { self.text.push(c) } self.find(); true }
    fn wheel(&mut self, by: f32) -> bool { let m = self.hits.len().saturating_sub(ROWS); let o = self.top; self.top = (self.top as f32 + by / 24.0).clamp(0.0, m as f32) as usize; o != self.top }
}

// ---------- all apps ----------
pub struct Apps { pub text: String, cat: usize, index: Rc<Index>, list: Vec<Entry>, scroll: f32, at: Option<usize>, hover: Option<usize>, w: f32, h: f32 }
const CATS: [(&str, &str); 8] = [("All", ""), ("Productivity", "word excel powerpoint outlook onenote office notion obsidian calendar mail to do reader pdf acrobat libreoffice writer calc docs evernote todoist sticky"), ("Creativity", "photoshop illustrator blender krita gimp paint canva figma premiere resolve audacity obs fl studio inkscape affinity capcut lightroom photo camera clipchamp 3d"),
    ("Utilities", "calculator clock settings snipping terminal task manager control panel explorer 7-zip winrar defender security notepad recorder tools cleaner disk registry character map magnifier narrator powertoys"), ("Developer", "visual studio code git github docker python node java android studio intellij pycharm postman putty shell command prompt wsl ubuntu rust cmake sql unity unreal arduino"),
    ("Entertainment", "spotify vlc netflix youtube itunes music media player movies tv twitch prime video disney tidal deezer"), ("Social", "discord whatsapp telegram slack teams zoom skype messenger instagram signal chrome edge firefox opera brave vivaldi phone link facebook tiktok"), ("Games", "steam epic roblox minecraft xbox battle.net riot valorant league fortnite gog origin ubisoft ea game solitaire lunar launcher")];
fn category(n: &str) -> usize { let n = n.to_lowercase(); [7usize, 4, 2, 1, 5, 6, 3].into_iter().find(|c| { let w = CATS[*c].1; w.split(' ').any(|k| k.len() > 2 && n.split(|c: char| !c.is_alphanumeric() && c != '-' && c != '.').any(|p| p == k)) }).unwrap_or(0) }
const CELL: (f32, f32) = (110.0, 106.0);
impl Apps {
    pub fn new(index: Rc<Index>, w: f32, h: f32) -> Apps { let mut a = Apps { text: String::new(), cat: 0, index, list: vec![], scroll: 0.0, at: None, hover: None, w, h }; a.find(); a }
    fn find(&mut self) {
        let mut l: Vec<(u32, Entry)> = self.index.all.iter().filter(|e| e.kind == APP && (self.cat == 0 || category(&e.name) == self.cat)).filter_map(|e| Some((fit(&e.name, &self.text), e.clone())).filter(|x| x.0 > 0)).collect();
        if self.text.trim().is_empty() { l.sort_by_key(|x| x.1.name.to_lowercase()) } else { l.sort_by_key(|x| std::cmp::Reverse(x.0)) }
        self.list = l.into_iter().map(|x| x.1).collect(); self.scroll = 0.0; self.at = (!self.text.trim().is_empty() && !self.list.is_empty()).then_some(0);
    }
    fn cols(&self) -> usize { (((self.w - 64.0) / CELL.0) as usize).max(3) }
    fn most(&self) -> f32 { (self.list.len().div_ceil(self.cols()) as f32 * CELL.1 - (self.h - 158.0)).max(0.0) }
    fn cell(&self, i: usize) -> [f32; 4] { let n = self.cols(); let left = (self.w - n as f32 * CELL.0) / 2.0; [left + (i % n) as f32 * CELL.0, 128.0 + (i / n) as f32 * CELL.1 - self.scroll, CELL.0, CELL.1] }
    fn tabs(&self) -> Vec<([f32; 4], usize)> { let mut x = 36.0; (0..CATS.len()).filter(|c| *c == 0 || self.index.all.iter().any(|e| e.kind == APP && category(&e.name) == *c)).map(|c| { let w = text_width(CATS[c].0, 12.5, Face::Text) + 26.0; let r = [x, 84.0, w, 28.0]; x += w + 8.0; (r, c) }).collect() }
}
impl View for Apps {
    fn size(&self) -> (f32, f32) { (self.w, self.h) }
    fn wants(&self) -> Vec<String> { (0..self.list.len()).filter(|i| { let r = self.cell(*i); r[1] > -200.0 && r[1] < self.h + 200.0 }).map(|i| self.list[i].icon.clone()).collect() }
    fn learn(&mut self, i: &Rc<Index>) { self.index = i.clone(); let s = self.scroll; self.find(); self.scroll = s.min(self.most()) }
    fn draw(&mut self, c: &mut Canvas, e: &Env) {
        let (ink, sub) = (e.st.ink(), alpha(e.st.ink(), 0.6)); let (w, h) = (self.w, self.h);
        glass(c, e, [16.0, 16.0, w - 32.0, h - 32.0], 26.0);
        c.arc(46.0, 50.0, 7.0, 0.0, 360.0, 2.0, &sub.into()); c.line((51.4, 55.4), (56.0, 60.0), &sub.into(), 2.0, false);
        if self.text.is_empty() { c.text("Applications", 70.0, 34.0, 400.0, 32.0, Put::new(21.0, Face::Display).middle(), &sub.into()) } else { c.text(&self.text, 70.0, 34.0, w - 200.0, 32.0, Put::new(21.0, Face::Display).middle(), &ink.into()) }
        let x = 71.0 + if self.text.is_empty() { 0.0 } else { text_width(&self.text, 21.0, Face::Display) }; c.line((x, 39.0), (x, 61.0), &e.st.accent.into(), 2.0, false);
        for (r, k) in self.tabs() { let on = k == self.cat; c.rect(r[0], r[1], r[2], r[3], 14.0, &if on { ink } else { alpha(ink, 0.1) }.into()); c.text(CATS[k].0, r[0], r[1], r[2], r[3], Put::new(12.5, Face::Text).center().middle(), &if on { if e.st.dark { [20.0, 22.0, 32.0, 1.0] } else { WHITE } } else { ink }.into()) }
        // the icons get their own picture, so scrolling can't paint over the tabs
        let mut t = Canvas::new(w, h - 158.0, c.s); t.oy = -128.0;
        for i in 0..self.list.len() {
            let r = self.cell(i); if r[1] + r[3] < 128.0 || r[1] > h - 30.0 { continue }
            if self.at == Some(i) || self.hover == Some(i) { t.rect(r[0] + 3.0, r[1] + 2.0, r[2] - 6.0, r[3] - 4.0, 16.0, &alpha(ink, if self.at == Some(i) { 0.18 } else { 0.1 }).into()) }
            picture(&mut t, e, &self.list[i].icon, &self.list[i].name, r[0] + (r[2] - 54.0) / 2.0, r[1] + 12.0, 54.0);
            t.text(&self.list[i].name, r[0] + 6.0, r[1] + 73.0, r[2] - 12.0, 17.0, Put::new(12.0, Face::Text).center(), &ink.into());
        }
        if self.list.is_empty() { t.text(if self.index.all.is_empty() { "Looking for your apps…" } else { "Nothing found" }, 0.0, 128.0, w, 160.0, Put::new(15.0, Face::Text).center().middle(), &sub.into()) }
        c.px.draw_pixmap(((c.ox) * c.s) as i32, ((c.oy + 128.0) * c.s) as i32, t.px.as_ref(), &Default::default(), Default::default(), None);
        let m = self.most(); if m > 0.0 { let v = h - 170.0; let th = (v * v / (v + m)).max(30.0); c.rect(w - 28.0, 130.0 + (v - th) * self.scroll / m, 4.0, th, 2.0, &alpha(ink, 0.3).into()) }
    }
    fn over(&mut self, x: f32, y: f32, _: bool) -> Answer { let h = if y > 128.0 && y < self.h - 30.0 { (0..self.list.len()).find(|i| inside(&self.cell(*i), x, y)) } else { None }; let new = h != self.hover; self.hover = h; (new, None) }
    fn click(&mut self, x: f32, y: f32, right: bool) -> Answer {
        if let Some(t) = self.tabs().iter().find(|t| inside(&t.0, x, y)) { self.cat = t.1; self.find(); return (true, None) }
        self.over(x, y, false); if let Some(i) = self.hover { let c = &self.list[i].cmd; return (true, Some(if right { format!("menu:{c}") } else { c.clone() })) }
        if inside(&[16.0, 16.0, self.w - 32.0, self.h - 32.0], x, y) { (false, None) } else { (false, Some("close:".into())) }
    }
    fn key(&mut self, k: Key) -> Answer {
        let n = self.list.len(); let c = self.cols() as i32;
        match k {
            Key::Esc => { if self.text.is_empty() { return (false, Some("close:".into())) } self.text.clear(); self.find(); (true, None) }
            Key::Enter => (false, self.at.or((n == 1).then_some(0)).and_then(|i| self.list.get(i)).map(|h| h.cmd.clone())),
            Key::Left | Key::Right | Key::Up | Key::Down if n > 0 => { let by = match k { Key::Left => -1, Key::Right => 1, Key::Up => -c, _ => c }; let i = self.at.map_or(0, |a| (a as i32 + by).clamp(0, n as i32 - 1) as usize); self.at = Some(i); let r = self.cell(i); if r[1] < 128.0 { self.scroll -= 128.0 - r[1] } else if r[1] + r[3] > self.h - 30.0 { self.scroll += r[1] + r[3] - self.h + 30.0 } (true, None) }
            Key::Tab(b) => { let t = self.tabs(); let i = t.iter().position(|t| t.1 == self.cat).unwrap_or(0); self.cat = t[(i + if b { t.len() - 1 } else { 1 }) % t.len()].1; self.find(); (true, None) }
            _ => (false, None),
        }
    }
    fn letter(&mut self, c: char) -> bool { if c == '\u{8}' { self.text.pop(); } else if c.is_control() { return false } else if self.text.chars().count() < 60 { self.text.push(c) } self.find(); true }
    fn wheel(&mut self, by: f32) -> bool { let o = self.scroll; self.scroll = (self.scroll + by).clamp(0.0, self.most()); self.hover = None; o != self.scroll }
}

// ---------- Control Center ----------
#[derive(Default)]
pub struct Control { held: Option<&'static str>, hover: Option<&'static str>, set: HashMap<&'static str, f32> }
impl Control {
    const BOX: [(&'static str, [f32; 4]); 7] = [("wifi", [16.0, 16.0, 160.0, 62.0]), ("bt", [16.0, 78.0, 160.0, 62.0]), ("dark", [188.0, 16.0, 160.0, 56.0]), ("awake", [188.0, 84.0, 160.0, 56.0]), ("quiet", [16.0, 152.0, 160.0, 56.0]), ("shot", [188.0, 152.0, 160.0, 56.0]), ("lock", [16.0, 460.0, 332.0, 44.0])];
    const BAR: [(&'static str, [f32; 4]); 2] = [("bright", [16.0, 220.0, 332.0, 72.0]), ("vol", [16.0, 304.0, 332.0, 72.0])];
    fn slide(r: &[f32; 4], x: f32) -> f32 { ((x - r[0] - 26.0) / (r[2] - 52.0)).clamp(0.0, 1.0) }
    fn value(&self, d: &Value, k: &'static str) -> f32 { self.set.get(k).copied().unwrap_or_else(|| d[k].as_f64().unwrap_or(-1.0) as f32) }
}
impl View for Control {
    fn size(&self) -> (f32, f32) { (364.0, 520.0) }
    fn draw(&mut self, c: &mut Canvas, e: &Env) {
        let d = e.data; let (ink, sub) = (e.st.ink(), alpha(e.st.ink(), 0.62)); let blue = hex("#0A84FF").unwrap();
        glass(c, e, [16.0, 16.0, 160.0, 124.0], 24.0);
        for (k, r) in &Self::BOX {
            if !matches!(*k, "wifi" | "bt") { glass(c, e, *r, if *k == "lock" { 22.0 } else { 24.0 }) }
            if self.hover == Some(k) { c.rect(r[0] + 4.0, r[1] + 4.0, r[2] - 8.0, r[3] - 8.0, 20.0, &alpha(ink, 0.08).into()) }
            let on = d[*k].as_bool().unwrap_or(false); let there = !d[*k].is_null() || matches!(*k, "shot" | "quiet" | "lock");
            let (name, icon, text) = match *k { "wifi" => ("Wi-Fi", "wifi", d["ssid"].as_str().map(str::to_string).filter(|s| on && !s.is_empty()).unwrap_or(if !there { "Not found" } else if on { "On" } else { "Off" }.into())), "bt" => ("Bluetooth", "bt", if !there { "Not found" } else if on { "On" } else { "Off" }.into()), "dark" => ("Dark mode", "dark", if on { "On" } else { "Off" }.into()), "awake" => ("Keep awake", "coffee", if on { "On" } else { "Off" }.into()), "quiet" => ("Focus", "moon", String::new()), "shot" => ("Screenshot", "shot", String::new()), _ => ("Lock the PC", "", String::new()) };
            if *k == "lock" { c.text(name, r[0], r[1], r[2], r[3], Put::new(13.5, Face::Text).center().middle(), &ink.into()); continue }
            let (cx, cy) = (r[0] + 30.0, r[1] + r[3] / 2.0); c.circle(cx, cy, 17.0, &if on { blue } else { alpha(ink, 0.14) }.into()); glyph(c, icon, cx, cy, if on { WHITE } else { ink });
            c.text(name, r[0] + 56.0, cy - if text.is_empty() { 10.0 } else { 17.0 }, r[2] - 64.0, 18.0, Put::new(13.5, Face::TextBold), &ink.into()); if !text.is_empty() { c.text(&text, r[0] + 56.0, cy + 2.0, r[2] - 64.0, 16.0, Put::new(12.0, Face::Text), &sub.into()) }
        }
        for (k, r) in &Self::BAR {
            let v = self.value(d, k); glass(c, e, *r, 24.0); c.text(if *k == "vol" { "Sound" } else { "Display" }, r[0] + 18.0, r[1] + 9.0, 200.0, 18.0, Put::new(13.0, Face::TextBold), &ink.into());
            if v < 0.0 { c.text(if *k == "vol" { "No speakers found" } else { "This screen doesn't let apps change its brightness" }, r[0] + 18.0, r[1] + 34.0, r[2] - 36.0, 18.0, Put::new(12.0, Face::Text), &sub.into()); continue }
            let (x, y, w) = (r[0] + 14.0, r[1] + 34.0, r[2] - 28.0); c.rect(x, y, w, 24.0, 12.0, &alpha(ink, 0.16).into()); let at = x + 12.0 + (w - 24.0) * v; c.rect(x, y, at - x + 12.0, 24.0, 12.0, &[255.0, 255.0, 255.0, 0.95].into()); c.circle(at, y + 12.5, 12.0, &[0.0, 0.0, 0.0, 0.12].into()); c.circle(at, y + 12.0, 11.6, &WHITE.into());
            glyph(c, if *k == "vol" { if d["mute"].as_bool() == Some(true) || v == 0.0 { "mute" } else { "sound" } } else { "sun" }, x + 13.0, y + 12.0, [90.0, 94.0, 108.0, 1.0]);
        }
        let r = [16.0, 388.0, 332.0, 60.0]; glass(c, e, r, 24.0); let m = &d["music"]; let playing = m["playing"].as_bool() == Some(true);
        c.rect(26.0, 398.0, 40.0, 40.0, 10.0, &Brush::across(vec![hex("#ff5f77").unwrap(), hex("#c0389a").unwrap()], 60.0, 26.0, 398.0, 40.0, 40.0)); c.icon("music", 36.0, 408.0, 20.0, &WHITE.into());
        c.text(m["title"].as_str().unwrap_or("Nothing is playing"), 78.0, 401.0, 170.0, 18.0, Put::new(13.0, Face::TextBold), &ink.into()); c.text(m["artist"].as_str().unwrap_or(""), 78.0, 420.0, 170.0, 16.0, Put::new(12.0, Face::Text), &sub.into());
        c.icon(if playing { "pause" } else { "play" }, 268.0, 408.0, 20.0, &ink.into()); c.icon("next", 308.0, 409.0, 18.0, &ink.into());
    }
    fn over(&mut self, x: f32, y: f32, held: bool) -> Answer {
        if let Some(k) = self.held.filter(|_| held) { let r = Self::BAR.iter().find(|b| b.0 == k).unwrap().1; let v = Self::slide(&r, x); self.set.insert(k, v); return (true, Some(format!("{k}:{:.0}", v * 100.0))) }
        let h = Self::BOX.iter().find(|b| inside(&b.1, x, y)).map(|b| b.0); let new = h != self.hover; self.hover = h; (new, None)
    }
    fn press(&mut self, x: f32, y: f32) -> Answer { self.held = Self::BAR.iter().find(|b| inside(&b.1, x, y) && y > b.1[1] + 28.0).map(|b| b.0); self.over(x, y, true) }
    fn click(&mut self, x: f32, y: f32, _: bool) -> Answer {
        if self.held.take().is_some() { self.set.clear(); return (true, None) }
        if let Some(b) = Self::BAR.iter().find(|b| b.0 == "vol" && inside(&b.1, x, y)) { let _ = b; return (true, Some("mute:".into())) }
        if y > 388.0 && y < 448.0 && x > 256.0 { return (true, Some(if x < 298.0 { "music:playPause" } else { "music:nextSong" }.into())) }
        if let Some(b) = Self::BOX.iter().find(|b| inside(&b.1, x, y)) { return (true, Some(format!("{}:", b.0))) }
        if inside(&[16.0, 16.0, 332.0, 490.0], x, y) { (false, None) } else { (false, Some("close:".into())) }
    }
    fn key(&mut self, k: Key) -> Answer { if k == Key::Esc { (false, Some("close:".into())) } else { (false, None) } }
}
/// The widget panel at the right: the day, your widgets, and a button to choose them.
pub struct Side { h: f32, list: Vec<(String, Rc<Pixmap>, f32, f32)>, scroll: f32, hover: bool, born: std::time::Instant, notes: Vec<Note>, /** "on", "off" (Windows doesn't allow it), "none" (it can't), "hidden" or not known yet */ state: String, all: bool, spot: String }
/// One notification.
#[derive(Clone, PartialEq)]
struct Note { id: u32, app: String, aumid: String, title: String, text: String, when: i64 }
impl Note {
    fn lines(&self) -> usize { if self.text.is_empty() { 0 } else if text_width(&self.text, 12.5, Face::Text) > 262.0 { 2 } else { 1 } }
    fn tall(&self) -> f32 { 48.0 + if self.title.is_empty() { 0.0 } else { 3.0 } + self.lines() as f32 * 16.5 }
    fn ago(&self) -> String { let s = (chrono::Utc::now().timestamp() - self.when).max(0); if s < 60 { crate::lang::t("Now").into() } else if s < 3600 { crate::lang::f("{0} min", s / 60) } else if s < 86400 { crate::lang::f("{0} h", s / 3600) } else { crate::lang::f("{0} d", s / 86400) } }
}
/// Text that starts in Hebrew or Arabic belongs at the right.
fn from_right(s: &str) -> bool { s.chars().find(|c| c.is_alphabetic()).is_some_and(|c| ('\u{590}'..='\u{8ff}').contains(&c)) }
const FIRST_NOTES: usize = 4;
impl Side {
    pub fn new(h: f32) -> Side { Side { h, list: vec![], scroll: 0.0, hover: false, born: std::time::Instant::now(), notes: vec![], state: "hidden".into(), all: false, spot: String::new() } }
    fn tall(&self) -> f32 { self.notes_tall() + self.list.iter().map(|l| l.3 + 14.0).sum::<f32>() }
    fn seen(&self) -> usize { if self.all || self.notes.len() <= FIRST_NOTES + 1 { self.notes.len() } else { FIRST_NOTES } }
    fn notes_tall(&self) -> f32 { match self.state.as_str() { "hidden" => 0.0, "on" if !self.notes.is_empty() => 34.0 + self.notes[..self.seen()].iter().map(|n| n.tall() + 8.0).sum::<f32>() + if self.seen() < self.notes.len() || self.all && self.notes.len() > FIRST_NOTES + 1 { 38.0 } else { 6.0 }, "off" => 118.0, _ => 74.0 } }
    /// Everything about notifications that can be clicked, from the top of the list: (where, what it does).
    fn note_spots(&self) -> Vec<([f32; 4], String)> {
        let mut l = vec![]; match self.state.as_str() { "off" => l.push(([14.0, 72.0, 190.0, 28.0], "allow".into())), "on" if !self.notes.is_empty() => {
            l.push(([256.0, 0.0, 86.0, 26.0], "clear".into())); let mut y = 34.0;
            for n in &self.notes[..self.seen()] { let h = n.tall(); l.push(([310.0, y + 5.0, 26.0, 26.0], format!("x {}", n.id))); l.push(([2.0, y, 340.0, h], format!("open {}", n.id))); y += h + 8.0 }
            if self.notes.len() > FIRST_NOTES + 1 { l.push(([102.0, y, 140.0, 26.0], "all".into())) }
        } _ => {} } l
    }
    fn note_at(&self, x: f32, y: f32) -> Option<String> { if y < 94.0 || y > 94.0 + self.room() { return None } let (x, y) = (x - 30.0, y - 94.0 + self.scroll); self.note_spots().into_iter().find(|s| inside(&s.0, x, y)).map(|s| s.1) }
    fn draw_notes(&self, c: &mut Canvas, e: &Env) {
        let (ink, sub) = (e.st.ink(), alpha(e.st.ink(), 0.64)); let card = if e.st.dark { [255.0, 255.0, 255.0, 0.09] } else { [255.0, 255.0, 255.0, 0.42] }; let hot = |k: &str| self.spot == k;
        c.text("Notifications", 6.0, 0.0, 220.0, 24.0, Put::new(14.0, Face::TextBold).middle(), &ink.into());
        let pill = |c: &mut Canvas, r: [f32; 4], s: &str, on: bool| { c.rect(r[0], r[1], r[2], r[3], r[3] / 2.0, &alpha(ink, if on { 0.2 } else { 0.1 }).into()); c.text(s, r[0], r[1], r[2], r[3], Put::new(12.0, Face::TextBold).center().middle(), &ink.into()) };
        if self.state != "on" || self.notes.is_empty() {
            c.rect(2.0, 30.0, 340.0, if self.state == "off" { 78.0 } else { 34.0 }, 14.0, &card.into());
            let s = match self.state.as_str() { "on" => "No new notifications", "off" => "Windows doesn't let GlassDesk read them yet", "none" => "This Windows can't share its notifications", _ => "Loading…" };
            c.text(s, 16.0, 30.0, 312.0, 34.0, Put::new(12.5, Face::Text).middle(), &sub.into()); if self.state == "off" { pill(c, [14.0, 72.0, 190.0, 28.0], "Open Windows Settings", hot("allow")) } return
        }
        pill(c, [256.0, 0.0, 86.0, 26.0], "Clear all", hot("clear")); let mut y = 34.0;
        for n in &self.notes[..self.seen()] {
            let h = n.tall(); let (o, x) = (hot(&format!("open {}", n.id)), hot(&format!("x {}", n.id)));
            if c.oy + y + h > -4.0 && c.oy + y < self.room() + 4.0 {
                c.rect(2.0, y, 340.0, h, 14.0, &card.into()); if o || x { c.rect(2.0, y, 340.0, h, 14.0, &alpha(ink, 0.06).into()) } c.frame(2.5, y + 0.5, 339.0, h - 1.0, 13.5, &[255.0, 255.0, 255.0, if e.st.dark { 0.12 } else { 0.5 }].into(), 1.0);
                match (e.icon)(&format!("shell:AppsFolder\\{}", n.aumid)) { Some(p) => c.image(&p, 14.0, y + 12.0, 30.0, 30.0, 0.0, true, 1.0), None => { c.rect(14.0, y + 12.0, 30.0, 30.0, 8.0, &e.st.accent.into()); c.icon("bell", 21.0, y + 19.0, 16.0, &[255.0f32, 255.0, 255.0, 1.0].into()); } }
                let put = |s: &str, p: Put| if from_right(s) { p.right() } else { p };
                let ago = n.ago(); crate::lang::quiet(true); let head = if n.title.is_empty() { "" } else { &n.app };
                c.text(if head.is_empty() { &n.app } else { &n.title }, 56.0, y + 9.0, 206.0, 18.0, put(&n.title, Put::new(13.0, Face::TextBold)), &ink.into());
                if !head.is_empty() { c.text(head, 56.0, y + 26.5, 266.0, 15.0, put(head, Put::new(11.5, Face::Text)), &sub.into()) }
                if n.lines() > 0 { c.text(&n.text, 56.0, y + 43.5, 266.0, n.lines() as f32 * 17.0 + 1.0, put(&n.text, Put::new(12.5, Face::Text).wrap()), &alpha(ink, 0.88).into()) }
                if o || x { if x { c.circle(323.0, y + 18.0, 10.0, &alpha(ink, 0.18).into()) } c.icon("x", 317.0, y + 12.0, 12.0, &ink.into()); } else { c.text(&ago, 262.0, y + 9.0, 68.0, 18.0, Put::new(11.0, Face::Text).right(), &sub.into()) }
                crate::lang::quiet(false);
            }
            y += h + 8.0
        }
        if self.notes.len() > FIRST_NOTES + 1 { let s = if self.all { crate::lang::t("Show fewer").to_string() } else { crate::lang::f("Show all {0}", self.notes.len()) }; pill(c, [102.0, y, 140.0, 26.0], &s, hot("all")) }
    }
    fn room(&self) -> f32 { self.h - 32.0 - 78.0 - 62.0 }
    fn slide(&self) -> f32 { let t = (self.born.elapsed().as_secs_f32() / 0.22).min(1.0); (1.0 - t).powi(3) * 70.0 }
}
impl View for Side {
    fn size(&self) -> (f32, f32) { (404.0, self.h) }
    fn moving(&self) -> bool { self.born.elapsed().as_millis() < 260 }
    fn pictures(&mut self, l: Vec<(String, Rc<Pixmap>, f32, f32)>) { self.list = l; self.scroll = self.scroll.clamp(0.0, (self.tall() - self.room()).max(0.0)) }
    fn draw(&mut self, c: &mut Canvas, e: &Env) {
        let n = &e.data["notes"]; self.state = n["state"].as_str().unwrap_or("wait").into(); let t = |v: &Value| v.as_str().unwrap_or("").to_string();
        self.notes = n["list"].as_array().map(|l| l.iter().map(|n| Note { id: n["id"].as_u64().unwrap_or(0) as u32, app: t(&n["app"]), aumid: t(&n["aumid"]), title: t(&n["title"]), text: t(&n["text"]), when: n["when"].as_i64().unwrap_or(0) }).collect()).unwrap_or_default(); self.scroll = self.scroll.clamp(0.0, (self.tall() - self.room()).max(0.0));
        let ox = c.ox; c.ox += self.slide(); let (ink, sub) = (e.st.ink(), alpha(e.st.ink(), 0.64)); glass(c, e, [16.0, 16.0, 372.0, self.h - 32.0], 26.0);
        let now = chrono::Local::now(); c.text(&crate::when::format(&now, "dddd"), 34.0, 30.0, 330.0, 30.0, Put::new(22.0, Face::DisplayBold), &ink.into()); c.text(&crate::when::format(&now, "d MMMM"), 34.0, 60.0, 330.0, 20.0, Put::new(13.5, Face::Text), &sub.into());
        // the list goes on a sheet of its own, so nothing sticks out while you scroll
        let mut t = Canvas::new(344.0, self.room(), c.s); let mut y = -self.scroll; if self.state != "hidden" { t.oy = y; self.draw_notes(&mut t, e); t.oy = 0.0; y += self.notes_tall() }
        for (_, p, w, h) in &self.list { if y + h > -4.0 && y < self.room() + 4.0 { t.px.draw_pixmap(((2.0 + (340.0 - w) / 2.0) * c.s) as i32, (y * c.s) as i32, (**p).as_ref(), &Default::default(), Default::default(), None) } y += h + 14.0 }
        c.px.draw_pixmap(((30.0 + c.ox) * c.s) as i32, ((94.0 + c.oy) * c.s) as i32, t.px.as_ref(), &Default::default(), Default::default(), None);
        if self.list.is_empty() { c.text("No widgets yet", 16.0, 94.0 + self.notes_tall(), 372.0, 80.0, Put::new(14.0, Face::Text).center().middle(), &sub.into()) }
        if self.tall() > self.room() { let k = self.room() / self.tall(); c.rect(379.0, 94.0 + self.scroll * k, 4.0, self.room() * k, 2.0, &alpha(ink, 0.3).into()) }
        let y = self.h - 66.0; c.rect(132.0, y, 140.0, 34.0, 17.0, &alpha(ink, if self.hover { 0.2 } else { 0.12 }).into()); c.text("Edit widgets", 132.0, y, 140.0, 34.0, Put::new(13.0, Face::TextBold).center().middle(), &ink.into()); c.ox = ox;
    }
    fn wants(&self) -> Vec<String> { self.notes.iter().take(self.seen()).filter(|n| !n.aumid.is_empty()).map(|n| format!("shell:AppsFolder\\{}", n.aumid)).collect() }
    fn over(&mut self, x: f32, y: f32, _: bool) -> Answer { let h = inside(&[132.0, self.h - 66.0, 140.0, 34.0], x, y); let s = self.note_at(x, y).unwrap_or_default(); let new = h != self.hover || s != self.spot; self.hover = h; self.spot = s; (new, None) }
    fn click(&mut self, x: f32, y: f32, right: bool) -> Answer {
        if inside(&[132.0, self.h - 66.0, 140.0, 34.0], x, y) || right { return (false, Some("sideedit:".into())) }
        if let Some(s) = self.note_at(x, y) { if s == "all" { self.all = !self.all; self.scroll = self.scroll.min((self.tall() - self.room()).max(0.0)); return (true, None) } return (false, Some(format!("note:{s}"))) }
        let mut at = 94.0 - self.scroll + self.notes_tall(); if y > 94.0 && y < 94.0 + self.room() { for (id, _, w, h) in &self.list { let l = 32.0 + (340.0 - w) / 2.0; if inside(&[l, at, *w, *h], x, y) { return (false, Some(format!("side:{:.0},{:.0},{id}", x - l, y - at))) } at += h + 14.0 } }
        if inside(&[16.0, 16.0, 372.0, self.h - 32.0], x, y) { (false, None) } else { (false, Some("close:".into())) }
    }
    fn wheel(&mut self, by: f32) -> bool { let old = self.scroll; self.scroll = (self.scroll + by).clamp(0.0, (self.tall() - self.room()).max(0.0)); old != self.scroll }
    fn key(&mut self, k: Key) -> Answer { if k == Key::Esc { (false, Some("close:".into())) } else { (false, None) } }
}
/// Small signs the icon set doesn't have.
pub fn glyph(c: &mut Canvas, n: &str, x: f32, y: f32, k: Rgba) {
    let b: Brush = k.into();
    match n {
        "wifi" => { for (r, a) in [(11.0, 88.0), (7.2, 88.0)] { c.arc(x, y + 6.0, r, -a / 2.0, a, 2.0, &b) } c.circle(x, y + 5.4, 1.9, &b) }
        "wifi-off" => { glyph(c, "wifi", x, y, alpha(k, 0.35)); c.line((x - 8.0, y + 8.0), (x + 8.0, y - 7.0), &b, 1.8, false) }
        "cable" => { c.frame(x - 8.0, y - 7.0, 16.0, 11.0, 2.5, &b, 1.7); c.line((x, y + 4.0), (x, y + 7.5), &b, 1.7, false); c.line((x - 5.0, y + 8.0), (x + 5.0, y + 8.0), &b, 1.7, false) }
        "bt" => { for (p, q) in [((-4.5, -4.0), (4.5, 4.0)), ((4.5, 4.0), (0.0, 8.5)), ((0.0, 8.5), (0.0, -8.5)), ((0.0, -8.5), (4.5, -4.0)), ((4.5, -4.0), (-4.5, 4.0))] { c.line((x + p.0, y + p.1), (x + q.0, y + q.1), &b, 1.8, false) } }
        "dark" => c.half(x, y, 7.5, &b, 1.8),
        "shot" => { for (sx, sy) in [(-1.0, -1.0), (1.0, -1.0), (-1.0, 1.0), (1.0, 1.0)] { c.line((x + 8.0 * sx, y + 3.5 * sy), (x + 8.0 * sx, y + 8.0 * sy), &b, 1.9, false); c.line((x + 8.0 * sx, y + 8.0 * sy), (x + 3.5 * sx, y + 8.0 * sy), &b, 1.9, false) } c.circle(x, y, 2.6, &b) }
        "sun" => { c.circle(x, y, 3.4, &b); for i in 0..8 { let a = i as f32 * std::f32::consts::FRAC_PI_4; c.line((x + a.cos() * 5.6, y + a.sin() * 5.6), (x + a.cos() * 7.4, y + a.sin() * 7.4), &b, 1.5, false) } }
        "sound" | "mute" => {
            let mut p = tiny_skia::PathBuilder::new(); p.move_to(x - 7.0, y - 2.6); p.line_to(x - 4.0, y - 2.6); p.line_to(x, y - 6.4); p.line_to(x, y + 6.4); p.line_to(x - 4.0, y + 2.6); p.line_to(x - 7.0, y + 2.6); p.close(); if let Some(p) = p.finish() { c.fill(&p, &b) }
            if n == "sound" { c.arc(x, y, 4.2, 50.0, 80.0, 1.6, &b); c.arc(x, y, 7.4, 52.0, 76.0, 1.6, &b) } else { c.line((x + 3.0, y - 3.0), (x + 8.0, y + 3.0), &b, 1.6, false); c.line((x + 8.0, y - 3.0), (x + 3.0, y + 3.0), &b, 1.6, false) }
        }
        "find" => { c.arc(x - 1.0, y - 1.0, 5.0, 0.0, 360.0, 1.8, &b); c.line((x + 2.8, y + 2.8), (x + 6.2, y + 6.2), &b, 1.8, false) }
        "control" => { for (dy, o) in [(-4.2, 3.4), (4.2, -3.4)] { c.frame(x - 7.0, y + dy - 3.0, 14.0, 6.0, 3.0, &b, 1.4); c.circle(x + o, y + dy, 1.7, &b) } }
        n => { c.icon(n, x - 9.0, y - 9.0, 18.0, &b); }
    }
}
pub fn sample() -> Rc<Index> {
    let mut all: Vec<Entry> = ["7-Zip", "Audacity", "Blender", "Calculator", "Discord", "Epic Games Launcher", "Excel", "Firefox", "GIMP", "Krita", "Minecraft Launcher", "Notepad", "Obsidian", "Paint", "Spotify", "Steam", "Terminal", "Visual Studio Code", "WhatsApp", "Word", "Zoom"].iter().map(|n| Entry { name: n.to_string(), sub: "App".into(), icon: format!("a:{n}"), cmd: format!("app:{n}"), kind: APP }).collect();
    all.push(Entry { name: "Sound".into(), sub: "Windows setting".into(), icon: "glyph:speaker/#FF375F".into(), cmd: "url:ms-settings:sound".into(), kind: ACTION }); all.push(Entry { name: "School plan.docx".into(), sub: "Documents".into(), icon: "a:x".into(), cmd: "file:x".into(), kind: FILE });
    Rc::new(Index { all, used: HashMap::new() })
}

// ---------- a folder in the dock fans out ----------
/// The newest files of a folder, or the files of a panel, rise above the dock in a curve. Click one to open it.
pub struct Fan { /** name and path */ pub list: Vec<(String, String)>, more: Option<(String, String)>, hover: Option<usize>, at: std::time::Instant, still: bool, side: i8 }
const STEP: f32 = 58.0;
impl Fan {
    /// `most`: how many fit on the screen. `side`: 0 above the dock, 1 or -1 beside it.
    pub fn new(mut list: Vec<(String, String)>, folder: Option<String>, most: usize, side: i8, still: bool) -> Fan { let n = list.len(); list.truncate(most.max(1)); let left = n - list.len(); let more = folder.map(|f| (if left > 0 { crate::lang::f("{0} more in File Explorer", left) } else { "Open in File Explorer".into() }, f)); Fan { list, more, hover: None, at: std::time::Instant::now(), still, side } }
    fn rows(&self) -> usize { self.list.len() + usize::from(self.more.is_some()) }
    fn t(&self, i: usize) -> f32 { if self.still { return 1.0 } let t = ((self.at.elapsed().as_secs_f32() - i as f32 * 0.016) / 0.26).clamp(0.0, 1.0); 1.0 - (1.0 - t).powi(3) }
    /// The middle of icon i: the row at the bottom is the first one.
    fn place(&self, i: usize) -> (f32, f32) {
        let (w, h) = self.size(); let k = i as f32; let e = self.t(i); if self.side != 0 { let x = if self.side > 0 { 40.0 } else { w - 40.0 }; return (x, h - 34.0 - k * STEP * e) }
        (w - 44.0 - 150.0 * 0.0 + (k * k * 0.95).min(64.0) * e - 68.0, h - 30.0 - k * STEP * e)
    }
    fn at(&self, x: f32, y: f32) -> Option<usize> { (0..self.rows()).find(|i| { let (_, b) = self.place(*i); (y - b).abs() < STEP / 2.0 && x > 0.0 }) }
}
impl View for Fan {
    fn size(&self) -> (f32, f32) { (420.0, self.rows() as f32 * STEP + 14.0) }
    fn moving(&self) -> bool { self.t(self.rows()) < 1.0 }
    fn wants(&self) -> Vec<String> { self.list.iter().map(|l| l.1.clone()).collect() }
    fn draw(&mut self, c: &mut Canvas, e: &Env) {
        let dark = e.st.dark; let label = |c: &mut Canvas, s: &str, right: f32, y: f32, hot: bool, a: f32, left: bool| { let s = crate::lang::t(s); let w = (text_width(s, 13.5, Face::TextBold) + 26.0).min(290.0); let x = if left { right } else { right - w }; let r = [x, y - 15.0, w, 30.0]; if let Some(g) = (e.glass)(r, 15.0) { c.image(&g.pic, r[0], r[1], r[2], r[3], 15.0, false, a) } let b: Rgba = if hot { crate::ui::deep(e.st.accent).0 } else if dark { [24.0, 27.0, 40.0, 0.5] } else { [255.0, 255.0, 255.0, 0.82] }; c.rect(r[0], r[1], r[2], r[3], 15.0, &alpha(b, a).into()); c.frame(r[0] + 0.5, r[1] + 0.5, r[2] - 1.0, r[3] - 1.0, 14.5, &[255.0, 255.0, 255.0, a * 0.2].into(), 1.0); c.text(&format!("\u{200E}{s}"), r[0] + 13.0, r[1], w - 24.0, 30.0, Put::new(13.5, Face::TextBold).middle(), &alpha(if hot { crate::ui::deep(e.st.accent).1 } else { e.st.ink() }, a).into()) };
        for i in (0..self.rows()).rev() {
            let (x, y) = self.place(i); let a = self.t(i); if a <= 0.02 { continue } let hot = self.hover == Some(i); let left = self.side > 0; let z = if hot { 48.0 } else { 44.0 };
            if let Some((name, path)) = self.list.get(i) { let edge = if left { x + 32.0 } else { x - 32.0 }; label(c, name, edge, y, hot, a, left); if let Some(p) = (e.icon)(path) { c.image(&p, x - z / 2.0, y - z / 2.0, z, z, 0.0, true, a) } else if a > 0.5 { crate::fence::picture(c, &crate::fence::Item::new(path, !name.contains('.')), x - 19.0, y - 19.0, 38.0, &Default::default()) } }
            else if let Some((t, _)) = &self.more { let t = t.clone(); let (r, l) = if left { (x + 32.0, true) } else { (x - 32.0, false) }; label(c, &t, r, y, hot, a, l); c.circle(x, y, 17.0, &alpha(if dark { [40.0, 44.0, 60.0, 1.0] } else { WHITE }, a * 0.9).into()); c.icon("folder", x - 9.0, y - 9.0, 18.0, &alpha(e.st.ink(), a).into()); }
        }
    }
    fn over(&mut self, x: f32, y: f32, _: bool) -> Answer { let n = self.at(x, y); let d = n != self.hover; self.hover = n; (d, None) }
    fn click(&mut self, x: f32, y: f32, right: bool) -> Answer { let Some(n) = self.at(x, y) else { return (false, Some("close".into())) }; let p = self.list.get(n).map(|l| l.1.clone()).or(self.more.as_ref().map(|m| m.1.clone())).unwrap_or_default(); (false, Some(if right && n < self.list.len() { format!("menu:file:{p}") } else { format!("file:{p}") })) }
    fn key(&mut self, k: Key) -> Answer { let n = self.rows(); match k { Key::Esc => (false, Some("close".into())), Key::Up => { self.hover = Some(self.hover.map_or(0, |h| (h + 1).min(n - 1))); (true, None) } Key::Down => { self.hover = Some(self.hover.map_or(0, |h| h.saturating_sub(1))); (true, None) } Key::Enter => match self.hover { Some(h) => { let (_, y) = self.place(h); self.click(1.0, y, false) } None => (false, None) }, _ => (false, None) } }
}
