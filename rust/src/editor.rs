//! The code editor: write a widget on the left and play with it on the right. Below it: every function, examples, what print() said, and what the widget remembers.
use crate::{code::Design, edit::*, gfx::*, options, player::Player, sheet::*};
use serde_json::{json, Value};
pub use crate::help::{hints, STARTS};
use crate::help::DOCS;

const HEAD: f32 = 60.0; const FOOT: f32 = 38.0;
const TABS: [&str; 4] = ["Functions", "Examples", "Output", "Settings"];
/// Where the letters you type go.
#[derive(Clone, Copy, PartialEq)]
enum To { None, Code, Find, With, Help }

pub struct Editor {
    k: Kit, pub box_: Edit, pub doc: Design, /** its file name; empty: a new one */ pub id: String, run: Option<Player>, wrong: Option<(String, usize)>, seen: u32, quiet: u8, saved: String, light: bool, to: To, down: u8, toast: Option<(String, u8)>,
    tab: usize, scroll: [f32; 4], tall: f32, view: [f32; 4], docs: [f32; 4], ticks: u32, /** the bar to look for something */ bar: bool, with: String, count: (usize, usize), /** what's looked for in the functions */ help: String, kept: Value, held: Option<String>, new: bool, /** it came back after GlassDesk closed, and was never saved */ loose: bool,
}
impl Editor {
    pub fn new(doc: Design, id: &str) -> Editor {
        let code = doc.code.clone();
        Editor { k: Kit::default(), box_: Edit::new(&code), saved: if id.is_empty() { String::new() } else { code }, doc, id: id.into(), run: None, wrong: None, seen: u32::MAX, quiet: 0, light: false, to: To::Code, down: 0, toast: None, tab: 0, scroll: [0.0; 4], tall: 0.0, view: [0.0; 4], docs: [0.0; 4], ticks: 0, bar: false, with: String::new(), count: (0, 0), help: String::new(), kept: json!({}), held: None, new: false, loose: false }
    }
    pub fn fresh(start: &str) -> Editor { let s = STARTS.iter().find(|s| s.0 == start).unwrap_or(&STARTS[0]); Editor::new(Design { name: "My widget".into(), code: s.3.replace('\r', ""), w: 360.0, h: 170.0, refresh: 60.0, ..Default::default() }, "") }
    /// Shows one of the four parts under the widget. For pictures and tests.
    pub fn show(&mut self, tab: usize) { self.tab = tab.min(3) }
    /// What wasn't saved when GlassDesk closed.
    pub fn back(doc: Design, id: &str) -> Editor { let mut e = Editor::new(doc, id); e.loose = true; e.toast = Some((BACK.into(), 30)); e }
    fn dirty(&self) -> bool { if self.loose { true } else if self.id.is_empty() { self.box_.changed() } else { self.box_.text() != self.saved } }
    fn world(&self, e: &Host) -> crate::code::World { let mut w = e.world.clone(); w.dark = !self.light; w }
    /// Reads the code. If it's fine it runs; if not, the last good one goes on and the mistake is explained.
    fn check(&mut self, e: &Host) {
        self.seen = self.box_.turn; let code = self.box_.text();
        match Design::inspect(&code) {
            Ok(d) => {
                let old = std::mem::take(&mut self.doc); self.doc = Design { name: if d.name.is_empty() { old.name } else { d.name.clone() }, about: if d.about.is_empty() { old.about } else { d.about.clone() }, author: if d.author.is_empty() { old.author } else { d.author.clone() }, category: if d.category.is_empty() { old.category } else { d.category.clone() }, store: old.store, ..d };
                // it starts again with what it remembered
                let mut p = Player::new(self.doc.clone(), e.net.clone()); if let Some(q) = self.run.take() { p.w.store = q.w.store; p.said = q.said; p.cost = q.cost } options::keep(&p.w.store, &self.kept); self.run = Some(p); self.step(e)
            }
            Err(m) => self.wrong = Some(line_of(m)),
        }
        self.box_.bad = self.wrong.as_ref().map_or(0, |w| w.1);
    }
    fn step(&mut self, e: &Host) { let w = self.world(e); if let Some(r) = &mut self.run { r.run(&w) } self.look() }
    /// Did the last run go wrong?
    fn look(&mut self) { if let Some(r) = &self.run { self.wrong = r.w.error.clone().map(line_of); self.box_.bad = self.wrong.as_ref().map_or(0, |w| w.1) } }
    fn say(&mut self, s: &str) { self.toast = Some((s.into(), 5)) }
    fn settle(&mut self, e: &Host) { if let Some(r) = &mut self.run { options::keep(&r.w.store, &self.kept) } self.step(e) }
    fn search(&mut self, back: bool, stay: bool) { self.count = self.box_.next(back, stay) }
    fn command(&mut self, s: &str, e: &Host) -> Vec<String> {
        if options::change(&self.doc.settings, &mut self.kept, s) { self.settle(e); return vec![] }
        match s.split_once(':').unwrap_or((s, "")) {
            ("new", _) => return vec!["menu:start".into()], ("open", _) => return vec!["menu:mine".into()], ("share", _) => return vec!["menu:share".into()],
            ("save", w) => { self.check(e); if self.wrong.is_some() && self.box_.bad > 0 { self.say("Fix the mistake first, then save"); return vec![] } return vec![format!("save:{w}")] }
            ("light", _) => { self.light = !self.light; self.step(e) }
            ("again", _) => { if let Some(r) = &mut self.run { r.said.clear() } self.check(e); self.say("Started again") }
            ("line", _) => if let Some((_, l)) = self.wrong { self.box_.go(l); self.to = To::Code },
            ("doc", n) => if let Some(d) = n.parse::<usize>().ok().and_then(|n| DOCS.get(n)) { self.box_.snippet(d.3); self.to = To::Code },
            ("tab", n) => { self.tab = n.parse().unwrap_or(0); self.new = false } ("help", _) => self.to = To::Help, ("nohelp", _) => { self.help.clear(); self.to = To::Help }
            ("find", _) => { self.bar = true; self.to = To::Find; let t = self.box_.picked(); if !t.is_empty() && !t.contains('\n') { self.box_.find = t } self.search(false, true) }
            ("shut", _) => { self.bar = false; self.box_.find.clear(); self.to = To::Code } ("next", _) => self.search(false, false), ("back", _) => self.search(true, false), ("findbox", _) => self.to = To::Find, ("withbox", _) => self.to = To::With,
            ("swap", _) => { let w = self.with.clone(); let n = self.box_.replace(&w); self.count = (0, 0); self.say(&if n == 1 { crate::lang::t("Changed in 1 place").to_string() } else { crate::lang::f("Changed in {0} places", n) }) }
            ("tidy", _) => { self.box_.tidy(); self.say("Every line is where it belongs") }
            ("quiet", _) => if let Some(r) = &mut self.run { r.said.clear() },
            ("forget", k) => { if let Some(r) = &self.run { let mut s = r.w.store.borrow_mut(); if k.is_empty() { s.clear() } else { s.remove(k); } } self.kept = json!({}); if !k.is_empty() { self.kept = self.run.as_ref().map_or(json!({}), |r| options::kept(&r.w.store)) } self.check(e) }
            ("start" | "ask" | "pick" | "tint", _) => return vec![s.into()], _ => {}
        }
        vec![]
    }
    /// The widget on your wallpaper, and the little buttons over it.
    fn stage(&mut self, k: &mut Kit, c: &mut Canvas, e: &Host) {
        let [x, y, w, h] = self.view; let world = self.world(e); let Some(r) = &mut self.run else { c.rect(x, y, w, h, 0.0, &k.back.into()); return }; r.place(self.view, 1.2, (60.0, 50.0)); r.show(c, &world, e.wall);
        for (i, (ic, cmd)) in [(if self.light { "moon" } else { "sun" }, "light"), ("refresh", "again")].iter().enumerate() { let r = [x + w - 42.0 - i as f32 * 38.0, y + 12.0, 30.0, 30.0]; let hot = k.spot(r, cmd); c.circle(r[0] + 15.0, r[1] + 15.0, 15.0, &[20.0, 20.0, 24.0, if hot { 0.7 } else { 0.5 }].into()); c.icon(ic, r[0] + 7.5, r[1] + 7.5, 15.0, &WHITE.into()); }
        // how much work it is for the PC
        if r.w.wants().is_some() { let n = r.pace.clamp(1.0, 240.0).round(); let t = format!("{}   ·   {}", if n == 1.0 { crate::lang::t("1 picture a second").to_string() } else { crate::lang::f("{0} pictures a second", n) }, crate::lang::f("{0} ms each", format!("{:.1}", r.cost))); let tw = text_width(&t, 11.5, Face::Text) + 22.0; c.rect(x + 12.0, y + h - 34.0, tw, 23.0, 11.5, &[20.0, 20.0, 24.0, 0.55].into()); c.text(&t, x + 12.0, y + h - 34.0, tw, 23.0, Put::new(11.5, Face::Text).center().middle(), &[255.0, 255.0, 255.0, 0.9].into()) }
        if let Some((t, _)) = &self.toast { let tw = text_width(t, 13.0, Face::TextBold) + 32.0; let tx = x + (w - tw) / 2.0; c.rect(tx, y + h - 46.0, tw, 32.0, 16.0, &[24.0, 24.0, 28.0, 0.92].into()); c.text(t, tx, y + h - 46.0, tw, 32.0, Put::new(13.0, Face::TextBold).center().middle(), &WHITE.into()) }
    }
    /// The bar that looks for words in the code.
    fn finder(&mut self, k: &mut Kit, c: &mut Canvas, lw: f32) {
        let w = 372.0f32.min(lw - 24.0); let r = [lw - w - 14.0, HEAD + 8.0, w, 84.0]; k.spot(r, ""); c.shadow(r[0], r[1], r[2], r[3], 13.0, 14.0, 0.35); c.rect(r[0], r[1], r[2], r[3], 13.0, &k.back.into()); c.frame(r[0] + 0.5, r[1] + 0.5, r[2] - 1.0, r[3] - 1.0, 12.5, &k.line.into(), 1.0);
        let fw = w - 172.0; k.field(c, [r[0] + 9.0, r[1] + 9.0, fw, 30.0], &self.box_.find.clone(), "Find", self.to == To::Find, "findbox"); k.field(c, [r[0] + 9.0, r[1] + 45.0, fw, 30.0], &self.with.clone(), "Put this there", self.to == To::With, "withbox");
        let t = if self.box_.find.is_empty() { String::new() } else if self.count.1 == 0 { "nothing".into() } else { crate::lang::f2("{0} of {1}", self.count.0, self.count.1) }; let x = r[0] + 16.0 + fw; k.say(c, &t, 11.5, Face::Text, k.sub, x, r[1] + 16.0, 62.0);
        for (i, (ic, cmd)) in [("up", "back"), ("down", "next"), ("x", "shut")].iter().enumerate() { let b = [r[0] + w - 88.0 + i as f32 * 27.0, r[1] + 11.0, 25.0, 25.0]; if k.spot(b, cmd) { c.rect(b[0], b[1], 25.0, 25.0, 7.0, &k.fill.into()) } c.icon(ic, b[0] + 6.5, b[1] + 6.5, 12.0, &k.ink.into()); }
        k.pill_at(c, "Change all", [x, r[1] + 45.0, w - fw - 24.0, 30.0], Pill::Plain, if self.count.1 > 0 { "swap" } else { "" })
    }
}
/// What both editors say when they come back with something that wasn't saved.
pub const BACK: &str = "This wasn't saved yet. GlassDesk kept it for you";
/// "Something is wrong (line 12)" → ("Something is wrong", 12)
fn line_of(m: String) -> (String, usize) { if let Some((a, b)) = m.rsplit_once(" (line ") { if let Ok(n) = b.trim_end_matches(')').parse() { return (a.into(), n) } } (m, 0) }

impl Sheet for Editor {
    fn name(&self) -> String { "GlassDesk code editor".into() }
    fn size(&self) -> [f32; 4] { [1240.0, 800.0, 860.0, 520.0] }
    fn every(&self) -> u32 { 350 }
    fn doc(&self) -> (String, Option<String>) { let mut d = self.doc.clone(); d.code = self.box_.text(); d.blocks.clear(); (self.id.clone(), (self.box_.bad == 0).then(|| d.write())) }
    fn draft(&self) -> Option<String> { self.dirty().then(|| { let mut d = self.doc.clone(); d.code = self.box_.text(); d.blocks.clear(); d.write() }) }
    fn unsaved(&self) -> Option<String> { self.dirty().then(|| crate::lang::f("Close “{0}” without saving the changes?", &self.doc.name)) }
    fn cursor(&self) -> u8 { let (x, y) = self.k.mouse; if self.box_.pulls() { return 4 } if self.k.hand() { return 1 } if y > HEAD && x < self.view[0] && x > GUTTER && y < self.docs[1] + self.docs[3] - FOOT && self.k.at(x, y).is_none() { return 2 } u8::from(self.run.as_ref().is_some_and(|r| r.hand(x, y))) }
    fn wants(&self) -> Option<f32> { self.run.as_ref()?.wants() }
    fn step(&mut self) -> Option<[f32; 4]> { let r = self.run.as_mut()?; if !r.step() { return None } let new = !r.said.is_empty(); self.look(); if new && self.tab != 2 { self.new = true } Some(self.view) }
    fn part(&mut self, c: &mut Canvas, e: &Host) { let mut k = std::mem::take(&mut self.k); k.again = true; self.stage(&mut k, c, e); k.again = false; self.k = k }
    fn tell(&mut self, k: &str, v: &str, e: &Host) {
        match k {
            "paste" => match self.to { To::Find => { self.box_.find.push_str(v.lines().next().unwrap_or("")); self.search(false, true) } To::With => self.with.push_str(v.lines().next().unwrap_or("")), To::Help => self.help.push_str(v.lines().next().unwrap_or("")), _ => self.box_.paste(v) },
            "say" => self.say(v), "saved" | "shown" => { self.id = v.into(); self.saved = self.box_.text(); self.loose = false; self.say(if k == "saved" { "Saved" } else { "It's on your desktop" }) }
            "answer" => { let w = self.world(e); if let Some(r) = &mut self.run { r.answer(v, &w) } self.look() } "code" => { self.box_.recolor(v) } "go" => if let Ok(n) = v.trim().parse() { self.box_.go(n); self.to = To::Code },
            _ => if options::change(&self.doc.settings, &mut self.kept, &format!("{k}={v}")) { self.settle(e) }
        }
    }
    fn on(&mut self, v: Ev, e: &Host) -> (bool, Vec<String>) {
        let (cw, bottom) = (self.view[0], self.docs[1] + self.docs[3] - FOOT); let code = |x: f32, y: f32| x < cw && y > HEAD && y < bottom;
        // the widget gets the mouse first, when nothing else lies there
        let (mx, my) = match v { Ev::Down(x, y, _) | Ev::Twice(x, y) | Ev::Wheel(x, y, _) => (x, y), _ => (-1.0, -1.0) };
        if !matches!(v, Ev::Down(..) | Ev::Twice(..)) || self.k.at(mx, my).is_none() {
            let w = self.world(e); if let Some(r) = &mut self.run { let mine = r.on(v, &w); let l: Vec<String> = r.acts().into_iter().map(|a| format!("try:{}|{}", a.0, a.1)).collect(); if mine { if matches!(v, Ev::Drag(x, y) | Ev::Up(x, y) if { self.k.mouse = (x, y); true }) {} let old = self.wrong.is_some(); self.look(); return (old != self.wrong.is_some() || self.tab >= 2, l) } }
        }
        match v {
            Ev::Tick => {
                self.ticks += 1; let mut d = false; if let Some((_, n)) = &mut self.toast { *n -= 1; if *n == 0 { self.toast = None } d = true }
                if self.seen != self.box_.turn { self.quiet += 1; if self.quiet > 1 || self.seen == u32::MAX || self.box_.pulls() { self.quiet = 0; self.check(e); d = true } } else if self.ticks % ((self.doc.refresh.min(60.0) / 0.35).ceil() as u32).max(3) == 0 { self.step(e); d = true } else if self.tab >= 2 && self.ticks % 3 == 0 || self.new && self.ticks % 6 == 0 { d = true }
                return (d, vec![])
            }
            Ev::Letter(c) => { match self.to {
                To::Code => { self.quiet = 0; return (self.box_.letter(c), vec![]) } To::Find if !c.is_control() => { self.box_.find.push(c); self.search(false, true) } To::With if !c.is_control() => self.with.push(c), To::Help if !c.is_control() => { if self.help.chars().count() < 40 { self.help.push(c) } self.scroll[0] = 0.0 } _ => return (false, vec![]) } return (true, vec![]) }
            Ev::Key(83, true, _) => { let l = self.command("save:", e); return (true, l) } Ev::Key(70, true, true) => { self.command("tidy", e); return (true, vec![]) } Ev::Key(70 | 72, true, _) => { self.command("find", e); return (true, vec![]) } Ev::Key(71, true, _) => return (false, vec!["ask:go\u{1}Go to a line\u{1}The number of the line\u{1}\u{1}".into()]),
            Ev::Key(114, _, back) => { self.search(back, false); return (true, vec![]) } Ev::Key(116, ..) => { self.check(e); return (true, vec![]) } Ev::Key(86, true, _) if self.to != To::None => return (false, vec!["paste".into()]),
            Ev::Key(k, c, s) => match self.to {
                To::Code => { if k == 27 && self.bar && self.box_.pop.is_none() { self.command("shut", e); return (true, vec![]) } self.quiet = 0; let (d, t) = self.box_.key(k, c, s); return (d, t.map(|t| format!("copy:{t}")).into_iter().collect()) }
                To::Find | To::With => { match k { 8 => { if self.to == To::Find { self.box_.find.pop(); self.search(false, true) } else { self.with.pop(); } } 13 => if self.to == To::Find { self.search(s, false) } else { self.command("swap", e); }, 9 => self.to = if self.to == To::Find { To::With } else { To::Find }, 27 => { self.command("shut", e); } _ => return (false, vec![]) } return (true, vec![]) }
                To::Help => { match k { 8 => { self.help.pop(); } 27 => { self.help.clear(); self.to = To::Code } _ => return (false, vec![]) } return (true, vec![]) } To::None => {}
            },
            Ev::Wheel(x, y, by) => { if x < cw { self.box_.wheel(by) } else if y > self.docs[1] { let t = self.tab; self.scroll[t] = (self.scroll[t] + by).clamp(0.0, (self.tall - self.docs[3]).max(0.0)) } return (true, vec![]) }
            Ev::Drag(x, y) if self.down == 1 => { self.box_.drag(x, y - HEAD); self.k.mouse = (x, y); return (true, vec![]) }
            // a number that's pulled changes while you watch
            Ev::Drag(x, y) if self.down == 2 => { self.k.mouse = (x, y); if self.box_.pull(x) { self.check(e) } return (true, vec![]) }
            Ev::Drag(x, _) if self.held.is_some() => { let h = self.held.clone().unwrap(); if options::slide(&self.doc.settings, &mut self.kept, &h, x) { self.settle(e) } return (true, vec![]) }
            Ev::Ctrl(x, y) if code(x, y) && self.k.at(x, y).is_none() => { self.to = To::Code; let q = self.box_.grab(x, y - HEAD); self.down = if self.box_.pulls() { 2 } else { 0 }; return (true, q.map(|q| format!("tint:code:{q}")).into_iter().collect()) }
            Ev::Down(x, y, s) => {
                if self.k.at(x, y).is_none() && code(x, y) { if let Some(i) = self.box_.pop_at(x, y - HEAD) { self.box_.take(i); return (true, vec![]) } self.to = To::Code; self.down = 1; self.box_.press(x, y - HEAD, s); self.k.mouse = (x, y); return (true, vec![]) }
                self.box_.pop = None; self.down = 0; self.held = self.k.at(x, y).filter(|c| c.starts_with("slide:")).map(str::to_string); if let Some(h) = self.held.clone() { if options::slide(&self.doc.settings, &mut self.kept, &h, x) { self.settle(e) } }
            }
            Ev::Twice(x, y) if code(x, y) && self.k.at(x, y).is_none() => { self.box_.twice(x, y - HEAD); self.down = 0; return (true, vec![]) }
            Ev::Up(..) if self.down > 0 => { self.down = 0; self.box_.release(); return (true, vec![]) } Ev::Up(..) if self.held.take().is_some() => { self.k.on(v); return (true, vec![]) }
            _ => {}
        }
        let (d, c) = self.k.on(v); let l = c.map(|c| self.command(&c, e)).unwrap_or_default(); (d || matches!(v, Ev::Up(..)), l)
    }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.start(e.look); if self.seen == u32::MAX { self.check(e) }
        let lw = (w * 0.56).round(); e.look.ground(c, w, h, e.behind);
        // the top
        c.rect(18.0, 15.0, 30.0, 30.0, 8.0, &Brush::across(vec![[94.0, 92.0, 230.0, 1.0], [191.0, 90.0, 242.0, 1.0]], 90.0, 18.0, 15.0, 30.0, 30.0)); c.text("{ }", 18.0, 14.0, 30.0, 30.0, Put::new(14.0, Face::TextBold).center().middle(), &WHITE.into());
        let mut x = w - 16.0; for (s, kind, cmd) in [("Put on desktop", Pill::Main, "save:show"), ("Save", Pill::Plain, "save:"), ("Share", Pill::Plain, "share"), ("Open", Pill::Plain, "open"), ("New", Pill::Plain, "new")] { x = k.pill(c, s, x, 14.0, kind, cmd) - 8.0 }
        k.say(c, &format!("{}{}", self.doc.name, if self.dirty() { "  •" } else { "" }), 16.0, Face::TextBold, k.ink, 60.0, 9.0, x - 70.0); k.say(c, "Code editor", 11.5, Face::Text, k.sub, 60.0, 32.0, 200.0);
        // the code
        let (dark, typing) = (e.dark, self.to == To::Code); part(c, [0.0, HEAD, lw, h - HEAD - FOOT], |t| { let (ox, oy) = (t.ox, t.oy); t.ox = 0.0; t.oy = 0.0; self.box_.draw(t, lw, h - HEAD - FOOT, dark, typing); t.ox = ox; t.oy = oy }); if self.bar { self.finder(&mut k, c, lw) }
        // the line under it: a mistake, or how the function you're writing goes
        let sy = h - FOOT; let mut right = lw - 14.0; for (s, cmd) in [("Tidy up", "tidy"), ("Find", "find")] { let tw = text_width(crate::lang::t(s), 12.5, Face::TextBold); right -= tw; if k.spot([right - 8.0, sy + 5.0, tw + 16.0, 28.0], cmd) { c.rect(right - 8.0, sy + 5.0, tw + 16.0, 28.0, 8.0, &k.fill.into()) } k.say(c, s, 12.5, Face::TextBold, k.sub, right, sy + 10.0, tw + 4.0); right -= 22.0 }
        let call = self.box_.calls().and_then(|n| hints().iter().find(|h| h.0 == n || h.1.starts_with(&format!("{n}(")))); let (dot, words, face) = match (&self.wrong, call) { (Some((m, l)), _) => (k.red, if *l > 0 { format!("{}  {}", crate::lang::f("Line {0}:", l), crate::lang::t(m)) } else { m.clone() }, Face::TextBold), (_, Some(h)) if typing => (k.blue, h.1.to_string(), Face::Mono), _ => (hex(if e.dark { "#30D158" } else { "#248A3D" }).unwrap(), "Running".into(), Face::Text) };
        c.circle(22.0, sy + FOOT / 2.0, 4.0, &dot.into()); k.say(c, &words, if face == Face::Mono { 11.5 } else { 12.5 }, face, if self.wrong.is_some() { k.red } else if face == Face::Mono { k.ink } else { k.sub }, 34.0, sy + 10.0, right - 40.0); if self.wrong.as_ref().is_some_and(|w| w.1 > 0) { k.spot([0.0, sy, right, FOOT], "line"); }
        // the widget, live, on your wallpaper
        let vh = ((h - HEAD) * 0.46).round(); self.view = [lw, HEAD, w - lw, vh]; self.stage(&mut k, c, e);
        // what it may do
        let d = &self.doc; let facts = format!("{:.0} × {:.0}   ·   {}   ·   {}{}", d.w, d.h, if d.refresh <= 1.0 { crate::lang::t("every second").into() } else { crate::lang::f("every {0} seconds", d.refresh.round()) }, if d.sites.is_empty() { crate::lang::t("no internet").into() } else { d.sites.join(", ") }, if d.uses.is_empty() { String::new() } else { format!("   ·   {}", d.uses.join(", ")) });
        k.say(c, &facts, 12.0, Face::Text, k.sub, lw + 20.0, HEAD + vh + 9.0, w - lw - 40.0);
        // four parts to choose from
        let ty = HEAD + vh + 36.0; let tw = (w - lw - 32.0) / 4.0; c.rect(lw + 16.0, ty, w - lw - 32.0, 30.0, 9.0, &k.fill.into());
        for (i, t) in TABS.iter().enumerate() { let r = [lw + 16.0 + i as f32 * tw, ty, tw, 30.0]; k.spot(r, &format!("tab:{i}")); let on = self.tab == i; if on { c.rect(r[0] + 2.0, r[1] + 2.0, tw - 4.0, 26.0, 7.0, &k.blue.into()) } c.text(crate::lang::t(t), r[0], r[1], tw, 30.0, Put::new(12.5, Face::TextBold).center().middle(), &if on { k.on_blue } else { k.ink }.into()); if i == 2 && self.new && !on { c.circle(r[0] + tw / 2.0 + text_width(crate::lang::t(t), 12.5, Face::TextBold) / 2.0 + 8.0, ty + 15.0, 3.0, &k.blue.into()) } }
        let find = self.tab == 0; if find { k.field(c, [lw + 16.0, ty + 38.0, w - lw - 32.0, 30.0], &self.help.clone(), "Look for a function: button, color, move…", self.to == To::Help, "help"); if !self.help.is_empty() { k.spot([w - 46.0, ty + 38.0, 30.0, 30.0], "nohelp"); c.icon("x", w - 37.0, ty + 47.0, 12.0, &k.sub.into()); } }
        let dy = ty + if find { 74.0 } else { 38.0 }; self.docs = [lw, dy, w - lw, h - dy]; let r = self.docs; let tab = self.tab; self.scroll[tab] = self.scroll[tab].clamp(0.0, (self.tall - r[3]).max(0.0)); let scroll = self.scroll[tab]; let mut tall = 0.0; let (x, iw) = (lw + 20.0, w - lw - 44.0); let mono: Rgba = if e.dark { [120.0, 196.0, 232.0, 1.0] } else { [11.0, 98.0, 150.0, 1.0] };
        k.within(Some(r)); part(c, r, |c| {
            let mut y = dy + 10.0 - scroll;
            match tab {
                // every function; a click writes it into the code
                0 => { let q = self.help.trim().to_lowercase(); let mut group = ""; for (i, (g, how, what, _)) in DOCS.iter().enumerate() {
                    if !q.is_empty() && !format!("{how} {what} {g}").to_lowercase().contains(&q) { continue } if *g != group && q.is_empty() { if !group.is_empty() { y += 10.0 } group = g; k.say(c, g, 14.0, Face::TextBold, k.ink, x, y, 300.0); y += 26.0 }
                    let what = crate::lang::t(what); let (a, b) = (text_lines(how, 12.0, Face::Mono, iw) as f32 * 15.0, text_lines(what, 12.0, Face::Text, iw) as f32 * 15.0); if y > dy - a - b - 20.0 && y < h { let r = [x - 10.0, y - 5.0, iw + 18.0, a + b + 12.0]; if k.spot(r, &format!("doc:{i}")) { c.rect(r[0], r[1], r[2], r[3], 9.0, &k.fill.into()) } c.text(how, x, y, iw, a + 3.0, Put::new(12.0, Face::Mono).wrap(), &mono.into()); c.text(what, x, y + a + 1.0, iw, b + 3.0, Put::new(12.0, Face::Text).wrap(), &k.sub.into()) } y += a + b + 14.0
                } if y < dy + 12.0 - scroll { k.say(c, "Nothing found", 13.0, Face::Text, k.sub, x, y, iw) } }
                1 => { y += k.para(c, "Open one, change it and see what happens. Your own code is kept if you save it first.", 12.5, k.sub, x, y, iw) + 8.0; for (id, name, what, _) in STARTS.iter() { let r = [x - 10.0, y - 5.0, iw + 18.0, 44.0]; if k.spot(r, &format!("start:{id}")) { c.rect(r[0], r[1], r[2], r[3], 9.0, &k.fill.into()) } k.say(c, name, 13.5, Face::TextBold, k.ink, x, y - 1.0, iw); k.say(c, what, 12.0, Face::Text, k.sub, x, y + 17.0, iw); y += 46.0 } }
                2 => {
                    let said = self.run.as_ref().map_or(&[][..], |r| &r.said[..]); if said.is_empty() { k.para(c, "What print() says shows up here. Write print(\"hello\", width) in draw() to try it.", 13.0, k.sub, x, y, iw); } else { let t = "Clear"; let tw = text_width(crate::lang::t(t), 13.0, Face::TextBold); k.link(c, t, x + iw - tw, y, "quiet"); }
                    for (t, n) in said.iter().rev().take(120) { let a = text_lines(t, 12.0, Face::Mono, iw - 70.0) as f32 * 15.0; if y < h && y > dy - a - 8.0 { c.text(t, x, y, iw - 70.0, a + 3.0, Put::new(12.0, Face::Mono).wrap(), &k.ink.into()); if *n > 1 { let t = format!("×{n}"); let tw = text_width(&t, 11.0, Face::TextBold) + 12.0; c.rect(x + iw - 60.0 - tw, y, tw, 16.0, 8.0, &k.fill.into()); c.text(&t, x + iw - 60.0 - tw, y, tw, 16.0, Put::new(11.0, Face::TextBold).center().middle(), &k.sub.into()) } } y += a + 7.0 }
                }
                _ => {
                    if self.doc.settings.as_array().is_some_and(|l| !l.is_empty()) { options::rows(&mut k, c, &self.doc.settings, &self.kept, x, &mut y, iw); y += 6.0 } else { y += k.para(c, "Let people change things in your widget: write settings: { color: \"blue\", fish: 5 } in widget({ … }) and use settings() in your code.", 13.0, k.sub, x, y, iw) + 14.0 }
                    let l: Vec<(String, String)> = self.run.as_ref().map(|r| r.w.store.borrow().iter().filter(|s| s.0 != crate::code::KEPT).map(|(a, b)| (a.clone(), b.chars().take(300).collect())).collect()).unwrap_or_default(); k.say(c, "What it remembers", 14.0, Face::TextBold, k.ink, x, y, 260.0);
                    if l.is_empty() { y += 26.0; k.say(c, "Nothing yet. store.set() keeps something.", 12.5, Face::Text, k.sub, x, y, iw); y += 24.0 } else { let t = "Forget everything"; let tw = text_width(crate::lang::t(t), 13.0, Face::TextBold); k.link(c, t, x + iw - tw, y, "forget"); y += 28.0; for (a, b) in l { k.say(c, &a, 12.0, Face::Mono, mono, x, y, 130.0); k.say(c, &b, 12.0, Face::Mono, k.ink, x + 140.0, y, iw - 170.0); let r = [x + iw - 22.0, y - 3.0, 22.0, 22.0]; if k.spot(r, &format!("forget:{a}")) { c.rect(r[0], r[1], 22.0, 22.0, 6.0, &k.fill.into()) } c.icon("x", r[0] + 6.5, r[1] + 6.5, 9.0, &k.sub.into()); y += 24.0 } }
                }
            }
            tall = y + scroll - dy + 12.0
        }); k.within(None); self.tall = tall; k.bar(c, r, tall, scroll);
        for l in [[0.0, HEAD, w, 1.0], [lw, HEAD, 1.0, h - HEAD], [0.0, sy, lw, 1.0], [lw, HEAD + vh, w - lw, 1.0]] { c.rect(l[0], l[1], l[2], l[3], 0.0, &k.line.into()) }
        self.k = k
    }
}
