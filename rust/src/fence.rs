//! The file panels ("fences"): which file goes where, and how a panel looks and reacts.
use crate::{cfg::Cfg, code::unescape, gfx::*};
use std::{cmp::Ordering, collections::{HashMap, HashSet}, fs, path::{Path, PathBuf}, rc::Rc, time::SystemTime};
use tiny_skia::Pixmap;

pub const RECYCLE: &str = "::RecycleBin";
#[derive(Clone, Debug)]
pub struct Item { pub path: String, pub name: String, pub ext: String, pub dir: bool, pub modified: SystemTime, pub size: u64 }
impl Item {
    pub fn new(path: &str, dir: bool) -> Item {
        if path == RECYCLE { return Item { path: path.into(), name: "Recycle Bin".into(), ext: String::new(), dir: true, modified: SystemTime::UNIX_EPOCH, size: 0 } }
        let p = Path::new(path);
        let ext = if dir { String::new() } else { p.extension().map(|e| format!(".{}", e.to_string_lossy().to_lowercase())).unwrap_or_default() };
        let name = if matches!(ext.as_str(), ".lnk" | ".url" | ".appref-ms") { p.file_stem() } else { p.file_name() }.unwrap_or_default().to_string_lossy().into_owned();
        Item { path: path.into(), name, ext, dir, modified: SystemTime::UNIX_EPOCH, size: 0 }
    }
    pub fn file_name(&self) -> String { Path::new(&self.path).file_name().map(|n| n.to_string_lossy().into_owned()).unwrap_or_default() }
}

pub const CATEGORIES: [(&str, &str, &str); 7] = [
    ("apps", "Apps & Shortcuts", " .lnk .url .exe .appref-ms .msi .bat .cmd "), ("folders", "Folders", ""),
    ("docs", "Documents", " .pdf .doc .docx .txt .rtf .odt .md .xls .xlsx .csv .ppt .pptx .odp .ods .epub .one .html .htm "), ("images", "Images", " .png .jpg .jpeg .gif .bmp .webp .svg .ico .heic .tif .tiff .psd .avif "),
    ("media", "Music & Video", " .mp3 .wav .flac .m4a .ogg .aac .mp4 .mkv .avi .mov .wmv .webm "), ("archives", "Archives", " .zip .rar .7z .tar .gz .iso .cab .xz "), ("other", "Other files", ""),
];
pub fn category(i: &Item) -> &'static str {
    if i.dir { return "folders" }
    let e = format!(" {} ", i.ext);
    CATEGORIES.iter().find(|c| !i.ext.is_empty() && c.2.contains(&e)).map_or("other", |c| c.0)
}
/// "*.pdf", "photo-??.jpg", or just a part of the name.
pub fn matches(pattern: &str, name: &str) -> bool {
    let (p, n) = (pattern.trim().to_lowercase(), name.to_lowercase());
    if p.is_empty() || n.is_empty() { return false }
    if !p.contains(['*', '?']) { return n.contains(&p) }
    let (p, n): (Vec<char>, Vec<char>) = (p.chars().collect(), n.chars().collect());
    let (mut i, mut j, mut star) = (0, 0, None);
    while j < n.len() {
        if i < p.len() && p[i] == '*' { star = Some((i, j)); i += 1 } else if i < p.len() && (p[i] == '?' || p[i] == n[j]) { i += 1; j += 1 } else if let Some((a, b)) = star { i = a + 1; j = b + 1; star = Some((a, b + 1)) } else { return false }
    }
    p[i..].iter().all(|c| *c == '*')
}
/// What's in a folder, without hidden and system files.
pub fn list(folder: &Path) -> Vec<Item> {
    let Ok(d) = fs::read_dir(folder) else { return vec![] };
    d.flatten().filter_map(|e| {
        let m = e.metadata().ok()?;
        #[cfg(windows)] { use std::os::windows::fs::MetadataExt; if m.file_attributes() & 6 != 0 { return None } }
        let n = e.file_name().to_string_lossy().to_lowercase();
        if n == "desktop.ini" || cfg!(not(windows)) && n.starts_with('.') { return None }
        Some(Item { modified: m.modified().unwrap_or(SystemTime::UNIX_EPOCH), size: m.len(), ..Item::new(&e.path().to_string_lossy(), m.is_dir()) })
    }).collect()
}
pub fn same(a: &str, b: &str) -> bool { a.trim_end_matches(['\\', '/']).eq_ignore_ascii_case(b.trim_end_matches(['\\', '/'])) || a.to_lowercase() == b.to_lowercase() }

/// One panel's contents: its id, its name and its files.
pub struct Group { pub id: String, pub caption: String, pub kind: Kind, pub items: Vec<Item> }
#[derive(Clone, PartialEq, Debug)]
pub enum Kind { Category, Custom, Folder(String) }

pub fn pins(c: &Cfg) -> Vec<(String, String)> { c.all("pin.").iter().filter_map(|(_, v)| v.split_once('|').map(|(f, p)| (unescape(p), f.to_string()))).collect() }
/// (pattern, panel) of every rule.
pub fn rules(c: &Cfg) -> Vec<(String, String)> { c.all("rule.").iter().filter_map(|(_, v)| v.split_once('|').map(|(f, p)| (unescape(p), f.to_string()))).collect() }
/// Sorts everything on the desktop into panels: first what you put somewhere yourself, then your rules, then by type.
pub fn organize(c: &Cfg, desktops: &[PathBuf], recycle: bool) -> Vec<Group> {
    let pins: HashMap<String, String> = pins(c).into_iter().map(|(p, f)| (p.to_lowercase(), f)).collect();
    let rules = rules(c);
    let custom: Vec<String> = c.all("custom.").into_iter().map(|(_, v)| v.trim().to_string()).filter(|v| !v.is_empty()).collect();
    let title = |id: &str, def: &str| { let t = c.text(&format!("title.{id}")); if t.is_empty() { def.to_string() } else { t } };
    let mut g: Vec<Group> = CATEGORIES.iter().filter(|k| c.on(&format!("cat.{}", k.0), true)).map(|k| Group { id: format!("cat.{}", k.0), caption: title(&format!("cat.{}", k.0), k.1), kind: Kind::Category, items: vec![] }).collect();
    g.extend(custom.iter().map(|id| Group { id: id.clone(), caption: title(id, "My panel"), kind: Kind::Custom, items: vec![] }));
    let mut all: Vec<Item> = desktops.iter().flat_map(|d| list(d)).collect();
    if recycle { all.push(Item::new(RECYCLE, true)) }
    let mut seen = HashSet::new();
    for i in all {
        if !seen.insert(i.path.to_lowercase()) { continue }
        let there = |id: &str| g.iter().position(|x| x.id == id);
        let at = pins.get(&i.path.to_lowercase()).and_then(|f| there(f)).or_else(|| rules.iter().filter(|r| matches(&r.0, &i.file_name())).find_map(|r| there(&r.1))).or_else(|| there(&format!("cat.{}", category(&i)))).or_else(|| there("cat.other"));
        if let Some(k) = at { g[k].items.push(i) }
    }
    for (_, v) in c.all("folder.") {
        let p = unescape(&v);
        if p.is_empty() { continue }
        let id = format!("folder.{}", hash(&p));
        let name = Path::new(&p).file_name().map(|n| n.to_string_lossy().into_owned()).unwrap_or(p.clone());
        g.push(Group { caption: title(&id, &name), id, items: list(Path::new(&p)), kind: Kind::Folder(p) });
    }
    for x in &mut g { sort(&mut x.items, c.get(&format!("sort.{}", x.id)).unwrap_or("name").trim()) }
    g
}
pub fn hash(s: &str) -> String { format!("{:08x}", s.to_lowercase().encode_utf16().fold(2166136261u32, |h, c| (h ^ c as u32).wrapping_mul(16777619))) }
pub fn sort(l: &mut [Item], by: &str) {
    l.sort_by(|a, b| {
        let first = (b.path == RECYCLE).cmp(&(a.path == RECYCLE)).then(b.dir.cmp(&a.dir));
        first.then(match by { "date" => b.modified.cmp(&a.modified), "size" => b.size.cmp(&a.size), "type" => a.ext.cmp(&b.ext), _ => Ordering::Equal }).then_with(|| natural(&a.name, &b.name))
    })
}
/// "photo 2" comes before "photo 10".
fn natural(a: &str, b: &str) -> Ordering {
    let (a, b): (Vec<char>, Vec<char>) = (a.to_lowercase().chars().collect(), b.to_lowercase().chars().collect());
    let (mut i, mut j) = (0, 0);
    while i < a.len() && j < b.len() {
        if a[i].is_ascii_digit() && b[j].is_ascii_digit() {
            let run = |v: &[char], mut k: usize| { while k < v.len() && v[k] == '0' { k += 1 } let s = k; while k < v.len() && v[k].is_ascii_digit() { k += 1 } (s, k) };
            let ((s, e), (t, f)) = (run(&a, i), run(&b, j));
            let o = (e - s).cmp(&(f - t)).then_with(|| a[s..e].cmp(&b[t..f]));
            if o != Ordering::Equal { return o }
            i = e; j = f;
        } else { if a[i] != b[j] { return a[i].cmp(&b[j]) } i += 1; j += 1 }
    }
    (a.len() - i).cmp(&(b.len() - j))
}

/// How the panels look: the colors for dark or light, and the glass.
#[derive(Clone)]
pub struct Look { pub dark: bool, pub accent: Rgba, pub radius: f32, pub tint: f32, pub ends: [Rgba; 2], pub glow: Option<Rgba>, pub neon: bool, pub solid: bool, /** frosted, blur, clear or liquid */ pub glass: Glass }
#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Glass { Frosted, Clear, Liquid, LiquidSoft }
impl Look {
    pub fn from(c: &Cfg, dark: bool) -> Look {
        let t = crate::themes::now(c);
        let glass = match c.get("GlassStyle").unwrap_or("frosted").trim() { "clear" | "transparent" => Glass::Clear, "liquid" => if c.get("LiquidKind").is_some_and(|k| k.trim() == "regular") { Glass::LiquidSoft } else { Glass::Liquid }, _ => Glass::Frosted };
        Look { dark, accent: crate::ui::accent(c), radius: c.num("Radius", 16.0).clamp(0.0, 28.0) as f32, tint: c.num("Opacity", 30.0).clamp(5.0, 95.0) as f32 / 100.0, ends: t.colors(dark), glow: t.glow(), neon: t.neon(), solid: t.solid(), glass }
    }
    pub fn plain(dark: bool, accent: Rgba) -> Look { Look { dark, accent, radius: 14.0, tint: 0.3, ends: if dark { [[24.0, 27.0, 40.0, 1.0], [14.0, 16.0, 26.0, 1.0]] } else { [[255.0, 255.0, 255.0, 1.0], [240.0, 243.0, 250.0, 1.0]] }, glow: None, neon: false, solid: false, glass: Glass::Frosted } }
    pub fn text(&self) -> Rgba { if self.dark { [244.0, 246.0, 252.0, 0.94] } else { [18.0, 20.0, 28.0, 0.94] } }
    pub fn sub(&self) -> Rgba { if self.dark { [220.0, 226.0, 240.0, 0.62] } else { [40.0, 46.0, 60.0, 0.68] } }
}

pub enum Tile { File(usize), Stack { ext: String, n: usize, open: bool } }
pub struct Fence { pub id: String, pub caption: String, pub kind: Kind, pub items: Vec<Item>, pub tiles: Vec<Tile>, pub open: HashSet<String>, pub w: f32, pub h: f32, pub scroll: f32, pub hover: Option<usize>, pub hover_title: bool, pub rolled: bool, pub color: Option<Rgba>, pub zoom: f32, pub drop: bool, pub stacks: bool, /** opens only while the mouse is on it */ pub auto: bool, pub inside: bool }
pub const TITLE: f32 = 40.0;
const GAP: f32 = 10.0;
pub type Icons = HashMap<String, Option<Rc<Pixmap>>>;
#[derive(PartialEq, Debug)]
pub enum Hit { Title, Chevron, Tile(usize), Empty }

impl Fence {
    pub fn new(g: Group, c: &Cfg) -> Fence {
        let mut f = Fence { id: g.id, caption: String::new(), kind: g.kind.clone(), items: vec![], tiles: vec![], open: HashSet::new(), w: 372.0, h: 0.0, scroll: 0.0, hover: None, hover_title: false, rolled: false, color: None, zoom: 1.0, drop: false, auto: false, inside: false, stacks: true };
        f.update(Group { id: f.id.clone(), ..g }, c);
        f.h = f.natural();
        f
    }
    pub fn update(&mut self, g: Group, c: &Cfg) {
        self.caption = g.caption;
        self.items = g.items;
        self.kind = g.kind;
        self.auto = c.on(&format!("fauto.{}", self.id), false);
        self.rolled = if self.auto { !self.inside } else { c.on(&format!("col.{}", self.id), false) };
        self.color = c.get(&format!("fcolor.{}", self.id)).and_then(|v| hex(&format!("#{}", v.trim())));
        self.zoom = match c.get(&format!("ficon.{}", self.id)).map(str::trim) { Some("small") => 0.8, Some("large") => 1.3, _ => 1.0 };
        self.stacks = c.on("Stacks", true);
        self.tile();
    }
    /// Four or more files of the same type become one tile. Click it to open the stack.
    pub fn tile(&mut self) {
        let mut n: HashMap<&str, usize> = HashMap::new();
        let alone = |i: &Item| !self.stacks || matches!(self.kind, Kind::Folder(_)) || i.dir || i.ext.is_empty() || i.ext == ".lnk" || i.ext == ".url";
        for i in &self.items { if !alone(i) { *n.entry(&i.ext).or_default() += 1 } }
        let (mut out, mut done) = (vec![], HashSet::new());
        for (k, i) in self.items.iter().enumerate() {
            let many = if alone(i) { 0 } else { n[i.ext.as_str()] };
            if many < 4 { out.push(Tile::File(k)); continue }
            if !done.insert(i.ext.clone()) { continue }
            let open = self.open.contains(&i.ext);
            out.push(Tile::Stack { ext: i.ext.clone(), n: many, open });
            if open { out.extend(self.items.iter().enumerate().filter(|(_, q)| q.ext == i.ext).map(|(j, _)| Tile::File(j))) }
        }
        self.tiles = out;
        self.hover = None;
        self.clamp();
    }
    fn ts(&self) -> f32 { 84.0 * self.zoom }
    fn cols(&self) -> usize { (((self.w - 2.0 * GAP) / self.ts()) as usize).max(1) }
    fn rows(&self) -> usize { self.tiles.len().div_ceil(self.cols()) }
    pub fn natural(&self) -> f32 { TITLE + self.rows().clamp(1, 3) as f32 * self.ts() + GAP }
    pub fn height(&self) -> f32 { if self.rolled { TITLE } else { self.h.max(110.0) } }
    fn view(&self) -> f32 { self.h - TITLE - GAP / 2.0 }
    fn max_scroll(&self) -> f32 { (self.rows() as f32 * self.ts() - self.view()).max(0.0) }
    pub fn clamp(&mut self) { self.scroll = self.scroll.clamp(0.0, self.max_scroll()) }
    pub fn wheel(&mut self, by: f32) -> bool { let o = self.scroll; self.scroll += by; self.clamp(); o != self.scroll }
    fn place(&self, i: usize) -> (f32, f32) {
        let (n, t) = (self.cols(), self.ts());
        let left = GAP + (self.w - 2.0 * GAP - n as f32 * t) / 2.0;
        (left + (i % n) as f32 * t, TITLE + (i / n) as f32 * t - self.scroll)
    }
    pub fn hit(&self, x: f32, y: f32) -> Hit {
        if y < TITLE { return if x > self.w - 40.0 { Hit::Chevron } else { Hit::Title } }
        if self.rolled || y > self.h - GAP / 2.0 { return Hit::Empty }
        (0..self.tiles.len()).find(|i| { let (a, b) = self.place(*i); x >= a && y >= b && x < a + self.ts() && y < b + self.ts() }).map_or(Hit::Empty, Hit::Tile)
    }
    pub fn at(&self, i: usize) -> Option<&Item> { match self.tiles.get(i)? { Tile::File(k) => self.items.get(*k), _ => None } }

    /// The icons that should be loaded: everything in sight.
    pub fn wants(&self) -> Vec<String> {
        if self.rolled { return vec![] }
        (0..self.tiles.len()).filter(|i| { let y = self.place(*i).1; y + self.ts() > 0.0 && y < self.h + self.ts() }).flat_map(|i| match &self.tiles[i] { Tile::File(k) => vec![self.items[*k].path.clone()], Tile::Stack { ext, .. } => self.items.iter().filter(|q| q.ext == *ext).take(3).map(|q| q.path.clone()).collect() }).collect()
    }

    /// Draws the panel with its top left corner at 0,0 of the canvas. `glass` is the blurred wallpaper behind it, as big as the panel.
    pub fn draw(&self, c: &mut Canvas, l: &Look, glass: Option<&Pixmap>, icons: &Icons) {
        let (w, h, r) = (self.w, self.height(), l.radius);
        if let Some(g) = glass { c.image(g, 0.0, 0.0, w, h, r, false, 1.0) }
        let liquid = matches!(l.glass, Glass::Liquid | Glass::LiquidSoft);
        let a = if l.solid { 0.985 } else if glass.is_none() { 0.86 } else if liquid { l.tint * 0.55 + if l.dark { 0.04 } else { 0.12 } } else { l.tint + if l.dark { 0.1 } else { 0.3 } };
        let a = glass.map_or(a, |g| if l.solid { a } else { readable(g, l.dark, a) });
        c.rect(0.0, 0.0, w, h, r, &Brush::across(vec![alpha(l.ends[0], a * 0.85), alpha(l.ends[1], a)], 90.0, 0.0, 0.0, w, h));
        // a soft light in two corners, in the theme's own colors
        if let Some(g) = l.glow { let k = if l.dark { 0.17 } else { 0.12 }; c.rect(0.0, 0.0, w, h, r, &Brush::across(vec![alpha(l.accent, k), alpha(l.accent, 0.0), alpha(g, 0.0), alpha(g, k)], 45.0, 0.0, 0.0, w, h)) }
        if let Some(k) = self.color { c.rect(0.0, 0.0, w, h, r, &alpha(k, 0.3).into()) }
        if l.neon { c.frame(0.8, 0.8, w - 1.6, h - 1.6, r - 0.8, &Brush::across(vec![l.accent, l.glow.unwrap_or(l.accent)], 45.0, 0.0, 0.0, w, h), 1.6) }
        else if !liquid { let e = if l.solid { 0.4 } else { 1.0 }; c.frame(0.5, 0.5, w - 1.0, h - 1.0, r - 0.5, &Brush::across(vec![[255.0, 255.0, 255.0, e * if l.dark { 0.3 } else { 0.8 }], [255.0, 255.0, 255.0, e * if l.dark { 0.1 } else { 0.4 }]], 90.0, 0.0, 0.0, w, h), 1.0) }
        // the title
        let k: Brush = self.color.unwrap_or(l.accent).into();
        if self.kind == Kind::Custom { c.rect(14.0, 16.0, 8.0, 8.0, 0.0, &k) } else { c.circle(18.0, 20.0, 4.0, &k) }
        c.text(&self.caption, 30.0, 0.0, w - 100.0, TITLE, Put::new(13.5, Face::TextBold).middle(), &l.text().into());
        c.text(&self.items.len().to_string(), w - 70.0, 0.0, 34.0, TITLE, Put::new(12.0, Face::Text).right().middle(), &l.sub().into());
        let (cx, cy, d) = (w - 22.0, TITLE / 2.0, if self.rolled { 1.0 } else { -1.0 });
        if let Some(p) = crate::code::curve(&[(cx - 4.5, cy - 2.2 * d), (cx, cy + 2.2 * d), (cx + 4.5, cy - 2.2 * d)], false, false) { c.stroke(&p, &(if self.hover_title { l.text() } else { l.sub() }).into(), 1.6, false) }
        if !self.rolled {
            c.line((12.0, TITLE - 0.5), (w - 12.0, TITLE - 0.5), &alpha(l.text(), 0.12).into(), 1.0, false);
            // the tiles are drawn on their own picture, so scrolling never paints over the title
            let mut t = Canvas::new(w, self.view(), c.s);
            t.oy = -TITLE;
            for i in 0..self.tiles.len() { let (x, y) = self.place(i); if y + self.ts() > TITLE && y < h { self.draw_tile(&mut t, i, x, y, l, icons) } }
            if self.tiles.is_empty() { t.text("Drop files here", 0.0, TITLE, w, self.view(), Put::new(12.5, Face::Text).center().middle(), &l.sub().into()) }
            let m = self.max_scroll();
            if m > 0.0 { let (tr, all) = (self.view() - 20.0, self.view() + m); let th = (tr * self.view() / all).max(28.0); t.rect(w - 9.0, TITLE + 4.0 + (tr - th) * self.scroll / m, 4.0, th, 2.0, &alpha(l.text(), 0.3).into()) }
            let (x, y) = ((c.ox * c.s).round() as i32, ((c.oy + TITLE) * c.s).round() as i32);
            c.px.draw_pixmap(x, y, t.px.as_ref(), &tiny_skia::PixmapPaint::default(), tiny_skia::Transform::identity(), None);
        }
        if self.drop { c.frame(1.5, 1.5, w - 3.0, h - 3.0, r - 1.5, &l.accent.into(), 2.5) }
    }
    fn draw_tile(&self, c: &mut Canvas, i: usize, x: f32, y: f32, l: &Look, icons: &Icons) {
        let (t, z) = (self.ts(), self.zoom);
        if self.hover == Some(i) { c.rect(x + 2.0, y + 2.0, t - 4.0, t - 4.0, 10.0, &alpha(l.text(), 0.12).into()) }
        let (d, ix, iy) = (38.0 * z, x + (t - 38.0 * z) / 2.0, y + 9.0 * z);
        let name = match &self.tiles[i] {
            Tile::File(k) => { let it = &self.items[*k]; picture(c, it, ix, iy, d, icons); it.name.clone() }
            Tile::Stack { ext, n, open } => {
                let l3: Vec<&Item> = self.items.iter().filter(|q| q.ext == *ext).take(3).collect();
                for (k, it) in l3.iter().enumerate().rev() { let o = k as f32 * 4.0 * z; picture(c, it, ix + o - 3.0, iy + o * 0.5 - 2.0, d * 0.92, icons) }
                let s = n.to_string(); let bw = (text_width(&s, 11.0, Face::TextBold) + 10.0).max(18.0);
                c.rect(ix + d - bw * 0.4, iy - 7.0, bw, 18.0, 9.0, &l.accent.into()); c.text(&s, ix + d - bw * 0.4, iy - 7.0, bw, 18.0, Put::new(11.0, Face::TextBold).center().middle(), &WHITE.into());
                if *open { "Close".into() } else { format!("{n} {} files", ext.trim_start_matches('.').to_uppercase()) }
            }
        };
        // the invisible mark keeps ".docx" on the right side of a Hebrew or Arabic name, like Windows does
        c.text(&format!("\u{200E}{name}"), x + 3.0, y + 51.0 * z, t - 6.0, 30.0 * z, Put::new(11.5, Face::Text).center().wrap(), &l.text().into());
    }
}
/// A file's icon. Until Windows has given it: a plain sheet of paper or a folder.
pub fn picture(c: &mut Canvas, i: &Item, x: f32, y: f32, d: f32, icons: &Icons) {
    if let Some(Some(p)) = icons.get(&i.path) { c.image(p, x, y, d, d, 0.0, true, 1.0); return }
    if i.path == RECYCLE { c.rect(x + d * 0.2, y + d * 0.2, d * 0.6, d * 0.7, 4.0, &[196.0, 208.0, 226.0, 1.0].into()); c.rect(x + d * 0.12, y + d * 0.08, d * 0.76, d * 0.1, 2.0, &[160.0, 176.0, 200.0, 1.0].into()); return }
    if i.dir { c.rect(x + d * 0.04, y + d * 0.12, d * 0.42, d * 0.3, 3.0, &[240.0, 184.0, 60.0, 1.0].into()); c.rect(x + d * 0.04, y + d * 0.2, d * 0.92, d * 0.66, 4.0, &[255.0, 208.0, 96.0, 1.0].into()); return }
    let k: Rgba = match category(i) { "images" => [240.0, 98.0, 126.0, 1.0], "docs" => [242.0, 160.0, 62.0, 1.0], "media" => [160.0, 122.0, 250.0, 1.0], "archives" => [72.0, 184.0, 208.0, 1.0], "apps" => [96.0, 138.0, 250.0, 1.0], _ => [150.0, 158.0, 178.0, 1.0] };
    c.rect(x + d * 0.14, y, d * 0.72, d, 4.0, &k.into());
    let e: String = i.ext.trim_start_matches('.').to_uppercase().chars().take(4).collect();
    c.text(&e, x, y + d * 0.3, d, d * 0.4, Put::new(d * 0.24, Face::TextBold).center().middle(), &WHITE.into());
}
