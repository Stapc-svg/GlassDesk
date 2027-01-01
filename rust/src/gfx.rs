//! Drawing: shapes, gradients, text, the icon set and the blurred glass. No Windows code in here, so it can be tested anywhere.
use cosmic_text::{fontdb, Attrs, Buffer, Family, FontSystem, Metrics, Shaping, SwashCache, SwashContent, Weight, Wrap};
use std::cell::RefCell;
use tiny_skia::*;

pub type Rgba = [f32; 4]; // red, green, blue 0..255 and alpha 0..1

pub fn hex(s: &str) -> Option<Rgba> {
    let h = s.strip_prefix('#')?;
    if !h.is_ascii() { return None }
    let h: String = if h.len() == 3 || h.len() == 4 { h.chars().flat_map(|c| [c, c]).collect() } else { h.into() };
    if h.len() != 6 && h.len() != 8 { return None }
    let n = |i: usize| u8::from_str_radix(&h[i..i + 2], 16).ok().map(|v| v as f32);
    Some([n(0)?, n(2)?, n(4)?, if h.len() == 8 { n(6)? / 255.0 } else { 1.0 }])
}
pub const WHITE: Rgba = [255.0, 255.0, 255.0, 1.0];
pub fn alpha(c: Rgba, a: f32) -> Rgba { [c[0], c[1], c[2], c[3] * a] }
fn sk(c: Rgba) -> Color { Color::from_rgba(c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, c[3].clamp(0.0, 1.0)).unwrap_or(Color::TRANSPARENT) }

thread_local! { /** pixel art: no soft edges, and gradients become a pattern of dots */ static CRISP: std::cell::Cell<bool> = const { std::cell::Cell::new(false) }; }
/// Turns pixel art on or off, and says what it was before.
pub fn crisp(on: bool) -> bool { CRISP.with(|c| c.replace(on)) }
fn is_crisp() -> bool { CRISP.with(|c| c.get()) }

/// One color, or colors that run from one point to another.
#[derive(Clone, Debug)]
pub enum Brush { Solid(Rgba), Line { a: (f32, f32), b: (f32, f32), stops: Vec<Rgba> } }
impl From<Rgba> for Brush { fn from(c: Rgba) -> Self { Brush::Solid(c) } }
impl Brush {
    /// Colors across a box, turned by an angle in degrees (90 = from top to bottom).
    pub fn across(stops: Vec<Rgba>, angle: f32, x: f32, y: f32, w: f32, h: f32) -> Brush {
        if stops.len() == 1 || w < 0.5 || h < 0.5 { return Brush::Solid(stops[0]) }
        let (s, c) = angle.to_radians().sin_cos();
        let d = ((w * c).abs() + (h * s).abs()) / 2.0;
        let (mx, my) = (x + w / 2.0, y + h / 2.0);
        Brush::Line { a: (mx - c * d, my - s * d), b: (mx + c * d, my + s * d), stops }
    }
    fn at(&self, x: f32, y: f32) -> Rgba {
        match self {
            Brush::Solid(c) => *c,
            Brush::Line { a, b, stops } => {
                let (dx, dy) = (b.0 - a.0, b.1 - a.1);
                let t = (((x - a.0) * dx + (y - a.1) * dy) / (dx * dx + dy * dy).max(1e-6)).clamp(0.0, 1.0) * (stops.len() - 1) as f32;
                let i = (t as usize).min(stops.len() - 2);
                let f = t - i as f32;
                std::array::from_fn(|k| stops[i][k] + (stops[i + 1][k] - stops[i][k]) * f)
            }
        }
    }
    fn paint(&self) -> Paint<'static> {
        let shader = match self {
            Brush::Solid(c) => Shader::SolidColor(sk(*c)),
            Brush::Line { a, b, stops } => {
                let n = (stops.len() - 1) as f32;
                let st = stops.iter().enumerate().map(|(i, c)| GradientStop::new(i as f32 / n, sk(*c))).collect();
                LinearGradient::new(Point::from_xy(a.0, a.1), Point::from_xy(b.0, b.1), st, SpreadMode::Pad, Transform::identity()).unwrap_or(Shader::SolidColor(sk(stops[0])))
            }
        };
        Paint { shader, anti_alias: !is_crisp(), ..Default::default() }
    }
    /// The same colors as a pattern of dots: only the colors of the list, and no others in between.
    fn dots(&self, w: u32, h: u32, t: Transform) -> Option<Pixmap> {
        let Brush::Line { a, b, stops } = self else { return None }; let i = t.invert()?; let mut p = Pixmap::new(w, h)?; let (dx, dy) = (b.0 - a.0, b.1 - a.1); let n = (dx * dx + dy * dy).max(1e-6); let last = stops.len() - 1;
        let c: Vec<PremultipliedColorU8> = stops.iter().map(|c| sk(*c).premultiply().to_color_u8()).collect();
        for (k, q) in p.pixels_mut().iter_mut().enumerate() { let (x, y) = (k % w as usize, k / w as usize); let (x1, y1) = (x as f32 + 0.5, y as f32 + 0.5); let (u, v) = (x1 * i.sx + y1 * i.kx + i.tx, x1 * i.ky + y1 * i.sy + i.ty); let f = (((u - a.0) * dx + (v - a.1) * dy) / n).clamp(0.0, 1.0) * last as f32; *q = c[((f + crate::bay::dot(x, y)) as usize).min(last)] }
        Some(p)
    }
}

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Align { Left, Center, Right }
#[derive(Clone, Copy, PartialEq, Eq, Hash, Debug)]
pub enum Face { Light, Text, TextBold, Display, DisplayBold, Mono }
impl Face {
    /// The right cut of the typeface for a size, like in GlassDesk 3.5.
    pub fn pick(size: f32, weight: &str) -> Face {
        let big = size >= 20.0;
        match weight {
            "light" | "thin" => Face::Light,
            "semibold" | "medium" => Face::TextBold,
            "bold" | "heavy" => if big { Face::DisplayBold } else { Face::TextBold },
            _ => if big { Face::Display } else { Face::Text },
        }
    }
    fn attrs(self) -> Attrs<'static> {
        let (n, w) = match self {
            Face::Light => ("GlassDesk Sans Light", 400), Face::Text => ("GlassDesk Sans", 400), Face::TextBold => ("GlassDesk Sans", 700),
            Face::Display => ("GlassDesk Sans Display", 400), Face::DisplayBold => ("GlassDesk Sans Display", 700), Face::Mono => return Attrs::new().family(Family::Monospace),
        };
        Attrs::new().family(Family::Name(n)).weight(Weight(w))
    }
}
const UP: f32 = 0.969; // where the letters stand, as a part of the size
const LINE: f32 = 1.21;
const SHELF: usize = 3 << 20; // bytes of letters before the ones that aren't used make room

/// Text that was laid out before: working out where every letter goes takes longer than drawing them.
type Laid = std::collections::HashMap<(String, u32, Face, u32), (u32, std::rc::Rc<Buffer>)>;
struct Fonts { sys: FontSystem, cache: SwashCache, old: SwashCache, bytes: usize, laid: Laid, turn: u32 }
thread_local! { static FONTS: RefCell<Fonts> = RefCell::new(Fonts::new()); static SHEET: Pixmap = icon_sheet(); }
impl Fonts {
    fn new() -> Fonts {
        let mut db = fontdb::Database::new();
        for f in [&include_bytes!("../assets/Text-Regular.ttf")[..], include_bytes!("../assets/Text-Bold.ttf"), include_bytes!("../assets/Display-Regular.ttf"), include_bytes!("../assets/Display-Bold.ttf"), include_bytes!("../assets/Light-Regular.ttf")] {
            db.load_font_data(f.to_vec());
        }
        db.load_system_fonts(); // for the languages and emoji our own font doesn't have
        db.set_sans_serif_family("GlassDesk Sans");
        if let Some(m) = ["Cascadia Mono", "Consolas", "DejaVu Sans Mono", "Liberation Mono", "Noto Sans Mono"].iter().find(|n| db.faces().any(|f| f.families.iter().any(|x| x.0 == **n))) { db.set_monospace_family(*m) }
        let lang = std::env::var("LANG").ok().and_then(|l| l.split('.').next().map(|s| s.replace('_', "-"))).filter(|l| l.len() > 1).unwrap_or("en-US".into());
        Fonts { sys: FontSystem::new_with_locale_and_db(lang, db), cache: SwashCache::new(), old: SwashCache::new(), bytes: 0, laid: Laid::new(), turn: 0 }
    }
    fn lay(&mut self, s: &str, size: f32, face: Face, width: Option<f32>) -> std::rc::Rc<Buffer> {
        self.turn = self.turn.wrapping_add(1); let key = (s.to_string(), size.to_bits(), face, width.map_or(u32::MAX, f32::to_bits)); if let Some(k) = self.laid.get_mut(&key) { k.0 = self.turn; return k.1.clone() }
        let mut b = Buffer::new(&mut self.sys, Metrics::new(size.max(1.0), size.max(1.0) * LINE));
        b.set_wrap(&mut self.sys, if width.is_some() { Wrap::WordOrGlyph } else { Wrap::None });
        b.set_size(&mut self.sys, width, None);
        b.set_text(&mut self.sys, s, &face.attrs(), Shaping::Advanced);
        b.shape_until_scroll(&mut self.sys, false);
        // the ones that weren't needed for the longest time make room
        if self.laid.len() >= 700 { let mut l: Vec<u32> = self.laid.values().map(|k| self.turn.wrapping_sub(k.0)).collect(); let m = l.len() / 2; let half = *l.select_nth_unstable(m).1; let t = self.turn; self.laid.retain(|_, k| t.wrapping_sub(k.0) < half) }
        let b = std::rc::Rc::new(b); self.laid.insert(key, (self.turn, b.clone())); b
    }
    /// The picture of a letter. There are two shelves for them: a full one becomes the old one, what's still used moves to the new one, and the rest goes.
    /// Text that grows and shrinks all the time needs new pictures all the time, so without this the memory would fill up.
    fn letter(&mut self, key: cosmic_text::CacheKey) -> Option<&cosmic_text::SwashImage> {
        if !self.cache.image_cache.contains_key(&key) {
            let had = self.old.image_cache.remove(&key); if self.bytes > SHELF { std::mem::swap(&mut self.old.image_cache, &mut self.cache.image_cache); self.cache.image_cache.clear(); self.bytes = 0 }
            match had { Some(i) => { self.cache.image_cache.insert(key, i); } None => { self.cache.get_image(&mut self.sys, key); } }
            self.bytes += 160 + self.cache.image_cache[&key].as_ref().map_or(0, |i| i.data.len());
        }
        self.cache.image_cache[&key].as_ref()
    }
    fn width(&mut self, s: &str, size: f32, face: Face) -> f32 { self.lay(s, size, face, None).layout_runs().map(|r| r.line_w).fold(0.0, f32::max) }
    fn cut(&mut self, s: &str, size: f32, face: Face, w: f32) -> String {
        if self.width(s, size, face) <= w + 0.5 { return s.into() }
        let c: Vec<char> = s.chars().collect();
        let (mut a, mut b) = (0, c.len());
        while a < b {
            let m = (a + b).div_ceil(2);
            let t: String = c[..m].iter().collect::<String>().trim_end().to_string() + "…";
            if self.width(&t, size, face) <= w { a = m } else { b = m - 1 }
        }
        c[..a].iter().collect::<String>().trim_end().to_string() + "…"
    }
}
/// How many bytes the pictures of letters take, for a test.
#[cfg(test)] pub fn letters() -> usize { FONTS.with(|f| { let f = f.borrow(); [&f.cache, &f.old].iter().flat_map(|c| c.image_cache.values()).map(|i| 160 + i.as_ref().map_or(0, |i| i.data.len())).sum() }) }
/// How many lines a text needs in a box this wide.
pub fn text_lines(s: &str, size: f32, face: Face, w: f32) -> usize { let s = say(s, face); FONTS.with(|f| f.borrow_mut().lay(s, size, face, Some(w.max(20.0))).layout_runs().count()) }
/// Every word on the screen goes through here, so it shows in your language. Code stays as it is.
fn say(s: &str, face: Face) -> &str { if face == Face::Mono { s } else { crate::lang::t(s) } }
pub fn text_width(s: &str, size: f32, face: Face) -> f32 { let s = say(s, face); FONTS.with(|f| f.borrow_mut().width(s, size, face)) }

/// How a piece of text is placed in its box.
#[derive(Clone, Copy)]
pub struct Put { pub size: f32, pub face: Face, pub align: Align, pub middle: bool, pub wrap: bool }
impl Put {
    pub fn new(size: f32, face: Face) -> Put { Put { size, face, align: Align::Left, middle: false, wrap: false } }
    pub fn center(self) -> Put { Put { align: Align::Center, ..self } }
    pub fn right(self) -> Put { Put { align: Align::Right, ..self } }
    pub fn middle(self) -> Put { Put { middle: true, ..self } }
    pub fn wrap(self) -> Put { Put { wrap: true, ..self } }
}

thread_local! { static TURN: std::cell::Cell<Option<Transform>> = const { std::cell::Cell::new(None) }; }
/// Shapes are turned while this is set: in pixels, after everything else. Letters and pictures can't do that themselves.
pub fn turning() -> Option<Transform> { TURN.with(|t| t.get()) }
pub fn turn(t: Option<Transform>) -> Option<Transform> { TURN.with(|c| c.replace(t)) }
/// A picture to draw on. Everything is given in points; `s` turns them into pixels (1.5 on a screen at 150 %).
pub struct Canvas { pub px: Pixmap, pub s: f32, pub ox: f32, pub oy: f32 }
impl Canvas {
    pub fn new(w: f32, h: f32, s: f32) -> Canvas {
        Canvas { px: Pixmap::new(((w * s).round() as u32).max(1), ((h * s).round() as u32).max(1)).expect("picture size"), s, ox: 0.0, oy: 0.0 }
    }
    fn tf(&self) -> Transform { let t = Transform::from_row(self.s, 0.0, 0.0, self.s, self.ox * self.s, self.oy * self.s); match turning() { Some(r) => t.post_concat(r), None => t } }
    pub fn fill(&mut self, p: &Path, b: &Brush) {
        let t = self.tf();
        if is_crisp() { if let Some(d) = b.dots(self.px.width(), self.px.height(), t) { let paint = Paint { shader: Pattern::new(d.as_ref(), SpreadMode::Pad, FilterQuality::Nearest, 1.0, t.invert().unwrap_or_default()), anti_alias: false, ..Default::default() }; self.px.fill_path(p, &paint, FillRule::EvenOdd, t, None); return } }
        self.px.fill_path(p, &b.paint(), FillRule::EvenOdd, t, None);
    }
    pub fn stroke(&mut self, p: &Path, b: &Brush, width: f32, dash: bool) {
        let st = Stroke { width, line_cap: LineCap::Round, line_join: LineJoin::Round, dash: if dash && p.bounds().width() + p.bounds().height() < width * 12000.0 { StrokeDash::new(vec![width * 3.0, width * 3.0], 0.0) } else { None }, ..Default::default() };
        let t = self.tf();
        self.px.stroke_path(p, &b.paint(), &st, t, None);
    }
    pub fn rect(&mut self, x: f32, y: f32, w: f32, h: f32, r: f32, b: &Brush) { if let Some(p) = round(x, y, w, h, r) { self.fill(&p, b) } }
    pub fn frame(&mut self, x: f32, y: f32, w: f32, h: f32, r: f32, b: &Brush, line: f32) { if let Some(p) = round(x, y, w, h, r) { self.stroke(&p, b, line, false) } }
    pub fn circle(&mut self, x: f32, y: f32, r: f32, b: &Brush) { if let Some(p) = PathBuilder::from_circle(x, y, r) { self.fill(&p, b) } }
    pub fn line(&mut self, a: (f32, f32), z: (f32, f32), b: &Brush, line: f32, dash: bool) {
        let mut p = PathBuilder::new();
        p.move_to(a.0, a.1);
        p.line_to(z.0 + if a == z { 0.01 } else { 0.0 }, z.1);
        if let Some(p) = p.finish() { self.stroke(&p, b, line, dash) }
    }
    /// A part of a circle. Angles start at the top and go clockwise, in degrees.
    pub fn arc(&mut self, x: f32, y: f32, r: f32, from: f32, sweep: f32, line: f32, b: &Brush) {
        let sweep = sweep.clamp(-360.0, 360.0);
        let n = ((sweep.abs() / 30.0).ceil() as i32).max(1);
        let step = (sweep / n as f32).to_radians();
        let k = 4.0 / 3.0 * (step / 4.0).tan() * r;
        let mut a = (from - 90.0).to_radians();
        let mut p = PathBuilder::new();
        p.move_to(x + r * a.cos(), y + r * a.sin());
        for _ in 0..n {
            let e = a + step;
            let (sa, ca) = a.sin_cos();
            let (se, ce) = e.sin_cos();
            p.cubic_to(x + r * ca - k * sa, y + r * sa + k * ca, x + r * ce + k * se, y + r * se - k * ce, x + r * ce, y + r * se);
            a = e;
        }
        if sweep.abs() >= 360.0 { p.close() }
        if let Some(p) = p.finish() { self.stroke(&p, b, line, false) }
    }
    pub fn ring(&mut self, x: f32, y: f32, r: f32, v: f32, line: f32, c: &Brush, track: Rgba) {
        self.arc(x, y, r - line / 2.0, 0.0, 360.0, line, &track.into());
        if v > 0.003 { self.arc(x, y, r - line / 2.0, 0.0, 360.0 * v.min(1.0), line, c) }
    }
    pub fn text(&mut self, s: &str, x: f32, y: f32, w: f32, h: f32, p: Put, b: &Brush) {
        let s = say(s, p.face);
        if s.is_empty() || w <= 0.0 { return }
        let (sc, ox, oy) = (self.s, self.ox, self.oy);
        FONTS.with(|f| {
            let f = &mut *f.borrow_mut();
            let (size, wpx) = (p.size * sc, w * sc); if size.is_nan() || size > 2600.0 { return } // one letter would be bigger than any screen
            let lh = size * LINE;
            let mut s: String = s.replace('\r', "");
            if !p.wrap { s = s.split('\n').map(|l| f.cut(l, size, p.face, wpx)).collect::<Vec<_>>().join("\n") }
            let mut buf = f.lay(&s, size, p.face, p.wrap.then_some(wpx));
            let mut n = buf.layout_runs().count();
            if p.wrap {
                let max = (((h * sc + 1.0) / lh) as usize).max(1);
                if n > max {
                    // too long: the last line that fits ends with "…"
                    let runs: Vec<String> = buf.layout_runs().map(|r| r.glyphs.iter().map(|g| g.start).min().zip(r.glyphs.iter().map(|g| g.end).max()).map(|(a, z)| r.text[a..z].to_string()).unwrap_or_default()).collect();
                    let mut keep: Vec<String> = runs[..max].iter().map(|r| r.trim_end().to_string()).collect();
                    let last = f.cut(&(keep[max - 1].clone() + " …………………"), size, p.face, wpx);
                    keep[max - 1] = last;
                    buf = f.lay(&keep.join("\n"), size, p.face, None);
                    n = max;
                }
            }
            let top = (y + oy) * sc + if p.middle { (h * sc - lh * n as f32) / 2.0 } else { 0.0 };
            let (pw, ph) = (self.px.width() as i32, self.px.height() as i32); let hard = is_crisp();
            let data = self.px.data_mut();
            for (i, run) in buf.layout_runs().enumerate() {
                let left = run.glyphs.iter().map(|g| g.x).fold(f32::MAX, f32::min);
                if left == f32::MAX { continue }
                let x0 = (x + ox) * sc - left + match p.align { Align::Left => 0.0, Align::Center => (wpx - run.line_w) / 2.0, Align::Right => wpx - run.line_w };
                let base = (top + i as f32 * lh + size * UP).round(); if base - size * 1.5 > ph as f32 || base + size < 0.0 { continue }
                for g in run.glyphs {
                    if x0 + g.x > pw as f32 + size || x0 + g.x + g.w < -size { continue }
                    let at = g.physical((x0, base), 1.0);
                    let Some(im) = f.letter(at.cache_key) else { continue };
                    let (gx, gy, gw) = (at.x + im.placement.left, at.y - im.placement.top, im.placement.width as i32);
                    let color = im.content == SwashContent::Color;
                    for yy in 0..im.placement.height as i32 {
                        for xx in 0..gw {
                            let (px, py) = (gx + xx, gy + yy);
                            if px < 0 || py < 0 || px >= pw || py >= ph { continue }
                            let i = (yy * gw + xx) as usize;
                            let src = if color {
                                let q = &im.data[i * 4..i * 4 + 4];
                                [q[0] as f32, q[1] as f32, q[2] as f32, q[3] as f32 / 255.0]
                            } else {
                                if im.data[i] == 0 || hard && im.data[i] < 110 { continue }
                                alpha(b.at((px as f32 + 0.5) / sc - ox, (py as f32 + 0.5) / sc - oy), if hard { 1.0 } else { im.data[i] as f32 / 255.0 })
                            };
                            over(&mut data[((py * pw + px) * 4) as usize..][..4], src);
                        }
                    }
                }
            }
        })
    }
    /// One of the 43 icons, in a color. Returns false when there's no icon with that name.
    pub fn icon(&mut self, name: &str, x: f32, y: f32, size: f32, c: &Brush) -> bool {
        let Some(i) = ICONS.iter().position(|n| *n == name) else { return false };
        self.sprite(i, x, y, size, Some(c));
        true
    }
    /// The colored weather picture for a weather code (WMO).
    pub fn weather(&mut self, code: i32, day: bool, x: f32, y: f32, size: f32) {
        let k = match code { 0 => 0, 1 | 2 => 2, 45 | 48 => 5, 95.. => 9, 71..=77 | 85 | 86 => 8, 51.. => 7, _ => 4 };
        self.sprite(ICONS.len() + k + usize::from(k < 4 && !day), x, y, size, None)
    }
    fn sprite(&mut self, n: usize, x: f32, y: f32, size: f32, c: Option<&Brush>) {
        // each icon is 64 pixels with 4 around it, 9 in a row
        let p = size / 16.0;
        let (dx, dy) = (((x - p + self.ox) * self.s).round() as i32, ((y - p + self.oy) * self.s).round() as i32);
        let d = ((size + 2.0 * p) * self.s).round().max(1.0) as u32;
        let (Some(a), Some(b)) = (seen(dx, d, self.px.width()), seen(dy, d, self.px.height())) else { return };
        let small = SHEET.with(|s| shrink_part(s, [(n % 9 * 72) as u32, (n / 9 * 72) as u32, 72, 72], (d, d), a, b)); let (dx, dy) = (dx.saturating_add(a.0 as i32), dy.saturating_add(b.0 as i32));
        let (s, ox, oy) = (self.s, self.ox, self.oy); let hard = is_crisp();
        self.blend(&small, dx, dy, |q, px, py| match c {
            Some(b) => alpha(b.at((px as f32 + 0.5) / s - ox, (py as f32 + 0.5) / s - oy), if hard { (q[3] > 110) as u8 as f32 } else { q[3] as f32 / 255.0 }),
            None => unmul(q),
        });
    }
    fn blend(&mut self, src: &Pixmap, dx: i32, dy: i32, f: impl Fn(&[u8], i32, i32) -> Rgba) {
        let (pw, ph, sw) = (self.px.width() as i32, self.px.height() as i32, src.width() as i32);
        let data = self.px.data_mut();
        for y in 0..src.height() as i32 {
            for x in 0..sw {
                let (px, py) = (dx + x, dy + y);
                let q = &src.data()[((y * sw + x) * 4) as usize..][..4];
                if q[3] == 0 || px < 0 || py < 0 || px >= pw || py >= ph { continue }
                over(&mut data[((py * pw + px) * 4) as usize..][..4], f(q, px, py));
            }
        }
    }
    /// A picture inside a box. `fit`: show all of it, instead of filling the box.
    pub fn image(&mut self, src: &Pixmap, x: f32, y: f32, w: f32, h: f32, r: f32, fit: bool, opacity: f32) {
        let (iw, ih) = (src.width() as f32, src.height() as f32);
        let k = if fit { (w / iw).min(h / ih) } else { (w / iw).max(h / ih) };
        let (dw, dh) = (w.min(iw * k), h.min(ih * k));
        let (dx, dy) = (x + (w - dw) / 2.0, y + (h - dh) / 2.0);
        let (tw, th) = (((dw * self.s).round() as u32).max(1), ((dh * self.s).round() as u32).max(1));
        let (cw, ch) = ((dw / k).max(1.0), (dh / k).max(1.0));
        // already the right size: glass, mostly
        let same = (tw, th) == (src.width(), src.height()) && (iw - cw).abs() < 1.5 && (ih - ch).abs() < 1.5;
        // only the part that can be seen is made
        let (a, b) = if same || turning().is_some() { ((0, tw.min(4096)), (0, th.min(4096))) } else { let (Some(a), Some(b)) = (seen(((dx + self.ox) * self.s).floor() as i32, tw, self.px.width()), seen(((dy + self.oy) * self.s).floor() as i32, th, self.px.height())) else { return }; (a, b) };
        let made = (!same).then(|| shrink_part(src, [((iw - cw) / 2.0) as u32, ((ih - ch) / 2.0) as u32, cw as u32, ch as u32], (tw, th), a, b)); let small = made.as_ref().unwrap_or(src);
        let Some(p) = round(dx, dy, dw, dh, r) else { return };
        let paint = Paint { shader: Pattern::new(small.as_ref(), SpreadMode::Pad, FilterQuality::Nearest, opacity, Transform::from_row(1.0 / self.s, 0.0, 0.0, 1.0 / self.s, dx + a.0 as f32 / self.s, dy + b.0 as f32 / self.s)), anti_alias: true, ..Default::default() };
        let t = self.tf();
        self.px.fill_path(&p, &paint, FillRule::Winding, t, None);
    }
    /// Puts a picture without any see-through places on the canvas, at pixels x, y. Much faster than mixing it in.
    pub fn stamp(&mut self, p: &Pixmap, x: i32, y: i32) {
        let (pw, ph, w, h) = (self.px.width() as i32, self.px.height() as i32, p.width() as i32, p.height() as i32); let (a, b) = (x.max(0), (x + w).min(pw)); if a >= b { return } let (to, from) = (self.px.data_mut(), p.data());
        for r in y.max(0)..(y + h).min(ph) { let (d, s, n) = (((r * pw + a) * 4) as usize, (((r - y) * w + a - x) * 4) as usize, ((b - a) * 4) as usize); to[d..d + n].copy_from_slice(&from[s..s + n]) }
    }
    /// A small picture with every dot of it as a square of `size` points. The squares stay sharp, also when they don't fit the pixels of the screen.
    pub fn cells(&mut self, src: &Pixmap, x: f32, y: f32, size: f32, opacity: f32) {
        let k = size * self.s; let (sw, sh, pw, ph) = (src.width() as i32, src.height() as i32, self.px.width() as i32, self.px.height() as i32); let (x0, y0) = ((x + self.ox) * self.s, (y + self.oy) * self.s); if !(k > 0.01) { return }
        // when a place is nearly a whole pixel it is one: then nothing has to be mixed
        let snap = |v: f32| if (v - v.round()).abs() < 0.04 { v.round() } else { v }; let (x0, y0) = (snap(x0), snap(y0));
        if k < 1.0 { let (tw, th) = (((sw as f32 * k).round() as u32).max(1), ((sh as f32 * k).round() as u32).max(1)); let p = shrink(src, 0, 0, sw as u32, sh as u32, tw, th); self.px.draw_pixmap(x0.round() as i32, y0.round() as i32, p.as_ref(), &PixmapPaint { opacity, ..Default::default() }, Transform::identity(), None); return }
        // for every pixel of the screen: the two dots it lies on, and how much of the second one
        let line = |o: f32, n: i32, most: i32| -> (i32, Vec<(i32, i32, u32)>) { let (a, b) = ((o.floor() as i32).max(0), ((o + n as f32 * k).ceil() as i32).min(most)); (a, (a..b).map(|p| { let (f, t) = ((p as f32 - o) / k, (p as f32 + 1.0 - o) / k); let i = (f + 1e-4).floor(); let j = (t - 1e-4).floor(); (i as i32, j as i32, if j > i { ((t - j) / (t - f) * 256.0).round() as u32 } else { 0 }) }).collect()) };
        let ((ax, cols), (ay, rows)) = (line(x0, sw, pw), line(y0, sh, ph)); if cols.is_empty() || rows.is_empty() { return } let (from, op) = (src.data(), (opacity.clamp(0.0, 1.0) * 256.0).round() as u32); let n = cols.len() * 4;
        // one line of dots, as wide as it will be. Outside of the picture there's nothing
        let wide = |j: i32, o: &mut Vec<u8>| {
            o.clear(); if j < 0 || j >= sh { o.resize(n, 0); return } let l = &from[(j * sw * 4) as usize..][..(sw * 4) as usize]; let get = |i: i32| -> [u8; 4] { if i < 0 || i >= sw { [0; 4] } else { let i = i as usize * 4; [l[i], l[i + 1], l[i + 2], l[i + 3]] } };
            for (a, b, f) in &cols { let q = get(*a); if *f == 0 { o.extend_from_slice(&q) } else { let r = get(*b); for c in 0..4 { o.push(((q[c] as u32 * (256 - f) + r[c] as u32 * f + 128) >> 8) as u8) } } } if op < 256 { for v in o.iter_mut() { *v = ((*v as u32 * op) >> 8) as u8 } }
        };
        let solid = |l: &[u8]| l.chunks_exact(4).all(|q| q[3] == 255); let (mut a, mut b, mut m) = (Vec::with_capacity(n), Vec::with_capacity(n), vec![0u8; n]); let (mut ja, mut jb) = (i32::MIN, i32::MIN); let mut full = false; let data = self.px.data_mut();
        for (r, (j0, j1, fy)) in rows.iter().enumerate() {
            let start = (((ay + r as i32) * pw + ax) * 4) as usize; let Some(out) = data.get_mut(start..start + n) else { continue };
            if ja != *j0 { if jb == *j0 { std::mem::swap(&mut a, &mut b); std::mem::swap(&mut ja, &mut jb) } else { wide(*j0, &mut a); ja = *j0 } full = solid(&a) }
            let l: &[u8] = if *fy == 0 { &a } else { if jb != *j1 { wide(*j1, &mut b); jb = *j1 } for ((m, a), b) in m.iter_mut().zip(&a).zip(&b) { *m = ((*a as u32 * (256 - fy) + *b as u32 * fy + 128) >> 8) as u8 } &m };
            if full && *fy == 0 { out.copy_from_slice(l); continue }
            for (d, q) in out.chunks_exact_mut(4).zip(l.chunks_exact(4)) { let a = q[3] as u32; if a == 255 { d.copy_from_slice(q) } else if a > 0 { for c in 0..4 { d[c] = (q[c] as u32 + (d[c] as u32 * (255 - a) + 127) / 255).min(255) as u8 } } }
        }
    }
    /// A soft shadow around a rounded box. Only the ring outside of it is drawn: the box covers the rest.
    pub fn shadow(&mut self, x: f32, y: f32, w: f32, h: f32, r: f32, spread: f32, strength: f32) {
        let Some(hole) = round(x + 3.0, y + 3.0, w - 6.0, h - 6.0, (r - 2.0).max(0.0)) else { return };
        for i in (0..(spread as i32)).rev() {
            let d = i as f32;
            let a = strength * (1.0 - d / spread).powi(2) / spread * 2.4;
            let Some(out) = round(x - d, y - d + spread * 0.25, w + 2.0 * d, h + 2.0 * d, r + d) else { continue };
            let mut p = PathBuilder::new(); p.push_path(&out); p.push_path(&hole);
            if let Some(p) = p.finish() { self.fill(&p, &[0.0, 0.0, 0.0, a].into()) }
        }
    }
    /// A circle, half of it filled: the sign for light and dark.
    pub fn half(&mut self, x: f32, y: f32, r: f32, b: &Brush, line: f32) {
        self.arc(x, y, r, 0.0, 360.0, line, b);
        let k = r * 0.5523; let mut p = PathBuilder::new();
        p.move_to(x, y - r); p.cubic_to(x + k, y - r, x + r, y - k, x + r, y); p.cubic_to(x + r, y + k, x + k, y + r, x, y + r); p.close();
        if let Some(p) = p.finish() { self.fill(&p, b) }
    }
    /// The shadow of a whole window with this much room around it. The corners are drawn once and kept.
    pub fn window_shadow(&mut self, pad: f32, r: f32) {
        thread_local! { static KEPT: std::cell::RefCell<Vec<((u32, u32, u32), Pixmap)>> = const { std::cell::RefCell::new(vec![]) }; }
        let (s, w, h) = (self.s, self.px.width() as usize, self.px.height() as usize);
        let k = ((pad * 2.0 + r) * s).ceil() as usize;
        let t = 2 * k + 1;
        if w < t || h < t { return self.shadow(self.ox, self.oy, w as f32 / s - 2.0 * pad, h as f32 / s - 2.0 * pad, r, pad * 0.7, 0.36) }
        KEPT.with(|l| {
            let mut l = l.borrow_mut();
            let key = (s.to_bits(), pad.to_bits(), r.to_bits());
            if !l.iter().any(|x| x.0 == key) {
                let mut c = Canvas { px: Pixmap::new(t as u32, t as u32).unwrap(), s, ox: pad, oy: pad };
                let d = t as f32 / s - 2.0 * pad;
                c.shadow(0.0, 0.0, d, d, r, pad * 0.7, 0.36);
                if l.len() > 5 { l.remove(0); }
                l.push((key, c.px));
            }
            let from = l.iter().find(|x| x.0 == key).unwrap().1.pixels();
            for (y, row) in self.px.pixels_mut().chunks_exact_mut(w).enumerate() {
                let f = &from[(if y < k { y } else if y >= h - k { y + t - h } else { k }) * t..][..t];
                row[..k].copy_from_slice(&f[..k]); row[k..w - k].fill(f[k]); row[w - k..].copy_from_slice(&f[k + 1..]);
            }
        })
    }
    /// An empty picture for a box on this one, only as big as what can be seen of it, and the pixel where it belongs. Drawing on it works with the same places.
    pub fn part(&self, x: f32, y: f32, w: f32, h: f32) -> Option<(Canvas, i32, i32)> {
        let k = |v: f32, o: f32, n: u32| ((v + o) * self.s).clamp(0.0, n as f32); let (pw, ph) = (self.px.width(), self.px.height()); let (a, b, c, d) = (k(x, self.ox, pw).floor(), k(y, self.oy, ph).floor(), k(x + w, self.ox, pw).ceil(), k(y + h, self.oy, ph).ceil());
        if !(c > a && d > b) { return None } Some((Canvas { px: Pixmap::new((c - a) as u32, (d - b) as u32)?, s: self.s, ox: self.ox - a / self.s, oy: self.oy - b / self.s }, a as i32, b as i32))
    }
    /// Cuts everything outside a rounded box away.
    pub fn clip(&mut self, x: f32, y: f32, w: f32, h: f32, r: f32) {
        let (pw, ph) = (self.px.width() as usize, self.px.height() as usize); let whole = |o: f32, d: f32, n: usize| (o * self.s).abs() < 0.02 && (d * self.s - n as f32).abs() <= 0.51; let k = (r.min(w.min(h) / 2.0) * 1.53 * self.s).ceil() as usize + 1;
        if whole(x + self.ox, w, pw) && whole(y + self.oy, h, ph) && k * 2 < pw.min(ph) {
            if r <= 0.5 { return } thread_local! { static KEPT: RefCell<Vec<((u32, u32), Vec<u8>)>> = const { RefCell::new(vec![]) }; }
            return KEPT.with(|l| {
                let mut l = l.borrow_mut(); let key = (r.min(w.min(h) / 2.0).to_bits(), self.s.to_bits());
                if !l.iter().any(|q| q.0 == key) { let n = k as u32; let mut m = Mask::new(n, n).unwrap(); if let Some(p) = round(0.0, 0.0, k as f32 * 4.0 / self.s, k as f32 * 4.0 / self.s, r) { m.fill_path(&p, FillRule::Winding, true, Transform::from_scale(self.s, self.s)); } if l.len() > 7 { l.remove(0); } l.push((key, m.data().to_vec())) }
                let m = &l.iter().find(|q| q.0 == key).unwrap().1; let d = self.px.data_mut();
                for y in 0..k { for x in 0..k { let a = m[y * k + x] as u32; if a == 255 { continue } for (px, py) in [(x, y), (pw - 1 - x, y), (x, ph - 1 - y), (pw - 1 - x, ph - 1 - y)] { for c in &mut d[(py * pw + px) * 4..][..4] { *c = ((*c as u32 * a + 127) / 255) as u8 } } } }
            })
        }
        let (Some(p), Some(mut m)) = (round(x, y, w, h, r), Mask::new(self.px.width(), self.px.height())) else { return };
        m.fill_path(&p, FillRule::Winding, true, self.tf());
        self.px.apply_mask(&m);
    }
    pub fn save(&self, file: &str) { let _ = self.px.save_png(file); }
}
fn unmul(q: &[u8]) -> Rgba { let a = q[3] as f32 / 255.0; [q[0] as f32 / a, q[1] as f32 / a, q[2] as f32 / a, a] }
fn over(d: &mut [u8], c: Rgba) {
    let a = c[3].clamp(0.0, 1.0);
    for k in 0..3 { d[k] = (c[k] * a + d[k] as f32 * (1.0 - a) + 0.5) as u8 }
    d[3] = (255.0 * a + d[3] as f32 * (1.0 - a) + 0.5) as u8;
    for k in 0..3 { d[k] = d[k].min(d[3]) }
}

/// Reads the numbers of an SVG path.
struct Pen<'a> { s: &'a [u8], i: usize }
impl Pen<'_> {
    fn gap(&mut self) { while self.s.get(self.i).is_some_and(|c| c.is_ascii_whitespace() || *c == b',') { self.i += 1 } }
    fn num(&mut self) -> Option<f32> {
        self.gap(); let (a, s) = (self.i, self.s); let (mut dot, mut any) = (false, false); if matches!(s.get(self.i), Some(b'+' | b'-')) { self.i += 1 }
        while let Some(c) = s.get(self.i) { match c { b'0'..=b'9' => any = true, b'.' if !dot => dot = true, b'e' | b'E' if any => { let j = self.i + 1 + usize::from(matches!(s.get(self.i + 1), Some(b'+' | b'-'))); if s.get(j).is_some_and(|c| c.is_ascii_digit()) { self.i = j; while s.get(self.i).is_some_and(|c| c.is_ascii_digit()) { self.i += 1 } } break } _ => break } self.i += 1 }
        if !any { self.i = a; return None } std::str::from_utf8(&s[a..self.i]).ok()?.parse().ok().filter(|v: &f32| v.abs() < 1e6)
    }
    fn two(&mut self, o: (f32, f32)) -> Option<(f32, f32)> { Some((self.num()? + o.0, self.num()? + o.1)) }
    fn flag(&mut self) -> Option<bool> { self.gap(); let c = *self.s.get(self.i)?; self.i += 1; match c { b'0' => Some(false), b'1' => Some(true), _ => None } }
}
/// A path the way SVG writes it ("M12 2L20 20z"), `k` times as big, with its corner at x, y. It ends where something in it can't be read.
pub fn svg(d: &str, k: f32, x: f32, y: f32) -> Option<Path> {
    let mut q = Pen { s: d.as_bytes(), i: 0 }; let mut p = PathBuilder::new(); let t = |a: (f32, f32)| (x + a.0 * k, y + a.1 * k); let (mut at, mut start, mut cmd) = ((0.0f32, 0.0f32), (0.0f32, 0.0f32), 0u8);
    // the last curve's second handle: "s" and "t" go on from it
    let mut old: (u8, (f32, f32)) = (0, (0.0, 0.0)); let mut go = || -> Option<()> {
        for _ in 0..8000 {
            q.gap(); let c = *q.s.get(q.i)?; if c.is_ascii_alphabetic() { cmd = c; q.i += 1 } else if cmd | 32 == b'z' { return None } let low = cmd | 32; let o = if cmd == low { at } else { (0.0, 0.0) }; let mirror = |set: &[u8]| if set.contains(&old.0) { (2.0 * at.0 - old.1.0, 2.0 * at.1 - old.1.1) } else { at };
            match low {
                b'z' => { p.close(); at = start; old.0 = 0; continue }
                b'm' => { at = q.two(o)?; start = at; let (a, b) = t(at); p.move_to(a, b); cmd = if cmd == low { b'l' } else { b'L' }; old.0 = 0; continue }
                b'l' | b'h' | b'v' => { at = match low { b'l' => q.two(o)?, b'h' => (q.num()? + o.0, at.1), _ => (at.0, q.num()? + o.1) }; let (a, b) = t(at); p.line_to(a, b) }
                b'c' | b's' => { let a = if low == b'c' { q.two(o)? } else { mirror(b"cs") }; let b = q.two(o)?; at = q.two(o)?; old = (low, b); let (a, b, c) = (t(a), t(b), t(at)); p.cubic_to(a.0, a.1, b.0, b.1, c.0, c.1); continue }
                b'q' | b't' => { let a = if low == b'q' { q.two(o)? } else { mirror(b"qt") }; at = q.two(o)?; old = (low, a); let (a, c) = (t(a), t(at)); p.quad_to(a.0, a.1, c.0, c.1); continue }
                b'a' => {
                    let (mut rx, mut ry, turn, big, sweep) = (q.num()?.abs(), q.num()?.abs(), q.num()?.to_radians(), q.flag()?, q.flag()?); let from = at; at = q.two(o)?; let end = t(at); if rx < 1e-5 || ry < 1e-5 || from == at { p.line_to(end.0, end.1); old.0 = 0; continue }
                    // the middle of the ellipse, and from which corner to which corner it goes
                    let (s, c) = turn.sin_cos(); let (dx, dy) = ((from.0 - at.0) / 2.0, (from.1 - at.1) / 2.0); let (a, b) = (c * dx + s * dy, c * dy - s * dx); let l = (a / rx).powi(2) + (b / ry).powi(2); if l > 1.0 { rx *= l.sqrt(); ry *= l.sqrt() }
                    let w = (rx * b).powi(2) + (ry * a).powi(2); let m = (((rx * ry).powi(2) - w).max(0.0) / w).sqrt() * if big == sweep { -1.0 } else { 1.0 }; let (u, v) = (m * rx * b / ry, -m * ry * a / rx); let (cx, cy) = (c * u - s * v + (from.0 + at.0) / 2.0, s * u + c * v + (from.1 + at.1) / 2.0);
                    let a0 = ((b - v) / ry).atan2((a - u) / rx); let mut d = ((-b - v) / ry).atan2((-a - u) / rx) - a0; let round = std::f32::consts::TAU; if sweep && d < 0.0 { d += round } if !sweep && d > 0.0 { d -= round }
                    let n = (d.abs() / 1.5708).ceil().max(1.0); let step = d / n; let h = (step / 4.0).tan() * 4.0 / 3.0; let on = |x: f32, y: f32| t((cx + c * rx * x - s * ry * y, cy + s * rx * x + c * ry * y));
                    for i in 0..n as i32 { let ((s0, c0), (s1, c1)) = ((a0 + step * i as f32).sin_cos(), (a0 + step * (i + 1) as f32).sin_cos()); let (a, b, e) = (on(c0 - h * s0, s0 + h * c0), on(c1 + h * s1, s1 - h * c1), on(c1, s1)); p.cubic_to(a.0, a.1, b.0, b.1, e.0, e.1) }
                }
                _ => return None,
            }
            old.0 = 0
        } None
    }; go(); p.finish()
}

/// A box with Apple-like corners: they start to bend earlier than a plain circle.
pub fn round(x: f32, y: f32, w: f32, h: f32, r: f32) -> Option<Path> {
    if !(w > 0.0 && h > 0.0) { return None }
    let lim = w.min(h) / 2.0;
    let mut p = PathBuilder::new();
    if r <= 0.5 { p.push_rect(Rect::from_xywh(x, y, w, h)?); return p.finish() }
    if r * 1.52866 > lim {
        let r = r.min(lim);
        let k = r * 0.44772;
        p.move_to(x + r, y); p.line_to(x + w - r, y); p.cubic_to(x + w - k, y, x + w, y + k, x + w, y + r);
        p.line_to(x + w, y + h - r); p.cubic_to(x + w, y + h - k, x + w - k, y + h, x + w - r, y + h);
        p.line_to(x + r, y + h); p.cubic_to(x + k, y + h, x, y + h - k, x, y + h - r);
        p.line_to(x, y + r); p.cubic_to(x, y + k, x + k, y, x + r, y);
        p.close();
        return p.finish();
    }
    const P: [(f32, f32); 10] = [(1.52866, 0.0), (1.08849, 0.0), (0.86841, 0.0), (0.63149, 0.07491), (0.37282, 0.16906), (0.16906, 0.37282), (0.07491, 0.63149), (0.0, 0.86841), (0.0, 1.08849), (0.0, 1.52866)];
    for (i, (cx, cy, dx, dy)) in [(x, y, 1.0, 1.0), (x + w, y, -1.0, 1.0), (x + w, y + h, -1.0, -1.0), (x, y + h, 1.0, -1.0)].into_iter().enumerate() {
        let mut c: Vec<(f32, f32)> = P.iter().map(|q| (cx + dx * q.0 * r, cy + dy * q.1 * r)).collect();
        if dx * dy > 0.0 { c.reverse() }
        if i == 0 { p.move_to(c[0].0, c[0].1) } else { p.line_to(c[0].0, c[0].1) }
        for k in [1, 4, 7] { p.cubic_to(c[k].0, c[k].1, c[k + 1].0, c[k + 1].1, c[k + 2].0, c[k + 2].1) }
    }
    p.close();
    p.finish()
}

pub const ICONS: [&str; 43] = ["heart", "star", "sun", "moon", "cloud", "bolt", "music", "home", "mail", "bell", "check", "play", "folder", "gear", "game", "coffee", "photo", "globe", "drop", "flame", "leaf", "clock", "calendar", "chart", "up", "down", "plus", "minus", "x", "refresh", "list", "note", "book", "person", "pin", "chip", "memory", "disk", "battery", "heat", "speaker", "next", "pause"];
fn icon_sheet() -> Pixmap { Pixmap::decode_png(include_bytes!("../assets/icons.png")).expect("icons") }

/// Makes a part of a picture bigger or smaller. Smaller: the average of all pixels, so nothing flickers. Bigger: smooth.
pub fn shrink(src: &Pixmap, sx: u32, sy: u32, sw: u32, sh: u32, tw: u32, th: u32) -> Pixmap { let (tw, th) = (tw.max(1), th.max(1)); shrink_part(src, [sx, sy, sw, sh], (tw, th), (0, tw), (0, th)) }
/// Only some columns and rows of the picture that `shrink` makes.
fn shrink_part(src: &Pixmap, [sx, sy, sw, sh]: [u32; 4], (tw, th): (u32, u32), across: (u32, u32), down: (u32, u32)) -> Pixmap {
    let (sw, sh) = (sw.min(src.width() - sx).max(1), sh.min(src.height() - sy).max(1));
    let mut out = Pixmap::new(across.1 - across.0, down.1 - down.0).expect("picture size");
    // the source pixels and their parts for every target pixel, for one direction
    let weights = |s: u32, t: u32, part: (u32, u32)| -> Vec<Vec<(usize, f32)>> {
        let k = s as f32 / t as f32;
        (part.0..part.1).map(|i| {
            if k <= 1.0 {
                let c = ((i as f32 + 0.5) * k - 0.5).clamp(0.0, s as f32 - 1.0);
                let a = c as usize;
                return vec![(a, 1.0 - c.fract()), ((a + 1).min(s as usize - 1), c.fract())];
            }
            let (a, z) = (i as f32 * k, ((i + 1) as f32 * k).min(s as f32));
            (a as usize..(z.ceil() as usize).min(s as usize)).map(|j| (j, ((j as f32 + 1.0).min(z) - (j as f32).max(a)) / k)).collect()
        }).collect()
    };
    let (wx, wy) = (weights(sw, tw, across), weights(sh, th, down));
    let line = src.width() as usize * 4;
    let mut rows: Vec<Vec<f32>> = Vec::with_capacity(sh as usize);
    for y in 0..sh as usize {
        let r = &src.data()[(sy as usize + y) * line + sx as usize * 4..];
        let mut o = Vec::with_capacity(wx.len() * 4);
        for w in &wx { for c in 0..4 { o.push(w.iter().map(|(j, a)| r[j * 4 + c] as f32 * a).sum::<f32>()) } }
        rows.push(o);
    }
    let d = out.data_mut();
    for (y, w) in wy.iter().enumerate() {
        for x in 0..wx.len() * 4 { d[y * wx.len() * 4 + x] = (w.iter().map(|(j, a)| rows[*j][x] * a).sum::<f32>() + 0.5) as u8 }
    }
    out
}

/// The pixels of something `n` long at `at` that lie between 0 and `most`, and two more on each side. Nothing, if there are none.
fn seen(at: i32, n: u32, most: u32) -> Option<(u32, u32)> { let (at, n) = (at as i64, n as i64); let (a, z) = ((-at - 2).clamp(0, n), (most as i64 - at + 2).clamp(0, n)); (a < z).then_some((a as u32, z as u32)) }

/// Blurs a picture (three box blurs, which look like a real Gaussian one).
pub fn blur(p: &mut Pixmap, r: usize) {
    let (w, h) = (p.width() as usize, p.height() as usize);
    if r == 0 { return }
    let mut buf = p.data().to_vec();
    let pass = |src: &[u8], dst: &mut [u8], n: usize, m: usize, step: usize, line: usize| {
        for j in 0..m {
            for c in 0..4 {
                let at = |i: isize| src[j * line + (i.clamp(0, n as isize - 1) as usize) * step + c] as u32;
                let mut sum: u32 = (-(r as isize)..=r as isize).map(at).sum();
                for i in 0..n {
                    dst[j * line + i * step + c] = (sum / (2 * r as u32 + 1)) as u8;
                    sum = sum + at(i as isize + r as isize + 1) - at(i as isize - r as isize);
                }
            }
        }
    };
    for _ in 0..3 {
        let d = p.data_mut();
        pass(d, &mut buf, w, h, 4, w * 4);
        pass(&buf, d, h, w, w * 4, 4);
    }
}
pub fn decode(bytes: &[u8]) -> Option<Pixmap> { pixmap(image::load_from_memory(bytes).ok()?) }
/// A photo, turned the way the camera was held.
pub fn decode_turned(bytes: &[u8]) -> Option<Pixmap> {
    use image::ImageDecoder;
    let mut d = image::ImageReader::new(std::io::Cursor::new(bytes)).with_guessed_format().ok()?.into_decoder().ok()?;
    let o = d.orientation().unwrap_or(image::metadata::Orientation::NoTransforms); let mut i = image::DynamicImage::from_decoder(d).ok()?; i.apply_orientation(o); pixmap(i)
}
/// A picture made small enough to live in a widget's file. See-through ones stay PNG, photos become JPEG.
pub fn small_picture(bytes: &[u8], most: u32) -> Option<Vec<u8>> {
    let i = image::load_from_memory(bytes).ok()?; let i = if i.width().max(i.height()) > most { i.resize(most, most, image::imageops::FilterType::Triangle) } else { i }; let mut o = std::io::Cursor::new(vec![]);
    if i.color().has_alpha() && i.to_rgba8().pixels().any(|p| p[3] < 250) { i.write_to(&mut o, image::ImageFormat::Png).ok()? } else { image::codecs::jpeg::JpegEncoder::new_with_quality(&mut o, 88).encode_image(&i.to_rgb8()).ok()? } Some(o.into_inner())
}
/// How strong the tint over a piece of glass has to be so the letters on it can be read: more on a bright wallpaper in dark mode, and the other way round.
pub fn readable(p: &Pixmap, dark: bool, a: f32) -> f32 {
    let (mut t, mut n) = (0f32, 0f32); for q in p.data().chunks_exact(4).step_by(89) { t += (q[0] as f32 * 0.3 + q[1] as f32 * 0.59 + q[2] as f32 * 0.11) / 255.0; n += 1.0 } let l = t / n.max(1.0);
    if dark { a.max(((l - 0.24) / l.max(0.01)).clamp(0.0, 0.72)) } else { a.max(((0.74 - l) / (1.0 - l).max(0.01)).clamp(0.0, 0.8)) }
}
/// The strongest color of a picture, not too dark and not too pale: a color that fits it.
pub fn strongest(p: &Pixmap) -> Option<Rgba> {
    let mut bins = vec![(0f32, [0f32; 3]); 24];
    for q in p.data().chunks_exact(4) { let (r, g, b) = (q[0] as f32, q[1] as f32, q[2] as f32); let (hi, lo) = (r.max(g).max(b), r.min(g).min(b)); let d = hi - lo; if d < 24.0 || hi < 50.0 { continue } let h = if hi == r { ((g - b) / d).rem_euclid(6.0) } else if hi == g { (b - r) / d + 2.0 } else { (r - g) / d + 4.0 }; let w = d / hi * (hi / 255.0); let e = &mut bins[(h * 4.0) as usize % 24]; e.0 += w; for (s, v) in e.1.iter_mut().zip([r, g, b]) { *s += v * w } }
    let b = bins.iter().max_by(|a, b| a.0.total_cmp(&b.0))?; if b.0 < 1.0 { return None } let c = [b.1[0] / b.0, b.1[1] / b.0, b.1[2] / b.0]; let hi = c.iter().cloned().fold(1.0, f32::max); let k = 235.0 / hi; let c = c.map(|v| v * k); let lo = c.iter().cloned().fold(255.0, f32::min); let c = c.map(|v| 235.0 - (235.0 - v) * (0.62 / (1.0 - lo / 235.0)).clamp(1.0, 1.7)); Some([c[0].clamp(0.0, 255.0), c[1].clamp(0.0, 255.0), c[2].clamp(0.0, 255.0), 1.0])
}
fn pixmap(i: image::DynamicImage) -> Option<Pixmap> {
    let i = i.to_rgba8();
    let mut p = Pixmap::new(i.width(), i.height())?;
    for (d, s) in p.data_mut().chunks_exact_mut(4).zip(i.pixels()) {
        let a = s[3] as u32;
        d.copy_from_slice(&[(s[0] as u32 * a / 255) as u8, (s[1] as u32 * a / 255) as u8, (s[2] as u32 * a / 255) as u8, s[3]]);
    }
    Some(p)
}
