//! From the C# GlassDesk (up to 3.6) to this one. Both use the same folder and the same files, so nothing has to be turned into something else:
//! this only makes a copy of everything first, and brings along what people did in the Rust test versions, which had a folder of their own.
use super::*;
use std::path::Path;

const MARK: &str = "MovedToRust";
/// Where the copy of the old settings and widgets is.
pub fn copy_dir(home: &Path) -> PathBuf { home.join("backups").join("before-3.7") }
fn marked(f: &Path) -> bool { fs::read_to_string(f).is_ok_and(|t| t.trim_start_matches('\u{feff}').lines().any(|l| l.starts_with("MovedToRust="))) }
fn all_in(from: &Path, to: &Path) { if let Ok(d) = fs::read_dir(from) { let _ = fs::create_dir_all(to); for f in d.flatten().filter(|f| f.path().is_file()) { let _ = fs::copy(f.path(), to.join(f.file_name())); } } }
/// Before anything is opened. `test`: the folder of the test versions. True when someone's things came along, false for a new person or when it was done before.
pub fn move_in(home: &Path, test: Option<&Path>) -> bool {
    let set = home.join("settings.ini"); if marked(&set) { return false }
    let age = |f: &Path| fs::metadata(f).and_then(|m| m.modified()).ok(); let tested = test.map(|t| t.join("settings.ini")).filter(|t| t.exists());
    if !set.exists() && tested.is_none() { return false }
    // the first copy is the one that counts: it's never written over
    let copy = copy_dir(home); if set.exists() && !copy.join("settings.ini").exists() { let _ = fs::create_dir_all(&copy); let _ = fs::copy(&set, copy.join("settings.ini")); all_in(&home.join("widgets"), &copy.join("widgets")) }
    // what was used last is what people know
    if let (Some(t), Some(dir)) = (tested, test) { if !set.exists() || age(&t) > age(&set) { let _ = fs::create_dir_all(home); if fs::copy(&t, &set).is_ok() { all_in(&dir.join("widgets"), &home.join("widgets")); for f in ["used.json", "taskbar.txt"] { let _ = fs::copy(dir.join(f), home.join(f)); } } } }
    true
}
impl App {
    pub(super) fn mark_moved(&mut self) { if self.cfg.get(MARK).is_none() { self.cfg.set(MARK, env!("CARGO_PKG_VERSION")) } }
    /// Some widgets are taller than they were, and would lie on the one below. The lower one moves down, or to a free place when there's no room.
    pub(super) fn settle(&mut self) {
        let hit = |a: &RECT, b: &RECT, by: i32| a.left < b.right - by && a.right > b.left + by && a.top < b.bottom - by && a.bottom > b.top + by;
        let mut l: Vec<(i32, i32, String)> = self.wins.iter().filter(|w| w.id != "pop" && matches!(w.body, Body::Widget(_))).map(|w| (w.y, w.x, w.id.clone())).collect(); l.sort();
        let was: HashMap<String, [i32; 4]> = l.iter().filter_map(|w| self.cfg.rect(&w.2).map(|mut r| {
            // the to-do list was as tall as its lines, whatever height is written down
            if w.2 == "todo" { let n = self.cfg.get("TodoText").unwrap_or("").split("\\n").filter(|t| !t.trim().is_empty()).count().clamp(1, 8) as f32; r[3] = ((72.0 + n * 28.0) * self.by(&w.2).map_or(1.0, |i| self.wins[i].s)) as i32 } (w.2.clone(), r) })).collect(); let (mut done, mut moved): (Vec<String>, Vec<String>) = (vec![], vec![]);
        for (_, _, id) in l {
            let Some(i) = self.by(&id) else { continue }; let (me, s) = (self.wins[i].rect(), self.wins[i].s); let gap = (14.0 * s) as i32;
            // only when the upper one grew over it, or was moved just now. What someone put on something else on purpose stays there
            let grew = |o: &Win| done.contains(&o.id) && hit(&me, &o.rect(), 2) && (moved.contains(&o.id) || was.get(&o.id).is_some_and(|r| me.top >= r[1] + r[3] - gap));
            if !self.wins.iter().any(grew) { done.push(id); continue }
            let (_, wa) = os::screen_at((me.left + me.right) / 2, (me.top + me.bottom) / 2); let mut r = me;
            for _ in 0..30 { match self.wins.iter().filter(|o| done.contains(&o.id) || matches!(o.body, Body::Fence(_))).map(|o| o.rect()).filter(|o| hit(&r, o, 0)).map(|o| o.bottom).max() { Some(b) => { let h = r.bottom - r.top; r.top = b + gap; r.bottom = r.top + h } None => break } }
            let (x, y) = if r.bottom <= wa.bottom { (r.left, r.top) } else { let w = self.wins.remove(i); let p = self.free(&w, false); self.wins.insert(i, w); p };
            let w = &mut self.wins[i]; (w.x, w.y) = (x, y); self.cfg.set_rect(&id, [x, y, me.right - me.left, me.bottom - me.top]); self.draw(i); done.push(id.clone()); moved.push(id)
        }
    }
    /// For the first window: how many panels and widgets there are now, and how many of your own widgets couldn't be opened.
    pub(super) fn moved(&self) -> [usize; 3] {
        let panels = if self.cfg.on("ShowFences", false) { fence::organize(&self.cfg, &self.desktops, true).len() } else { 0 }; let widgets = self.designs.iter().filter(|d| self.widget_on(&d.0)).count();
        [panels, widgets, self.cfg.all("mywidget.").iter().filter(|m| m.1.trim() == "1" && !self.designs.iter().any(|d| d.0 == m.0)).count()]
    }
}
/// Shows the copy in File Explorer.
pub(super) fn open_copy() { if let Some(d) = app(|a| copy_dir(&a.home)) { let d = if d.exists() { d } else { d.parent().unwrap_or(&d).to_path_buf() }; let _ = fs::create_dir_all(&d); os::open(&d.to_string_lossy()) } }
