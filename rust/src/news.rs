//! The first window people see, "Good to know": the keys and tricks, and what's new after an update.
use crate::{code::{Design, NoNet}, gfx::*, market, player::Player, sheet::*};

/// The version the window with what's new is about. People see it once.
pub const ABOUT: &str = "3.8";
/// The widget to play with in it.
const SHOWN: &str = "pixel-weather";

/// The text of a release as plain words, for a small question: no pictures and no marks, links as the words people see, and only as many lines as fit.
#[cfg_attr(not(windows), allow(dead_code))]
pub fn plain(notes: &str) -> String {
    let mut o = String::new();
    for l in notes.lines().map(str::trim).filter(|l| !l.is_empty() && !l.starts_with("![") && !l.starts_with('<')).take(12) {
        let mut l = l.trim_start_matches(['#', '>', ' ']).replace(['*', '`'], "").trim().to_string();
        while let Some((a, m, z)) = l.find("](").and_then(|m| Some((l[..m].rfind('[')?, m, l[m..].find(')')? + m))) { l = format!("{}{}{}", &l[..a], &l[a + 1..m], &l[z + 1..]) }
        if o.chars().count() + l.chars().count() > 700 { break } if !o.is_empty() { o.push('\n') } o.push_str(&l)
    } o
}
pub struct News { k: Kit, /** 0 the welcome, 1 good to know, 2 people who come from the C# version, 3 what's new */ page: u8, p: Option<Player>, /** the same widget on the desktop already: its file */ old: String, there: bool, pub spot: String, scroll: f32, tall: f32, h: f32, /** panels, widgets, and widgets that couldn't be opened */ pub count: [usize; 3], logo: Option<tiny_skia::Pixmap> }
impl News { pub fn new(page: u8, spot: &str) -> News { News { k: Kit::default(), page, p: None, old: String::new(), there: false, spot: spot.into(), scroll: 0.0, tall: 0.0, h: 0.0, count: [0; 3], logo: decode(include_bytes!("../assets/logo.png")) } } }
impl Sheet for News {
    fn name(&self) -> String { if self.page == 0 { "Welcome to GlassDesk" } else if self.page == 2 { "GlassDesk is now made in Rust" } else if self.page == 3 { "What's new" } else { "Good to know" }.into() }
    fn size(&self) -> [f32; 4] { if self.page == 3 { [880.0, 520.0, 800.0, 480.0] } else if self.page != 1 { [640.0, 640.0, 560.0, 560.0] } else { [680.0, 680.0, 540.0, 420.0] } }
    fn cursor(&self) -> u8 { let (x, y) = self.k.mouse; u8::from(self.k.hand() || self.p.as_ref().is_some_and(|p| p.hand(x, y))) }
    fn every(&self) -> u32 { if self.page == 3 { 1000 } else { 0 } }
    fn wants(&self) -> Option<f32> { self.p.as_ref()?.wants() }
    fn step(&mut self) -> Option<[f32; 4]> { let p = self.p.as_mut()?; p.step().then_some(p.area) }
    fn part(&mut self, c: &mut Canvas, e: &Host) { if let Some(p) = &mut self.p { p.show(c, &market::trial(e), e.wall) } }
    fn tell(&mut self, k: &str, v: &str, _: &Host) { if k == "mine" { let j: serde_json::Value = serde_json::from_str(v).unwrap_or_default(); if let Some(m) = j.as_array().and_then(|l| l.iter().find(|m| m["store"] == SHOWN)) { self.old = m["id"].as_str().unwrap_or("").into(); self.there = m["sum"].as_str() == self.p.as_ref().map(|p| p.w.d.store.1.as_str()) && m["on"] == true } } }
    fn on(&mut self, v: Ev, e: &Host) -> (bool, Vec<String>) {
        if let Some(p) = &mut self.p { let w = market::trial(e); if v == Ev::Tick { if p.last.elapsed().as_secs_f32() > p.w.d.refresh.clamp(1.0, 60.0) { p.run(&w) } return (false, vec![]) } let mine = p.on(v, &w); let l: Vec<String> = p.acts().into_iter().filter(|a| a.0 == "sound").map(|a| format!("try:sound|{}", a.1)).collect(); if mine { return (false, l) } }
        match v { Ev::Wheel(_, _, by) => { self.scroll = (self.scroll + by).clamp(0.0, (self.tall - self.h).max(0.0)); return (true, vec![]) } Ev::Key(27, ..) => return (false, vec!["close".into()]), _ => {} }
        let (d, c) = self.k.on(v); if c.as_deref() == Some("putit") { self.there = true; let t = market::packed(&format!("live/{SHOWN}.glasswidget")).unwrap_or_default(); let Some(p) = &self.p else { return (d, vec![]) }; return (true, vec![format!("add:{}:{}", self.old, market::stored(&p.w.d, &t))]) }
        let l: Vec<String> = c.into_iter().collect(); (d || !l.is_empty(), l) }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.page(c, w, h, e); let (x, iw) = (36.0, w - 72.0); self.h = h;
        if self.page == 0 {
            c.rect(0.0, 0.0, w, 210.0, 0.0, &Brush::across(vec![[88.0, 86.0, 214.0, if e.dark { 0.55 } else { 0.22 }], alpha(k.back, 0.0)], 90.0, 0.0, 0.0, w, 210.0)); if let Some(p) = &self.logo { c.image(p, w / 2.0 - 36.0, 34.0, 72.0, 72.0, 0.0, true, 1.0) }
            c.text("Welcome to GlassDesk", x, 118.0, iw, 36.0, Put::new(26.0, Face::DisplayBold).center().middle(), &k.ink.into()); c.text("What do you want on your desktop?", x, 156.0, iw, 24.0, Put::new(14.0, Face::Text).center().middle(), &k.sub.into());
            let on = |q: &str, d: bool| e.cfg.on(q, d); let mut y = 204.0;
            for (ic, t, s, v, cmd) in [("clock", "Widgets", "The time, the month, the weather, a to-do list and more", on("ShowClock", true), "widgets"), ("folder", "Tidy panels for your files", "Your desktop files, sorted into glass panels. Nothing is moved or deleted", on("ShowFences", false), "ShowFences"), ("list", "The dock and the top bar", "Your apps in a glass bar at the bottom. Ctrl + Alt + X turns it off", on("DockOn", false), "DockOn"), ("home", "Start with Windows", "GlassDesk opens by itself when you sign in", on("_startup", false), "startup")] {
                e.look.pane(c, [x, y, iw, 66.0], 14.0, false); c.circle(x + 34.0, y + 33.0, 18.0, &alpha(k.blue, 0.3).into()); c.icon(ic, x + 25.0, y + 24.0, 18.0, &if e.dark { WHITE } else { k.blue }.into()); k.say(c, t, 14.5, Face::TextBold, k.ink, x + 66.0, y + 11.0, iw - 140.0); k.say(c, s, 12.5, Face::Text, k.sub, x + 66.0, y + 34.0, iw - 140.0); k.switch(c, x + iw - 58.0, y + 21.0, v, &format!("turn:{cmd}")); y += 76.0
            }
            let bw = 180.0; k.pill_at(c, "Done", [w / 2.0 - bw / 2.0, y + 18.0, bw, 38.0], Pill::Main, "close"); let t = "Keys and tricks"; let tw = text_width(t, 13.0, Face::TextBold); k.link(c, t, (w - tw) / 2.0, y + 66.0, "keys"); self.k = k; return
        }
        if self.page == 2 {
            c.rect(0.0, 0.0, w, 210.0, 0.0, &Brush::across(vec![[88.0, 86.0, 214.0, if e.dark { 0.55 } else { 0.22 }], alpha(k.back, 0.0)], 90.0, 0.0, 0.0, w, 210.0)); if let Some(p) = &self.logo { c.image(p, w / 2.0 - 36.0, 34.0, 72.0, 72.0, 0.0, true, 1.0) }
            c.text("GlassDesk is now made in Rust", x, 118.0, iw, 36.0, Put::new(26.0, Face::DisplayBold).center().middle(), &k.ink.into()); c.text(&crate::lang::f("The same app, written again from the start. This is version {0}.", ABOUT), x, 156.0, iw, 24.0, Put::new(14.0, Face::Text).center().middle(), &k.sub.into());
            let [panels, widgets, bad] = self.count; let here = crate::lang::t("{0} panels and {1} widgets are here, with your settings").replace("{0}", &panels.to_string()).replace("{1}", &widgets.to_string()); let lost = crate::lang::f("{0} of your own widgets couldn't be opened. Their files are safe in the copy", bad); let mut y = 204.0;
            for (ic, t, s) in [(if bad > 0 { "note" } else { "check" }, if bad > 0 { "Almost everything moved with you" } else { "Your things moved with you" }, if bad > 0 { lost.as_str() } else { here.as_str() }), ("folder", "The old ones are safe too", "A copy of your settings and widgets from before is in the backups folder"), ("bolt", "Lighter", "It uses less memory, and your desktop files stay where they are"), ("refresh", "Updates go on here", "New features and fixes come to this version from now on")] {
                e.look.pane(c, [x, y, iw, 66.0], 14.0, false); c.circle(x + 34.0, y + 33.0, 18.0, &alpha(k.blue, 0.3).into()); c.icon(ic, x + 25.0, y + 24.0, 18.0, &if e.dark { WHITE } else { k.blue }.into()); k.say(c, t, 14.5, Face::TextBold, k.ink, x + 66.0, y + 11.0, iw - 86.0); k.say(c, s, 12.5, Face::Text, k.sub, x + 66.0, y + 34.0, iw - 86.0); y += 76.0
            }
            let bw = 180.0; k.pill_at(c, "Done", [w / 2.0 - bw / 2.0, y + 18.0, bw, 38.0], Pill::Main, "close"); let (a, b) = ("What's new", "Open the copy"); let (aw, bw) = (text_width(crate::lang::t(a), 13.0, Face::TextBold), text_width(crate::lang::t(b), 13.0, Face::TextBold)); let l = (w - aw - bw - 32.0) / 2.0; k.link(c, a, l, y + 66.0, "whatsnew"); k.link(c, b, l + aw + 32.0, y + 66.0, "oldcopy"); self.k = k; return
        }
        if self.page == 3 {
            // on the left a widget on your own wallpaper, to play with
            let world = market::trial(e); let p = self.p.get_or_insert_with(|| { let t = market::packed(&format!("live/{SHOWN}.glasswidget")).unwrap_or_default(); let mut d = Design::parse(&t).unwrap_or_default(); d.store = (SHOWN.into(), market::sum(&t)); let mut p = Player::new(d, std::rc::Rc::new(NoNet)); p.run(&world); p });
            let left = (w * 0.44).round(); p.place([0.0, 0.0, left, h], 1.5, (50.0, 60.0)); p.show(c, &world, e.wall); c.rect(left, 0.0, 1.0, h, 0.0, &k.line.into());
            let (x, iw) = (left + 32.0, w - left - 64.0); let put = Put::new(14.0, Face::Text).wrap(); let hint = crate::lang::f("This is GlassDesk {0}. Try it: pull the sun over the sky.", ABOUT); let n = text_lines(&hint, 14.0, Face::Text, iw) as f32 * 17.0; let rows = [("bolt", "They move and answer your mouse", "Weather, music, to-do and all the others. They rest when you can't see them."), ("heart", "Widget Studio: 17 new blocks", "Lists, timers, switches, a pixel pet… No code, and everything can move."), ("chip", "Code editor: 31 new functions", "Suggestions while you type, examples, and settings for your own widgets.")];
            let mut y = ((h - 36.0 - n - 14.0 - 3.0 * 82.0 - 88.0) / 2.0).max(18.0); c.text(crate::lang::t("Widgets are alive now"), x, y, iw, 34.0, Put::new(25.0, Face::DisplayBold).middle(), &k.ink.into()); y += 36.0; c.text(&hint, x, y, iw, n + 4.0, put, &k.sub.into()); y += n + 14.0;
            for (ic, t, s) in rows {
                e.look.pane(c, [x, y, iw, 74.0], 14.0, false); c.circle(x + 32.0, y + 37.0, 17.0, &alpha(k.blue, 0.3).into()); c.icon(ic, x + 23.5, y + 28.5, 17.0, &if e.dark { WHITE } else { k.blue }.into()); k.say(c, t, 14.5, Face::TextBold, k.ink, x + 62.0, y + 9.0, iw - 76.0); c.text(crate::lang::t(s), x + 62.0, y + 31.0, iw - 76.0, 36.0, Put::new(12.5, Face::Text).wrap(), &k.sub.into()); y += 82.0
            }
            let a = if self.there { "It's on your desktop" } else { "Put it on my desktop" }; let aw = Kit::pill_wide(a).max(180.0); y += 10.0; k.pill_at(c, a, [x, y, aw, 38.0], if self.there { Pill::Plain } else { Pill::Main }, if self.there { "" } else { "putit" }); k.pill_at(c, "Done", [x + aw + 10.0, y, Kit::pill_wide("Done").max(96.0), 38.0], if self.there { Pill::Main } else { Pill::Plain }, "close"); y += 54.0;
            let l = k.link(c, "More live widgets", x, y, "market"); let _ = l; k.link(c, "Everything that's new", x + text_width(crate::lang::t("More live widgets"), 13.0, Face::TextBold) + 28.0, y, "changes"); self.k = k; return
        }
        let mut y = 24.0 - self.scroll; k.say(c, "Good to know", 24.0, Face::DisplayBold, k.ink, x, y, iw); y += 38.0; k.say(c, "Keys and tricks for GlassDesk", 13.0, Face::Text, k.sub, x, y, iw); y += 34.0; let spot = if self.spot.is_empty() { "Search".to_string() } else { self.spot.clone() };
        let l: [(&str, &str); 18] = [("Ctrl + Alt + X", "Something wrong? Turns the dock off, and brings the Windows taskbar and your panels back."), (&spot, "Search: finds apps, files, settings and what you copied. It also does sums."), ("Ctrl + Alt + Space", "Peek: your panels and widgets come in front of your windows. Esc puts them back."), ("Ctrl + Alt + G", "Hides or shows everything."), ("Ctrl + Alt + L", "All your apps on one page."), ("Ctrl + Alt + ↑", "Mission Control: every open window side by side."), ("Win + `", "The next window of the app in front."),
            ("Windows key", "While the dock is on: all your apps. Right-click Start in the dock for the Start menu."), ("The clock", "In the top bar: opens your widgets at the right of the screen. The numbers in the middle show what uses the most memory."),
            ("Drag", "Files between panels, a panel or an app onto the dock, and off it to take it out."), ("Stack", "Drop a panel on a panel, or a widget on a widget. The dots under it show the others."), ("Point", "At an app in the dock for its windows. At a folder, panel or widget to open it."), ("Right-click", "Everything has its own menu: files, panels, widgets, the dock and the top bar."), ("Turn the wheel", "Over a stack for the next one, over the dock for your next dock, over the sound icon in the top bar for the volume."), ("Hot corners", "Push the mouse into a corner of the screen. Choose what happens in Settings › Screen."), ("Roll up", "Right-click a widget › Roll up. Only its name is left, until you click it."), ("Make your own", "Widgets, with blocks or with code. Settings › Widgets."), ("Quiet while you play", "In games and full-screen films, GlassDesk stops until you're done.")];
        for (a, b) in l { let kw = (text_width(a, 12.5, Face::TextBold) + 22.0).min(190.0); let n = text_lines(b, 13.5, Face::Text, iw - 200.0) as f32 * 16.5; let rh = (n + 18.0).max(40.0); if y + rh > 0.0 && y < h { c.rect(x, y + rh / 2.0 - 14.0, kw, 28.0, 8.0, &k.fill.into()); c.text(a, x, y + rh / 2.0 - 14.0, kw, 28.0, Put::new(12.5, Face::TextBold).center().middle(), &k.ink.into()); c.text(b, x + 200.0, y + (rh - n) / 2.0, iw - 200.0, n + 4.0, Put::new(13.5, Face::Text).wrap(), &k.ink.into()); c.rect(x, y + rh + 3.0, iw, 1.0, 0.0, &k.line.into()) } y += rh + 7.0 }
        self.tall = y + self.scroll + 10.0; k.bar(c, [0.0, 0.0, w, h], self.tall, self.scroll); self.k = k
    }
}
