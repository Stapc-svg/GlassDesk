//! The dock: what's in it, where everything stands, how icons grow under the mouse, and how it looks. No Windows code in here.
use crate::{code, fence::Look, gfx::*, glass::Back, when};
use chrono::{Datelike, Timelike};
use serde_json::Value;
use std::{collections::HashMap, rc::Rc, time::Instant};
use tiny_skia::{FilterQuality, Pixmap, PixmapPaint, Transform};

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Kind { Start, App, Group, Running, Panel, Folder, Trash, Widget, Minimized }
#[derive(Clone, Debug)]
pub struct Item {
    pub kind: Kind, pub path: String, pub name: String, pub picture: String, pub members: Vec<Item>, pub line: bool,
    // while GlassDesk runs
    pub exe: String, pub windows: Vec<isize>, pub front: bool, pub size: f32, pub shown: f32, pub bounce: Option<Instant>,
    /** the bounce ends after so many seconds, when the icon is down */ pub land: Option<f32>, /** on its way out: it gets smaller first */ pub gone: bool, /** how far it still is from its place, after the order changed */ pub off: f32,
}
/// The dock's widgets: (id, name).
pub const WIDGETS: [(&str, &str); 8] = [("clock", "Clock"), ("date", "Date"), ("weather", "Weather"), ("system", "CPU and memory"), ("network", "Network speed"), ("battery", "Battery"), ("timer", "Focus timer"), ("media", "Now playing")];
fn esc(s: &str) -> String { s.replace('|', "%7C").replace('*', "%2A").replace('\n', " ") }
fn unesc(s: &str) -> String { s.replace("%2A", "*").replace("%7C", "|") }
/// A line of the settings without its doubled \. When every group of them is even, they're doubled.
pub fn plain(l: &str) -> String { let (mut run, mut odd) = (0, false); for c in l.chars().chain([' ']) { if c == '\\' { run += 1 } else { odd |= run % 2 == 1; run = 0 } } if odd { l.into() } else { code::unescape(l) } }
const HZ: f32 = 2.1; // hops in a second
const HOPS: f32 = 6.0;
impl Item {
    pub fn new(kind: Kind, path: &str, name: &str) -> Item { Item { kind, path: path.into(), name: name.into(), picture: String::new(), members: vec![], line: false, exe: String::new(), windows: vec![], front: false, size: 1.0, shown: 1.0, bounce: None, land: None, gone: false, off: 0.0 } }
    pub fn app(path: &str) -> Item {
        let p = std::path::Path::new(path); let ext = p.extension().map(|e| e.to_string_lossy().to_lowercase()).unwrap_or_default();
        let base = path.rsplit(['\\', '/']).next().unwrap_or(path);
        let name = if path.to_lowercase().ends_with("\\explorer.exe") { "File Explorer".to_string() } else if matches!(ext.as_str(), "lnk" | "exe" | "url") { base[..base.len() - ext.len() - 1].to_string() } else { base.to_string() };
        Item::new(Kind::App, path, &name)
    }
    /// The same lines as in the regular GlassDesk: kind|path|name|picture|sep, or group|name|path*name*path*name.
    pub fn save(&self) -> String {
        let k = match self.kind { Kind::Start => "start", Kind::App | Kind::Running | Kind::Minimized => "app", Kind::Group => "group", Kind::Panel => "fence", Kind::Folder => "folder", Kind::Trash => "trash", Kind::Widget => "widget" };
        if self.kind == Kind::Group { return format!("group|{}|{}{}", esc(&self.name), self.members.iter().map(|m| format!("{}*{}", esc(&m.path), esc(&m.name))).collect::<Vec<_>>().join("*"), if self.line { "|sep" } else { "" }) }
        format!("{k}|{}|{}{}{}", esc(&self.path), esc(&self.name), if self.picture.is_empty() && !self.line { String::new() } else { format!("|{}", esc(&self.picture)) }, if self.line { "|sep" } else { "" })
    }
    pub fn parse(l: &str) -> Option<Item> {
        let p: Vec<&str> = l.split('|').collect();
        if p.len() < 2 { return None }
        if p[0] == "group" {
            let m: Vec<&str> = p.get(2)?.split('*').collect();
            let mut g = Item::new(Kind::Group, "", &unesc(p[1]));
            g.members = m.chunks_exact(2).map(|m| Item::new(Kind::App, &unesc(m[0]), &unesc(m[1]))).collect(); g.line = p.get(3) == Some(&"sep");
            return (!g.members.is_empty()).then_some(g);
        }
        let k = match p[0] { "start" => Kind::Start, "app" => Kind::App, "fence" => Kind::Panel, "folder" => Kind::Folder, "trash" => Kind::Trash, "widget" => Kind::Widget, _ => return None };
        let mut i = Item::new(k, &unesc(p[1]), &p.get(2).map(|n| unesc(n)).unwrap_or_default());
        i.picture = p.get(3).map(|n| unesc(n)).unwrap_or_default(); i.line = p.get(4) == Some(&"sep");
        Some(i)
    }
    /// A line in the settings. The regular GlassDesk writes every \ twice there, and so does this one now; test versions before 0.9.2 wrote it once.
    pub fn read(l: &str) -> Option<Item> { Item::parse(&plain(l)) }
    pub fn write(&self) -> String { code::escape(&self.save()) }
    /// How high it is while it bounces, from 0 to 1.
    fn hop(&self) -> f32 { self.bounce.map_or(0.0, |b| { let p = b.elapsed().as_secs_f32(); if p < self.land.unwrap_or(HOPS / HZ) { (p * HZ * std::f32::consts::PI).sin().abs() * (1.0 - p / 3.4) } else { 0.0 } }) }
    /// Its window is there: this hop is the last one.
    pub fn arrive(&mut self) { if let (Some(b), None) = (self.bounce, self.land) { let p = b.elapsed().as_secs_f32(); if p > 0.4 { self.land = Some((p * HZ).ceil() / HZ) } } }
    pub fn wide(&self) -> bool { self.kind == Kind::Widget && matches!(self.path.as_str(), "system" | "network" | "media") }
    pub fn applike(&self) -> bool { matches!(self.kind, Kind::Start | Kind::App | Kind::Group | Kind::Running) }
    /// The name of its picture in the cache.
    pub fn key(&self) -> String { match self.kind { Kind::Group => format!("group:{}", self.members.iter().map(|m| m.path.as_str()).collect::<Vec<_>>().join("*")), Kind::Trash => crate::fence::RECYCLE.into(), Kind::Widget => format!("widget:{}", self.path), Kind::Start => "start".into(), Kind::Panel => format!("panel:{}", self.path), Kind::Minimized => format!("small:{}", self.path), _ if !self.picture.is_empty() => self.picture.clone(), _ => self.path.clone() } }
}

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Edge { Bottom, Left, Right }
/// How the dock looks, from the settings.
#[derive(Clone)]
pub struct Style { pub dark: bool, pub accent: Rgba, pub look: String, /** the glass: the same as your panels, unless the dock has a look of its own */ pub base: Look, pub radius: f32, pub border: bool, pub shine: bool, pub labels: bool, pub dots: bool, pub tiles: bool, pub icons: String, pub color: Rgba }
impl Style {
    pub fn from(c: &crate::cfg::Cfg, dark: bool) -> Style {
        // the dock of the regular GlassDesk calls the look of everything else "liquid", "frosted" or "glass"
        let look = match c.get("DockLook").unwrap_or("auto").trim() { l @ ("dark" | "light" | "clear" | "frost" | "midnight" | "aurora") => l, _ => "auto" }.to_string();
        let own = hex(c.get("DockColor").unwrap_or("").trim()); let dark = match look.as_str() { "dark" | "midnight" | "aurora" => true, "light" => false, _ => dark };
        // a color of your own decides whether the words on it are light or dark
        let dark = own.map_or(dark, |k| k[0] * 0.299 + k[1] * 0.587 + k[2] * 0.114 < 150.0);
        let mut base = Look::from(c, dark); let two = |a, b| [hex(a).unwrap(), hex(b).unwrap()];
        match look.as_str() { "clear" => { base.glass = crate::fence::Glass::Liquid; base.solid = false } "frost" => { base.glass = crate::fence::Glass::Frosted; base.solid = false } "midnight" => base.ends = two("#10142C", "#080A1A"), "aurora" => base.ends = two("#301860", "#0A485C"), _ => {} }
        if let Some(o) = own { base.ends = [o, o]; base.glow = None; base.solid = false } if let Some(t) = c.get("DockOpacity").and_then(|t| t.trim().parse::<f32>().ok()) { base.tint = t.clamp(0.0, 100.0) / 100.0 }
        Style { dark, accent: crate::ui::accent(c), base, radius: c.num("DockRadius", 22.0).clamp(0.0, 40.0) as f32, border: c.on("DockBorder", true), shine: c.on("DockShine", true), labels: c.on("DockLabels", true), dots: c.on("DockDots", true),
            tiles: c.on("DockTiles", true), icons: c.get("DockIconStyle").unwrap_or("default").trim().to_string(), color: hex(c.get("DockIconTint").unwrap_or("").trim()).unwrap_or([61.0, 139.0, 255.0, 1.0]), look }
    }
    pub fn ink(&self) -> Rgba { if self.dark { [246.0, 247.0, 252.0, 0.96] } else { [18.0, 20.0, 28.0, 0.94] } }
}

pub struct Dock { pub items: Vec<Item>, pub edge: Edge, pub size: f32, pub most: f32, pub effect: String, pub mouse: Option<(f32, f32)>, pub awake: f32, pub hover: Option<usize>, pub press: Option<usize>, pub drop: Option<usize>, /** the pressed icon hangs on the mouse */ pub lift: bool, pub away: f32, pub hide: bool, last: Instant, /** where the mouse was last, along the dock: icons get small again around that place */ pub anchor: f32, /** an icon that was on its way out is gone now */ pub left: bool, pub lite: bool, /** Start, apps and widgets each have their own part of the size */ pub parts: [f32; 3], /** between two icons */ pub gap: f32, /** the icon that hopped last because the mouse came to it */ hopped: Option<usize> }
pub const PAD: f32 = 7.0;
const FOOT: f32 = 7.0; // room for the dots
pub const MARGIN: f32 = 6.0; // between the dock and the edge of the screen
pub const ABOVE: f32 = 40.0; // room for the name over an icon
impl Dock {
    pub fn new(items: Vec<Item>, c: &crate::cfg::Cfg) -> Dock { let mut d = Dock { items, edge: Edge::Bottom, size: 48.0, most: 1.5, effect: String::new(), mouse: None, awake: 0.0, hover: None, press: None, drop: None, lift: false, away: 1.0, hide: false, last: Instant::now(), anchor: f32::NAN, left: false, lite: false, parts: [1.0; 3], gap: 7.0, hopped: None }; d.style(c); d }
    pub fn style(&mut self, c: &crate::cfg::Cfg) {
        self.edge = match c.get("DockEdge").map(str::trim) { Some("left") => Edge::Left, Some("right") => Edge::Right, _ => Edge::Bottom };
        self.size = c.num("DockIcon", 48.0).clamp(28.0, 96.0) as f32;
        self.parts = ["DockStartSize", "DockAppSize", "DockWidgetSize"].map(|k| (c.num(k, 100.0) as f32 / 100.0).clamp(0.4, 1.0));
        self.gap = c.num("DockGap", 7.0).clamp(0.0, 24.0) as f32;
        self.effect = c.get("DockEffect").unwrap_or("magnify").trim().to_string();
        self.most = match self.effect.as_str() { "magnify" => c.num("DockMag", 150.0).clamp(100.0, 250.0) as f32 / 100.0, "grow" => 1.18, _ => 1.0 };
    }
    pub fn flat(&self) -> bool { self.edge == Edge::Bottom }
    /// How thick the bar is.
    pub fn thick(&self) -> f32 { self.size + 2.0 * PAD + FOOT - 2.0 }
    fn part(&self, i: &Item) -> f32 { self.parts[match i.kind { Kind::Start => 0, Kind::Widget => 2, _ => 1 }] }
    /// How big it is next to the size of the dock, at rest.
    pub fn rest(&self, i: &Item) -> f32 { self.part(i) }
    fn long(&self, i: &Item) -> f32 { let s = if i.wide() && self.flat() { self.size * 1.9 } else { self.size }; s * i.size * i.shown * self.part(i) }
    /// A line stands where the apps end, and where you put one yourself.
    fn line(&self, i: usize) -> bool { i + 1 < self.items.len() && (self.items[i].line || self.items[i].applike() != self.items[i + 1].applike()) }
    /// The length when everything that comes or goes is there in its full size.
    fn whole(&self) -> f32 { 2.0 * PAD - self.gap + 3.0 + self.items.iter().enumerate().map(|(i, t)| self.long(t) / t.size / t.shown.max(0.001) + self.gap + if self.line(i) { 13.0 } else { 0.0 }).sum::<f32>() }
    fn total(&self, normal: bool) -> f32 { 2.0 * PAD - self.gap + 3.0 + self.items.iter().enumerate().map(|(i, t)| (if normal { self.long(t) / t.size } else { self.long(t) }) + self.gap * t.shown + if self.line(i) { 13.0 } else { 0.0 }).sum::<f32>() }
    /// The size of the whole window: the bar at its longest, and room for big icons and names.
    pub fn window(&self) -> (f32, f32) {
        let l = self.whole() + (self.most - 1.0) * self.size * 4.6 + 60.0;
        let t = MARGIN + self.thick() + (self.most - 1.0) * self.size + ABOVE + 14.0;
        if self.flat() { (l, t) } else { (t + 150.0, l) }
    }
    /// Where the bar and every icon stand now: [x, y, w, h] in the window.
    pub fn places(&self) -> ([f32; 4], Vec<[f32; 4]>) {
        let (ww, wh) = self.window(); let along = if self.flat() { ww } else { wh };
        let (len, base) = (self.total(false), self.total(true));
        let start0 = (along - base) / 2.0;
        // what grew before the mouse moves the start to the left, so the icon under the mouse stays under it
        let m = self.mouse.map(|m| if self.flat() { m.0 } else { m.1 }).unwrap_or(if self.anchor.is_nan() { along / 2.0 } else { self.anchor });
        let mut before = 0.0; let mut x = start0 + PAD + 1.5;
        for (i, t) in self.items.iter().enumerate() { let n = self.long(t) / t.size; let grew = self.long(t) - n; before += grew * ((m - x) / n.max(1.0)).clamp(0.0, 1.0); x += n + self.gap * t.shown + if self.line(i) { 13.0 } else { 0.0 } }
        let start = (start0 - before).clamp(0.0, (along - len).max(0.0));
        let th = self.thick(); let slide = self.away * (th + MARGIN + 4.0);
        let bar = match self.edge { Edge::Bottom => [start, wh - MARGIN - th + slide, len, th], Edge::Left => [MARGIN - slide, start, th, len], Edge::Right => [ww - MARGIN - th + slide, start, th, len] };
        let mut x = start + PAD + 1.5; let mut out = vec![];
        for (i, t) in self.items.iter().enumerate() {
            let (n, s) = (self.long(t), self.size * t.size * t.shown * self.part(t)); let up0 = self.size * (1.0 - self.part(t)) / 2.0;
            let up = t.hop() * self.size * 0.42;
            let up = up + up0;
            out.push(match self.edge {
                Edge::Bottom => [x, bar[1] + th - FOOT - PAD + 2.0 - s - up, n, s],
                Edge::Left => [bar[0] + FOOT + PAD - 2.0 + up, x, s, n],
                Edge::Right => [bar[0] + th - FOOT - PAD + 2.0 - s - up, x, s, n],
            });
            x += n + self.gap * t.shown + if self.line(i) { 13.0 } else { 0.0 };
        }
        (bar, out)
    }
    pub fn at(&self, x: f32, y: f32) -> Option<usize> {
        let (b, l) = self.places();
        if self.away > 0.5 { return None }
        l.iter().enumerate().position(|(i, r)| !self.items[i].gone && if self.flat() { x >= r[0] - self.gap / 2.0 && x < r[0] + r[2] + self.gap / 2.0 && y >= r[1].min(b[1]) } else { y >= r[1] - self.gap / 2.0 && y < r[1] + r[3] + self.gap / 2.0 && x >= b[0].min(r[0]) && x < (b[0] + b[2]).max(r[0] + r[2]) })
    }
    /// Is this point on the bar or on an icon? Everywhere else, clicks go to what's behind.
    pub fn solid(&self, x: f32, y: f32) -> bool { let (b, l) = self.places(); std::iter::once(&b).chain(l.iter()).any(|r| x >= r[0] && y >= r[1] && x < r[0] + r[2] && y < r[1] + r[3] + MARGIN) }
    /// Where something dropped here would go in.
    pub fn slot(&self, x: f32, y: f32) -> usize { let (_, l) = self.places(); l.iter().position(|r| if self.flat() { x < r[0] + r[2] / 2.0 } else { y < r[1] + r[3] / 2.0 }).unwrap_or(l.len()) }
    /// The length it would have at rest, for its place on the screen.
    pub fn full(&self) -> f32 { self.whole() }
    /// Puts an icon somewhere else. The others glide to their new places.
    pub fn shift(&mut self, from: usize, to: usize) {
        if from == to || from >= self.items.len() || to >= self.items.len() { return } let k = usize::from(!self.flat()); let was: Vec<f32> = self.places().1.iter().map(|r| r[k]).collect();
        let t = self.items.remove(from); self.items.insert(to, t); let now: Vec<f32> = self.places().1.iter().map(|r| r[k]).collect();
        for (i, t) in self.items.iter_mut().enumerate() { let old = if i == to { from } else { let mut o = i; if i > to { o -= 1 } if o >= from { o += 1 } o }; t.off += was[old] - now[i] }
    }
    /// A new icon. What the mouse is on stays what it is.
    pub fn insert(&mut self, n: usize, i: Item) { self.items.insert(n, i); for h in [&mut self.hover, &mut self.press] { if let Some(h) = h { if *h >= n { *h += 1 } } } }
    /// The icon that hung on the mouse glides from there to its place.
    pub fn let_go(&mut self) { if let (true, Some(i), Some(m)) = (self.lift, self.press, self.mouse) { if let Some(r) = self.places().1.get(i).copied() { let d = if self.flat() { m.0 - r[0] - r[2] / 2.0 } else { m.1 - r[1] - r[3] / 2.0 }; self.items[i].off = d } } self.lift = false; self.press = None }
    /// Moves every animation on. True while something still moves.
    pub fn step(&mut self) -> bool {
        let dt = self.last.elapsed().as_secs_f32().min(0.05); self.last = Instant::now();
        let toward = |v: &mut f32, to: f32, speed: f32| { let d = to - *v; if d.abs() < 0.004 || dt == 0.0 && d.abs() < 0.01 { let m = *v != to; *v = to; m } else { *v += d * (1.0 - (-dt * speed).exp()); true } };
        let mut go = toward(&mut self.away, if self.hide { 1.0 } else { 0.0 }, 14.0);
        go |= toward(&mut self.awake, if self.mouse.is_some() && !self.hide && !self.lite { 1.0 } else { 0.0 }, 16.0);
        // "bounce": an icon hops once when the mouse comes to it
        if self.hover != self.hopped { self.hopped = self.hover; if self.effect == "bounce" && !self.lite && self.press.is_none() { if let Some(t) = self.hover.and_then(|h| self.items.get_mut(h)).filter(|t| t.bounce.is_none()) { t.bounce = Some(Instant::now()); t.land = Some(1.0 / HZ) } } }
        let reach = self.size * 2.9;
        // distances are measured on the dock as it is at rest, so nothing trembles
        let m = self.mouse.map(|m| if self.flat() { m.0 } else { m.1 }); if let Some(m) = m { self.anchor = m }
        let (ww, wh) = self.window(); let mut x = ((if self.flat() { ww } else { wh }) - self.total(true)) / 2.0 + PAD + 1.5;
        for i in 0..self.items.len() {
            let n = self.long(&self.items[i]) / self.items[i].size; let gap = self.gap * self.items[i].shown + if self.line(i) { 13.0 } else { 0.0 };
            let to = match m { Some(m) if self.effect == "magnify" => { let d = (m - x - n / 2.0).abs() - (n - self.size).max(0.0) / 2.0; let c = (d.max(0.0) / reach).min(1.0); 1.0 + (self.most - 1.0) * (c * std::f32::consts::FRAC_PI_2).cos().powi(2) * self.awake } Some(_) if self.effect == "grow" && self.hover == Some(i) => self.most, _ => 1.0 };
            let t = &mut self.items[i];
            go |= toward(&mut t.size, to, 26.0); go |= toward(&mut t.shown, if t.gone { 0.0 } else { 1.0 }, 14.0); if t.off.abs() < 0.3 { go |= t.off != 0.0; t.off = 0.0 } else { t.off *= (-dt * 18.0).exp(); go = true }
            if t.bounce.is_some_and(|b| b.elapsed().as_secs_f32() > t.land.unwrap_or(HOPS / HZ)) { t.bounce = None; t.land = None } go |= t.bounce.is_some();
            x += n + gap;
        }
        let mut i = 0; while i < self.items.len() { if self.items[i].gone && self.items[i].shown < 0.03 { self.items.remove(i); self.left = true; for h in [&mut self.hover, &mut self.press] { *h = h.and_then(|h| match h.cmp(&i) { std::cmp::Ordering::Less => Some(h), std::cmp::Ordering::Equal => None, _ => Some(h - 1) }) } } else { i += 1 } }
        go || self.left
    }

    // ---------- drawing ----------
    pub fn draw(&self, c: &mut Canvas, s: &Style, glass: Option<&Back>, tiles: &HashMap<String, Tile>) {
        let (b, l) = self.places();
        panel(c, s, b, if self.lite { None } else { glass }); let held = self.press.filter(|_| self.lift).zip(self.mouse);
        for (i, t) in self.items.iter().enumerate() {
            let r = l[i];
            if self.line(i) { let q = l[i + 1]; let a = 0.24 * t.shown.min(self.items[i + 1].shown); if self.flat() { let x = (r[0] + r[2] + q[0]) / 2.0; c.line((x, b[1] + 12.0), (x, b[1] + b[3] - 14.0), &alpha(s.ink(), a).into(), 1.2, false) } else { let y = (r[1] + r[3] + q[1]) / 2.0; c.line((b[0] + 12.0, y), (b[0] + b[2] - 12.0, y), &alpha(s.ink(), a).into(), 1.2, false) } }
            if self.drop == Some(i) { c.rect(r[0] - 4.0, r[1] - 4.0, r[2] + 8.0, r[3] + 8.0, r[3] * 0.27, &alpha(s.accent, 0.55).into()) }
            if held.is_some_and(|h| h.0 == i) { continue }
            let q = if self.flat() { [r[0] + t.off, r[1], r[2], r[3]] } else { [r[0], r[1] + t.off, r[2], r[3]] };
            if let Some(p) = tiles.get(&t.key()) { p.put(c, q, if self.press == Some(i) { 0.62 } else { 1.0 } * (t.shown * 1.4).min(1.0), t.size < 1.004 && t.shown > 0.996) }
            // the dots: one for each window, a bar for the app in front
            if s.dots && !t.windows.is_empty() && t.kind != Kind::Minimized {
                let n = t.windows.len().min(3); let k: Brush = if t.front { s.accent } else { alpha(s.ink(), 0.75) }.into();
                let mid = if self.flat() { (r[0] + r[2] / 2.0, b[1] + b[3] - 5.0) } else if self.edge == Edge::Left { (b[0] + 5.0, r[1] + r[3] / 2.0) } else { (b[0] + b[2] - 5.0, r[1] + r[3] / 2.0) };
                if t.front { if self.flat() { c.rect(mid.0 - 7.0, mid.1 - 1.8, 14.0, 3.6, 1.8, &k) } else { c.rect(mid.0 - 1.8, mid.1 - 7.0, 3.6, 14.0, 1.8, &k) } }
                else { for q in 0..n { let o = (q as f32 - (n - 1) as f32 / 2.0) * 6.0; if self.flat() { c.circle(mid.0 + o, mid.1, 1.9, &k) } else { c.circle(mid.0, mid.1 + o, 1.9, &k) } } }
            }
        }
        // the icon in your hand is in front of the others
        if let Some((i, m)) = held { if let (Some(r), Some(p)) = (l.get(i), tiles.get(&self.items[i].key())) { let k = 1.12; let (w, h) = (r[2] * k, r[3] * k); let (x, y) = (m.0 - w / 2.0, (m.1 - h / 2.0).max(2.0)); c.shadow(x + 2.0, y + 2.0, w - 4.0, h - 4.0, h * 0.22, 9.0, 0.4); p.put(c, [x, y, w, h], 1.0, false) } }
        if let Some(i) = self.hover.filter(|i| s.labels && self.press.is_none() && self.away < 0.05 && *i < l.len()) {
            let t = &self.items[i]; let r = l[i];
            let name = if t.kind == Kind::Widget { WIDGETS.iter().find(|w| w.0 == t.path).map_or("", |w| w.1) } else { &t.name };
            let w = (text_width(name, 13.0, Face::Text) + 24.0).min(260.0);
            let (ww, _) = self.window();
            let (x, y) = match self.edge { Edge::Bottom => ((r[0] + r[2] / 2.0 - w / 2.0).clamp(4.0, ww - w - 4.0), r[1] - 38.0), Edge::Left => (r[0] + r[2] + 12.0, r[1] + r[3] / 2.0 - 14.0), Edge::Right => (r[0] - 12.0 - w, r[1] + r[3] / 2.0 - 14.0) };
            if !name.is_empty() {
                c.shadow(x, y, w, 28.0, 9.0, 7.0, 0.3);
                c.rect(x, y, w, 28.0, 9.0, &if s.dark { [40.0, 43.0, 56.0, 0.96] } else { [252.0, 252.0, 255.0, 0.97] }.into());
                c.frame(x + 0.5, y + 0.5, w - 1.0, 27.0, 8.5, &alpha(s.ink(), 0.14).into(), 1.0);
                c.text(name, x + 12.0, y, w - 24.0, 28.0, Put::new(13.0, Face::Text).center().middle(), &s.ink().into());
            }
        }
    }
}
/// The glass everything of the dock is made of: the bar, the windows that open from it, the search.
pub fn panel(c: &mut Canvas, s: &Style, b: [f32; 4], glass: Option<&Back>) {
    let r = s.radius.min(b[2].min(b[3]) / 2.0); s.base.fill(c, b, r, glass, None); if s.border { s.base.edge(c, b, r) }
    if s.shine && !s.base.liquid() && !s.base.solid { c.rect(b[0], b[1], b[2], b[3], r, &Brush::across(vec![[255.0, 255.0, 255.0, 0.13], [255.0, 255.0, 255.0, 0.02], [255.0, 255.0, 255.0, 0.0], [255.0, 255.0, 255.0, 0.04]], 90.0, b[0], b[1], b[2], b[3])) }
}
/// An icon, ready to be drawn: as big as it gets under the mouse, and as big as it is at rest. The second one goes pixel by pixel, so it's sharp.
pub struct Tile { pub big: Pixmap, pub small: Pixmap }
impl Tile {
    pub fn make(rest: u32, most: f32, f: impl Fn(u32) -> Pixmap) -> Tile { Tile { big: f(((rest as f32 * most).round() as u32).max(1)), small: f(rest.max(1)) } }
    fn put(&self, c: &mut Canvas, r: [f32; 4], a: f32, still: bool) {
        if still && a > 0.99 { let (w, h) = (r[2] * c.s, r[3] * c.s); if (w - self.small.width() as f32).abs() < 1.6 && (h - self.small.height() as f32).abs() < 1.6 { let (x, y) = (((r[0] + c.ox) * c.s + (w - self.small.width() as f32) / 2.0).round(), ((r[1] + c.oy) * c.s + (h - self.small.height() as f32) / 2.0).round()); c.px.draw_pixmap(x as i32, y as i32, self.small.as_ref(), &PixmapPaint::default(), Transform::identity(), None); return } }
        put(c, &self.big, r, a)
    }
}
/// Draws a finished picture into a box, quickly and smoothly.
pub fn put(c: &mut Canvas, p: &Pixmap, r: [f32; 4], opacity: f32) {
    let k = c.s; let (sx, sy) = (r[2] * k / p.width() as f32, r[3] * k / p.height() as f32);
    c.px.draw_pixmap(0, 0, p.as_ref(), &PixmapPaint { opacity: opacity.clamp(0.0, 1.0), quality: FilterQuality::Bilinear, ..Default::default() }, Transform::from_row(sx, 0.0, 0.0, sy, (r[0] + c.ox) * k, (r[1] + c.oy) * k), None);
}

// ---------- the tiles ----------
/// An app's icon in one of the eight styles, `px` pixels big.
pub fn tile(icon: Option<&Pixmap>, name: &str, s: &Style, px: u32) -> Pixmap {
    let mut c = Canvas::new(100.0, 100.0, px as f32 / 100.0);
    let bare = !s.tiles && s.icons == "default";
    let fill: Option<Pixmap> = icon.map(|i| look(i, s));
    if bare { if let Some(i) = &fill { c.image(i, 3.0, 3.0, 94.0, 94.0, 0.0, true, 1.0); return c.px } }
    let (a, b): (Rgba, Rgba) = match s.icons.as_str() {
        "dark" => ([58.0, 61.0, 72.0, 1.0], [30.0, 32.0, 40.0, 1.0]),
        "clear" | "mono" => ([255.0, 255.0, 255.0, 0.3], [255.0, 255.0, 255.0, 0.14]),
        "tinted" => ([32.0, 34.0, 42.0, 1.0], [16.0, 17.0, 22.0, 1.0]),
        "glass" => { let m = icon.map(main).unwrap_or(s.accent); (alpha(m, 0.62), alpha(m, 0.38)) }
        "vivid" => { let m = icon.map(main).unwrap_or(s.accent); ([m[0] * 0.55 + 115.0, m[1] * 0.55 + 115.0, m[2] * 0.55 + 115.0, 1.0], [m[0], m[1], m[2], 1.0]) }
        "pastel" => { let m = icon.map(main).unwrap_or(s.accent); ([m[0] * 0.2 + 204.0, m[1] * 0.2 + 204.0, m[2] * 0.2 + 204.0, 1.0], [m[0] * 0.32 + 170.0, m[1] * 0.32 + 170.0, m[2] * 0.32 + 170.0, 1.0]) }
        _ => ([255.0, 255.0, 255.0, 1.0], [232.0, 235.0, 243.0, 1.0]),
    };
    // an icon that already fills its whole square becomes the tile
    if let Some(i) = icon.filter(|i| s.icons == "default" && full(i)) { c.image(i, 3.0, 3.0, 94.0, 94.0, 21.0, false, 1.0) }
    else {
        c.rect(3.0, 3.0, 94.0, 94.0, 21.0, &Brush::across(vec![a, b], 90.0, 3.0, 3.0, 94.0, 94.0));
        match &fill {
            Some(i) => c.image(i, 17.0, 17.0, 66.0, 66.0, 0.0, true, 1.0),
            None => { let n: String = name.chars().next().unwrap_or('?').to_uppercase().collect(); c.text(&n, 0.0, 0.0, 100.0, 100.0, Put::new(48.0, Face::DisplayBold).center().middle(), &if a[0] > 200.0 && a[3] > 0.9 { [70.0, 74.0, 90.0, 1.0] } else { WHITE }.into()) }
        }
    }
    c.frame(3.6, 3.6, 92.8, 92.8, 20.4, &Brush::across(vec![[255.0, 255.0, 255.0, 0.5], [255.0, 255.0, 255.0, 0.06]], 90.0, 0.0, 0.0, 100.0, 100.0), 1.2);
    c.px
}
fn look(p: &Pixmap, s: &Style) -> Pixmap {
    let mut o = p.clone();
    if !matches!(s.icons.as_str(), "clear" | "mono" | "tinted") { return o }
    let t = if s.icons == "tinted" { s.color } else { WHITE };
    for q in o.data_mut().chunks_exact_mut(4) {
        if q[3] == 0 { continue }
        let a = q[3] as f32 / 255.0; let l = ((q[0] as f32 * 0.3 + q[1] as f32 * 0.59 + q[2] as f32 * 0.11) / a / 255.0).min(1.0);
        let l = 0.35 + 0.65 * l;
        for k in 0..3 { q[k] = (t[k] * l * a) as u8 }
    }
    o
}
/// The most colorful color of an icon.
fn main(p: &Pixmap) -> Rgba {
    let (mut sum, mut n) = ([0.0f32; 3], 0.001f32);
    for q in p.data().chunks_exact(4 * 3) { if q[3] < 200 { continue } let (r, g, b) = (q[0] as f32, q[1] as f32, q[2] as f32); let v = (r.max(g).max(b) - r.min(g).min(b)) / 255.0 + 0.01; let v = v * v; sum[0] += r * v; sum[1] += g * v; sum[2] += b * v; n += v }
    [sum[0] / n, sum[1] / n, sum[2] / n, 1.0]
}
fn full(p: &Pixmap) -> bool { let (w, h) = (p.width(), p.height()); [(w / 12, h / 12), (w - 1 - w / 12, h / 12), (w / 12, h - 1 - h / 12), (w - 1 - w / 12, h - 1 - h / 12), (w / 2, 1), (1, h / 2)].iter().all(|(x, y)| p.pixel(*x, *y).is_some_and(|q| q.alpha() > 240)) }
/// The Start button, folders, panels, groups and the Recycle Bin.
pub fn special(i: &Item, s: &Style, px: u32, inside: &[Option<Rc<Pixmap>>]) -> Pixmap {
    let mut c = Canvas::new(100.0, 100.0, px as f32 / 100.0);
    match i.kind {
        Kind::Start => {
            let (a, b) = if s.icons == "default" { (s.accent, [s.accent[0] * 0.7, s.accent[1] * 0.7, s.accent[2] * 0.82, 1.0]) } else { ([70.0, 74.0, 92.0, 1.0], [38.0, 40.0, 52.0, 1.0]) };
            c.rect(3.0, 3.0, 94.0, 94.0, 21.0, &Brush::across(vec![a, b], 90.0, 0.0, 0.0, 100.0, 100.0));
            let k = if s.icons == "tinted" { s.color } else { WHITE };
            for (x, y) in [(25.0, 25.0), (53.0, 25.0), (25.0, 53.0), (53.0, 53.0)] { c.rect(x, y, 22.0, 22.0, 6.0, &k.into()) }
            c.frame(3.6, 3.6, 92.8, 92.8, 20.4, &[255.0, 255.0, 255.0, 0.3].into(), 1.2);
        }
        Kind::Group | Kind::Panel => {
            c.rect(3.0, 3.0, 94.0, 94.0, 21.0, &if s.dark { [255.0, 255.0, 255.0, 0.2] } else { [30.0, 36.0, 60.0, 0.16] }.into());
            for (k, p) in inside.iter().take(4).enumerate() { let (x, y) = (15.0 + (k % 2) as f32 * 37.0, 15.0 + (k / 2) as f32 * 37.0); if let Some(p) = p { c.image(p, x, y, 33.0, 33.0, 6.0, true, 1.0) } else { c.rect(x, y, 33.0, 33.0, 8.0, &alpha(s.ink(), 0.25).into()) } }
            if inside.is_empty() { c.icon("folder", 28.0, 28.0, 44.0, &s.ink().into()); }
            c.frame(3.6, 3.6, 92.8, 92.8, 20.4, &alpha(WHITE, 0.3).into(), 1.2);
        }
        _ => if let Some(Some(p)) = inside.first() { let q = look(p, s); c.image(&q, 4.0, 4.0, 92.0, 92.0, 0.0, true, 1.0) }
            else if i.kind == Kind::Trash { c.rect(26.0, 30.0, 48.0, 58.0, 9.0, &[205.0, 212.0, 226.0, 1.0].into()); c.rect(20.0, 19.0, 60.0, 8.0, 4.0, &[178.0, 187.0, 205.0, 1.0].into()) }
            else { c.icon("folder", 8.0, 8.0, 84.0, &[94.0, 155.0, 255.0, 1.0].into()); },
    }
    c.px
}
/// A widget as a finished picture, `px` pixels high.
pub fn widget_tile(i: &Item, s: &Style, d: &Value, px: u32, flat: bool) -> Pixmap {
    let w = if i.wide() && flat { 91.2 } else { 48.0 };
    let mut c = Canvas::new(w, 48.0, px as f32 / 48.0); widget(&mut c, i, [0.0, 0.0, w, 48.0], s, d); c.px
}
/// A minimized window: a small card with its app's icon.
pub fn small_tile(icon: Option<&Pixmap>, title: &str, s: &Style, px: u32, shot: Option<&Pixmap>) -> Pixmap {
    let mut c = Canvas::new(100.0, 100.0, px as f32 / 100.0);
    if let Some(p) = shot { let (w, h) = (p.width() as f32, p.height() as f32); let k = (92.0 / w).min(76.0 / h); let (w, h) = (w * k, h * k); let (x, y) = ((100.0 - w) / 2.0, (92.0 - h) / 2.0 + 2.0); c.image(p, x, y, w, h, 6.0, false, 1.0); c.frame(x + 0.5, y + 0.5, w - 1.0, h - 1.0, 5.5, &[255.0, 255.0, 255.0, 0.3].into(), 1.0); if let Some(i) = icon { c.image(i, 58.0, 54.0, 40.0, 40.0, 0.0, true, 1.0) } return c.px }
    let (a, b, t) = if s.dark { ([72.0, 77.0, 96.0, 1.0], [46.0, 50.0, 64.0, 1.0], [255.0, 255.0, 255.0, 0.35]) } else { ([255.0, 255.0, 255.0, 1.0], [233.0, 236.0, 244.0, 1.0], [40.0, 46.0, 66.0, 0.35]) };
    c.rect(4.0, 14.0, 92.0, 70.0, 9.0, &Brush::across(vec![a, b], 90.0, 4.0, 14.0, 92.0, 70.0));
    for (k, h) in ["#ff5f57", "#febc2e", "#28c840"].iter().enumerate() { c.circle(14.0 + 9.0 * k as f32, 23.0, 3.0, &hex(h).unwrap().into()) }
    c.text(title, 12.0, 32.0, 76.0, 14.0, Put::new(10.0, Face::TextBold), &alpha(s.ink(), 0.9).into());
    for k in 0..2 { c.rect(12.0, 50.0 + 9.0 * k as f32, 50.0 - 14.0 * k as f32, 4.0, 2.0, &t.into()) }
    if let Some(i) = icon { c.image(i, 58.0, 50.0, 42.0, 42.0, 0.0, true, 1.0) }
    c.px
}
/// The small widgets in the dock.
fn widget(c: &mut Canvas, i: &Item, r: [f32; 4], s: &Style, d: &Value) {
    let (x, y, w, h) = (r[0], r[1], r[2], r[3]); let k = h.min(w) / 48.0;
    let rad = 21.0 * h.min(w) / 100.0;
    let now = chrono::Local::now();
    let grad = |a: &str, b: &str| Brush::across(vec![hex(a).unwrap(), hex(b).unwrap()], 90.0, x, y, w, h);
    let num = |v: &Value| v.as_f64().unwrap_or(0.0) as f32;
    let speed = |v: f32| if v > 1048576.0 { format!("{:.1} MB/s", v / 1048576.0) } else { format!("{:.0} KB/s", v / 1024.0) };
    let white: Brush = WHITE.into();
    match i.path.as_str() {
        "clock" => {
            c.rect(x, y, w, h, rad, &grad("#3a3d49", "#1c1e27"));
            let (cx, cy, q) = (x + w / 2.0, y + h / 2.0, 19.0 * k); c.circle(cx, cy, q, &[250.0, 250.0, 253.0, 1.0].into());
            for t in 0..12 { let a = t as f32 * std::f32::consts::PI / 6.0; c.circle(cx + a.sin() * q * 0.84, cy - a.cos() * q * 0.84, 0.8 * k, &[60.0, 64.0, 80.0, 1.0].into()) }
            let ink: Brush = [24.0, 26.0, 36.0, 1.0].into(); let m = now.minute() as f32 / 60.0; let hr = (now.hour() % 12) as f32 / 12.0 + m / 12.0;
            for (v, l, t) in [(hr, 0.5, 2.6), (m, 0.76, 1.9)] { let a = v * std::f32::consts::TAU; c.line((cx, cy), (cx + a.sin() * q * l, cy - a.cos() * q * l), &ink, t * k, false) }
            c.circle(cx, cy, 1.9 * k, &[255.0, 149.0, 0.0, 1.0].into());
        }
        "date" => { c.rect(x, y, w, h, rad, &grad("#ffffff", "#eceff6")); c.text(&when::format(&now, "ddd").to_uppercase(), x, y + 5.5 * k, w, 12.0 * k, Put::new(9.5 * k, Face::TextBold).center(), &[235.0, 60.0, 50.0, 1.0].into()); c.text(&now.day().to_string(), x, y + 15.0 * k, w, 30.0 * k, Put::new(23.0 * k, Face::Display).center(), &[24.0, 26.0, 36.0, 1.0].into()) }
        "weather" => {
            let v = &d["weather"]; let day = v["day"].as_bool().unwrap_or(true);
            c.rect(x, y, w, h, rad, &if day { grad("#4f9df0", "#1f63cc") } else { grad("#2c3a72", "#141b3c") });
            if v.is_null() { c.weather(2, true, x + 11.0 * k, y + 11.0 * k, 26.0 * k) } else { c.weather(v["code"].as_i64().unwrap_or(0) as i32, day, x + 13.0 * k, y + 5.0 * k, 22.0 * k); c.text(&format!("{:.0}°", num(&v["temp"])), x + 2.0 * k, y + 28.0 * k, w, 16.0 * k, Put::new(13.5 * k, Face::TextBold).center(), &white) }
        }
        "system" => {
            c.rect(x, y, w, h, rad, &grad("#343743", "#1c1e27"));
            let rows = [("CPU", num(&d["system"]["cpu"]), "#30d158"), ("RAM", num(&d["system"]["memory"]), "#0a84ff")];
            if w > h * 1.5 { for (n, (t, v, col)) in rows.iter().enumerate() { let yy = y + (7.0 + 18.0 * n as f32) * k; c.text(&format!("{t} {:.0}%", v * 100.0), x + 9.0 * k, yy, w - 18.0 * k, 11.0 * k, Put::new(9.5 * k, Face::TextBold), &white); c.rect(x + 9.0 * k, yy + 12.0 * k, w - 18.0 * k, 3.4 * k, 1.7 * k, &alpha(WHITE, 0.16).into()); c.rect(x + 9.0 * k, yy + 12.0 * k, ((w - 18.0 * k) * v).max(3.4 * k), 3.4 * k, 1.7 * k, &hex(col).unwrap().into()) } }
            else { c.ring(x + w / 2.0, y + h / 2.0, 18.0 * k, rows[0].1, 4.0 * k, &hex(rows[0].2).unwrap().into(), alpha(WHITE, 0.15)); c.ring(x + w / 2.0, y + h / 2.0, 12.5 * k, rows[1].1, 4.0 * k, &hex(rows[1].2).unwrap().into(), alpha(WHITE, 0.15)) }
        }
        "network" => {
            c.rect(x, y, w, h, rad, &grad("#28b8dc", "#0c7fb0"));
            let (a, b) = (speed(num(&d["net"]["down"])), speed(num(&d["net"]["up"]))); let small = w < h * 1.5; let z = if small { 6.6 } else { 11.0 };
            c.text(&format!("↓ {a}"), x, y + 8.0 * k, w, 16.0 * k, Put::new(z * k, Face::TextBold).center().middle(), &white); c.text(&format!("↑ {b}"), x, y + 24.0 * k, w, 16.0 * k, Put::new((z - 1.0) * k, Face::Text).center().middle(), &alpha(WHITE, 0.85).into());
        }
        "battery" => {
            let b = &d["system"]["battery"]; let v = b.as_f64().unwrap_or(1.0) as f32; let low = v < 0.2;
            c.rect(x, y, w, h, rad, &if low { grad("#ff6b5e", "#d63030") } else { grad("#4bd46b", "#1e9e42") });
            c.frame(x + 11.0 * k, y + 10.0 * k, 23.0 * k, 12.0 * k, 3.6 * k, &white, 1.5 * k); c.rect(x + 35.4 * k, y + 13.5 * k, 2.0 * k, 5.0 * k, 1.0 * k, &white); c.rect(x + 13.0 * k, y + 12.0 * k, 19.0 * k * v, 8.0 * k, 2.0 * k, &white);
            c.text(&if b.is_null() { "Power".into() } else { format!("{:.0}%", v * 100.0) }, x, y + 25.0 * k, w, 14.0 * k, Put::new(11.0 * k, Face::TextBold).center().middle(), &white);
        }
        "timer" => { c.rect(x, y, w, h, rad, &grad("#ff9068", "#ec5a34")); let v = num(&d["timer"]["part"]); c.ring(x + w / 2.0, y + h / 2.0, 19.0 * k, if v > 0.0 { v } else { 1.0 }, 2.6 * k, &white, alpha(WHITE, 0.25)); c.text(d["timer"]["text"].as_str().unwrap_or("25:00"), x, y, w, h, Put::new(10.5 * k, Face::TextBold).center().middle(), &white) }
        "media" => {
            c.rect(x, y, w, h, rad, &grad("#40304e", "#1e1a2c")); let m = &d["music"]; let on = !m.is_null();
            c.rect(x + 6.0 * k, y + 6.0 * k, 36.0 * k, 36.0 * k, 8.0 * k, &Brush::across(vec![hex("#ff5f77").unwrap(), hex("#e0245e").unwrap()], 90.0, x, y, 36.0 * k, h)); c.icon("music", x + 15.0 * k, y + 15.0 * k, 18.0 * k, &white);
            if w > h * 1.5 { c.text(if on { m["title"].as_str().unwrap_or("") } else { "Not playing" }, x + 47.0 * k, y + 11.0 * k, w - 53.0 * k, 13.0 * k, Put::new(9.5 * k, Face::TextBold), &white); c.text(m["artist"].as_str().unwrap_or(""), x + 47.0 * k, y + 25.0 * k, w - 53.0 * k, 12.0 * k, Put::new(8.5 * k, Face::Text), &alpha(WHITE, 0.65).into()) }
        }
        _ => c.rect(x, y, w, h, rad, &grad("#4a4d5a", "#2a2c36")),
    }
    c.frame(x + 0.5, y + 0.5, w - 1.0, h - 1.0, rad - 0.5, &Brush::across(vec![[255.0, 255.0, 255.0, if s.icons == "dark" { 0.2 } else { 0.35 }], [255.0, 255.0, 255.0, 0.06]], 90.0, x, y, w, h), 1.0);
}
/// Which built-in widget opens above a dock widget.
pub fn opens(id: &str) -> &'static str { match id { "clock" => "clock", "date" => "calendar", "weather" => "weather", "system" | "battery" => "system", "network" => "network", "timer" => "focus", "media" => "music", _ => "" } }
pub fn sample() -> Vec<Item> {
    let mut l = vec![Item::new(Kind::Start, "", "Start")];
    for n in ["File Explorer", "Browser", "Music", "Mail", "Photos", "Code"] { l.push(Item::new(Kind::App, &format!("{n}.lnk"), n)) }
    l[1].windows = vec![1]; l[2].windows = vec![2, 3]; l[2].front = true;
    for w in ["clock", "date", "weather", "system", "network", "battery", "timer", "media"] { l.push(Item::new(Kind::Widget, w, "")) }
    l.push(Item::new(Kind::Folder, "C:\\Downloads", "Downloads")); l.push(Item::new(Kind::Trash, "", "Recycle Bin")); l
}
/// What the widgets show.
pub fn data(w: &code::World, net: &Value) -> Value { serde_json::json!({ "system": w.system, "weather": w.weather, "music": w.music, "net": net }) }

/// "Google Chrome.lnk" and "google-chrome.png" are the same name.
pub fn squash(s: &str) -> String { s.to_lowercase().chars().filter(|c| c.is_alphanumeric()).collect() }
/// Which picture of an icon pack fits: the app's own name first, then its file's and its program's.
pub fn from_pack<'a>(i: &Item, pack: &'a HashMap<String, String>) -> Option<&'a String> {
    let base = |p: &str| p.rsplit(['\\', '/']).next().map(|b| squash(b.rsplit_once('.').map_or(b, |x| x.0))).unwrap_or_default(); let mut want = vec![squash(&i.name), base(&i.path)]; let exe = base(&i.exe); if !exe.ends_with("proxy") { want.push(exe) }
    match i.kind { Kind::Trash => want = vec!["trashempty".into(), "trash".into(), "recyclebin".into(), "bin".into()], Kind::Start => want.extend(["start".into(), "launchpad".into(), "apps".into()]), Kind::Folder => want.push("folder".into()), _ => {} }
    const SAME: [(&str, &str); 14] = [("explorer", "finder,files,fileexplorer"), ("fileexplorer", "finder,files,explorer"), ("msedge", "edge,microsoftedge"), ("chrome", "googlechrome"), ("code", "visualstudiocode,vscode"), ("winword", "word"), ("powerpnt", "powerpoint"), ("windowsterminal", "terminal"), ("systemsettings", "settings,systempreferences"), ("notepad", "notes,textedit"), ("calc", "calculator"), ("photos", "photo"), ("mspaint", "paint"), ("discord", "discordapp")];
    let more: Vec<String> = want.iter().flat_map(|w| SAME.iter().filter(move |s| s.0 == w).flat_map(|s| s.1.split(',').map(str::to_string))).collect(); want.extend(more); want.iter().filter(|w| w.len() > 1).find_map(|w| pack.get(w))
}
