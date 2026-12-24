//! Pictures behind the clock and the weather: photos for the time of day, a drawn sky, and the weather. The picture fills the top and fades into the glass. No Windows code.
use crate::gfx::*;
use tiny_skia::{BlendMode, FillRule, GradientStop, Paint, PathBuilder, Pixmap, PixmapPaint, Point, RadialGradient, SpreadMode, Transform};

/// A small random number maker: the same clouds and stars every time.
struct Dice(u32);
impl Dice { fn next(&mut self) -> f32 { self.0 = self.0.wrapping_mul(1664525).wrapping_add(1013904223); (self.0 >> 8) as f32 / (1u32 << 24) as f32 } }

/// A soft round light: `c` in the middle, nothing at the edge. `solid` is how much of it stays full.
fn glow(p: &mut Pixmap, x: f32, y: f32, rx: f32, ry: f32, c: Rgba, solid: f32) {
    let col = |a: f32| tiny_skia::Color::from_rgba(c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, (c[3] * a).clamp(0.0, 1.0)).unwrap();
    let Some(g) = RadialGradient::new(Point::from_xy(0.0, 0.0), Point::from_xy(0.0, 0.0), 1.0, vec![GradientStop::new(0.0, col(1.0)), GradientStop::new(solid.clamp(0.0, 0.9), col(1.0)), GradientStop::new(solid + (1.0 - solid) * 0.5, col(0.42)), GradientStop::new(1.0, col(0.0))], SpreadMode::Pad, Transform::identity()) else { return };
    let Some(o) = PathBuilder::from_circle(0.0, 0.0, 1.0) else { return };
    p.fill_path(&o, &Paint { shader: g, anti_alias: true, ..Default::default() }, FillRule::Winding, Transform::from_row(rx, 0.0, 0.0, ry, x, y), None);
}
fn moon(c: &mut Canvas, x: f32, y: f32, r: f32) {
    let mut t = Canvas::new(c.px.width() as f32, c.px.height() as f32, 1.0); t.circle(x, y, r, &[238.0, 242.0, 255.0, 1.0].into());
    if let Some(o) = PathBuilder::from_circle(x + r * 0.62, y - r * 0.3, r) { t.px.fill_path(&o, &Paint { blend_mode: BlendMode::Clear, anti_alias: true, ..Default::default() }, FillRule::Winding, Transform::identity(), None); }
    c.px.draw_pixmap(0, 0, t.px.as_ref(), &PixmapPaint::default(), Transform::identity(), None);
}
fn stars(c: &mut Canvas, d: &mut Dice, n: usize, u: f32, deep: f32, a: f32) { let (w, h) = (c.px.width() as f32, c.px.height() as f32); for _ in 0..n { let (x, y, r, k) = (d.next() * w, d.next() * h * deep, (0.4 + d.next() * 0.9) * u, 0.32 + d.next() * 0.66); c.circle(x, y, r, &[255.0, 255.0, 255.0, k * a].into()) } }

/// The kind of sky for a weather code.
pub fn kind(code: i64, day: bool) -> &'static str {
    match code { 95.. => "storm", 71..=77 | 85 | 86 => "snow", 51..=67 | 80..=82 => "rain", 45 | 48 => "fog", 3 => if day { "overcast" } else { "overcast-night" }, 1 | 2 => if day { "partly" } else { "partly-night" }, _ => if day { "clear" } else { "clear-night" } }
}
pub fn weather(kind: &str, w: u32, h: u32) -> Pixmap {
    let mut c = Canvas::new(w as f32, h as f32, 1.0); let (w, h) = (w as f32, h as f32); let night = kind.ends_with("night"); let u = w.min(h * 2.0) / 330.0; let mut d = Dice(kind.bytes().fold(11u32, |a, b| a.wrapping_mul(31).wrapping_add(b as u32)));
    let (top, bot): (Rgba, Rgba) = match kind {
        "clear" => ([38.0, 120.0, 230.0, 1.0], [140.0, 200.0, 255.0, 1.0]), "partly" => ([52.0, 128.0, 220.0, 1.0], [160.0, 200.0, 240.0, 1.0]), "overcast" => ([96.0, 110.0, 132.0, 1.0], [160.0, 170.0, 186.0, 1.0]), "rain" => ([52.0, 62.0, 84.0, 1.0], [98.0, 110.0, 132.0, 1.0]),
        "storm" => ([30.0, 26.0, 52.0, 1.0], [70.0, 62.0, 100.0, 1.0]), "snow" => ([140.0, 160.0, 190.0, 1.0], [214.0, 224.0, 238.0, 1.0]), "fog" => ([130.0, 138.0, 150.0, 1.0], [190.0, 196.0, 204.0, 1.0]), _ => ([10.0, 16.0, 46.0, 1.0], [36.0, 48.0, 96.0, 1.0]),
    };
    c.rect(0.0, 0.0, w, h, 0.0, &Brush::across(vec![top, bot], 90.0, 0.0, 0.0, w, h));
    if night { stars(&mut c, &mut d, 70, u, 0.7, 1.0); let (x, y, r) = (w * 0.8, h * 0.24, 16.0 * u); glow(&mut c.px, x, y, r * 4.0, r * 4.0, [190.0, 205.0, 255.0, 0.28], 0.0); moon(&mut c, x, y, r) }
    if matches!(kind, "clear" | "partly") {
        let (x, y) = (w * 0.8, h * 0.22); for i in 0..8 { let a = i as f32 * std::f32::consts::FRAC_PI_4 + 0.2; c.line((x, y), (x + a.cos() * 140.0 * u, y + a.sin() * 140.0 * u), &[255.0, 250.0, 220.0, 0.08].into(), 10.0 * u, false) }
        glow(&mut c.px, x, y, 90.0 * u, 90.0 * u, [255.0, 230.0, 160.0, 0.6], 0.0); glow(&mut c.px, x, y, 34.0 * u, 34.0 * u, [255.0, 246.0, 210.0, 0.95], 0.35);
    }
    let n = match kind { "clear" | "clear-night" => 2, "fog" => 0, k if k.starts_with("partly") => 4, _ => 7 }; let mut cloud: Rgba = match kind { "storm" => [70.0, 64.0, 96.0, 1.0], "rain" => [112.0, 122.0, 142.0, 1.0], k if k.starts_with("overcast") => [190.0, 196.0, 208.0, 1.0], _ if night => [70.0, 82.0, 120.0, 1.0], _ => [255.0, 255.0, 255.0, 1.0] }; cloud[3] = if n == 2 { 0.4 } else if kind == "partly" { 0.5 } else { 0.8 };
    for _ in 0..n {
        let (x, y, s) = ((d.next() * 1.1 - 0.05) * w, (0.08 + d.next() * 0.42) * h, (46.0 + d.next() * 50.0) * u);
        for _ in 0..6 { let (px, py, r) = (x + (d.next() - 0.5) * s * 1.4, y + (d.next() - 0.5) * s * 0.35, s * (0.35 + d.next() * 0.3)); glow(&mut c.px, px, py, r, r * 0.8, cloud, 0.4) }
    }
    if matches!(kind, "rain" | "storm") { for _ in 0..90 { let (x, y, l, a) = (d.next() * (w + 40.0) - 20.0, d.next() * h, (10.0 + d.next() * 14.0) * u, 0.28 + d.next() * 0.35); c.line((x, y), (x - l * 0.28, y + l), &[200.0, 220.0, 255.0, a].into(), 1.3 * u, false) } }
    if kind == "storm" {
        let (x, y, s) = (w * 0.93, h * 0.12, h * 0.12); glow(&mut c.px, x - s * 0.05, y + s * 0.8, 70.0 * u, 70.0 * u, [200.0, 190.0, 255.0, 0.47], 0.0);
        let mut p = PathBuilder::new(); p.move_to(x, y); for (a, b) in [(-0.3, 0.9), (-0.08, 0.9), (-0.32, 1.8), (0.22, 0.65), (0.0, 0.65)] { p.line_to(x + s * a, y + s * b) } p.close(); if let Some(p) = p.finish() { c.fill(&p, &[255.0, 240.0, 170.0, 0.75].into()) }
    }
    if kind == "snow" { for _ in 0..80 { let (x, y, r, a) = (d.next() * w, d.next() * h, (0.75 + d.next() * 1.6) * u, 0.6 + d.next() * 0.4); c.circle(x, y, r, &[255.0, 255.0, 255.0, a].into()) } }
    if kind == "fog" { for i in 0..6 { let y = h * (0.12 + i as f32 * 0.14); let k = 24.0 * u; c.rect(0.0, y, w, k, 0.0, &Brush::across(vec![[240.0, 242.0, 246.0, 0.0], [240.0, 242.0, 246.0, 0.43], [240.0, 242.0, 246.0, 0.0]], 90.0, 0.0, y, w, k)) } }
    // a bit darker, so white words can be read on clouds and snow
    let a = match kind { "snow" | "fog" => 0.42, "partly" | "clear" | "overcast" => 0.3, _ => 0.16 }; c.rect(0.0, 0.0, w, h, 0.0, &[16.0, 26.0, 54.0, a].into());
    c.px
}

/// One of the four photos that come with GlassDesk (CC0).
pub fn photo_name(hour: u32) -> &'static str { match hour { 5..=9 => "morning", 10..=16 => "day", 17..=19 => "sunset", _ => "night" } }
pub fn photo(name: &str) -> Option<Pixmap> { decode(match name { "morning" => include_bytes!("../../assets/scenes/morning.jpg"), "day" => include_bytes!("../../assets/scenes/day.jpg"), "sunset" => include_bytes!("../../assets/scenes/sunset.jpg"), _ => include_bytes!("../../assets/scenes/night.jpg") }) }
/// A photo cut to fit, a bit darker at the top so white words can be read.
pub fn cover(src: &Pixmap, w: u32, h: u32) -> Pixmap {
    let k = (w as f32 / src.width() as f32).max(h as f32 / src.height() as f32); let (sw, sh) = ((w as f32 / k).max(1.0), (h as f32 / k).max(1.0));
    let px = shrink(src, ((src.width() as f32 - sw) / 2.0) as u32, ((src.height() as f32 - sh) / 2.0) as u32, sw as u32, sh as u32, w, h);
    let mut c = Canvas { px, s: 1.0, ox: 0.0, oy: 0.0 }; c.rect(0.0, 0.0, w as f32, h as f32, 0.0, &Brush::across(vec![[0.0, 0.0, 0.0, 0.32], [0.0, 0.0, 0.0, 0.12], [0.0, 0.0, 0.0, 0.0]], 90.0, 0.0, 0.0, w as f32, h as f32)); c.px
}
/// A small landscape: the colors of the sky, the sun or the moon and the stars follow the time of day.
pub fn sky(hour: f32, w: u32, h: u32) -> Pixmap {
    let mut c = Canvas::new(w as f32, h as f32, 1.0); let (w, h) = (w as f32, h as f32); let u = w / 320.0;
    const N: [[f32; 3]; 2] = [[10.0, 14.0, 40.0], [30.0, 38.0, 84.0]]; const D: [[f32; 3]; 2] = [[56.0, 140.0, 236.0], [160.0, 210.0, 255.0]];
    let l: [(f32, [[f32; 3]; 2]); 8] = [(0.0, N), (5.0, [[18.0, 22.0, 60.0], [70.0, 60.0, 120.0]]), (6.5, [[90.0, 110.0, 200.0], [255.0, 150.0, 110.0]]), (9.0, D), (16.5, D), (18.5, [[90.0, 70.0, 170.0], [255.0, 130.0, 90.0]]), (20.5, [[14.0, 18.0, 50.0], [50.0, 44.0, 100.0]]), (24.0, N)];
    let i = l.iter().rposition(|s| hour >= s.0).unwrap_or(0).min(6); let f = (hour - l[i].0) / (l[i + 1].0 - l[i].0); let mix = |a: [f32; 3], b: [f32; 3], k: f32| [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k]; let full = |c: [f32; 3], a: f32| -> Rgba { [c[0], c[1], c[2], a] };
    let (top, bot) = (mix(l[i].1[0], l[i + 1].1[0], f), mix(l[i].1[1], l[i + 1].1[1], f)); let night = if !(5.5..=19.5).contains(&hour) { 1.0 } else if hour < 7.0 { (7.0 - hour) / 1.5 } else if hour > 18.0 { (hour - 18.0) / 1.5 } else { 0.0 };
    c.rect(0.0, 0.0, w, h, 0.0, &Brush::across(vec![full(top, 1.0), full(bot, 1.0)], 90.0, 0.0, 0.0, w, h)); if night > 0.05 { stars(&mut c, &mut Dice(7), 46, u, 0.65, night) }
    let sun = (6.0..19.0).contains(&hour); let p = if sun { (hour - 6.0) / 13.0 } else { ((hour + 24.0 - 19.0) % 24.0) / 11.0 }; let (x, y, r) = (w * (0.56 + 0.38 * p), h - h * (0.34 + 0.42 * (std::f32::consts::PI * p).sin()), u * if sun { 15.0 } else { 12.0 });
    if sun { glow(&mut c.px, x, y, r * 4.5, r * 4.5, [255.0, 214.0, 140.0, 0.55], 0.0); c.circle(x, y, r, &[255.0, 236.0, 180.0, 1.0].into()) } else { glow(&mut c.px, x, y, r * 3.5, r * 3.5, [200.0, 210.0, 255.0, 0.28], 0.0); moon(&mut c, x, y, r) }
    for (base, amp, seed, col, a) in [(0.62, 0.2, 3, mix(bot, top, 0.55), 0.78), (0.78, 0.16, 11, mix(top, [0.0; 3], 0.55), 0.92)] {
        let mut d = Dice(seed * 7919); let l: Vec<(f32, f32)> = (0..10).map(|k| (w * k as f32 / 9.0, h * (base - amp * d.next()))).collect(); let mut p = PathBuilder::new(); p.move_to(0.0, h); p.line_to(l[0].0, l[0].1);
        for k in 0..9 { let q = |i: i32| l[i.clamp(0, 9) as usize]; let (a, b, e, z) = (q(k - 1), q(k), q(k + 1), q(k + 2)); p.cubic_to(b.0 + (e.0 - a.0) / 7.0, b.1 + (e.1 - a.1) / 7.0, e.0 - (z.0 - b.0) / 7.0, e.1 - (z.1 - b.1) / 7.0, e.0, e.1) } p.line_to(w, h); p.close(); if let Some(p) = p.finish() { c.fill(&p, &full(col, a).into()) }
    }
    c.rect(0.0, 0.0, w, h * 0.6, 0.0, &Brush::across(vec![[0.0, 0.0, 0.0, 0.24], [0.0, 0.0, 0.0, 0.0]], 90.0, 0.0, 0.0, w, h * 0.6)); c.px
}
/// Lays a picture over the glass: all of it down to `from`, nothing from `to` on.
pub fn over(glass: &mut Pixmap, mut p: Pixmap, from: f32, to: f32) {
    let (w, h) = (p.width() as usize, p.height() as usize);
    for y in 0..h { let f = y as f32 / (h.max(2) - 1) as f32; let a = (1.0 - (f - from) / (to - from).max(0.01)).clamp(0.0, 1.0); let a = a * a * (3.0 - 2.0 * a); if a < 0.999 { for b in &mut p.data_mut()[y * w * 4..(y + 1) * w * 4] { *b = (*b as f32 * a) as u8 } } }
    glass.draw_pixmap(0, 0, p.as_ref(), &PixmapPaint::default(), Transform::from_scale(glass.width() as f32 / w as f32, glass.height() as f32 / h as f32), None);
}
