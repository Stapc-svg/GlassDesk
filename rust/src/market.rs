//! The widget marketplace: the checked widgets that come with GlassDesk, and the ones other people made.
use crate::{code::{Design, NoNet, Widget, World}, gfx::*, player::Player, sheet::*};
use serde_json::Value;
use std::{collections::HashMap, io::Read, rc::Rc};
use tiny_skia::Pixmap;

pub const SITE: &str = "https://raw.githubusercontent.com/Stapc-svg/GlassDesk/main/marketplace/";
pub const PEOPLE: &str = "https://glassdesk-community.glassdeskmarketplace.workers.dev/v1/";
pub const TERMS: i32 = 2; // when the terms change, everyone is asked again
#[derive(Default, Clone)]
pub struct Item { pub id: String, pub name: String, pub author: String, pub about: String, pub kind: String, pub sum: String, pub added: String, pub featured: bool, pub checked: bool, pub people: bool, /** it needs this version: it moves, or uses something older ones don't know */ pub live: bool, pub w: f32, pub h: f32, pub design: Option<Rc<(Design, String)>>, pub problem: Option<String>, pub asked: bool }
/// Reads the list of widgets. Anything odd in it is skipped.
pub fn read(t: &str, people: bool) -> Option<Vec<Item>> {
    let v: Value = serde_json::from_str(t.trim_start_matches('\u{feff}')).ok()?; let mut l: Vec<Item> = vec![]; let none = vec![]; let more = v["live"].as_array().filter(|_| !people).unwrap_or(&none);
    // the live ones come first, so they take the place of the older ones with the same name
    for (live, w) in more.iter().map(|w| (true, w)).chain(v["widgets"].as_array()?.iter().map(|w| (false, w))) {
        let s = |k: &str, n: usize| w[k].as_str().unwrap_or("").replace(['\r', '\n'], " ").chars().take(n).collect::<String>(); let n = |k: &str, a: f64, b: f64| w[k].as_f64().unwrap_or(a).clamp(a, b) as f32;
        let mut i = Item { id: s("id", 50), name: s("name", 60), author: s("author", 40), about: s("about", 300), kind: s("category", 20), sum: s("sha256", 64).to_lowercase(), added: s("added", 10), featured: !people && w["featured"] == true, checked: !people || w["verified"] == true, people, live: live || people && w["live"] == true, w: n("w", 80.0, 1200.0), h: n("h", 50.0, 1200.0), ..Default::default() };
        if i.id.is_empty() || !i.id.bytes().all(|b| b.is_ascii_lowercase() || b.is_ascii_digit() || b == b'-') || i.sum.len() != 64 || i.name.is_empty() || l.iter().any(|x| x.id == i.id) { continue }
        if !KINDS.iter().any(|k| k.0 == i.kind) { i.kind = "Other".into() } l.push(i)
    }
    Some(l)
}
/// The files that come with GlassDesk, so the marketplace also works without internet.
pub fn packed(name: &str) -> Option<String> {
    let mut t = String::new(); flate2::read::DeflateDecoder::new(&include_bytes!(concat!(env!("OUT_DIR"), "/market.bin"))[..]).read_to_string(&mut t).ok()?;
    t.split("\u{1}").find_map(|p| p.split_once('\u{2}').filter(|x| x.0 == name).map(|x| x.1.to_string()))
}
pub const NEWER: &str = "This widget needs GlassDesk {0} or newer. Update GlassDesk first, then try again.";
pub fn sum(t: &str) -> String { use sha2::Digest; sha2::Sha256::digest(t.as_bytes()).iter().map(|b| format!("{b:02x}")).collect() }
impl Item {
    pub fn address(&self) -> String { format!("{}{}", if self.people { PEOPLE } else { SITE }, self.file()) }
    pub fn file(&self) -> String { format!("{}/{}.glasswidget", if self.live && !self.people { "live" } else { "widgets" }, self.id) }
    /// Only a file with exactly the right checksum is used.
    pub fn take(&mut self, t: &str) { if sum(t) != self.sum { self.problem = Some("This widget's file isn't the one that was checked, so it wasn't used".into()); return } match Design::parse(t) { Ok(d) if d.newer().is_some() => self.problem = Some(crate::lang::f(NEWER, &d.asks)), Ok(mut d) => { d.store = (self.id.clone(), self.sum.clone()); d.author = self.author.clone(); self.design = Some(Rc::new((d, t.into()))); self.problem = None } Err(e) => self.problem = Some(e) } }
}
#[derive(Default, Clone)]
pub struct Mine { pub id: String, pub store: String, pub sum: String, pub on: bool }
pub struct Market { k: Kit, all: Vec<Item>, page: String, open: Option<String>, find: String, typing: bool, scroll: f32, tall: f32, body: [f32; 4], pics: HashMap<(String, bool, u32), Option<Rc<Pixmap>>>, todo: Vec<(String, bool, f32)>, mine: Vec<Mine>, agreed: bool, ask: Option<String>, toast: Option<(String, u8)>, /** the widget on its own page: you can try it there */ live: Option<(String, Player)>, state: u8, people: u8, started: bool }
impl Market {
    pub fn new(agreed: bool) -> Market {
        let all = packed("index.json").and_then(|t| read(&t, false)).unwrap_or_default();
        Market { k: Kit::default(), all, page: "discover".into(), open: None, find: String::new(), typing: false, scroll: 0.0, tall: 0.0, body: [0.0; 4], pics: HashMap::new(), todo: vec![], mine: vec![], agreed, ask: None, toast: None, live: None, state: 0, people: 0, started: false }
    }
    pub fn show(&mut self, id: &str) { self.open = Some(id.into()); self.scroll = 0.0 }
    fn item(&self, id: &str) -> Option<&Item> { self.all.iter().find(|i| i.id == id) }
    fn have(&self, i: &Item) -> Option<&Mine> { self.mine.iter().find(|m| m.store == i.id) }
    fn word(&self, i: &Item) -> (&'static str, bool) { match self.have(i) { None => ("Add", true), Some(m) if m.sum != i.sum => ("Update", true), Some(m) => (if m.on { "Hide" } else { "Show" }, false) } }
    fn shown(&self) -> Vec<Item> {
        let q = self.find.trim().to_lowercase(); if !q.is_empty() { return self.all.iter().filter(|i| format!("{} {} {} {}", i.name, i.about, i.author, i.kind).to_lowercase().contains(&q)).cloned().collect() }
        self.all.iter().filter(|i| match self.page.as_str() { "people" => i.people, "mine" => self.have(i).is_some(), "all" | "discover" => true, p => p.strip_prefix("c:") == Some(i.kind.as_str()) }).cloned().collect()
    }
    /// The files on the page that aren't here yet.
    fn wants(&mut self) -> Vec<String> {
        let ids: Vec<String> = self.shown().iter().take(60).map(|i| i.id.clone()).collect(); let mut l = vec![];
        for i in self.all.iter_mut().filter(|i| ids.contains(&i.id) && i.design.is_none() && !i.asked) { i.asked = true; if let Some(t) = packed(&i.file()).filter(|t| sum(t) == i.sum) { i.take(&t); continue } if l.len() < 8 { l.push(format!("file:{}:{}:{}", i.id, i.sum, i.address())) } else { i.asked = false } } l
    }
    fn say(&mut self, s: &str) { self.toast = Some((s.into(), 8)) }
    /// The widget on the page can be tried now: nothing lies over it.
    fn tries(&self) -> bool { self.agreed && self.ask.is_none() && self.toast.is_none() && self.open.is_some() && self.live.as_ref().map(|l| &l.0) == self.open.as_ref() }
    fn command(&mut self, s: &str) -> Vec<String> {
        let (k, v) = s.split_once(':').unwrap_or((s, "")); let v = v.to_string();
        match k {
            "agree" => { self.agreed = true; return vec!["agree".into()] } "shut" => return vec!["close".into()],
            "page" => { self.page = v; self.open = None; self.find.clear(); self.typing = false; self.scroll = 0.0 } "find" => self.typing = true, "clear" => { self.find.clear(); self.typing = true }
            "item" => { self.open = Some(v); self.scroll = 0.0 } "back" => { self.open = None; self.scroll = 0.0 } "no" => self.ask = None,
            "get" => { let Some(i) = self.item(&v) else { return vec![] }; if i.design.is_none() { return vec![] } match self.have(i) { Some(m) if m.sum == i.sum => { let (id, on) = (m.id.clone(), m.on); self.say(if on { "Hidden. It's still in your widgets" } else { "It's on your desktop" }); return vec![format!("show:{id}")] } _ => self.ask = Some(v) } }
            "yes" => { let Some(i) = self.ask.take().and_then(|a| self.item(&a).cloned()) else { return vec![] }; let Some(d) = &i.design else { return vec![] }; let old = self.have(&i).map(|m| m.id.clone()).unwrap_or_default(); self.say(if !old.is_empty() { "Updated" } else if d.0.settings.as_array().is_some_and(|l| !l.is_empty()) { "It's on your desktop. Right-click it for its settings" } else { "It's on your desktop" }); return vec![format!("add:{old}:{}", stored(&d.0, &d.1))] }
            "remove" => { self.say("Removed"); return vec![format!("drop:{v}")] }
            "code" => if let Some(d) = self.item(&v).and_then(|i| i.design.clone()) { return vec![format!("edit:{}", d.1)] },
            "report" => return vec![format!("report:{v}")], "sharecode" | "share" | "make" => return vec![k.into()],
            _ => {}
        }
        self.wants()
    }
    fn pic(&mut self, i: &Item, dark: bool, z: f32) -> Option<Rc<Pixmap>> { let key = (i.id.clone(), dark, (z * 64.0) as u32); if let Some(p) = self.pics.get(&key) { return p.clone() } i.design.as_ref()?; if !self.todo.iter().any(|t| t.0 == i.id && t.2 == z) { self.todo.push((i.id.clone(), dark, z)) } None }
}
/// What a widget sees while you try it: made-up data, and nothing of yours.
pub fn trial(e: &Host) -> World { World { still: e.world.still, clock24: e.world.clock24, ..World::sample(e.dark) } }
/// A living version of one of GlassDesk's own widgets, if this version came with one, and if it asks for nothing more than the old one. The file is ready to be kept.
pub fn newer(old: &Design) -> Option<String> {
    let i = read(&packed("index.json")?, false)?.into_iter().find(|i| i.live && i.id == old.store.0 && i.sum != old.store.1 && i.author == old.author)?; let t = packed(&i.file()).filter(|t| sum(t) == i.sum)?; let mut d = Design::parse(&t).ok()?;
    if d.sites.iter().any(|s| !old.sites.contains(s)) || d.uses.iter().any(|u| !old.uses.contains(u)) || (d.w, d.h) != (old.w, old.h) { return None } d.store = (i.id, i.sum); Some(stored(&d, &t))
}
/// The widget's file, with a note of where it came from.
pub fn stored(d: &Design, t: &str) -> String { let mut o = String::new(); for (n, l) in t.lines().enumerate() { o.push_str(l.trim_end_matches('\r')); o.push_str("\r\n"); if n == 0 { o.push_str(&format!("Store={}\r\nStoreHash={}\r\n", d.store.0, d.store.1)) } } o }
const PAIRS: [[&str; 2]; 6] = [["#5E5CE6", "#BF5AF2"], ["#FF7A4A", "#EC3468"], ["#0A84FF", "#64D2FF"], ["#1FA97C", "#8FD14F"], ["#3A3F5C", "#7A86B8"], ["#F7A531", "#F26B5E"]];
fn seed(s: &str) -> usize { s.bytes().fold(7usize, |h, b| h.wrapping_mul(31).wrapping_add(b as usize)) }
fn scene(c: &mut Canvas, r: [f32; 4], n: usize) { let p = PAIRS[n % 6]; c.rect(r[0], r[1], r[2], r[3], 18.0, &Brush::across(vec![hex(p[0]).unwrap(), hex(p[1]).unwrap()], 50.0, r[0], r[1], r[2], r[3])) }

impl Sheet for Market {
    fn name(&self) -> String { "GlassDesk marketplace".into() }
    fn size(&self) -> [f32; 4] { [1120.0, 760.0, 780.0, 520.0] }
    fn every(&self) -> u32 { 250 }
    fn cursor(&self) -> u8 { let (x, y) = self.k.mouse; u8::from(self.k.hand() || self.tries() && self.live.as_ref().is_some_and(|l| l.1.hand(x, y))) }
    fn wants(&self) -> Option<f32> { self.live.as_ref().filter(|_| self.tries())?.1.wants() }
    fn step(&mut self) -> Option<[f32; 4]> { if !self.tries() { return None } let p = &mut self.live.as_mut()?.1; p.step().then_some(p.area) }
    fn part(&mut self, c: &mut Canvas, e: &Host) { if let Some((id, p)) = &mut self.live { let n = seed(id); let r = p.stage; p.paint(c, &trial(e), &|c| scene(c, r, n)) } }
    fn tell(&mut self, k: &str, v: &str, _e: &Host) {
        match k.split_once(':').unwrap_or((k, "")) {
            ("mine", _) => { let j: Value = serde_json::from_str(v).unwrap_or(Value::Null); self.mine = j.as_array().map(|l| l.iter().map(|m| { let s = |k: &str| m[k].as_str().unwrap_or("").to_string(); Mine { id: s("id"), store: s("store"), sum: s("sum"), on: m["on"] == true } }).collect()).unwrap_or_default() }
            ("list", "site") => { self.state = if v.is_empty() { 2 } else { 1 }; if let Some(mut l) = read(v, false) {
                // a list from before the live widgets: the ones that came with this version stay
                if !l.iter().any(|i| i.live) { let mut own = packed("index.json").and_then(|t| read(&t, false)).unwrap_or_default(); own.retain(|i| i.live); l.retain(|i| !own.iter().any(|o| o.id == i.id)); own.append(&mut l); l = own }
                let old = std::mem::take(&mut self.all); self.all = l.into_iter().map(|mut i| { if let Some(o) = old.iter().find(|o| o.id == i.id && o.sum == i.sum) { i.design = o.design.clone(); i.asked = o.asked } i }).chain(old.iter().filter(|o| o.people).cloned()).collect() } }
            ("list", "people") => { self.people = if v.is_empty() { 2 } else { 1 }; if let Some(l) = read(v, true) { self.all.retain(|i| !i.people); let have: Vec<String> = self.all.iter().map(|i| i.id.clone()).collect(); self.all.extend(l.into_iter().filter(|i| !have.contains(&i.id))) } }
            ("file", id) => if let Some(i) = self.all.iter_mut().find(|i| i.id == id) { if v.is_empty() { i.problem = Some("Can't be loaded right now".into()); } else { i.take(v) } },
            ("say", _) => self.say(v), ("open", _) => self.show(v), _ => {}
        }
    }
    fn on(&mut self, v: Ev, e: &Host) -> (bool, Vec<String>) {
        // the widget on its page gets the mouse first. It can't do anything here but make a sound
        if self.tries() { let free = match v { Ev::Down(x, y, _) | Ev::Twice(x, y) => self.k.at(x, y).is_none(), _ => true }; if let Some((_, p)) = self.live.as_mut().filter(|_| free) { let mine = p.on(v, &trial(e)); let l: Vec<String> = p.acts().into_iter().filter(|a| a.0 == "sound").map(|a| format!("try:sound|{}", a.1)).collect(); if mine { return (false, l) } } }
        match v {
            Ev::Tick => {
                if self.tries() { let w = trial(e); if let Some((_, p)) = &mut self.live { if p.last.elapsed().as_secs_f32() > p.w.d.refresh.clamp(1.0, 60.0) { p.run(&w) } } }
                let mut l = if self.started { vec![] } else { self.started = true; vec![format!("list:site:{SITE}index.json"), format!("list:people:{PEOPLE}index.json")] }; l.extend(self.wants());
                let mut d = false; if let Some((_, n)) = &mut self.toast { *n -= 1; if *n == 0 { self.toast = None } d = true }
                // a few pictures at a time, so the window never stops
                for (id, dark, z) in self.todo.drain(..self.todo.len().min(4)).collect::<Vec<_>>() { if let Some(i) = self.all.iter().find(|i| i.id == id) { let p = i.design.as_ref().map(|x| { let w = World::sample(dark); let mut q = Widget::new(x.0.clone(), Rc::new(NoNet)); q.run(&w, None); let mut c = Canvas::new(x.0.w, x.0.h, z); q.draw(&mut c, &w); Rc::new(c.px) }); self.pics.insert((id, dark, (z * 64.0) as u32), p); d = true } }
                if self.pics.len() > 160 { self.pics.clear() } return (d || !l.is_empty(), l)
            }
            Ev::Wheel(x, y, by) => { if self.agreed && self.ask.is_none() && x > self.body[0] && y > 0.0 { self.scroll = (self.scroll + by).clamp(0.0, (self.tall - self.body[3]).max(0.0)) } return (true, vec![]) }
            Ev::Letter(c) if self.agreed && self.ask.is_none() && !c.is_control() && (self.typing || c != ' ') => { self.typing = true; if self.find.chars().count() < 40 { self.find.push(c) } self.open = None; self.scroll = 0.0; let l = self.wants(); return (true, l) }
            Ev::Key(8, ..) if self.typing => { self.find.pop(); self.scroll = 0.0; return (true, vec![]) }
            Ev::Key(27, ..) => { if self.ask.take().is_some() {} else if self.open.take().is_some() || !self.find.is_empty() { self.find.clear() } else { return (true, vec!["close".into()]) } return (true, vec![]) }
            Ev::Down(..) => self.typing = false,
            _ => {}
        }
        let _ = e; let (d, c) = self.k.on(v); let l = c.map(|c| self.command(&c)).unwrap_or_default(); (d || matches!(v, Ev::Up(..)), l)
    }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.page(c, w, h, e);
        let side = 226.0; e.look.pane(c, [8.0, 8.0, side - 14.0, h - 16.0], 16.0, true);
        k.say(c, "Marketplace", 20.0, Face::DisplayBold, k.ink, 20.0, 18.0, 190.0);
        k.field(c, [14.0, 58.0, side - 28.0, 34.0], &self.find.clone(), "Search widgets", self.typing, "find"); if !self.find.is_empty() { k.spot([side - 44.0, 58.0, 30.0, 34.0], "clear"); c.icon("x", side - 36.0, 69.0, 12.0, &k.sub.into()) ; }
        let mut y = 108.0; let page = if self.find.is_empty() { self.page.clone() } else { String::new() };
        let nav = |k: &mut Kit, c: &mut Canvas, y: &mut f32, id: &str, ic: &str, name: &str| { let r = [12.0, *y, side - 24.0, 32.0]; let hot = k.spot(r, &format!("page:{id}")); let on = page == id; if on { c.rect(r[0], r[1], r[2], r[3], 9.0, &k.blue.into()) } else if hot { c.rect(r[0], r[1], r[2], r[3], 9.0, &k.fill.into()) } let i = if on { k.on_blue } else { k.ink }; c.icon(ic, 22.0, *y + 8.0, 16.0, &if on { i } else { k.tone() }.into()); k.say(c, name, 13.5, Face::Text, i, 48.0, *y + 6.5, side - 70.0); *y += 34.0 };
        for (id, ic, n) in [("discover", "star", "Discover"), ("all", "list", "All widgets"), ("people", "person", "Community"), ("mine", "down", "Added")] { nav(&mut k, c, &mut y, id, ic, n) }
        y += 12.0; k.say(c, "Kinds", 11.5, Face::TextBold, k.sub, 20.0, y, 100.0); y += 22.0;
        for (n, ic) in KINDS { if self.all.iter().any(|i| i.kind == n) && y < h - 130.0 { nav(&mut k, c, &mut y, &format!("c:{n}"), ic, n) } }
        for (i, (t, cmd)) in [("Add a share code…", "sharecode"), ("Make your own…", "make"), ("Share a widget…", "share")].iter().enumerate() { k.link(c, t, 20.0, h - 108.0 + 24.0 * i as f32, cmd); }
        let note = match (self.state, self.people) { (0, _) | (_, 0) => "Looking for new widgets…".to_string(), (2, 2) => "Offline".into(), _ => crate::lang::f("{0} widgets", self.all.len()) }; k.say(c, &note, 11.5, Face::Text, k.sub, 20.0, h - 30.0, 180.0);
        // the page
        self.body = [side, 0.0, w - side, h]; self.scroll = self.scroll.clamp(0.0, (self.tall - h).max(0.0)); let over = !self.agreed || self.ask.is_some(); let (x, bw) = (side + 28.0, w - side - 56.0); let mut yy = 24.0 - self.scroll; let top = yy;
        k.within(Some(if over { [0.0; 4] } else { self.body })); if over { k.spots.clear() }
        part(c, self.body, |c| {
            if let Some(i) = self.open.clone().and_then(|o| self.item(&o).cloned()) { self.detail(&mut k, c, &i, x, &mut yy, bw, e); return }
            let find = self.find.trim().to_string(); let head = if !find.is_empty() { crate::lang::f("Results for “{0}”", &find) } else { match self.page.as_str() { "discover" => "Discover".into(), "people" => "Community".into(), "mine" => "Added".into(), "all" => "All widgets".into(), p => p[2.min(p.len())..].to_string() } };
            k.say(c, &head, 26.0, Face::DisplayBold, k.ink, x, yy, bw); yy += 52.0;
            if page == "discover" {
                let f: Vec<Item> = self.all.iter().filter(|i| i.featured).take(2).cloned().collect(); let cw = (bw - 20.0) / 2.0;
                for (n, i) in f.iter().enumerate() { self.hero(&mut k, c, i, [x + n as f32 * (cw + 20.0), yy, cw, 268.0], n * 2, e) } if !f.is_empty() { yy += 292.0 }
                k.say(c, "More widgets", 19.0, Face::TextBold, k.ink, x, yy, bw); yy += 38.0; let l: Vec<Item> = self.all.iter().filter(|i| !i.people && !f.iter().any(|q| q.id == i.id)).cloned().collect(); self.grid(&mut k, c, &l, x, &mut yy, bw, h, e);
                let p: Vec<Item> = self.all.iter().filter(|i| i.people).take(6).cloned().collect(); if !p.is_empty() { yy += 14.0; k.say(c, "From the community", 19.0, Face::TextBold, k.ink, x, yy, bw); yy += 38.0; self.grid(&mut k, c, &p, x, &mut yy, bw, h, e) }
            } else {
                let l = self.shown(); if l.is_empty() { let t = match self.page.as_str() { _ if !find.is_empty() => "Nothing found", "people" => ["Looking for new widgets…", "No community widgets yet. Publish the first one!", "Can't be loaded right now"][self.people as usize], "mine" => "Widgets you add show up here", _ => "Nothing found" }; c.text(t, x, yy + 90.0, bw, 24.0, Put::new(15.0, Face::TextBold).center(), &k.sub.into()); yy += 200.0 } else { self.grid(&mut k, c, &l, x, &mut yy, bw, h, e) }
            }
        });
        k.within(None); self.tall = yy - top + 48.0; k.bar(c, self.body, self.tall, self.scroll);
        if let Some((t, _)) = &self.toast { let tw = text_width(t, 13.0, Face::TextBold) + 36.0; let x = side + (w - side - tw) / 2.0; c.rect(x, h - 56.0, tw, 34.0, 17.0, &[30.0, 32.0, 42.0, 0.96].into()); c.text(t, x, h - 56.0, tw, 34.0, Put::new(13.0, Face::TextBold).center().middle(), &WHITE.into()) }
        if over { c.rect(0.0, 0.0, w, h, 0.0, &[0.0, 0.0, 0.0, 0.5].into()); if !self.agreed { terms(&mut k, c, w, h) } else if let Some(i) = self.ask.clone().and_then(|a| self.item(&a).cloned()) { self.question(&mut k, c, &i, w, h) } }
        self.k = k
    }
}
fn sheet(k: &Kit, c: &mut Canvas, w: f32, h: f32, sw: f32, sh: f32) -> [f32; 4] { let (sw, sh) = (sw.min(w - 24.0), sh.min(h - 16.0)); let r = [(w - sw) / 2.0, (h - sh) / 2.0, sw, sh]; c.shadow(r[0], r[1], sw, sh, 20.0, 26.0, 0.5); c.rect(r[0], r[1], sw, sh, 20.0, &k.back.into()); c.frame(r[0] + 0.5, r[1] + 0.5, sw - 1.0, sh - 1.0, 19.5, &k.line.into(), 1.0); r }
fn terms(k: &mut Kit, c: &mut Canvas, w: f32, h: f32) {
    const T: [(&str, &str); 7] = [("star", "Widgets come as they are. There's no promise that they work, or that what they show is right."), ("check", "You choose what you add. Look at what a widget can do first, and only add it if you trust it."), ("globe", "Some widgets get data from other websites. Those websites see your IP address and have their own rules."),
        ("chart", "Don't rely on a widget for decisions about money, health or safety."), ("heart", "Only share what you made or may share. Nothing harmful, hateful or stolen."), ("up", "If you publish a widget, its code, its pictures and the name you type become public. It's checked before others see it."), ("down", "Widgets can be changed or taken out of the marketplace at any time.")];
    let r = sheet(k, c, w, h, 640.0, 520.0); let (x, iw) = (r[0] + 32.0, r[2] - 64.0); let mut y = r[1] + 26.0;
    k.say(c, "Marketplace terms of service", 24.0, Face::DisplayBold, k.ink, x, y, iw); y += 40.0; k.say(c, "Please read this before you use the marketplace.", 14.0, Face::Text, k.sub, x, y, iw); y += 38.0;
    for (ic, t) in T { c.circle(x + 14.0, y + 13.0, 14.0, &alpha(k.blue, 0.22).into()); c.icon(ic, x + 6.5, y + 5.5, 15.0, &k.tone().into()); let n = k.para(c, t, 14.0, k.ink, x + 42.0, y + 3.0, iw - 42.0); y += n.max(28.0) + 16.0 }
    let by = r[1] + r[3] - 50.0; let bx = k.pill(c, "Agree and continue", x + iw, by, Pill::Main, "agree"); k.pill(c, "Not now", bx - 8.0, by, Pill::Plain, "shut");
}
impl Market {
    fn question(&mut self, k: &mut Kit, c: &mut Canvas, i: &Item, w: f32, h: f32) {
        let Some(d) = &i.design else { return }; let l = d.0.rights(); let up = self.have(i).is_some(); let r = sheet(k, c, w, h, 460.0, 268.0 + l.len() as f32 * 32.0); let (x, iw) = (r[0] + 26.0, r[2] - 52.0); let mut y = r[1] + 24.0;
        scene(c, [x, y, 44.0, 44.0], seed(&i.id)); c.icon(KINDS.iter().find(|q| q.0 == i.kind).map_or("widgets", |q| q.1), x + 11.0, y + 11.0, 22.0, &WHITE.into());
        k.say(c, &crate::lang::f(if up { "Update “{0}”?" } else { "Add “{0}”?" }, &i.name), 19.0, Face::TextBold, k.ink, x + 58.0, y - 1.0, iw - 58.0); k.say(c, &crate::lang::f("by {0}", &i.author), 13.0, Face::Text, k.sub, x + 58.0, y + 25.0, iw - 58.0); y += 62.0;
        k.para(c, "Widgets can contain mistakes or show wrong information. Only add this one if you trust who made it.", 14.0, k.ink, x, y, iw); y += 52.0; k.say(c, "What it can do", 13.0, Face::TextBold, k.sub, x, y, iw); y += 26.0;
        for (ic, t) in &l { c.icon(ic, x + 2.0, y + 2.0, 16.0, &k.tone().into()); k.say(c, t, 14.0, Face::Text, k.ink, x + 30.0, y, iw - 30.0); y += 32.0 }
        let by = r[1] + r[3] - 52.0; let bx = k.pill(c, if up { "Update" } else { "Add widget" }, x + iw, by, Pill::Main, "yes"); k.pill(c, "Cancel", bx - 8.0, by, Pill::Plain, "no");
    }
    fn stand(&mut self, c: &mut Canvas, i: &Item, r: [f32; 4], most: f32, e: &Host) {
        let z = (most.min((r[2] - 36.0) / i.w).min((r[3] - 32.0) / i.h) * c.s * 32.0).round() / 32.0;
        if let Some(p) = self.pic(i, e.dark, z) { let (pw, ph) = (p.width() as f32 / c.s, p.height() as f32 / c.s); let (x, y) = (r[0] + (r[2] - pw) / 2.0, r[1] + (r[3] - ph) / 2.0); c.px.draw_pixmap(((x + c.ox) * c.s).round() as i32, ((y + c.oy) * c.s).round() as i32, (*p).as_ref(), &Default::default(), Default::default(), None) }
        else { c.text(i.problem.as_deref().unwrap_or("Loading…"), r[0] + 10.0, r[1], r[2] - 20.0, r[3], Put::new(12.5, Face::Text).center().middle(), &[255.0, 255.0, 255.0, 0.9].into()) }
    }
    fn hero(&mut self, k: &mut Kit, c: &mut Canvas, i: &Item, r: [f32; 4], n: usize, e: &Host) {
        k.spot(r, &format!("item:{}", i.id)); scene(c, r, n); self.stand(c, i, [r[0], r[1] + 8.0, r[2], r[3] - 76.0], 1.0, e); let fy = r[1] + r[3] - 66.0;
        let mut t = Canvas::new(r[2], r[3], c.s); t.rect(0.0, 0.0, r[2], r[3], 18.0, &[0.0, 0.0, 0.0, 0.26].into()); let cut = (66.0 * c.s) as u32; let from = t.px.height() - cut; if let Some(q) = t.px.clone_rect(tiny_skia::IntRect::from_xywh(0, from as i32, t.px.width(), cut).unwrap()) { c.px.draw_pixmap(((r[0] + c.ox) * c.s).round() as i32, ((r[1] + c.oy) * c.s).round() as i32 + from as i32, q.as_ref(), &Default::default(), Default::default(), None) }
        let (t, _) = self.word(i); let bw = Kit::pill_wide(t); let tw = r[2] - bw - 50.0; if i.live { live(c, r[0] + r[2] - 14.0, r[1] + 13.0) }
        k.say(c, &i.name, 16.0, Face::TextBold, WHITE, r[0] + 18.0, fy + 10.0, tw); k.say(c, &i.about, 12.5, Face::Text, [255.0, 255.0, 255.0, 0.88], r[0] + 18.0, fy + 34.0, tw);
        let b = [r[0] + r[2] - bw - 18.0, fy + 17.0, bw, 32.0]; k.spot(b, &format!("get:{}", i.id)); c.rect(b[0], b[1], b[2], b[3], 16.0, &WHITE.into()); c.text(t, b[0], b[1], b[2], b[3], Put::new(13.0, Face::TextBold).center().middle(), &[20.0, 20.0, 24.0, 1.0].into())
    }
    #[allow(clippy::too_many_arguments)]
    fn grid(&mut self, k: &mut Kit, c: &mut Canvas, l: &[Item], x: f32, y: &mut f32, w: f32, bottom: f32, e: &Host) {
        let n = (((w + 20.0) / 250.0) as usize).max(2); let cw = (w - 20.0 * (n as f32 - 1.0)) / n as f32; let (ph, ch) = (cw * 0.66, cw * 0.66 + 62.0);
        for (m, i) in l.iter().enumerate() {
            let r = [x + (m % n) as f32 * (cw + 20.0), *y + (m / n) as f32 * (ch + 10.0), cw, ch]; if r[1] + ch < 0.0 || r[1] > bottom { continue }
            let p = [r[0], r[1], cw, ph]; let hot = k.spot(r, &format!("item:{}", i.id)); scene(c, p, seed(&i.id)); if hot { c.rect(p[0], p[1], p[2], p[3], 18.0, &[255.0, 255.0, 255.0, 0.09].into()) } self.stand(c, i, p, 0.8, e);
            let (t, main) = self.word(i); let bw = text_width(t, 12.5, Face::TextBold) + 24.0; let b = [r[0] + cw - bw, r[1] + ph + 12.0, bw, 28.0]; let hot = k.spot(b, &format!("get:{}", i.id)); c.rect(b[0], b[1], b[2], b[3], 14.0, &if hot { alpha(k.ink, 0.22) } else { k.fill }.into()); c.text(t, b[0], b[1], b[2], b[3], Put::new(12.5, Face::TextBold).center().middle(), &if main { k.tone() } else { k.sub }.into());
            if i.live { live(c, p[0] + p[2] - 12.0, p[1] + 11.0) }
            k.say(c, &i.name, 14.0, Face::TextBold, k.ink, r[0] + 2.0, r[1] + ph + 9.0, cw - bw - 10.0); let by = crate::lang::f("by {0}", &i.author); k.say(c, &by, 12.0, Face::Text, k.sub, r[0] + 2.0, r[1] + ph + 29.0, cw - bw - 26.0); if i.checked { sign(c, r[0] + 7.0 + text_width(&by, 12.0, Face::Text).min(cw - bw - 26.0), r[1] + ph + 31.0, 13.0) }
        }
        *y += l.len().div_ceil(n) as f32 * (ch + 10.0)
    }
    #[allow(clippy::too_many_arguments)]
    fn detail(&mut self, k: &mut Kit, c: &mut Canvas, i: &Item, x: f32, y: &mut f32, w: f32, e: &Host) {
        if let Some(p) = crate::code::curve(&[(x + 7.0, *y + 5.0), (x + 1.0, *y + 11.0), (x + 7.0, *y + 17.0)], false, false) { c.stroke(&p, &k.tone().into(), 2.0, false) } k.link(c, "Back", x + 16.0, *y + 1.0, "back"); *y += 38.0;
        let ph = (w * 0.44).clamp(240.0, 380.0); let r = [x, *y, w, ph]; let n = seed(&i.id); scene(c, r, n);
        match &i.design {
            Some(d) => {
                let world = trial(e); if self.live.as_ref().is_none_or(|l| l.0 != i.id || l.1.w.d.store.1 != d.0.store.1) { let mut p = Player::new(d.0.clone(), Rc::new(NoNet)); p.run(&world); self.live = Some((i.id.clone(), p)) }
                if let Some((_, p)) = &mut self.live { p.place(r, 1.3, (44.0, 40.0)); p.tight(); let [a, b, ww, hh] = p.area; c.shadow(a, b, ww, hh, 24.0 * p.at[2], 14.0, 0.32); p.paint(c, &world, &|c| scene(c, r, n)) }
            }
            None => self.stand(c, i, r, 1.25, e),
        } *y += ph + 10.0; if i.design.is_some() { c.text(crate::lang::t("You can try it right here, before you add it"), x, *y, w, 18.0, Put::new(12.0, Face::Text).center().middle(), &k.sub.into()); *y += 22.0 } *y += 10.0;
        let (t, main) = self.word(i); let mut right = x + w; if i.design.is_some() { right = k.pill(c, if t == "Add" { "Add to desktop" } else { t }, right, *y + 4.0, if main { Pill::Main } else { Pill::Plain }, &format!("get:{}", i.id)) - 8.0 } if let Some(m) = self.have(i) { let id = m.id.clone(); right = k.pill(c, "Remove", right, *y + 4.0, Pill::Plain, &format!("remove:{id}")) }
        k.say(c, &i.name, 26.0, Face::DisplayBold, k.ink, x, *y, right - x - 10.0); let by = crate::lang::f("by {0}", &i.author); k.say(c, &by, 13.0, Face::Text, k.sub, x, *y + 37.0, 300.0); let tw = text_width(&by, 13.0, Face::Text).min(300.0); if i.checked { sign(c, x + tw + 5.0, *y + 40.0, 14.0) } k.say(c, &format!("·   {}", crate::lang::t(&i.kind)), 13.0, Face::Text, k.sub, x + tw + if i.checked { 28.0 } else { 10.0 }, *y + 37.0, 200.0); *y += 70.0;
        *y += k.para(c, &i.about, 14.5, k.ink, x, *y, w.min(640.0)) + 20.0;
        if let Some(d) = &i.design {
            k.say(c, "What it can do", 16.0, Face::TextBold, k.ink, x, *y, w); *y += 32.0; let l = d.0.rights(); c.rect(x, *y, w, l.len() as f32 * 40.0, 14.0, &k.side.into());
            for (n, (ic, t)) in l.iter().enumerate() { if n > 0 { c.rect(x + 46.0, *y, w - 62.0, 1.0, 0.0, &k.line.into()) } c.icon(ic, x + 16.0, *y + 12.0, 16.0, &k.tone().into()); k.say(c, t, 14.0, Face::Text, k.ink, x + 46.0, *y + 10.0, w - 60.0); *y += 40.0 } *y += 16.0;
            k.say(c, &format!("{:.0} × {:.0}{}", i.w, i.h, if i.added.is_empty() { String::new() } else { format!("   ·   {}", crate::lang::f("added {0}", &i.added)) }), 12.0, Face::Text, k.sub, x, *y, 260.0); if !d.0.code.is_empty() { k.link(c, "See the code", x + 270.0, *y - 1.0, &format!("code:{}", i.id)); } if i.people { let t = "Report this widget"; let tw = text_width(t, 13.0, Face::TextBold); k.link(c, t, x + w - tw, *y - 1.0, &format!("report:{}", i.id)); } *y += 30.0
        } else if let Some(p) = &i.problem { k.say(c, p, 13.0, Face::Text, k.sub, x, *y, w); *y += 30.0 }
    }
}
/// A small sign on the picture of a widget that moves and reacts. `x`: its right edge.
fn live(c: &mut Canvas, x: f32, y: f32) { let t = crate::lang::t("Live"); let w = text_width(t, 11.0, Face::TextBold) + 24.0; c.rect(x - w, y, w, 19.0, 9.5, &[0.0, 0.0, 0.0, 0.38].into()); c.circle(x - w + 10.0, y + 9.5, 3.0, &[52.0, 220.0, 110.0, 1.0].into()); c.text(t, x - w + 17.0, y, w - 20.0, 19.0, Put::new(11.0, Face::TextBold).middle(), &WHITE.into()) }
/// The sign of an account that was checked: a small blue star with a tick.
pub fn sign(c: &mut Canvas, x: f32, y: f32, d: f32) {
    let (r, mut p) = (d / 2.0, tiny_skia::PathBuilder::new()); let n = 12; for i in 0..n * 2 { let a = std::f32::consts::PI * i as f32 / n as f32; let q = if i % 2 == 0 { r } else { r * 0.84 }; let (px, py) = (x + r + q * a.sin(), y + r - q * a.cos()); if i == 0 { p.move_to(px, py) } else { p.line_to(px, py) } } p.close();
    if let Some(p) = p.finish() { c.fill(&p, &[10.0, 132.0, 255.0, 1.0].into()) } if let Some(p) = crate::code::curve(&[(x + d * 0.29, y + d * 0.52), (x + d * 0.44, y + d * 0.67), (x + d * 0.72, y + d * 0.36)], false, false) { c.stroke(&p, &WHITE.into(), d * 0.12, false) }
}
