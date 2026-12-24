//! Widgets: reading the .glasswidget file, running its code safely, and drawing the result.
use crate::gfx::*;
use rquickjs::{CatchResultExt, CaughtError, Context, Function, Object, Runtime};
use serde_json::{json, Value};
use std::{cell::{Cell, RefCell}, collections::BTreeMap, rc::Rc, time::{Duration, Instant}};

/// One piece of a widget made in the Studio, without code.
#[derive(Clone, Default)]
pub struct Block { pub kind: String, pub r: [f32; 4], pub text: String, pub color: String, pub size: f32, pub align: String, pub source: String, pub format: String, pub shape: String, pub radius: f32, pub opacity: f32, pub icon: String, pub when: String, pub thick: f32, pub seconds: bool, pub bold: bool, pub image: Option<Rc<tiny_skia::Pixmap>>, pub target: String, /** the picture as it stands in the file */ pub data: String }

#[derive(Clone, Default)]
pub struct Design { pub name: String, pub author: String, pub about: String, pub category: String, pub w: f32, pub h: f32, pub refresh: f32, pub sites: Vec<String>, pub uses: Vec<String>, pub code: String, pub blocks: Vec<Block>, /** someone else made it */ pub strange: bool, /** where it came from: its name in the marketplace, and the checksum of that file */ pub store: (String, String) }

pub fn unescape(s: &str) -> String {
    let (mut o, mut it) = (String::with_capacity(s.len()), s.chars());
    while let Some(c) = it.next() { if c == '\\' { match it.next() { Some('n') => o.push('\n'), Some(x) => o.push(x), None => o.push('\\') } } else { o.push(c) } }
    o
}
pub fn escape(s: &str) -> String { s.replace('\\', "\\\\").replace('\r', "").replace('\n', "\\n") }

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
                "Sites" => d.sites = list(&v), "Uses" => d.uses = list(&v), "Code" => d.code = v.chars().take(200_000).collect(), _ => {}
            }
        }
        if let Some(b) = block { d.blocks.push(b) }
        if !ok { return Err("This isn't a GlassDesk widget.".into()) }
        if d.code.is_empty() && d.blocks.is_empty() { return Err("This widget is empty.".into()) }
        Ok(d)
    }
    /// Writes the file again, the way the regular GlassDesk reads it too.
    pub fn write(&self) -> String {
        let mut o = String::new(); let mut w = |k: &str, v: &str| { o.push_str(k); o.push('='); o.push_str(&escape(v)); o.push_str("\r\n") };
        let n = |v: f32| { let s = format!("{v:.2}"); s.trim_end_matches('0').trim_end_matches('.').to_string() };
        w("GlassWidget", "1"); w("Name", &self.name); if self.strange { w("Imported", "1") } w("Size", &format!("{},{}", n(self.w), n(self.h)));
        for (k, v) in [("Author", &self.author), ("About", &self.about), ("Category", &self.category), ("Store", &self.store.0), ("StoreHash", &self.store.1)] { if !v.is_empty() { w(k, v) } }
        if !self.code.is_empty() { w("Refresh", &n(self.refresh)); if !self.sites.is_empty() { w("Sites", &self.sites.join("|")) } if !self.uses.is_empty() { w("Uses", &self.uses.join("|")) } w("Code", &self.code); return o }
        for b in &self.blocks {
            o.push_str("[block]\r\n"); let mut w = |k: &str, v: &str| { o.push_str(k); o.push('='); o.push_str(&escape(v)); o.push_str("\r\n") }; let k = b.kind.as_str();
            w("Kind", k); w("Rect", &format!("{},{},{},{}", n(b.r[0]), n(b.r[1]), n(b.r[2]), n(b.r[3]))); if !b.text.is_empty() { w("Text", &b.text) } w("Color", &b.color); w("FontSize", &n(b.size)); if b.bold { w("Bold", "1") } if b.align != "left" { w("Align", &b.align) }
            if matches!(k, "value" | "ring" | "bar") { w("Source", &b.source) } if !b.format.is_empty() { w("Format", &b.format) } if k == "shape" { w("Shape", &b.shape) } if matches!(k, "shape" | "image") { w("Radius", &n(b.radius)) } if b.opacity != 100.0 { w("Opacity", &n(b.opacity)) }
            if !b.icon.is_empty() { w("Icon", &b.icon) } if !b.target.is_empty() { w("Target", &b.target) } if k == "countdown" { w("When", &b.when) } if matches!(k, "ring" | "bar" | "shape") { w("Thick", &n(b.thick)) } if k == "analog" { w("Seconds", if b.seconds { "1" } else { "0" }) } if !b.data.is_empty() { w("Image", &b.data) }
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
        let mut w = Widget::new(Design { w: 360.0, h: 170.0, code: code.into(), ..Default::default() }, Rc::new(NoNet)); let env = w.env(&World::sample(true)); let e = w.start(&env)?; e.stop.set(Some(Instant::now() + Duration::from_millis(1000)));
        let t: String = e.ctx.with(|c| { let f: Function = c.globals().get("__meta").map_err(|e| e.to_string())?; f.call::<_, String>((code,)).catch(&c).map_err(|e| plain(e, code)) })?;
        let m: Value = serde_json::from_str(&t).map_err(|e| e.to_string())?; let s = |k: &str| m[k].as_str().unwrap_or("").to_string(); let l = |k: &str| m[k].as_array().map(|l| l.iter().filter_map(|x| x.as_str().map(str::to_string)).collect()).unwrap_or_default();
        Ok(Design { name: s("name"), about: s("about"), author: s("author"), category: s("category"), w: f(&m["w"]), h: f(&m["h"]), refresh: f(&m["refresh"]), sites: l("sites"), uses: l("uses"), code: code.into(), ..Default::default() })
    }
    /// What the widget may do, in plain words: (icon, words).
    pub fn rights(&self) -> Vec<(&'static str, String)> {
        let says = |w: &str| self.code.split(|c: char| !c.is_alphanumeric() && c != '_').any(|x| x == w); let mut l: Vec<(&'static str, String)> = self.sites.iter().map(|s| ("globe", format!("Gets data from {s}"))).collect();
        if self.uses.iter().any(|u| u == "music") || self.blocks.iter().any(|b| b.kind == "music") { l.push(("music", "Sees which song is playing, and can pause or skip it".into())) } if self.uses.iter().any(|u| u == "weather") || self.blocks.iter().any(|b| b.kind == "weather") { l.push(("cloud", "Sees your weather and the city you picked".into())) }
        if says("open") || self.blocks.iter().any(|b| !b.target.is_empty()) { l.push(("up", "Opens pages when you click".into())) } if says("system") { l.push(("chip", "Sees how busy your PC is".into())) }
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
pub struct World { pub dark: bool, pub clock24: bool, pub sample: bool, pub now: Option<i64>, pub system: Value, pub weather: Value, pub music: Value, pub cfg: Value }
impl World {
    pub fn sample(dark: bool) -> World {
        World { dark, clock24: false, sample: true, now: None, system: json!({ "cpu": 0.34, "memory": 0.58, "disk": 0.63, "battery": 0.82, "charging": false }),
            weather: json!({ "temp": 21, "high": 24, "low": 15, "city": "Lisbon", "text": "Partly cloudy", "code": 1, "day": true }), music: json!({ "title": "Neon Avenue", "artist": "Glass Echoes", "playing": true }), cfg: Value::Null }
    }
}
/// Gets data from the internet for widgets, later. `load` answers with what is there now.
pub trait Net { fn load(&self, url: &str, seconds: f32) -> Option<String>; fn error(&self, url: &str) -> Option<String>; }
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

struct Engine { ctx: Context, _rt: Runtime, stop: Rc<Cell<Option<Instant>>> }
pub struct Widget { pub d: Design, pub store: Store, pub store_dirty: Rc<Cell<bool>>, pub acts: Acts, pub error: Option<String>, pub taps: Vec<[f32; 4]>, pub ours: bool, net: Rc<dyn Net>, engine: Option<Engine>, seen: Option<(bool, bool)>, last: Value, /** the last run gave another picture than the one before */ pub changed: bool, /** pictures our own widgets show: a photo, an album cover */ pub pics: std::collections::HashMap<String, Rc<tiny_skia::Pixmap>>, /** glass instead of a card */ pub glass: Option<Glassy> }
/// The glass under a widget: what lies behind it, and the color over that.
pub struct Glassy { pub back: Option<crate::glass::Back>, pub look: crate::fence::Look, /** it looks like the panels: their color, their corners */ pub same: bool, /** it lies on glass already (the widget panel): only a light card */ pub on: bool }

impl Widget {
    pub fn new(d: Design, net: Rc<dyn Net>) -> Widget { Widget { d, store: Default::default(), store_dirty: Default::default(), acts: Default::default(), error: None, taps: vec![], ours: false, net, engine: None, seen: None, last: Value::Null, changed: true, pics: Default::default(), glass: None } }

    fn env(&self, w: &World) -> String {
        let names = crate::lang::names().filter(|_| !w.sample).map(|n| json!([n.days, n.months, n.short_days, n.short_months]));
        json!({ "names": names, "width": self.d.w, "height": self.d.h, "dark": w.dark, "clock24": w.clock24, "sample": w.sample, "now": w.now, "uses": self.d.uses, "system": w.system, "weather": w.weather, "music": w.music, "cfg": if self.ours { &w.cfg } else { &Value::Null } }).to_string()
    }
    fn start(&mut self, env: &str) -> Result<Engine, String> {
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
                let (n2, all) = (net.clone(), sites.clone());
                n.set("load", Function::new(c.clone(), move |cc: rquickjs::Ctx, u: String, s: f32| -> rquickjs::Result<Option<String>> {
                    if !site_allowed(&u, &all) { return Err(rquickjs::Exception::throw_message(&cc, &format!("Add the site to sites: [\"…\"] in widget({{ … }}) first, and use https. ({})", u.chars().take(80).collect::<String>()))) }
                    Ok(n2.load(&u, s))
                })?)?;
                n.set("loadError", Function::new(c.clone(), move |u: String| net.error(&u))?)?;
                let f: Function = c.eval(include_str!("widget.js"))?;
                f.call::<_, ()>((n.clone(),))?;
                let s: Function = c.globals().get("__start")?;
                // our own widgets get one more command: app("name", value)
                if self.ours { let a: Function = n.get("act")?; s.call::<_, ()>((self.d.code.as_str(), env, a)) } else { s.call::<_, ()>((self.d.code.as_str(), env)) }
            };
            go().catch(&c).map_err(|e| plain(e, &self.d.code))
        })?;
        Ok(Engine { ctx, _rt: rt, stop })
    }
    /// Runs the code once. With a point, that's where someone clicked.
    pub fn run(&mut self, w: &World, click: Option<(f32, f32)>) {
        self.changed = true;
        if self.d.code.is_empty() {
            // a widget made of blocks: its buttons, and the music
            let l: Vec<&Block> = self.d.blocks.iter().filter(|b| b.kind == "music" || b.kind == "button" && !b.target.is_empty()).collect(); self.taps = l.iter().map(|b| b.r).collect();
            if let Some((x, y)) = click { if let Some(b) = l.iter().rev().find(|b| x >= b.r[0] && y >= b.r[1] && x < b.r[0] + b.r[2] && y < b.r[1] + b.r[3]) { self.acts.borrow_mut().push(if b.kind == "music" { ("playPause".into(), String::new()) } else { ("go".into(), b.target.clone()) }) } }
            return
        }
        let env = self.env(w);
        if self.engine.is_none() || self.seen != Some((w.dark, w.sample)) {
            self.seen = Some((w.dark, w.sample));
            match self.start(&env) { Ok(e) => self.engine = Some(e), Err(e) => { self.error = Some(e); self.engine = None; return } }
        }
        let e = self.engine.as_ref().unwrap();
        // the first picture may take longer; after that a quarter of a second
        e.stop.set(Some(Instant::now() + Duration::from_millis(if self.last.is_null() { 1500 } else { 250 })));
        let r = e.ctx.with(|c| {
            let f: Function = c.globals().get("__run").map_err(|e| e.to_string())?;
            let r: rquickjs::Result<String> = match click { Some((x, y)) => f.call((env.as_str(), x, y)), None => f.call((env.as_str(),)) };
            r.catch(&c).map_err(|e| plain(e, &self.d.code))
        });
        let late = e.stop.get().is_some_and(|t| Instant::now() > t);
        match r.and_then(|s| serde_json::from_str::<Value>(&s).map_err(|e| e.to_string())) {
            Ok(v) => {
                self.changed = self.error.is_some() || v != self.last;
                self.error = None;
                self.taps = v["taps"].as_array().map(|l| l.iter().map(|t| [f(&t[0]), f(&t[1]), f(&t[2]), f(&t[3])]).collect()).unwrap_or_default();
                self.last = v;
            }
            Err(e) => { self.error = Some(if late { "This widget takes too long.".into() } else { e }); if late { self.engine = None } }
        }
    }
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
        let (ww, hh, dark) = (self.d.w, self.d.h, w.dark); let same = self.glass.as_ref().filter(|g| g.same); let r = self.round(); ON_GLASS.with(|g| g.set(self.glass.is_some())); THEME.with(|t| t.set(same.map(|g| (g.look.accent, g.look.text())))); crate::lang::quiet(!self.ours || matches!(self.d.name.as_str(), "Notes" | "To-do" | "Clipboard"));
        let (a, b) = if dark { ([44.0, 44.0, 47.0, 1.0], [28.0, 28.0, 30.0, 1.0]) } else { ([255.0, 255.0, 255.0, 1.0], [247.0, 247.0, 250.0, 1.0]) };
        if self.glass.as_ref().is_some_and(|g| g.on) { c.rect(0.0, 0.0, ww, hh, r, &[255.0, 255.0, 255.0, if dark { 0.09 } else { 0.42 }].into()) } else if let Some(g) = &self.glass { g.look.fill(c, [0.0, 0.0, ww, hh], r, g.back.as_ref(), None) } else { c.rect(0.0, 0.0, ww, hh, r, &Brush::across(vec![a, b], 90.0, 0.0, 0.0, ww, hh)) }
        // a colored card keeps some of its color when it's made of glass, and most of it when someone else chose the colors on it
        if !self.last["back"].is_null() {
            if self.glass.is_some() { let mut t = Canvas::new(ww, hh, c.s); t.rect(0.0, 0.0, ww, hh, r, &brush(&self.last["back"], 0.0, 0.0, ww, hh, "clear", dark)); c.px.draw_pixmap((c.ox * c.s) as i32, (c.oy * c.s) as i32, t.px.as_ref(), &tiny_skia::PixmapPaint { opacity: if same.is_some() && !self.ours { 0.85 } else { 0.55 }, ..Default::default() }, tiny_skia::Transform::identity(), None) }
            else { c.rect(0.0, 0.0, ww, hh, r, &brush(&self.last["back"], 0.0, 0.0, ww, hh, "clear", dark)) }
        }
        if self.d.code.is_empty() { for b in &self.d.blocks { block(c, b, w) } } else if let Some(l) = self.last["cmds"].as_array() { for m in l { if m[0] == "P" { if let Some(p) = self.pics.get(m[1].as_str().unwrap_or("")) { c.image(p, f(&m[2]), f(&m[3]), f(&m[4]), f(&m[5]), f(&m[6]), false, 1.0) } } else { command(c, m, ww, hh, dark) } } }
        if let Some(e) = &self.error {
            c.rect(0.0, 0.0, ww, hh, r, &a.into());
            c.text("This widget has a mistake", 18.0, 16.0, ww - 36.0, 20.0, Put::new(14.0, Face::TextBold), &sys("orange", dark).into());
            c.text(e, 18.0, 38.0, ww - 36.0, hh - 50.0, Put::new(12.5, Face::Text).wrap(), &sys("text", dark).into());
        }
        c.clip(0.0, 0.0, ww, hh, r);
        ON_GLASS.with(|g| g.set(false)); THEME.with(|t| t.set(None)); crate::lang::quiet(false);
        match &self.glass { Some(g) if !g.on => g.look.edge(c, [0.0, 0.0, ww, hh], r), _ => c.frame(0.5, 0.5, ww - 1.0, hh - 1.0, r - 0.5, &(if dark { [255.0, 255.0, 255.0, 0.14] } else { [0.0, 0.0, 0.0, 0.07] }).into(), 1.0) }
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

// ---------- drawing what the code asked for ----------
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
            c.text(t(1), x0, y, wid, hei, Put { size, face: Face::pick(size, t(7)), align, middle: false, wrap }, &br);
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
        "w" => c.weather(n(4) as i32, m[5] == true, n(1), n(2), n(3)),
        "B" => {
            let (s, x, y, w, h, style, ic, size) = (t(1), n(2), n(3), n(4), n(5), t(6), t(7), n(8));
            let (r, face) = (n(9).min(w / 2.0).min(h / 2.0), Face::pick(size, t(10)));
            let k = color(&m[11], "accent", dark);
            let ink = if m[12] == 0 { if style == "filled" { WHITE } else { k } } else { color(&m[12], "text", dark) };
            if style == "filled" { c.rect(x, y, w, h, r, &b(11, x, y, w, h, "accent")) } else if style != "plain" { c.rect(x, y, w, h, r, &[k[0], k[1], k[2], if dark { 56.0 } else { 34.0 } / 255.0].into()) }
            label(c, s, ic, x, y, w, h, size, face, ink);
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
fn block(c: &mut Canvas, b: &Block, w: &World) {
    use chrono::{Datelike, Timelike};
    let dark = w.dark;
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
            let d = ww.min(h); let (t, cx, cy) = (b.thick.clamp(1.0, d / 2.2), x + ww / 2.0, y + h / 2.0);
            let named = !b.text.is_empty() && d > 60.0; let big = d * if named { 0.22 } else { 0.26 };
            c.ring(cx, cy, d / 2.0, v, t, &col.into(), soft(0.17));
            c.text(&pc, cx - d / 2.0, cy - big * 0.6 - if named { big * 0.28 } else { 0.0 }, d, big * 1.21, Put::new(big, Face::pick(big, "bold")).center().middle(), &sys("text", dark).into());
            if named { c.text(&b.text, cx - d / 2.0, cy + big * 0.2, d, big * 0.9, Put::new(d * 0.11, Face::Text).center().middle(), &sys("secondary", dark).into()) }
        }
        "bar" => {
            let t = b.thick.clamp(2.0, h.max(2.0)); let named = !b.text.is_empty() && h >= t + 12.0; let ty = if named { y + h - t } else { y + (h - t) / 2.0 };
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
            let mut k = col;
            if b.format != "text" { let r = (h / 2.0).min(22.0); if b.format == "accent" { c.rect(x, y, ww, h, r, &sys("accent", dark).into()); k = WHITE } else { c.rect(x, y, ww, h, r, &[255.0, 255.0, 255.0, if dark { 0.15 } else { 0.47 }].into()); c.frame(x, y, ww, h, r, &soft(0.2).into(), 1.0) } }
            label(c, &b.text, &b.icon, x, y, ww, h, b.size, face, k)
        }
        _ => {}
    }
}
