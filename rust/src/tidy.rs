//! Two windows about tidying: where every file on the desktop will go, and old files that could move away. Nothing happens until you press the button.
use crate::{gfx::*, sheet::*};
use std::path::{Path, PathBuf};

#[derive(Clone, Default)]
pub struct Entry { pub path: String, pub name: String, /** the panel's id and name, or the kind of old file */ pub to: String, pub note: String, pub size: u64, pub on: bool }
#[derive(PartialEq, Clone, Copy)]
pub enum Kind { Organize, Cleanup }
/// The kinds of old files: id, title, what happens.
pub const OLD: [(&str, &str, &str); 4] = [("shots", "Old screenshots", "Older than 2 weeks. They go to Pictures › Old screenshots"), ("installers", "Old installers", "Downloaded over 2 weeks ago. They go to Downloads › Old installers"), ("desktop", "Desktop files you haven't opened in 2 months", "They go to a folder on your desktop: Old desktop files"), ("big", "Big old downloads", "Over 500 MB and a month old. They go to the Recycle Bin. Tick the ones you don't need")];
pub struct Places { pub desktop: PathBuf, pub downloads: PathBuf, pub pictures: PathBuf, pub more_shots: Vec<PathBuf> }
impl Places { pub fn target(&self, kind: &str) -> Option<PathBuf> { match kind { "shots" => Some(self.pictures.join("Old screenshots")), "installers" => Some(self.downloads.join("Old installers")), "desktop" => Some(self.desktop.join("Old desktop files")), _ => None } } }
/// Finds what could be tidied. Reads names and dates only, never inside subfolders.
pub fn scan(p: &Places, on: &dyn Fn(&str) -> bool) -> Vec<Entry> {
    let mut l: Vec<(std::time::SystemTime, Entry)> = vec![]; let now = std::time::SystemTime::now(); let ext = |n: &str| Path::new(n).extension().map(|e| e.to_string_lossy().to_lowercase()).unwrap_or_default(); let image = |n: &str| ["png", "jpg", "jpeg", "gif", "bmp", "webp"].contains(&ext(n).as_str());
    let shot = |n: &str| image(n) && ["screenshot", "screen shot", "capture", "snip"].iter().any(|s| n.to_lowercase().starts_with(s));
    let mut look = |dir: &Path, rule: &dyn Fn(&str, f64, f64, u64) -> Option<&'static str>| {
        let Ok(d) = std::fs::read_dir(dir) else { return };
        for f in d.flatten().take(20_000) {
            let Ok(m) = f.metadata() else { continue }; if !m.is_file() || hidden(&m) { continue } let name = f.file_name().to_string_lossy().into_owned(); let path = f.path().to_string_lossy().into_owned(); if name.eq_ignore_ascii_case("desktop.ini") || l.iter().any(|x| x.1.path == path) { continue }
            let days = |t: std::io::Result<std::time::SystemTime>| t.ok().and_then(|t| now.duration_since(t).ok()).map_or(0.0, |d| d.as_secs_f64() / 86400.0); let made = days(m.modified()); let used = made.min(days(m.accessed()));
            if let Some(k) = rule(&name, made, used, m.len()) { l.push((m.modified().unwrap_or(now), Entry { path, name, to: k.into(), note: age(made), size: m.len(), on: k != "big" })) }
        }
    };
    if on("CleanShots") { for d in std::iter::once(p.pictures.join("Screenshots")).chain(p.more_shots.iter().cloned()) { look(&d, &|n, d, _, _| (d > 14.0 && image(n)).then_some("shots")) } for d in [&p.desktop, &p.downloads] { look(d, &|n, d, _, _| (d > 14.0 && shot(n)).then_some("shots")) } }
    if on("CleanBig") { look(&p.downloads, &|_, d, _, s| (s > 500 << 20 && d > 30.0).then_some("big")) }
    if on("CleanInstallers") { look(&p.downloads, &|n, d, _, _| (d > 14.0 && ["exe", "msi", "msix", "msixbundle", "appx", "appxbundle"].contains(&ext(n).as_str())).then_some("installers")) }
    if on("CleanDesktop") { look(&p.desktop, &|n, _, u, _| (u > 60.0 && !["lnk", "url", "appref-ms"].contains(&ext(n).as_str())).then_some("desktop")) }
    l.sort_by_key(|x| x.0); l.into_iter().map(|x| x.1).collect()
}
#[cfg(windows)] fn hidden(m: &std::fs::Metadata) -> bool { use std::os::windows::fs::MetadataExt; m.file_attributes() & 6 != 0 }
#[cfg(not(windows))] fn hidden(_: &std::fs::Metadata) -> bool { false }
fn age(d: f64) -> String { if d >= 60.0 { crate::lang::f("{0} months old", (d / 30.0) as u32) } else if d >= 14.0 { crate::lang::f("{0} weeks old", (d / 7.0) as u32) } else { crate::lang::f("{0} days old", d as u32) } }
fn bytes(n: u64) -> String { let n = n as f64; if n >= 1073741824.0 { format!("{:.1} GB", n / 1073741824.0) } else if n >= 1048576.0 { format!("{:.0} MB", n / 1048576.0) } else { format!("{:.0} KB", (n / 1024.0).max(1.0)) } }
/// Moves the files. Gives back where each one was and is now, for Undo.
pub fn go(p: &Places, l: &[Entry], bin: &mut dyn FnMut(&[String]) -> bool) -> (usize, Vec<(String, String)>) {
    let (mut n, mut moved) = (0, vec![]);
    for e in l.iter().filter(|e| e.on) { let Some(t) = p.target(&e.to) else { continue }; if std::fs::create_dir_all(&t).is_err() { continue } let from = Path::new(&e.path); let (stem, ext) = (from.file_stem().unwrap_or_default().to_string_lossy().into_owned(), from.extension().map(|x| format!(".{}", x.to_string_lossy())).unwrap_or_default()); let mut to = t.join(&e.name); let mut i = 2; while to.exists() && i < 500 { to = t.join(format!("{stem} ({i}){ext}")); i += 1 } if !to.exists() && std::fs::rename(from, &to).is_ok() { n += 1; moved.push((e.path.clone(), to.to_string_lossy().into_owned())) } }
    let b: Vec<String> = l.iter().filter(|e| e.on && p.target(&e.to).is_none()).map(|e| e.path.clone()).collect(); if !b.is_empty() && bin(&b) { n += b.len() }
    (n, moved)
}
pub fn undo(l: &[(String, String)]) -> usize { l.iter().filter(|(a, b)| Path::new(b).exists() && !Path::new(a).exists() && std::fs::rename(b, a).is_ok()).count() }

pub struct Tidy { k: Kit, kind: Kind, pub list: Vec<Entry>, /** panels: id and name */ pub panels: Vec<(String, String)>, scroll: f32, tall: f32, h: f32, state: String, undo: bool, busy: bool }
impl Tidy {
    pub fn new(kind: Kind, list: Vec<Entry>, panels: Vec<(String, String)>, undo: bool, busy: bool) -> Tidy { Tidy { k: Kit::default(), kind, list, panels, scroll: 0.0, tall: 0.0, h: 0.0, state: String::new(), undo, busy } }
    pub fn fill(&mut self, l: Vec<Entry>) { self.list = l; self.busy = false }
    fn groups(&self) -> Vec<(String, String, String)> { if self.kind == Kind::Cleanup { OLD.iter().map(|o| (o.0.into(), o.1.into(), o.2.into())).collect() } else { self.panels.iter().map(|p| (p.0.clone(), p.1.clone(), String::new())).collect() } }
}
impl Sheet for Tidy {
    fn name(&self) -> String { if self.kind == Kind::Cleanup { "Tidy up old files" } else { "Organize the desktop" }.into() }
    fn size(&self) -> [f32; 4] { [720.0, 680.0, 560.0, 440.0] }
    fn cursor(&self) -> u8 { u8::from(self.k.hand()) }
    fn entries(&self) -> Vec<Entry> { self.list.clone() }
    fn tell(&mut self, k: &str, v: &str) { match k { "list" => { let j: serde_json::Value = serde_json::from_str(v).unwrap_or_default(); let s = |x: &serde_json::Value| x.as_str().unwrap_or("").to_string(); self.fill(j.as_array().map(|l| l.iter().map(|e| Entry { path: s(&e[0]), name: s(&e[1]), to: s(&e[2]), note: s(&e[3]), size: e[4].as_u64().unwrap_or(0), on: e[5] == true }).collect()).unwrap_or_default()) } "done" => { self.state = v.into(); self.list.retain(|e| !e.on); self.undo = true } "undone" => { self.state = v.into(); self.undo = false } "say" => self.state = v.into(), _ => {} } }
    fn on(&mut self, v: Ev, _: &Host) -> (bool, Vec<String>) {
        match v { Ev::Wheel(_, _, by) => { self.scroll = (self.scroll + by).clamp(0.0, (self.tall - self.h).max(0.0)); return (true, vec![]) } Ev::Key(27, ..) => return (false, vec!["close".into()]), _ => {} }
        let (d, c) = self.k.on(v); let Some(c) = c else { return (d, vec![]) }; let (a, b) = c.split_once(':').unwrap_or((&c, ""));
        let l = match a { "tick" => { if let Some(e) = b.parse::<usize>().ok().and_then(|i| self.list.get_mut(i)) { e.on = !e.on } vec![] } "all" => { let on = !self.list.iter().filter(|e| e.to == b).all(|e| e.on); for e in self.list.iter_mut().filter(|e| e.to == b) { e.on = on } vec![] } _ => vec![c.clone()] }; (true, l)
    }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.start(e.dark, e.accent); c.rect(0.0, 0.0, w, h, 0.0, &k.back.into()); let clean = self.kind == Kind::Cleanup; let (x, iw) = (28.0, w - 56.0);
        k.say(c, &self.name(), 24.0, Face::DisplayBold, k.ink, x, 20.0, iw); k.para(c, if clean { "Nothing has moved. Untick what you want to keep where it is, then press Tidy. The files go to folders you can open any time, and Undo puts them back." } else { "This is where every file on your desktop will show up. The files stay where they are. Untick a file and it goes to a panel called Unsorted." }, 13.0, k.sub, x, 58.0, iw);
        let (top, foot) = (102.0, 64.0); let r = [0.0, top, w, h - top - foot]; self.h = r[3]; self.scroll = self.scroll.clamp(0.0, (self.tall - r[3]).max(0.0)); let mut y = top + 6.0 - self.scroll; k.within(Some(r));
        let groups = self.groups(); part(c, r, |c| {
            for (id, name, note) in &groups {
                let l: Vec<(usize, &Entry)> = self.list.iter().enumerate().filter(|q| q.1.to == *id).collect(); if l.is_empty() { continue }
                let all = l.iter().all(|q| q.1.on); k.spot([x - 6.0, y - 4.0, 34.0, 30.0], &format!("all:{id}")); k.tick(c, x, y + 2.0, all); k.say(c, name, 15.0, Face::TextBold, k.ink, x + 28.0, y, iw - 100.0); let n = if l.len() == 1 { crate::lang::t("1 file").to_string() } else { crate::lang::f("{0} files", l.len()) }; c.text(&n, x, y, iw, 21.0, Put::new(12.5, Face::Text).right().middle(), &k.sub.into()); y += 22.0; if !note.is_empty() { k.say(c, note, 12.0, Face::Text, k.sub, x + 28.0, y, iw - 40.0); y += 20.0 } y += 6.0;
                c.rect(x, y, iw, l.len() as f32 * 38.0, 12.0, &k.side.into());
                for (j, (i, q)) in l.iter().enumerate() {
                    if y > top - 40.0 && y < h { if j > 0 { c.rect(x + 44.0, y, iw - 56.0, 1.0, 0.0, &k.line.into()) } if k.spot([x, y, iw, 38.0], &format!("tick:{i}")) { c.rect(x + 3.0, y + 3.0, iw - 6.0, 32.0, 9.0, &k.fill.into()) } k.tick(c, x + 13.0, y + 10.0, q.on); if let Some(p) = (e.icon)(&q.path) { c.image(&p, x + 44.0, y + 8.0, 22.0, 22.0, 0.0, true, 1.0) } else { c.rect(x + 47.0, y + 9.0, 16.0, 20.0, 3.0, &alpha(k.tone(), 0.6).into()) }
                        k.say(c, &format!("\u{200E}{}", q.name), 13.5, Face::Text, if q.on { k.ink } else { k.sub }, x + 76.0, y + 9.5, iw - 270.0); let t = if clean { format!("{}   {}", q.note, bytes(q.size)) } else { q.note.clone() }; c.text(&t, x + iw - 200.0, y, 186.0, 38.0, Put::new(12.0, Face::Text).right().middle(), &k.sub.into()) }
                    y += 38.0
                }
                y += 22.0
            }
            if self.list.is_empty() { let t = if self.busy { "Looking…" } else if !self.state.is_empty() { self.state.as_str() } else if clean { "Nothing to tidy. Your desktop, Downloads and screenshots look tidy already." } else { "There are no files on your desktop." }; c.text(crate::lang::t(t), x, top + 80.0, iw, 40.0, Put::new(15.0, Face::TextBold).center().wrap(), &k.sub.into()); y += 200.0 }
        });
        k.within(None); self.tall = y + self.scroll - top; k.bar(c, r, self.tall, self.scroll); c.rect(0.0, h - foot, w, 1.0, 0.0, &k.line.into());
        let n = self.list.iter().filter(|e| e.on).count(); let size: u64 = self.list.iter().filter(|e| e.on).map(|e| e.size).sum(); let by = h - 48.0; let mut r = x + iw;
        if clean { r = k.pill(c, &if n == 0 { "Tidy".to_string() } else if n == 1 { crate::lang::t("Tidy 1 file").to_string() } else { crate::lang::f("Tidy {0} files", n) }, r, by, Pill::Main, if n > 0 { "tidy" } else { "" }) - 8.0; if self.undo { r = k.pill(c, "Undo the last time", r, by, Pill::Plain, "undo") - 8.0 } } else { r = k.pill(c, "Organize", r, by, Pill::Main, "organize") - 8.0 } r = k.pill(c, "Close", r, by, Pill::Plain, "close");
        let t = if !self.state.is_empty() && !self.list.is_empty() { self.state.clone() } else if clean && n > 0 { format!("{} together", bytes(size)) } else { String::new() }; k.say(c, &t, 12.5, Face::Text, k.sub, x, by + 7.0, r - x - 10.0); self.k = k
    }
}
