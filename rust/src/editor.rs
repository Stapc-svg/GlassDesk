//! The code editor: write a widget on the left, see it live on the right, with every function explained below it.
use crate::{code::{Design, Widget}, edit::*, gfx::*, sheet::*};

pub const STARTS: [(&str, &str, &str); 5] = [("hello", "Hello", include_str!("../../assets/code/hello.js")), ("clock", "Clock with a ring", include_str!("../../assets/code/clock.js")), ("counter", "Buttons that remember", include_str!("../../assets/code/counter.js")), ("internet", "Data from the internet", include_str!("../../assets/code/internet.js")), ("chart", "Chart", include_str!("../../assets/code/chart.js"))];
/// Part, how it's written, what it does, and what a click adds.
const DOCS: [(&str, &str, &str, &str); 25] = [
    ("Start here", "widget({ name, size, refresh })", "About your widget. size: small, medium, large or [w, h]", "widget({ name: \"My widget\", size: \"medium\", refresh: 60 })"),
    ("Start here", "function draw() { … }", "Draws the widget. Runs again every “refresh” seconds", "function draw() {\n  text(\"Hello\", 20, 20)\n}"),
    ("Start here", "width, height, dark", "The widget's size, and whether it's on the dark look", "rect(0, 0, width, height, { color: dark ? \"#111\" : \"#eee\" })"),
    ("Draw", "text(words, x, y, { size, weight, color, align, width })", "Words. weight: light, regular, semibold, bold", "text(\"Hello\", 20, 20, { size: 18, weight: \"semibold\" })"),
    ("Draw", "rect(x, y, w, h, { color, radius, stroke, line })", "A box, with round corners if you like", "rect(20, 20, 80, 40, { color: \"blue\", radius: 12 })"),
    ("Draw", "circle(x, y, r, { color, stroke, line })", "A circle around x, y", "circle(60, 60, 20, { color: \"orange\" })"),
    ("Draw", "line(x1, y1, x2, y2, { color, line, dash })", "A line", "line(20, 80, 200, 80, { color: \"track\", line: 1 })"),
    ("Draw", "shape(points, { color, fill, line, smooth, closed })", "A line through many points: charts, waves", "shape([[20, 90], [80, 40], [140, 70]], { color: \"green\", smooth: true })"),
    ("Draw", "ring(x, y, r, value, { color, line, from, sweep })", "A progress ring. value goes from 0 to 1", "ring(70, 70, 40, 0.6, { color: \"green\", line: 9 })"),
    ("Draw", "bar(x, y, w, value, { color, height })", "A progress bar. value goes from 0 to 1", "bar(20, 120, 200, 0.4, { color: \"blue\" })"),
    ("Draw", "icon(name, x, y, size, { color })", "heart, star, sun, moon, bolt, check, clock, drop, flame, leaf…", "icon(\"star\", 20, 20, 24, { color: \"yellow\" })"),
    ("Draw", "background(color)", "Fills the whole widget with a color or a gradient", "background(gradient([\"#5e5ce6\", \"#bf5af2\"]))"),
    ("Colors", "text, secondary, track, accent, white, black", "Change with the light and dark look by themselves", "\"secondary\""),
    ("Colors", "red orange yellow green mint teal cyan blue …", "Also indigo, purple, pink, brown, gray, or \"#ff8800\"", "\"orange\""),
    ("Colors", "gradient([a, b], angle)", "From one color to the next", "gradient([\"#ff7a4a\", \"#ec3468\"], 90)"),
    ("Colors", "alpha(color, 0.5)", "The same color, see-through", "alpha(\"blue\", 0.3)"),
    ("Clicks", "button(words, x, y, w, h, () => { … }, { color, icon, style })", "A button. style: tinted, filled or plain", "button(\"Click\", 20, 110, 90, 32, () => {\n  store.set(\"count\", store.get(\"count\", 0) + 1)\n})"),
    ("Clicks", "tap(x, y, w, h, () => { … })", "Makes any place clickable", "tap(0, 0, width, height, () => { })"),
    ("Clicks", "open(\"https://…\")", "Opens a web page. Only inside a button or tap", "open(\"https://example.com\")"),
    ("Remember", "store.get(name, start, example)   store.set(name, value)", "Kept even after a restart. example is for the marketplace picture", "store.get(\"count\", 0)"),
    ("Time", "now()   format(date, \"HH:mm\")", "The time. Also \"dddd\", \"d MMMM\", \"HH:mm:ss\"", "format(now(), \"HH:mm\")"),
    ("Time", "timeIn(\"Tokyo\")", "The time in another city: London, New York, Dubai, Sydney…", "timeIn(\"Tokyo\")"),
    ("Your PC", "system().cpu  .memory  .disk  .battery", "Numbers from 0 to 1. battery is null without one", "system().cpu"),
    ("Your PC", "weather().temp   music().title", "Needs uses: [\"weather\"] or uses: [\"music\"] in widget({ … })", "weather()"),
    ("Internet", "load(\"https://…\", seconds)", "Data from a site (null until it's there). Needs sites: [\"…\"]", "const data = load(\"https://api.example.com/data\", 300)\nif (!data) { text(\"Loading…\", 20, 20); return }"),
];
const HEAD: f32 = 60.0; const FOOT: f32 = 38.0;

pub struct Editor { k: Kit, pub box_: Edit, pub doc: Design, /** its file name; empty: a new one */ pub id: String, run: Option<Widget>, wrong: Option<(String, usize)>, seen: u32, quiet: u8, saved: String, light: bool, typing: bool, down: u8, toast: Option<(String, u8)>, scroll: f32, tall: f32, view: [f32; 4], docs: [f32; 4], w: [f32; 3], ticks: u32 }
impl Editor {
    pub fn new(doc: Design, id: &str) -> Editor { let code = doc.code.clone(); Editor { k: Kit::default(), box_: Edit::new(&code), saved: if id.is_empty() { String::new() } else { code }, doc, id: id.into(), run: None, wrong: None, seen: u32::MAX, quiet: 0, light: false, typing: true, down: 0, toast: None, scroll: 0.0, tall: 0.0, view: [0.0; 4], docs: [0.0; 4], w: [0.0, 0.0, 1.0], ticks: 0 } }
    pub fn fresh(start: &str) -> Editor { let s = STARTS.iter().find(|s| s.0 == start).unwrap_or(&STARTS[0]); Editor::new(Design { name: "My widget".into(), code: s.2.replace('\r', ""), w: 360.0, h: 170.0, refresh: 60.0, ..Default::default() }, "") }
    fn dirty(&self) -> bool { if self.id.is_empty() { self.box_.changed() } else { self.box_.text() != self.saved } }
    /// Reads the code. If it's fine it's shown; if not, the last good picture stays and the mistake is explained.
    fn check(&mut self, e: &Host) {
        self.seen = self.box_.turn; let code = self.box_.text();
        match Design::inspect(&code) {
            Ok(d) => { let old = std::mem::take(&mut self.doc); self.doc = Design { name: if d.name.is_empty() { old.name } else { d.name.clone() }, about: if d.about.is_empty() { old.about } else { d.about.clone() }, author: if d.author.is_empty() { old.author } else { d.author.clone() }, category: if d.category.is_empty() { old.category } else { d.category.clone() }, store: old.store, ..d };
                let kept = self.run.as_ref().map(|r| r.store.clone()); let mut r = Widget::new(self.doc.clone(), e.net.clone()); if let Some(k) = kept { r.store = k } self.run = Some(r); self.step(e, None) }
            Err(m) => self.wrong = Some(line_of(m)),
        }
        self.box_.bad = self.wrong.as_ref().map_or(0, |w| w.1);
    }
    fn step(&mut self, e: &Host, click: Option<(f32, f32)>) { let mut w = e.world.clone(); w.dark = !self.light; if let Some(r) = &mut self.run { r.d.sites = self.doc.sites.clone(); r.run(&w, click); self.wrong = r.error.clone().map(line_of); self.box_.bad = self.wrong.as_ref().map_or(0, |w| w.1) } }
    fn say(&mut self, s: &str) { self.toast = Some((s.into(), 5)) }
    fn command(&mut self, s: &str, e: &Host) -> Vec<String> {
        match s.split_once(':').unwrap_or((s, "")) {
            ("new", _) => vec!["menu:start".into()], ("open", _) => vec!["menu:mine".into()], ("share", _) => vec!["menu:share".into()],
            ("save", w) => { self.check(e); if self.wrong.is_some() && self.box_.bad > 0 { self.say("Fix the mistake first, then save"); return vec![] } vec![format!("save:{w}")] }
            ("light", _) => { self.light = !self.light; self.step(e, None); vec![] }
            ("line", _) => { if let Some((_, l)) = self.wrong { self.box_.go(l); self.typing = true } vec![] }
            ("doc", n) => { if let Some(d) = n.parse::<usize>().ok().and_then(|n| DOCS.get(n)) { self.box_.snippet(d.3); self.typing = true } vec![] }
            _ => vec![],
        }
    }
}
/// "Something is wrong (line 12)" → ("Something is wrong", 12)
fn line_of(m: String) -> (String, usize) { if let Some((a, b)) = m.rsplit_once(" (line ") { if let Ok(n) = b.trim_end_matches(')').parse() { return (a.into(), n) } } (m, 0) }

impl Sheet for Editor {
    fn name(&self) -> String { "GlassDesk code editor".into() }
    fn size(&self) -> [f32; 4] { [1200.0, 780.0, 860.0, 520.0] }
    fn every(&self) -> u32 { 350 }
    fn doc(&self) -> (String, Option<String>) { let mut d = self.doc.clone(); d.code = self.box_.text(); d.blocks.clear(); (self.id.clone(), (self.box_.bad == 0).then(|| d.write())) }
    fn unsaved(&self) -> Option<String> { self.dirty().then(|| format!("Close “{}” without saving the changes?", self.doc.name)) }
    fn cursor(&self) -> u8 { if self.k.hand() { return 1 } let (x, y) = self.k.mouse; if y > HEAD && x < self.view[0] && x > GUTTER && y < self.docs[1] + self.docs[3] - FOOT { return 2 } if self.run.as_ref().is_some_and(|r| r.hit((x - self.w[0]) / self.w[2], (y - self.w[1]) / self.w[2])) { 1 } else { 0 } }
    fn tell(&mut self, k: &str, v: &str) { match k { "paste" => self.box_.paste(v), "say" => self.say(v), "saved" => { self.id = v.into(); self.saved = self.box_.text(); self.say("Saved") } "shown" => { self.id = v.into(); self.saved = self.box_.text(); self.say("It's on your desktop") } _ => {} } }
    fn on(&mut self, v: Ev, e: &Host) -> (bool, Vec<String>) {
        let (cw, bottom) = (self.view[0], self.docs[1] + self.docs[3] - FOOT);
        match v {
            Ev::Tick => {
                self.ticks += 1; let mut d = false; if let Some((_, n)) = &mut self.toast { *n -= 1; if *n == 0 { self.toast = None } d = true }
                if self.seen != self.box_.turn { self.quiet += 1; if self.quiet > 1 || self.seen == u32::MAX { self.quiet = 0; self.check(e); d = true } } else if self.ticks % ((self.doc.refresh.min(60.0) / 0.35).ceil() as u32).max(3) == 0 { self.step(e, None); d = true }
                return (d, vec![])
            }
            Ev::Letter(c) if self.typing => { self.quiet = 0; return (self.box_.letter(c), vec![]) }
            Ev::Key(83, true, _) => { let l = self.command("save:", e); return (true, l) }
            Ev::Key(116, ..) => { self.check(e); return (true, vec![]) }
            Ev::Key(86, true, _) if self.typing => return (false, vec!["paste".into()]),
            Ev::Key(k, c, s) if self.typing => { self.quiet = 0; let (d, t) = self.box_.key(k, c, s); return (d, t.map(|t| format!("copy:{t}")).into_iter().collect()) }
            Ev::Wheel(x, y, by) => { if x < cw { self.box_.wheel(by) } else if y > self.docs[1] { self.scroll = (self.scroll + by).clamp(0.0, (self.tall - self.docs[3]).max(0.0)) } return (true, vec![]) }
            Ev::Drag(x, y) if self.down == 1 => { self.box_.drag(x, y - HEAD); self.k.mouse = (x, y); return (true, vec![]) }
            Ev::Down(x, y, s) => {
                let in_code = x < cw && y > HEAD && y < bottom; self.typing = in_code || self.typing && x >= cw; self.down = u8::from(in_code); if in_code { self.box_.press(x, y - HEAD, s); self.k.mouse = (x, y); return (true, vec![]) }
                let p = ((x - self.w[0]) / self.w[2], (y - self.w[1]) / self.w[2]); if self.k.at(x, y).is_none() && self.run.as_ref().is_some_and(|r| r.hit(p.0, p.1)) { self.step(e, Some(p)); let l = self.run.as_ref().map(|r| std::mem::take(&mut *r.acts.borrow_mut())).unwrap_or_default(); return (true, l.into_iter().filter(|a| a.0 == "open" && a.1.starts_with("https://")).map(|a| format!("web:{}", a.1)).collect()) }
            }
            Ev::Twice(x, y) if x < cw && y > HEAD && y < bottom => { self.box_.twice(x, y - HEAD); self.down = 0; return (true, vec![]) }
            Ev::Up(..) if self.down == 1 => { self.down = 0; return (true, vec![]) }
            _ => {}
        }
        let (d, c) = self.k.on(v); let l = c.map(|c| self.command(&c, e)).unwrap_or_default(); (d || matches!(v, Ev::Up(..)), l)
    }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.start(e.dark, e.accent); if self.seen == u32::MAX { self.check(e) }
        let lw = (w * 0.56).round(); c.rect(0.0, 0.0, w, h, 0.0, &k.side.into());
        // the top
        c.rect(18.0, 15.0, 30.0, 30.0, 8.0, &Brush::across(vec![[94.0, 92.0, 230.0, 1.0], [191.0, 90.0, 242.0, 1.0]], 90.0, 18.0, 15.0, 30.0, 30.0)); c.text("{ }", 18.0, 14.0, 30.0, 30.0, Put::new(14.0, Face::TextBold).center().middle(), &WHITE.into());
        let mut x = w - 16.0; for (s, kind, cmd) in [("Put on desktop", Pill::Main, "save:show"), ("Save", Pill::Plain, "save:"), ("Share", Pill::Plain, "share"), ("Open", Pill::Plain, "open"), ("New", Pill::Plain, "new")] { x = k.pill(c, s, x, 14.0, kind, cmd) - 8.0 }
        k.say(c, &format!("{}{}", self.doc.name, if self.dirty() { "  •" } else { "" }), 16.0, Face::TextBold, k.ink, 60.0, 9.0, x - 70.0); k.say(c, "Code editor", 11.5, Face::Text, k.sub, 60.0, 32.0, 200.0);
        // the code
        let (dark, typing) = (e.dark, self.typing); part(c, [0.0, HEAD, lw, h - HEAD - FOOT], |t| { let (ox, oy) = (t.ox, t.oy); t.ox = 0.0; t.oy = 0.0; self.box_.draw(t, lw, h - HEAD - FOOT, dark, typing); t.ox = ox; t.oy = oy });
        let sy = h - FOOT; let (dot, words) = match &self.wrong { Some((m, l)) => (k.red, if *l > 0 { format!("Line {l}:  {m}") } else { m.clone() }), None => (hex(if e.dark { "#30D158" } else { "#248A3D" }).unwrap(), "Running".into()) };
        c.circle(22.0, sy + FOOT / 2.0, 4.0, &dot.into()); k.say(c, &words, 12.5, if self.wrong.is_some() { Face::TextBold } else { Face::Text }, if self.wrong.is_some() { k.red } else { k.sub }, 34.0, sy + 10.0, lw - 50.0); if self.wrong.as_ref().is_some_and(|w| w.1 > 0) { k.spot([0.0, sy, lw, FOOT], "line"); }
        // the widget, live, on your wallpaper
        let vh = ((h - HEAD) * 0.46).round(); self.view = [lw, HEAD, w - lw, vh];
        if let Some(p) = e.wall { c.image(p, lw, HEAD, w - lw, vh, 0.0, false, 1.0) } else { c.rect(lw, HEAD, w - lw, vh, 0.0, &Brush::across(vec![[60.0, 66.0, 140.0, 1.0], [150.0, 80.0, 150.0, 1.0]], 60.0, lw, HEAD, w - lw, vh)) }
        let z = 1.2f32.min((w - lw - 60.0) / self.doc.w).min((vh - 50.0) / self.doc.h).max(0.1); let (ww, wh) = (self.doc.w * z, self.doc.h * z); self.w = [lw + (w - lw - ww) / 2.0, HEAD + (vh - wh) / 2.0, z];
        if let Some(r) = &self.run { let mut world = e.world.clone(); world.dark = !self.light; let mut t = Canvas::new(self.doc.w, self.doc.h, c.s * z); r.draw(&mut t, &world); c.shadow(self.w[0], self.w[1], ww, wh, 24.0 * z, 14.0, 0.4); c.px.draw_pixmap((self.w[0] * c.s) as i32, (self.w[1] * c.s) as i32, t.px.as_ref(), &Default::default(), Default::default(), None) }
        let r = [w - 42.0, HEAD + 12.0, 30.0, 30.0]; let hot = k.spot(r, "light"); c.circle(r[0] + 15.0, r[1] + 15.0, 15.0, &[20.0, 20.0, 24.0, if hot { 0.7 } else { 0.5 }].into()); c.icon(if self.light { "moon" } else { "sun" }, r[0] + 7.5, r[1] + 7.5, 15.0, &WHITE.into());
        if let Some((t, _)) = &self.toast { let tw = text_width(t, 13.0, Face::TextBold) + 32.0; let x = lw + (w - lw - tw) / 2.0; c.rect(x, HEAD + vh - 46.0, tw, 32.0, 16.0, &[24.0, 24.0, 28.0, 0.92].into()); c.text(t, x, HEAD + vh - 46.0, tw, 32.0, Put::new(13.0, Face::TextBold).center().middle(), &WHITE.into()) }
        // what it may do
        let d = &self.doc; let facts = format!("{:.0} × {:.0}   ·   {}   ·   {}{}", d.w, d.h, if d.refresh <= 1.0 { "every second".into() } else { format!("every {:.0} seconds", d.refresh) }, if d.sites.is_empty() { "no internet".into() } else { d.sites.join(", ") }, if d.uses.is_empty() { String::new() } else { format!("   ·   {}", d.uses.join(", ")) });
        k.say(c, &facts, 12.0, Face::Text, k.sub, lw + 20.0, HEAD + vh + 13.0, w - lw - 40.0);
        // every function; a click writes it into the code
        let dy = HEAD + vh + 44.0; self.docs = [lw, dy, w - lw, h - dy]; let r = self.docs; self.scroll = self.scroll.clamp(0.0, (self.tall - r[3]).max(0.0)); let scroll = self.scroll; let mut tall = 0.0;
        k.within(Some(r)); part(c, r, |c| {
            let (mut y, mut group) = (dy + 14.0 - scroll, "");
            for (i, (g, how, what, _)) in DOCS.iter().enumerate() {
                if *g != group { if !group.is_empty() { y += 10.0 } group = g; k.say(c, g, 14.0, Face::TextBold, k.ink, lw + 20.0, y, 300.0); y += 26.0 }
                if y > dy - 50.0 && y < h { let r = [lw + 10.0, y - 4.0, w - lw - 26.0, 40.0]; if k.spot(r, &format!("doc:{i}")) { c.rect(r[0], r[1], r[2], r[3], 9.0, &k.fill.into()) } c.text(how, lw + 20.0, y, w - lw - 50.0, 18.0, Put::new(12.0, Face::Mono).middle(), &if e.dark { [120.0, 196.0, 232.0, 1.0] } else { [11.0, 98.0, 150.0, 1.0] }.into()); k.say(c, what, 12.0, Face::Text, k.sub, lw + 20.0, y + 17.0, w - lw - 50.0) } y += 42.0
            }
            tall = y + scroll - dy + 10.0
        }); k.within(None); self.tall = tall; k.bar(c, r, tall, scroll);
        for l in [[0.0, HEAD, w, 1.0], [lw, HEAD, 1.0, h - HEAD], [0.0, sy, lw, 1.0], [lw, HEAD + vh, w - lw, 1.0], [lw, dy, w - lw, 1.0]] { c.rect(l[0], l[1], l[2], l[3], 0.0, &k.line.into()) }
        self.k = k
    }
}
