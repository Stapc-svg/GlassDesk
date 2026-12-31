//! The living pixel picture of scene(): sky, sun, moon, clouds, water and weather, in four colors. No Windows code.
//! Every dot gets a brightness from 0 to 3. A fixed pattern of thresholds then turns that into four colors, like old game consoles did.
//! `widget.js` works out how light it is and where the sun is (`moment`); this only paints that.
use std::sync::OnceLock;
use tiny_skia::Pixmap;

/// The picture is made for this size. Other sizes show more or less of the water in the middle.
const W: f32 = 216.0; const H: f32 = 204.0; const SEA: f32 = 122.0; const SHORE: f32 = 127.0; const PANEL: f32 = 198.0;
pub const PLACES: [(&str, &str); 3] = [("bay", "Lighthouse"), ("mountains", "Mountain lake"), ("city", "City")];

fn lerp(a: f32, b: f32, t: f32) -> f32 { a + (b - a) * t }
fn step(a: f32, b: f32, v: f32) -> f32 { let v = ((v - a) / (b - a)).clamp(0.0, 1.0); v * v * (3.0 - 2.0 * v) }
/// The same random numbers every time.
fn rand(x: f64, y: f64) -> f32 { let s = (x * 127.1 + y * 311.7).sin() * 43758.5453; (s - s.floor()) as f32 }
fn hash(x: i32, y: i32) -> f32 { let mut h = (x as u32).wrapping_mul(0x9E37_79B1) ^ (y as u32).wrapping_mul(0x85EB_CA77); h ^= h >> 15; h = h.wrapping_mul(0x2C1B_3C6D); h ^= h >> 12; (h >> 8) as f32 / (1 << 24) as f32 }

/// Soft noise that repeats, for clouds, rock and water.
const N: usize = 256;
fn noise() -> &'static [f32] {
    static L: OnceLock<Vec<f32>> = OnceLock::new();
    L.get_or_init(|| {
        let mut l = vec![0f32; N * N]; let mut r = 7u64; let (mut o, mut a) = (4usize, 0.5f32);
        while o <= 64 {
            let q: Vec<f32> = (0..o * o).map(|_| { r = r * 16807 % 2147483647; (r as f64 / 2147483647.0) as f32 }).collect();
            for y in 0..N { for x in 0..N { let (u, v) = ((x * o) as f32 / N as f32, (y * o) as f32 / N as f32); let (i, j) = (u as usize, v as usize); let (s, t) = (step(0.0, 1.0, u.fract()), step(0.0, 1.0, v.fract())); let (k, m) = ((i + 1) % o, (j + 1) % o); l[y * N + x] += a * lerp(lerp(q[j * o + i], q[j * o + k], s), lerp(q[m * o + i], q[m * o + k], s), t) } }
            o *= 2; a /= 2.0
        }
        l
    })
}
#[inline(always)] fn tex(n: &[f32], x: f32, y: f32) -> f32 { n[((y as i32) & 255) as usize * N + ((x as i32) & 255) as usize] }
/// One line of the noise, smooth from left to right.
#[inline(always)] fn soft(line: &[f32], x: f32) -> f32 { let f = x.floor(); let i = f as i32; let (a, b) = (line[(i & 255) as usize], line[((i + 1) & 255) as usize]); a + (b - a) * (x - f) }
#[inline(always)] fn row(n: &[f32], y: f32) -> &[f32] { let j = ((y.floor() as i32) & 255) as usize * N; &n[j..j + N] }
const BAYER: [f32; 16] = [0.5, 8.5, 2.5, 10.5, 12.5, 4.5, 14.5, 6.5, 3.5, 11.5, 1.5, 9.5, 15.5, 7.5, 13.5, 5.5];
/// Where a dot is in the pattern: a threshold from 0 to 1.
#[inline(always)] pub fn dot(x: usize, y: usize) -> f32 { BAYER[(y & 3) * 4 + (x & 3)] / 16.0 }

// what a dot of the land is
const FAR: u8 = 1; const NEAR: u8 = 2; const ROCK: u8 = 3; const GRASS: u8 = 4; const WALL: u8 = 5; const DARK: u8 = 6; const WINDOW: u8 = 7; const LAMP: u8 = 8; const FRONT: u8 = 9; const SNOW: u8 = 10; const HOUSE: u8 = 11; const PANE: u8 = 12; const PINE: u8 = 13;

pub struct Scene { pub place: String, pub w: usize, pub h: usize, u: f32, wide: f32, kind: Vec<u8>, shade: Vec<f32>, light: Vec<f32>, blades: Vec<[f32; 4]>, stars: Vec<(usize, usize, f32, bool)>, drops: Vec<[f32; 3]>, out: Pixmap }
impl Scene {
    pub fn new(place: &str, w: usize, h: usize) -> Scene {
        let (w, h) = (w.clamp(16, 1200), h.clamp(16, 1200)); let u = h as f32 / H; let wide = w as f32 / u;
        let mut s = Scene { place: place.into(), w, h, u, wide, kind: vec![0; w * h], shade: vec![0.0; w * h], light: vec![0.0; w * h], blades: vec![], stars: vec![], drops: vec![], out: Pixmap::new(w as u32, h as u32).expect("picture size") };
        s.build(); s
    }
    /// Where a column of dots is in the picture this was made for: both sides stay as they are, and the middle gives way.
    fn from(&self, x: usize) -> f32 { self.like((x as f32 + 0.5) / self.u) }
    fn like(&self, r: f32) -> f32 { let more = self.wide - W; if more > 0.0 { if r < W / 2.0 { r } else { (r - more).max(W / 2.0) } } else { r - more * step(0.3, 0.7, r / self.wide) } }
    fn put(&mut self, x: i32, y: i32, k: u8, s: f32) { if x >= 0 && y >= 0 && (x as usize) < self.w && (y as usize) < self.h { let i = y as usize * self.w + x as usize; self.kind[i] = k; self.shade[i] = s } }
    /// A box in the size of the original picture. `right`: counted from the right side.
    #[allow(clippy::too_many_arguments)]
    fn block(&mut self, x: f32, y: f32, w: f32, h: f32, right: bool, k: u8, s: impl Fn(f32) -> f32) {
        let u = self.u; let x = if right { x + self.wide - W } else { x }; let (a, b) = ((x * u).round() as i32, (((x + w) * u).round() as i32).max((x * u).round() as i32 + 1)); let (c, d) = ((y * u).round() as i32, (((y + h) * u).round() as i32).max((y * u).round() as i32 + 1));
        for j in c..d { for i in a..b { self.put(i, j, k, s((i - a) as f32 / (b - a) as f32)) } }
    }
    fn build(&mut self) {
        let n = noise(); let u = self.u; let city = self.place == "city"; let hills = self.place == "mountains";
        // where the mountains are, how high, how steep, and to which side their ridge leans
        let mut peaks: Vec<(f32, f32, f32, f32)> = vec![]; if hills { let k = (self.wide / 44.0).ceil() as i32; for i in -1..=k { let f = i as f64; let at = (i as f32 + 0.5) * self.wide / k as f32 + (rand(f, 41.0) - 0.5) * 22.0; let mid = 1.0 - ((at / self.wide - 0.45).abs() * 1.6).min(1.0); peaks.push((at, 32.0 + 36.0 * mid + rand(f, 42.0) * 16.0, 0.92 + rand(f, 43.0) * 0.3, (rand(f, 44.0) - 0.4) * 0.6)) } peaks.sort_by(|a, b| b.1.total_cmp(&a.1)) }
        for x in 0..self.w {
            let q = self.from(x); let real = (x as f32 + 0.5) / u;
            let mut column = |top: f32, end: f32, k: u8, f: &dyn Fn(f32, f32) -> (u8, f32)| { let mut y = (top * u).round().max(0.0) as usize; while (y as f32) < end * u && y < self.h { let v = (y as f32 + 0.5) / u; let (kk, s) = f(v, v - top); let i = y * self.w + x; self.kind[i] = if kk > 0 { kk } else { k }; self.shade[i] = s; y += 1 } };
            if hills {
                // high mountains with snow, the ones in the back first. Every mountain has a bright side and a dark one, and the ridge between them winds down
                for &(at, high, slope, lean) in &peaks {
                    let d = real - at; let top = SEA - high + d.abs() * slope + (tex(n, real * 7.0 + high, 31.0) - 0.5) * 7.0 * (d.abs() / 12.0).min(1.0); if top >= SEA { continue } let peak = SEA - high; let snow = 66.0 + 13.0 * tex(n, real * 11.0 + high * 3.0, 11.0); let far = 1.0 - (high - 34.0) / 60.0;
                    column(top, SEA, FAR, &|y, _| { let low = y - peak; let ridge = d - lean * low - (tex(n, low * 5.0 + high, 77.0) - 0.5) * (4.0 + low * 0.35); let s = if ridge < 0.0 { 1.0 } else { 0.0 }; let rough = tex(n, real * 5.0 + low * 3.0, y * 4.0); if y < snow + low * 0.12 * s { (SNOW, 0.3 + s * 0.8) } else { (FAR, 0.3 + s * 0.62 + rough * 0.5 - far * 0.12) } });
                }
                let low = SEA - 9.0 - 15.0 * step(110.0, 0.0, q) - 13.0 * step(140.0, 216.0, q) - 5.0 * tex(n, real * 3.0, 90.0); let tip = ((real * 0.42).fract() - 0.5).abs() * 9.0 + tex(n, real * 31.0, 9.0) * 5.0;
                column(low + tip, SEA + 1.0, PINE, &|y, _| (PINE, tex(n, real * 11.0, y * 9.0)));
                let shore = SHORE - 13.0 * (1.0 - step(40.0, 98.0, q + tex(n, real * 7.0, 3.0) * 12.0)); if q < 100.0 { column(shore, SHORE, ROCK, &|y, d| (if d < 3.0 { GRASS } else { ROCK }, if d < 1.5 { 1.5 } else { tex(n, real * 8.0 + y, y * 1.6) })) }
            } else if city {
                let far = SEA - 8.0 - 9.0 * tex(n, real * 1.7, 44.0); column(far, SEA, FAR, &|y, _| (FAR, 0.8 + tex(n, real * 4.0, y * 3.0) * 0.5));
            } else {
                let far = SEA - 23.0 * step(100.0, 134.0, q) * (1.0 - step(136.0, 172.0, q)) * (0.6 + tex(n, real * 1.5, 40.0)) - 6.0 * tex(n, real * 5.0, 90.0) * step(96.0, 116.0, q) * (1.0 - step(150.0, 170.0, q)); column(far, SEA, FAR, &|y, d| (FAR, 0.85 + tex(n, real * 3.0 + y * 2.0, y * 3.0) * 1.1 - d * 0.008));
                let near = SEA + 1.0 - 9.0 * step(196.0, 222.0, q) * (0.6 + tex(n, real * 9.0, 10.0)); column(near, SEA + 1.0, NEAR, &|y, _| (NEAR, 0.35 + tex(n, real * 6.0, y * 8.0) * 0.7));
                let top = SHORE - 38.0 * (1.0 - step(58.0, 94.0, q + tex(n, real * 7.0, 3.0) * 12.0)) - 5.0 * tex(n, real * 3.0, 200.0); let grass = 3.0 + tex(n, real * 9.0, 5.0) * 6.0;
                if q < 95.0 { column(top, SHORE, ROCK, &|y, d| (if d < grass { GRASS } else { ROCK }, if d < 1.5 { 1.5 } else { tex(n, real * 8.0 + y, y * 1.6) })) }
            }
        }
        if city { self.city() } else if hills { self.cabin() } else { self.lighthouse() }
        // the meadow in front, with grass that moves in the wind
        for x in 0..self.w { let (q, real) = (self.from(x), x as f32 / u); let top = PANEL - 9.0 - 13.0 * step(120.0, W, q) - 6.0 * (1.0 - step(0.0, 60.0, q)) + tex(n, real * 2.0, 77.0) * 8.0; for y in (top * u) as i32..self.h as i32 { self.put(x as i32, y, FRONT, 0.0) } }
        if !city && !hills {
            // an old fence
            for (x, h) in [(150.0, 21.0), (171.0, 25.0), (194.0, 27.0)] { self.block(x, PANEL - 14.0 - h, 3.0, h + 6.0, true, FRONT, |_| 0.0) }
            for (a, b, y0, y1) in [(151.0, 172.0, 166.0, 163.0), (172.0, 195.0, 163.0, 160.0), (195.0, W, 160.0, 161.0)] { let (from, to) = (((a + self.wide - W) * u) as i32, ((b + self.wide - W) * u) as i32); for x in from..to { let t = (x - from) as f32 / (to - from) as f32; self.put(x, ((lerp(y0, y1, t) + (t * std::f32::consts::PI).sin() * 5.0) * u) as i32, FRONT, 0.0) } }
        }
        if hills {
            // tall firs at both sides
            for (x, h, right) in [(5.0, 100.0, false), (21.0, 66.0, false), (208.0, 104.0, true), (190.0, 74.0, true), (176.0, 50.0, true)] { let foot = PANEL + 4.0; for j in 0..h as i32 { let t = j as f32 / h; let r = (t * 0.17 * h * (0.55 + 0.45 * ((j % 9) as f32 / 9.0))).max(0.4); self.block(x - r, foot - h + j as f32, r * 2.0, 1.0, right, FRONT, |_| 0.0) } }
        }
        let k = (self.wide / W * 120.0) as usize; let wide = self.wide;
        self.blades = (0..k).map(|i| { let i = i as f64; let x = rand(i, 1.0) * wide; let q = self.like(x); let e = step(125.0, W, q).max(1.0 - step(0.0, 55.0, q)); [x, PANEL - 2.0 - 13.0 * step(120.0, W, q) - 6.0 * (1.0 - step(0.0, 60.0, q)), 6.0 + rand(i, 2.0) * (8.0 + 15.0 * e), (rand(i, 3.0) - 0.5) * 7.0] }).collect();
        let k = (self.wide / W * 95.0) as usize; self.stars = (0..k).map(|i| { let i = i as f64; ((rand(i, 11.0) * self.w as f32) as usize, (rand(i, 12.0).powf(1.4) * 104.0 * u) as usize, rand(i, 13.0) * std::f32::consts::TAU, rand(i, 14.0) > 0.92) }).collect();
        let k = (self.wide / W * 130.0) as usize; self.drops = (0..k).map(|i| { let i = i as f64; [rand(i, 21.0), rand(i, 22.0), 0.75 + rand(i, 23.0) * 0.6] }).collect();
    }
    fn lighthouse(&mut self) {
        let x = 32.0; let foot = 88.0;
        for y in 48..91 { let r = lerp(3.2, 5.4, (y as f32 - 48.0) / 42.0).round(); let band = (y - 48) / 9 % 2 == 1; self.block(x - r, y as f32, r * 2.0 + 1.0, 1.0, false, if band { DARK } else { WALL }, |t| t * 2.0 - 1.0) } let _ = foot;
        let z = |_: f32| 0.0; self.block(27.0, 46.0, 11.0, 2.0, false, DARK, z); self.block(29.0, 40.0, 7.0, 6.0, false, LAMP, z); self.block(29.0, 40.0, 1.0, 6.0, false, DARK, z); self.block(35.0, 40.0, 1.0, 6.0, false, DARK, z); for j in 0..4 { let j = j as f32; self.block(28.0 + j, 39.0 - j, 9.0 - 2.0 * j, 1.0, false, DARK, z) } self.block(x, 34.0, 1.0, 2.0, false, DARK, z);
        self.block(x, 60.0, 1.0, 3.0, false, WINDOW, z); self.block(x, 78.0, 1.0, 3.0, false, WINDOW, z);
        self.house(43.0, 81.0)
    }
    /// The keeper's house, or a cabin.
    fn house(&mut self, x: f32, y: f32) {
        let z = |_: f32| 0.0; self.block(x, y, 18.0, 10.0, false, WALL, |t| t - 0.2); for j in 0..6 { let j = j as f32; self.block(x - 1.0 + j, y - 1.0 - j, 20.0 - 2.0 * j, 1.0, false, DARK, z) } self.block(x + 12.0, y - 9.0, 2.0, 5.0, false, DARK, z);
        self.block(x + 3.0, y + 3.0, 3.0, 3.0, false, WINDOW, z); self.block(x + 12.0, y + 3.0, 3.0, 3.0, false, WINDOW, z); self.block(x + 8.0, y + 4.0, 2.0, 6.0, false, DARK, z)
    }
    /// A wooden cabin at the lake, with snow on its roof.
    fn cabin(&mut self) {
        let (x, y) = (46.0, 107.0); let z = |_: f32| 0.0; self.block(x, y, 18.0, 9.0, false, DARK, z); for j in 0..6 { let j = j as f32; self.block(x - 2.0 + j * 1.6, y - 1.0 - j, 22.0 - 3.2 * j, 1.0, false, SNOW, move |t| if t < 0.55 { 1.1 } else { 0.55 }) }
        self.block(x + 13.0, y - 9.0, 2.0, 5.0, false, DARK, z); self.block(x + 13.0, y - 10.0, 2.0, 1.0, false, SNOW, |_| 1.0); self.block(x + 2.0, y + 2.0, 4.0, 4.0, false, WINDOW, z); self.block(x + 12.0, y + 2.0, 4.0, 4.0, false, WINDOW, z)
    }
    fn city(&mut self) {
        // houses from the back to the front, with windows that go on one by one in the evening
        let k = (self.wide / W * 30.0) as i32; let wide = self.wide;
        for i in 0..k {
            let f = i as f64; let back = i < k * 2 / 3; let w = (9.0 + rand(f, 5.0) * 13.0).round(); let x = (rand(f, 6.0) * 1.08 - 0.04) * wide - w / 2.0; let mid = 1.0 - ((x + w / 2.0) / wide - 0.36).abs() * 1.7; let h = (16.0 + rand(f, 7.0) * 20.0 + if back { 40.0 * mid.max(0.0) * (0.5 + rand(f, 8.0)) } else { 0.0 }).round(); let y = SEA - h;
            let (tone, k) = (if back { 0.25 } else { 0.0 } + rand(f, 9.0) * 0.3, W - wide); self.block(x, y, w, h + 1.0, false, HOUSE, |t| tone + (t - 0.5) * 0.35); let _ = k;
            if h > 46.0 { self.block(x + w * 0.3, y - 4.0, w * 0.4, 4.0, false, HOUSE, |_| tone); self.block(x + w * 0.5, y - 13.0, 1.0, 9.0, false, HOUSE, |_| 0.0); self.block(x + w * 0.5, y - 14.0, 1.0, 1.0, false, LAMP, |_| 1.0) } else if rand(f, 10.0) > 0.6 { self.block(x + 2.0, y - 3.0, 4.0, 3.0, false, HOUSE, |_| tone) }
            let (mut j, mut c) = (y + 3.0, 0); while j < SEA - 3.0 { let mut i = x + 2.0; while i < x + w - 2.0 { let s = rand((c * 7 + 3) as f64 + f * 31.0, 4.0); self.block(i, j, 1.6, 2.0, false, PANE, |_| s); i += 3.4; c += 1 } j += 4.2 }
        }
        let u = self.u; for x in 0..self.w { for y in ((SEA - 1.5) * u) as i32..((SEA + 1.5) * u) as i32 { self.put(x as i32, y, HOUSE, 0.05) } }
    }

    /// Paints it. `s`: 15 numbers for the colors (dark to bright, and the page), then light, glow, clouds, gloom, fog, rain, snow, storm, the sun's place, and whether it's the sun or the moon.
    pub fn paint(&mut self, s: &[f32], time: f32) -> &Pixmap {
        let at = |i: usize| s.get(i).copied().unwrap_or(0.0); let (light, glow, cover, gloom, fog, rain, snow, storm, sx, sy, sun) = (at(15), at(16), at(17), at(18), at(19), at(20), at(21), at(22), at(23) / W * self.wide, at(24), at(25) > 0.5);
        let n = noise(); let (w, h, u) = (self.w, self.h, self.u); let v = 1.0 / u; let t = time; let night = 1.0 - light; let seen = (1.15 - gloom * 1.3 - fog * 0.3).clamp(0.0, 1.0); let big = if sun { 12.5 } else { 11.0 }; let bay = self.place != "city" && self.place != "mountains";
        let (top, low, drift) = (lerp(0.35, 0.95, light) - gloom * 0.25 + fog * 0.25, lerp(1.05, 2.1, light) - gloom * 0.3 + fog * 0.1, t * (1.1 + storm * 5.0));
        let bolt = t % 7.3; let flash = if storm > 0.5 && (bolt < 0.1 || bolt > 0.2 && bolt < 0.27) { 0.9 } else { 0.0 }; let beam = if bay { night * (1.0 - glow * 0.6) + gloom * 0.3 + fog * 0.3 } else { 0.0 }; let turn = t * 0.55; let (ts, tc) = turn.sin_cos();
        // how far light reaches: worked out once for every distance
        let near = 1.0 / lerp(22.0, 34.0, light); let shine: Vec<f32> = (0..1400).map(|i| { let d = i as f32 * 0.5; seen * (lerp(0.75, 1.15, light) * (-d * near).exp() + glow * 0.75 * (-d / 60.0).exp()) }).collect();
        let disc = step(0.15, 0.4, seen); let limit = lerp(0.68, 0.3, cover); let sea = ((SEA * u).round() as usize).min(h); let l = &mut self.light;
        for y in 0..sea {
            let yd = (y as f32 + 0.5) * v; let p = yd / SEA; let b = lerp(top, low, p.powf(1.35)) + flash; let high = lerp(0.35, 1.0, step(8.0, 60.0, yd)); let yy = yd * 2.3 + 60.0; let (r1, r2, r3) = (row(n, yy), row(n, yy * 2.0), row(n, yy + 9.0)); let dy = (yd - sy) * 1.05; let line = &mut l[y * w..(y + 1) * w];
            for (x, o) in line.iter_mut().enumerate() {
                let xd = (x as f32 + 0.5) * v; let dx = xd - sx; let d = (dx * dx + dy * dy).sqrt(); let mut q = b + shine[((d * 2.0) as usize).min(1399)];
                if d < big { let face = if sun || !(tex(n, dx * 5.0 + 1280.0, dy * 5.0 + 1280.0) > 0.56 && d < big - 1.0) { 3.0 } else { 2.05 }; q = lerp(q, face, disc) }
                let cx = xd * 0.85 + drift + yd * 0.1; let m = soft(r1, cx) * 0.74 + soft(r2, xd * 2.6 + drift * 1.4) * 0.26; let c = m - limit;
                if c > 0.02 { let c = step(0.02, 0.11, c) * high; let lit = soft(r3, cx) - m; let bright = lerp(lerp(1.25, 2.75, light) + lit * 5.0, 0.95 + p * 0.9 + lit * 4.0, gloom); q = lerp(q, bright, c * lerp(0.92, 0.8, fog)) }
                *o = q
            }
        }
        // the light of the lighthouse goes around
        if beam > 0.05 { let (cx, cy) = (32.5, 43.0); for y in 0..sea { let wd = (y as f32 + 0.5) * v - cy; for x in 0..w { let ud = (x as f32 + 0.5) * v - cx; if ud * tc <= 0.0 { continue } let r = (ud * ud + wd * wd).sqrt(); if r <= 4.0 { continue } let wide = 2.5 + r * 0.1 * tc.abs(); let off = (wd + ud * 0.1 * ts).abs(); if off < wide { l[y * w + x] += beam * tc.abs() * (1.0 - off / wide) * 1.25 * (-r / 150.0).exp() } } } }
        if night > 0.4 { for (x, y, p, large) in &self.stars { let a = (night - 0.4) * 1.7 * (1.0 - cover * 1.05) * (0.62 + 0.5 * (t * 1.7 + p).sin()); let (x, y) = (*x, *y); if a > 0.32 && x < w && y + 1 < sea && (x as f32 * v - sx).hypot(y as f32 * v - sy) > 17.0 { let i = y * w + x; l[i] = if a > 0.6 { 3.0 } else { 2.0 }; if *large && a > 0.75 && x > 0 && x < w - 1 && y > 0 { let q = l[i].max(1.9) - 0.4; for k in [i - 1, i + 1, i + w, i - w] { l[k] = q } } } } }
        // the land
        let amb = lerp(0.42, 1.0, light) * (1.0 - gloom * 0.22); let facing = ((sx - 32.0) / 70.0).clamp(-1.0, 1.0); let on = night + gloom; let blink = (t * 0.8).fract() < 0.5;
        let land = |k: u8, s: f32| -> f32 { match k {
            FAR => lerp(s * lerp(0.85, 1.25, light), 1.75, fog * 0.8 + rain * 0.3), NEAR => lerp(s * amb, 1.5, fog * 0.45 + rain * 0.12), ROCK => (0.35 + s * 2.1) * amb + glow * s * 0.8, GRASS => (0.15 + s * 0.55) * amb + if s == 1.5 { 0.8 * light } else { 0.0 },
            WALL => (2.65 + s * facing * 0.75) * lerp(0.55, 1.0, amb) - 0.3 * gloom, DARK => 0.25 + 0.35 * light, WINDOW => if on > 0.55 { 3.0 } else { 0.3 }, LAMP => if s > 0.5 { if night > 0.4 && blink { 3.0 } else { 0.6 } } else if beam > 0.25 { 3.0 } else { 2.0 * light + 0.4 },
            SNOW => lerp((1.0 + s * 1.9) * lerp(0.62, 1.0, amb), 1.9, fog * 0.7), HOUSE => lerp((0.22 + s * 0.8) * amb + 0.85 * light - glow * 0.75, 1.6, fog * 0.55 + rain * 0.15), PANE => if on > 0.35 + s * 1.05 { 3.0 } else { lerp(0.3, 1.9, light) * (1.0 - fog * 0.3) }, PINE => lerp((0.12 + s * 0.6) * amb, 1.4, fog * 0.5 + rain * 0.12), _ => 0.0 } };
        let water = ((SHORE * u).round() as usize).min(h); for i in 0..water * w { let k = self.kind[i]; if k > 0 && k != FRONT { l[i] = land(k, self.shade[i]) + if k < 5 { flash * 0.5 } else { 0.0 } } }
        // the water, with everything that stands at it upside down in it
        let end = ((PANEL * u).round() as usize).min(h); let mirror = if bay { SHORE } else { SEA + 0.5 }; let twinkle = (t * 5.0) as i32;
        for y in sea..end {
            let yd = (y as f32 + 0.5) * v; let d = yd - SEA; let near = d / (PANEL - SEA); let (r1, r2) = (row(n, yd * 7.0 + (t * 2.2).floor()), row(n, yd * 5.0 + 40.0)); let base = lerp(low - 0.12, top + 0.1, near.powf(0.7)) - near * 0.2 + flash * 0.5 + fog * 0.35 * (1.0 - near); let my = ((2.0 * mirror - yd) * u) as i32; let far = 4.0 + d * 0.32; let k1 = lerp(1.8, 0.8, near);
            for x in 0..w {
                let i = y * w + x; if y < water && self.kind[i] > 0 && self.kind[i] != FRONT { continue }
                let xd = (x as f32 + 0.5) * v; let a = soft(r1, xd * k1 + t * 5.0); let wv = a + soft(r2, xd * 1.1 - t * 3.4 + 90.0) - 1.0; let mut q = base + wv * (1.7 + storm * 1.2);
                if my > 0 && (!bay || xd < 104.0) { let mx = ((xd + wv * (3.0 + d * 0.16)) * u) as i32; let k = my as usize * w + mx.clamp(0, w as i32 - 1) as usize; let c = self.kind[k]; if c > 0 && c != FRONT { q = lerp(q, land(c, self.shade[k]) * 0.78 + 0.1, 0.8 - near * 0.3) } }
                let off = (xd - sx).abs() / far; let spark = seen * if sun { 1.0 } else { 0.9 } * (1.25 - off * 0.85).clamp(0.0, 1.0);
                if spark > 0.1 { let (cx, cy) = ((xd * 0.25) as i32, yd as i32); if a * 0.6 + hash(cx, cy * 3 + twinkle + (hash(cx / 2, cy) * 9.0) as i32) * 0.55 > 1.02 - spark * 0.62 { q = 3.0 } }
                l[i] = q
            }
        }
        let set = |l: &mut [f32], x: f32, y: f32, q: f32| { let (x, y) = ((x * u).round() as i32, (y * u).round() as i32); if x >= 0 && y >= 0 && (x as usize) < w && (y as usize) < h { l[y as usize * w + x as usize] = q } };
        // a small sailing boat
        if bay {
            let (bx, by) = (128.0 / W * self.wide + (t * 0.05).sin() * 14.0, SEA + 17.0 + (t * 1.3).sin() * 0.8); let stp = v.min(1.0); let sail = lerp(0.65, 1.0, light);
            let mut rows = |from: f32, to: f32, f: &dyn Fn(f32) -> Option<(f32, f32, f32)>| { let mut j = from; while j < to { if let Some((a, b, q)) = f(j) { let mut k = a; while k <= b { set(l, bx + k, by + j, q); k += stp } } j += stp } };
            rows(5.0, 17.0, &|j| ((j as i32) % 2 == 1).then_some((-4.0 + (t * 2.0 + j).sin(), 5.0 - j / 4.0 + (t * 2.0 + j).sin(), 2.3 * amb))); rows(0.0, 4.0, &|j| Some((-9.0 + j, 9.0 - j * 1.6, if j < 1.0 { 2.4 * amb } else { 0.15 })));
            rows(-19.0, 0.0, &|_| Some((0.0, 0.0, 0.2))); rows(-20.0, -1.0, &|j| { let j = -j - 1.0; let e = (20.0 - j) * 0.5; (e > 1.0).then_some((2.0, e, 2.9 * sail)) }); rows(-15.0, -1.0, &|j| { let j = -j - 1.0; let e = (15.0 - j) * 0.42; (e > 1.0).then_some((-e, -2.0, 2.2 * sail)) });
        }
        // birds by day
        if light > 0.4 && rain < 0.3 && snow < 0.3 { for k in 0..4 { let f = k as f32; let x = (t * 5.0 + f * 23.0 + 60.0) % (self.wide + 40.0) - 20.0; let y = 62.0 + f * 7.0 + (t * 0.7 + f * 2.0).sin() * 6.0 - if self.place == "city" { 26.0 } else { 0.0 }; let up = if (t * 7.0 + f * 2.0).sin() > 0.0 { 1.0 } else { -1.0 }; for i in -3..=3i32 { let q = match i.abs() { 2 => up, 3 => up * 0.4, _ => 0.0 }; set(l, x + i as f32, y - q, 0.2) } } }
        if rain > 0.1 { let most = rain * 105.0 * self.wide / W; for (k, [a, b, s]) in self.drops.iter().enumerate() { if k as f32 > most { break } let p = (b + t * s * 1.7) % 1.0; let y = p * (PANEL + 20.0) - 12.0; let x = (a * (self.wide + 60.0) - p * 34.0).rem_euclid(self.wide); for j in 0..7 { let j = j as f32; if y + j < PANEL - 4.0 { set(l, x - j * 0.33, y + j, 2.75) } }
            if k % 3 == 0 { let q = t * 1.4 + a * 7.0; let (g, q) = (q.floor() as f64, q.fract()); let (cx, cy, r) = (rand(k as f64, g) * self.wide, SEA + 8.0 + rand(k as f64 + 9.0, g) * 58.0, 1.0 + q * 6.0); for z in 0..22 { let (s, c) = (z as f32 / 22.0 * std::f32::consts::TAU).sin_cos(); if cy + s * r * 0.32 > SEA { set(l, cx + c * r, cy + s * r * 0.32, 2.2) } } } } }
        if snow > 0.1 { for [a, b, s] in &self.drops { let p = (b + t * s * 0.13) % 1.0; let y = p * PANEL; let x = (a * self.wide + (t * 0.9 + a * 20.0).sin() * 7.0).rem_euclid(self.wide); set(l, x, y, 3.0); if *s > 1.1 { set(l, x + v, y, 3.0); set(l, x, y + v, 3.0) } } }
        // what's in front of everything, and the grass in the wind
        for i in ((PANEL - 100.0).max(0.0) * u) as usize * w..w * h { if self.kind[i] == FRONT { l[i] = 0.0 } } for i in end * w..w * h { l[i] = 0.0 }
        let wind = 0.25 + storm * 0.7 + rain * 0.3; let stp = v.min(1.0); for [x, y, h, lean] in &self.blades { let push = lean + (t * 1.6 + x * 0.07).sin() * 5.0 * wind; let mut j = 0.0; while j < *h { let q = j / h; set(l, x + push * q * q, y - j, 0.0); if q < 0.35 { set(l, x + push * q * q + v, y - j, 0.0) } j += stp } }
        // four colors
        let c: [[u8; 4]; 4] = std::array::from_fn(|k| [at(k * 3).clamp(0.0, 255.0) as u8, at(k * 3 + 1).clamp(0.0, 255.0) as u8, at(k * 3 + 2).clamp(0.0, 255.0) as u8, 255]);
        for (y, (o, l)) in self.out.data_mut().chunks_exact_mut(w * 4).zip(l.chunks_exact(w)).enumerate() { let b: [f32; 4] = std::array::from_fn(|x| dot(x, y)); for (x, (o, q)) in o.chunks_exact_mut(4).zip(l).enumerate() { o.copy_from_slice(&c[((q + b[x & 3]) as i32).clamp(0, 3) as usize]) } }
        &self.out
    }
}
