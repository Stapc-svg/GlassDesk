//! Our own menus: glass like everything else, with pictures. What's in one, how it looks, and what the mouse and the keys do. No Windows code.
use crate::{fence::Look, gfx::*, glass::Back, lang::t};

/// One line of a menu. `about`: a second, smaller line; with it the line is higher and its picture is a tile in color.
#[derive(Clone, Default)]
pub struct Line { pub text: String, pub cmd: String, pub tick: bool, pub icon: String, pub about: String, pub note: bool, pub gap: bool, pub sub: Option<Vec<Line>> }
/// One open menu: the first one, or one that opened from a line of it.
pub struct Sheet { pub lines: Vec<Line>, tops: Vec<f32>, pub w: f32, pub h: f32, pub at: Option<usize>, scroll: f32, most: f32, left: f32, right: f32, /** Hebrew: everything the other way around */ pub rtl: bool }
pub const PAD: f32 = 18.0; // room around it for the shadow
const EDGE: f32 = 6.0;
const ROW: f32 = 30.0;
#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Key { Up, Down, Home, End, In, Out, Enter, Letter(char) }
/// What a key or a click does: nothing, close this menu, open the menu of a line, or choose a line.
#[derive(Clone, PartialEq, Debug)]
pub enum Do { Nothing, Close, Open(usize), Choose(String) }

fn high(l: &Line) -> f32 { if l.gap { 11.0 } else if !l.about.is_empty() { 48.0 } else if l.note { 26.0 } else { ROW } }
fn hebrew() -> bool { t("Settings…").chars().any(|c| ('\u{590}'..='\u{6ff}').contains(&c)) }
impl Sheet {
    /// `most`: how high the screen is.
    pub fn new(mut lines: Vec<Line>, most: f32) -> Sheet {
        while lines.last().is_some_and(|l| l.gap) { lines.pop(); } let mut last = true; lines.retain(|l| { let keep = !(l.gap && last); last = l.gap; keep });
        let pictures = lines.iter().any(|l| !l.icon.is_empty()); let ticks = lines.iter().any(|l| l.tick && l.icon.is_empty()); let left = if pictures { 38.0 } else if ticks { 32.0 } else { 14.0 };
        let right = if lines.iter().any(|l| l.sub.is_some() || l.tick && !l.icon.is_empty()) { 34.0 } else { 18.0 };
        let wide = |l: &Line| if l.gap { 0.0 } else { let face = if l.about.is_empty() { Face::Text } else { Face::TextBold }; text_width(t(&l.text), if l.note { 12.5 } else { 13.5 }, face).max(if l.about.is_empty() { 0.0 } else { text_width(t(&l.about), 11.5, Face::Text) }) + if l.about.is_empty() { 0.0 } else { 14.0 } };
        let w = (lines.iter().map(wide).fold(0.0, f32::max) + left + right + 2.0 * EDGE).ceil().clamp(180.0, 400.0); let mut y = EDGE; let tops = lines.iter().map(|l| { let a = y; y += high(l); a }).collect(); let h = y + EDGE;
        Sheet { lines, tops, w, h: h.min(most), at: None, scroll: 0.0, most: (h - most).max(0.0), left, right, rtl: hebrew() }
    }
    /// Where a line is.
    pub fn row(&self, i: usize) -> [f32; 4] { [EDGE, self.tops[i] - self.scroll, self.w - 2.0 * EDGE, high(&self.lines[i])] }
    pub fn inside(&self, x: f32, y: f32) -> bool { x >= 0.0 && y >= 0.0 && x < self.w && y < self.h }
    fn live(&self, i: usize) -> bool { let l = &self.lines[i]; !l.gap && !l.note }
    pub fn hit(&self, x: f32, y: f32) -> Option<usize> { if !self.inside(x, y) { return None } (0..self.lines.len()).find(|i| { let r = self.row(*i); y >= r[1] && y < r[1] + r[3] }).filter(|i| self.live(*i)) }
    pub fn wheel(&mut self, by: f32) -> bool { let o = self.scroll; self.scroll = (o + by).clamp(0.0, self.most); o != self.scroll }
    fn see(&mut self, i: usize) { let r = self.row(i); if r[1] < EDGE { self.scroll += r[1] - EDGE } else if r[1] + r[3] > self.h - EDGE { self.scroll += r[1] + r[3] - self.h + EDGE } self.scroll = self.scroll.clamp(0.0, self.most) }
    pub fn click(&self, i: usize) -> Do { let l = &self.lines[i]; if l.sub.is_some() { Do::Open(i) } else { Do::Choose(l.cmd.clone()) } }
    pub fn key(&mut self, k: Key, first: bool) -> Do {
        let n = self.lines.len(); let live: Vec<usize> = (0..n).filter(|i| self.live(*i)).collect(); if live.is_empty() { return if k == Key::Out { Do::Close } else { Do::Nothing } }
        let now = self.at.and_then(|a| live.iter().position(|i| *i == a)); let go = |s: &mut Sheet, i: usize| { s.at = Some(live[i]); s.see(live[i]) };
        match k {
            Key::Down => go(self, now.map_or(0, |i| (i + 1) % live.len())), Key::Up => go(self, now.map_or(live.len() - 1, |i| (i + live.len() - 1) % live.len())), Key::Home => go(self, 0), Key::End => go(self, live.len() - 1),
            Key::In => if let Some(i) = self.at.filter(|i| self.lines[*i].sub.is_some()) { return Do::Open(i) }, Key::Out => return if first { Do::Nothing } else { Do::Close }, Key::Enter => if let Some(i) = self.at { return self.click(i) },
            Key::Letter(c) => { let c = c.to_lowercase().next(); let hits: Vec<usize> = (0..live.len()).filter(|i| t(&self.lines[live[*i]].text).chars().next().and_then(|a| a.to_lowercase().next()) == c).collect(); if let Some(i) = hits.iter().find(|i| now.is_none_or(|n| **i > n)).or(hits.first()) { go(self, *i); if hits.len() == 1 && self.lines[live[*i]].sub.is_none() { return Do::Choose(self.lines[live[*i]].cmd.clone()) } } }
        }
        Do::Nothing
    }
    /// Draws it with its top left corner at 0,0 of the canvas.
    pub fn draw(&self, c: &mut Canvas, l: &Look, back: Option<&Back>, open: Option<usize>) {
        let (w, h, r) = (self.w, self.h, Self::round(l)); l.skin(c, [0.0, 0.0, w, h], r, back, None); let (fill, on) = crate::ui::deep(l.accent); let (ink, sub) = (l.text(), l.sub());
        // the lines are drawn on their own picture, so nothing sticks out when there are more than fit
        crate::sheet::part(c, [0.0, 2.0, w, h - 4.0], |c| for (i, q) in self.lines.iter().enumerate() {
            let b = self.row(i); if b[1] > h || b[1] + b[3] < 0.0 { continue } let mid = b[1] + b[3] / 2.0; let turn = |x: f32, wide: f32| if self.rtl { w - x - wide } else { x };
            if q.gap { c.line((14.0, mid), (w - 14.0, mid), &alpha(ink, 0.14).into(), 1.0, false); continue }
            let hot = self.at == Some(i) || open == Some(i); let own = !q.about.is_empty();
            if hot { let round = (r - EDGE * 0.6).clamp(4.0, 10.0); c.rect(b[0], b[1], b[2], b[3], round, &Brush::across(vec![fill, [fill[0] * 0.9, fill[1] * 0.9, fill[2] * 0.92, 1.0]], 90.0, b[0], b[1], b[2], b[3])); c.frame(b[0] + 0.5, b[1] + 0.5, b[2] - 1.0, b[3] - 1.0, round - 0.5, &Brush::across(vec![[255.0, 255.0, 255.0, 0.34], [255.0, 255.0, 255.0, 0.05]], 90.0, b[0], b[1], b[2], b[3]), 1.0) }
            let k = if hot { on } else if q.note { sub } else { ink }; let (left, right) = (self.left + EDGE + if own { 14.0 } else { 0.0 }, self.right); let room = w - left - right + 6.0;
            let words = |c: &mut Canvas, s: &str, size: f32, face: Face, k: Rgba, y: f32, h: f32| { let p = Put::new(size, face).middle(); c.text(s, turn(left, room), y, room, h, if self.rtl { p.right() } else { p }, &k.into()) };
            if own {
                tile(c, &q.icon, turn(EDGE + 9.0, 32.0), mid - 16.0, 32.0); words(c, t(&q.text), 13.5, Face::TextBold, k, mid - 17.0, 18.0); words(c, t(&q.about), 11.5, Face::Text, if hot { alpha(on, 0.82) } else { sub }, mid + 1.0, 16.0)
            } else {
                if !q.icon.is_empty() { picture(c, &q.icon, turn(EDGE + 11.0, 18.0), mid - 9.0, 18.0, if hot { on } else { alpha(ink, 0.86) }) }
                words(c, t(&q.text), if q.note { 12.5 } else { 13.5 }, Face::Text, k, b[1], b[3])
            }
            let side = |c: &mut Canvas, p: [(f32, f32); 3]| if let Some(p) = crate::code::curve(&p, false, false) { c.stroke(&p, &alpha(k, 0.9).into(), 1.8, false) };
            if q.sub.is_some() { let x = turn(w - 23.0, 5.0); if self.rtl { side(c, [(x + 4.6, mid - 4.4), (x, mid), (x + 4.6, mid + 4.4)]) } else { side(c, [(x, mid - 4.4), (x + 4.6, mid), (x, mid + 4.4)]) } }
            else if q.tick { let x = if q.icon.is_empty() { turn(EDGE + 11.0, 11.0) } else { turn(w - 27.0, 11.0) }; side(c, [(x, mid + 0.4), (x + 3.8, mid + 4.0), (x + 10.6, mid - 4.2)]) }
        });
        if self.most > 0.0 { let all = self.h + self.most; let th = (h * h / all).max(30.0); c.rect(w - 6.0, 6.0 + (h - 12.0 - th) * self.scroll / self.most, 3.0, th, 1.5, &alpha(ink, 0.3).into()) }
    }
    pub fn round(l: &Look) -> f32 { l.radius.clamp(6.0, 16.0) }
}

/// The marketplace's sign: a shopping bag with a star on it.
pub fn bag(c: &mut Canvas, x: f32, y: f32, d: f32, k: Rgba, star: Option<Rgba>) {
    let z = d / 24.0; let b: Brush = k.into(); let p = |a: f32, b: f32| (x + a * z, y + b * z);
    let mut q = tiny_skia::PathBuilder::new(); let (a, e) = (p(5.2, 8.4), p(18.8, 8.4)); q.move_to(a.0, a.1); q.line_to(e.0, e.1);
    let (l, m) = (p(20.0, 19.0), p(20.2, 21.2)); q.line_to(l.0, l.1); let n = p(17.8, 21.2); q.quad_to(m.0, m.1, n.0, n.1); let n = p(6.2, 21.2); q.line_to(n.0, n.1); let (m, n) = (p(3.8, 21.2), p(4.0, 19.0)); q.quad_to(m.0, m.1, n.0, n.1); q.close();
    if let Some(q) = q.finish() { if star.is_some() { c.fill(&q, &b) } else { c.stroke(&q, &b, 1.7 * z, false) } }
    let t = p(12.0, 7.8); c.arc(t.0, t.1, 3.7 * z, -90.0, 180.0, 1.8 * z, &b); let _ = star.map(|s| c.icon("star", x + 7.4 * z, y + 10.0 * z, 9.2 * z, &s.into()));
}
/// The colored tile of the marketplace, or a picture on a gray one.
pub fn tile(c: &mut Canvas, icon: &str, x: f32, y: f32, d: f32) {
    let l = if icon == "market" { ["#FF8A3D", "#F0386B"] } else { ["#8A8F9E", "#5B6070"] }.map(|h| hex(h).unwrap());
    c.rect(x, y, d, d, d * 0.27, &Brush::across(l.to_vec(), 60.0, x, y, d, d)); c.frame(x + 0.5, y + 0.5, d - 1.0, d - 1.0, d * 0.27 - 0.5, &Brush::across(vec![[255.0, 255.0, 255.0, 0.5], [255.0, 255.0, 255.0, 0.06]], 90.0, x, y, d, d), 1.0);
    if icon == "market" { bag(c, x + d * 0.17, y + d * 0.13, d * 0.66, WHITE, Some(l[1])) } else { picture(c, icon, x + d * 0.22, y + d * 0.22, d * 0.56, WHITE) }
}
/// A small picture in one color.
fn picture(c: &mut Canvas, n: &str, x: f32, y: f32, d: f32, k: Rgba) {
    let z = d / 18.0; let b: Brush = k.into(); let mid = (x + d / 2.0, y + d / 2.0);
    match n {
        "market" => bag(c, x, y, d, k, None),
        "find" | "control" | "dark" | "wifi" | "shot" => crate::views::glyph(c, n, mid.0, mid.1, k),
        // an eye, open or closed
        "eye" | "eye-off" => { let e = |up: f32| { let mut p = tiny_skia::PathBuilder::new(); p.move_to(x + 1.0 * z, mid.1); p.quad_to(mid.0, mid.1 + up * z, x + 17.0 * z, mid.1); p.finish() }; for p in [e(-10.5), e(10.5)].into_iter().flatten() { c.stroke(&p, &b, 1.5 * z, false) } c.circle(mid.0, mid.1, 2.5 * z, &b); if n == "eye-off" { c.line((x + 3.0 * z, y + 15.5 * z), (x + 15.0 * z, y + 2.5 * z), &b, 1.6 * z, false) } }
        // panels on a desktop, squares of widgets, files on top of each other, a dock, letters of code
        "panels" => for (a, e, w, h) in [(1.5, 2.0, 6.5, 14.0), (10.0, 2.0, 6.5, 6.0), (10.0, 10.0, 6.5, 6.0)] { c.frame(x + a * z, y + e * z, w * z, h * z, 1.8 * z, &b, 1.5 * z) },
        "widgets" => for (a, e) in [(1.6, 1.6), (10.0, 1.6), (1.6, 10.0), (10.0, 10.0)] { c.rect(x + a * z, y + e * z, 6.4 * z, 6.4 * z, 1.9 * z, &b) },
        "stack" => { c.frame(x + 2.0 * z, y + 6.5 * z, 14.0 * z, 9.5 * z, 2.0 * z, &b, 1.5 * z); c.line((x + 4.0 * z, y + 4.0 * z), (x + 14.0 * z, y + 4.0 * z), &b, 1.5 * z, false); c.line((x + 6.0 * z, y + 1.6 * z), (x + 12.0 * z, y + 1.6 * z), &b, 1.5 * z, false) }
        "code" => for s in [-1.0, 1.0] { c.line((mid.0 + 3.6 * s * z, mid.1 - 4.8 * z), (mid.0 + 8.0 * s * z, mid.1), &b, 1.7 * z, false); c.line((mid.0 + 8.0 * s * z, mid.1), (mid.0 + 3.6 * s * z, mid.1 + 4.8 * z), &b, 1.7 * z, false) },
        "apps" => for a in 0..3 { for e in 0..3 { c.rect(x + (2.0 + 5.2 * a as f32) * z, y + (2.0 + 5.2 * e as f32) * z, 3.6 * z, 3.6 * z, 1.1 * z, &b) } },
        "broom" => { c.line((x + 15.5 * z, y + 2.0 * z), (x + 9.4 * z, y + 8.2 * z), &b, 1.7 * z, false); for a in [0.0, 2.6, 5.2] { c.line((x + (6.2 + a * 0.75) * z, y + (7.0 + a * 0.72) * z), (x + (1.8 + a) * z, y + (12.0 + a * 0.85) * z), &b, 1.6 * z, false) } }
        "exit" => { c.arc(mid.0, mid.1 + 0.6 * z, 6.4 * z, 35.0, 290.0, 1.7 * z, &b); c.line((mid.0, y + 1.4 * z), (mid.0, y + 8.6 * z), &b, 1.7 * z, false) }
        "about" => { c.circle(mid.0, mid.1, 0.01, &b); c.arc(mid.0, mid.1, 7.2 * z, 0.0, 360.0, 1.5 * z, &b); c.circle(mid.0, mid.1 - 3.3 * z, 1.05 * z, &b); c.line((mid.0, mid.1 - 0.5 * z), (mid.0, mid.1 + 3.8 * z), &b, 1.7 * z, false) }
        n if n.starts_with('#') => { c.circle(mid.0, mid.1, 6.5 * z, &hex(n).unwrap_or(k).into()) }
        n => { c.icon(n, x, y, d, &b); }
    }
}
/// The menu of the tray icon, for test pictures.
#[cfg(any(test, not(windows)))]
pub fn sample() -> Vec<Line> {
    let l = |t: &str, i: &str, tick: bool| Line { text: t.into(), cmd: t.into(), icon: i.into(), tick, ..Default::default() }; let gap = || Line { gap: true, ..Default::default() }; let sub = |t: &str, i: &str, s: Vec<Line>| Line { sub: Some(s), ..l(t, i, false) };
    vec![Line { about: "Get more widgets, all free".into(), ..l("Marketplace", "market", false) }, gap(), l("Hide everything", "eye-off", false), l("Tidy the desktop into panels", "panels", true), l("New panel…", "plus", false), l("Stack files of the same type", "stack", true), gap(), sub("Widgets", "widgets", vec![l("Clock", "", true), l("Calendar", "", true), l("Weather", "", false)]), l("Make a widget…", "star", false), l("Write a widget with code…", "code", false), gap(), l("Organize the desktop…", "folder", false), l("Tidy up old files…", "broom", false), gap(),
        l("Search", "find", false), l("Applications", "apps", false), l("Control Center", "control", false), gap(), sub("Look", "dark", vec![l("Dark", "", true), l("Light", "", false)]), l("24-hour clock", "clock", true), gap(), l("Good to know", "about", false), l("Look for updates…", "refresh", false), l("Settings…", "gear", false), l("Exit", "exit", false)]
}
