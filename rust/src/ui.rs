//! The settings window: its pages and rows, how they look, and what a click or a key does.
//! No Windows code in here, so `glassdesk --settings` can draw it anywhere.
use crate::{cfg::Cfg, fence::Look, gfx::*};
use std::{collections::HashMap, rc::Rc, time::Instant};
use tiny_skia::Pixmap;

/// What happens when something is clicked. `Flip` and `Set` change a setting, `Do` asks the app for more.
#[derive(Clone, PartialEq, Debug)]
pub enum Act { Page(usize), Search, Clear, Flip(String, bool), Set(String, String), Slide { key: String, min: f32, max: f32, step: f32 }, Do(String) }
pub enum Ctl { Toggle(bool, Act), Button(&'static str, Act, bool), Choice(String, Act), Slider { key: &'static str, min: f32, max: f32, step: f32, value: f32, shows: String }, Themes(String), Gallery(String), Colors(Rgba),
    /// Every choice as a small picture of what it does.
    Pics(&'static str, String, usize),
    /// Colors to choose with one click: the setting, what it is now, the colors, whether "automatic" is one of them, and what the last one (your own) asks for.
    Swatches { key: &'static str, now: String, list: &'static [(&'static str, &'static str)], auto: bool, own: &'static str },
    /// A small round button with only a sign on it: the sign, what it's called, what it does.
    Sign(&'static str, &'static str, Act) }
pub struct Row { pub title: String, pub sub: String, pub ctls: Vec<Ctl>, pub pic: Option<Rc<Pixmap>>, /** a small icon before the name */ pub icon: Option<Rc<Pixmap>> }
pub struct Page { pub name: &'static str, icon: &'static str, tile: [&'static str; 2], pub about: &'static str, pub parts: Vec<(&'static str, Vec<Row>)> }

/// What the app knows and the window shows.
#[derive(Default)]
pub struct Facts { pub widgets: Vec<WidgetFact>, pub panels: Vec<PanelFact>, pub rules: Vec<(String, String)>, pub startup: bool, pub place: String, pub countdown: String, pub taken: Vec<String>, pub memory: f64, pub cpu: f64, pub still: bool, pub spot: String, /** what's in the dock, in order */ pub dock: Vec<DockFact>, pub env: String }
pub struct DockFact { pub key: String, pub name: String, pub about: &'static str, pub icon: Option<Rc<Pixmap>> }
pub struct WidgetFact { pub id: String, pub name: String, pub about: String, pub on: bool, pub mine: bool, pub pic: Option<Rc<Pixmap>> }
pub struct PanelFact { pub id: String, pub name: String, pub files: usize, pub on: bool }

/// The colors people can choose with one click, the same as in GlassDesk 3.
pub const DOCK_COLORS: [(&str, &str); 12] = [("#1C1C20", "Black"), ("#FAFAFC", "White"), ("#0A84FF", "Blue"), ("#5E5CE6", "Indigo"), ("#BF5AF2", "Purple"), ("#FF375F", "Pink"), ("#FF453A", "Red"), ("#FF9F0A", "Orange"), ("#FFD60A", "Yellow"), ("#30D158", "Green"), ("#64D2FF", "Teal"), ("#8E8E93", "Graphite")];
pub const TINTS: [(&str, &str); 8] = [("#3D8BFF", "Blue"), ("#A35BFF", "Purple"), ("#FF5FA2", "Pink"), ("#FF453A", "Red"), ("#FF9F0A", "Orange"), ("#FFD60A", "Yellow"), ("#30D158", "Green"), ("#8E8E93", "Graphite")];
/// The settings that make up the look of the dock.
pub const DOCK_LOOK: [&str; 18] = ["DockLook", "DockColor", "DockOpacity", "DockRadius", "DockBorder", "DockShine", "DockIcon", "DockAppSize", "DockStartSize", "DockWidgetSize", "DockGap", "DockEffect", "DockMag", "DockIconStyle", "DockIconTint", "DockTiles", "DockLabels", "DockDots"];
pub const COLORS: [&str; 8] = ["7C9CFF", "0078D4", "8A63FF", "EC4899", "FF7A45", "EAAA1E", "22BE82", "14B0C4"];

pub fn about(id: &str) -> &'static str {
    match id {
        "clock" => "Time and date", "calendar" => "The month. Click the arrows for another one", "system" => "Processor, memory, drives and battery", "weather" => "Today and the next days, from Open-Meteo",
        "todo" => "Tick things off right on the desktop", "notes" => "A yellow note. Click it to write", "countdown" => "Days until a birthday, a trip or the holidays", "quote" => "A new quote every day",
        "network" => "Download and upload speed, live", "focus" => "Work, then a break. Click it to start", "music" => "The song that's playing, with pause and next", "day" => "How much of the day, week, month and year has passed", "photos" => "Your own pictures, a new one every few minutes", "github" => "Stars, followers and your last 14 days", "quick" => "Wi-Fi, Bluetooth, dark mode, sound and brightness", "game" => "Graphics card, its memory and heat, and the processor", "clip" => "What you copied last. Click one to copy it again", _ => "",
    }
}
fn row(title: &str, sub: &str, ctls: Vec<Ctl>) -> Row { Row { title: title.into(), sub: sub.into(), ctls, pic: None, icon: None } }
fn file_name(p: &str) -> String { p.rsplit(['\\', '/']).next().unwrap_or("").to_string() }
fn todo(what: &str) -> Act { Act::Do(what.into()) }

/// A small screen that shows what a choice does.
fn sketch(c: &mut Canvas, key: &str, v: &str, [x, y, w, h]: [f32; 4], l: &Look) {
    c.rect(x, y, w, h, 8.0, &Brush::across(["#5B6FE0", "#A77BD6", "#F0A08C"].iter().map(|h| hex(h).unwrap()).collect(), 25.0, x, y, w, h));
    let white = |a: f32| -> Rgba { [255.0, 255.0, 255.0, a] }; const APPS: [&str; 5] = ["#5E9BFF", "#FF9F40", "#FF5C7A", "#34C77B", "#B26BFF"];
    // a window, and a dock with icons of these sizes, that far up, `a` visible
    let window = |c: &mut Canvas, hh: f32| { c.rect(x + w * 0.14, y + 6.0, w * 0.72, hh, 4.0, &white(0.92).into()); for (i, k) in ["#ff5f57", "#febc2e", "#28c840"].iter().enumerate() { c.circle(x + w * 0.14 + 6.0 + 5.0 * i as f32, y + 11.0, 1.6, &hex(k).unwrap().into()) } };
    let bar = |c: &mut Canvas, edge: &str, sizes: &[f32], up: &[f32], glass: Rgba, a: f32, foot: f32| {
        let d = 9.0; let gap = 3.5; let long: f32 = sizes.iter().map(|s| s * d + gap).sum::<f32>() + gap + 1.0; let t = d + 6.0; let flat = edge == "bottom";
        let r = if flat { [x + (w - long) / 2.0, y + h - t - 4.0 - foot, long, t] } else { [if edge == "left" { x + 4.0 } else { x + w - t - 4.0 }, y + (h - long) / 2.0, t, long] };
        c.rect(r[0], r[1], r[2], r[3], 4.5, &alpha(glass, glass[3] * a).into()); c.frame(r[0] + 0.5, r[1] + 0.5, r[2] - 1.0, r[3] - 1.0, 4.0, &white(0.6 * a).into(), 0.8);
        let mut p = if flat { r[0] } else { r[1] } + gap + 0.5; for (i, s) in sizes.iter().enumerate() { let q = s * d; let k = alpha(hex(APPS[i % 5]).unwrap(), a); let u = up.get(i).copied().unwrap_or(0.0); if flat { c.rect(p, r[1] + r[3] - 3.0 - q - u, q, q, q * 0.26, &k.into()) } else { c.rect(r[0] + 3.0, p, q, q, q * 0.26, &k.into()) } p += q + gap }
    };
    let g = white(0.42); let five = [1.0; 5];
    match key {
        "DockEdge" => bar(c, v, &[1.0; 4], &[], g, 1.0, 0.0),
        "DockShow" => { match v { "always" => window(c, h - 32.0), "smart" => window(c, h - 10.0), _ => {} } bar(c, "bottom", &five, &[], g, if v == "always" { 1.0 } else { 0.35 }, 0.0); if v == "auto" { let (mx, b) = (x + w / 2.0, y + h - 26.0); let k: Brush = WHITE.into(); c.line((mx, y + 12.0), (mx, b), &k, 2.0, false); c.line((mx - 5.0, b - 5.0), (mx, b), &k, 2.0, false); c.line((mx + 5.0, b - 5.0), (mx, b), &k, 2.0, false) } }
        "DockTaskbar" => { let foot = if v == "keep" { 9.0 } else { 0.0 }; bar(c, "bottom", &five, &[], g, 1.0, foot); if v != "hide" { let t = if v == "keep" { 9.0 } else { 2.5 }; c.rect(x + 4.0, y + h - t, w - 8.0, t, 1.0, &[24.0, 27.0, 38.0, if v == "keep" { 0.92 } else { 0.6 }].into()); if v == "keep" { for i in 0..4 { c.rect(x + w / 2.0 - 13.0 + 7.0 * i as f32, y + h - 6.7, 4.5, 4.5, 1.0, &white(0.8).into()) } } } }
        "DockLook" => { let k: Rgba = match v { "frost" => white(0.62), "dark" => [24.0, 26.0, 34.0, 0.82], "light" => [250.0, 250.0, 252.0, 0.92], "clear" => white(0.14), "midnight" => [12.0, 15.0, 36.0, 0.95], "aurora" => [44.0, 40.0, 100.0, 0.95], _ => alpha(l.ends[0], 0.55) }; bar(c, "bottom", &[1.15; 5], &[], k, 1.0, 16.0) }
        "DockEffect" => { let (z, u): ([f32; 5], [f32; 5]) = match v { "magnify" => ([1.0, 1.45, 1.95, 1.45, 1.0], [0.0; 5]), "grow" => ([1.0, 1.0, 1.35, 1.0, 1.0], [0.0; 5]), "bounce" => (five, [0.0, 0.0, 11.0, 0.0, 0.0]), _ => (five, [0.0; 5]) }; bar(c, "bottom", &z, &u, g, 1.0, 6.0); let (mx, my) = (x + w / 2.0 + 2.0, y + h - 15.0); let mut p = tiny_skia::PathBuilder::new(); for (i, q) in [(0.0, 0.0), (0.0, 11.0), (2.8, 8.4), (7.4, 8.2)].iter().enumerate() { if i == 0 { p.move_to(mx + q.0, my + q.1) } else { p.line_to(mx + q.0, my + q.1) } } p.close(); if let Some(p) = p.finish() { c.fill(&p, &[20.0, 22.0, 30.0, 1.0].into()) } }
        "DockStackView" => { bar(c, "bottom", &[1.0; 4], &[], g, 1.0, 0.0); if v == "fan" { for i in 0..3 { let i = i as f32; let (px, py) = (x + w / 2.0 + 4.0 + i * i * 1.8, y + h - 31.0 - i * 11.0); c.rect(px, py, 8.0, 8.0, 2.0, &white(0.95).into()); c.rect(px - 27.0, py + 2.0, 22.0, 4.0, 2.0, &white(0.6).into()) } } else { let bx = x + w / 2.0 - 24.0; c.rect(bx, y + 5.0, 48.0, 31.0, 5.0, &white(0.42).into()); for i in 0..8 { c.rect(bx + 5.0 + (i % 4) as f32 * 10.0, y + 9.0 + (i / 4) as f32 * 12.0, 8.0, 8.0, 2.0, &white(0.95).into()) } } }
        "DockIconStyle" => {
            let d = ((w - 16.0) / 3.0 - 5.0).min(34.0); let x0 = x + (w - 3.0 * d - 10.0) / 2.0; let px = (d * c.s).round().max(8.0) as u32;
            thread_local! { static MADE: std::cell::RefCell<HashMap<(String, u32), Vec<Pixmap>>> = Default::default(); }
            MADE.with(|m| { let mut m = m.borrow_mut(); if m.len() > 40 { m.clear() }
                let l = m.entry((v.into(), px)).or_insert_with(|| { let mut k = Cfg::blank(); k.set("DockIconStyle", v); let st = crate::dock::Style::from(&k, true); [("mail", "#3D8BFF"), ("music", "#FF4D6A"), ("folder", "#FF9F0A")].iter().map(|(sign, k)| { let mut p = Canvas::new(48.0, 48.0, 1.5); p.icon(sign, 2.0, 2.0, 44.0, &hex(k).unwrap().into()); crate::dock::tile(Some(&p.px), "", &st, px) }).collect() });
                for (i, t) in l.iter().enumerate() { c.image(t, x0 + i as f32 * (d + 5.0), y + (h - d) / 2.0, d, d, 0.0, true, 1.0) } })
        }
        _ => {}
    }
}
/// What a setting can be, when it isn't just on or off: (value, name). The first one is what it is when nothing was chosen.
pub fn options(k: &str) -> &'static [(&'static str, &'static str)] {
    match k {
        "DockEdge" => &[("bottom", "Bottom"), ("left", "Left"), ("right", "Right")], "DockShow" => &[("smart", "Hides for windows"), ("always", "Always there"), ("auto", "Only at the edge")],
        "DockStackView" => &[("fan", "Fan out"), ("grid", "Open as a panel")], "DockTaskbar" => &[("hide", "Hidden"), ("autohide", "Hides by itself"), ("keep", "Stays")], "DockEffect" => &[("magnify", "Magnify"), ("grow", "Grow a little"), ("bounce", "Hop"), ("none", "Nothing")],
        "DockCapture" => &[("screen", "Your windows and wallpaper"), ("wallpaper", "Only the wallpaper")],
        "DockLook" => &[("auto", "Same as the panels"), ("frost", "Frosted"), ("dark", "Dark"), ("light", "Light"), ("clear", "Liquid glass"), ("midnight", "Midnight"), ("aurora", "Aurora")],
        "GlassLook" => &[("", "Choose…"), ("liquid", "Liquid glass"), ("frosted", "Frosted"), ("dark", "Dark glass"), ("leopard", "Silver"), ("solid", "Solid")], "ClockStyle" => &[("photo", "Photos of the time of day"), ("drawn", "A drawn sky"), ("mine", "My own photos"), ("off", "Only glass")],
        "DockIconStyle" => &[("default", "Normal"), ("dark", "Dark"), ("clear", "Clear"), ("tinted", "One color"), ("glass", "Colored glass"), ("mono", "White"), ("vivid", "Vivid"), ("pastel", "Pastel")],
        "MenuBarLook" => &[("auto", "Same as the panels"), ("dark", "Dark"), ("light", "Light"), ("clear", "Clear"), ("black", "Black")], "MenuBarIsland" => &[("notch", "Notch"), ("pill", "Pill"), ("off", "Nothing")], "MenuBarBattery" => &[("percent", "Picture and number"), ("icon", "Picture"), ("text", "Number")],
        "GlassStyle" => &[("liquid", "Liquid glass"), ("frosted", "Frosted"), ("clear", "Clear")], "LiquidKind" => &[("clear", "Clear"), ("regular", "A little frosted")], "WidgetLook" => &[("same", "Same as the panels"), ("card", "Cards"), ("mac", "Liquid glass"), ("glass", "Glass")],
        "Language" => &[("auto", "Same as Windows"), ("en", "English"), ("he", "עברית"), ("es", "Español"), ("fr", "Français"), ("de", "Deutsch"), ("pt", "Português"), ("ru", "Русский"), ("zh", "简体中文"), ("ja", "日本語")],
        k if k.starts_with("corner") => &[("none", "Nothing"), ("mission", "Mission Control"), ("launchpad", "Applications"), ("spotlight", "Search"), ("desktop", "Show the desktop"), ("widgets", "Your widgets"), ("control", "Control Center")],
        _ => &[],
    }
}
/// The value of a choice now. The four corners share one line in the settings.
pub fn chosen(c: &Cfg, k: &str) -> String {
    if let Some(n) = k.strip_prefix("corner").and_then(|n| n.parse::<usize>().ok()) { return c.get("HotCorners").unwrap_or("").split(',').nth(n).map(|v| v.trim().to_string()).filter(|v| !v.is_empty()).unwrap_or("none".into()) }
    c.get(k).map(|v| v.trim().to_string()).filter(|v| options(k).iter().any(|o| o.0 == v)).unwrap_or_else(|| options(k).first().map_or("", |o| o.0).to_string())
}
/// Everything there is to set, in your language.
pub fn pages(f: &Facts, c: &Cfg) -> Vec<Page> {
    use crate::lang::t; let mut l = all_pages(f, c);
    for p in &mut l { p.name = t(p.name); p.about = t(p.about); for (n, rows) in &mut p.parts { *n = t(n); for r in rows { r.title = t(&r.title).to_string(); r.sub = t(&r.sub).to_string(); for k in &mut r.ctls { match k { Ctl::Button(b, ..) if !b.is_empty() => *b = t(b), Ctl::Choice(b, a) if *a != todo("envs") => *b = t(b).to_string(), _ => {} } } } } } l
}
fn dock_parts(f: &Facts, c: &Cfg) -> Vec<(&'static str, Vec<Row>)> {
    let flip = |k: &str, def: bool| Ctl::Toggle(c.on(k, def), Act::Flip(k.into(), def));
    let slide = |key: &'static str, min: f32, max: f32, step: f32, def: f32, unit: &str| { let v = (c.num(key, def as f64) as f32).clamp(min, max); Ctl::Slider { key, min, max, step, value: v, shows: format!("{v:.0}{unit}") } };
    let button = |t: &'static str, a: &str| Ctl::Button(t, todo(a), false);
    let pics = |t: &str, sub: &str, k: &'static str, n: usize| row(t, sub, vec![Ctl::Pics(k, chosen(c, k), n)]);
    let is = |k: &str, v: &str| chosen(c, k) == v; let on = c.on("DockOn", false);
    // only what matters now: a setting of something that's off isn't there
    let mut top = vec![row("Show the dock", if on { "It stays in sight while you're on this page, so you see what changes" } else { "Your apps, folders and widgets in a bar of glass" }, vec![flip("DockOn", false)])];
    if on { top.push(row("Which dock", "One for every moment: Work, School, Games… Scroll on the dock to change it", vec![Ctl::Choice(f.env.clone(), todo("envs"))])) }
    let mut place = vec![pics("Edge of the screen", "", "DockEdge", 3), pics("When it's there", "", "DockShow", 3)];
    if is("DockShow", "always") { place.push(row("Keep its space free", "Maximized windows stop at the dock and don't go under it", vec![flip("DockReserve", true)])) }
    else { place.push(row("Wait before it hides", "After the mouse has left it", vec![slide("DockDelay", 0.0, 3000.0, 50.0, 450.0, " ms")])) }
    place.push(pics("Windows taskbar", "While the dock is on. It comes back when GlassDesk closes", "DockTaskbar", 3));
    let mut size = vec![row("Dock size", "", vec![slide("DockIcon", 28.0, 96.0, 2.0, 48.0, " px")]), row("Apps", "Their part of that size", vec![slide("DockAppSize", 40.0, 100.0, 5.0, 100.0, " %")]), row("Start button", "", vec![slide("DockStartSize", 40.0, 100.0, 5.0, 100.0, " %")]), row("Widgets in the dock", "", vec![slide("DockWidgetSize", 40.0, 100.0, 5.0, 100.0, " %")]),
        row("Space between icons", "", vec![slide("DockGap", 0.0, 24.0, 1.0, 7.0, " px")]), pics("Under the mouse", "What icons do when you point at them", "DockEffect", 4)];
    if is("DockEffect", "magnify") { size.push(row("How big they get", "", vec![slide("DockMag", 100.0, 250.0, 5.0, 150.0, " %")])) }
    let glass = vec![pics("Glass", "", "DockLook", 4), row("Color", "The first one is automatic", vec![Ctl::Swatches { key: "DockColor", now: c.text("DockColor"), list: &DOCK_COLORS, auto: true, own: "dockcolor" }]),
        row("Glass tint", "Lower is clearer glass", vec![slide("DockOpacity", 0.0, 100.0, 5.0, c.num("Opacity", 30.0) as f32, " %")]), row("Round corners", "", vec![slide("DockRadius", 0.0, 40.0, 1.0, 22.0, " px")]),
        row("What you see through it", "", vec![Ctl::Choice(options("DockCapture").iter().find(|o| o.0 == chosen(c, "DockCapture")).map_or("", |o| o.1).into(), todo("choose:DockCapture"))]), row("Bright edge", "", vec![flip("DockBorder", true)]), row("Shine", "On frosted glass", vec![flip("DockShine", true)])];
    let mut icons = vec![pics("Icon colors", "", "DockIconStyle", 4)];
    if is("DockIconStyle", "tinted") { icons.push(row("The one color", "", vec![Ctl::Swatches { key: "DockIconTint", now: Some(c.text("DockIconTint")).filter(|t| !t.is_empty()).unwrap_or(TINTS[0].0.into()), list: &TINTS, auto: false, own: "tint" }])) }
    icons.extend([row("Every icon on the same tile", "", vec![flip("DockTiles", true)]), row("Icon pack", "A folder with pictures named like your apps: chrome.png, spotify.png…", vec![button("Choose…", "packs")]), row("Names", "The name of an icon when you point at it", vec![flip("DockLabels", true)]), row("Dots", "One for each open window, and a bar for the app in front", vec![flip("DockDots", true)])]);
    let mut quiet = vec![row("Quiet while you play", "No glass and no moving icons during games and full-screen films", vec![flip("DockLiteGames", true)]), row("Lighter glass when the PC is busy", "Your windows stop moving behind the glass while the processor and the memory work hard", vec![flip("DockLiteBusy", true)])];
    if c.on("DockLiteBusy", true) { quiet.extend([row("Busy: processor", "", vec![slide("DockLiteCpu", 10.0, 95.0, 5.0, 30.0, " %")]), row("Busy: memory", "", vec![slide("DockLiteRam", 20.0, 95.0, 5.0, 50.0, " %")])]) }
    let mut inside = vec![if on { row("Add something", "Or drag an app, a folder or a panel onto the dock", vec![button("Your taskbar's apps", "dockpins"), Ctl::Button("Add…", todo("dockadd"), true)]) } else { row("Turn the dock on to choose what's in it", "", vec![]) }];
    let n = f.dock.len(); if on { for (i, d) in f.dock.iter().enumerate() {
        let mut l = vec![]; if i > 0 { l.push(Ctl::Sign("up", "Move up", todo(&format!("dockup:{}", d.key)))) } if i + 1 < n { l.push(Ctl::Sign("down", "Move down", todo(&format!("dockdown:{}", d.key)))) } l.push(Ctl::Sign("x", "Remove from the dock", todo(&format!("dockdel:{}", d.key))));
        inside.push(Row { icon: d.icon.clone(), ..row(&d.name, d.about, l) })
    } }
    let mut l = vec![("Dock", top), ("Place", place), ("Size and movement", size), ("Glass", glass), ("Icons", icons),
        ("Folders, panels and windows", vec![pics("When you click a folder or a panel", "", "DockStackView", 3), row("Show open apps", "Also the ones you didn't put in the dock", vec![flip("DockRunning", true)]), row("Show minimized windows", "They wait next to the Recycle Bin as small pictures", vec![flip("DockMinimized", true)]), row("Previews", "Small live pictures of an app's windows when you point at it", vec![flip("DockPreviews", true)])]),
        ("What's in the dock", inside), ("Games and a busy PC", quiet)];
    l.push(("Safety", vec![row("Lock the dock", "Icons can't be moved or removed by accident", vec![flip("DockLocked", false)]), row("Your docks in a file", "To keep them, or to take them to another PC", vec![button("Save…", "docksave"), button("Open…", "dockopen")]),
        row("The normal look again", "Glass, colors, sizes and icons. What's in the dock stays", vec![button("Reset look…", "docklook")]), row("Start over", "The first dock again: your taskbar's apps, two widgets, Downloads and the Recycle Bin", vec![button("Reset…", "resetdock")]),
        row("If something goes wrong", "Ctrl + Alt + X turns the dock off and brings the Windows taskbar back, at any time", vec![button("Keys and tricks", "keys"), button("Rescue now", "rescue")])])); l
}
fn all_pages(f: &Facts, c: &Cfg) -> Vec<Page> {
    let flip = |k: &str, def: bool| Ctl::Toggle(c.on(k, def), Act::Flip(k.into(), def));
    let slide = |key: &'static str, min: f32, max: f32, step: f32, def: f32, unit: &str| { let v = (c.num(key, def as f64) as f32).clamp(min, max); Ctl::Slider { key, min, max, step, value: v, shows: format!("{v:.0}{unit}") } };
    let button = |t: &'static str, a: &str| Ctl::Button(t, todo(a), false);
    let pick = |k: &str| { let v = chosen(c, k); Ctl::Choice(options(k).iter().find(|o| o.0 == v).map_or("", |o| o.1).into(), todo(&format!("choose:{k}"))) };
    let list = |k: &str, def: &str, v: &str| Ctl::Toggle(c.get(k).unwrap_or(def).split(',').any(|x| x.trim() == v), todo(&format!("list:{k}:{v}")));
    let main = |t: &'static str, a: &str| Ctl::Button(t, todo(a), true);
    let keys = |k: &str, says: &str| if f.taken.iter().any(|t| t == k) { say("{0} doesn't work now, because another app uses it", k) } else { says.to_string() };
    let widgets = |mine: bool| f.widgets.iter().filter(|w| w.mine == mine).map(|w| {
        let mut l = vec![Ctl::Toggle(w.on, todo(&format!("widget:{}", w.id)))];
        if mine { l.insert(0, Ctl::Button("More…", todo(&format!("mymenu:{}", w.id)), false)) }
        match w.id.as_str() { "weather" => l.insert(0, button("City…", "city")), "countdown" => l.insert(0, button("Set date…", "countdown")), "notes" => l.insert(0, button("Write…", "notes")), "todo" => l.insert(0, button("Edit…", "todo")), "photos" => l.insert(0, button("Folder…", "photofolder")), "github" => l.insert(0, button("Username…", "ghuser")), "calendar" => l.insert(0, button("Online calendars…", "calendars")), _ => {} }
        let sub = match w.id.as_str() { "weather" if !f.place.is_empty() => format!("{} · {}", f.place, t(&w.about)), "countdown" if !f.countdown.is_empty() => f.countdown.clone(), _ => t(&w.about).to_string() };
        Row { title: w.name.clone(), sub, ctls: l, pic: w.pic.clone(), icon: None }
    }).collect::<Vec<_>>();
    let mut own = widgets(true);
    own.insert(0, row("More widgets", "All free. See what a widget can do before you add it", vec![main("Open marketplace", "market")]));
    own.push(row("Make your own", "Put blocks on a card, or write it with code", vec![button("Widget Studio…", "studio"), button("Code editor…", "code")]));
    own.push(row("Add a widget", "A .glasswidget file, or a share code you copied", vec![button("Add file…", "addfile"), button("Paste code", "paste")]));
    use crate::lang::{f as say, t}; let files = |n: usize| if n == 1 { t("1 file").to_string() } else { say("{0} files", n) };
    let mut panels: Vec<Row> = f.panels.iter().map(|p| {
        let mut l = vec![Ctl::Button("Rename…", todo(&format!("rename:{}", p.id)), false)];
        let sub = if p.id.starts_with("cat.") { l.push(Ctl::Toggle(p.on, Act::Flip(p.id.clone(), true))); if p.on { files(p.files) } else { "Off: these files go to Other files".into() } }
            else if p.id.starts_with("folder.") { l.push(Ctl::Button("Remove", todo(&format!("unfolder:{}", p.id)), false)); format!("{} · {}", t("A folder"), files(p.files)) }
            else { l.push(Ctl::Button("Delete…", todo(&format!("delpanel:{}", p.id)), false)); format!("{} · {}", t("Your own panel"), files(p.files)) };
        row(&p.name, &sub, l)
    }).collect();
    panels.push(row("Add a panel", "An empty panel to drag files into, or a folder that stays where it is", vec![main("New panel…", "newpanel"), button("Add folder…", "addfolder")]));
    let mut rules: Vec<Row> = f.rules.iter().enumerate().map(|(i, r)| row(&r.0, &say("Goes to {0}", &r.1), vec![Ctl::Button("Remove", todo(&format!("delrule:{i}")), false)])).collect();
    rules.push(row("Add a rule", "For example: *.pdf goes to School, or Screenshot* goes to Images", vec![button("Add rule…", "addrule")]));
    vec![
        Page { name: "General", icon: "gear", tile: ["#9A9DA8", "#6E7280"], about: "How GlassDesk starts and behaves.", parts: vec![
            ("Startup", vec![row("Start with Windows", "GlassDesk opens by itself when you sign in", vec![Ctl::Toggle(f.startup, todo("startup"))])]),
            ("Keyboard", vec![
                row("Show or hide everything", &keys("Ctrl + Alt + G", "Press Ctrl + Alt + G anywhere"), vec![flip("Hotkey", true)]),
                row("Peek at your desktop", &keys("Ctrl + Alt + Space", "Ctrl + Alt + Space brings your panels in front of your open windows. Press it again, or Esc, to go back"), vec![flip("PeekHotkey", true)])]),
            ("On the desktop", vec![
                row("Lock positions", "Panels and widgets can't be moved or resized by accident", vec![flip("LockPositions", false)]), row("Stay behind windows", "Off: a panel or widget comes in front when you click it", vec![flip("KeepBehindWindows", true)]),
                row("Open with a single click", "Open files in panels with one click instead of two", vec![flip("SingleClickOpen", false)]),
                row("A layout for every set of monitors", "Dock or undock a laptop, and everything goes back to its place for those monitors", vec![flip("PerDisplayLayouts", true)])]),
            ("Language", vec![row("Language", "Words that aren't translated yet stay in English", vec![pick("Language")])]),
            ("Updates", vec![row("Look for updates by itself", "A few times a day. Nothing is installed without asking", vec![flip("AutoUpdate", true)]), row("Look now", "", vec![button("Look for updates", "check")])]),
            ("Backup", vec![row("Daily backups", "Of your settings. Keeps the last 7", vec![flip("AutoBackup", true), button("Open folder", "backups")]), row("Your layout as a file", "Panels, rules, widgets and the look, for another PC", vec![button("Save…", "export"), button("Open…", "importfile")])]) ] },
        Page { name: "Appearance", icon: "", tile: ["#4C4F5C", "#23252E"], about: "Light or dark, your color, and the glass.", parts: vec![
            ("Light or dark", vec![Row { title: String::new(), sub: "light dark theme mode auto".into(), ctls: vec![Ctl::Themes(c.get("Theme").unwrap_or("Auto").trim().to_string())], pic: None, icon: None }]),
            ("Theme", vec![Row { title: String::new(), sub: "theme gallery mica acrylic ocean neon".into(), ctls: vec![Ctl::Gallery(crate::themes::now(c).id.into())], pic: None, icon: None }]),
            ("One look for everything", vec![row("Glass everywhere", "Panels, widgets, the dock, the top bar, menus and windows change together", vec![pick("GlassLook")])]),
            ("Color", vec![row("Accent color", "For switches, badges and highlights", vec![Ctl::Colors(accent(c))]), row("Match my wallpaper", "The accent color comes from your wallpaper, and changes with it", vec![flip("WallAccent", false)])]),
            ("Glass and size", vec![
                row("Glass", "Liquid glass bends your wallpaper at its edges. It uses about 10 MB more memory", vec![pick("GlassStyle")]), row("Liquid glass is", "", vec![pick("LiquidKind")]), row("Live glass", "The dock, menus and what opens show your open windows behind them, not only your wallpaper", vec![flip("RealGlass", true)]),
                row("Glass tint", "Lower is clearer glass", vec![slide("Opacity", 5.0, 95.0, 5.0, 30.0, " %")]),
                row("Round corners", "The corners of your panels and widgets", vec![slide("Radius", 0.0, 28.0, 2.0, 16.0, " px")]),
                row("Panel size", "Makes text, icons and widgets bigger", vec![slide("UiScale", 80.0, 150.0, 5.0, 100.0, " %")])]) ] },
        Page { name: "Widgets", icon: "widgets", tile: ["#7B7BFF", "#5A55E0"], about: "Small cards that live on your desktop.", parts: vec![
            ("Your own widgets", own), ("Built in", widgets(false)),
            ("How they look", vec![row("Style", "For all widgets. Right-click one to give it its own", vec![pick("WidgetLook")])]),
            ("How they act", vec![row("Live widgets", if f.still && c.get("LiveWidgets").is_none() { "Animations are off in Windows, so widgets stand still. Turn this on if you want them to move anyway" } else { "They move smoothly and react to your mouse. They rest when you can't see them, in games and in low power mode" }, vec![flip("LiveWidgets", !f.still)]), row("Sounds", "A small sound when you click something in a widget that has one", vec![flip("WidgetSounds", true)])]),
            ("Photos", vec![row("A new picture every", "", vec![slide("PhotoMinutes", 1.0, 120.0, 1.0, 10.0, " min")])]),
            ("Clock and weather", vec![
                row("Behind the time", "Puts the clock on glass. The photos change with the time of day", vec![pick("ClockStyle")]), row("My clock photos", &if c.text("ClockPhotos").is_empty() { "A folder with your own pictures. Another one every 30 minutes".to_string() } else { file_name(&c.text("ClockPhotos")) }, vec![button("Choose…", "myphotos")]),
                row("The sky behind the weather", "Sun, clouds, rain, snow or stars, when the weather is on glass", vec![flip("WeatherScene", true)]),
                row("24-hour clock", "Off: 12 hours with AM and PM", vec![flip("Clock24", true)]), row("Second hand", "On the round clock. It uses a little more power", vec![flip("ShowSeconds", false)]),
                row("Use °F", "Off: °C", vec![flip("WeatherF", false)])]),
            ("Computer", vec![row("All drives", "Off: only the drive with Windows", vec![flip("AllDrives", true)])]),
            ("Focus timer", vec![row("Work for", "", vec![slide("FocusMinutes", 5.0, 90.0, 5.0, 25.0, " min")]), row("Then a break of", "", vec![slide("BreakMinutes", 1.0, 30.0, 1.0, 5.0, " min")])]),
            ("Widget panel", vec![row("Your widgets at the right", "Click the clock in the top bar, or push the mouse into a hot corner", vec![button("Open", "gd:widgets")]), row("Notifications in it", "What your apps told you, with a button to clear them. They stay on this computer", vec![flip("PanelNotes", true)])]),
            ("Layout", vec![row("Widget positions", "Puts all widgets back in columns on the right", vec![button("Tidy up", "resetwidgets")]), row("Widget sizes", "Drag the bottom right corner of a widget, or right-click it. This makes them all normal again", vec![button("Reset", "resetsizes")])]) ] },
        Page { name: "Desktop panels", icon: "folder", tile: ["#FFB340", "#FF8A00"], about: "Your desktop files, sorted into glass panels. Files stay where they are.", parts: vec![
            ("Panels", vec![
                row("Tidy the desktop into panels", "Hides the normal icons while the panels show them", vec![flip("ShowFences", false)]),
                row("Hide the normal icons", "While the panels are on", vec![flip("HideDesktopIcons", true)]),
                row("Hide empty panels", "A panel appears when there's a file for it", vec![flip("HideEmptyFences", true)]),
                row("Stack similar files", "4 or more files of one type become a stack. Click it to open", vec![flip("Stacks", true)])]),
            ("Tidy up", vec![row("Organize the desktop", "See where every file goes, and leave some out", vec![main("Organize…", "organize")]), row("Old files", "Old screenshots, installers and files you don't open. Nothing moves until you say so", vec![button("Look…", "cleanup")]), row("Remind me", "Once a week at most, when there are 5 or more old files", vec![flip("SmartCleanup", false)])]),
            ("What counts as old", vec![row("Screenshots", "Older than 2 weeks", vec![flip("CleanShots", true)]), row("Installers", "In Downloads for over 2 weeks", vec![flip("CleanInstallers", true)]), row("Desktop files", "That you haven't opened in 2 months", vec![flip("CleanDesktop", true)]), row("Big downloads", "Over 500 MB and a month old", vec![flip("CleanBig", true)])]),
            ("Your panels", panels), ("Rules", rules),
            ("Layout", vec![row("Screenshots of games", "Panels for the folders of Xbox Game Bar, NVIDIA, AMD, Steam and Windows", vec![button("Add them", "captures")]), row("Panel positions", "Puts all panels back in tidy columns on the left", vec![button("Tidy up", "resetpanels")]), row("Look at the desktop again", "It happens by itself. This is for when a picture of a file is wrong", vec![button("Refresh", "rescan")])]) ] },
        Page { name: "Dock", icon: "dock", tile: ["#3D9BFF", "#0A6CFF"], about: "Your apps, folders and widgets at the edge of the screen.", parts: dock_parts(f, c) },
        Page { name: "Top bar", icon: "bar", tile: ["#8A8F9E", "#5B6070"], about: "The app in front, battery, sound and the time. It comes with the dock.", parts: vec![
            ("Top bar", vec![row("Show the top bar", if c.on("DockOn", false) { "Right-click it to change it" } else { "Turn the dock on first" }, vec![flip("MenuBarOn", true)]), row("Look", "", vec![pick("MenuBarLook")]), row("Height", "", vec![slide("MenuBarHeight", 22.0, 40.0, 2.0, 28.0, " px")]), row("Battery", "", vec![pick("MenuBarBattery")])]),
            ("What it shows", crate::bar::SHOWS.iter().map(|s| row(s.1, if s.0 == "tray" { "The apps next to the Windows clock, like Discord or Steam" } else { "" }, vec![list("MenuBarShows", "app,title,tray,battery,wifi,volume,search,control,date", s.0)])).collect()),
            ("In the middle", vec![row("Shape", "Click it for Task Manager", vec![pick("MenuBarIsland")]), row("Processor", "", vec![list("MenuBarIslandShows", "cpu,ram", "cpu")]), row("Memory", "", vec![list("MenuBarIslandShows", "cpu,ram", "ram")]), row("Network speed", "", vec![list("MenuBarIslandShows", "cpu,ram", "net")]), row("Music", "", vec![list("MenuBarIslandShows", "cpu,ram", "music")])]) ] },
        Page { name: "Search and apps", icon: "find", tile: ["#C26BFF", "#8E3BE0"], about: "Find apps, files and settings, do sums, and see all your windows.", parts: vec![
            ("Search", vec![row("Search", &if f.spot.is_empty() { "Finds apps, files, settings, and what you copied. It also does sums".to_string() } else { say("Press {0}. It finds apps, files, settings and what you copied, and does sums", &f.spot) }, vec![flip("SpotlightOn", true)]), row("Also with Ctrl + Alt + F", "", vec![flip("SearchHotkey", true)]), row("Try it", "", vec![button("Open", "gd:search")])]),
            ("Applications", vec![row("All your apps on one page", &keys("Ctrl + Alt + L", "Press Ctrl + Alt + L"), vec![button("Open", "gd:apps")]), row("The Start button in the dock opens it", "Off: it opens the Windows Start menu", vec![flip("LaunchpadOn", true)]), row("The Windows key opens it", "While the dock is on. Right-click Start in the dock for the Start menu", vec![flip("WinKeyLaunchpad", true)])]),
            ("Windows", vec![row("Mission Control", &keys("Ctrl + Alt + ↑", "Every open window side by side. Press Ctrl + Alt + ↑"), vec![button("Open", "gd:mission")]), row("Win + ` goes to the app's next window", "", vec![flip("CycleKey", true)]), row("Control Center", "Wi-Fi, Bluetooth, dark mode, brightness, sound and music", vec![button("Open", "gd:control")])]) ] },
        Page { name: "Screen", icon: "screen", tile: ["#37C8D6", "#1390A8"], about: "Your wallpaper, and the corners of your screen.", parts: vec![
            ("Wallpaper", vec![row("Change it by itself", if c.text("WallpaperFolder").is_empty() { "Another picture from your Pictures folder" } else { "Another picture from the folder you chose" }, vec![button("Folder…", "wallfolder"), flip("WallpaperOn", false)]), row("Every", "", vec![slide("WallpaperMinutes", 5.0, 240.0, 5.0, 30.0, " min")]), row("Another one now", "", vec![button("Next", "wallnext")])]),
            ("Light and dark wallpaper", vec![row("For light mode", &file_name(&c.text("WallpaperLight")), vec![button("Choose…", "walllight")]), row("For dark mode", &if c.text("WallpaperDark").is_empty() { "With both, your wallpaper follows light and dark mode".to_string() } else { file_name(&c.text("WallpaperDark")) }, if c.text("WallpaperLight").is_empty() && c.text("WallpaperDark").is_empty() { vec![button("Choose…", "walldark")] } else { vec![button("Off", "wallnone"), button("Choose…", "walldark")] })]),
            ("Hot corners", ["Top left", "Top right", "Bottom left", "Bottom right"].iter().enumerate().map(|(i, n)| row(n, if i == 0 { "Push the mouse into the corner. Never during games or full-screen films" } else { "" }, vec![pick(&format!("corner{i}"))])).collect()),
            ("Round corners", vec![row("Round screen corners", "Like the display of a Mac. They aren't in your screenshots", vec![slide("ScreenCorners", 0.0, 40.0, 2.0, 0.0, " px")])]) ] },
        Page { name: "Energy", icon: "bolt", tile: ["#4CD964", "#1FA83E"], about: "GlassDesk only draws something when it changes.", parts: vec![
            ("Right now", vec![row("Memory", "What GlassDesk uses for itself", vec![Ctl::Button("", todo("memory"), false)]), row("Processor", "Of all your processor's power, in the last seconds", vec![Ctl::Button("", todo("cpu"), false)])]),
            ("Save power", vec![
                row("Low power mode", "Live numbers change every 5 seconds instead of every 1 or 2, and widgets stand still", vec![flip("LowPower", false)]),
                row("Pause for games and films", "Nothing is updated while something fills the screen", vec![flip("PauseFullscreen", true)]), row("A word when a game starts", "So you know GlassDesk stopped", vec![flip("GameBanner", true)])]) ] },
        Page { name: "About", icon: "about", tile: ["#9A9DA8", "#6E7280"], about: "A desktop organizer with widgets, a dock and a top bar. Made in Rust, free and open source.", parts: vec![
            ("GlassDesk", vec![
                row(&say("Version {0}", env!("CARGO_PKG_VERSION")), "Made in Rust. Every change is on GitHub", vec![button("What's new", "whatsnew"), button("GitHub", "github")]),
                row("Settings folder", "Your settings, and the widgets you added", vec![button("Open folder", "folder")]), row("From the older GlassDesk", "Your settings and widgets as they were before 3.7", vec![button("Open copy", "oldcopy")])]),
            ("Good to know", vec![
                row("Keys and tricks", "Every key and trick on one page", vec![button("Open", "keys")]),
                row("Move a panel", "Drag its title. Drag an edge or a corner to resize it", vec![]), row("Roll a panel up", "Click the arrow in its title", vec![]),
                row("Right-click", "Every file, panel and widget has its own menu", vec![]), row("The icon next to the clock", "Click it to hide or show everything. Right-click it for the menu", vec![])]),
            ("Close", vec![row("Close GlassDesk", "Your desktop icons and the taskbar come back", vec![button("Exit", "exit")])]) ] },
    ]
}
pub fn accent(c: &Cfg) -> Rgba { let a = c.get("Accent").unwrap_or("").trim().trim_start_matches('#').to_string(); hex(&format!("#{a}")).unwrap_or([124.0, 156.0, 255.0, 1.0]) }

/// The accent color for buttons, and the color of the letters on it. Bright colors get dark letters, the others get a bit darker.
pub fn deep(a: Rgba) -> (Rgba, Rgba) {
    let lin = |v: f32| { let v = v / 255.0; if v <= 0.04 { v / 12.92 } else { ((v + 0.055) / 1.055).powf(2.4) } };
    let light = |c: &Rgba| 0.2126 * lin(c[0]) + 0.7152 * lin(c[1]) + 0.0722 * lin(c[2]);
    if light(&a) > 0.42 { return (a, [22.0, 20.0, 28.0, 1.0]) }
    let mut c = a;
    while 1.05 / (light(&c) + 0.05) < 4.5 { for v in &mut c[..3] { *v *= 0.96 } }
    (c, WHITE)
}

pub const SIDE: f32 = 236.0;
const EDGE: f32 = 32.0;
struct Spot { r: [f32; 4], act: Act, name: String }
/// What the window remembers: the page, the search, and what the mouse and the keys are on.
pub struct Ui { pub page: usize, pub find: String, pub typing: bool, scroll: f32, tall: f32, size: (f32, f32), spots: Vec<Spot>, hover: Option<usize>, down: Option<usize>, focus: Option<usize>, ring: bool, glide: HashMap<String, (f32, Instant)>, pub moving: bool, pub pics: HashMap<(String, bool), Rc<Pixmap>> }
impl Ui {
    pub fn new(page: usize) -> Ui { Ui { page, find: String::new(), typing: false, scroll: 0.0, tall: 0.0, size: (0.0, 0.0), spots: vec![], hover: None, down: None, focus: None, ring: false, glide: HashMap::new(), moving: false, pics: HashMap::new() } }

    // ---------- mouse and keys. They return true when the window has to be drawn again ----------
    fn at(&self, x: f32, y: f32) -> Option<usize> { self.spots.iter().position(|s| x >= s.r[0] && y >= s.r[1] && x < s.r[0] + s.r[2] && y < s.r[1] + s.r[3] && (s.r[0] < SIDE || x > SIDE)) }
    pub fn hand(&self) -> bool { self.hover.is_some_and(|i| self.spots.get(i).is_some_and(|s| s.act != Act::Search)) }
    /// The new value when a slider is dragged.
    pub fn over(&mut self, x: f32, y: f32) -> (bool, Option<Act>) {
        if let Some(s) = self.down.and_then(|i| self.spots.get(i)) { if let Act::Slide { .. } = s.act { return (true, Some(Self::slid(s, x))) } }
        let h = self.at(x, y); let new = h != self.hover; self.hover = h; (new, None)
    }
    fn slid(s: &Spot, x: f32) -> Act {
        let Act::Slide { key, min, max, step } = &s.act else { return s.act.clone() };
        let v = min + ((x - s.r[0] - 10.0) / (s.r[2] - 20.0)).clamp(0.0, 1.0) * (max - min);
        Act::Set(key.clone(), format!("{:.0}", (min + ((v - min) / step).round() * step).min(*max)))
    }
    pub fn press(&mut self, x: f32, y: f32) -> Option<Act> {
        self.down = self.at(x, y); self.ring = false; self.focus = self.down;
        self.typing = matches!(self.down.map(|i| &self.spots[i].act), Some(Act::Search | Act::Clear));
        let s = &self.spots[self.down?];
        matches!(s.act, Act::Slide { .. }).then(|| Self::slid(s, x))
    }
    pub fn release(&mut self, x: f32, y: f32) -> Option<Act> {
        let d = self.down.take()?;
        if self.at(x, y) != Some(d) || matches!(self.spots[d].act, Act::Slide { .. }) { return None }
        self.run(self.spots[d].act.clone())
    }
    pub fn leave(&mut self) { self.hover = None }
    /// Things only the window itself has to do. The rest goes to the app.
    fn run(&mut self, a: Act) -> Option<Act> {
        match a {
            Act::Page(p) => { self.page = p; self.scroll = 0.0; self.find.clear(); None }
            Act::Search => { self.typing = true; None }
            Act::Clear => { self.find.clear(); self.scroll = 0.0; self.typing = true; None }
            a => Some(a),
        }
    }
    pub fn wheel(&mut self, by: f32) -> bool { let o = self.scroll; self.scroll = (self.scroll + by).clamp(0.0, (self.tall - self.size.1).max(0.0)); self.hover = None; o != self.scroll }
    pub fn letter(&mut self, c: char) -> bool {
        if c == '\u{8}' { if !self.typing { return false } self.find.pop(); } else if c.is_control() || !self.typing && c == ' ' { return false }
        else { if self.find.chars().count() > 40 { return false } self.typing = true; self.find.push(c) }
        self.scroll = 0.0; true
    }
    /// Tab, arrows, Enter and the space bar: everything works without a mouse. `None` as the second part of the answer: nothing for the app.
    pub fn forget(&mut self) { self.pics.clear() }
    pub fn key(&mut self, k: Key) -> (bool, Option<Act>) {
        let n = self.spots.len();
        match k {
            Key::Tab(back) => {
                if n == 0 { return (false, None) }
                self.ring = true;
                let i = match self.focus.filter(|i| *i < n) { None => if back { n - 1 } else { 0 }, Some(i) => (i + if back { n - 1 } else { 1 }) % n };
                self.focus = Some(i); self.typing = self.spots[i].act == Act::Search;
                let r = self.spots[i].r;
                if r[0] > SIDE { if r[1] < 60.0 { self.scroll = (self.scroll + r[1] - 60.0).max(0.0) } else if r[1] + r[3] > self.size.1 - 30.0 { self.scroll += r[1] + r[3] - self.size.1 + 30.0 } }
                (true, None)
            }
            Key::Enter | Key::Space if !self.typing => { let Some(s) = self.focus.filter(|_| self.ring).and_then(|i| self.spots.get(i)) else { return (false, None) }; if let Act::Slide { .. } = s.act { return (false, None) } let a = s.act.clone(); (true, self.run(a)) }
            Key::Left | Key::Right if self.ring && !self.typing => {
                let Some(s) = self.focus.and_then(|i| self.spots.get(i)) else { return (false, None) };
                let Act::Slide { key, min, max, step } = &s.act else { return (false, None) };
                let v: f32 = s.name.parse().unwrap_or(*min) + if k == Key::Left { -step } else { *step };
                (true, Some(Act::Set(key.clone(), format!("{:.0}", v.clamp(*min, *max)))))
            }
            Key::Up => (self.wheel(-60.0), None), Key::Down => (self.wheel(60.0), None), Key::PageUp => (self.wheel(-self.size.1 * 0.85), None), Key::PageDown => (self.wheel(self.size.1 * 0.85), None),
            Key::Find => { self.typing = true; self.ring = false; (true, None) }
            Key::Esc if self.typing || !self.find.is_empty() => { self.find.clear(); self.typing = false; self.scroll = 0.0; (true, None) }
            _ => (false, None),
        }
    }

    // ---------- drawing ----------
    fn spot(&mut self, r: [f32; 4], act: Act, name: &str) -> (bool, bool) { let i = self.spots.len(); self.spots.push(Spot { r, act, name: name.into() }); (self.hover == Some(i), self.down == Some(i)) }
    fn slide_to(&mut self, key: &str, on: bool, still: bool) -> f32 {
        let to = if on { 1.0 } else { 0.0 };
        let now = Instant::now();
        let e = self.glide.entry(key.into()).or_insert((to, now));
        let step = (now - e.1).as_secs_f32().min(0.03) / 0.14; e.1 = now;
        if still || (to - e.0).abs() <= step { e.0 = to } else { e.0 += step * (to - e.0).signum(); self.moving = true }
        let v = e.0; v * v * (3.0 - 2.0 * v)
    }
    pub fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, f: &Facts, cfg: &Cfg, look: &Look, behind: Option<&Pixmap>) {
        let l = look.clone(); let dark = l.dark;
        let (ink, sub, fill) = (l.text(), l.sub(), deep(l.accent));
        self.size = (w, h); self.moving = false;
        l.ground(c, w, h, behind);
        self.spots.clear();
        let all = pages(f, cfg);
        self.page = self.page.min(all.len() - 1);
        // the side comes first in the list, so Tab starts there; it's drawn last, over the page
        self.spot([16.0, 16.0, SIDE - 32.0, 32.0], Act::Search, "Search");
        if !self.find.is_empty() { self.spot([SIDE - 46.0, 16.0, 30.0, 32.0], Act::Clear, "Clear"); }
        let first = self.spots.len();
        let mut y = 122.0;
        let mut names = vec![];
        for (i, p) in all.iter().enumerate() { if i == 2 || i == 4 || i == 8 { y += 11.0 } names.push(y); self.spot([14.0, y, SIDE - 28.0, 32.0], Act::Page(i), p.name); y += 34.0; if i == 3 { y += 34.0 } }
        // the marketplace has its own place between them. It opens its own window
        let shop = names[3] + 34.0; let shop_at = self.spots.len(); self.spot([14.0, shop, SIDE - 28.0, 32.0], todo("market"), "Marketplace");

        // ---------- the page ----------
        let q = self.find.trim().to_lowercase();
        let (x, width) = (SIDE + EDGE, (w - SIDE - 2.0 * EDGE).min(760.0));
        let mut y = 26.0 - self.scroll;
        let (title, note) = if q.is_empty() { (all[self.page].name, all[self.page].about) } else { ("Search", "") };
        c.text(title, x, y, width, 32.0, Put::new(24.0, Face::DisplayBold), &ink.into()); y += 34.0;
        if !note.is_empty() { c.text(note, x, y, width, 20.0, Put::new(13.0, Face::Text), &sub.into()); y += 20.0 }
        y += 20.0;
        let mut found = false;
        for (i, p) in all.iter().enumerate() {
            if q.is_empty() && i != self.page { continue }
            for (name, rows) in &p.parts {
                let hit = |r: &&Row| q.is_empty() || q.split_whitespace().all(|k| format!("{} {} {name} {}", r.title, r.sub, p.name).to_lowercase().contains(k));
                let rows: Vec<&Row> = rows.iter().filter(hit).collect();
                if rows.is_empty() { continue }
                found = true;
                let head = if q.is_empty() { name.to_string() } else { format!("{} › {name}", p.name) };
                c.text(&head, x + 2.0, y, width, 18.0, Put::new(13.0, Face::TextBold), &ink.into()); y += 26.0;
                let high: Vec<f32> = rows.iter().map(|r| self.high(r, width)).collect();
                let total: f32 = high.iter().sum();
                if y < h && y + total > 0.0 {
                    l.pane(c, [x, y, width, total], 14.0, false);
                }
                for (k, r) in rows.iter().enumerate() {
                    if k > 0 { c.line((x + 18.0, y), (x + width - 18.0, y), &alpha(ink, 0.09).into(), 1.0, false) }
                    self.row(c, r, x, y, width, high[k], f, &l, fill, h);
                    y += high[k];
                }
                y += 24.0;
            }
        }
        if !found { c.text("Nothing found", x, y + 10.0, width, 24.0, Put::new(16.0, Face::TextBold), &ink.into()); c.text("Try another word, like clock, glass or folder", x, y + 36.0, width, 20.0, Put::new(13.0, Face::Text), &sub.into()); y += 70.0 }
        self.tall = y + self.scroll + 10.0;
        let most = (self.tall - h).max(0.0);
        if self.scroll > most { self.scroll = most; self.moving = true }
        if most > 0.0 { let th = (h * h / self.tall).max(36.0); c.rect(w - 8.0, 4.0 + (h - 8.0 - th) * self.scroll / most, 4.0, th, 2.0, &alpha(ink, 0.22).into()) }

        // ---------- the side ----------
        // a pane of glass of its own, a little away from the edges
        l.pane(c, [8.0, 8.0, SIDE - 16.0, h - 16.0], 16.0, true);
        c.rect(16.0, 16.0, SIDE - 32.0, 32.0, 10.0, &alpha(ink, if self.typing { 0.13 } else { 0.08 }).into());
        if self.typing { c.frame(16.5, 16.5, SIDE - 33.0, 31.0, 9.5, &l.accent.into(), 1.5) }
        c.circle(32.0, 31.0, 0.01, &sub.into()); c.arc(32.5, 30.5, 5.0, 0.0, 360.0, 1.6, &sub.into()); c.line((36.4, 34.4), (39.6, 37.6), &sub.into(), 1.6, false);
        let shown = if self.find.is_empty() { "Search" } else { &self.find };
        c.text(shown, 48.0, 16.0, SIDE - 98.0, 32.0, Put::new(13.0, Face::Text).middle(), &if self.find.is_empty() { sub } else { ink }.into());
        if self.typing { let e = 48.0 + if self.find.is_empty() { 0.0 } else { text_width(&self.find, 13.0, Face::Text).min(SIDE - 98.0) + 1.0 }; c.line((e, 25.0), (e, 39.0), &l.accent.into(), 1.5, false) }
        if !self.find.is_empty() { c.circle(SIDE - 31.0, 32.0, 8.0, &alpha(ink, 0.2).into()); c.icon("x", SIDE - 36.0, 27.0, 10.0, &ink.into()); }
        thread_local! { static LOGO: Option<Pixmap> = decode(include_bytes!("../assets/logo.png")); }
        LOGO.with(|g| if let Some(g) = g { c.image(g, 18.0, 64.0, 40.0, 40.0, 0.0, true, 1.0) });
        c.text("GlassDesk", 68.0, 66.0, SIDE - 80.0, 20.0, Put::new(15.0, Face::TextBold), &ink.into());
        c.text(&crate::lang::t("Version {0}").replace("{0}", env!("CARGO_PKG_VERSION")), 68.0, 85.0, SIDE - 80.0, 18.0, Put::new(12.0, Face::Text), &sub.into());
        for (i, p) in all.iter().enumerate() {
            let (y, on) = (names[i], i == self.page && q.is_empty());
            if on { let k = fill.0; c.rect(14.0, y, SIDE - 28.0, 32.0, 10.0, &Brush::across(vec![k, [k[0] * 0.88, k[1] * 0.88, k[2] * 0.9, 1.0]], 90.0, 14.0, y, SIDE - 28.0, 32.0)); c.frame(14.5, y + 0.5, SIDE - 29.0, 31.0, 9.5, &Brush::across(vec![[255.0, 255.0, 255.0, 0.36], [255.0, 255.0, 255.0, 0.04]], 90.0, 14.0, y, SIDE - 28.0, 32.0), 1.0) } else if self.hover == Some(first + i) { c.rect(14.0, y, SIDE - 28.0, 32.0, 10.0, &alpha(ink, 0.07).into()) }
            page_icon(c, p, 20.0, y + 4.0);
            c.text(p.name, 54.0, y, SIDE - 70.0, 32.0, Put::new(13.5, if on { Face::TextBold } else { Face::Text }).middle(), &if on { fill.1 } else { ink }.into());
        }
        if self.hover == Some(shop_at) { c.rect(14.0, shop, SIDE - 28.0, 32.0, 10.0, &alpha(ink, 0.07).into()) } crate::menu::tile(c, "market", 20.0, shop + 4.0, 24.0); c.text("Marketplace", 54.0, shop, SIDE - 90.0, 32.0, Put::new(13.5, Face::Text).middle(), &ink.into());
        { let (x, y) = (SIDE - 32.0, shop + 16.0); let k: Brush = sub.into(); c.line((x - 3.2, y + 3.2), (x + 3.2, y - 3.2), &k, 1.4, false); c.line((x - 1.4, y - 3.4), (x + 3.4, y - 3.4), &k, 1.4, false); c.line((x + 3.4, y - 3.4), (x + 3.4, y + 1.4), &k, 1.4, false) }
        if let Some(s) = self.focus.filter(|_| self.ring).and_then(|i| self.spots.get(i)) { let r = s.r; c.frame(r[0] - 2.0, r[1] - 2.0, r[2] + 4.0, r[3] + 4.0, (r[3] / 2.0 + 2.0).min(12.0), &if dark { WHITE } else { [20.0, 24.0, 40.0, 1.0] }.into(), 2.0) }
    }
    fn wide(ctl: &Ctl) -> f32 { match ctl { Ctl::Toggle(..) => 42.0, Ctl::Button("", ..) => 90.0, Ctl::Button(t, ..) => text_width(t, 13.0, Face::Text) + 30.0, Ctl::Slider { .. } => 254.0, Ctl::Choice(t, _) => text_width(t, 13.0, Face::Text) + 46.0, Ctl::Themes(_) | Ctl::Gallery(_) => 0.0, Ctl::Colors(_) => 9.0 * 30.0, Ctl::Pics(..) => 0.0, Ctl::Swatches { list, auto, .. } => (list.len() + 1 + usize::from(*auto)) as f32 * 25.0, Ctl::Sign(..) => 28.0 } }
    fn room(r: &Row, width: f32) -> f32 { width - 36.0 - r.ctls.iter().map(|c| Self::wide(c) + 10.0).sum::<f32>() - if r.pic.is_some() { 112.0 } else if r.icon.is_some() { 42.0 } else { 0.0 } }
    fn cards(k: &str, n: usize, w: f32) -> (usize, f32, f32) { let n = n.min(((w - 24.0) / 112.0).floor().max(2.0) as usize); let cw = (w - 36.0 - 10.0 * (n as f32 - 1.0)) / n as f32; (n, cw, options(k).len().div_ceil(n) as f32 * 94.0) }
    fn high(&self, r: &Row, width: f32) -> f32 {
        if let Some(Ctl::Pics(k, _, n)) = r.ctls.first() { return 38.0 + if r.sub.is_empty() { 0.0 } else { 18.0 } + Self::cards(k, *n, width).2 + 4.0 }
        if matches!(r.ctls.first(), Some(Ctl::Themes(_))) { return 134.0 }
        if matches!(r.ctls.first(), Some(Ctl::Gallery(_))) { return Self::gallery_size(width).2 }
        let n = if r.sub.is_empty() { 0 } else { text_lines(&r.sub, 12.0, Face::Text, Self::room(r, width)).min(3) };
        (40.0 + n as f32 * 15.0 + if n > 0 { 6.0 } else { 8.0 }).max(if r.pic.is_some() { 76.0 } else { 0.0 })
    }
    #[allow(clippy::too_many_arguments)]
    fn row(&mut self, c: &mut Canvas, r: &Row, x: f32, y: f32, w: f32, h: f32, f: &Facts, l: &Look, fill: (Rgba, Rgba), bottom: f32) {
        let (ink, sub, dark) = (l.text(), l.sub(), l.dark);
        let seen = y < bottom && y + h > 0.0;
        if let Some(Ctl::Themes(now)) = r.ctls.first() { return self.themes(c, now, x, y, w, l) }
        if let Some(Ctl::Gallery(now)) = r.ctls.first() { return self.gallery(c, now, x, y, w, l, bottom) }
        if let Some(Ctl::Pics(k, now, n)) = r.ctls.first() {
            if seen { c.text(&r.title, x + 18.0, y + 11.0, w - 36.0, 18.0, Put::new(13.5, Face::Text), &ink.into()); if !r.sub.is_empty() { c.text(&r.sub, x + 18.0, y + 30.0, w - 36.0, 16.0, Put::new(12.0, Face::Text), &sub.into()) } }
            let y = y + 38.0 + if r.sub.is_empty() { 0.0 } else { 18.0 }; let (n, cw, _) = Self::cards(k, *n, w);
            for (i, (v, name)) in options(k).iter().enumerate() {
                let (px, py) = (x + 18.0 + (i % n) as f32 * (cw + 10.0), y + (i / n) as f32 * 94.0); let name = crate::lang::t(name); let (over, _) = self.spot([px, py, cw, 86.0], Act::Set(k.to_string(), v.to_string()), name); if py + 94.0 < 0.0 || py > bottom { continue }
                let on = now == v; if on || over { c.rect(px - 4.0, py - 4.0, cw + 8.0, 90.0, 12.0, &alpha(if on { l.accent } else { ink }, if on { 0.24 } else { 0.08 }).into()) }
                sketch(c, k, v, [px, py, cw, 60.0], l); if on { c.frame(px - 1.0, py - 1.0, cw + 2.0, 62.0, 9.0, &l.accent.into(), 2.0) }
                c.text(name, px, py + 62.0, cw, 22.0, Put::new(12.0, if on { Face::TextBold } else { Face::Text }).center().middle(), &ink.into());
            }
            return
        }
        let mut tx = x + 18.0;
        if let Some(p) = &r.icon { if seen { let k = (34.0 / p.width() as f32).min(30.0 / p.height() as f32); let (iw, ih) = (p.width() as f32 * k, p.height() as f32 * k); c.image(p, tx + (32.0 - iw) / 2.0, y + (h - ih) / 2.0, iw, ih, 0.0, true, 1.0) } tx += 42.0 }
        if let Some(p) = &r.pic { if seen { c.image(p, tx, y + 10.0, 96.0, h - 20.0, 0.0, true, 1.0) } tx += 112.0 }
        let room = Self::room(r, w);
        if seen {
            let n = if r.sub.is_empty() { 0 } else { text_lines(&r.sub, 12.0, Face::Text, room).min(3) };
            let ty = y + (h - 18.0 - if n > 0 { n as f32 * 15.0 + 2.0 } else { 0.0 }) / 2.0;
            c.text(&r.title, tx, ty, room, 18.0, Put::new(13.5, Face::Text), &ink.into());
            if n > 0 { c.text(&r.sub, tx, ty + 20.0, room, 15.0 * n as f32, Put::new(12.0, Face::Text).wrap(), &sub.into()) }
        }
        // the controls stand on the right, in the order they're written
        let mut cx = x + w - 18.0 - r.ctls.iter().map(Self::wide).sum::<f32>() - 10.0 * r.ctls.len().saturating_sub(1) as f32;
        let mid = y + h / 2.0;
        for ctl in &r.ctls {
            let cw = Self::wide(ctl);
            match ctl {
                Ctl::Toggle(on, act) => {
                    self.spot([cx, mid - 12.0, 42.0, 24.0], act.clone(), &r.title);
                    let v = self.slide_to(&format!("{act:?}"), *on, f.still);
                    if seen {
                        c.rect(cx, mid - 12.0, 42.0, 24.0, 12.0, &alpha(ink, if dark { 0.22 } else { 0.2 }).into());
                        if v > 0.0 { c.rect(cx, mid - 12.0, 42.0, 24.0, 12.0, &alpha(l.accent, v).into()) }
                        c.circle(cx + 12.0 + 18.0 * v, mid + 0.8, 9.8, &[0.0, 0.0, 0.0, 0.18].into()); c.circle(cx + 12.0 + 18.0 * v, mid, 9.5, &WHITE.into());
                    }
                }
                // a number that changes by itself
                Ctl::Button("", act, _) => if seen { let s = if *act == Act::Do("memory".into()) { format!("{:.0} MB", f.memory) } else if f.cpu < 0.05 { "0 %".into() } else { format!("{:.1} %", f.cpu) }; c.text(&s, cx, y, cw, h, Put::new(15.0, Face::TextBold).right().middle(), &ink.into()) },
                Ctl::Button(t, act, main) => {
                    let (over, down) = self.spot([cx, mid - 15.0, cw, 30.0], act.clone(), t);
                    if seen {
                        let b: Rgba = if *main { fill.0 } else { alpha(ink, if dark { 0.11 } else { 0.08 }) };
                        c.rect(cx, mid - 15.0, cw, 30.0, 15.0, &b.into());
                        if over || down { c.rect(cx, mid - 15.0, cw, 30.0, 15.0, &alpha(if *main { fill.1 } else { ink }, if down { 0.16 } else { 0.08 }).into()) }
                        c.text(t, cx, mid - 15.0, cw, 30.0, Put::new(13.0, Face::Text).center().middle(), &if *main { fill.1 } else { ink }.into());
                    }
                }
                Ctl::Choice(t, act) => {
                    let (over, _) = self.spot([cx, mid - 15.0, cw, 30.0], act.clone(), t);
                    if seen { c.rect(cx, mid - 15.0, cw, 30.0, 15.0, &alpha(ink, if over { 0.18 } else if dark { 0.11 } else { 0.08 }).into()); c.text(t, cx + 15.0, mid - 15.0, cw - 40.0, 30.0, Put::new(13.0, Face::Text).middle(), &ink.into()); let a = cx + cw - 18.0; for d in [-1.0, 1.0] { c.line((a - 3.5, mid + 2.4 * d), (a, mid + 5.6 * d), &sub.into(), 1.5, false); c.line((a, mid + 5.6 * d), (a + 3.5, mid + 2.4 * d), &sub.into(), 1.5, false) } }
                }
                Ctl::Slider { key, min, max, step, value, shows } => {
                    let (sx, sw) = (cx + 74.0, 180.0);
                    self.spot([sx, mid - 14.0, sw, 28.0], Act::Slide { key: key.to_string(), min: *min, max: *max, step: *step }, &format!("{value}"));
                    if seen {
                        let at = sx + 10.0 + (sw - 20.0) * (value - min) / (max - min);
                        c.text(shows, cx, y, 62.0, h, Put::new(13.0, Face::Text).right().middle(), &ink.into());
                        c.rect(sx + 8.0, mid - 2.5, sw - 16.0, 5.0, 2.5, &alpha(ink, 0.18).into()); c.rect(sx + 8.0, mid - 2.5, at - sx - 8.0, 5.0, 2.5, &l.accent.into());
                        c.circle(at, mid + 1.0, 9.8, &[0.0, 0.0, 0.0, 0.25].into()); c.circle(at, mid, 9.0, &WHITE.into());
                    }
                }
                Ctl::Colors(now) => {
                    let mut own = true;
                    for (i, k) in COLORS.iter().enumerate() {
                        let (col, mx) = (hex(&format!("#{k}")).unwrap(), cx + 15.0 + 30.0 * i as f32);
                        let same = col == *now; own &= !same;
                        let (over, _) = self.spot([mx - 15.0, mid - 15.0, 30.0, 30.0], Act::Set("Accent".into(), k.to_string()), k);
                        c.circle(mx, mid, if over { 10.5 } else { 9.5 }, &col.into());
                        if same { c.arc(mx, mid, 13.0, 0.0, 360.0, 2.0, &ink.into()) }
                    }
                    let mx = cx + 15.0 + 240.0;
                    let (over, _) = self.spot([mx - 15.0, mid - 15.0, 30.0, 30.0], Act::Do("color".into()), "Your own color");
                    let r = if over { 10.5 } else { 9.5 };
                    if own { c.circle(mx, mid, r, &(*now).into()); c.arc(mx, mid, 13.0, 0.0, 360.0, 2.0, &ink.into()) }
                    else { let s: Vec<Rgba> = ["#FF5F6D", "#FFC371", "#47E0A0", "#4AA8FF", "#B26BFF"].iter().map(|h| hex(h).unwrap()).collect(); c.circle(mx, mid, r, &Brush::across(s, 45.0, mx - r, mid - r, 2.0 * r, 2.0 * r)); c.icon("plus", mx - 5.0, mid - 5.0, 10.0, &WHITE.into()); }
                }
                Ctl::Sign(sign, name, act) => {
                    let (over, down) = self.spot([cx, mid - 14.0, 28.0, 28.0], act.clone(), name);
                    if seen { c.circle(cx + 14.0, mid, 13.0, &alpha(ink, if down { 0.26 } else if over { 0.2 } else { 0.08 }).into()); c.icon(sign, cx + 8.0, mid - 6.0, 12.0, &ink.into()); }
                }
                Ctl::Swatches { key, now, list, auto, own } => {
                    let at = |i: usize| cx + 12.5 + 25.0 * i as f32; let same = |a: &str| a.trim_start_matches('#').eq_ignore_ascii_case(now.trim().trim_start_matches('#')); let mut known = false; let mut i = 0;
                    if *auto {
                        let (over, _) = self.spot([at(0) - 12.5, mid - 13.0, 25.0, 26.0], Act::Set(key.to_string(), String::new()), "Automatic"); let r = if over { 9.5 } else { 8.5 };
                        c.circle(at(0), mid, r, &Brush::across(vec![[250.0, 250.0, 252.0, 1.0], [28.0, 28.0, 32.0, 1.0]], 45.0, at(0) - r, mid - r, 2.0 * r, 2.0 * r)); if now.trim().is_empty() { known = true; c.arc(at(0), mid, 11.5, 0.0, 360.0, 1.8, &ink.into()) } i = 1;
                    }
                    for (h, name) in list.iter() { let (over, _) = self.spot([at(i) - 12.5, mid - 13.0, 25.0, 26.0], Act::Set(key.to_string(), h.to_string()), name); let r = if over { 9.5 } else { 8.5 }; c.circle(at(i), mid, r, &hex(h).unwrap().into()); c.arc(at(i), mid, r, 0.0, 360.0, 0.8, &alpha(ink, 0.25).into()); if same(h) { known = true; c.arc(at(i), mid, 11.5, 0.0, 360.0, 1.8, &ink.into()) } i += 1 }
                    let (over, _) = self.spot([at(i) - 12.5, mid - 13.0, 25.0, 26.0], Act::Do(own.to_string()), "Your own color"); let (mx, r) = (at(i), if over { 9.5 } else { 8.5 });
                    if let Some(k) = hex(now.trim()).filter(|_| !known) { c.circle(mx, mid, r, &k.into()); c.arc(mx, mid, 11.5, 0.0, 360.0, 1.8, &ink.into()) }
                    else { let s: Vec<Rgba> = ["#FF5F6D", "#FFC371", "#47E0A0", "#4AA8FF", "#B26BFF"].iter().map(|h| hex(h).unwrap()).collect(); c.circle(mx, mid, r, &Brush::across(s, 45.0, mx - r, mid - r, 2.0 * r, 2.0 * r)); c.icon("plus", mx - 4.5, mid - 4.5, 9.0, &WHITE.into()); }
                }
                Ctl::Themes(_) | Ctl::Gallery(_) | Ctl::Pics(..) => {}
            }
            cx += cw + 10.0;
        }
    }
    /// Three little pictures: the same as Windows, light, dark.
    fn gallery_size(w: f32) -> (usize, f32, f32) { let n = ((w - 24.0) / 128.0).floor().max(3.0) as usize; let cw = (w - 36.0 - 10.0 * (n as f32 - 1.0)) / n as f32; (n, cw, 18.0 + crate::themes::ALL.len().div_ceil(n) as f32 * 92.0) }
    /// Every theme as a small picture of itself. A click puts it on.
    #[allow(clippy::too_many_arguments)]
    fn gallery(&mut self, c: &mut Canvas, now: &str, x: f32, y: f32, w: f32, l: &Look, bottom: f32) {
        let (n, cw, _) = Self::gallery_size(w);
        for (i, t) in crate::themes::ALL.iter().enumerate() {
            let (px, py) = (x + 18.0 + (i % n) as f32 * (cw + 10.0), y + 14.0 + (i / n) as f32 * 92.0); let (over, _) = self.spot([px, py, cw, 84.0], Act::Do(format!("theme:{}", t.id)), t.name); if py + 90.0 < 0.0 || py > bottom { continue }
            let on = now == t.id; if on || over { c.rect(px - 4.0, py - 4.0, cw + 8.0, 88.0, 12.0, &alpha(if on { l.accent } else { l.text() }, if on { 0.24 } else { 0.08 }).into()) }
            let dark = match t.mode { "Light" => false, "Dark" => true, _ => l.dark }; let e = t.colors(dark); let k = hex(&format!("#{}", t.accent)).unwrap_or(WHITE); let r = (t.radius as f32 * 0.55).min(12.0);
            c.rect(px, py, cw, 56.0, 8.0, &Brush::across(["#5B6FE0", "#A77BD6", "#F0A08C"].iter().map(|h| hex(h).unwrap()).collect(), 25.0, px, py, cw, 56.0)); let (bx, by, bw, bh) = (px + 14.0, py + 9.0, cw - 28.0, 38.0); let a = if t.solid() { 1.0 } else { (t.tint as f32 / 100.0 + 0.25).min(0.95) };
            c.rect(bx, by, bw, bh, r, &Brush::across(vec![alpha(e[0], a), alpha(e[1], a)], 90.0, bx, by, bw, bh)); if let Some(g) = t.glow() { c.rect(bx, by, bw, bh, r, &Brush::across(vec![alpha(k, 0.3), alpha(k, 0.0), alpha(g, 0.0), alpha(g, 0.3)], 45.0, bx, by, bw, bh)) } if t.neon() { c.frame(bx + 0.6, by + 0.6, bw - 1.2, bh - 1.2, r, &Brush::across(vec![k, t.glow().unwrap_or(k)], 45.0, bx, by, bw, bh), 1.4) }
            c.circle(bx + 10.0, by + 10.0, 3.0, &k.into()); c.rect(bx + 17.0, by + 8.5, bw * 0.4, 3.0, 1.5, &alpha(if dark { WHITE } else { [20.0, 24.0, 40.0, 1.0] }, 0.6).into()); for q in 0..3 { c.rect(bx + 8.0 + q as f32 * 16.0, by + 20.0, 10.0, 11.0, 2.5, &hex(["#FF9F40", "#5E9BFF", "#FF5C7A"][q]).unwrap().into()) }
            c.text(t.name, px, py + 60.0, cw, 20.0, Put::new(12.0, if on { Face::TextBold } else { Face::Text }).center().middle(), &l.text().into());
        }
    }
    fn themes(&mut self, c: &mut Canvas, now: &str, x: f32, y: f32, w: f32, l: &Look) {
        let cw = (w - 36.0 - 24.0) / 3.0;
        for (i, (k, name)) in [("Auto", "Same as Windows"), ("Light", "Light"), ("Dark", "Dark")].iter().enumerate() {
            let name = crate::lang::t(name);
            let (px, py) = (x + 18.0 + i as f32 * (cw + 12.0), y + 14.0);
            let (over, _) = self.spot([px, py, cw, 106.0], Act::Set("Theme".into(), k.to_string()), name);
            let on = now == *k;
            c.rect(px, py, cw, 106.0, 11.0, &alpha(if on { l.accent } else { l.text() }, if on { 0.2 } else if over { 0.1 } else { 0.05 }).into());
            if on { c.frame(px + 1.0, py + 1.0, cw - 2.0, 104.0, 10.0, &l.accent.into(), 2.0) }
            let (bx, by, bw, bh) = (px + 8.0, py + 8.0, cw - 16.0, 66.0);
            c.rect(bx, by, bw, bh, 7.0, &Brush::across(["#5B6FE0", "#A77BD6", "#F0A08C"].iter().map(|h| hex(h).unwrap()).collect(), 25.0, bx, by, bw, bh));
            let mini = |c: &mut Canvas, x0: f32, ww: f32, dark: bool, words: bool| {
                let (b, t) = if dark { ([26.0, 29.0, 42.0, 0.94], [255.0, 255.0, 255.0, 0.55]) } else { ([255.0, 255.0, 255.0, 0.94], [20.0, 24.0, 40.0, 0.45]) };
                c.rect(x0, by + 13.0, ww, 40.0, 6.0, &b.into());
                if words { c.circle(x0 + 9.0, by + 22.0, 2.5, &l.accent.into()); c.rect(x0 + 15.0, by + 20.5, ww * 0.4, 3.0, 1.5, &t.into()); for k in 0..3 { c.rect(x0 + 8.0 + k as f32 * 15.0, by + 32.0, 10.0, 13.0, 2.5, &[["#FF9F40", "#5E9BFF", "#FF5C7A"][k]].map(|h| hex(h).unwrap())[0].into()) } }
            };
            let m = bw * 0.62; let x0 = bx + (bw - m) / 2.0;
            match i { 0 => { mini(c, x0 - 8.0, m * 0.55, false, true); mini(c, x0 + m * 0.5, m * 0.55, true, true) } 1 => mini(c, x0, m, false, true), _ => mini(c, x0, m, true, true) }
            c.text(name, px, py + 79.0, cw, 20.0, Put::new(12.5, if on { Face::TextBold } else { Face::Text }).center().middle(), &l.text().into());
        }
    }
}
#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Key { Tab(bool), Enter, Space, Left, Right, Up, Down, PageUp, PageDown, Find, Esc }

fn page_icon(c: &mut Canvas, p: &Page, x: f32, y: f32) {
    c.rect(x, y, 24.0, 24.0, 7.0, &Brush::across(p.tile.iter().map(|h| hex(h).unwrap()).collect(), 90.0, x, y, 24.0, 24.0));
    let white: Brush = WHITE.into();
    match p.icon {
        "" => c.half(x + 12.0, y + 12.0, 6.0, &white, 1.6),
        "widgets" => for (dx, dy) in [(6.0, 6.0), (13.0, 6.0), (6.0, 13.0), (13.0, 13.0)] { c.rect(x + dx, y + dy, 5.4, 5.4, 1.7, &white) },
        "dock" => { c.frame(x + 4.5, y + 6.0, 15.0, 12.0, 3.0, &white, 1.5); c.rect(x + 7.0, y + 13.6, 10.0, 2.6, 1.3, &white) }
        "bar" => { c.frame(x + 4.5, y + 6.0, 15.0, 12.0, 3.0, &white, 1.5); c.rect(x + 4.5, y + 6.0, 15.0, 4.0, 2.0, &white) }
        "screen" => { c.frame(x + 4.5, y + 5.5, 15.0, 10.5, 2.5, &white, 1.5); c.line((x + 9.0, y + 18.6), (x + 15.0, y + 18.6), &white, 1.6, false) }
        "find" => crate::views::glyph(c, "find", x + 11.5, y + 11.5, WHITE),
        "about" => { c.circle(x + 12.0, y + 7.6, 1.5, &white); c.line((x + 12.0, y + 11.4), (x + 12.0, y + 17.0), &white, 2.4, false) }
        n => { c.icon(n, x + 5.0, y + 5.0, 14.0, &white); }
    }
}
/// Made-up facts, for tests and pictures.
pub fn sample(pics: impl Fn(&crate::code::Design, bool) -> Option<Rc<Pixmap>>) -> Facts {
    Facts { env: "Main".into(), dock: [("Start", "Start button"), ("File Explorer", "App"), ("Documents", "Panel"), ("Clock", "Widget"), ("Recycle Bin", "")].iter().map(|d| DockFact { key: d.0.into(), name: d.0.into(), about: d.1, icon: None }).collect(),
        widgets: crate::info::builtin().into_iter().map(|(id, name, d)| WidgetFact { about: about(&id).into(), on: matches!(id.as_str(), "clock" | "calendar" | "system" | "weather" | "todo" | "notes"), mine: false, pic: pics(&d, true), id, name }).collect(),
        panels: [("cat.apps", "Apps & Shortcuts", 5, true), ("cat.folders", "Folders", 3, true), ("cat.docs", "Documents", 6, true), ("cat.archives", "Archives", 0, false), ("cust.1", "School", 4, true), ("folder.1", "Downloads", 38, true)].map(|p| PanelFact { id: p.0.into(), name: p.1.into(), files: p.2, on: p.3 }).into(),
        rules: vec![("*.pdf".into(), "School".into())], startup: true, place: "Lisbon".into(), countdown: String::new(), taken: vec![], memory: 14.2, cpu: 0.12, still: true, spot: "Win + Space".into(),
    }
}
