//! Widgets: reading the .glasswidget file, running its code safely, and drawing the result.
use crate::gfx::*;
use rquickjs::{CatchResultExt, CaughtError, Context, Function, Object, Runtime};
use serde_json::{json, Value};
use std::{cell::{Cell, RefCell}, collections::BTreeMap, rc::Rc, sync::{atomic::{AtomicU64, Ordering::{AcqRel, Relaxed}}, Mutex}, time::{Duration, Instant}};

/// Counts the runs of widgets: odd while one is going on. And which one it is: 0 for our own. win/guard.rs watches them, because one that never ends freezes everything.
pub static RUNS: AtomicU64 = AtomicU64::new(0);
pub static WHOSE: AtomicU64 = AtomicU64::new(0);
/// The ones that froze GlassDesk before.
pub static FROZEN: Mutex<Vec<u64>> = Mutex::new(vec![]);
pub const FROZE: &str = "This widget froze GlassDesk, so it was stopped. Change its code, or turn it off and on, to try again.";
/// A number that stands for a text.
pub fn mark(t: &str) -> u64 { t.bytes().fold(0xcbf29ce484222325, |h: u64, b| (h ^ b as u64).wrapping_mul(0x100000001b3)).max(1) }
struct Run;
impl Run { fn of(mark: u64) -> Run { WHOSE.store(mark, Relaxed); RUNS.fetch_add(1, AcqRel); Run } }
impl Drop for Run { fn drop(&mut self) { RUNS.fetch_add(1, AcqRel); } }

/// One piece of a widget made in the Studio, without code.
#[derive(Clone, Default)]
pub struct Block { pub kind: String, pub r: [f32; 4], pub text: String, pub color: String, pub size: f32, pub align: String, pub source: String, pub format: String, pub shape: String, pub radius: f32, pub opacity: f32, pub icon: String, pub when: String, pub thick: f32, pub seconds: bool, pub bold: bool, pub image: Option<Rc<tiny_skia::Pixmap>>, pub target: String, /** the picture as it stands in the file */ pub data: String,
    /** the name under which it remembers things */ pub id: String, /** how it moves by itself, how fast, and what it does under the mouse */ pub go: String, pub speed: String, pub hover: String, /** what a click does */ pub click: String, pub goal: f32, pub step: f32, /** starts again every day, or picks by chance */ pub daily: bool }
impl Block {
    /// The way studio.js gets it.
    fn json(&self, i: usize) -> Value {
        let mut o = json!({ "i": i, "id": if self.id.is_empty() { format!("b{i}") } else { self.id.clone() }, "kind": self.kind, "x": self.r[0], "y": self.r[1], "w": self.r[2], "h": self.r[3], "text": self.text, "color": self.color, "size": self.size, "align": self.align, "source": self.source, "format": self.format, "shape": self.shape, "radius": self.radius, "thick": self.thick, "icon": self.icon });
        for (k, v) in [("move", &self.go), ("speed", &self.speed), ("hover", &self.hover), ("click", &self.click), ("target", &self.target)] { if !v.is_empty() { o[k] = json!(v) } } for (k, v) in [("bold", self.bold), ("seconds", self.seconds), ("daily", self.daily)] { if v { o[k] = json!(true) } } for (k, v) in [("goal", self.goal), ("step", self.step)] { if v != 0.0 { o[k] = json!(v) } } o
    }
}
/// What the settings of a widget are, from widget({ settings: … }): a list of { key, name, kind, start, … }.
pub const KEPT: &str = "\u{2699}";

#[derive(Clone, Default)]
pub struct Design { pub name: String, pub author: String, pub about: String, pub category: String, pub w: f32, pub h: f32, pub refresh: f32, pub sites: Vec<String>, pub uses: Vec<String>, pub code: String, pub blocks: Vec<Block>, /** someone else made it */ pub strange: bool, /** where it came from: its name in the marketplace, and the checksum of that file */ pub store: (String, String), /** the color of the card, for widgets from the Studio: "#112233" or "#112233,#445566" */ pub back: String, /** what people can change in it */ pub settings: Value, /** the GlassDesk its file asks for (see newer) */ pub asks: String, /** "dark" or "light": it always has that look */ pub look: String }

pub fn unescape(s: &str) -> String {
    let (mut o, mut it) = (String::with_capacity(s.len()), s.chars());
    while let Some(c) = it.next() { if c == '\\' { match it.next() { Some('n') => o.push('\n'), Some(x) => o.push(x), None => o.push('\\') } } else { o.push(c) } }
    o
}
pub fn escape(s: &str) -> String { s.replace('\\', "\\\\").replace('\r', "").replace('\n', "\\n") }

/// The blocks from before 3.8, and the functions that came with 3.8.
const OLD: &str = "text time date analog value ring bar countdown weather music icon shape image button";
pub const NEW: &str = "animate live every after mix group confetti hover tip mouse drag scroll toggle check slider scrollArea chart path sprite image scene ask choose notify sound random noise clamp settings language print";
/// Whether a code calls one of these functions. Words, comments and functions of its own with the same name don't count.
fn calls(code: &str, names: &str) -> bool {
    let (c, mut i, mut own, mut used) = (code.chars().collect::<Vec<_>>(), 0, vec![], vec![]); let word = |x: char| x.is_alphanumeric() || x == '_' || x == '$'; let mut before = String::new();
    while i < c.len() {
        match c[i] {
            '/' if c.get(i + 1) == Some(&'/') => while i < c.len() && c[i] != '\n' { i += 1 },
            '/' if c.get(i + 1) == Some(&'*') => { i += 2; while i + 1 < c.len() && !(c[i] == '*' && c[i + 1] == '/') { i += 1 } i += 2 }
            q @ ('"' | '\'') => { i += 1; while i < c.len() && c[i] != q && c[i] != '\n' { if c[i] == '\\' { i += 1 } i += 1 } i += 1 }
            x if word(x) => {
                let a = i; while i < c.len() && word(c[i]) { i += 1 } let w: String = c[a..i].iter().collect(); let mut n = i; while n < c.len() && c[n].is_whitespace() { n += 1 }
                if matches!(before.as_str(), "function" | "const" | "let" | "var") { own.push(w.clone()) } else if c.get(n) == Some(&'(') && (a == 0 || c[a - 1] != '.' || a > 2 && c[a - 2] == '.') && names.split(' ').any(|k| k == w) { used.push(w.clone()) }
                before = w
            }
            x => { if !x.is_whitespace() { before.clear() } i += 1 }
        }
    }
    used.iter().any(|w| !own.contains(w))
}

impl Design {
    /// Reads a .glasswidget file. The same lines as in GlassDesk 3.4 and later.
    pub fn parse(file: &str) -> Result<Design, String> {
        let mut d = Design { w: 360.0, h: 170.0, refresh: 60.0, ..Default::default() };
        let (mut ok, mut block): (bool, Option<Block>) = (false, None);
        let num = |v: &str, a: f32, b: f32, d: f32| v.trim().parse::<f32>().ok().filter(|n| n.is_finite()).map(|n| n.clamp(a, b)).unwrap_or(d);
        for line in file.trim_start_matches('\u{feff}').lines() {
            if line == "[block]" {
                if let Some(b) = block.take() { d.blocks.push(b) }
                if d.blocks.len() >= 200 { break }
                block = Some(Block { kind: "text".into(), r: [0.0, 0.0, 160.0, 30.0], color: "auto".into(), size: 16.0, align: "left".into(), source: "cpu".into(), shape: "round".into(), radius: 14.0, opacity: 100.0, thick: 10.0, seconds: true, ..Default::default() });
                continue;
            }
            let Some((k, raw)) = line.split_once('=') else { continue };
            let v = unescape(raw);
            let list = |v: &str| v.split('|').map(|s| s.trim().to_lowercase()).filter(|s| !s.is_empty()).collect::<Vec<_>>();
            if let Some(b) = &mut block {
                match k {
                    "Kind" => b.kind = v, "Text" => b.text = v.chars().take(2000).collect(), "Color" => b.color = v, "Align" => b.align = v, "Source" => b.source = v, "Format" => b.format = v, "Shape" => b.shape = v, "Icon" => b.icon = v, "When" => b.when = v, "Target" => b.target = v.chars().take(1000).collect(),
                    "Rect" => { let p: Vec<f32> = v.split(',').filter_map(|n| n.trim().parse().ok()).collect(); if let [x, y, w, h] = p[..] { b.r = [x.clamp(-2000.0, 2000.0), y.clamp(-2000.0, 2000.0), w.clamp(4.0, 2400.0), h.clamp(4.0, 2400.0)] } }
                    "Id" => b.id = v.chars().take(40).collect(), "Move" => b.go = v, "Speed" => b.speed = v, "Hover" => b.hover = v, "Click" => b.click = v, "Goal" => b.goal = num(&v, 0.0, 1e6, 0.0), "Step" => b.step = num(&v, -1e6, 1e6, 0.0), "Daily" => b.daily = v == "1",
                    "FontSize" => b.size = num(&v, 4.0, 400.0, 16.0), "Radius" => b.radius = num(&v, 0.0, 600.0, 14.0), "Opacity" => b.opacity = num(&v, 0.0, 100.0, 100.0), "Thick" => b.thick = num(&v, 1.0, 200.0, 10.0),
                    "Bold" => b.bold = v == "1", "Seconds" => b.seconds = v == "1",
                    "Image" => { use base64::Engine; b.data = v.trim().into(); b.image = base64::engine::general_purpose::STANDARD.decode(v.trim()).ok().and_then(|x| decode(&x)).map(Rc::new) }
                    _ => {}
                }
                continue;
            }
            match k {
                "GlassWidget" => ok = true, "Name" => d.name = v, "Author" => d.author = v, "About" => d.about = v, "Category" => d.category = v, "Imported" => d.strange = v == "1", "Store" => { d.strange = !v.is_empty(); d.store.0 = v } "StoreHash" => d.store.1 = v, "Refresh" => d.refresh = num(&v, 1.0, 86400.0, 60.0),
                "Size" => { let p: Vec<f32> = v.split(',').filter_map(|n| n.trim().parse().ok()).collect(); if let [w, h] = p[..] { d.w = w.clamp(80.0, 1200.0); d.h = h.clamp(50.0, 1200.0) } }
                "Sites" => d.sites = list(&v), "Uses" => d.uses = list(&v), "Code" => d.code = v.chars().take(200_000).collect(), "Back" => d.back = v.chars().take(100).collect(), "Settings" => d.settings = serde_json::from_str(&v).unwrap_or_default(), "Needs" => d.asks = v.chars().take(12).collect(), "Look" if matches!(v.as_str(), "dark" | "light") => d.look = v, _ => {}
            }
        }
        if let Some(b) = block { d.blocks.push(b) }
        if !ok { return Err("This isn't a GlassDesk widget.".into()) }
        if d.code.is_empty() && d.blocks.is_empty() { return Err("This widget is empty.".into()) }
        if d.code.is_empty() { d.refresh = d.pulse() }
        Ok(d)
    }
    /// The first GlassDesk that can show this widget, or "" when every one can. The file says it, so older ones and the website know.
    pub fn needs(&self) -> &'static str {
        let new = if self.code.is_empty() { !self.back.is_empty() || self.blocks.iter().any(|b| !OLD.split(' ').any(|k| k == b.kind) || !b.go.is_empty() || !b.hover.is_empty() || !b.click.is_empty()) } else { calls(&self.code, NEW) }; if new { "3.8" } else { "" }
    }
    /// Whether it always has the dark look, or the light one: its code says so, or the card has a color of its own. None: it goes with Windows.
    pub fn dark(&self) -> Option<bool> { if !self.look.is_empty() { return Some(self.look == "dark") } let l: Vec<Rgba> = self.back.split(',').filter_map(|s| hex(s.trim())).collect(); if l.is_empty() { return None } Some(l.iter().map(|c| c[0] * 0.299 + c[1] * 0.587 + c[2] * 0.114).sum::<f32>() / (l.len() as f32) < 165.0) }
    /// It was made with a newer GlassDesk than this one: which one it needs.
    pub fn newer(&self) -> Option<&str> { let n = |s: &str| { let mut p = s.split('.').map(|x| x.trim().parse::<u32>().unwrap_or(0)); [p.next().unwrap_or(0), p.next().unwrap_or(0), p.next().unwrap_or(0)] }; (n(&self.asks) > n(env!("CARGO_PKG_VERSION"))).then_some(self.asks.as_str()) }
    pub fn shows_pc(&self) -> bool { self.blocks.iter().any(|b| matches!(b.kind.as_str(), "switch" | "slider") && !matches!(b.source.as_str(), "" | "own")) }
    /// How often a widget from the Studio needs to look again, in seconds.
    pub fn pulse(&self) -> f32 {
        self.blocks.iter().map(|b| match b.kind.as_str() { "analog" if b.seconds => 1.0, "time" if b.format.contains('s') => 1.0, "countdown" | "music" => 5.0, "ring" | "bar" | "value" | "graph" | "water" if matches!(b.source.as_str(), "cpu" | "memory") => 2.0, "switch" | "slider" if !matches!(b.source.as_str(), "" | "own") => 3.0, _ => 60.0 }).fold(60.0, f32::min)
    }
    /// Writes the file again, the way the regular GlassDesk reads it too.
    pub fn write(&self) -> String {
        let mut o = String::new(); let mut w = |k: &str, v: &str| { o.push_str(k); o.push('='); o.push_str(&escape(v)); o.push_str("\r\n") };
        let n = |v: f32| { let s = format!("{v:.2}"); s.trim_end_matches('0').trim_end_matches('.').to_string() };
        w("GlassWidget", "1"); w("Name", &self.name); if self.strange { w("Imported", "1") } w("Size", &format!("{},{}", n(self.w), n(self.h)));
        for (k, v) in [("Author", &self.author), ("About", &self.about), ("Category", &self.category), ("Store", &self.store.0), ("StoreHash", &self.store.1), ("Needs", &self.needs().to_string())] { if !v.is_empty() { w(k, v) } }
        if !self.code.is_empty() { w("Refresh", &n(self.refresh)); if !self.look.is_empty() { w("Look", &self.look) } if !self.sites.is_empty() { w("Sites", &self.sites.join("|")) } if !self.uses.is_empty() { w("Uses", &self.uses.join("|")) } if self.settings.as_array().is_some_and(|l| !l.is_empty()) { w("Settings", &self.settings.to_string()) } w("Code", &self.code); return o }
        if !self.back.is_empty() { w("Back", &self.back) }
        for b in &self.blocks {
            o.push_str("[block]\r\n"); let mut w = |k: &str, v: &str| { o.push_str(k); o.push('='); o.push_str(&escape(v)); o.push_str("\r\n") }; let k = b.kind.as_str();
            w("Kind", k); w("Rect", &format!("{},{},{},{}", n(b.r[0]), n(b.r[1]), n(b.r[2]), n(b.r[3]))); if !b.text.is_empty() { w("Text", &b.text) } w("Color", &b.color); w("FontSize", &n(b.size)); if b.bold { w("Bold", "1") } if b.align != "left" { w("Align", &b.align) }
            if matches!(k, "value" | "ring" | "bar" | "switch" | "slider" | "city" | "graph" | "water") { w("Source", &b.source) } if !b.format.is_empty() { w("Format", &b.format) } if matches!(k, "shape" | "water") { w("Shape", &b.shape) } if matches!(k, "shape" | "image" | "scene" | "water" | "effect") { w("Radius", &n(b.radius)) } if b.opacity != 100.0 { w("Opacity", &n(b.opacity)) }
            if !b.icon.is_empty() { w("Icon", &b.icon) } if !b.target.is_empty() { w("Target", &b.target) } if k == "countdown" { w("When", &b.when) } if matches!(k, "ring" | "bar" | "shape") { w("Thick", &n(b.thick)) } if matches!(k, "analog" | "scene") { w("Seconds", if b.seconds { "1" } else { "0" }) } if !b.data.is_empty() { w("Image", &b.data) }
            for (k, v) in [("Id", &b.id), ("Move", &b.go), ("Speed", &b.speed), ("Hover", &b.hover), ("Click", &b.click)] { if !v.is_empty() { w(k, v) } } if b.goal != 0.0 { w("Goal", &n(b.goal)) } if b.step != 0.0 { w("Step", &n(b.step)) } if b.daily { w("Daily", "1") }
        }
        o
    }
    /// The code people send each other: the packed file with a checksum.
    pub fn share_code(&self) -> String {
        use {base64::Engine, sha2::Digest, std::io::Write};
        let f = self.write(); let sum: String = sha2::Sha256::digest(f.as_bytes()).iter().take(4).map(|b| format!("{b:02x}")).collect();
        let mut z = flate2::write::DeflateEncoder::new(vec![], flate2::Compression::best()); let _ = z.write_all(f.as_bytes()); format!("GLASSDESK1.{sum}{}", base64::engine::general_purpose::URL_SAFE_NO_PAD.encode(z.finish().unwrap_or_default()))
    }
    /// Reads what the code says about itself at the top: widget({ name, size, … }).
    pub fn inspect(code: &str) -> Result<Design, String> {
        let mut w = Widget::new(Design { w: 360.0, h: 170.0, code: code.into(), ..Default::default() }, Rc::new(NoNet)); let env = w.env(&World::sample(true)); let e = w.start(&env, true)?; e.stop.set(Some(Instant::now() + Duration::from_millis(1000))); let _run = Run::of(w.mark);
        let t: String = e.ctx.with(|c| { let f: Function = c.globals().get("__meta").map_err(|e| e.to_string())?; f.call::<_, String>((code,)).catch(&c).map_err(|e| plain(e, code)) })?;
        let m: Value = serde_json::from_str(&t).map_err(|e| e.to_string())?; let s = |k: &str| m[k].as_str().unwrap_or("").to_string(); let l = |k: &str| m[k].as_array().map(|l| l.iter().filter_map(|x| x.as_str().map(str::to_string)).collect()).unwrap_or_default();
        Ok(Design { name: s("name"), about: s("about"), author: s("author"), category: s("category"), w: f(&m["w"]), h: f(&m["h"]), refresh: f(&m["refresh"]), sites: l("sites"), uses: l("uses"), settings: m["settings"].clone(), look: s("look"), code: code.into(), ..Default::default() })
    }
    /// A number that stands for its code, or for its blocks. Another one as soon as anything in it changes.
    pub fn mark(&self) -> u64 { if self.code.is_empty() { mark(&self.write()) } else { mark(&self.code) } }
    /// What the widget may do, in plain words: (icon, words).
    pub fn rights(&self) -> Vec<(&'static str, String)> {
        let says = |w: &str| self.code.split(|c: char| !c.is_alphanumeric() && c != '_').any(|x| x == w); let mut l: Vec<(&'static str, String)> = self.sites.iter().map(|s| ("globe", crate::lang::f("Gets data from {0}", s))).collect();
        if self.uses.iter().any(|u| u == "music") || self.blocks.iter().any(|b| b.kind == "music" || matches!(b.click.as_str(), "music" | "next")) { l.push(("music", "Sees which song is playing, and can pause or skip it".into())) } if self.uses.iter().any(|u| u == "weather") || self.blocks.iter().any(|b| b.kind == "weather" || b.kind == "scene" && b.seconds) { l.push(("cloud", "Sees your weather and the city you picked".into())) }
        if says("open") || self.blocks.iter().any(|b| !b.target.is_empty() || b.kind == "search") { l.push(("up", "Opens pages when you click".into())) } if says("system") { l.push(("chip", "Sees how busy your PC is".into())) } if says("ask") { l.push(("note", "Asks you to type something when you click".into())) } if self.uses.iter().any(|u| u == "notify") || self.blocks.iter().any(|b| b.kind == "timer") { l.push(("bell", "Can show a message from Windows".into())) }
        if self.blocks.iter().any(|b| matches!(b.kind.as_str(), "switch" | "slider") && !matches!(b.source.as_str(), "" | "own") || matches!(b.click.as_str(), "dark" | "mute")) { l.push(("gear", "Changes things like the volume or dark mode when you click".into())) }
        if self.sites.is_empty() { l.push(("check", "Can't use the internet".into())) } l.push(("check", "Can't see your files or start programs".into())); l
    }
    /// Reads the code people copy from the website: "GLASSDESK1." + 8 letters of the checksum + the packed file.
    pub fn from_share_code(code: &str) -> Result<(Design, String), String> {
        use {base64::Engine, sha2::Digest, std::io::Read};
        let c: String = code.chars().filter(|c| !c.is_whitespace()).collect();
        let bad = || "This code isn't complete. Copy it again.".to_string();
        let p = c.strip_prefix("GLASSDESK1.").ok_or("This isn't a GlassDesk code. It starts with GLASSDESK1.")?;
        if p.len() < 20 || !p.is_ascii() { return Err(bad()) }
        let packed = base64::engine::general_purpose::URL_SAFE_NO_PAD.decode(p[8..].trim_end_matches('=')).map_err(|_| bad())?;
        let mut file = Vec::new();
        flate2::read::DeflateDecoder::new(&packed[..]).take(3_000_000).read_to_end(&mut file).map_err(|_| bad())?;
        let sum: String = sha2::Sha256::digest(&file).iter().take(4).map(|b| format!("{b:02x}")).collect();
        if !p[..8].eq_ignore_ascii_case(&sum) { return Err(bad()) }
        let text = String::from_utf8(file).map_err(|_| bad())?;
        Ok((Design::parse(&text)?, text))
    }
}

/// What widgets can know about the PC. The app fills it in; pictures for the store use `sample`.
#[derive(Clone)]
pub struct World { pub dark: bool, pub clock24: bool, pub sample: bool, /** nothing moves: battery saver, or animations are off in Windows */ pub still: bool, pub now: Option<i64>, pub system: Value, pub weather: Value, pub music: Value, pub cfg: Value }
impl World {
    pub fn sample(dark: bool) -> World {
        World { dark, clock24: false, sample: true, still: true, now: None, system: json!({ "cpu": 0.34, "memory": 0.58, "disk": 0.63, "battery": 0.82, "charging": false }),
            weather: json!({ "temp": 21, "high": 24, "low": 15, "city": "Lisbon", "text": "Partly cloudy", "code": 1, "day": true }), music: json!({ "title": "Neon Avenue", "artist": "Glass Echoes", "playing": true }), cfg: Value::Null }
    }
}
/// Gets data from the internet for widgets, later. `load` answers with what is there now.
pub trait Net { fn load(&self, url: &str, seconds: f32) -> Option<String>; fn error(&self, url: &str) -> Option<String>; fn picture(&self, _: &str, _: f32) -> Option<Rc<tiny_skia::Pixmap>> { None } }
pub struct NoNet;
impl Net for NoNet { fn load(&self, _: &str, _: f32) -> Option<String> { None } fn error(&self, _: &str) -> Option<String> { None } }

pub fn site_allowed(url: &str, sites: &[String]) -> bool {
    let Some(rest) = url.strip_prefix("https://") else { return false };
    let host = rest.split(['/', '?', '#']).next().unwrap_or("").to_lowercase();
    !host.contains(['@', ':', '\\']) && sites.iter().any(|s| host == *s || host.ends_with(&format!(".{s}")))
}

pub type Store = Rc<RefCell<BTreeMap<String, String>>>;
/// Things a click can ask for: open a page, pause the music, or a command of one of our own widgets.
pub type Acts = Rc<RefCell<Vec<(String, String)>>>;

/// What just happened to a widget. `Grab`, `Pull` and `Drop`: something is dragged. Places are in points.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Did<'a> { Nothing, Tap(f32, f32), Grab(f32, f32), Pull(f32, f32), Drop(f32, f32), Wheel(f32, f32, f32), Answer(&'a str) }
/// Where the mouse is, where its button went down, and whether it still is.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Mouse { pub at: (f32, f32), pub from: (f32, f32), pub down: bool }
/// A change that isn't shown at once: from the old picture to the new one. `fade`: after a click, everything melts. Otherwise only rings, bars and lines glide.
struct Tween { old: Value, from: f64, ms: f32, fade: bool, pic: RefCell<Option<tiny_skia::Pixmap>> }

struct Engine { ctx: Context, _rt: Runtime, stop: Rc<Cell<Option<Instant>>> }
pub struct Widget { pub d: Design, pub store: Store, pub store_dirty: Rc<Cell<bool>>, pub acts: Acts, pub error: Option<String>, pub taps: Vec<[f32; 4]>, pub ours: bool, net: Rc<dyn Net>, engine: Option<Engine>, /** a number for its code */ mark: u64, seen: Option<(bool, bool)>, last: Value, /** the last run gave another picture than the one before */ pub changed: bool, /** pictures our own widgets show: a photo, an album cover */ pub pics: std::collections::HashMap<String, Rc<tiny_skia::Pixmap>>, /** glass instead of a card */ pub glass: Option<Glassy>,
    /** the mouse, while it's over the widget */ pub mouse: Option<Mouse>, /** which one is on top, for every place to click */ layers: Vec<f32>, /** places to drag, and to turn the wheel over */ pub drags: Vec<[f32; 5]>, pub wheels: Vec<[f32; 5]>, /** places that look different when the mouse is there */ areas: Vec<[f32; 4]>, /** 0: the mouse doesn't matter, 1: only over those places, 2: always */ looks: u8,
    /** in how many milliseconds it wants the next picture */ next: Option<f32>, /** the code moves things itself */ own: bool, still: bool, tween: Option<Tween>, born: Instant, /** a clock for tests */ pub clock: Option<f64>, /** what print() said */ pub log: Vec<String>, scenes: RefCell<std::collections::HashMap<String, crate::bay::Scene>>, /** the empty card or glass, kept while something on it moves */ plate: RefCell<Option<(String, tiny_skia::Pixmap)>> }
/// The glass under a widget: what lies behind it, and the color over that.
pub struct Glassy { pub back: Option<crate::glass::Back>, pub look: crate::fence::Look, /** it looks like the panels: their color, their corners */ pub same: bool, /** it lies on glass already (the widget panel): only a light card */ pub on: bool }

impl Widget {
    pub fn new(d: Design, net: Rc<dyn Net>) -> Widget { Widget { d, store: Default::default(), store_dirty: Default::default(), acts: Default::default(), error: None, taps: vec![], ours: false, net, engine: None, mark: 0, seen: None, last: Value::Null, changed: true, pics: Default::default(), glass: None, mouse: None, layers: vec![], drags: vec![], wheels: vec![], areas: vec![], looks: 0, next: None, own: false, still: true, tween: None, born: Instant::now(), clock: None, log: vec![], scenes: Default::default(), plate: Default::default() } }

    /// Made in the Studio, from blocks. studio.js plays it.
    pub fn plays(&self) -> bool { self.d.code.is_empty() }
    /// It has a switch or a slider for something of the PC.
    pub fn shows_pc(&self) -> bool { self.d.shows_pc() }
    /// The dark look or the light one. A widget can decide that itself, and a card of the Studio with a color of its own does, so its words can always be read.
    fn dark(&self, w: &World) -> bool { self.d.dark().unwrap_or(w.dark) }
    fn env(&self, w: &World) -> String {
        let names = crate::lang::names().filter(|_| !w.sample).map(|n| json!([n.days, n.months, n.short_days, n.short_months]));
        json!({ "t": self.time(), "names": names, "lang": if w.sample { "en" } else { crate::lang::code() }, "words": if w.sample { Value::Null } else { crate::lang::said() }, "width": self.d.w, "height": self.d.h, "dark": self.dark(w), "clock24": w.clock24, "sample": w.sample, "still": w.still, "now": w.now, "uses": if self.plays() { json!(["music", "weather", "notify"]) } else { json!(self.d.uses) }, "system": w.system, "weather": w.weather, "music": w.music, "cfg": if self.plays() { json!({ "blocks": self.d.blocks.iter().enumerate().map(|(i, b)| b.json(i)).collect::<Vec<_>>(), "back": self.d.back, "sys": w.cfg["sys"], "sample": w.sample }) } else if self.ours { w.cfg.clone() } else { Value::Null } }).to_string()
    }
    fn start(&mut self, env: &str, dark: bool) -> Result<Engine, String> {
        self.mark = if self.ours { 0 } else { self.d.mark() }; if self.mark != 0 && FROZEN.lock().unwrap().contains(&self.mark) { return Err(FROZE.into()) } let _run = Run::of(self.mark);
        let rt = Runtime::new().map_err(|e| e.to_string())?;
        rt.set_memory_limit(64 << 20);
        rt.set_max_stack_size(256 << 10);
        let stop: Rc<Cell<Option<Instant>>> = Rc::new(Cell::new(Some(Instant::now() + Duration::from_millis(1500))));
        let s = stop.clone();
        rt.set_interrupt_handler(Some(Box::new(move || s.get().is_some_and(|t| Instant::now() > t))));
        let ctx = Context::full(&rt).map_err(|e| e.to_string())?;
        let (store, dirty, acts, net, sites) = (self.store.clone(), self.store_dirty.clone(), self.acts.clone(), self.net.clone(), self.d.sites.clone());
        ctx.with(|c| -> Result<(), String> {
            let go = || -> rquickjs::Result<()> {
                let n = Object::new(c.clone())?;
                n.set("width", Function::new(c.clone(), |s: String, size: f32, w: String| text_width(&s, size, Face::pick(size, &w)))?)?;
                n.set("icon", Function::new(c.clone(), |s: String| ICONS.contains(&s.as_str()) || matches!(s.as_str(), "wifi" | "bt"))?)?;
                n.set("color", Function::new(c.clone(), move |s: String| color(&Value::String(s), "text", dark).to_vec())?)?;
                n.set("zone", Function::new(c.clone(), |city: String, ms: f64| zone(&city, ms as i64))?)?;
                let st = store.clone();
                n.set("get", Function::new(c.clone(), move |k: String| st.borrow().get(&k).cloned())?)?;
                n.set("set", Function::new(c.clone(), move |cc: rquickjs::Ctx, k: String, v: Option<String>| -> rquickjs::Result<()> {
                    let mut s = store.borrow_mut();
                    match v {
                        Some(v) => {
                            if k.len() > 200 || v.len() + s.iter().filter(|(q, _)| **q != k).map(|(a, b)| a.len() + b.len()).sum::<usize>() > 60_000 { return Err(rquickjs::Exception::throw_message(&cc, "store can keep about 60,000 letters per widget.")) }
                            s.insert(k, v);
                        }
                        None => { s.remove(&k); }
                    }
                    dirty.set(true);
                    Ok(())
                })?)?;
                n.set("act", Function::new(c.clone(), move |k: String, v: String| acts.borrow_mut().push((k, v)))?)?;
                let (n2, all) = (net.clone(), sites.clone()); let not = |u: &str| format!("Add the site to sites: [\"…\"] in widget({{ … }}) first, and use https. ({})", u.chars().take(80).collect::<String>());
                let (n3, all3) = (net.clone(), sites.clone()); n.set("image", Function::new(c.clone(), move |cc: rquickjs::Ctx, u: String, s: f32| -> rquickjs::Result<bool> { if !site_allowed(&u, &all3) { return Err(rquickjs::Exception::throw_message(&cc, &not(&u))) } Ok(n3.picture(&u, s).is_some()) })?)?;
                n.set("load", Function::new(c.clone(), move |cc: rquickjs::Ctx, u: String, s: f32| -> rquickjs::Result<Option<String>> {
                    if !site_allowed(&u, &all) { return Err(rquickjs::Exception::throw_message(&cc, &not(&u))) }
                    Ok(n2.load(&u, s))
                })?)?;
                n.set("loadError", Function::new(c.clone(), move |u: String| net.error(&u))?)?;
                let f: Function = c.eval(include_str!("widget.js"))?;
                f.call::<_, ()>((n.clone(),))?;
                let s: Function = c.globals().get("__start")?;
                // our own widgets get one more command: app("name", value). So does the player of the Studio's widgets, which is ours too
                if self.plays() { let a: Function = n.get("act")?; s.call::<_, ()>((include_str!("studio.js"), env, a)) } else if self.ours { let a: Function = n.get("act")?; s.call::<_, ()>((self.d.code.as_str(), env, a)) } else { s.call::<_, ()>((self.d.code.as_str(), env)) }
            };
            go().catch(&c).map_err(|e| plain(e, &self.d.code))
        })?;
        Ok(Engine { ctx, _rt: rt, stop })
    }
    /// Runs the code once. With a point, that's where someone clicked.
    pub fn run(&mut self, w: &World, click: Option<(f32, f32)>) { self.go(Some(w), click.map_or(Did::Nothing, |p| Did::Tap(p.0, p.1))) }
    /// The next picture of something that moves. What the widget knows about the PC stays the same.
    pub fn frame(&mut self) { self.go(None, Did::Nothing) }
    fn time(&self) -> f64 { self.clock.unwrap_or_else(|| self.born.elapsed().as_secs_f64() * 1000.0) }
    /// Tells the widget what happened and lets it draw again. Without a world it knows what it knew before.
    pub fn go(&mut self, w: Option<&World>, did: Did) {
        self.changed = true;
        let dark = w.map_or_else(|| self.seen.is_none_or(|s| s.0), |w| self.dark(w)); let env = w.map(|w| self.env(w)); if let Some(w) = w { self.still = w.still }
        self.mood(true); let r = self.ask(w, env.as_deref(), did, dark); self.mood(false); let late = r.is_err() && self.engine.as_ref().is_some_and(|e| e.stop.get().is_some_and(|t| Instant::now() > t));
        match r {
            Ok(Some(mut v)) => {
                let boxes = |k: &str| -> Vec<[f32; 5]> { v[k].as_array().map(|l| l.iter().map(|t| std::array::from_fn(|i| f(&t[i]))).collect()).unwrap_or_default() }; let four = |l: &[[f32; 5]]| l.iter().map(|t| [t[0], t[1], t[2], t[3]]).collect::<Vec<_>>();
                let t = boxes("taps"); self.taps = four(&t); self.layers = t.iter().map(|t| t[4]).collect(); self.drags = boxes("drags"); self.wheels = boxes("wheels"); self.areas = four(&boxes("areas")); self.looks = f(&v["looks"]) as u8; self.next = v["next"].as_f64().map(|n| n as f32); let own = v["own"] == true;
                self.log = v["logs"].as_array().map(|l| l.iter().filter_map(|x| x.as_str().map(str::to_string)).collect()).unwrap_or_default(); if let Some(o) = v.as_object_mut() { o.retain(|k, _| k == "back" || k == "cmds") }
                let wrong = self.error.take().is_some(); self.changed = wrong || v != self.last; let new = self.last.is_null(); let old = std::mem::replace(&mut self.last, v);
                // code that doesn't move anything itself still changes softly
                if self.changed && !wrong && !new && !self.still {
                    let from = self.time(); let click = !matches!(did, Did::Nothing | Did::Pull(..)); let mine = own || self.own;
                    if click && !mine { self.tween = Some(Tween { old, from, ms: 210.0, fade: true, pic: Default::default() }) } else if !click && w.is_some() && self.next.is_none() && glides(&old, &self.last) { self.tween = Some(Tween { old, from, ms: 420.0, fade: false, pic: Default::default() }) }
                }
                self.own = own
            }
            Ok(None) => {}
            Err(e) => { self.next = None; self.tween = None; self.error = Some(if late { "This widget takes too long.".into() } else { e }); if late { self.engine = None } }
        }
    }
    fn ask(&mut self, w: Option<&World>, env: Option<&str>, did: Did, dark: bool) -> Result<Option<Value>, String> {
        if self.engine.is_none() || w.is_some_and(|w| self.seen != Some((self.dark(w), w.sample))) {
            let (Some(w), Some(env)) = (w, env) else { return Ok(None) }; self.seen = Some((self.dark(w), w.sample)); self.engine = None; self.tween = None; self.engine = Some(self.start(env, dark)?)
        }
        let t = self.time(); let e = self.engine.as_ref().unwrap(); let m = self.mouse.unwrap_or(Mouse { at: (-9999.0, -9999.0), from: (0.0, 0.0), down: false });
        // the first picture may take longer; after that a quarter of a second
        e.stop.set(Some(Instant::now() + Duration::from_millis(if self.last.is_null() { 1500 } else { 250 })));
        let (what, x, y, more) = match did { Did::Nothing => (0, 0.0, 0.0, Value::Null), Did::Tap(x, y) => (1, x, y, Value::Null), Did::Grab(x, y) => (2, x, y, Value::Null), Did::Pull(x, y) => (3, x, y, Value::Null), Did::Drop(x, y) => (4, x, y, Value::Null), Did::Wheel(x, y, by) => (5, x, y, json!(by)), Did::Answer(s) => (6, 0.0, 0.0, json!(s)) };
        let _run = Run::of(self.mark); let r = e.ctx.with(|c| {
            let g: Function = c.globals().get("__run").map_err(|e| e.to_string())?; let mut a = rquickjs::function::Args::new(c.clone(), 11);
            let go = |a: &mut rquickjs::function::Args| -> rquickjs::Result<()> { a.push_arg(env.unwrap_or(""))?; a.push_arg(t)?; for v in [m.at.0, m.at.1, m.from.0, m.from.1] { a.push_arg(v)? } a.push_arg(m.down)?; a.push_arg(what)?; a.push_arg(x)?; a.push_arg(y)?; match &more { Value::String(s) => a.push_arg(s.as_str())?, v => a.push_arg(f(v))? } Ok(()) };
            go(&mut a).map_err(|e| e.to_string())?; let r: rquickjs::Result<String> = g.call_arg(a); r.catch(&c).map_err(|e| plain(e, &self.d.code))
        })?;
        serde_json::from_str::<Value>(&r).map(Some).map_err(|e| e.to_string())
    }
    /// Colors depend on the glass and the theme while the widget runs and draws.
    fn mood(&self, on: bool) {
        if !on { ON_GLASS.with(|g| g.set(false)); THEME.with(|t| t.set(None)); return }
        let same = self.glass.as_ref().filter(|g| g.same); ON_GLASS.with(|g| g.set(self.glass.is_some())); THEME.with(|t| t.set(same.map(|g| (g.look.accent, g.look.text()))))
    }
    /// In how many milliseconds it needs another picture. None: only when something happens.
    pub fn wants(&self) -> Option<f32> { if self.fading() { return Some(if self.tween.as_ref().is_some_and(|t| t.fade) { 0.0 } else { 38.0 }) } self.next }
    fn fading(&self) -> bool { self.tween.as_ref().is_some_and(|t| self.time() - t.from < t.ms as f64) }
    /// Only an old picture melts into the new one: there's no need to run the code for that.
    pub fn only_fades(&self) -> bool { self.fading() && self.next.is_none() }
    /// The mouse went from one place to another. Does the widget look different now?
    pub fn cares(&self, a: Option<(f32, f32)>, b: Option<(f32, f32)>) -> bool { match self.looks { 0 => false, 1 => { let l = |p: Option<(f32, f32)>| self.areas.iter().map(move |t| p.is_some_and(|(x, y)| x >= t[0] && y >= t[1] && x < t[0] + t[2] && y < t[1] + t[3])); l(a).ne(l(b)) } _ => a != b } }
    /// Is there something to drag here? What was drawn last lies on top.
    pub fn grabs(&self, x: f32, y: f32) -> bool { let z = |l: &mut dyn Iterator<Item = ([f32; 4], f32)>| l.filter(|(t, _)| x >= t[0] && y >= t[1] && x < t[0] + t[2] && y < t[1] + t[3]).map(|t| t.1).fold(-1.0, f32::max); let d = z(&mut self.drags.iter().map(|t| ([t[0], t[1], t[2], t[3]], t[4]))); d >= 0.0 && d > z(&mut self.taps.iter().copied().zip(self.layers.iter().copied())) }
    /// Is there something to drag here at all, maybe under a button? A list is dragged by the things in it.
    pub fn grabs_under(&self, x: f32, y: f32) -> bool { self.drags.iter().any(|t| x >= t[0] && y >= t[1] && x < t[0] + t[2] && y < t[1] + t[3]) }
    /// Keeps what it looks like now, so the next picture melts into it: for things the code doesn't know about, like a new photo.
    pub fn melt(&mut self, w: &World, s: f32, ms: f32) { if self.still || self.last.is_null() { return } let mut c = Canvas::new(self.d.w, self.d.h, s); self.mood(true); self.face(&mut c, &self.last, None, w); self.mood(false); self.tween = Some(Tween { old: self.last.clone(), from: self.time(), ms, fade: true, pic: RefCell::new(Some(c.px)) }) }
    pub fn rolls(&self, x: f32, y: f32) -> bool { self.wheels.iter().any(|t| x >= t[0] && y >= t[1] && x < t[0] + t[2] && y < t[1] + t[3]) }
    /// The thing to click at a place: the last one, as in the widget itself.
    pub fn tap_at(&self, x: f32, y: f32) -> Option<usize> { self.taps.iter().rposition(|t| x >= t[0] && y >= t[1] && x < t[0] + t[2] && y < t[1] + t[3]) }
    /// A slider is a row of many small places to click. From where to where it goes.
    pub fn slides(&self, x: f32, y: f32) -> Option<(f32, f32)> {
        let t = self.taps[self.tap_at(x, y)?]; if t[2] > 16.0 { return None }
        let row: Vec<&[f32; 4]> = self.taps.iter().filter(|q| q[1] == t[1] && q[2] == t[2] && q[3] == t[3]).collect(); if row.len() < 10 { return None }
        Some((row.iter().map(|q| q[0]).fold(f32::MAX, f32::min), row.iter().map(|q| q[0] + q[2]).fold(0.0, f32::max) - 0.5))
    }
    pub fn hit(&self, x: f32, y: f32) -> bool { self.taps.iter().any(|t| x >= t[0] && y >= t[1] && x < t[0] + t[2] && y < t[1] + t[3]) }

    /// Draws the card and everything on it, at the canvas's own place.
    pub fn draw(&self, c: &mut Canvas, w: &World) {
        let _run = Run::of(self.mark);
        let (ww, hh, dark) = (self.d.w, self.d.h, self.dark(w)); let r = self.round(); self.mood(true); crate::lang::quiet(!self.ours || matches!(self.d.name.as_str(), "Notes" | "To-do" | "Clipboard"));
        match self.tween.as_ref().filter(|_| self.fading()) {
            Some(t) if t.fade => {
                // the old picture stays the same while it goes, so it's painted once
                let k = ((self.time() - t.from) as f32 / t.ms).clamp(0.0, 1.0); let k = k * k * (3.0 - 2.0 * k); let mut old = t.pic.borrow_mut(); if old.as_ref().is_none_or(|p| (p.width(), p.height()) != (c.px.width(), c.px.height())) { let mut o = Canvas { px: tiny_skia::Pixmap::new(c.px.width(), c.px.height()).expect("picture size"), s: c.s, ox: c.ox, oy: c.oy }; self.face(&mut o, &t.old, None, w); *old = Some(o.px) }
                self.face(c, &self.last, None, w); let k = (k * 256.0) as u32; if let Some(o) = old.as_ref() { for (d, s) in c.px.data_mut().iter_mut().zip(o.data()) { *d = ((*d as u32 * k + *s as u32 * (256 - k) + 128) >> 8) as u8 } }
            }
            Some(t) => { let k = ((self.time() - t.from) as f32 / t.ms).clamp(0.0, 1.0); self.face(c, &self.last, Some((&t.old, 1.0 - (1.0 - k).powi(3))), w) }
            None => self.face(c, &self.last, None, w),
        }
        if let Some(e) = &self.error {
            crate::lang::quiet(false); c.rect(0.0, 0.0, ww, hh, r, &if dark { [44.0, 44.0, 47.0, 1.0] } else { WHITE }.into());
            c.text("This widget has a mistake", 18.0, 16.0, ww - 36.0, 20.0, Put::new(14.0, Face::TextBold), &sys("orange", dark).into());
            c.text(e, 18.0, 38.0, ww - 36.0, hh - 50.0, Put::new(12.5, Face::Text).wrap(), &sys("text", dark).into());
        }
        c.clip(0.0, 0.0, ww, hh, r);
        self.mood(false); crate::lang::quiet(false);
        match &self.glass { Some(g) if !g.on => g.look.edge(c, [0.0, 0.0, ww, hh], r), _ => c.frame(0.5, 0.5, ww - 1.0, hh - 1.0, r - 0.5, &(if dark { [255.0, 255.0, 255.0, 0.14] } else { [0.0, 0.0, 0.0, 0.07] }).into(), 1.0) }
    }
    /// The card or the glass, with the color the code chose for it.
    fn card(&self, c: &mut Canvas, back: &Value, dark: bool) {
        let (ww, hh) = (self.d.w, self.d.h); let r = self.round(); let same = self.glass.as_ref().is_some_and(|g| g.same);
        if self.glass.as_ref().is_some_and(|g| g.on) { c.rect(0.0, 0.0, ww, hh, r, &[255.0, 255.0, 255.0, if dark { 0.09 } else { 0.42 }].into()) } else if let Some(g) = &self.glass { g.look.fill(c, [0.0, 0.0, ww, hh], r, g.back.as_ref(), None) } else { let (a, b) = if dark { ([44.0, 44.0, 47.0, 1.0], [28.0, 28.0, 30.0, 1.0]) } else { (WHITE, [247.0, 247.0, 250.0, 1.0]) }; c.rect(0.0, 0.0, ww, hh, r, &Brush::across(vec![a, b], 90.0, 0.0, 0.0, ww, hh)) }
        // a colored card keeps some of its color when it's made of glass, and most of it when someone else chose the colors on it
        if !back.is_null() {
            if self.glass.is_some() { let mut t = Canvas::new(ww, hh, c.s); t.rect(0.0, 0.0, ww, hh, r, &brush(back, 0.0, 0.0, ww, hh, "clear", dark)); c.px.draw_pixmap((c.ox * c.s) as i32, (c.oy * c.s) as i32, t.px.as_ref(), &tiny_skia::PixmapPaint { opacity: if same && !self.ours { 0.85 } else { 0.55 }, ..Default::default() }, tiny_skia::Transform::identity(), None) }
            else { c.rect(0.0, 0.0, ww, hh, r, &brush(back, 0.0, 0.0, ww, hh, "clear", dark)) }
        }
    }
    /// The card or the glass, and what the code drew on it. `from`: what it looked like before, and how far it is on the way to `what`.
    fn face(&self, c: &mut Canvas, what: &Value, from: Option<(&Value, f32)>, w: &World) {
        let (ww, hh, dark) = (self.d.w, self.d.h, self.dark(w));
        if self.wants().is_some() && c.ox == 0.0 && c.oy == 0.0 {
            // while something moves, the card under it stays the same: it's painted once and then copied
            let g = self.glass.as_ref().map(|g| (g.back.as_ref().map(|b| Rc::as_ptr(&b.pic) as usize), g.same, g.on, g.look.accent.map(|v| v as i32), g.look.radius)); let key = format!("{}x{} {dark} {g:?} {}", c.px.width(), c.px.height(), what["back"]); let mut kept = self.plate.borrow_mut();
            if kept.as_ref().is_none_or(|k| k.0 != key) { let mut t = Canvas::new(ww, hh, c.s); self.card(&mut t, &what["back"], dark); *kept = Some((key, t.px)) } c.px.data_mut().copy_from_slice(kept.as_ref().unwrap().1.data())
        } else { self.plate.take(); self.card(c, &what["back"], dark) }
        let Some(l) = what["cmds"].as_array() else { return }; let st = Stage { ww, hh, dark, w: self, world: w };
        match from.and_then(|(o, k)| Some((o["cmds"].as_array()?, k))) { Some((o, k)) => { let l: Vec<Value> = l.iter().enumerate().map(|(i, m)| o.get(i).and_then(|a| between(a, m, k)).unwrap_or_else(|| m.clone())).collect(); st.play(c, &l) } None => st.play(c, l) }
    }
    /// How round its corners are.
    pub fn round(&self) -> f32 { self.glass.as_ref().filter(|g| g.same).map_or(24.0, |g| g.look.radius) }
}
/// "Your message (line 12)": the line in the widget's own code.
fn plain(e: CaughtError, code: &str) -> String {
    let lines = code.lines().count();
    if e.to_string().contains("interrupted") { return "This widget takes too long.".into() }
    let CaughtError::Exception(x) = e else { return e.to_string() };
    let m = x.message().unwrap_or("Something went wrong".into());
    // the code starts on line 3 of the function it's put in
    let line = x.stack().and_then(|s| s.lines().filter_map(|l| { let i = l.find("<input>:")?; l[i + 8..].split(|c: char| !c.is_ascii_digit()).next()?.parse::<usize>().ok() }).map(|n| n.saturating_sub(3)).find(|n| *n >= 1 && *n <= lines));
    // for a word it doesn't know, the engine sometimes names the start of the function: look for the word from there
    let line = match m.strip_suffix(" is not defined") { Some(w) if !w.is_empty() => { let from = line.unwrap_or(1); code.lines().enumerate().skip(from - 1).find(|l| l.1.split(|c: char| !c.is_alphanumeric() && c != '_' && c != '$').any(|x| x == w)).map(|l| l.0 + 1).or(line) } _ => line };
    match line { Some(n) => format!("{m} (line {n})"), None => m }
}
fn zone(city: &str, ms: i64) -> Option<f64> {
    use chrono::{Offset, TimeZone};
    let z = match city {
        "Los Angeles" => chrono_tz::America::Los_Angeles, "Denver" => chrono_tz::America::Denver, "Chicago" => chrono_tz::America::Chicago, "New York" => chrono_tz::America::New_York, "São Paulo" => chrono_tz::America::Sao_Paulo,
        "London" => chrono_tz::Europe::London, "Paris" => chrono_tz::Europe::Paris, "Berlin" => chrono_tz::Europe::Berlin, "Madrid" => chrono_tz::Europe::Madrid, "Rome" => chrono_tz::Europe::Rome, "Moscow" => chrono_tz::Europe::Moscow, "Istanbul" => chrono_tz::Europe::Istanbul,
        "Jerusalem" => chrono_tz::Asia::Jerusalem, "Cairo" => chrono_tz::Africa::Cairo, "Johannesburg" => chrono_tz::Africa::Johannesburg, "Dubai" => chrono_tz::Asia::Dubai, "Delhi" => chrono_tz::Asia::Kolkata, "Bangkok" => chrono_tz::Asia::Bangkok, "Singapore" => chrono_tz::Asia::Singapore,
        "Beijing" => chrono_tz::Asia::Shanghai, "Seoul" => chrono_tz::Asia::Seoul, "Tokyo" => chrono_tz::Asia::Tokyo, "Sydney" => chrono_tz::Australia::Sydney, "Auckland" => chrono_tz::Pacific::Auckland, "UTC" => chrono_tz::UTC, _ => return None,
    };
    Some(z.timestamp_millis_opt(ms).single()?.offset().fix().local_minus_utc() as f64 / 60.0)
}

// ---------- colors ----------
thread_local! { static ON_GLASS: Cell<bool> = const { Cell::new(false) }; /** the theme's color and the color of its words, while a widget that looks like the panels draws itself */ static THEME: Cell<Option<(Rgba, Rgba)>> = const { Cell::new(None) }; }
/// Apple-like system colors, for dark and for light. On glass, gray words are see-through white (or black) and colors are a bit brighter, so they can be read on any wallpaper.
pub fn sys(n: &str, dark: bool) -> Rgba {
    let theme = THEME.with(|t| t.get()); let c = match (theme, n) { (Some(t), "blue" | "accent") => t.0, (Some(t), "text" | "") => return t.1, _ => plain_sys(n, dark) }; if !ON_GLASS.with(|g| g.get()) { return c }
    match n { "secondary" | "gray" | "grey" => if dark { [255.0, 255.0, 255.0, 0.74] } else { [0.0, 0.0, 0.0, 0.62] }, "track" => if dark { [255.0, 255.0, 255.0, 0.22] } else { [0.0, 0.0, 0.0, 0.14] }, "red" | "orange" | "yellow" | "green" | "mint" | "teal" | "cyan" | "blue" | "accent" | "indigo" | "purple" | "pink" | "brown" => { let k = if dark { 0.3 } else { 0.0 }; [c[0] + (255.0 - c[0]) * k, c[1] + (255.0 - c[1]) * k, c[2] + (255.0 - c[2]) * k, c[3]].map(|v| if dark || v <= 1.0 { v } else { v * 0.86 }) } _ => c }
}
fn plain_sys(n: &str, dark: bool) -> Rgba {
    let (d, l) = match n {
        "red" => ("#ff453a", "#ff3b30"), "orange" => ("#ff9f0a", "#ff9500"), "yellow" => ("#ffd60a", "#ffcc00"), "green" => ("#30d158", "#34c759"), "mint" => ("#66d4cf", "#00c7be"), "teal" => ("#40c8e0", "#30b0c7"),
        "cyan" => ("#64d2ff", "#32ade6"), "blue" | "accent" => ("#0a84ff", "#007aff"), "indigo" => ("#5e5ce6", "#5856d6"), "purple" => ("#bf5af2", "#af52de"), "pink" => ("#ff375f", "#ff2d55"), "brown" => ("#ac8e68", "#a2845e"),
        "gray" | "grey" => ("#8e8e93", "#8e8e93"), "secondary" => ("#9d9da4", "#7c7c82"), "track" => ("#ffffff28", "#00000014"), "white" => ("#ffffff", "#ffffff"), "black" => ("#000000", "#000000"), "clear" | "transparent" => ("#00000000", "#00000000"),
        _ => ("#ffffff", "#000000"),
    };
    hex(if dark { d } else { l }).unwrap()
}
const NAMES: [&str; 23] = ["red", "orange", "yellow", "green", "mint", "teal", "cyan", "blue", "accent", "indigo", "purple", "pink", "brown", "gray", "grey", "secondary", "track", "white", "black", "clear", "transparent", "text", ""];
fn color(v: &Value, def: &str, dark: bool) -> Rgba {
    match v {
        Value::String(s) => hex(s).unwrap_or_else(|| sys(if NAMES.contains(&s.as_str()) { s } else { def }, dark)),
        Value::Object(o) if o.contains_key("c") => alpha(color(&o["c"], def, dark), f(&o["o"])),
        Value::Object(o) if o.contains_key("g") => color(&o["g"][0], def, dark),
        _ => sys(def, dark),
    }
}
fn brush(v: &Value, x: f32, y: f32, w: f32, h: f32, def: &str, dark: bool) -> Brush {
    if let Some(l) = v.get("g").and_then(|g| g.as_array()).filter(|l| !l.is_empty()) { return Brush::across(l.iter().map(|c| color(c, def, dark)).collect(), f(&v["a"]), x, y, w, h) }
    Brush::Solid(color(v, def, dark))
}
fn f(v: &Value) -> f32 { v.as_f64().unwrap_or(0.0) as f32 }

/// A color the way blocks write it: "auto", "sub", "accent" or "#RRGGBB".
pub fn color_of(s: &str, dark: bool) -> Rgba { color(&Value::String(match s { "auto" | "" => "text", "sub" => "secondary", s => s }.into()), "text", dark) }

// ---------- from one picture to the next ----------
/// The kinds that glide: rings, bars, boxes, circles and shapes, when only their numbers changed.
fn between(a: &Value, b: &Value, k: f32) -> Option<Value> {
    if !matches!(b[0].as_str(), Some("o" | "b" | "r" | "c" | "p")) || a == b { return None } let (a, b) = (a.as_array()?, b.as_array()?); if a.len() != b.len() || a[0] != b[0] { return None }
    fn mix(a: &Value, b: &Value, k: f32) -> Option<Value> { match (a, b) { (Value::Number(_), Value::Number(_)) => { let (a, b) = (f(a), f(b)); Some(json!(a + (b - a) * k)) } (Value::Array(a), Value::Array(b)) if a.len() == b.len() => a.iter().zip(b).map(|(a, b)| mix(a, b, k)).collect::<Option<Vec<_>>>().map(Value::Array), _ => (a == b).then(|| b.clone()) } }
    a.iter().zip(b).map(|(a, b)| mix(a, b, k)).collect::<Option<Vec<_>>>().map(Value::Array)
}
/// Is there anything that glides? Both pictures have to be made of the same pieces.
fn glides(a: &Value, b: &Value) -> bool { let (Some(a), Some(b)) = (a["cmds"].as_array(), b["cmds"].as_array()) else { return false }; a.len() == b.len() && a.iter().zip(b).all(|(a, b)| a[0] == b[0]) && a.iter().zip(b).any(|(a, b)| between(a, b, 0.5).is_some_and(|_| { !matches!(a[0].as_str(), Some("o" | "b")) || (f(&a[4]) - f(&b[4])).abs() > 0.012 })) }

// ---------- drawing what the code asked for ----------
/// Everything one command needs to know about the widget it's in.
struct Stage<'a> { ww: f32, hh: f32, dark: bool, w: &'a Widget, world: &'a World }
impl Stage<'_> {
    fn play(&self, c: &mut Canvas, l: &[Value]) {
        let mut i = 0; while let Some(m) = l.get(i) { if m[0] == "(" { let n = (f(&m[1]) as usize).min(l.len() - i - 1); self.group(c, m, &l[i + 1..i + 1 + n]); i += n + 1 } else { if m[0] != ")" { self.one(c, m) } i += 1 } }
    }
    /// group(): moved, bigger, turned, see-through, cut off, or as pixel art.
    fn group(&self, c: &mut Canvas, m: &Value, l: &[Value]) {
        let (x, y, z, angle, a, px) = (f(&m[2]), f(&m[3]), f(&m[4]).max(0.001), f(&m[5]), f(&m[6]), f(&m[8])); if a < 0.004 || l.is_empty() { return } let clip: Option<Vec<f32>> = m[7].as_array().filter(|l| l.len() > 3).map(|l| l.iter().map(f).collect());
        let keep = (c.s, c.ox, c.oy); c.s *= z; c.ox = (keep.1 + x) / z; c.oy = (keep.2 + y) / z; let was = turning();
        // it turns around its own middle, and then the way the group around it is turned
        if angle != 0.0 { let (px, py) = (c.ox * c.s, c.oy * c.s); let t = tiny_skia::Transform::from_translate(-px, -py).post_rotate(angle).post_translate(px, py); turn(Some(match was { Some(w) => t.post_concat(w), None => t })); }
        if a > 0.996 && clip.is_none() && px == 0.0 { self.play(c, l) } else { self.apart(c, l, clip, a, px) } turn(was); (c.s, c.ox, c.oy) = keep
    }
    /// Draws some commands on a picture of their own, as big as what's in it, and puts that on the canvas.
    fn apart(&self, c: &mut Canvas, l: &[Value], clip: Option<Vec<f32>>, a: f32, px: f32) {
        let mut b = self.extent(l); if let Some(q) = &clip { b = [b[0].max(q[0]), b[1].max(q[1]), b[2].min(q[0] + q[2]), b[3].min(q[1] + q[3])] } let to = turn(None);
        // no bigger than what can be seen: the corners of the canvas, turned back
        let (w, h) = (c.px.width() as f32, c.px.height() as f32); let mut p = [(0.0, 0.0), (w, 0.0), (0.0, h), (w, h)].map(|p| tiny_skia::Point::from_xy(p.0, p.1)); if let Some(r) = to { match r.invert() { Some(i) => i.map_points(&mut p), None => { turn(to); return } } }
        let e = if to.is_some() { 2.0 } else { 0.0 }; for q in 0..2 { let l = p.map(|p| if q == 0 { p.x / c.s - c.ox } else { p.y / c.s - c.oy }); b[q] = b[q].max(l.iter().copied().fold(f32::MAX, f32::min) - e / c.s); b[q + 2] = b[q + 2].min(l.iter().copied().fold(f32::MIN, f32::max) + e / c.s) }
        if b[2] - b[0] > 0.0 && b[3] - b[1] > 0.0 {
            // turned pictures get a pixel of nothing around them, so their edges are smooth
            let e = if to.is_some() { 1.0 } else { 0.0 }; let (left, top) = (((b[0] + c.ox) * c.s).floor() - e, ((b[1] + c.oy) * c.s).floor() - e); let mut t = Canvas::new((b[2] - b[0]) + (2.0 + 2.0 * e) / c.s, (b[3] - b[1]) + (2.0 + 2.0 * e) / c.s, c.s); t.ox = c.ox - left / c.s; t.oy = c.oy - top / c.s;
            if px > 0.0 {
                let (gx, gy) = ((b[0] / px).floor(), (b[1] / px).floor()); let (gw, gh) = (((b[2] / px).ceil() - gx).clamp(1.0, 1500.0), ((b[3] / px).ceil() - gy).clamp(1.0, 1500.0)); let mut q = Canvas { px: tiny_skia::Pixmap::new(gw as u32, gh as u32).expect("picture size"), s: 1.0 / px, ox: -gx * px, oy: -gy * px };
                let was = crisp(true); self.play(&mut q, l); crisp(was); t.cells(&q.px, gx * px, gy * px, px, 1.0)
            } else { self.play(&mut t, l) }
            if let Some(q) = &clip { t.clip(q[0], q[1], q[2], q[3], q.get(4).copied().unwrap_or(0.0)) }
            let how = tiny_skia::PixmapPaint { opacity: a, quality: if to.is_some() { tiny_skia::FilterQuality::Bilinear } else { tiny_skia::FilterQuality::Nearest }, ..Default::default() };
            match to { None => c.px.draw_pixmap(left as i32, top as i32, t.px.as_ref(), &how, Default::default(), None), Some(r) => c.px.draw_pixmap(0, 0, t.px.as_ref(), &how, tiny_skia::Transform::from_translate(left, top).post_concat(r), None) }
        }
        turn(to);
    }
    /// The box around some commands: left, top, right, bottom.
    fn extent(&self, l: &[Value]) -> [f32; 4] {
        let mut o = [f32::MAX, f32::MAX, f32::MIN, f32::MIN]; let mut i = 0;
        while let Some(m) = l.get(i) {
            let n = |i: usize| f(&m[i]); let q = match m[0].as_str().unwrap_or("") {
                "t" => { let (s, size) = (m[1].as_str().unwrap_or(""), n(6)); let face = Face::pick(size, m[7].as_str().unwrap_or("")); let h = if n(5) > 0.0 { n(5) } else if n(4) > 0.0 && m[9] == true { text_lines(s, size, face, n(4)) as f32 * size * 1.25 } else { size * 1.4 * s.split('\n').count() as f32 }; if n(4) > 0.0 { [n(2), n(3), n(2) + n(4), n(3) + h] } else { let w = s.split('\n').map(|s| text_width(s, size, face)).fold(0.0, f32::max) + 4.0; let x = n(2) - match m[8].as_str() { Some("center") => w / 2.0, Some("right") => w, _ => 2.0 }; [x, n(3), x + w, n(3) + h] } }
                "r" => { let e = n(8).max(0.0) / 2.0; [n(1) - e, n(2) - e, n(1) + n(3) + e, n(2) + n(4) + e] } "c" => { let r = n(3) + n(6) / 2.0; [n(1) - r, n(2) - r, n(1) + r, n(2) + r] }
                "l" => { let e = n(6); [n(1).min(n(3)) - e, n(2).min(n(4)) - e, n(1).max(n(3)) + e, n(2).max(n(4)) + e] }
                "p" => { let e = n(4) + if m[5] == true { 6.0 } else { 0.0 }; let mut q = [f32::MAX, f32::MAX, f32::MIN, f32::MIN]; if let Some(p) = m[1].as_array() { for p in p.chunks_exact(2) { let (x, y) = (f(&p[0]), f(&p[1])); q = [q[0].min(x - e), q[1].min(y - e), q[2].max(x + e), q[3].max(y + e)] } } q }
                "o" => { let r = n(3); [n(1) - r, n(2) - r, n(1) + r, n(2) + r] } "b" => [n(1), n(2), n(1) + n(3), n(2) + n(5)], "i" => [n(2) - 1.0, n(3) - 1.0, n(2) + n(4) + 1.0, n(3) + n(4) + 1.0], "w" => { let s = n(3); [n(1) - s * 0.07, n(2) - s * 0.07, n(1) + s * 1.07, n(2) + s * 1.07] }
                "B" | "P" | "I" => [n(2), n(3), n(2) + n(4), n(3) + n(5)], "S" => [n(1), n(2), n(1) + n(3), n(2) + n(4)], "K" => { let r = self.w.d.blocks.get(n(1) as usize).map_or([0.0; 4], |b| b.r); [r[0] - 2.0, r[1] - 2.0, r[0] + r[2] + 2.0, r[1] + r[3] + 2.0] }
                "v" => svg(m[1].as_str().unwrap_or(""), n(4), n(2), n(3)).map_or([f32::MAX, f32::MAX, f32::MIN, f32::MIN], |p| { let b = p.bounds(); let e = 1.0 + n(6) * n(4); [b.left() - e, b.top() - e, b.right() + e, b.bottom() + e] }), "s" => { let t = m[4].as_str().unwrap_or(""); let w = t.split('\n').map(|l| l.chars().count()).max().unwrap_or(0) as f32; [n(1), n(2), n(1) + w * n(3), n(2) + t.split('\n').count() as f32 * n(3)] }
                "(" => { let k = (n(1) as usize).min(l.len() - i - 1); let q = self.extent(&l[i + 1..i + 1 + k]); i += k; let q = match m[7].as_array().filter(|l| l.len() > 3) { Some(c) => [q[0].max(f(&c[0])), q[1].max(f(&c[1])), q[2].min(f(&c[0]) + f(&c[2])), q[3].min(f(&c[1]) + f(&c[3]))], None => q }; if q[2] <= q[0] || q[3] <= q[1] { [f32::MAX, f32::MAX, f32::MIN, f32::MIN] } else { let (s, k) = n(5).to_radians().sin_cos(); let (s, k) = (s * n(4), k * n(4)); let p = [(q[0], q[1]), (q[2], q[1]), (q[0], q[3]), (q[2], q[3])].map(|(x, y)| (n(2) + x * k - y * s, n(3) + x * s + y * k)); let e = n(8); [p.iter().map(|p| p.0).fold(f32::MAX, f32::min) - e, p.iter().map(|p| p.1).fold(f32::MAX, f32::min) - e, p.iter().map(|p| p.0).fold(f32::MIN, f32::max) + e, p.iter().map(|p| p.1).fold(f32::MIN, f32::max) + e] } }
                _ => { i += 1; continue }
            };
            o = [o[0].min(q[0]), o[1].min(q[1]), o[2].max(q[2]), o[3].max(q[3])]; i += 1
        }
        o
    }
    fn one(&self, c: &mut Canvas, m: &Value) {
        let n = |i: usize| f(&m[i]); if turning().is_some() && !matches!(m[0].as_str(), Some("r" | "c" | "l" | "p" | "o" | "b" | "v")) { return self.apart(c, std::slice::from_ref(m), None, 1.0, 0.0) }
        match m[0].as_str().unwrap_or("") {
            "P" => if let Some(p) = self.w.pics.get(m[1].as_str().unwrap_or("")) { c.image(p, n(2), n(3), n(4), n(5), n(6), false, m[7].as_f64().unwrap_or(1.0) as f32) },
            "I" => if let Some(p) = self.w.net.picture(m[1].as_str().unwrap_or(""), 86400.0) { c.image(&p, n(2), n(3), n(4), n(5), n(6), m[7] == true, n(8)) },
            "K" => if let Some(b) = self.w.d.blocks.get(n(1) as usize) { block(c, b, self.world, self.dark, m[2].as_f64().map(|v| v as f32), n(3), n(4)) },
            "v" => if let Some(p) = svg(m[1].as_str().unwrap_or(""), n(4), n(2), n(3)) { let q = p.bounds(); let k = brush(&m[5], q.left(), q.top(), q.width().max(1.0), q.height().max(1.0), "text", self.dark); if m[6] == 0 { c.fill(&p, &k) } else { c.stroke(&p, &k, n(6) * n(4), false) } },
            // a picture made of letters
            "s" => {
                let rows: Vec<Vec<char>> = m[4].as_str().unwrap_or("").split('\n').map(|r| r.chars().collect()).collect(); let w = rows.iter().map(|r| r.len()).max().unwrap_or(0); let Some(mut p) = tiny_skia::Pixmap::new(w as u32, rows.len() as u32) else { return };
                let ink: Vec<(char, tiny_skia::PremultipliedColorU8)> = m[5].as_array().map(|l| l.iter().filter_map(|k| { let v = color(&k[1], "text", self.dark); Some((k[0].as_str()?.chars().next()?, tiny_skia::ColorU8::from_rgba(v[0] as u8, v[1] as u8, v[2] as u8, (v[3] * 255.0) as u8).premultiply())) }).collect()).unwrap_or_default();
                let d = p.pixels_mut(); for (j, r) in rows.iter().enumerate() { for (i, q) in r.iter().enumerate() { if let Some(k) = ink.iter().find(|k| k.0 == *q) { d[j * w + if m[6] == true { w - 1 - i } else { i }] = k.1 } } } c.cells(&p, n(1), n(2), n(3), 1.0)
            }
            "S" => {
                let (x, y, w, h, r, place, dot) = (n(1), n(2), n(3), n(4), n(5), m[6].as_str().unwrap_or("bay"), n(8)); if w < 4.0 || h < 4.0 { return } let cw = (w / dot).round().clamp(16.0, 700.0); let size = w / cw; let ch = (h / size - 0.01).ceil().clamp(16.0, 700.0); let v: Vec<f32> = m[9].as_array().map(|l| l.iter().map(f).collect()).unwrap_or_default();
                let mut all = self.w.scenes.borrow_mut(); if all.len() > 4 { all.clear() } let q = all.entry(format!("{place} {cw} {ch}")).or_insert_with(|| crate::bay::Scene::new(place, cw as usize, ch as usize)); let p = q.paint(&v, n(7));
                if r < 0.5 && ch * size <= h + 0.05 { c.cells(p, x, y, size, 1.0) } else {
                    // on whole pixels, so its edges are sharp
                    let keep = (c.ox, c.oy); (c.ox, c.oy) = (((x + c.ox) * c.s).round() / c.s - x, ((y + c.oy) * c.s).round() / c.s - y);
                    if let Some((mut t, dx, dy)) = c.part(x, y, w, h) { t.cells(p, x, y, size, 1.0); t.clip(x, y, w, h, r); c.px.draw_pixmap(dx, dy, t.px.as_ref(), &Default::default(), Default::default(), None) } (c.ox, c.oy) = keep
                }
            }
            _ => command(c, m, self.ww, self.hh, self.dark),
        }
    }
}
fn command(c: &mut Canvas, m: &Value, ww: f32, hh: f32, dark: bool) {
    let n = |i: usize| f(&m[i]);
    let t = |i: usize| m[i].as_str().unwrap_or("");
    let b = |i: usize, x, y, w, h, def| brush(&m[i], x, y, w, h, def, dark);
    match t(0) {
        "t" => {
            let (x, y, w, h, size) = (n(2), n(3), n(4), n(5), n(6));
            let align = match t(8) { "center" => Align::Center, "right" => Align::Right, _ => Align::Left };
            let wrap = m[9] == true;
            let boxed = w > 0.0;
            let wid = if boxed { w } else { 4000.0 };
            let x0 = if boxed { x } else { match align { Align::Left => x, Align::Center => x - 2000.0, Align::Right => x - 4000.0 } };
            let hei = if h > 0.0 { h } else if wrap { 4000.0 } else { size * 1.4 };
            let br = if boxed { b(10, x0, y, wid, hei.min(hh), "text") } else { b(10, 0.0, y, ww, hei.min(hh), "text") };
            c.text(t(1), x0, y, wid, hei, Put { size, face: Face::pick(size, t(7)), align, middle: m[11] == true && h > 0.0, wrap }, &br);
        }
        "r" => { let (x, y, w, h, r) = (n(1), n(2), n(3), n(4), n(5)); if m[6] != 0 { c.rect(x, y, w, h, r, &b(6, x, y, w, h, "text")) } if m[7] != 0 { c.frame(x, y, w, h, r, &b(7, x, y, w, h, "text"), n(8)) } }
        "c" => { let (x, y, r) = (n(1), n(2), n(3)); let d = 2.0 * r; if m[4] != 0 { c.circle(x, y, r, &b(4, x - r, y - r, d, d, "text")) } if m[5] != 0 { c.arc(x, y, r, 0.0, 360.0, n(6), &b(5, x - r, y - r, d, d, "text")) } }
        "l" => c.line((n(1), n(2)), (n(3), n(4)), &color(&m[5], "text", dark).into(), n(6), m[7] == true),
        "p" => shape(c, m, dark),
        "o" => {
            let (x, y, r, v, l, from, sw) = (n(1), n(2), n(3), n(4), n(5), n(6), n(7));
            let k = color(&m[8], "accent", dark);
            let track = if m[9] == 0 { [k[0], k[1], k[2], if dark { 54.0 } else { 38.0 } / 255.0] } else { color(&m[9], "track", dark) };
            c.arc(x, y, r - l / 2.0, from, sw, l, &track.into());
            if v > 0.003 { c.arc(x, y, r - l / 2.0, from, sw * v, l, &b(8, x - r, y - r, r * 2.0, r * 2.0, "accent")) }
        }
        "b" => { let (x, y, w, v, h) = (n(1), n(2), n(3), n(4), n(5)); c.rect(x, y, w, h, h / 2.0, &b(7, x, y, w, h, "track")); if v > 0.003 { c.rect(x, y, h.max(w * v), h, h / 2.0, &b(6, x, y, w, h, "accent")) } }
        "i" if matches!(t(1), "wifi" | "bt") => { let s = n(4); crate::views::glyph(c, t(1), n(2) + s / 2.0, n(3) + s / 2.0, color(&m[5], "text", dark)) }
        "i" => { let (x, y, s) = (n(2), n(3), n(4)); c.icon(t(1), x, y, s, &b(5, x, y, s, s, "text")); }
        "w" => { let a = m[6].as_f64().unwrap_or(1.0) as f32; if a > 0.996 { c.weather(n(4) as i32, m[5] == true, n(1), n(2), n(3)) } else if a > 0.004 && n(3) > 0.5 { let e = n(3) * 0.08; if let Some((mut t, x, y)) = c.part(n(1) - e, n(2) - e, n(3) + 2.0 * e, n(3) + 2.0 * e) { t.weather(n(4) as i32, m[5] == true, n(1), n(2), n(3)); c.px.draw_pixmap(x, y, t.px.as_ref(), &tiny_skia::PixmapPaint { opacity: a, ..Default::default() }, Default::default(), None) } } }
        "B" => {
            let (s, x, y, w, h, style, ic, size) = (t(1), n(2), n(3), n(4), n(5), t(6), t(7), n(8)); let (hot, down) = (n(13), n(14));
            let (r, face) = (n(9).min(w / 2.0).min(h / 2.0), Face::pick(size, t(10)));
            let k = color(&m[11], "accent", dark);
            let ink = if m[12] == 0 { if style == "filled" { WHITE } else { k } } else { color(&m[12], "text", dark) };
            // under the mouse it's brighter, and it gives way a little when you press it
            let keep = (c.s, c.ox, c.oy); if down.abs() > 0.002 { let z = 1.0 - down * (3.0 / w.max(h)).min(0.07); let (mx, my) = (x + w / 2.0, y + h / 2.0); c.s *= z; c.ox = (keep.1 + mx) / z - mx; c.oy = (keep.2 + my) / z - my }
            let more = hot * 0.09 + down * 0.07; if style == "filled" { c.rect(x, y, w, h, r, &b(11, x, y, w, h, "accent")); if more > 0.002 { c.rect(x, y, w, h, r, &[255.0, 255.0, 255.0, more * 1.4].into()) } } else { let a = (if style == "plain" { 0.0 } else if dark { 0.22 } else { 0.133 }) + more.max(0.0); if a > 0.002 { c.rect(x, y, w, h, r, &[k[0], k[1], k[2], a].into()) } }
            label(c, s, ic, x, y, w, h, size, face, ink); (c.s, c.ox, c.oy) = keep
        }
        _ => {}
    }
}
/// An icon and a word, together in the middle of a box.
#[allow(clippy::too_many_arguments)]
pub fn label(c: &mut Canvas, s: &str, ic: &str, x: f32, y: f32, w: f32, h: f32, size: f32, face: Face, ink: Rgba) {
    let is = if ic.is_empty() { 0.0 } else { size * 1.15 };
    let tw = if s.is_empty() { 0.0 } else { text_width(s, size, face) };
    let gap = if is > 0.0 && tw > 0.0 { 6.0 } else { 0.0 };
    let x0 = x + (w - is - gap - tw).max(0.0) / 2.0;
    if is > 0.0 { c.icon(ic, x0, y + (h - is) / 2.0, is, &ink.into()); }
    c.text(s, x0 + is + gap, y, (w - is - gap).min(tw + 2.0), h, Put::new(size, face).middle(), &ink.into());
}
fn shape(c: &mut Canvas, m: &Value, dark: bool) {
    let Some(l) = m[1].as_array() else { return };
    let p: Vec<(f32, f32)> = l.chunks_exact(2).map(|q| (f(&q[0]), f(&q[1]))).collect();
    let (n, smooth, closed) = (p.len() as isize, m[5] == true, m[6] == true);
    if let Some(path) = curve(&p, smooth, closed) {
        if m[2] != 0 {
            let (x, y) = (p.iter().map(|q| q.0).fold(f32::MAX, f32::min), p.iter().map(|q| q.1).fold(f32::MAX, f32::min));
            let (r, b) = (p.iter().map(|q| q.0).fold(f32::MIN, f32::max), p.iter().map(|q| q.1).fold(f32::MIN, f32::max));
            c.fill(&path, &brush(&m[2], x, y, r - x, b - y, "text", dark));
        }
        if m[3] != 0 && n > 1 { c.stroke(&path, &color(&m[3], "text", dark).into(), f(&m[4]), false) }
    }
}
/// A line through points, straight or flowing.
pub fn curve(p: &[(f32, f32)], smooth: bool, closed: bool) -> Option<tiny_skia::Path> {
    let n = p.len() as isize;
    if n < 2 { return None }
    let at = |i: isize| if closed { p[((i + n) % n) as usize] } else { p[i.clamp(0, n - 1) as usize] };
    let mut b = tiny_skia::PathBuilder::new();
    b.move_to(p[0].0, p[0].1);
    const K: f32 = 0.4 / 3.0;
    for i in 0..(if closed { n } else { n - 1 }) {
        let (a, z) = (at(i), at(i + 1));
        if smooth && n > 2 { let (o, e) = (at(i - 1), at(i + 2)); b.cubic_to(a.0 + (z.0 - o.0) * K, a.1 + (z.1 - o.1) * K, z.0 - (e.0 - a.0) * K, z.1 - (e.1 - a.1) * K, z.0, z.1) } else { b.line_to(z.0, z.1) }
    }
    if closed { b.close() }
    b.finish()
}

// ---------- widgets from the Studio ----------
/// `at`: how full a ring or a bar is now, while it's on its way. `hot` and `down`: the mouse is over it, and pressed.
fn block(c: &mut Canvas, b: &Block, w: &World, dark: bool, at: Option<f32>, hot: f32, down: f32) {
    use chrono::{Datelike, Timelike};
    let now = w.now.and_then(chrono::DateTime::from_timestamp_millis).map(|t| t.with_timezone(&chrono::Local)).unwrap_or_else(chrono::Local::now);
    let [x, y, ww, h] = b.r;
    let name = match b.color.as_str() { "auto" | "" => "text", "sub" => "secondary", s => s };
    let col = alpha(color(&Value::String(name.into()), "text", dark), b.opacity / 100.0);
    let soft = |a: f32| -> Rgba { if dark { [255.0, 255.0, 255.0, a] } else { [0.0, 0.0, 0.0, a] } };
    let face = Face::pick(b.size, if b.bold { "bold" } else { "regular" });
    let align = match b.align.as_str() { "center" => Align::Center, "right" => Align::Right, _ => Align::Left };
    let put = |c: &mut Canvas, s: &str, size: f32, f: Face, k: Rgba, x: f32, y: f32, w: f32, h: f32, a: Align, wrap: bool| c.text(s, x + size * 0.16, y, (w - size * 0.3).max(4.0), h, Put { size, face: f, align: a, middle: true, wrap }, &k.into());
    let sec = now.num_seconds_from_midnight() as f32 / 86400.0;
    let v = match b.source.as_str() {
        "day" => sec, "week" => (now.weekday().num_days_from_monday() as f32 + sec) / 7.0, "year" => (now.ordinal0() as f32 + sec) / if chrono::NaiveDate::from_ymd_opt(now.year(), 2, 29).is_some() { 366.0 } else { 365.0 },
        "month" => { let next = if now.month() == 12 { chrono::NaiveDate::from_ymd_opt(now.year() + 1, 1, 1) } else { chrono::NaiveDate::from_ymd_opt(now.year(), now.month() + 1, 1) }; (now.day0() as f32 + sec) / next.and_then(|d| d.pred_opt()).map_or(30, |d| d.day()) as f32 }
        s => f(&w.system[s]),
    };
    let pc = format!("{}%", (v * 100.0).round());
    let date = |f: &str| crate::when::format(&now, f);
    match b.kind.as_str() {
        "text" => put(c, &b.text, b.size, face, col, x, y, ww, h, align, true),
        "time" => { let f = if b.format.is_empty() || b.format == "auto" { if w.clock24 { "HH:mm" } else { "h:mm" } } else { &b.format }; put(c, &date(f), b.size, face, col, x, y, ww, h, align, false) }
        "date" => put(c, &date(if b.format.is_empty() { "dddd, d MMMM" } else { &b.format }), b.size, face, col, x, y, ww, h, align, false),
        "value" => put(c, &if b.text.is_empty() { pc } else { format!("{}  {pc}", b.text) }, b.size, face, col, x, y, ww, h, align, false),
        "icon" => { let d = ww.min(h); c.icon(&b.icon, x + (ww - d) / 2.0, y + (h - d) / 2.0, d, &col.into()); }
        "analog" => {
            let d = ww.min(h); let (cx, cy, r) = (x + ww / 2.0, y + h / 2.0, d / 2.0);
            c.circle(cx, cy, r, &[255.0, 255.0, 255.0, if dark { 0.16 } else { 0.35 }].into());
            c.arc(cx, cy, r, 0.0, 360.0, (d * 0.012).max(1.0), &soft(0.25).into());
            let hand = |c: &mut Canvas, a: f32, from: f32, to: f32, l: f32, k: Rgba| { let (s, o) = a.sin_cos(); c.line((cx + s * from, cy - o * from), (cx + s * to, cy - o * to), &k.into(), l.max(1.0), false) };
            for i in 0..12 { let q = i % 3 == 0; hand(c, i as f32 * std::f32::consts::PI / 6.0, r * if q { 0.74 } else { 0.8 }, r * 0.88, d * if q { 0.03 } else { 0.018 }, alpha(col, if q { 0.86 } else { 0.47 })) }
            let (mi, pi) = (now.minute() as f32 + now.second() as f32 / 60.0, std::f32::consts::PI);
            hand(c, ((now.hour() % 12) as f32 + mi / 60.0) * pi / 6.0, -r * 0.12, r * 0.5, d * 0.05, col);
            hand(c, mi * pi / 30.0, -r * 0.12, r * 0.72, d * 0.035, col);
            if b.seconds { hand(c, now.second() as f32 * pi / 30.0, -r * 0.12, r * 0.8, d * 0.016, sys("accent", dark)) }
            c.circle(cx, cy, d * 0.035, &(if b.seconds { sys("accent", dark) } else { col }).into());
        }
        "ring" => {
            let v = at.unwrap_or(v); let pc = format!("{}%", (v * 100.0).round()); let d = ww.min(h); let (t, cx, cy) = (b.thick.clamp(1.0, d / 2.2), x + ww / 2.0, y + h / 2.0);
            let named = !b.text.is_empty() && d > 60.0; let big = d * if named { 0.22 } else { 0.26 };
            c.ring(cx, cy, d / 2.0, v, t, &col.into(), soft(0.17));
            c.text(&pc, cx - d / 2.0, cy - big * 0.6 - if named { big * 0.28 } else { 0.0 }, d, big * 1.21, Put::new(big, Face::pick(big, "bold")).center().middle(), &sys("text", dark).into());
            if named { c.text(&b.text, cx - d / 2.0, cy + big * 0.2, d, big * 0.9, Put::new(d * 0.11, Face::Text).center().middle(), &sys("secondary", dark).into()) }
        }
        "bar" => {
            let v = at.unwrap_or(v); let pc = format!("{}%", (v * 100.0).round()); let t = b.thick.clamp(2.0, h.max(2.0)); let named = !b.text.is_empty() && h >= t + 12.0; let ty = if named { y + h - t } else { y + (h - t) / 2.0 };
            if named { let lh = h - t - 3.0; let z = (lh * 0.85).min(14.0); put(c, &b.text, z, Face::Text, sys("text", dark), x, y, ww, lh, Align::Left, false); put(c, &pc, z, Face::Text, sys("secondary", dark), x, y, ww, lh, Align::Right, false) }
            c.rect(x, ty, ww, t, t / 2.0, &soft(0.17).into()); if v > 0.001 { c.rect(x, ty, t.max(ww * v), t, t / 2.0, &col.into()) }
        }
        "countdown" => {
            let (n, u) = crate::when::until(&b.when, &now); let lh = if b.text.is_empty() { 0.0 } else { (h * 0.3).min(15.0) }; let z = (b.size * 0.38).max(9.0);
            let (aw, uw) = (text_width(&n, b.size, face) + b.size * 0.3, if u.is_empty() { 0.0 } else { text_width(&u, z, Face::pick(z, "regular")) + z * 0.3 });
            let x0 = match align { Align::Center => x + (ww - aw - uw) / 2.0, Align::Right => x + ww - aw - uw, _ => x };
            put(c, &n, b.size, face, col, x0, y, aw + 4.0, h - lh, Align::Left, false);
            put(c, &u, z, Face::pick(z, "regular"), sys("secondary", dark), x0 + aw, y + (b.size - z) * 0.36, uw + 6.0, h - lh, Align::Left, false);
            put(c, &b.text, lh * 0.82, Face::Text, sys("secondary", dark), x, y + h - lh, ww, lh, align, false);
        }
        "weather" => {
            if w.weather.is_null() { return } let mut x1 = x;
            if b.format != "place" { let s = h.min(b.size * 1.5); c.weather(f(&w.weather["code"]) as i32, w.weather["day"] != false, x1, y + (h - s) / 2.0, s); x1 += s + 6.0 }
            let place = if b.format == "place" || b.format == "both" { format!("  {}", w.weather["city"].as_str().unwrap_or("")) } else { String::new() };
            put(c, &format!("{}°{place}", f(&w.weather["temp"]).round()), b.size, face, col, x1, y, x + ww - x1, h, Align::Left, false)
        }
        "music" => {
            let s = h.min(34.0); let bx = x + ww - s; let tw = bx - x - 6.0; let m = |k: &str| w.music[k].as_str().unwrap_or("").to_string();
            put(c, &if w.music.is_null() { "Nothing playing".into() } else { m("title") }, b.size, Face::pick(b.size, "bold"), col, x, y, tw, h * 0.55, Align::Left, false); put(c, &m("artist"), b.size * 0.85, Face::Text, sys("secondary", dark), x, y + h / 2.0, tw, h / 2.0, Align::Left, false);
            c.circle(bx + s / 2.0, y + h / 2.0, s / 2.0, &[255.0, 255.0, 255.0, if dark { 0.16 } else { 0.27 }].into()); c.icon(if w.music["playing"] == true { "pause" } else { "play" }, bx + s * 0.28, y + h / 2.0 - s * 0.22, s * 0.44, &sys("text", dark).into());
        }
        "shape" => match b.shape.as_str() {
            "line" => { let (p, q) = if ww >= h { ((x, y + h / 2.0), (x + ww, y + h / 2.0)) } else { ((x + ww / 2.0, y), (x + ww / 2.0, y + h)) }; c.line(p, q, &col.into(), (b.thick * 0.3).max(1.0), false) }
            "circle" => if let Some(p) = tiny_skia::Rect::from_xywh(x, y, ww, h).and_then(tiny_skia::PathBuilder::from_oval) { c.fill(&p, &col.into()) },
            _ => c.rect(x, y, ww, h, b.radius.min(ww / 2.0).min(h / 2.0), &col.into()),
        },
        "image" => if let Some(i) = &b.image { c.image(i, x, y, ww, h, b.radius, b.format == "contain", b.opacity / 100.0) },
        "button" => {
            // brighter under the mouse, and a little smaller while it's pressed
            let keep = (c.s, c.ox, c.oy); if down.abs() > 0.002 { let z = 1.0 - down * (4.0 / ww.max(h)).min(0.08); let (mx, my) = (x + ww / 2.0, y + h / 2.0); c.s *= z; c.ox = (keep.1 + mx) / z - mx; c.oy = (keep.2 + my) / z - my }
            let mut k = col; let r = (h / 2.0).min(22.0); let more = hot * 0.1 + down * 0.06;
            if b.format != "text" { if b.format == "accent" { c.rect(x, y, ww, h, r, &sys("accent", dark).into()); k = WHITE } else { c.rect(x, y, ww, h, r, &[255.0, 255.0, 255.0, if dark { 0.15 } else { 0.47 }].into()); c.frame(x, y, ww, h, r, &soft(0.2).into(), 1.0) } }
            if more > 0.002 { c.rect(x, y, ww, h, r, &if dark || b.format == "accent" { [255.0, 255.0, 255.0, more] } else { [0.0, 0.0, 0.0, more * 0.6] }.into()) }
            label(c, &b.text, &b.icon, x, y, ww, h, b.size, face, k); (c.s, c.ox, c.oy) = keep
        }
        _ => {}
    }
}
