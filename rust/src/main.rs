#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]
mod cfg; mod code; mod fence; mod gfx; mod info; mod ui; mod when;
#[cfg(test)] mod tests;
#[cfg(windows)] mod os;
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
        Some("--settings") => settings(&a, dark),
        _ => start(),
    }
}
#[cfg(not(windows))]
fn start() { println!("GlassDesk 4 runs on Windows for now. For tests: --draw and --desk.") }
#[cfg(windows)]
fn start() {
    let test = std::env::var_os("GLASSDESK_HOME").filter(|h| !h.is_empty()).map(std::path::PathBuf::from);
    let user = std::env::var("USERNAME").unwrap_or_default();
    let quiet = std::env::args().any(|a| a == "--startup");
    if test.is_none() && os::there(&format!("GlassDesk_SingleInstance_{user}")) { if quiet { return } os::message(Default::default(), "GlassDesk 4 (test version)", "Your normal GlassDesk is open. Close it first: right-click its icon next to the clock and choose Exit. Then open this one again."); return }
    // started a second time: the first one opens its settings
    if !os::alone("GlassDesk_Rust") { if !quiet { os::tell("GlassDeskRust", win::WM_SETTINGS) } return }
    let data = os::folder(&windows::Win32::UI::Shell::FOLDERID_RoamingAppData).unwrap_or_default();
    let home = test.clone().unwrap_or(data.join("GlassDesk 4"));
    win::run(home, if test.is_some() { None } else { Some(data.join("GlassDesk")) });
}
fn settings(a: &[String], dark: bool) {
    let n = |i: usize, d: f32| a.get(i).and_then(|v| v.parse().ok()).unwrap_or(d);
    let (w, h, s) = (n(3, 900.0), n(4, 660.0), n(5, 1.0));
    let mut c = gfx::Canvas::new(w, h, s);
    let f = ui::sample(|d, _| Some(Rc::new(info::picture(d, true, dark, s))));
    let mut u = ui::Ui::new(n(1, 0.0) as usize);
    if let Some(q) = a.get(6).filter(|q| *q != "light") { u.find = q.clone(); u.typing = true }
    let k = cfg::Cfg::open(&std::env::temp_dir().join("gd-settings-picture"), None);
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
