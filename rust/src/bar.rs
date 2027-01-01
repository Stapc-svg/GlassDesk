//! The bar at the top of the screen: what it shows and how it looks. No Windows code.
use crate::{dock::{self, Style}, fence::{Glass, Look}, gfx::*, glass::Back, views::glyph};
use serde_json::Value;
use std::rc::Rc;
use tiny_skia::Pixmap;

pub struct Spot { pub r: [f32; 4], pub cmd: String, pub tip: String }
/// Everything there can be, and its name in the settings.
pub const SHOWS: [(&str, &str); 10] = [("app", "The app in front"), ("title", "The name of its window"), ("tray", "Background apps"), ("net", "Network speed"), ("battery", "Battery"), ("wifi", "Wi-Fi"), ("volume", "Sound"), ("search", "Search"), ("control", "Control Center"), ("date", "Date")];
pub fn style(c: &crate::cfg::Cfg, dark: bool) -> Style {
    let mut s = Style::from(c, dark); s.radius = 0.0; s.border = false; s.shine = false;
    let mut set = |look: &str, dark: bool| { s.dark = dark; s.look = look.into(); s.base = Look::from(c, dark) };
    match c.get("MenuBarLook").unwrap_or("auto").trim() { "dark" => set("dark", true), "light" => set("light", false), "clear" => { set("clear", dark); s.base.glass = Glass::Clear; s.base.solid = false; s.base.tint = 0.05 } "black" => { set("black", true); s.base.ends = [[0.0, 0.0, 0.0, 1.0]; 2]; s.base.solid = true; s.base.glow = None } _ => {} }
    s
}
/// Draws the bar, `w` wide and `h` high, and says where everything is.
pub fn draw(c: &mut Canvas, s: &Style, w: f32, h: f32, glass: Option<&Back>, d: &Value, icon: &dyn Fn(&str) -> Option<Rc<Pixmap>>, over: Option<usize>) -> Vec<Spot> {
    let shows = d["shows"].as_str().unwrap_or(""); let has = |k: &str| shows.split(',').any(|x| x.trim() == k);
    let ink = s.ink(); let mut l: Vec<Spot> = vec![]; let z = (h / 28.0).clamp(0.8, 1.5); let mid = h / 2.0;
    dock::panel(c, s, [0.0, 0.0, w, h], glass);
    c.line((0.0, h - 0.5), (w, h - 0.5), &alpha(ink, 0.1).into(), 1.0, false);
    let isle = d["island"].as_str().unwrap_or("notch"); let iw = if isle == "off" { 0.0 } else { 196.0 * z };
    let face = |b: bool| if b { Face::TextBold } else { Face::Text };
    let put = |c: &mut Canvas, l: &mut Vec<Spot>, r: [f32; 4], cmd: &str, tip: &str| { if over == Some(l.len()) { c.rect(r[0], 3.0, r[2], h - 6.0, 6.0 * z, &alpha(ink, 0.13).into()) } l.push(Spot { r, cmd: cmd.into(), tip: tip.into() }) };
    // left: all apps, the app in front, its window
    let mut x = 8.0; put(c, &mut l, [x, 0.0, 28.0 * z, h], "gd:apps", "Applications");
    for (dx, dy) in [(0.0, 0.0), (7.0, 0.0), (0.0, 7.0), (7.0, 7.0)] { c.rect(x + (7.5 + dx) * z, mid + (-6.5 + dy) * z, 5.6 * z, 5.6 * z, 1.7 * z, &ink.into()) }
    x += 34.0 * z; let end = (w - iw) / 2.0 - 12.0;
    let app = d["app"].as_str().unwrap_or("");
    if has("app") && !app.is_empty() { let tw = text_width(app, 13.0 * z, Face::TextBold).min(end - x); put(c, &mut l, [x - 6.0, 0.0, tw + 12.0, h], "bar:app", ""); c.text(app, x, 0.0, tw + 1.0, h, Put::new(13.0 * z, face(true)).middle(), &ink.into()); x += tw + 16.0 }
    let title = d["title"].as_str().unwrap_or(""); if has("title") && !title.is_empty() && title != app && end > x + 30.0 { c.text(title, x, 0.0, end - x, h, Put::new(12.5 * z, face(false)).middle(), &alpha(ink, 0.66).into()) }
    // right, from the edge inwards
    let mut x = w - 10.0;
    let date = d["date"].as_str().unwrap_or(""); let tw = text_width(date, 13.0 * z, Face::Text) + 14.0; x -= tw; put(c, &mut l, [x, 0.0, tw, h], "gd:widgets", "Your widgets"); c.text(date, x, 0.0, tw, h, Put::new(13.0 * z, face(false)).center().middle(), &ink.into());
    let sign = |c: &mut Canvas, l: &mut Vec<Spot>, x: &mut f32, g: &str, cmd: &str, tip: &str| { *x -= 28.0 * z; let i = l.len(); if over == Some(i) { c.rect(*x, 3.0, 28.0 * z, h - 6.0, 6.0 * z, &alpha(ink, 0.13).into()) } l.push(Spot { r: [*x, 0.0, 28.0 * z, h], cmd: cmd.into(), tip: tip.into() }); let mut t = Canvas::new(28.0, 28.0, c.s * z); glyph(&mut t, g, 14.0, 14.0, ink); c.px.draw_pixmap(((*x + c.ox) * c.s) as i32, ((mid - 14.0 * z + c.oy) * c.s) as i32, t.px.as_ref(), &Default::default(), Default::default(), None) };
    if has("control") { sign(c, &mut l, &mut x, "control", "gd:control", "Control Center") } if has("search") { sign(c, &mut l, &mut x, "find", "gd:search", "Search") }
    if has("volume") && !d["vol"].is_null() { sign(c, &mut l, &mut x, if d["mute"].as_bool() == Some(true) || d["vol"].as_f64() == Some(0.0) { "mute" } else { "sound" }, "volume:", &crate::lang::f("Sound {0} %. Scroll to change it", (d["vol"].as_f64().unwrap_or(0.0) * 100.0).round())) }
    if has("wifi") { let air = d["air"].as_bool() == Some(true); sign(c, &mut l, &mut x, if air { "wifi" } else if d["online"].as_bool() == Some(true) { "cable" } else { "wifi-off" }, "url:ms-availablenetworks:", d["ssid"].as_str().unwrap_or("Network")) }
    if let Some(v) = d["battery"].as_f64().filter(|_| has("battery")) {
        let v = v as f32; let how = d["batstyle"].as_str().unwrap_or("percent"); let t = format!("{:.0}%", v * 100.0); let tw = if how == "icon" { 0.0 } else { text_width(&t, 12.0 * z, Face::Text) + 5.0 }; let bw = if how == "text" { 0.0 } else { 27.0 * z };
        x -= tw + bw + 12.0; put(c, &mut l, [x, 0.0, tw + bw + 12.0, h], "url:ms-settings:powersleep", if d["charging"].as_bool() == Some(true) { "Charging" } else { "Battery" }); let q = x + 6.0;
        if bw > 0.0 { let k: Rgba = if d["charging"].as_bool() == Some(true) { [48.0, 209.0, 88.0, 1.0] } else if v < 0.2 { [255.0, 69.0, 58.0, 1.0] } else { ink }; c.frame(q, mid - 5.5 * z, 22.0 * z, 11.0 * z, 3.4 * z, &alpha(ink, 0.6).into(), 1.2); c.rect(q + 23.2 * z, mid - 2.0 * z, 1.8 * z, 4.0 * z, 0.9 * z, &alpha(ink, 0.6).into()); c.rect(q + 2.0 * z, mid - 3.5 * z, 18.0 * z * v.max(0.08), 7.0 * z, 1.8 * z, &k.into()) }
        if tw > 0.0 { c.text(&t, q + bw + 2.0, 0.0, tw, h, Put::new(12.0 * z, face(false)).middle(), &ink.into()) }
    }
    if has("net") { let v = |k: &str| { let v = d["net"][k].as_f64().unwrap_or(0.0); if v > 1048576.0 { format!("{:.1} MB/s", v / 1048576.0) } else { format!("{:.0} KB/s", v / 1024.0) } }; let nw = 122.0 * z; x -= nw + 8.0; put(c, &mut l, [x, 0.0, nw + 8.0, h], "url:ms-settings:network-status", "Network speed"); c.text(&format!("↓ {}", v("down")), x + 4.0, 0.0, nw / 2.0, h, Put::new(11.0 * z, face(false)).middle(), &alpha(ink, 0.85).into()); c.text(&format!("↑ {}", v("up")), x + 6.0 + nw / 2.0, 0.0, nw / 2.0, h, Put::new(11.0 * z, face(false)).middle(), &alpha(ink, 0.85).into()) }
    if has("tray") { for t in d["tray"].as_array().into_iter().flatten().take(9) { let (n, k) = (t["name"].as_str().unwrap_or(""), t["icon"].as_str().unwrap_or("")); if x < (w + iw) / 2.0 + 60.0 { break } x -= 26.0 * z; put(c, &mut l, [x, 0.0, 26.0 * z, h], &format!("tray:{}", t["exe"].as_str().unwrap_or("")), n); let r = [x + 5.0 * z, mid - 8.0 * z, 16.0 * z, 16.0 * z]; if let Some(p) = icon(k) { dock::put(c, &p, r, 1.0) } else { c.rect(r[0], r[1], r[2], r[3], 4.0, &alpha(ink, 0.3).into()); c.text(&n.chars().take(1).collect::<String>().to_uppercase(), r[0], r[1], r[2], r[3], Put::new(10.0 * z, face(true)).center().middle(), &ink.into()) } } }
    // the island in the middle
    if isle != "off" {
        let (ix, black): (f32, Brush) = ((w - iw) / 2.0, [0.0, 0.0, 0.0, 1.0].into());
        if isle == "pill" { c.rect(ix, 3.0, iw, h - 6.0, h / 2.0, &black) } else { c.rect(ix, -14.0, iw, h + 14.0, 9.0 * z, &black) }
        let i = l.len(); if over == Some(i) { c.rect(ix, if isle == "pill" { 3.0 } else { -14.0 }, iw, if isle == "pill" { h - 6.0 } else { h + 14.0 }, 9.0 * z, &[255.0, 255.0, 255.0, 0.1].into()) }
        l.push(Spot { r: [ix, 0.0, iw, h], cmd: "tasks:".into(), tip: "Task Manager".into() });
        let parts: Vec<&str> = d["isleshows"].as_str().unwrap_or("cpu,ram").split(',').map(str::trim).filter(|p| !p.is_empty()).take(3).collect(); let pw = iw / parts.len().max(1) as f32;
        for (n, p) in parts.iter().enumerate() {
            let px = ix + pw * n as f32; let white: Brush = [255.0, 255.0, 255.0, 0.92].into();
            let ring = |c: &mut Canvas, v: f64, k: &str| { let t = format!("{:.0}%", v * 100.0); let tw = text_width(&t, 12.0 * z, Face::Text); let q = px + (pw - tw - 19.0 * z) / 2.0; c.ring(q + 6.5 * z, mid, 6.5 * z, v as f32, 2.4 * z, &hex(k).unwrap().into(), [255.0, 255.0, 255.0, 0.2]); c.text(&t, q + 19.0 * z, 0.0, tw + 4.0, h, Put::new(12.0 * z, Face::Text).middle(), &white) };
            match *p { "cpu" => ring(c, d["system"]["cpu"].as_f64().unwrap_or(0.0), "#FF9F0A"), "ram" => ring(c, d["system"]["memory"].as_f64().unwrap_or(0.0), "#64D2FF"),
                "net" => { let v = |k: &str| { let v = d["net"][k].as_f64().unwrap_or(0.0); if v > 1048576.0 { format!("{:.1}M", v / 1048576.0) } else { format!("{:.0}K", v / 1024.0) } }; c.text(&format!("↓{} ↑{}", v("down"), v("up")), px, 0.0, pw, h, Put::new(11.0 * z, Face::Text).center().middle(), &white) }
                "music" => c.text(d["music"]["title"].as_str().unwrap_or("No music"), px + 8.0, 0.0, pw - 16.0, h, Put::new(11.5 * z, Face::Text).center().middle(), &white), _ => {} }
        }
    }
    l
}
pub fn sample() -> Value { serde_json::json!({ "shows": SHOWS.map(|s| s.0).join(","), "app": "Browser", "title": "Weekend trip ideas", "date": "Thu 22 Oct  09:41", "vol": 0.6, "air": true, "ssid": "Home", "online": true, "battery": 0.82, "tray": [{ "name": "Discord", "exe": "a" }, { "name": "Steam", "exe": "b" }], "system": { "cpu": 0.15, "memory": 0.59 }, "island": "notch", "isleshows": "cpu,ram" }) }
