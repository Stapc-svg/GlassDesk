#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]
mod bar; mod bay; mod cfg; mod code; mod dock; mod edit; mod editor; mod fence; mod gfx; mod glass; mod info; mod lang; mod maker; mod player; mod help; mod options; mod tocode; mod market; mod menu; mod news; mod scenes; mod sheet; mod sound; mod tidy; mod ui; mod themes;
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
        // glassdesk --pack CODE.js OUT.glasswidget: a widget's file from its code
        Some("--pack") => { let t = std::fs::read_to_string(&a[1]).unwrap().replace('\r', ""); let d = code::Design::inspect(&t).unwrap_or_else(|e| panic!("{}: {e}", a[1])); std::fs::write(&a[2], code::Design { code: t, ..d }.write()).unwrap() }
        Some("--film") => film(&a, dark),
        Some("--tocode") => { let d = match std::fs::read_to_string(&a[1]) { Ok(t) => code::Design::parse(&t).unwrap(), Err(_) => maker::start(&a[1]) }; std::fs::write(&a[2], tocode::write(&d)).unwrap(); if let Some(f) = a.get(3) { std::fs::write(f, d.write()).unwrap() } }
        Some("--desk") => desk(&a, &w),
        Some("--sizes") => sizes(&a, dark),
        Some("--dock") => dock(&a, dark),
        Some("--view") => view(&a, dark),
        Some("--settings") => settings(&a, dark),
        Some("--sheet") => sheets(&a, dark),
        #[cfg(not(windows))] Some("--menu") => menus(&a, dark),
        #[cfg(not(windows))] Some("--words") => words(&a[1]),
        _ => start(),
    }
}
#[cfg(not(windows))]
fn start() { println!("GlassDesk runs on Windows for now. For tests: --draw and --desk.") }
#[cfg(windows)]
fn start() {
    let test = std::env::var_os("GLASSDESK_HOME").filter(|h| !h.is_empty()).map(std::path::PathBuf::from);
    let user = std::env::var("USERNAME").unwrap_or_default();
    let has = |w: &str| std::env::args().any(|a| a == w); let again = if has("--again") { if has("frozen") { "frozen" } else { "crash" } } else { "" }; let quiet = has("--startup") || !again.is_empty(); let data = os::folder(&windows::Win32::UI::Shell::FOLDERID_RoamingAppData).unwrap_or_default();
    let home = test.clone().unwrap_or(data.join("GlassDesk")); let wait = |name: &str| { for _ in 0..80 { if !os::there(name) { return true } std::thread::sleep(std::time::Duration::from_millis(100)) } false }; let close = || os::tell("GlassDeskRust", windows::Win32::UI::WindowsAndMessaging::WM_CLOSE);
    // the installer closes the app before it changes it, and puts the taskbar and the desktop icons back when it goes
    if has("--exit") || has("--restore") { close(); wait("GlassDesk_Main"); if has("--restore") { let _ = os::startup_set(false); win::restore(&home) } return }
    // it started itself again: the old one is just closing
    if !again.is_empty() { wait("GlassDesk_Main"); }
    // started a second time: the first one opens its settings
    if !os::alone("GlassDesk_Main") { if !quiet { os::tell("GlassDeskRust", win::WM_SETTINGS) } return }
    // an older GlassDesk is still open: a test version, or the C# one. It closes, and this one takes over
    if os::there("GlassDesk_Rust") { close(); wait("GlassDesk_Rust"); }
    if test.is_none() {
        let old = format!("GlassDesk_SingleInstance_{user}"); if os::there(&old) { os::signal(&format!("GlassDesk_Exit_{user}")); if !wait(&old) { os::message(Default::default(), "GlassDesk", "An older GlassDesk is still open. Close it first: right-click its icon next to the clock and choose Exit. Then open this one again."); return } }
        os::alone(&old);
    }
    os::alone("GlassDesk_Rust");
    // everything people had in the C# version, or in a test version
    let moved = win::move_in(&home, test.is_none().then(|| data.join("GlassDesk Rust")).as_deref());
    if moved && test.is_none() { os::old_startup() }
    win::run(home, !quiet && test.is_none(), moved, again);
}
/// The internet for test pictures: a file with { "a part of the address": the answer }.
struct Canned(serde_json::Value);
impl code::Net for Canned { fn load(&self, u: &str, _: f32) -> Option<String> { self.0.as_object()?.iter().find(|(k, _)| u.contains(k.as_str())).map(|(_, v)| v.to_string()) } fn error(&self, _: &str) -> Option<String> { None } fn picture(&self, _: &str, _: f32) -> Option<Rc<tiny_skia::Pixmap>> { scenes::photo("sunset").map(Rc::new) } }
/// glassdesk --film FILE OUT.raw SCALE FPS STEPS… [net=FILE] [light]: a widget that moves, picture by picture, for tests. FILE: .glasswidget, .js, or the name of a built-in one.
/// Steps: wait:MS  over:X,Y  move:X,Y,MS (the mouse glides there)  click:X,Y  drag:X,Y,X,Y,MS  wheel:X,Y,BY  say:WORDS (the answer to ask()).
fn film(a: &[String], dark: bool) {
    use code::{Did, Mouse}; use std::io::Write;
    let ours = info::builtin().into_iter().find(|d| d.0 == a[1]); let own = ours.is_some(); let d = match ours { Some(d) => d.2, None => { let t = std::fs::read_to_string(&a[1]).unwrap(); if a[1].ends_with(".js") { let i = code::Design::inspect(&t).unwrap(); code::Design { code: t, ..i } } else { code::Design::parse(&t).unwrap() } } };
    let (s, fps): (f32, f64) = (a[3].parse().unwrap(), a[4].parse().unwrap()); let net = a.iter().find_map(|x| x.strip_prefix("net=")).map(|f| serde_json::from_str(&std::fs::read_to_string(f).unwrap()).unwrap()).unwrap_or(serde_json::Value::Null);
    let now = a.iter().find_map(|x| x.strip_prefix("now=")).and_then(|x| x.parse().ok()).unwrap_or(1792662060000); let mut w = code::World { sample: false, still: false, now: Some(now), cfg: info::sample(), clock24: a.iter().any(|x| x == "h24"), ..code::World::sample(dark) }; if own { w.cfg["same"] = false.into(); } for l in a { if let Some((k, v)) = l.strip_prefix("cfg.").and_then(|l| l.split_once('=')) { w.cfg[k] = serde_json::from_str(v).unwrap_or(v.into()) } } let mut d = d; if let Some((id, k)) = own.then(|| a.iter().find_map(|x| x.strip_prefix("size="))).flatten().map(|k| (a[1].clone(), k)) { if let Some((ww, hh)) = info::size(&id, k) { d.w = ww; d.h = hh } } let mut x = code::Widget::new(d, Rc::new(Canned(net))); x.ours = own;
    let mut track = std::io::BufWriter::new(std::fs::File::create(format!("{}.mouse", a[2])).unwrap()); let mut code_ms = 0f32; let (mut t, mut film, mut n, mut cost, mut most, mut runs) = (0f64, std::io::BufWriter::new(std::fs::File::create(&a[2]).unwrap()), 0, 0f32, 0f32, 0); let step = 1000.0 / fps; x.clock = Some(0.0); let c0 = std::time::Instant::now(); x.run(&w, None); println!("first {:.1} ms", c0.elapsed().as_secs_f32() * 1000.0); let mut due = x.wants().map(|d| d as f64); let mut every = 1000.0f64;
    let mut shot = |x: &mut code::Widget, w: &mut code::World, t: &mut f64, did: Option<Did>| {
        x.clock = Some(*t); let c0 = std::time::Instant::now(); let mut new = false;
        if let Some(d) = did { x.go(None, d); new = true } else if *t >= every { every += 1000.0 * x.d.refresh.max(1.0) as f64; let mut w = w.clone(); w.now = Some(now + *t as i64); x.run(&w, None); new = true } else if due.is_some_and(|d| *t >= d - 1.0) { if !x.only_fades() { x.frame() } new = true } if new { due = x.wants().map(|d| *t + d as f64) }
        let c1 = c0.elapsed().as_secs_f32() * 1000.0; if new { code_ms += c1 } let mut c = gfx::Canvas::new(x.d.w, x.d.h, s); x.draw(&mut c, w); let q = c0.elapsed().as_secs_f32() * 1000.0; if new { cost += q; most = most.max(q); runs += 1 } film.write_all(c.px.data()).unwrap(); { let m = x.mouse.map_or((-99.0, -99.0, 0), |m| (m.at.0, m.at.1, m.down as i32)); writeln!(track, "{:.1} {:.1} {}", m.0 * s, m.1 * s, m.2).unwrap(); } if n == 0 { println!("size {}x{}", c.px.width(), c.px.height()) } n += 1; *t += step;
        for l in &x.log { println!("{:.0}: {l}", *t) } if let Some(e) = &x.error { println!("{:.0}: {e}", *t) } let acts = std::mem::take(&mut *x.acts.borrow_mut()); if !acts.is_empty() { println!("{:.0}: {acts:?}", *t) } for (k, v) in acts { if k == "todo" { w.cfg[k] = v.into(); x.run(w, None); due = x.wants().map(|d| *t + d as f64) } }
    };
    for q in &a[5..] {
        let p: Vec<f32> = q.split_once(':').map(|x| x.1.split(',').filter_map(|v| v.parse().ok()).collect()).unwrap_or_default();
        match q.split(':').next().unwrap_or("") {
            "wait" => { let end = t + p[0] as f64; while t < end { shot(&mut x, &mut w, &mut t, None) } }
            "over" => { let old = x.mouse.map(|m| m.at); x.mouse = (p[0] >= 0.0).then_some(Mouse { at: (p[0], p[1]), from: (-1.0, -1.0), down: false }); let go = x.cares(old, x.mouse.map(|m| m.at)); shot(&mut x, &mut w, &mut t, go.then_some(Did::Nothing)) }
            "move" => { let from = x.mouse.map_or((x.d.w + 40.0, x.d.h + 40.0), |m| m.at); let n = (p[2] as f64 / step).ceil() as i32; for i in 1..=n { let k = i as f32 / n as f32; let k = k * k * (3.0 - 2.0 * k); let at = (from.0 + (p[0] - from.0) * k, from.1 + (p[1] - from.1) * k); let old = x.mouse.map(|m| m.at); x.mouse = Some(Mouse { at, from: (-1.0, -1.0), down: false }); let go = x.cares(old, Some(at)); shot(&mut x, &mut w, &mut t, go.then_some(Did::Nothing)) } }
            "click" => { let at = (p[0], p[1]); x.mouse = Some(Mouse { at, from: at, down: true }); for i in 0..5 { shot(&mut x, &mut w, &mut t, (i == 0).then_some(Did::Nothing)) } let drag = x.grabs(at.0, at.1); if drag { shot(&mut x, &mut w, &mut t, Some(Did::Grab(at.0, at.1))) } x.mouse = Some(Mouse { at, from: at, down: false }); shot(&mut x, &mut w, &mut t, Some(if drag { Did::Drop(at.0, at.1) } else { Did::Tap(at.0, at.1) })) }
            "drag" => { let (from, to) = ((p[0], p[1]), (p[2], p[3])); x.mouse = Some(Mouse { at: from, from, down: true }); println!("grabs: {}", x.grabs(from.0, from.1)); shot(&mut x, &mut w, &mut t, Some(Did::Grab(from.0, from.1))); let n = (p[4] as f64 / step).ceil() as i32; for i in 1..=n { let k = i as f32 / n as f32; let k = k * k * (3.0 - 2.0 * k); let at = (from.0 + (to.0 - from.0) * k, from.1 + (to.1 - from.1) * k); x.mouse = Some(Mouse { at, from, down: true }); shot(&mut x, &mut w, &mut t, Some(Did::Pull(at.0, at.1))) } x.mouse = Some(Mouse { at: to, from, down: false }); shot(&mut x, &mut w, &mut t, Some(Did::Drop(to.0, to.1))) }
            "wheel" => shot(&mut x, &mut w, &mut t, Some(Did::Wheel(p[0], p[1], p[2]))), "say" => shot(&mut x, &mut w, &mut t, Some(Did::Answer(&q[4..]))), _ => {}
        }
    }
    println!("{n} pictures, {runs} new ones: {:.2} ms each ({:.2} for the code), {most:.2} at most", cost / runs.max(1) as f32, code_ms / runs.max(1) as f32);
}
/// glassdesk --sizes WALLPAPER OUT.png [light]: the clock, the calendar and the weather in every size, and on glass, for tests.
fn sizes(a: &[String], dark: bool) {
    let wall = gfx::decode(&std::fs::read(&a[1]).unwrap()).unwrap(); let mut c = gfx::Canvas::new(1640.0, 1180.0, 1.0); c.image(&wall, 0.0, 0.0, 1640.0, 1180.0, 0.0, false, 1.0); let mut soft = c.px.clone(); gfx::blur(&mut soft, 18);
    let k = cfg::Cfg::default(); let look = fence::Look::from(&k, dark); let mut y = 20.0;
    let one = |c: &mut gfx::Canvas, id: &str, kind: &str, x: f32, y: f32, scene: Option<gfx_scene>, hour: i64, code: i64| {
        let mut d = info::builtin().into_iter().find(|q| q.0 == id).unwrap().2; if let Some((w, h)) = info::size(id, kind) { d.w = w; d.h = h } let (w, h) = (d.w, d.h);
        let mut s = info::sample(); s["events"] = serde_json::json!([{ "day": "2026-10-22", "time": "15:30", "title": "Team call" }, { "day": "2026-10-24", "time": "", "title": "Mom's birthday" }]); s["forecast"]["code"] = code.into(); s["forecast"]["day"] = (hour < 19).into(); if let Some(q) = &scene { s["look"] = "glass".into(); s["scene"] = match q { gfx_scene::Photo => "photo".into(), gfx_scene::Sky => "sky".into() } }
        let w0 = code::World { now: Some(1792662060000 + (hour - 9) * 3600_000), cfg: s, clock24: true, ..code::World::sample(dark) }; let w0 = code::World { sample: false, ..w0 };
        let mut g = code::Widget::new(d, Rc::new(code::NoNet)); g.ours = true;
        if let Some(q) = scene { let mut pic = gfx::shrink(&soft, x as u32, y as u32, w as u32, h as u32, w as u32, h as u32); let (from, to, p) = if id == "clock" { match q { gfx_scene::Photo => (0.4, 0.86, Some(scenes::cover(&scenes::photo(scenes::photo_name(hour as u32)).unwrap(), w as u32, h as u32))), gfx_scene::Sky => (1.0, 2.0, Some(scenes::sky(hour as f32, w as u32, h as u32))) } } else { (0.3, 0.62, Some(scenes::weather(scenes::kind(code, hour < 19), w as u32, h as u32))) };
            let a = gfx::readable(&pic, dark, 0.4); let mut t = gfx::Canvas { px: pic, s: 1.0, ox: 0.0, oy: 0.0 }; t.rect(0.0, 0.0, w, h, 0.0, &gfx::Brush::across(vec![gfx::alpha(look.ends[0], a * 0.85), gfx::alpha(look.ends[1], a)], 90.0, 0.0, 0.0, w, h)); pic = t.px; if let Some(p) = p { scenes::over(&mut pic, p, from, to) } g.glass = Some(code::Glassy { back: Some(glass::Back { pic: Rc::new(pic), done: true }), look: look.clone(), same: false, on: false }) }
        g.run(&w0, None); if let Some(e) = &g.error { println!("{id} {kind}: {e}") } let mut t = gfx::Canvas::new(w, h, 1.0); g.draw(&mut t, &w0); c.px.draw_pixmap(x as i32, y as i32, t.px.as_ref(), &Default::default(), tiny_skia::Transform::identity(), None);
    };
    for id in ["clock", "calendar", "weather"] { let mut x = 20.0; for kind in ["small", "medium", "large"] { one(&mut c, id, kind, x, y, None, 9, 2); x += info::size(id, kind).unwrap().0 + 20.0 } y += 380.0 }
    use gfx_scene::{Photo, Sky}; for (i, (q, h)) in [(Photo, 7), (Photo, 12), (Photo, 18), (Photo, 23), (Sky, 6), (Sky, 13), (Sky, 22)].into_iter().enumerate() { one(&mut c, "clock", "medium", 950.0, 20.0 + 162.0 * i as f32, Some(q), h, 0) }
    for (i, (h, code)) in [(9, 2), (13, 73), (22, 0)].into_iter().enumerate() { one(&mut c, "weather", "large", if i == 2 { 1290.0 } else { 1290.0 }, 20.0 + 335.0 * i as f32, Some(Photo), h, code) }
    c.save(&a[2]);
}
#[allow(non_camel_case_types)] enum gfx_scene { Photo, Sky }
/// Settings for a test picture, as name=value.
fn made_up(a: &[String]) -> cfg::Cfg { let mut k = cfg::Cfg::default(); for l in a { if let Some((n, v)) = l.split_once('=') { if n == "look" { if let Some(t) = themes::find(v) { t.apply(&mut k) } } else { k.set(n, v) } } } k }
/// glassdesk --view search|apps|control WALLPAPER OUT.png [WORDS] [light]: the windows that open over everything, for tests.
fn view(a: &[String], dark: bool) {
    use views::{Env, View};
    let wall = gfx::decode(&std::fs::read(&a[2]).unwrap()).unwrap(); let k = made_up(a); let st = dock::Style::from(&k, dark);
    if a[1] == "bar" {
        let mut c = gfx::Canvas::new(1600.0, 170.0, 1.0); c.image(&wall, 0.0, 0.0, 1600.0, 170.0, 0.0, false, 1.0); let g = glass::Wall::from(&c.px, (1600.0, 170.0), true);
        for (n, l) in ["auto", "light", "clear", "black"].iter().enumerate() { let mut k = k.clone(); k.set("MenuBarLook", l); let mut d = bar::sample(); if n == 2 { d["island"] = "pill".into() } c.oy = 42.0 * n as f32; let st = bar::style(&k, dark); let g = g.back((1600.0, 170.0), [0.0, c.oy, 1600.0, 28.0], &st.base, 0.0, 1.0, true); bar::draw(&mut c, &st, 1600.0, 28.0, Some(&g), &d, &|_| None, None); }
        return c.save(&a[3]);
    }
    let mut v: Box<dyn View> = match a[1].as_str() { "fan" => Box::new(views::Fan::new((0..8).map(|i| (["Holiday.jpg", "Budget 2026.xlsx", "clip.mp4", "Report final version.docx", "notes.txt", "SteamSetup.exe", "song.mp3", "page.pdf"][i].to_string(), format!("f{i}"))).collect(), Some("x".into()), 7, 0, true)), "search" => Box::new(views::Search::new(views::sample(), a.get(4).map(String::as_str).unwrap_or(""))), "apps" => Box::new(views::Apps::new(views::sample(), 960.0, 640.0)), "side" => { let mut v = views::Side::new(1000.0); let w = code::World { now: Some(1792662060000), cfg: { let mut c = info::sample(); c["same"] = true.into(); c }, ..code::World::sample(dark) }; let look = fence::Look::from(&made_up(a), dark); v.pictures(info::builtin().into_iter().filter(|d| "clock calendar weather system music todo".contains(&d.0)).map(|(id, _, d)| { let mut x = code::Widget::new(d, Rc::new(code::NoNet)); x.ours = true; x.glass = Some(code::Glassy { back: None, look: look.clone(), same: true, on: true }); x.run(&w, None); let mut t = gfx::Canvas::new(x.d.w, x.d.h, 340.0 / x.d.w); x.draw(&mut t, &w); (id, Rc::new(t.px), 340.0, x.d.h * 340.0 / x.d.w) }).collect()); std::thread::sleep(std::time::Duration::from_millis(300)); Box::new(v) } _ => Box::new(views::Control::default()) };
    let (w, h) = v.size(); let mut c = gfx::Canvas::new(w, h, 1.0); c.image(&wall, 0.0, 0.0, w, h, 0.0, false, 1.0); let wall = glass::Wall::from(&c.px, (w, h), true); let piece = |r: [f32; 4], round: f32| Some(wall.back((w, h), r, &st.base, round, 1.0, false));
    let d = serde_json::json!({ "wifi": true, "ssid": "Home", "bt": true, "dark": dark, "awake": false, "vol": 0.55, "bright": 0.7, "music": { "title": "Weekend Drive", "artist": "GlassDesk Radio", "playing": true } }); let mut d = d; let now = chrono::Utc::now().timestamp();
    d["notes"] = match a.iter().find_map(|x| x.strip_prefix("notes=")).unwrap_or("on") { "on" => serde_json::json!({ "state": "on", "list": [{ "id": 1, "app": "Mail", "aumid": "mail", "title": "Lunch on Friday?", "text": "Are you free around one? The new place near the office finally opened.", "when": now - 20 }, { "id": 2, "app": "הודעות", "aumid": "msg", "title": "אמא", "text": "מתי אתה חוזר הביתה?", "when": now - 540 }, { "id": 3, "app": "Backup", "aumid": "b", "title": "Backup finished", "text": "", "when": now - 7300 }, { "id": 4, "app": "Calendar", "aumid": "c", "title": "Dentist", "text": "Tomorrow at 9:30", "when": now - 90000 }, { "id": 5, "app": "Store", "aumid": "s", "title": "3 apps were updated", "text": "", "when": now - 99000 }, { "id": 6, "app": "Store", "aumid": "s", "title": "Another one", "text": "", "when": now - 99000 }] }), s => serde_json::json!({ "state": s }) };
    { let mut c = gfx::Canvas::new(w, h, 1.0); for _ in 0..3 { let t = std::time::Instant::now(); v.draw(&mut c, &Env { st: &st, icon: &|_| None, data: &d, glass: &|_, _| None, stamp: 0 }); println!("without glass {:.1} ms", t.elapsed().as_secs_f32() * 1000.0); } }
    let t = std::time::Instant::now();
    v.draw(&mut c, &Env { st: &st, icon: &|_| None, data: &d, glass: &piece, stamp: 0 });
    println!("{:.1} ms", t.elapsed().as_secs_f32() * 1000.0); c.save(&a[3]);
    let mut k = gfx::Canvas::new(w, h, 1.0); for _ in 0..3 { k.px.fill(tiny_skia::Color::TRANSPARENT); let t = std::time::Instant::now(); v.draw(&mut k, &Env { st: &st, icon: &|_| None, data: &d, glass: &piece, stamp: 1 }); println!("kept {:.1} ms", t.elapsed().as_secs_f32() * 1000.0); } k.save(&format!("{}.kept.png", a[3]));
}
/// glassdesk --menu WALLPAPER OUT.png [name=value …] [light]: the tray icon's menu, for tests.
#[cfg(not(windows))]
fn menus(a: &[String], dark: bool) {
    let k = made_up(a); lang::choose(&k); let l = fence::Look::from(&k, dark); let wall = gfx::decode(&std::fs::read(&a[1]).unwrap()).unwrap(); let mut c = gfx::Canvas::new(760.0, 760.0, 1.0); c.image(&wall, 0.0, 0.0, 760.0, 760.0, 0.0, false, 1.0); let g = glass::Wall::from(&c.px, (760.0, 760.0), true);
    let mut m = menu::Sheet::new(menu::sample(), 740.0); m.at = Some(3); let n = m.lines.iter().position(|l| l.sub.is_some()).unwrap(); let s = menu::Sheet::new(m.lines[n].sub.clone().unwrap(), 700.0);
    let mut one = |s: &menu::Sheet, x: f32, y: f32, open: Option<usize>| { let r = menu::Sheet::round(&l); let b = g.back((760.0, 760.0), [x, y, s.w, s.h], &l, r, 1.0, false); (c.ox, c.oy) = (x, y); c.shadow(0.0, 0.0, s.w, s.h, r, 14.0, 0.4); let t = std::time::Instant::now(); s.draw(&mut c, &l, Some(&b), open); println!("{:.1} ms", t.elapsed().as_secs_f32() * 1000.0) };
    one(&m, 40.0, 10.0, Some(n)); let r = m.row(n); one(&s, 40.0 + m.w - 4.0, 10.0 + r[1] - 6.0, None); c.save(&a[2]);
}
/// glassdesk --dock WALLPAPER OUT.png MOUSE [name=value …] [light]: the dock with made-up apps, for tests.
fn dock(a: &[String], dark: bool) {
    let k = made_up(a); let z = k.num("s", 1.0) as f32; let (cw, ch) = (1600.0, 420.0);
    let wall = gfx::decode(&std::fs::read(&a[1]).unwrap()).unwrap();
    let st = dock::Style::from(&k, dark); let mut d = dock::Dock::new(dock::sample(), &k); d.away = 0.0;
    let (w, h) = d.window(); let mut c = gfx::Canvas::new(cw, ch, z); c.image(&wall, 0.0, -480.0, cw, 900.0, 0.0, false, 1.0);
    let wall = glass::Wall::from(&c.px, (cw * z, ch * z), true);
    let m: f32 = a[3].parse().unwrap_or(-1.0); if m >= 0.0 { d.mouse = Some(if d.flat() { (m, h - 30.0) } else { (30.0, m) }); for _ in 0..60 { std::thread::sleep(std::time::Duration::from_millis(12)); d.step(); } d.hover = d.mouse.and_then(|m| d.at(m.0, m.1)); }
    let mut t = std::collections::HashMap::new(); let now = std::time::Instant::now();
    for i in &d.items { let p = dock::Tile::make((d.size * d.rest(i) * z).round() as u32, d.most, |px| match i.kind { dock::Kind::App => { let mut q = gfx::Canvas::new(64.0, 64.0, 2.0); q.icon(match i.name.as_str() { "File Explorer" => "folder", "Browser" => "globe", "Music" => "music", "Mail" => "mail", "Photos" => "photo", _ => "chip" }, 4.0, 4.0, 56.0, &gfx::hex(["#0A84FF", "#30B0C7", "#FF375F", "#5E5CE6", "#FF9F0A"][i.name.len() % 5]).unwrap().into()); dock::tile(Some(&q.px), &i.name, &st, px) } dock::Kind::Widget => dock::widget_tile(i, &st, &dock::data(&code::World::sample(dark), &info::sample()["net"]), px, d.flat()), _ => dock::special(i, &st, px, &[]) }); t.insert(i.key(), p); } println!("tiles {:.1} ms", now.elapsed().as_secs_f32() * 1000.0);
    c.ox = ((cw - w) / 2.0).max(0.0); c.oy = ch - h;
    let (b, _) = d.places(); let px = |v: f32| (v * z).round(); let now = std::time::Instant::now(); let strip = glass::Strip::wall(&wall, (cw * z, ch * z), [px(c.ox), px(b[1] + c.oy), px(w), px(b[3])], &st.base, z, String::new()); println!("strip {:.1} ms", now.elapsed().as_secs_f32() * 1000.0);
    let now = std::time::Instant::now(); let g = match &strip { Some(q) => q.cut(px(b[0]) as i32, px(b[2]) as u32, st.radius * z, z, &st.base), None => wall.back((cw * z, ch * z), [px(b[0] + c.ox), px(b[1] + c.oy), px(b[2]), px(b[3])], &st.base, st.radius * z, z, false) }; println!("glass {:.1} ms", now.elapsed().as_secs_f32() * 1000.0);
    let now = std::time::Instant::now(); if k.on("prof", false) { let q = d.places().0; let t0 = std::time::Instant::now(); st.base.fill(&mut c, q, st.radius, Some(&g), None); let t1 = std::time::Instant::now(); st.base.edge(&mut c, q, st.radius); let t2 = std::time::Instant::now(); d.draw(&mut c, &st, None, &t); println!("fill {:?} edge {:?} all without glass {:?}", t1 - t0, t2 - t1, t2.elapsed()) } d.draw(&mut c, &st, Some(&g), &t); println!("draw {:.1} ms", now.elapsed().as_secs_f32() * 1000.0);
    // how smooth the places are: the mouse comes, goes along, and leaves; an app opens and closes
    if k.on("film", false) { let mut last: Vec<f32> = vec![]; let mut worst = 0f32; for f in 0..260 { std::thread::sleep(std::time::Duration::from_millis(8)); d.mouse = (20..150).contains(&f).then_some((120.0 + (f as f32 - 20.0) * 5.0, h - 30.0)); if f == 170 { let mut i = dock::Item::new(dock::Kind::App, "new", "New"); i.shown = 0.02; d.items.insert(4, i) } if f == 215 { d.items[4].gone = true } let n = d.items.len(); d.step(); let (ww, _) = d.window(); let l: Vec<f32> = d.places().1.iter().map(|r| r[0] - ww / 2.0).collect(); if last.len() == l.len() && n == l.len() { let j = l.iter().zip(&last).map(|(a, b)| (a - b).abs()).fold(0.0, f32::max); if j > worst { worst = j; println!("frame {f}: {j:.1}") } } last = l } println!("biggest step {worst:.1}") }
    c.save(&a[2]);
}
/// A soft wallpaper behind a window in the middle of a screen.
fn behind(file: &str, w: f32, h: f32) -> Option<tiny_skia::Pixmap> { let b = gfx::decode(&std::fs::read(file).ok()?)?; Some(glass::Wall::from(&b, (1920.0, 1080.0), false).blurred((480.0, 270.0), [(1920.0 - w) / 8.0, (1080.0 - h) / 8.0, w / 4.0, h / 4.0])) }
fn settings(a: &[String], dark: bool) {
    let n = |i: usize, d: f32| a.get(i).and_then(|v| v.parse().ok()).unwrap_or(d);
    let (w, h, s) = (n(3, 900.0), n(4, 660.0), n(5, 1.0));
    let mut c = gfx::Canvas::new(w, h, s);
    let f = ui::sample(|d, _| Some(Rc::new(info::picture(d, true, dark, s))));
    let mut u = ui::Ui::new(n(1, 0.0) as usize);
    if let Some(q) = a.get(6).filter(|q| *q != "light" && !q.contains('=')) { u.find = q.clone(); u.typing = true }
    let mut k = cfg::Cfg::open(&std::env::temp_dir().join("gd-settings-picture"), None); for l in a { if let Some((n, v)) = l.split_once('=') { k.set(n, v) } } lang::choose(&k);
    let look = fence::Look::from(&k, dark); let soft = behind("/tmp/ad/wall.png", w, h);
    u.draw(&mut c, w, h, &f, &k, &look, soft.as_ref()); let t = std::time::Instant::now(); u.draw(&mut c, w, h, &f, &k, &look, soft.as_ref()); println!("{:.1} ms", t.elapsed().as_secs_f32() * 1000.0);
    c.save(&a[2]);
}
fn desk(a: &[String], w: &code::World) {
    let (wall, folder) = (gfx::decode(&std::fs::read(&a[2]).unwrap()).unwrap(), std::path::PathBuf::from(&a[1]));
    let mut c = gfx::Canvas::new(1920.0, 1080.0, 1.0);
    c.image(&wall, 0.0, 0.0, 1920.0, 1080.0, 0.0, false, 1.0);
    let t = std::time::Instant::now(); let wall = glass::Wall::from(&c.px, (1920.0, 1080.0), true); println!("wallpaper {:.1} ms", t.elapsed().as_secs_f32() * 1000.0);
    let mut k = cfg::Cfg::open(&folder.join(".gd"), None); for l in a { if let Some((n, v)) = l.split_once('=') { if n == "look" { if let Some(t) = themes::find(v) { t.apply(&mut k) } } else { k.set(n, v) } } }
    let look = fence::Look::from(&k, w.dark); let piece = |r: [f32; 4]| wall.back((1920.0, 1080.0), r, &look, look.radius, 1.0, false);
    let (mut x, mut y) = (30.0, 30.0);
    for g in fence::organize(&k, &[folder], true) {
        let f = fence::Fence::new(g, &k); if f.items.is_empty() { continue }
        if y + f.height() > 1060.0 { y = 30.0; x += 402.0 }
        c.ox = x; c.oy = y; c.shadow(0.0, 0.0, f.w, f.height(), look.radius, 14.0, 0.4);
        let t = std::time::Instant::now(); let glass = piece([x, y, f.w, f.height()]); println!("{} glass {:.1} ms", f.caption, t.elapsed().as_secs_f32() * 1000.0);
        f.draw(&mut c, &look, Some(&glass), &Default::default()); y += f.height() + 22.0;
    }
    let (mut x, mut y) = (1570.0, 30.0);
    for (id, _, d) in info::builtin() {
        if y + d.h > 1060.0 { y = 30.0; x -= 352.0 }
        let mut wg = code::Widget::new(d, Rc::new(code::NoNet)); wg.ours = true; let mut m = code::World { cfg: w.cfg.clone(), ..code::World::sample(w.dark) }; m.cfg["same"] = true.into(); m.cfg["look"] = "same".into(); wg.glass = Some(code::Glassy { back: Some(piece([x, y, wg.d.w, wg.d.h])), look: look.clone(), same: true, on: false }); wg.run(&m, None); let w = &m;
        if let Some(e) = &wg.error { println!("{id}: {e}") }
        let mut t = gfx::Canvas::new(wg.d.w, wg.d.h, 1.0); wg.draw(&mut t, w);
        c.ox = x; c.oy = y; c.shadow(0.0, 0.0, wg.d.w, wg.d.h, look.radius, 14.0, 0.4);
        c.px.draw_pixmap(x as i32, y as i32, t.px.as_ref(), &Default::default(), tiny_skia::Transform::identity(), None); y += wg.d.h + 22.0;
    }
    c.save(&a[3]);
}

/// Draws one of the windows with a page: --sheet NAME WALLPAPER OUT.png [W H SCALE] [what to do first, like down:100,200]
fn sheets(a: &[String], dark: bool) {
    use sheet::*;
    let wall = std::fs::read(&a[2]).ok().and_then(|b| gfx::decode(&b)); let cfg = made_up(a); lang::choose(&cfg); let world = code::World { cfg: info::sample(), sample: false, still: false, now: Some(1792662060000), ..code::World::sample(dark) };
    let mut s: Box<dyn Sheet> = match a[1].as_str() { "code" => Box::new(editor::Editor::fresh("hello")), q if q.starts_with("block:") => Box::new(maker::with(&q[6..])), "options" => { let d = code::Design::inspect(help::STARTS[5].3).unwrap(); Box::new(options::Options::new(d, "x", serde_json::json!({}))) } q if q.starts_with("code:") => { let mut p = q[5..].split(','); let mut s = editor::Editor::fresh(p.next().unwrap_or("hello")); if let Some(t) = p.next().and_then(|t| t.parse().ok()) { s.show(t) } Box::new(s) } "share" => Box::new(maker::Share::new(maker::start("clock"), "Stapc")), "welcome" => Box::new(news::News::new(0, "Win + Space")), "keys" => Box::new(news::News::new(1, "Win + Space")), "news" => Box::new(news::News::new(3, "")), "moved" | "movedbad" => { let mut n = news::News::new(2, ""); n.count = [7, 9, usize::from(a[1] == "movedbad") * 2]; Box::new(n) } "cleanup" | "organize" => { let q = |p: &str, n: &str, t: &str, s: u64| tidy::Entry { path: p.into(), name: n.into(), to: t.into(), note: "3 weeks old".into(), size: s << 20, on: t != "big" }; let c = a[1] == "cleanup"; let l = if c { vec![q("a", "Screenshot 2026-11-02.png", "shots", 2), q("b", "Screenshot 2026-11-03.png", "shots", 3), q("c", "SteamSetup.exe", "installers", 120), q("d", "game-demo.zip", "big", 2300)] } else { vec![q("a", "Budget.xlsx", "cat.docs", 1), q("b", "Blender.lnk", "cat.apps", 1)] }; Box::new(tidy::Tidy::new(if c { tidy::Kind::Cleanup } else { tidy::Kind::Organize }, l, vec![("cat.apps".into(), "Apps & Shortcuts".into()), ("cat.docs".into(), "Documents".into())], true, false)) } n if n.starts_with("make:") => Box::new(maker::Maker::new(maker::start(&n[5..]), "")), n => { let mut m = market::Market::new(n != "terms"); if let Some(i) = n.strip_prefix("market:") { m.show(i) } Box::new(m) } };
    let look = fence::Look::from(&cfg, dark); let z = s.size(); let soft = behind(&a[2], z[0], z[1]); let host = Host { dark, accent: look.accent, look: &look, behind: soft.as_ref(), cfg: &cfg, icon: &|_| None, wall: wall.as_ref(), net: std::rc::Rc::new(code::NoNet), world: &world };
    let n: Vec<f32> = a[4..].iter().filter_map(|x| x.parse().ok()).collect(); let z = s.size(); let (w, h, k) = (*n.first().unwrap_or(&z[0]), *n.get(1).unwrap_or(&z[1]), *n.get(2).unwrap_or(&1.0));
    let mut c = gfx::Canvas::new(w, h, k); s.draw(&mut c, w, h, &host);
    for _ in 0..8 { s.on(Ev::Tick, &host); } s.draw(&mut gfx::Canvas::new(w, h, k), w, h, &host);
    for t in &a[4..] {
        let p: Vec<f32> = t.split_once(':').map(|x| x.1.split(',').filter_map(|v| v.parse().ok()).collect()).unwrap_or_default();
        match t.split(':').next().unwrap_or("") { "click" => { for v in [Ev::Over(p[0], p[1]), Ev::Down(p[0], p[1], false), Ev::Up(p[0], p[1])] { println!("{:?}", s.on(v, &host)) } } "drag" => { s.on(Ev::Over(p[0], p[1]), &host); s.on(Ev::Down(p[0], p[1], false), &host); for i in 1..=10 { let t = i as f32 / 10.0; s.on(Ev::Drag(p[0] + (p[2] - p[0]) * t, p[1] + (p[3] - p[1]) * t), &host); } if p.len() < 5 { s.on(Ev::Up(p[2], p[3]), &host); } } "over" => { s.on(Ev::Over(p[0], p[1]), &host); } "wheel" => { s.on(Ev::Wheel(p[0], p[1], p[2]), &host); } "type" => { for l in t[5..].chars() { s.on(Ev::Letter(l), &host); } } "key" => { s.on(Ev::Key(p[0] as u32, p.get(1) == Some(&1.0), p.get(2) == Some(&1.0)), &host); } "twice" => { s.on(Ev::Twice(p[0], p[1]), &host); s.on(Ev::Up(p[0], p[1]), &host); }
            "ctrl" => { println!("{:?}", s.on(Ev::Ctrl(p[0], p[1]), &host)); if let Some(x) = p.get(2) { s.on(Ev::Drag(*x, p[1]), &host); s.on(Ev::Up(*x, p[1]), &host); } } "tell" => { let (k, v) = t[5..].split_once('=').unwrap(); s.tell(k, v, &host) }
            // lets it move for some time, painting only the part that changes, like on Windows
            "live" => { let t0 = std::time::Instant::now(); let (mut n, mut ms) = (0, 0.0); s.draw(&mut c, w, h, &host); while (t0.elapsed().as_millis() as f32) < p[0] { std::thread::sleep(std::time::Duration::from_millis(5)); if let Some(r) = s.step() { let t1 = std::time::Instant::now(); let mut q = gfx::Canvas::new(r[2], r[3], k); q.ox = -r[0]; q.oy = -r[1]; s.part(&mut q, &host); ms += t1.elapsed().as_secs_f32() * 1000.0; n += 1; c.px.draw_pixmap((r[0] * k) as i32, (r[1] * k) as i32, q.px.as_ref(), &Default::default(), Default::default(), None) } } println!("{n} pictures, {:.1} ms each", ms / n.max(1) as f32); if p.get(1) == Some(&1.0) { c.save(&a[3]); return } }
            _ => continue }
        for _ in 0..12 { s.on(Ev::Tick, &host); } s.draw(&mut gfx::Canvas::new(w, h, k), w, h, &host);
    }
    for _ in 0..12 { s.on(Ev::Tick, &host); } let mut c = gfx::Canvas::new(w, h, k); s.draw(&mut c, w, h, &host); c.save(&a[3]);
}

/// For translating: every word the windows show that a language doesn't have yet.
#[cfg(not(windows))]
fn words(l: &str) {
    let mut c = cfg::Cfg::default(); c.set("Language", l); lang::choose(&c); lang::MISSING.lock().unwrap().clear();
    let f = ui::sample(|_, _| None); ui::pages(&f, &c); for k in ["DockEdge", "DockShow", "DockTaskbar", "DockEffect", "DockLook", "DockIconStyle", "MenuBarLook", "MenuBarIsland", "MenuBarBattery", "corner0", "GlassStyle", "LiquidKind", "WidgetLook", "GlassLook", "DockStackView", "DockIconPack", "ClockStyle"] { for o in ui::options(k) { lang::t(o.1); } }
    for n in ["welcome", "news", "moved", "movedbad", "keys", "cleanup", "organize", "market", "market:catch-the-star", "terms", "share", "code:settings,3", "code:hello,2", "code:hello,1", "make:clock", "make:today", "options", "block:text", "block:time", "block:date", "block:analog", "block:value", "block:ring", "block:bar", "block:countdown", "block:weather", "block:music", "block:icon", "block:shape", "block:image", "block:list", "block:counter", "block:switch", "block:slider", "block:timer", "block:stopwatch", "block:city", "block:graph", "block:scene", "block:pet", "block:water", "block:words", "block:effect", "block:wheel", "block:note", "block:week", "block:search", "block:button"] { sheets(&["--sheet".into(), n.into(), "".into(), "/tmp/w.png".into(), format!("Language={l}")], true) }
    fn all(l: &[menu::Line]) { for l in l { lang::t(&l.text); lang::t(&l.about); if let Some(s) = &l.sub { all(s) } } } all(&menu::sample()); for w in ["Theme", "Show everything", "Second hand", "Dark", "Light", "Same as Windows", "Sort by", "Icon size", "Color", "Size", "Style", "Roll up", "Hide this widget", "Lock positions", "Card", "Glass"] { lang::t(w); }
    for w in maker::words() { lang::t(w); } for s in help::STARTS { lang::t(s.1); lang::t(s.2); }
    let mut l: Vec<String> = lang::MISSING.lock().unwrap().iter().cloned().collect(); l.sort(); for w in l { println!("{}", w.replace('\n', "\\n")) }
}
