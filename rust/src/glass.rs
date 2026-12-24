//! The glass everything is made of: panels, widgets, the dock, the top bar, menus and what opens. They all get it from here, so they all look the same.
//! Liquid glass is a thick, round piece of glass: near its edges it bends what's behind it like a lens. No Windows code in here.
use crate::{cfg::Cfg, fence::{Glass, Look}, gfx::*};
use std::rc::Rc;
use tiny_skia::Pixmap;

/// A piece of glass, ready to be painted. `done`: the color of the theme is in it already.
#[derive(Clone)]
pub struct Back { pub pic: Rc<Pixmap>, pub done: bool }
impl Back { pub fn plain(p: Pixmap) -> Back { Back { pic: Rc::new(p), done: false } } }

/// Your wallpaper, the way the glass needs it: very soft for frosted glass, and sharp plus a little soft for liquid glass.
pub struct Wall { pub soft: Pixmap, pub sharp: Option<(Pixmap, Pixmap)> }
fn sized(p: &Pixmap, k: f32) -> Pixmap { let k = k.min(1.0); shrink(p, 0, 0, p.width(), p.height(), (p.width() as f32 * k) as u32, (p.height() as f32 * k) as u32) }
impl Wall {
    pub fn color(c: Rgba) -> Wall { let mut s = Pixmap::new(8, 8).unwrap(); s.fill(tiny_skia::Color::from_rgba8(c[0] as u8, c[1] as u8, c[2] as u8, 255)); Wall { soft: s, sharp: None } }
    /// `m`: how big the screen is. `sharp`: liquid or clear glass is in use.
    pub fn from(b: &Pixmap, m: (f32, f32), sharp: bool) -> Wall {
        // small and very blurred: that's all the frosted glass needs, and it takes less than a megabyte
        let mut soft = sized(b, 480.0 / b.width() as f32); blur(&mut soft, 7);
        let sharp = sharp.then(|| { let p = sized(b, (m.0 / b.width() as f32).max(m.1 / b.height() as f32).min(2200.0 / b.width() as f32)); let mut rim = sized(&p, 0.5); blur(&mut rim, 2); (p, rim) });
        Wall { soft, sharp }
    }
    /// The part of a wallpaper that fills the screen `m`, behind the box `r` on it.
    fn part(p: &Pixmap, m: (f32, f32), r: [f32; 4]) -> [f32; 4] { let (iw, ih) = (p.width() as f32, p.height() as f32); let k = (m.0 / iw).max(m.1 / ih); [(iw - m.0 / k) / 2.0 + r[0] / k, (ih - m.1 / k) / 2.0 + r[1] / k, r[2] / k, r[3] / k] }
    /// The blurred wallpaper behind a box.
    pub fn blurred(&self, m: (f32, f32), r: [f32; 4]) -> Pixmap {
        let a = Self::part(&self.soft, m, r); let (iw, ih) = (self.soft.width() as f32, self.soft.height() as f32);
        shrink(&self.soft, a[0].clamp(0.0, (iw - 1.0).max(0.0)) as u32, a[1].clamp(0.0, (ih - 1.0).max(0.0)) as u32, (a[2].round() as u32).max(1), (a[3].round() as u32).max(1), r[2].max(1.0) as u32, r[3].max(1.0) as u32)
    }
    /// The glass for a box on the screen `m`, everything in pixels. `s`: how much bigger the screen draws things.
    pub fn back(&self, m: (f32, f32), r: [f32; 4], l: &Look, radius: f32, s: f32, bar: bool) -> Back {
        let Some((sharp, rim)) = self.sharp.as_ref().filter(|_| l.glass != Glass::Frosted) else { return Back::plain(self.blurred(m, r)) };
        let (w, h) = (r[2].max(1.0) as u32, r[3].max(1.0) as u32); let a = Self::part(sharp, m, r);
        if l.glass == Glass::Clear { let k = r[2] / a[2]; let mut c = Canvas::new(w as f32, h as f32, 1.0); c.px.draw_pixmap(0, 0, sharp.as_ref(), &tiny_skia::PixmapPaint { quality: tiny_skia::FilterQuality::Bilinear, ..Default::default() }, tiny_skia::Transform::from_row(k, 0.0, 0.0, k, -a[0] * k, -a[1] * k), None); return Back::plain(c.px) }
        let q = Self::part(rim, m, r); let soft = l.glass == Glass::LiquidSoft;
        let mid = if soft { (&self.soft, Self::part(&self.soft, m, r)) } else { (sharp, a) };
        Back { pic: Rc::new(lens(mid, (rim, q), w, h, radius, s, if soft { 0.12 } else { 0.16 }, l, bar)), done: true }
    }
}
/// Glass for something long that changes its length all the time, like the dock: the middle part is made once, as long as it can ever get, and only the round ends are new every time.
pub struct Strip { pub key: String, mid: (Pixmap, [f32; 4]), rim: (Pixmap, [f32; 4]), frost: f32, tint: Tint, pic: Pixmap }
impl Strip {
    /// From the wallpaper. `r`: the strip on the screen `m`, in pixels. None: this kind of glass doesn't bend anything.
    pub fn wall(w: &Wall, m: (f32, f32), r: [f32; 4], l: &Look, s: f32, key: String) -> Option<Strip> {
        let (sharp, rim) = w.sharp.as_ref().filter(|_| l.liquid())?; let soft = l.glass == Glass::LiquidSoft; let mid = if soft { &w.soft } else { sharp };
        Strip::new(piece(mid, Wall::part(mid, m, r)), piece(rim, Wall::part(rim, m, r)), if soft { 0.12 } else { 0.16 }, r, l, s, key)
    }
    /// From a soft picture of your windows, as big as `area`.
    pub fn over(p: &Pixmap, area: (f32, f32), r: [f32; 4], l: &Look, s: f32, key: String) -> Option<Strip> {
        if !l.liquid() { return None } let (kx, ky) = (p.width() as f32 / area.0, p.height() as f32 / area.1); let a = [r[0] * kx, r[1] * ky, r[2] * kx, r[3] * ky]; let q = piece(p, a); Strip::new((q.0.clone(), q.1), q, 0.0, r, l, s, key)
    }
    fn new(mid: (Pixmap, [f32; 4]), rim: (Pixmap, [f32; 4]), frost: f32, r: [f32; 4], l: &Look, s: f32, key: String) -> Option<Strip> {
        let (w, h) = (r[2].max(1.0), r[3].max(1.0)); let t = tint(l, (&rim.0, rim.1), w, h, s);
        let pic = part((&mid.0, mid.1), (&rim.0, rim.1), (w, h), [-4000.0, 0.0, w + 8000.0, h], (0, w as usize), 0.0, s, frost, l, &t); Some(Strip { key, mid, rim, frost, tint: t, pic })
    }
    /// The glass from pixel `x` on, `w` pixels long.
    pub fn cut(&self, x: i32, w: u32, radius: f32, s: f32, l: &Look) -> Back {
        let (all, h) = (self.pic.width() as i32, self.pic.height()); let mut o = Pixmap::new(w.max(1), h).expect("picture size"); let w = w as i32;
        for y in 0..h as i32 { let (a, b) = (x.max(0), (x + w).min(all)); if b > a { let n = (b - a) as usize * 4; let (i, k) = (((y * all + a) * 4) as usize, ((y * w + a - x) * 4) as usize); o.data_mut()[k..k + n].copy_from_slice(&self.pic.data()[i..i + n]) } }
        let end = ((radius.max(14.0 * s) * 1.5) as i32 + (10.0 * s) as i32).min(w / 2); let area = (all as f32, h as f32);
        for (a, b) in [(x, x + end), (x + w - end, x + w)] {
            if b <= a { continue } let c = part((&self.mid.0, self.mid.1), (&self.rim.0, self.rim.1), area, [x as f32, 0.0, w as f32, h as f32], (a.max(0) as usize, b.clamp(a.max(0) + 1, all.max(a.max(0) + 1)) as usize), radius, s, self.frost, l, &self.tint);
            let (cw, at) = (c.width() as i32, a.max(0) - x); for y in 0..h as i32 { let n = (cw.min(w - at)).max(0) as usize * 4; let (i, k) = ((y * cw * 4) as usize, ((y * w + at) * 4) as usize); o.data_mut()[k..k + n].copy_from_slice(&c.data()[i..i + n]) }
        }
        Back { pic: Rc::new(o), done: true }
    }
}
/// A copy of a part of a picture with some room around it, and where the part is in there.
fn piece(p: &Pixmap, a: [f32; 4]) -> (Pixmap, [f32; 4]) {
    let (pw, ph) = (p.width() as i32, p.height() as i32); let room = 40.0f32.max(a[3]); let (x0, y0) = (((a[0] - room) as i32).clamp(0, pw - 1), ((a[1] - room) as i32).clamp(0, ph - 1)); let (x1, y1) = (((a[0] + a[2] + room) as i32).clamp(x0 + 1, pw), ((a[1] + a[3] + room) as i32).clamp(y0 + 1, ph));
    let (w, h) = ((x1 - x0) as usize, (y1 - y0) as usize); let mut o = Pixmap::new(w as u32, h as u32).expect("picture size"); for y in 0..h { let i = ((y0 as usize + y) * pw as usize + x0 as usize) * 4; o.data_mut()[y * w * 4..(y + 1) * w * 4].copy_from_slice(&p.data()[i..i + w * 4]) }
    (o, [a[0] - x0 as f32, a[1] - y0 as f32, a[2], a[3]])
}
/// Glass made from a small, soft picture of what's behind it (your windows), as big as the box `area`; `r` is where the glass is in there.
pub fn over(p: &Pixmap, area: (f32, f32), r: [f32; 4], l: &Look, radius: f32, s: f32) -> Back {
    let (kx, ky) = (p.width() as f32 / area.0, p.height() as f32 / area.1); let a = [r[0] * kx, r[1] * ky, r[2] * kx, r[3] * ky]; let (w, h) = (r[2].max(1.0) as u32, r[3].max(1.0) as u32);
    if !l.liquid() { let n = |v: f32, m: u32| (v.max(0.0) as u32).min(m - 1); return Back::plain(shrink(p, n(a[0], p.width()), n(a[1], p.height()), a[2].round().max(1.0) as u32, a[3].round().max(1.0) as u32, w, h)) }
    Back { pic: Rc::new(lens((p, a), (p, a), w, h, radius, s, 0.0, l, false)), done: true }
}

/// How strong the theme's color has to be in liquid glass, for places all over it: weak where it's dark enough already and stronger over something bright
/// (or dark, in light mode). So every word on it can be read, and you still see through it.
struct Tint { a: Vec<f32>, nx: usize, ny: usize }
fn tint(l: &Look, (p, r): Part, w: f32, h: f32, s: f32) -> Tint {
    let (d, iw, ih) = (p.data(), p.width() as i32, p.height() as i32); let (nx, ny) = (((w / (44.0 * s)).round() as usize).clamp(2, 24), ((h / (44.0 * s)).round() as usize).clamp(2, 24));
    // the theme's own color shows more when it has one
    let k = |c: Rgba| (c[0].max(c[1]).max(c[2]) - c[0].min(c[1]).min(c[2])) / 255.0; let rich = (k(l.ends[0]) * 2.4).min(0.5); let least = (l.tint * (0.5 + rich) + if l.dark { 0.1 } else { 0.16 }).min(0.78); let t = (l.ends[0][0] * 0.3 + l.ends[0][1] * 0.59 + l.ends[0][2] * 0.11) / 255.0;
    // around every point: how bright it is, and how much that differs
    let mut a: Vec<f32> = (0..nx * ny).map(|n| {
        let (cx, cy) = ((n % nx) as f32 / (nx - 1) as f32, (n / nx) as f32 / (ny - 1) as f32); let (mut m, mut q) = (0f32, 0f32); let (rx, ry) = (0.7 / (nx - 1) as f32, 0.7 / (ny - 1) as f32);
        for y in 0..6 { for x in 0..6 { let (x, y) = ((r[0] + r[2] * (cx + rx * (x as f32 / 2.5 - 1.0))) as i32, (r[1] + r[3] * (cy + ry * (y as f32 / 2.5 - 1.0))) as i32); let i = ((y.clamp(0, ih - 1) * iw + x.clamp(0, iw - 1)) * 4) as usize; let v = (d[i] as f32 * 0.3 + d[i + 1] as f32 * 0.59 + d[i + 2] as f32 * 0.11) / 255.0; m += v; q += v * v } }
        let m = m / 36.0; let dev = (q / 36.0 - m * m).max(0.0).sqrt();
        if l.dark { let v = m + dev * 0.8; least.max(((v - 0.35) / (v - t).max(0.05)).clamp(0.0, 0.8)) } else { let v = m - dev * 0.8; least.max(((0.67 - v) / (t - v).max(0.05)).clamp(0.0, 0.84)) }
    }).collect();
    smooth(&mut a, nx, ny, 1); Tint { a, nx, ny }
}
impl Tint {
    /// One line of it, for a height from 0 to 1.
    fn line(&self, y: f32) -> Vec<f32> { let y = (y.clamp(0.0, 1.0) * (self.ny - 1) as f32).min(self.ny as f32 - 1.001); let (j, t) = (y as usize, y.fract()); (0..self.nx).map(|i| { let (a, b) = (self.a[j * self.nx + i], self.a[(j + 1) * self.nx + i]); a + (b - a) * t }).collect() }
}

/// Softens a field of numbers (two box blurs each way).
fn smooth(v: &mut [f32], w: usize, h: usize, r: usize) {
    let mut t = vec![0f32; v.len()];
    let pass = |a: &[f32], b: &mut [f32], n: usize, m: usize, step: usize, line: usize| for j in 0..m {
        let (mut sum, mut k) = (0f32, 0f32); for i in 0..=r.min(n - 1) { sum += a[j * line + i * step]; k += 1.0 }
        for i in 0..n { b[j * line + i * step] = sum / k; if i + r + 1 < n { sum += a[j * line + (i + r + 1) * step]; k += 1.0 } if i >= r { sum -= a[j * line + (i - r) * step]; k -= 1.0 } }
    };
    for _ in 0..2 { pass(v, &mut t, w, h, 1, w); pass(&t, v, h, w, w, 1) }
}
type Part<'a> = (&'a Pixmap, [f32; 4]);
/// What you see through a thick pane with round edges. In the middle it's clear; toward the rim the light bends more and more, the picture gets softer,
/// and the colors split a little, like in a prism. The theme's color is strongest in the middle, so the rim always looks like glass.
/// `mid` and `rim`: the picture behind it, and a softer one for the rim, each with the part that lies behind the glass. `bar`: only the bottom edge is round.
#[allow(clippy::too_many_arguments)]
fn lens(mid: Part, rim: Part, tw: u32, th: u32, radius: f32, s: f32, frost: f32, l: &Look, bar: bool) -> Pixmap {
    // a bar goes on over the edges of the screen, so nothing bends there
    let (w, h) = (tw as f32, th as f32); let shape = if bar { [-4000.0, -400.0, w + 8000.0, h + 400.0] } else { [0.0, 0.0, w, h] }; part(mid, rim, (w, h), shape, (0, tw as usize), radius, s, frost, l, &tint(l, rim, w, h, s))
}
/// The columns `cols` of it. `area`: how big the whole thing is; `shape`: the glass in there.
#[allow(clippy::too_many_arguments)]
fn part(mid: Part, rim: Part, area: (f32, f32), shape: [f32; 4], cols: (usize, usize), radius: f32, s: f32, frost: f32, l: &Look, color: &Tint) -> Pixmap {
    let (w, h) = area; let (tw, th) = ((cols.1 - cols.0) as u32, h as u32); let mut out = Pixmap::new(tw, th).expect("picture size"); let from_x = cols.0 as f32;
    let [x0, y0, w2, h2] = shape; let (hw, hh) = (w2 / 2.0, h2 / 2.0); let low = w.min(h).min(w2.min(h2));
    // something long and flat bends only up and down, so every part of it looks the same
    let long = w2 > h2 * 5.0;
    let deep = (14.0 * s).max((44.0 * s).min(low * 0.24)).min(low * 0.45);
    // the rim is measured on a rounder shape than the panel, so the bending flows around the corners
    let r = radius.max(deep * 1.1).min(hw.min(hh));
    // 1. how far, and which way, the light bends. That changes slowly from place to place, so every few pixels are enough
    let q = (3.0 * s).clamp(2.0, 8.0); let (gw, gh) = ((tw as f32 / q).ceil() as usize + 2, (h / q).ceil() as usize + 2);
    let (mut dx, mut dy, mut edge) = (vec![0f32; gw * gh], vec![0f32; gw * gh], vec![0f32; gw * gh]);
    for j in 0..gh { for i in 0..gw {
        let (px, py) = (from_x + (i as f32 * q).min(tw as f32) - x0 - hw, (j as f32 * q).min(h) - y0 - hh);
        let (qx, qy) = (px.abs() - (hw - r), py.abs() - (hh - r)); let far = qx.max(0.0).hypot(qy.max(0.0)) + qx.max(qy).min(0.0) - r;
        let (nx, ny) = if qx > 0.0 && qy > 0.0 { let k = qx.hypot(qy); (qx / k, qy / k) } else if qx > qy { (1.0, 0.0) } else { (0.0, 1.0) };
        let e = 1.0 - (-far / deep).clamp(0.0, 1.0); let m = (e / (1.0 - e * e).max(0.0004).sqrt() * deep * 0.46).min(deep * 1.5);
        // it leans toward the corners a little, so straight lines curve the way they do through a drop of water
        let (rx, ry) = (px.abs() / hw, py.abs() / hh); let k = rx.hypot(ry).max(0.0001); let (vx, vy) = (nx * 0.62 + rx / k * 0.38, ny * 0.62 + ry / k * 0.38); let k = vx.hypot(vy).max(0.0001); let (vx, vy) = if long { (nx, ny) } else { (vx / k, vy / k) };
        let n = j * gw + i; dx[n] = vx * m * px.signum(); dy[n] = vy * m * py.signum(); edge[n] = e;
    } }
    let k = ((deep * 0.2 / q).round() as usize).max(1); smooth(&mut dx, gw, gh, k); smooth(&mut dy, gw, gh, k); smooth(&mut edge, gw, gh, k);
    // 2. look through it
    let (e0, e1) = (l.ends[0], l.ends[1]); let lift = if l.dark { 2.0 } else { 7.0 };
    #[derive(Clone, Copy)] struct Src<'a> { d: &'a [u8], w: usize, mx: f32, my: f32, kx: f32, ky: f32, x: f32, y: f32 }
    fn make<'a>(p: Part<'a>, w: f32, h: f32) -> Src<'a> { Src { d: p.0.data(), w: p.0.width() as usize, mx: (p.0.width() as f32 - 1.001).max(0.0), my: (p.0.height() as f32 - 1.001).max(0.0), kx: p.1[2] / w, ky: p.1[3] / h, x: p.1[0] - 0.5, y: p.1[1] - 0.5 } }
    impl Src<'_> {
        #[inline(always)] fn at(&self, x: f32, y: f32) -> (usize, usize, usize, f32, f32) { let (x, y) = ((self.x + x * self.kx).clamp(0.0, self.mx), (self.y + y * self.ky).clamp(0.0, self.my)); let (a, b) = (x as usize, y as usize); let i = (b * self.w + a) * 4; let r = if self.mx > 0.0 { 4 } else { 0 }; let d = if self.my > 0.0 { self.w * 4 } else { 0 }; (i, r, d, x - a as f32, y - b as f32) }
        #[inline(always)] fn mix(&self, i: usize, r: usize, d: usize, fx: f32, fy: f32) -> f32 { let v = |i: usize| self.d[i] as f32; let (a, b) = (v(i), v(i + d)); let (a, b) = (a + (v(i + r) - a) * fx, b + (v(i + d + r) - b) * fx); a + (b - a) * fy }
        #[inline(always)] fn all(&self, x: f32, y: f32) -> [f32; 3] { let (i, r, d, fx, fy) = self.at(x, y); [self.mix(i, r, d, fx, fy), self.mix(i + 1, r, d, fx, fy), self.mix(i + 2, r, d, fx, fy)] }
        #[inline(always)] fn one(&self, x: f32, y: f32, c: usize) -> f32 { let (i, r, d, fx, fy) = self.at(x, y); self.mix(i + c, r, d, fx, fy) }
    }
    let (m, n) = (make(mid, w, h), make(rim, w, h)); let (cx, cy) = (x0 + hw, if long { h / 2.0 } else { y0 + hh }); let zoom = if long { 1.0 } else { 0.97 };
    let rows = |from: usize, o: &mut [u8]| for (j, line) in o.chunks_exact_mut(tw as usize * 4).enumerate() {
        let y = (from + j) as f32 + 0.5; let g = y / q; let (g0, gy) = (g as usize, g.fract()); let (u, v) = (g0 * gw, (g0 + 1).min(gh - 1) * gw);
        let down = |f: &[f32], i: usize| f[u + i] + (f[v + i] - f[u + i]) * gy; let t = y / h; let tone = [e0[0] + (e1[0] - e0[0]) * t, e0[1] + (e1[1] - e0[1]) * t, e0[2] + (e1[2] - e0[2]) * t]; let here = color.line(t); let (kx, end) = ((color.nx - 1) as f32 / w, color.nx - 2);
        let (mut cell, mut now) = (usize::MAX, [0f32; 6]);
        for (i, o) in line.chunks_exact_mut(4).enumerate() {
            let x = i as f32 + 0.5; let g = x / q; let x = x + from_x; let (g0, gx) = (g as usize, g.fract()); if g0 != cell { cell = g0; let b = (g0 + 1).min(gw - 1); now = [down(&dx, g0), down(&dx, b), down(&dy, g0), down(&dy, b), down(&edge, g0), down(&edge, b)] }
            let (bx, by, e) = (now[0] + (now[1] - now[0]) * gx, now[2] + (now[3] - now[2]) * gx, now[4] + (now[5] - now[4]) * gx); let (px, py) = (cx + (x - cx) * zoom, cy + (y - cy) * zoom); let g = x * kx; let i = (g.max(0.0) as usize).min(end); let a = here[i] + (here[i + 1] - here[i]) * (g - i as f32); let rich = 1.16 + 0.45 * a;
            let f = (frost + (1.0 - frost) * e * e * 1.1).min(1.0);
            let mut c = if e < 0.02 { let (b, r) = (m.all(px, py), n.all(px, py)); [b[0] + (r[0] - b[0]) * f, b[1] + (r[1] - b[1]) * f, b[2] + (r[2] - b[2]) * f] } else {
                let mut c = [0f32; 3]; for (k, v) in c.iter_mut().enumerate() { let z = [0.92, 1.0, 1.09][k]; let (x, y) = (px + bx * z, py + by * z); let r = n.one(x, y, k); *v = if f > 0.99 { r } else { let b = m.one(x, y, k); b + (r - b) * f } } c };
            // richer colors, then the theme's color, which gets weaker at the rim
            let g = (c[0] + c[1] + c[2]) / 3.0; let k = ((e - 0.25) / 0.75).clamp(0.0, 1.0); let a = a * (1.0 - 0.4 * k * k * (3.0 - 2.0 * k));
            for (v, t) in c.iter_mut().zip(tone) { *v = g + (*v - g) * rich; *v += (255.0 - *v) * lift / 255.0; *v += (t - *v) * a }
            o[0] = c[0].clamp(0.0, 255.0) as u8; o[1] = c[1].clamp(0.0, 255.0) as u8; o[2] = c[2].clamp(0.0, 255.0) as u8; o[3] = 255;
        }
    };
    // big pieces are made by a few processor cores together
    let n = if tw * th > 50_000 { std::thread::available_parallelism().map_or(1, |n| n.get()).min(4) } else { 1 }; let part = (th as usize).div_ceil(n);
    if n == 1 { rows(0, out.data_mut()) } else { let rows = &rows; std::thread::scope(|t| for (i, o) in out.data_mut().chunks_mut(part * tw as usize * 4).enumerate() { t.spawn(move || rows(i * part, o)); }) }
    out
}

impl Look {
    pub fn liquid(&self) -> bool { matches!(self.glass, Glass::Liquid | Glass::LiquidSoft) }
    /// Paints the glass of anything: the picture behind it, the theme's color and glow, and the light on its edge. `own`: a color of its own.
    pub fn skin(&self, c: &mut Canvas, b: [f32; 4], r: f32, back: Option<&Back>, own: Option<Rgba>) { self.fill(c, b, r, back, own); self.edge(c, b, r.min(b[2].min(b[3]) / 2.0)) }
    /// The same without its edge.
    pub fn fill(&self, c: &mut Canvas, [x, y, w, h]: [f32; 4], r: f32, back: Option<&Back>, own: Option<Rgba>) {
        let r = r.min(w.min(h) / 2.0); if let Some(b) = back { c.image(&b.pic, x, y, w, h, r, false, 1.0) }
        if back.is_none_or(|b| !b.done) {
            let a = if self.solid { 0.985 } else if back.is_none() { if self.dark { 0.9 } else { 0.94 } } else if self.glass == Glass::Clear { self.tint * 0.55 + if self.dark { 0.04 } else { 0.12 } } else { self.tint + if self.dark { 0.1 } else { 0.3 } };
            let a = back.map_or(a, |b| if self.solid { a } else { readable(&b.pic, self.dark, a) }); c.rect(x, y, w, h, r, &Brush::across(vec![alpha(self.ends[0], a * 0.85), alpha(self.ends[1], a)], 90.0, x, y, w, h))
        }
        // a soft light in two corners, in the theme's own colors
        if let Some(g) = self.glow { let k = if self.dark { 0.17 } else { 0.12 }; c.rect(x, y, w, h, r, &Brush::across(vec![alpha(self.accent, k), alpha(self.accent, 0.0), alpha(g, 0.0), alpha(g, k)], 45.0, x, y, w, h)) }
        if let Some(k) = own { c.rect(x, y, w, h, r, &alpha(k, 0.3).into()) }
    }
    /// The light on the edge.
    pub fn edge(&self, c: &mut Canvas, [x, y, w, h]: [f32; 4], r: f32) {
        if r < 0.5 { return } let white = |a: f32| [255.0, 255.0, 255.0, a];
        if self.neon { return c.frame(x + 0.8, y + 0.8, w - 1.6, h - 1.6, r - 0.8, &Brush::across(vec![self.accent, self.glow.unwrap_or(self.accent)], 45.0, x, y, w, h), 1.6) }
        if self.liquid() {
            // it comes from the top left and leaves at the bottom right, with a faint second line inside it, as on a thick edge
            let l = if self.dark { [0.72, 0.2, 0.08, 0.2, 0.5] } else { [0.95, 0.5, 0.3, 0.5, 0.85] }; c.frame(x + 0.6, y + 0.6, w - 1.2, h - 1.2, r - 0.6, &Brush::across(l.iter().map(|a| white(*a)).collect(), 52.0, x, y, w, h), 1.2);
            let l = if self.dark { [0.2, 0.03, 0.0, 0.03, 0.14] } else { [0.4, 0.1, 0.0, 0.1, 0.3] }; return c.frame(x + 2.2, y + 2.2, w - 4.4, h - 4.4, (r - 2.2).max(0.0), &Brush::across(l.iter().map(|a| white(*a)).collect(), 52.0, x, y, w, h), 2.0)
        }
        let e = if self.solid { 0.4 } else { 1.0 }; c.frame(x + 0.5, y + 0.5, w - 1.0, h - 1.0, r - 0.5, &Brush::across(vec![white(e * if self.dark { 0.3 } else { 0.8 }), white(e * if self.dark { 0.1 } else { 0.4 })], 90.0, x, y, w, h), 1.0)
    }
}

/// The colors of a window with a page in it, like the settings: its back, a box on it, lines, and a fill for buttons.
pub struct Page { pub back: Rgba, pub side: Rgba, pub line: Rgba, pub fill: Rgba }
fn blend(a: Rgba, b: Rgba, k: f32) -> Rgba { [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k, 1.0] }
impl Look {
    pub fn page(&self) -> Page {
        let m = blend(self.ends[0], self.ends[1], 0.55);
        if self.dark { Page { back: m, side: blend(m, WHITE, 0.055), line: [255.0, 255.0, 255.0, 0.12], fill: [255.0, 255.0, 255.0, 0.12] } } else { let k = [20.0, 32.0, 70.0, 1.0]; Page { back: blend(m, WHITE, 0.35), side: blend(blend(m, WHITE, 0.2), k, 0.025), line: alpha(k, 0.13), fill: alpha(k, 0.075) } }
    }
    /// The back of such a window: your wallpaper shines through, very soft, in the color of the theme.
    pub fn ground(&self, c: &mut Canvas, w: f32, h: f32, behind: Option<&Pixmap>) {
        let p = self.page(); let e = if self.dark { [blend(self.ends[0], WHITE, 0.02), blend(self.ends[1], [0.0, 0.0, 0.0, 1.0], 0.08)] } else { [blend(self.ends[0], WHITE, 0.3), blend(self.ends[1], WHITE, 0.2)] };
        match behind.filter(|_| !self.solid) {
            Some(b) => { c.image(b, 0.0, 0.0, w, h, 0.0, false, 1.0); let a = readable(b, self.dark, if self.dark { 0.66 } else { 0.7 }).max(if self.dark { 0.66 } else { 0.7 }).min(0.86); c.rect(0.0, 0.0, w, h, 0.0, &Brush::across(vec![alpha(e[0], a), alpha(e[1], a)], 90.0, 0.0, 0.0, w, h)) }
            None => { c.rect(0.0, 0.0, w, h, 0.0, &p.back.into()); c.rect(0.0, 0.0, w, h, 0.0, &Brush::across(e.to_vec(), 90.0, 0.0, 0.0, w, h)) }
        }
        let g = self.glow.unwrap_or(self.accent); let k = if self.solid { 0.0 } else if self.dark { 0.13 } else { 0.1 }; c.rect(0.0, 0.0, w, h, 0.0, &Brush::across(vec![alpha(self.accent, k), alpha(self.accent, 0.0), alpha(g, 0.0), alpha(g, k)], 45.0, 0.0, 0.0, w, h))
    }
    /// A pane of glass that lies on such a window.
    pub fn pane(&self, c: &mut Canvas, [x, y, w, h]: [f32; 4], r: f32, strong: bool) {
        let a = if self.dark { if strong { 0.085 } else { 0.06 } } else if strong { 0.62 } else { 0.72 }; c.rect(x, y, w, h, r, &Brush::across(vec![[255.0, 255.0, 255.0, a * 1.25], [255.0, 255.0, 255.0, a * 0.85]], 90.0, x, y, w, h));
        if self.neon { return c.frame(x + 0.6, y + 0.6, w - 1.2, h - 1.2, r - 0.6, &Brush::across(vec![alpha(self.accent, 0.8), alpha(self.glow.unwrap_or(self.accent), 0.8)], 45.0, x, y, w, h), 1.1) }
        let l = if self.dark { [0.3, 0.1, 0.06, 0.1, 0.22] } else { [1.0, 0.75, 0.6, 0.75, 1.0] }; if !self.dark { c.frame(x - 0.5, y - 0.5, w + 1.0, h + 1.0, r + 0.5, &[20.0, 30.0, 70.0, 0.08].into(), 1.0) }
        c.frame(x + 0.5, y + 0.5, w - 1.0, h - 1.0, r - 0.5, &Brush::across(l.iter().map(|a| [255.0, 255.0, 255.0, *a]).collect(), 52.0, x, y, w, h), 1.0)
    }
}

/// One look for everything: the dock, the top bar, the panels, the widgets, the menus and the windows. What had a look of its own follows again.
pub fn everywhere(c: &mut Cfg, which: &str) {
    for k in ["DockLook", "MenuBarLook", "WidgetLook", "DockColor", "DockOpacity"] { c.remove(k) } for (k, _) in c.all("wstyle.") { c.remove(&format!("wstyle.{k}")) }
    let mut put = |l: &[(&str, &str)]| for (k, v) in l { c.set(k, v) };
    match which { "liquid" => put(&[("GlassStyle", "liquid"), ("LiquidKind", "clear"), ("Opacity", "30")]), "frosted" => put(&[("GlassStyle", "frosted"), ("Opacity", "45")]), "dark" => put(&[("GlassStyle", "frosted"), ("Look", "classic"), ("Theme", "Dark"), ("Opacity", "70")]), "leopard" => put(&[("GlassStyle", "frosted"), ("Look", "graphite"), ("Accent", "98989D"), ("Theme", "Light"), ("Opacity", "60")]), "solid" => put(&[("GlassStyle", "frosted"), ("Look", "clean")]), _ => {} }
}
/// The first start of 0.9.1: everything gets the same glass, and it's liquid glass unless you chose another look for everything. Your theme and your color stay.
pub fn one_look(c: &mut Cfg) -> bool {
    // the panels take the place of the normal icons. The C# version starts without them, and its "no" came along when they were turned on another way
    if c.get("PanelsHideIcons").is_none() { c.set("PanelsHideIcons", "1"); if c.on("ShowFences", false) { c.set_on("HideDesktopIcons", true) } }
    if c.get("OneLook").is_some() { return false } c.set("OneLook", "1");
    // the C# version always wrote ShowClip=1, but never had that widget on the desktop
    if c.get("StartupV2").is_some() { c.set_on("ShowClip", false) }
    let own = c.get("GlassLook").unwrap_or("").trim().to_string(); if own.is_empty() || own == "liquid" { c.set("GlassLook", "liquid"); everywhere(c, "liquid"); if crate::themes::now(c).solid() { c.set("Look", "classic") } } else { everywhere(c, &own) }
    true
}
