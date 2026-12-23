//! The Widget Studio: put blocks on a card, move them around, choose their colors. No code needed.
use crate::{code::{color_of, Block, Design, Widget}, gfx::*, sheet::*};
use std::rc::Rc;

const BLOCKS: [(&str, &str, &str); 14] = [("text", "Text", "note"), ("time", "Time", "clock"), ("date", "Date", "calendar"), ("analog", "Clock face", "clock"), ("value", "Number", "chart"), ("ring", "Ring", "refresh"), ("bar", "Bar", "minus"), ("countdown", "Countdown", "bell"), ("weather", "Weather", "cloud"), ("music", "Music", "music"), ("icon", "Icon", "star"), ("shape", "Shape", "drop"), ("image", "Picture", "photo"), ("button", "Button", "plus")];
pub const STARTS: [(&str, &str); 7] = [("blank", "Blank widget"), ("clock", "Big clock"), ("stats", "PC at a glance"), ("countdown", "Countdown"), ("links", "Quick links"), ("day", "Day progress"), ("music", "Now playing")];
const SOURCES: &str = "cpu\u{2}CPU\u{1}memory\u{2}Memory\u{1}battery\u{2}Battery\u{1}disk\u{2}Disk\u{1}day\u{2}Today\u{1}week\u{2}This week\u{1}month\u{2}This month\u{1}year\u{2}This year";
const COLORS: [&str; 13] = ["auto", "sub", "accent", "white", "black", "#FF453A", "#FF9F0A", "#FFD60A", "#30D158", "#64D2FF", "#0A84FF", "#BF5AF2", "#FF375F"];
const TOP: f32 = 60.0; const LEFT: f32 = 190.0; const RIGHT: f32 = 276.0;

fn block(kind: &str, x: f32, y: f32, w: f32, h: f32) -> Block {
    let mut b = Block { kind: kind.into(), r: [x, y, w, h], color: "auto".into(), size: 16.0, align: "left".into(), source: "cpu".into(), shape: "round".into(), radius: 14.0, opacity: 100.0, thick: 10.0, seconds: true, ..Default::default() };
    match kind { "text" => { b.text = "Text".into(); b.bold = true } "time" => { b.size = 44.0; b.format = "auto".into() } "date" => { b.format = "dddd, d MMMM".into(); b.size = 15.0; b.color = "sub".into() } "value" => { b.text = "CPU".into(); b.bold = true; b.size = 18.0 } "ring" | "bar" => { b.text = "CPU".into(); b.color = "accent".into() } "countdown" => { b.size = 40.0; b.bold = true; b.text = "Holidays".into(); b.when = (chrono::Local::now() + chrono::Duration::days(30)).format("%Y-%m-%d 00:00").to_string() } "weather" => { b.size = 28.0; b.format = "both".into() } "music" => b.size = 14.0, "icon" => { b.icon = "star".into(); b.color = "#FFD60A".into() } "shape" => { b.color = "accent".into(); b.opacity = 60.0 } "button" => { b.text = "Open".into(); b.size = 14.0; b.bold = true; b.format = "glass".into() } _ => {} } b
}
fn usual(kind: &str) -> (f32, f32) { match kind { "text" => (160.0, 30.0), "time" => (190.0, 60.0), "date" => (200.0, 24.0), "analog" | "ring" => (96.0, 96.0), "value" => (140.0, 28.0), "bar" => (220.0, 32.0), "countdown" => (160.0, 80.0), "weather" => (200.0, 44.0), "music" => (260.0, 46.0), "icon" => (36.0, 36.0), "shape" => (120.0, 80.0), "image" => (140.0, 100.0), _ => (130.0, 40.0) } }
pub fn start(id: &str) -> Design {
    let name = STARTS.iter().find(|s| s.0 == id).map_or("My widget", |s| s.1); let mut d = Design { name: name.into(), w: 360.0, h: 170.0, refresh: 60.0, ..Default::default() }; let b = block; let with = |mut b: Block, f: &dyn Fn(&mut Block)| { f(&mut b); b };
    d.blocks = match id {
        "clock" => vec![with(b("time", 22.0, 30.0, 200.0, 70.0), &|b| b.size = 58.0), b("date", 24.0, 104.0, 200.0, 24.0), b("analog", 236.0, 33.0, 104.0, 104.0)],
        "stats" => [("cpu", "CPU", "accent"), ("memory", "Memory", "#30D158"), ("disk", "Disk", "#FF9F0A")].iter().enumerate().map(|(i, s)| with(b("ring", 20.0 + 110.0 * i as f32, 33.0, 100.0, 100.0), &|b| { b.source = s.0.into(); b.text = s.1.into(); b.color = s.2.into() })).collect(),
        "countdown" => { d.w = 170.0; vec![b("icon", 20.0, 20.0, 34.0, 34.0), b("countdown", 20.0, 62.0, 140.0, 88.0)] }
        "links" => std::iter::once(with(b("text", 20.0, 16.0, 200.0, 26.0), &|b| b.text = "Quick links".into())).chain([("Downloads", "folder", "%USERPROFILE%\\Downloads"), ("Documents", "folder", "%USERPROFILE%\\Documents"), ("Pictures", "photo", "%USERPROFILE%\\Pictures"), ("GitHub", "globe", "https://github.com")].iter().enumerate().map(|(i, s)| with(b("button", 20.0 + (i % 2) as f32 * 164.0, 56.0 + (i / 2) as f32 * 50.0, 156.0, 40.0), &|b| { b.text = s.0.into(); b.icon = s.1.into(); b.target = s.2.into(); b.size = 13.0 }))).collect(),
        "day" => std::iter::once(with(b("text", 20.0, 16.0, 220.0, 26.0), &|b| b.text = "Where the time goes".into())).chain([("day", "Today", "accent"), ("week", "This week", "#30D158"), ("year", "This year", "#FF9F0A")].iter().enumerate().map(|(i, s)| with(b("bar", 20.0, 48.0 + 38.0 * i as f32, 320.0, 32.0), &|b| { b.source = s.0.into(); b.text = s.1.into(); b.color = s.2.into() }))).collect(),
        "music" => { d.h = 110.0; vec![with(b("icon", 20.0, 16.0, 22.0, 22.0), &|b| { b.icon = "music".into(); b.color = "accent".into() }), with(b("text", 48.0, 14.0, 200.0, 26.0), &|b| { b.text = "Now playing".into(); b.size = 14.0; b.color = "sub".into() }), b("music", 20.0, 48.0, 320.0, 46.0)] }
        _ => { d.name = "My widget".into(); d.w = 320.0; vec![with(b("text", 22.0, 22.0, 240.0, 30.0), &|b| { b.text = "My widget".into(); b.size = 20.0 }), with(b("text", 22.0, 56.0, 270.0, 60.0), &|b| { b.text = "Click a block on the left, then put it on your desktop.".into(); b.size = 13.0; b.bold = false; b.color = "sub".into() })] }
    };
    d
}
enum Hand { None, Move { dx: f32, dy: f32, kept: bool }, Size { side: (i32, i32), from: [f32; 4], at: (f32, f32), kept: bool }, New(String) }
pub struct Maker { k: Kit, pub doc: Design, pub id: String, sel: Option<usize>, undo: Vec<Design>, redo: Vec<Design>, hand: Hand, w: Option<Widget>, card: [f32; 3], lines: Vec<(bool, f32)>, light: bool, toast: Option<(String, u8)>, dirty: bool, scroll: f32, tall: f32, size: (f32, f32), copy: Option<Block>, ticks: u32 }
impl Maker {
    pub fn new(doc: Design, id: &str) -> Maker { Maker { k: Kit::default(), doc, id: id.into(), sel: None, undo: vec![], redo: vec![], hand: Hand::None, w: None, card: [0.0, 0.0, 1.0], lines: vec![], light: false, toast: None, dirty: false, scroll: 0.0, tall: 0.0, size: (0.0, 0.0), copy: None, ticks: 0 } }
    fn keep(&mut self) { self.undo.push(self.doc.clone()); if self.undo.len() > 80 { self.undo.remove(0); } self.redo.clear(); self.dirty = true }
    fn say(&mut self, s: &str) { self.toast = Some((s.into(), 8)) }
    fn unit(&self, x: f32, y: f32) -> (f32, f32) { ((x - self.card[0]) / self.card[2], (y - self.card[1]) / self.card[2]) }
    fn hit(&self, x: f32, y: f32) -> Option<usize> { let (x, y) = self.unit(x, y); self.doc.blocks.iter().rposition(|b| x >= b.r[0] && y >= b.r[1] && x < b.r[0] + b.r[2] && y < b.r[1] + b.r[3]) }
    fn grip(&self, x: f32, y: f32) -> Option<(i32, i32)> { let r = self.doc.blocks.get(self.sel?)?.r; let z = self.card[2]; let (a, b) = (self.card[0] + r[0] * z, self.card[1] + r[1] * z); let (w, h) = (r[2] * z, r[3] * z); for sy in [-1, 0, 1] { for sx in [-1, 0, 1] { if sx == 0 && sy == 0 || sx == 0 && w < 34.0 || sy == 0 && h < 34.0 { continue } let (gx, gy) = (a + w * (sx + 1) as f32 / 2.0, b + h * (sy + 1) as f32 / 2.0); if (x - gx).abs() < 7.0 && (y - gy).abs() < 7.0 { return Some((sx, sy)) } } } None }
    fn over_canvas(&self, x: f32, y: f32) -> bool { x > LEFT && x < self.size.0 - RIGHT && y > TOP }
    fn add(&mut self, kind: &str, x: f32, y: f32) { self.keep(); let (w, h) = usual(kind); let (w, h) = (w.min(self.doc.w - 8.0), h.min(self.doc.h - 8.0)); self.doc.blocks.push(block(kind, (x - w / 2.0).round(), (y - h / 2.0).round(), w, h)); self.sel = Some(self.doc.blocks.len() - 1); self.scroll = 0.0 }
    /// Lines a block up with the card and the other blocks. Gives back how far to move, and draws a line there.
    fn near(&mut self, at: &[f32], across: bool) -> f32 {
        let i = self.sel; let size = if across { self.doc.w } else { self.doc.h }; let mut to = vec![size / 2.0, 20.0, size - 20.0, 0.0, size]; let k = usize::from(!across);
        for (n, b) in self.doc.blocks.iter().enumerate() { if Some(n) != i { to.extend([b.r[k], b.r[k] + b.r[k + 2], b.r[k] + b.r[k + 2] / 2.0]) } }
        let best = at.iter().flat_map(|a| to.iter().map(move |t| (t - a, *t))).filter(|d| d.0.abs() < 5.0 / self.card[2]).min_by(|a, b| a.0.abs().total_cmp(&b.0.abs())); if let Some((d, t)) = best { self.lines.push((across, t)); d } else { 0.0 }
    }
    fn command(&mut self, s: &str) -> Vec<String> {
        let (k, v) = s.split_once(':').unwrap_or((s, "")); let v = v.to_string();
        match k {
            "new" => return vec!["menu:blocks".into()], "open" => return vec!["menu:mine".into()], "share" => return vec!["menu:share".into()], "save" => return vec![format!("save:{v}")], "light" => self.light = !self.light,
            "undo" => if let Some(d) = self.undo.pop() { self.redo.push(std::mem::replace(&mut self.doc, d)); self.sel = None; self.dirty = true }, "redo" => if let Some(d) = self.redo.pop() { self.undo.push(std::mem::replace(&mut self.doc, d)); self.sel = None; self.dirty = true },
            "back" => self.sel = None, "del" => if let Some(i) = self.sel.take() { self.keep(); self.doc.blocks.remove(i); }, "dup" => if let Some(i) = self.sel { self.keep(); let mut b = self.doc.blocks[i].clone(); b.r[0] += 12.0; b.r[1] += 12.0; self.doc.blocks.push(b); self.sel = Some(self.doc.blocks.len() - 1) },
            "front" | "rear" => if let Some(i) = self.sel { self.keep(); let b = self.doc.blocks.remove(i); if k == "front" { self.doc.blocks.push(b); self.sel = Some(self.doc.blocks.len() - 1) } else { self.doc.blocks.insert(0, b); self.sel = Some(0) } },
            "size" => { self.keep(); let p: Vec<f32> = v.split('x').filter_map(|n| n.parse().ok()).collect(); if let [w, h] = p[..] { self.doc.w = w; self.doc.h = h } }
            "step" => { let (key, d) = v.rsplit_once(':').unwrap_or((&v, "0")); let d: f32 = d.parse().unwrap_or(0.0); let n = self.number(key) + d; self.set_number(key, n) }
            "set" => { let (key, x) = v.split_once('=').unwrap_or((&v, "")); self.keep(); self.set(key, x) }
            "ask" | "pick" | "color" | "picture" | "target" | "date" => return vec![s.into()],
            _ => {}
        }
        vec![]
    }
    fn number(&self, k: &str) -> f32 { match k { "W" => return self.doc.w, "H" => return self.doc.h, _ => {} } let Some(b) = self.sel.and_then(|i| self.doc.blocks.get(i)) else { return 0.0 }; match k { "x" => b.r[0], "y" => b.r[1], "w" => b.r[2], "h" => b.r[3], "size" => b.size, "opacity" => b.opacity, "thick" => b.thick, "radius" => b.radius, _ => 0.0 } }
    fn set_number(&mut self, k: &str, v: f32) {
        self.keep(); match k { "W" => { self.doc.w = v.clamp(100.0, 800.0); return } "H" => { self.doc.h = v.clamp(60.0, 800.0); return } _ => {} }
        let Some(b) = self.sel.and_then(|i| self.doc.blocks.get_mut(i)) else { return }; match k { "x" => b.r[0] = v.clamp(-1000.0, 2000.0), "y" => b.r[1] = v.clamp(-1000.0, 2000.0), "w" => b.r[2] = v.clamp(4.0, 2000.0), "h" => b.r[3] = v.clamp(4.0, 2000.0), "size" => b.size = v.clamp(6.0, 200.0), "opacity" => b.opacity = v.clamp(5.0, 100.0), "thick" => b.thick = v.clamp(1.0, 40.0), "radius" => b.radius = v.clamp(0.0, 200.0), _ => {} }
    }
    fn set(&mut self, k: &str, v: &str) {
        match k { "name" => { self.doc.name = v.chars().take(60).collect(); return } "author" => { self.doc.author = v.chars().take(40).collect(); return } "about" => { self.doc.about = v.chars().take(300).collect(); return } _ => {} }
        if let Ok(n) = v.trim().replace(',', ".").parse::<f32>() { if matches!(k, "x" | "y" | "w" | "h" | "size" | "opacity" | "thick" | "radius" | "W" | "H") { self.undo.pop(); self.set_number(k, n); return } }
        let Some(b) = self.sel.and_then(|i| self.doc.blocks.get_mut(i)) else { return };
        match k {
            "text" => b.text = v.chars().take(2000).collect(), "color" => b.color = v.into(), "bold" => b.bold = v == "1", "seconds" => b.seconds = v == "1", "align" => b.align = v.into(), "format" => b.format = v.into(), "shape" => b.shape = v.into(), "icon" => b.icon = v.into(), "target" => b.target = v.trim().trim_matches('"').into(),
            "source" => { b.source = v.into(); if let Some(n) = SOURCES.split('\u{1}').find_map(|o| o.split_once('\u{2}').filter(|o| o.0 == v)) { b.text = n.1.into() } }
            "when" => b.when = v.into(), "picture" => { use base64::Engine; b.image = base64::engine::general_purpose::STANDARD.decode(v).ok().and_then(|x| decode(&x)).map(Rc::new); b.data = v.into(); if let Some(p) = &b.image { b.r[3] = (b.r[2] * p.height() as f32 / p.width() as f32).clamp(10.0, self.doc.h) } } _ => {}
        }
    }
    fn draw_side(&mut self, k: &mut Kit, c: &mut Canvas, x: f32, w: f32, y: &mut f32, e: &Host) {
        fn label(k: &Kit, c: &mut Canvas, s: &str, x: f32, y: f32) { k.say(c, s, 12.5, Face::Text, k.sub, x, y + 6.0, 130.0) }
        let step = |k: &mut Kit, c: &mut Canvas, s: &str, key: &str, v: f32, by: f32, y: &mut f32| { label(k, c, s, x, *y); let r = x + w; for (i, (t, d)) in [("minus", -by), ("plus", by)].iter().enumerate() { let b = [r - 104.0 + i as f32 * 76.0, *y + 1.0, 28.0, 28.0]; let hot = k.spot(b, &format!("step:{key}:{d}")); c.rect(b[0], b[1], 28.0, 28.0, 8.0, &if hot { alpha(k.ink, 0.22) } else { k.fill }.into()); c.icon(t, b[0] + 8.0, b[1] + 8.0, 12.0, &k.ink.into()); } k.spot([r - 76.0, *y, 48.0, 30.0], &format!("ask:{key}\u{1}{s}\u{1}A number\u{1}{v:.0}\u{1}")); c.text(&format!("{v:.0}"), r - 76.0, *y, 48.0, 30.0, Put::new(13.0, Face::TextBold).center().middle(), &k.ink.into()); *y += 36.0 };
        let field = |k: &mut Kit, c: &mut Canvas, s: &str, key: &str, v: &str, hint: &str, many: bool, y: &mut f32| { label(k, c, s, x, *y); *y += 26.0; let r = [x, *y, w, 34.0]; k.field(c, r, &v.replace('\n', " "), hint, false, &format!("ask:{key}\u{1}{s}\u{1}{hint}\u{1}{v}\u{1}{}", if many { "many" } else { "" })); *y += 44.0 };
        let pick = |k: &mut Kit, c: &mut Canvas, s: &str, key: &str, v: &str, l: &str, y: &mut f32| { label(k, c, s, x, *y); *y += 26.0; let name = l.split('\u{1}').find_map(|o| o.split_once('\u{2}').filter(|o| o.0 == v)).map_or(v, |o| o.1); let r = [x, *y, w, 34.0]; let hot = k.spot(r, &format!("pick:{key}\u{3}{v}\u{3}{l}")); c.rect(r[0], r[1], r[2], r[3], 10.0, &if hot { alpha(k.ink, 0.2) } else { k.fill }.into()); k.say(c, name, 13.5, Face::Text, k.ink, x + 12.0, *y + 7.5, w - 40.0); if let Some(p) = crate::code::curve(&[(x + w - 21.0, *y + 15.0), (x + w - 16.5, *y + 19.5), (x + w - 12.0, *y + 15.0)], false, false) { c.stroke(&p, &k.sub.into(), 1.6, false) } *y += 44.0 };
        let split = |k: &mut Kit, c: &mut Canvas, s: &str, key: &str, v: &str, l: &[(&str, &str)], y: &mut f32| { label(k, c, s, x, *y); *y += 26.0; let n = w / l.len() as f32; c.rect(x, *y, w, 32.0, 10.0, &k.fill.into()); for (i, (id, t)) in l.iter().enumerate() { let r = [x + i as f32 * n, *y, n, 32.0]; k.spot(r, &format!("set:{key}={id}")); let on = v == *id; if on { c.rect(r[0] + 2.0, r[1] + 2.0, n - 4.0, 28.0, 8.0, &k.blue.into()) } c.text(t, r[0], r[1], n, 32.0, Put::new(12.5, Face::TextBold).center().middle(), &if on { k.on_blue } else { k.ink }.into()) } *y += 42.0 };
        let flip = |k: &mut Kit, c: &mut Canvas, s: &str, key: &str, v: bool, y: &mut f32| { label(k, c, s, x, *y); k.switch(c, x + w - 42.0, *y + 3.0, v, &format!("set:{key}={}", u8::from(!v))); *y += 38.0 };
        let colors = |k: &mut Kit, c: &mut Canvas, v: &str, y: &mut f32| { label(k, c, "Color", x, *y); *y += 28.0; for (i, q) in COLORS.iter().chain(["+"].iter()).enumerate() { let (a, b) = (x + 13.0 + (i % 7) as f32 * (w - 26.0) / 6.0, *y + 12.0 + (i / 7) as f32 * 32.0); let r = [a - 15.0, b - 15.0, 30.0, 30.0]; if *q == "+" { k.spot(r, &format!("color:{v}")); let own = !COLORS.contains(&v); if own { c.circle(a, b, 11.0, &color_of(v, e.dark).into()) } else { c.circle(a, b, 11.0, &k.fill.into()); c.icon("plus", a - 6.0, b - 6.0, 12.0, &k.ink.into()); } if own { c.arc(a, b, 13.5, 0.0, 360.0, 2.0, &k.ink.into()) } continue } k.spot(r, &format!("set:color={q}")); c.circle(a, b, 11.0, &color_of(q, e.dark).into()); c.arc(a, b, 11.0, 0.0, 360.0, 1.0, &alpha(k.ink, 0.25).into()); if v == *q { c.arc(a, b, 13.5, 0.0, 360.0, 2.0, &k.ink.into()) } } *y += 72.0 };
        let Some(b) = self.sel.and_then(|i| self.doc.blocks.get(i)).cloned() else {
            let d = self.doc.clone(); k.say(c, "Your widget", 15.0, Face::TextBold, k.ink, x, *y, w); *y += 34.0; field(k, c, "Name", "name", &d.name, "What is it called?", false, y); field(k, c, "Made by", "author", &d.author, "Your name or nickname", false, y); field(k, c, "What it does", "about", &d.about, "In one or two sentences", false, y);
            label(k, c, "Size", x, *y); *y += 26.0; let n = (w - 16.0) / 3.0; for (i, (t, z)) in [("Small", "170x170"), ("Medium", "360x170"), ("Large", "360x360")].iter().enumerate() { let on = format!("{:.0}x{:.0}", d.w, d.h) == *z; k.pill_at(c, t, [x + i as f32 * (n + 8.0), *y, n, 32.0], if on { Pill::Main } else { Pill::Plain }, &format!("size:{z}")) } *y += 44.0;
            step(k, c, "Width", "W", d.w, 10.0, y); step(k, c, "Height", "H", d.h, 10.0, y); *y += 8.0; *y += k.para(c, "Click a block on the card to change it. Drag it to move it, or its corners to make it bigger. Arrow keys move it a little.", 12.5, k.sub, x, *y, w) + 10.0; return
        };
        k.say(c, BLOCKS.iter().find(|q| q.0 == b.kind).map_or("Block", |q| q.1), 15.0, Face::TextBold, k.ink, x, *y, 120.0); let r = k.pill(c, "Delete", x + w, *y - 5.0, Pill::Red, "del"); k.pill(c, "Copy", r - 8.0, *y - 5.0, Pill::Plain, "dup"); *y += 32.0; k.link(c, "‹  Back to the widget", x, *y, "back"); *y += 34.0;
        let font = |k: &mut Kit, c: &mut Canvas, y: &mut f32| { step(k, c, "Text size", "size", b.size, 1.0, y); flip(k, c, "Bold", "bold", b.bold, y); split(k, c, "Align", "align", &b.align, &[("left", "Left"), ("center", "Center"), ("right", "Right")], y); colors(k, c, &b.color, y) };
        let icons = |k: &mut Kit, c: &mut Canvas, none: bool, y: &mut f32| { label(k, c, "Icon", x, *y); *y += 28.0; let l: Vec<&str> = (if none { vec![""] } else { vec![] }).into_iter().chain(ICONS.iter().copied()).collect(); let n = 8; let q = w / n as f32; for (i, ic) in l.iter().enumerate() { let r = [x + (i % n) as f32 * q, *y + (i / n) as f32 * q, q, q]; let hot = k.spot(r, &format!("set:icon={ic}")); if b.icon == *ic { c.rect(r[0] + 1.0, r[1] + 1.0, q - 2.0, q - 2.0, 7.0, &k.blue.into()) } else if hot { c.rect(r[0] + 1.0, r[1] + 1.0, q - 2.0, q - 2.0, 7.0, &k.fill.into()) } let ink = if b.icon == *ic { k.on_blue } else { k.ink }; if ic.is_empty() { c.text("–", r[0], r[1], q, q, Put::new(14.0, Face::Text).center().middle(), &ink.into()) } else { c.icon(ic, r[0] + q / 2.0 - 8.0, r[1] + q / 2.0 - 8.0, 16.0, &ink.into()); } } *y += l.len().div_ceil(n) as f32 * q + 12.0 };
        match b.kind.as_str() {
            "text" => { field(k, c, "Text", "text", &b.text, "Your words", true, y); font(k, c, y) }
            "time" => { pick(k, c, "Shows", "format", &b.format, "auto\u{2}Like my clock\u{1}HH:mm\u{2}24-hour (14:30)\u{1}h:mm\u{2}12-hour (2:30)\u{1}h:mm tt\u{2}12-hour with AM and PM\u{1}HH:mm:ss\u{2}With seconds", y); font(k, c, y) }
            "date" => { pick(k, c, "Shows", "format", &b.format, "dddd, d MMMM\u{2}Thursday, 22 October\u{1}d MMMM\u{2}22 October\u{1}d MMMM yyyy\u{2}22 October 2026\u{1}dddd\u{2}Thursday\u{1}ddd\u{2}Thu\u{1}dd/MM/yyyy\u{2}22/10/2026\u{1}d\u{2}22", y); font(k, c, y) }
            "analog" => { flip(k, c, "Second hand", "seconds", b.seconds, y); colors(k, c, &b.color, y) }
            "value" => { pick(k, c, "Shows", "source", &b.source, SOURCES, y); field(k, c, "Label", "text", &b.text, "A word in front of it", false, y); font(k, c, y) }
            "ring" | "bar" => { pick(k, c, "Shows", "source", &b.source, SOURCES, y); field(k, c, "Label", "text", &b.text, "A word with it", false, y); step(k, c, "Thickness", "thick", b.thick, 1.0, y); colors(k, c, &b.color, y) }
            "countdown" => { field(k, c, "Counts down to", "when", b.when.trim_end_matches(" 00:00"), "Year-month-day, like 2027-07-20", false, y); field(k, c, "Label", "text", &b.text, "What it's for", false, y); font(k, c, y) }
            "weather" => { pick(k, c, "Shows", "format", &b.format, "icon\u{2}Picture and temperature\u{1}both\u{2}Picture, temperature and place\u{1}place\u{2}Temperature and place", y); step(k, c, "Size", "size", b.size, 1.0, y); flip(k, c, "Bold", "bold", b.bold, y); colors(k, c, &b.color, y); *y += k.para(c, "It uses the city of the Weather widget.", 12.5, k.sub, x, *y, w) + 8.0 }
            "music" => { step(k, c, "Size", "size", b.size, 1.0, y); colors(k, c, &b.color, y); *y += k.para(c, "Shows what's playing in any music app. Click it on the desktop to pause it.", 12.5, k.sub, x, *y, w) + 8.0 }
            "icon" => { icons(k, c, false, y); colors(k, c, &b.color, y); step(k, c, "Opacity (%)", "opacity", b.opacity, 5.0, y) }
            "shape" => { split(k, c, "Shape", "shape", &b.shape, &[("round", "Box"), ("circle", "Circle"), ("line", "Line")], y); if b.shape == "round" { step(k, c, "Corners", "radius", b.radius, 2.0, y) } if b.shape == "line" { step(k, c, "Thickness", "thick", b.thick, 1.0, y) } colors(k, c, &b.color, y); step(k, c, "Opacity (%)", "opacity", b.opacity, 5.0, y) }
            "image" => { k.pill_at(c, if b.image.is_some() { "Change picture…" } else { "Choose a picture…" }, [x, *y, w, 34.0], Pill::Main, "picture"); *y += 46.0; split(k, c, "Fit", "format", if b.format == "contain" { "contain" } else { "cover" }, &[("cover", "Fill"), ("contain", "All of it")], y); step(k, c, "Corners", "radius", b.radius, 2.0, y); step(k, c, "Opacity (%)", "opacity", b.opacity, 5.0, y) }
            _ => { field(k, c, "Label", "text", &b.text, "What it says", false, y); label(k, c, "Opens", x, *y); *y += 26.0; let t = if b.target.is_empty() { "Choose…" } else { b.target.rsplit('\\').next().unwrap_or(&b.target) }; k.pill_at(c, t, [x, *y, w, 34.0], if b.target.is_empty() { Pill::Main } else { Pill::Plain }, &format!("target:{}", b.target)); *y += 46.0; split(k, c, "Style", "format", &b.format, &[("glass", "Glass"), ("accent", "Color"), ("text", "Text")], y); step(k, c, "Size", "size", b.size, 1.0, y); colors(k, c, &b.color, y); icons(k, c, true, y) }
        }
        k.say(c, "Place", 13.5, Face::TextBold, k.ink, x, *y + 2.0, w); *y += 28.0; for (n, q, v, by) in [("X", "x", b.r[0], 1.0), ("Y", "y", b.r[1], 1.0), ("Width", "w", b.r[2], 2.0), ("Height", "h", b.r[3], 2.0)] { step(k, c, n, q, v, by, y) }
        let n = (w - 8.0) / 2.0; k.pill_at(c, "To the front", [x, *y, n, 32.0], Pill::Plain, "front"); k.pill_at(c, "To the back", [x + n + 8.0, *y, n, 32.0], Pill::Plain, "rear"); *y += 46.0
    }
}
impl Sheet for Maker {
    fn name(&self) -> String { "GlassDesk Widget Studio".into() }
    fn size(&self) -> [f32; 4] { [1160.0, 760.0, 860.0, 520.0] }
    fn every(&self) -> u32 { 250 }
    fn doc(&self) -> (String, Option<String>) { (self.id.clone(), Some(self.doc.write())) }
    fn unsaved(&self) -> Option<String> { self.dirty.then(|| format!("Close “{}” without saving the changes?", self.doc.name)) }
    fn cursor(&self) -> u8 { let (x, y) = self.k.mouse; if self.k.hand() { return 1 } if !self.over_canvas(x, y) { return 0 } match self.grip(x, y) { Some((_, 0)) => 4, Some((0, _)) => 5, Some(_) => 6, None => if self.hit(x, y).is_some() { 3 } else { 0 } } }
    fn tell(&mut self, k: &str, v: &str) {
        match k { "say" => self.say(v), "saved" | "shown" => { self.id = v.into(); self.dirty = false; self.say(if k == "saved" { "Saved" } else { "It's on your desktop" }) }
            _ => { if k == "when" { let t = v.trim(); if chrono::NaiveDate::parse_from_str(t.get(..10).unwrap_or(""), "%Y-%m-%d").is_err() { return self.say("Write the day like 2027-07-20") } let t = if t.len() < 16 { format!("{} 00:00", &t[..10]) } else { t[..16].to_string() }; self.keep(); return self.set("when", &t) } self.keep(); self.set(k, v) } }
    }
    fn on(&mut self, v: Ev, _e: &Host) -> (bool, Vec<String>) {
        match v {
            Ev::Tick => { self.ticks += 1; let mut d = self.ticks % 4 == 0; if let Some((_, n)) = &mut self.toast { *n -= 1; if *n == 0 { self.toast = None } d = true } return (d, vec![]) }
            Ev::Wheel(x, _, by) => { if x > self.size.0 - RIGHT { self.scroll = (self.scroll + by).clamp(0.0, (self.tall - self.size.1 + TOP).max(0.0)) } return (true, vec![]) }
            Ev::Key(k, ctrl, shift) => {
                let far = if shift { 10.0 } else { 1.0 };
                match (k, ctrl) {
                    (83, true) => return (true, vec!["save:".into()]), (90, true) if !shift => { self.command("undo"); } (89, true) | (90, true) => { self.command("redo"); } (68, true) => { self.command("dup"); } (67, true) => self.copy = self.sel.map(|i| self.doc.blocks[i].clone()), (86, true) => if let Some(mut b) = self.copy.clone() { self.keep(); b.r[0] += 12.0; b.r[1] += 12.0; self.copy = Some(b.clone()); self.doc.blocks.push(b); self.sel = Some(self.doc.blocks.len() - 1) },
                    (46 | 8, _) => { self.command("del"); } (27, _) => self.sel = None, (37..=40, _) if self.sel.is_some() => { self.keep(); let b = &mut self.doc.blocks[self.sel.unwrap()]; match k { 37 => b.r[0] -= far, 38 => b.r[1] -= far, 39 => b.r[0] += far, _ => b.r[1] += far } } _ => return (false, vec![])
                }
                return (true, vec![])
            }
            Ev::Down(x, y, _) | Ev::Twice(x, y) if self.over_canvas(x, y) && self.k.at(x, y).is_none() => {
                self.k.mouse = (x, y); if let Some(s) = self.grip(x, y) { let r = self.doc.blocks[self.sel.unwrap()].r; self.hand = Hand::Size { side: s, from: r, at: self.unit(x, y), kept: false }; return (true, vec![]) }
                let h = self.hit(x, y); if h != self.sel { self.scroll = 0.0 } self.sel = h; if let Some(i) = h { let (a, b) = self.unit(x, y); let r = self.doc.blocks[i].r; self.hand = Hand::Move { dx: a - r[0], dy: b - r[1], kept: false }; if let (Ev::Twice(..), "text" | "button" | "value" | "ring" | "bar") = (v, self.doc.blocks[i].kind.as_str()) { self.hand = Hand::None; let t = self.doc.blocks[i].text.clone(); return (true, vec![format!("ask:text\u{1}Text\u{1}Your words\u{1}{t}\u{1}many")]) } } return (true, vec![])
            }
            Ev::Down(x, y, _) if x < LEFT => { if let Some(k) = self.k.at(x, y).and_then(|s| s.strip_prefix("add:")) { self.hand = Hand::New(k.to_string()); self.k.on(v); return (true, vec![]) } }
            Ev::Drag(x, y) => {
                self.lines.clear(); self.k.mouse = (x, y);
                match std::mem::replace(&mut self.hand, Hand::None) {
                    Hand::Move { dx, dy, kept } => { let Some(i) = self.sel else { return (false, vec![]) }; let (a, b) = self.unit(x, y); let r = self.doc.blocks[i].r; let (mut nx, mut ny) = (a - dx, b - dy); if !kept { if (nx - r[0]).abs() + (ny - r[1]).abs() < 3.0 { self.hand = Hand::Move { dx, dy, kept }; return (false, vec![]) } self.keep() } nx += self.near(&[nx, nx + r[2] / 2.0, nx + r[2]], true); ny += self.near(&[ny, ny + r[3] / 2.0, ny + r[3]], false); self.doc.blocks[i].r[0] = nx.round(); self.doc.blocks[i].r[1] = ny.round(); self.hand = Hand::Move { dx, dy, kept: true }; return (true, vec![]) }
                    Hand::Size { side, from, at, kept } => { let Some(i) = self.sel else { return (false, vec![]) }; if !kept { self.keep() } let (a, b) = self.unit(x, y); let (mut l, mut t, mut r, mut z) = (from[0], from[1], from[0] + from[2], from[1] + from[3]); if side.0 < 0 { l += a - at.0; l += self.near(&[l], true); l = l.min(r - 6.0) } if side.0 > 0 { r += a - at.0; r += self.near(&[r], true); r = r.max(l + 6.0) } if side.1 < 0 { t += b - at.1; t += self.near(&[t], false); t = t.min(z - 6.0) } if side.1 > 0 { z += b - at.1; z += self.near(&[z], false); z = z.max(t + 6.0) } self.doc.blocks[i].r = [l.round(), t.round(), (r - l).round(), (z - t).round()]; self.hand = Hand::Size { side, from, at, kept: true }; return (true, vec![]) }
                    // a block from the list is on its way
                    Hand::New(k) => { if self.over_canvas(x, y) { let (a, b) = self.unit(x, y); self.add(&k, a, b); let (w, h) = (self.doc.blocks.last().unwrap().r[2], self.doc.blocks.last().unwrap().r[3]); self.hand = Hand::Move { dx: w / 2.0, dy: h / 2.0, kept: true } } else { self.hand = Hand::New(k) } return (true, vec![]) }
                    Hand::None => {}
                }
            }
            Ev::Up(..) => { self.lines.clear(); match std::mem::replace(&mut self.hand, Hand::None) { Hand::New(k) => { self.k.on(v); let (w, h) = (self.doc.w, self.doc.h); let n = (self.doc.blocks.len() % 5) as f32 * 8.0; self.add(&k, w / 2.0 + n, h / 2.0 + n); return (true, vec![]) } Hand::None => {} _ => { self.k.on(v); return (true, vec![]) } } }
            _ => {}
        }
        let (d, c) = self.k.on(v); let l = c.map(|c| self.command(&c)).unwrap_or_default(); (d || matches!(v, Ev::Up(..)), l)
    }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.start(e.dark, e.accent); self.size = (w, h); c.rect(0.0, 0.0, w, h, 0.0, &k.side.into());
        // the card on your wallpaper
        let (cw, ch) = (w - LEFT - RIGHT, h - TOP); if let Some(p) = e.wall { c.image(p, LEFT, TOP, cw, ch, 0.0, false, 1.0) } else { c.rect(LEFT, TOP, cw, ch, 0.0, &Brush::across(vec![[60.0, 66.0, 140.0, 1.0], [150.0, 80.0, 150.0, 1.0]], 60.0, LEFT, TOP, cw, ch)) }
        let z = 1.6f32.min((cw - 80.0) / self.doc.w).min((ch - 80.0) / self.doc.h).max(0.1); let (ww, wh) = (self.doc.w * z, self.doc.h * z); self.card = [(LEFT + (cw - ww) / 2.0).round(), (TOP + (ch - wh) / 2.0).round(), z]; let (x0, y0) = (self.card[0], self.card[1]);
        let mut world = e.world.clone(); world.dark = !self.light; let mut q = self.w.take().unwrap_or_else(|| Widget::new(Design::default(), e.net.clone())); q.d = self.doc.clone(); let mut t = Canvas::new(self.doc.w, self.doc.h, c.s * z); q.draw(&mut t, &world); c.shadow(x0, y0, ww, wh, 24.0 * z, 16.0, 0.4); c.px.draw_pixmap((x0 * c.s) as i32, (y0 * c.s) as i32, t.px.as_ref(), &Default::default(), Default::default(), None); self.w = Some(q);
        if let Some(b) = self.hit(k.mouse.0, k.mouse.1).filter(|i| Some(*i) != self.sel && self.over_canvas(k.mouse.0, k.mouse.1)).map(|i| self.doc.blocks[i].r) { c.frame(x0 + b[0] * z, y0 + b[1] * z, b[2] * z, b[3] * z, 4.0, &alpha(WHITE, 0.6).into(), 1.2) }
        if let Some(b) = self.sel.and_then(|i| self.doc.blocks.get(i)) { let r = [x0 + b.r[0] * z, y0 + b.r[1] * z, b.r[2] * z, b.r[3] * z]; let blue: Rgba = [10.0, 132.0, 255.0, 1.0]; c.frame(r[0], r[1], r[2], r[3], 2.0, &blue.into(), 1.6); for sy in 0..3 { for sx in 0..3 { if sx == 1 && sy == 1 || sx == 1 && r[2] < 34.0 || sy == 1 && r[3] < 34.0 { continue } let (gx, gy) = (r[0] + r[2] * sx as f32 / 2.0, r[1] + r[3] * sy as f32 / 2.0); c.circle(gx, gy, 5.0, &WHITE.into()); c.arc(gx, gy, 5.0, 0.0, 360.0, 1.6, &blue.into()) } } }
        for (across, v) in &self.lines { let pink: Brush = [255.0, 45.0, 85.0, 1.0].into(); if *across { c.line((x0 + v * z, y0 - 14.0), (x0 + v * z, y0 + wh + 14.0), &pink, 1.2, false) } else { c.line((x0 - 14.0, y0 + v * z), (x0 + ww + 14.0, y0 + v * z), &pink, 1.2, false) } }
        let r = [w - RIGHT - 42.0, TOP + 12.0, 30.0, 30.0]; let hot = k.spot(r, "light"); c.circle(r[0] + 15.0, r[1] + 15.0, 15.0, &[20.0, 20.0, 24.0, if hot { 0.7 } else { 0.5 }].into()); c.icon(if self.light { "moon" } else { "sun" }, r[0] + 7.5, r[1] + 7.5, 15.0, &WHITE.into());
        if let Some((t, _)) = &self.toast { let tw = text_width(t, 13.0, Face::TextBold) + 32.0; let x = LEFT + (cw - tw) / 2.0; c.rect(x, h - 52.0, tw, 32.0, 16.0, &[24.0, 24.0, 28.0, 0.92].into()); c.text(t, x, h - 52.0, tw, 32.0, Put::new(13.0, Face::TextBold).center().middle(), &WHITE.into()) }
        // the top
        c.rect(18.0, 15.0, 30.0, 30.0, 8.0, &Brush::across(vec![[255.0, 122.0, 74.0, 1.0], [236.0, 52.0, 104.0, 1.0]], 60.0, 18.0, 15.0, 30.0, 30.0)); c.icon("plus", 26.0, 23.0, 14.0, &WHITE.into());
        let mut x = w - 16.0; for (s, kind, cmd) in [("Put on desktop", Pill::Main, "save:show"), ("Save", Pill::Plain, "save:"), ("Share", Pill::Plain, "share"), ("Open", Pill::Plain, "open"), ("New", Pill::Plain, "new")] { x = k.pill(c, s, x, 14.0, kind, cmd) - 8.0 }
        x -= 8.0; x = k.pill(c, "Redo", x, 14.0, Pill::Plain, if self.redo.is_empty() { "" } else { "redo" }) - 8.0; x = k.pill(c, "Undo", x, 14.0, Pill::Plain, if self.undo.is_empty() { "" } else { "undo" });
        k.say(c, &format!("{}{}", self.doc.name, if self.dirty { "  •" } else { "" }), 16.0, Face::TextBold, k.ink, 60.0, 9.0, x - 70.0); k.say(c, "Widget Studio", 11.5, Face::Text, k.sub, 60.0, 32.0, 200.0);
        // the blocks
        k.say(c, "Add a block", 12.5, Face::TextBold, k.sub, 18.0, TOP + 14.0, 160.0); let n = ((h - TOP - 50.0) / BLOCKS.len() as f32).min(40.0); for (i, (id, name, ic)) in BLOCKS.iter().enumerate() { let r = [10.0, TOP + 42.0 + i as f32 * n, LEFT - 20.0, n - 3.0]; if k.spot(r, &format!("add:{id}")) { c.rect(r[0], r[1], r[2], r[3], 9.0, &k.fill.into()) } let m = r[1] + r[3] / 2.0; c.rect(18.0, m - 12.0, 24.0, 24.0, 7.0, &alpha(k.blue, if k.dark { 0.45 } else { 0.16 }).into()); c.icon(ic, 23.5, m - 6.5, 13.0, &if k.dark { WHITE } else { k.blue }.into()); k.say(c, name, 13.5, Face::Text, k.ink, 52.0, m - 9.5, 120.0) }
        // the settings of what you chose
        let r = [w - RIGHT, TOP, RIGHT, h - TOP]; self.scroll = self.scroll.clamp(0.0, (self.tall - r[3]).max(0.0)); let s = self.scroll; let mut y = TOP + 18.0 - s; k.within(Some(r)); part(c, r, |c| self.draw_side(&mut k, c, w - RIGHT + 18.0, RIGHT - 36.0, &mut y, e)); k.within(None); self.tall = y + s - TOP + 12.0; k.bar(c, r, self.tall, s);
        for l in [[0.0, TOP, w, 1.0], [LEFT, TOP, 1.0, h - TOP], [w - RIGHT, TOP, 1.0, h - TOP]] { c.rect(l[0], l[1], l[2], l[3], 0.0, &k.line.into()) }
        self.k = k
    }
}

// ---------- sharing ----------
/// Sharing a widget: who made it and what it is, then to the community, as a code, or as a file.
pub struct Share { k: Kit, d: Design, who: String, what: String, kind: String, typing: u8, note: String, bad: bool, sending: bool, sent: bool }
impl Share {
    pub fn new(d: Design, who: &str) -> Share { Share { k: Kit::default(), who: if d.author.is_empty() { who.into() } else { d.author.clone() }, what: d.about.clone(), kind: if d.category.is_empty() { "Other".into() } else { d.category.clone() }, d, typing: 0, note: String::new(), bad: false, sending: false, sent: false } }
    fn ready(&self) -> Design { let mut d = self.d.clone(); d.strange = false; d.author = self.who.trim().chars().take(40).collect(); d.about = self.what.trim().chars().take(300).collect(); d.category = self.kind.clone(); d.store = Default::default(); d }
}
impl Sheet for Share {
    fn name(&self) -> String { "Share a widget".into() }
    fn size(&self) -> [f32; 4] { [600.0, 560.0, 560.0, 520.0] }
    fn cursor(&self) -> u8 { u8::from(self.k.hand()) }
    fn tell(&mut self, k: &str, v: &str) {
        match k {
            "sent" => { self.sending = false; self.sent = v == "201"; self.bad = !self.sent; self.note = match v { "201" => "Sent. It shows up in the community once it's been checked.", "409" => "This widget was already sent.", "413" => "This widget is too big to publish (300 KB at most).", "429" => "You've sent a lot of widgets today. Try again tomorrow.", "503" => "Too many widgets are waiting to be checked. Try again in a few days.", "400" => "This widget can't be published. Check its name and what it does.", _ => "Couldn't send it. Try again later." }.into() }
            "say" => { self.bad = false; self.note = v.into() } "paste" => { let t = v.replace(['\r', '\n'], " "); if self.typing == 1 { self.who = (self.who.clone() + &t).chars().take(40).collect() } else if self.typing == 2 { self.what = (self.what.clone() + &t).chars().take(300).collect() } } _ => {}
        }
    }
    fn on(&mut self, v: Ev, _e: &Host) -> (bool, Vec<String>) {
        match v {
            Ev::Letter(c) if self.typing > 0 && !c.is_control() => { if self.typing == 1 { if self.who.chars().count() < 40 { self.who.push(c) } } else if self.what.chars().count() < 300 { self.what.push(c) } return (true, vec![]) }
            Ev::Key(8, ..) if self.typing > 0 => { if self.typing == 1 { self.who.pop(); } else { self.what.pop(); } return (true, vec![]) }
            Ev::Key(9, ..) => { self.typing = if self.typing == 1 { 2 } else { 1 }; return (true, vec![]) } Ev::Key(86, true, _) => return (false, vec!["paste".into()]), Ev::Key(27, ..) => return (false, vec!["close".into()]), Ev::Down(..) => self.typing = 0, _ => {}
        }
        let (d, c) = self.k.on(v); let Some(c) = c else { return (d, vec![]) }; let (a, b) = c.split_once(':').unwrap_or((&c, ""));
        match a { "who" => self.typing = 1, "what" => self.typing = 2, "kind" => self.kind = b.into(),
            _ => { self.bad = true; if self.who.trim().is_empty() { self.typing = 1; self.note = "Type your name or a nickname first.".into(); return (true, vec![]) } if self.what.trim().chars().count() < 5 { self.typing = 2; self.note = "Write what it does first.".into(); return (true, vec![]) } self.bad = false; let d = self.ready();
                match a { "send" if !self.sending && !self.sent => { let f = d.write(); if f.len() > 300 * 1024 { self.tell("sent", "413"); return (true, vec![]) } self.sending = true; self.note = "Sending…".into(); return (true, vec![format!("send:{f}")]) } "copy" => { let t = d.share_code(); if t.len() > 200_000 { self.bad = true; self.note = "This widget is too big for a code. Save it as a file instead.".into(); return (true, vec![]) } self.note = "Copied. Now paste it in a chat.".into(); return (true, vec![format!("copy:{t}")]) } "file" => return (true, vec![format!("export:{}", d.write())]), _ => {} } } }
        (true, vec![])
    }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.start(e.dark, e.accent); c.rect(0.0, 0.0, w, h, 0.0, &k.back.into()); let (x, iw) = (24.0, w - 48.0);
        k.say(c, &format!("Share “{}”", self.d.name), 19.0, Face::TextBold, k.ink, x, 18.0, iw); k.say(c, "Your name or nickname", 12.5, Face::TextBold, k.sub, x, 62.0, iw); k.field(c, [x, 86.0, iw, 38.0], &self.who.clone(), "Shown to everyone", self.typing == 1, "who");
        k.say(c, "What it does, in one or two sentences", 12.5, Face::TextBold, k.sub, x, 138.0, iw); k.spot([x, 162.0, iw, 78.0], "what"); c.rect(x, 162.0, iw, 78.0, 10.0, &k.fill.into()); if self.typing == 2 { c.frame(x + 1.0, 163.0, iw - 2.0, 76.0, 9.0, &k.blue.into(), 2.0) } c.text(&if self.what.is_empty() && self.typing != 2 { "Tell people what they get".to_string() } else if self.typing == 2 { format!("{}|", self.what) } else { self.what.clone() }, x + 12.0, 171.0, iw - 24.0, 64.0, Put::new(13.5, Face::Text).wrap(), &if self.what.is_empty() { k.sub } else { k.ink }.into());
        k.say(c, "Kind", 12.5, Face::TextBold, k.sub, x, 254.0, iw); let (mut cx, mut cy) = (x, 278.0); for (n, _) in KINDS { let cw = text_width(n, 12.5, Face::TextBold) + 24.0; if cx + cw > x + iw { cx = x; cy += 34.0 } k.pill_at(c, n, [cx, cy, cw, 28.0], if self.kind == n { Pill::Main } else { Pill::Plain }, &format!("kind:{n}")); cx += cw + 7.0 }
        k.para(c, "Publish sends this widget to the GlassDesk community, where it's checked before others can see it. Its code, its pictures and the name above become public, and you agree to the marketplace terms. To share it privately, use the code or the file.", 12.5, k.sub, x, cy + 44.0, iw);
        if !self.note.is_empty() { k.say(c, &self.note.clone(), 12.5, Face::TextBold, if self.bad { k.red } else { k.tone() }, x, h - 84.0, iw) } let b = k.pill(c, if self.sending { "Sending…" } else if self.sent { "Sent" } else { "Publish" }, x + iw, h - 52.0, Pill::Main, "send"); let b = k.pill(c, "Copy the share code", b - 8.0, h - 52.0, Pill::Plain, "copy"); k.pill(c, "Save as a file…", b - 8.0, h - 52.0, Pill::Plain, "file"); self.k = k
    }
}
