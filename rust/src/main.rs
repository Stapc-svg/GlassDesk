#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]
mod bar; mod cfg; mod code; mod dock; mod edit; mod editor; mod fence; mod gfx; mod info; mod lang; mod maker; mod market; mod news; mod sheet; mod tidy; mod ui; mod themes;
mod views; mod when;
#[cfg(test)] mod tests;
#[cfg(windows)] mod os;
#[cfg(windows)] mod shell;
#[cfg(windows)] mod sys;
#[cfg(windows)] mod win;
use std::rc::Rc;
/// glassdesk --draw FILE.glasswidget OUT.png [light]: one widget with made-up data, for tests.
/// glassdesk --settings PAGE OUT.png [WIDTH HEIGHT SCALE [SEARCH]] [light]: a page of the settings, for tests.
/// glassdesk --desk FOLDER WALLPAPER OUT.png [light]: the panels for a folder and all built-in widgets, for tests.
fn main() {
    let a: Vec<String> = std::env::args().skip(1).collect();
    let dark = a.last().map(String::as_str) != Some("light");
    let w = code::World { now: Some(1792662060000), cfg: info::sample(), ..code::World::sample(dark) };
    match a.first().map(String::as_str) {
        Some("--draw") => {
            let d = code::Design::parse(&std::fs::read_to_string(&a[1]).unwrap()).unwrap();
            let mut c = gfx::Canvas::new(d.w, d.h, 2.0);
            let mut x = code::Widget::new(d, Rc::new(code::NoNet));
            x.run(&w, None); x.draw(&mut c, &w); println!("{} {}", a[1], x.error.clone().unwrap_or("ok".into()));
            c.save(&a[2]);
        }
        Some("--desk") => desk(&a, &w),
        Some("--dock") => dock(&a, dark),
        Some("--view") => view(&a, dark),
        Some("--settings") => settings(&a, dark),
        Some("--sheet") => sheets(&a, dark),
        #[cfg(not(windows))] Some("--words") => words(&a[1]),
        _ => start(),
    }
}
#[cfg(not(windows))]
fn start() { println!("GlassDesk Rust runs on Windows for now. For tests: --draw and --desk.") }
#[cfg(windows)]
fn start() {
    let test = std::env::var_os("GLASSDESK_HOME").filter(|h| !h.is_empty()).map(std::path::PathBuf::from);
    let user = std::env::var("USERNAME").unwrap_or_default();
    let quiet = std::env::args().any(|a| a == "--startup"); let has = |w: &str| std::env::args().any(|a| a == w); let data = os::folder(&windows::Win32::UI::Shell::FOLDERID_RoamingAppData).unwrap_or_default();
    // the installer closes the app before it changes it, and puts the taskbar and the desktop icons back when it goes
    if has("--exit") || has("--restore") { os::tell("GlassDeskRust", windows::Win32::UI::WindowsAndMessaging::WM_CLOSE); for _ in 0..60 { if !os::there("GlassDesk_Rust") { break } std::thread::sleep(std::time::Duration::from_millis(100)) } if has("--restore") { let _ = os::startup_set(false); win::restore(&data.join("GlassDesk Rust")) } return }
    if test.is_none() && os::there(&format!("GlassDesk_SingleInstance_{user}")) { if quiet { return } os::message(Default::default(), "GlassDesk Rust", "The regular GlassDesk is open, and only one of the two can run. Close it first: right-click its icon next to the clock and choose Exit. Then open this one again."); return }
    // started a second time: the first one opens its settings
    if !os::alone("GlassDesk_Rust") { if !quiet { os::tell("GlassDeskRust", win::WM_SETTINGS) } return }
    let home = test.clone().unwrap_or(data.join("GlassDesk Rust"));
    // the first test versions had another name
    if test.is_none() && !home.exists() { let _ = std::fs::rename(data.join("GlassDesk 4"), &home); }
    win::run(home, if test.is_some() { None } else { Some(data.join("GlassDesk")) }, !quiet && test.is_none());
}
/// glassdesk --view search|apps|control WALLPAPER OUT.png [WORDS] [light]: the windows that open over everything, for tests.
fn view(a: &[String], dark: bool) {
    use views::{Env, View};
    let wall = gfx::decode(&std::fs::read(&a[2]).unwrap()).unwrap(); let k = cfg::Cfg::default(); let st = dock::Style::from(&k, dark);
    if a[1] == "bar" {
        let mut c = gfx::Canvas::new(1600.0, 170.0, 1.0); c.image(&wall, 0.0, 0.0, 1600.0, 170.0, 0.0, false, 1.0); let mut soft = c.px.clone(); gfx::blur(&mut soft, 16);
        for (n, l) in ["auto", "light", "clear", "black"].iter().enumerate() { let mut k = k.clone(); k.set("MenuBarLook", l); let mut d = bar::sample(); if n == 2 { d["island"] = "pill".into() } c.oy = 42.0 * n as f32; let g = gfx::shrink(&soft, 0, c.oy as u32, 1600, 28, 1600, 28); bar::draw(&mut c, &bar::style(&k, dark), 1600.0, 28.0, Some(&g), &d, &|_| None, None); }
        return c.save(&a[3]);
    }
    let mut v: Box<dyn View> = match a[1].as_str() { "fan" => Box::new(views::Fan::new((0..8).map(|i| (["Holiday.jpg", "Budget 2026.xlsx", "clip.mp4", "Report final version.docx", "notes.txt", "SteamSetup.exe", "song.mp3", "page.pdf"][i].to_string(), format!("f{i}"))).collect(), Some("x".into()), 7, 0, true)), "search" => Box::new(views::Search::new(views::sample(), a.get(4).map(String::as_str).unwrap_or(""))), "apps" => Box::new(views::Apps::new(views::sample(), 960.0, 640.0)), _ => Box::new(views::Control::default()) };
    let (w, h) = v.size(); let mut c = gfx::Canvas::new(w, h, 1.0); c.image(&wall, 0.0, 0.0, w, h, 0.0, false, 1.0); let mut soft = c.px.clone(); gfx::blur(&mut soft, 16);
    let d = serde_json::json!({ "wifi": true, "ssid": "Home", "bt": true, "dark": dark, "awake": false, "vol": 0.55, "bright": 0.7, "music": { "title": "Weekend Drive", "artist": "GlassDesk Radio", "playing": true } });
    let t = std::time::Instant::now();
    v.draw(&mut c, &Env { st: &st, icon: &|_| None, data: &d, glass: &|r| Some(gfx::shrink(&soft, r[0] as u32, r[1] as u32, r[2] as u32, r[3] as u32, r[2] as u32, r[3] as u32)) });
    println!("{:.1} ms", t.elapsed().as_secs_f32() * 1000.0); c.save(&a[3]);
}
/// glassdesk --dock WALLPAPER OUT.png MOUSE [name=value …] [light]: the dock with made-up apps, for tests.
fn dock(a: &[String], dark: bool) {
    let mut k = cfg::Cfg::default(); for l in &a[4..] { if let Some((n, v)) = l.split_once('=') { k.set(n, v) } }
    let wall = gfx::decode(&std::fs::read(&a[1]).unwrap()).unwrap();
    let st = dock::Style::from(&k, dark); let mut d = dock::Dock::new(dock::sample(), &k); d.away = 0.0;
    let (w, h) = d.window(); let mut c = gfx::Canvas::new(1600.0, 420.0, 1.0); c.image(&wall, 0.0, -480.0, 1600.0, 900.0, 0.0, false, 1.0);
    let mut soft = c.px.clone(); gfx::blur(&mut soft, 14);
    let m: f32 = a[3].parse().unwrap_or(-1.0); if m >= 0.0 { d.mouse = Some(if d.flat() { (m, h - 30.0) } else { (30.0, m) }); for _ in 0..60 { std::thread::sleep(std::time::Duration::from_millis(12)); d.step(); } d.hover = d.mouse.and_then(|m| d.at(m.0, m.1)); }
    let mut t = std::collections::HashMap::new();
    for i in &d.items { let p = match i.kind { dock::Kind::App => { let mut q = gfx::Canvas::new(64.0, 64.0, 1.0); q.icon(match i.name.as_str() { "File Explorer" => "folder", "Browser" => "globe", "Music" => "music", "Mail" => "mail", "Photos" => "photo", _ => "chip" }, 4.0, 4.0, 56.0, &gfx::hex(["#0A84FF", "#30B0C7", "#FF375F", "#5E5CE6", "#FF9F0A"][i.name.len() % 5]).unwrap().into()); dock::tile(Some(&q.px), &i.name, &st, 96) } dock::Kind::Widget => dock::widget_tile(i, &st, &dock::data(&code::World::sample(dark), &info::sample()["net"]), 96, d.flat()), _ => dock::special(i, &st, 96, &[]) }; t.insert(i.key(), Rc::new(p)); }
    c.ox = ((1600.0 - w) / 2.0).max(0.0); c.oy = 420.0 - h;
    let (b, _) = d.places(); let g = gfx::shrink(&soft, (b[0] + c.ox).max(0.0) as u32, (b[1] + c.oy).max(0.0) as u32, b[2] as u32, b[3] as u32, b[2] as u32, b[3] as u32);
    let now = std::time::Instant::now(); d.draw(&mut c, &st, Some(&g), &t); println!("{:.1} ms", now.elapsed().as_secs_f32() * 1000.0);
    c.save(&a[2]);
}
fn settings(a: &[String], dark: bool) {
    let n = |i: usize, d: f32| a.get(i).and_then(|v| v.parse().ok()).unwrap_or(d);
    let (w, h, s) = (n(3, 900.0), n(4, 660.0), n(5, 1.0));
    let mut c = gfx::Canvas::new(w, h, s);
    let f = ui::sample(|d, _| Some(Rc::new(info::picture(d, true, dark, s))));
    let mut u = ui::Ui::new(n(1, 0.0) as usize);
    if let Some(q) = a.get(6).filter(|q| *q != "light") { u.find = q.clone(); u.typing = true }
    let k = cfg::Cfg::open(&std::env::temp_dir().join("gd-settings-picture"), None); lang::choose(&k);
    let t = std::time::Instant::now(); u.draw(&mut c, w, h, &f, &k, dark); println!("{:.1} ms", t.elapsed().as_secs_f32() * 1000.0);
    c.save(&a[2]);
}
fn desk(a: &[String], w: &code::World) {
    let (wall, folder) = (gfx::decode(&std::fs::read(&a[2]).unwrap()).unwrap(), std::path::PathBuf::from(&a[1]));
    let mut c = gfx::Canvas::new(1920.0, 1080.0, 1.0);
    c.image(&wall, 0.0, 0.0, 1920.0, 1080.0, 0.0, false, 1.0);
    let mut soft = c.px.clone(); gfx::blur(&mut soft, 18);
    let k = cfg::Cfg::open(&folder.join(".gd"), None);
    let look = fence::Look::from(&k, w.dark);
    let (mut x, mut y) = (30.0, 30.0);
    for g in fence::organize(&k, &[folder], true) {
        let f = fence::Fence::new(g, &k); if f.items.is_empty() { continue }
        if y + f.height() > 1060.0 { y = 30.0; x += 402.0 }
        c.ox = x; c.oy = y; c.shadow(0.0, 0.0, f.w, f.height(), look.radius, 14.0, 0.4);
        let glass = gfx::shrink(&soft, x as u32, y as u32, f.w as u32, f.height() as u32, f.w as u32, f.height() as u32);
        f.draw(&mut c, &look, Some(&glass), &Default::default()); y += f.height() + 22.0;
    }
    let (mut x, mut y) = (1570.0, 30.0);
    for (id, _, d) in info::builtin() {
        if y + d.h > 1060.0 { y = 30.0; x -= 352.0 }
        let mut wg = code::Widget::new(d, Rc::new(code::NoNet)); wg.ours = true; wg.run(w, None);
        if let Some(e) = &wg.error { println!("{id}: {e}") }
        let mut t = gfx::Canvas::new(wg.d.w, wg.d.h, 1.0); wg.draw(&mut t, w);
        c.ox = x; c.oy = y; c.shadow(0.0, 0.0, wg.d.w, wg.d.h, 24.0, 14.0, 0.4);
        c.px.draw_pixmap(x as i32, y as i32, t.px.as_ref(), &Default::default(), tiny_skia::Transform::identity(), None); y += wg.d.h + 22.0;
    }
    c.save(&a[3]);
}

/// Draws one of the windows with a page: --sheet NAME WALLPAPER OUT.png [W H SCALE] [what to do first, like down:100,200]
fn sheets(a: &[String], dark: bool) {
    use sheet::*;
    let wall = std::fs::read(&a[2]).ok().and_then(|b| gfx::decode(&b)); let cfg = cfg::Cfg::default(); let world = code::World { cfg: info::sample(), ..code::World::sample(dark) };
    let mut s: Box<dyn Sheet> = match a[1].as_str() { "code" => Box::new(editor::Editor::fresh("hello")), "share" => Box::new(maker::Share::new(maker::start("clock"), "Stapc")), "welcome" => Box::new(news::News::new(0, "Win + Space")), "keys" => Box::new(news::News::new(1, "Win + Space")), "cleanup" | "organize" => { let q = |p: &str, n: &str, t: &str, s: u64| tidy::Entry { path: p.into(), name: n.into(), to: t.into(), note: "3 weeks old".into(), size: s << 20, on: t != "big" }; let c = a[1] == "cleanup"; let l = if c { vec![q("a", "Screenshot 2026-11-02.png", "shots", 2), q("b", "Screenshot 2026-11-03.png", "shots", 3), q("c", "SteamSetup.exe", "installers", 120), q("d", "game-demo.zip", "big", 2300)] } else { vec![q("a", "Budget.xlsx", "cat.docs", 1), q("b", "Blender.lnk", "cat.apps", 1)] }; Box::new(tidy::Tidy::new(if c { tidy::Kind::Cleanup } else { tidy::Kind::Organize }, l, vec![("cat.apps".into(), "Apps & Shortcuts".into()), ("cat.docs".into(), "Documents".into())], true, false)) } n if n.starts_with("make:") => Box::new(maker::Maker::new(maker::start(&n[5..]), "")), n => { let mut m = market::Market::new(n != "terms"); if let Some(i) = n.strip_prefix("market:") { m.show(i) } Box::new(m) } };
    let host = Host { dark, accent: ui::accent(&cfg), cfg: &cfg, icon: &|_| None, wall: wall.as_ref(), net: std::rc::Rc::new(code::NoNet), world: &world };
    let n: Vec<f32> = a[4..].iter().filter_map(|x| x.parse().ok()).collect(); let z = s.size(); let (w, h, k) = (*n.first().unwrap_or(&z[0]), *n.get(1).unwrap_or(&z[1]), *n.get(2).unwrap_or(&1.0));
    let mut c = gfx::Canvas::new(w, h, k); s.draw(&mut c, w, h, &host);
    for _ in 0..8 { s.on(Ev::Tick, &host); } s.draw(&mut gfx::Canvas::new(w, h, k), w, h, &host);
    for t in &a[4..] {
        let p: Vec<f32> = t.split_once(':').map(|x| x.1.split(',').filter_map(|v| v.parse().ok()).collect()).unwrap_or_default();
        match t.split(':').next().unwrap_or("") { "click" => { for v in [Ev::Over(p[0], p[1]), Ev::Down(p[0], p[1], false), Ev::Up(p[0], p[1])] { println!("{:?}", s.on(v, &host)) } } "drag" => { s.on(Ev::Over(p[0], p[1]), &host); s.on(Ev::Down(p[0], p[1], false), &host); for i in 1..=10 { let t = i as f32 / 10.0; s.on(Ev::Drag(p[0] + (p[2] - p[0]) * t, p[1] + (p[3] - p[1]) * t), &host); } if p.len() < 5 { s.on(Ev::Up(p[2], p[3]), &host); } } "over" => { s.on(Ev::Over(p[0], p[1]), &host); } "wheel" => { s.on(Ev::Wheel(p[0], p[1], p[2]), &host); } "type" => { for l in t[5..].chars() { s.on(Ev::Letter(l), &host); } } _ => continue }
        for _ in 0..12 { s.on(Ev::Tick, &host); } s.draw(&mut gfx::Canvas::new(w, h, k), w, h, &host);
    }
    for _ in 0..12 { s.on(Ev::Tick, &host); } let mut c = gfx::Canvas::new(w, h, k); s.draw(&mut c, w, h, &host); c.save(&a[3]);
}

/// For translating: every word the windows show that a language doesn't have yet.
#[cfg(not(windows))]
fn words(l: &str) {
    let mut c = cfg::Cfg::default(); c.set("Language", l); lang::choose(&c); lang::MISSING.lock().unwrap().clear();
    let f = ui::sample(|_, _| None); ui::pages(&f, &c); for k in ["DockEdge", "DockShow", "DockTaskbar", "DockEffect", "DockLook", "DockIconStyle", "MenuBarLook", "MenuBarIsland", "MenuBarBattery", "corner0", "GlassStyle", "LiquidKind", "WidgetLook", "DockStackView", "DockIconPack", "ClockStyle"] { for o in ui::options(k) { lang::t(o.1); } }
    for n in ["welcome", "keys", "cleanup", "organize", "market", "market:catch-the-star", "terms", "share", "code", "make:clock"] { sheets(&["--sheet".into(), n.into(), "".into(), "/tmp/w.png".into()], true) }
    let mut l: Vec<String> = lang::MISSING.lock().unwrap().iter().cloned().collect(); l.sort(); for w in l { println!("{}", w.replace('\n', "\\n")) }
}
