//! Things that happen by themselves: another wallpaper, a backup every day, looking for old files and for updates, the word when a game starts.
use super::*;
use crate::{tidy, themes};
use std::path::Path;

pub(super) const REPO: &str = "Stapc-svg/GlassDesk";
static FOUND: Mutex<Option<(Option<Update>, String, bool)>> = Mutex::new(None);
static OLD: Mutex<usize> = Mutex::new(0);
#[derive(Clone, Debug)] pub(super) struct Update { pub version: Vec<u32>, pub name: String, pub url: String, pub sum: String, pub notes: String, pub page: String, /** its title says it's important: it opens by itself */ pub urgent: bool }
fn numbers(v: &str) -> Vec<u32> { let mut l: Vec<u32> = v.split(['.', '-']).map_while(|p| p.parse().ok()).collect(); l.resize(4, 0); l }
fn me() -> Vec<u32> { numbers(env!("CARGO_PKG_VERSION")) }
/// The newest Windows installer among the releases. The newest release itself can be one for Linux or Android.
pub(super) fn newest(v: &Value) -> Option<Update> {
    let mut best: Option<Update> = None;
    for r in v.as_array()? { if r["draft"] == true || r["prerelease"] == true { continue } for a in r["assets"].as_array().into_iter().flatten() {
        let (n, u) = (a["name"].as_str().unwrap_or(""), a["browser_download_url"].as_str().unwrap_or("")); let Some(ver) = n.strip_prefix("GlassDesk-Setup-").and_then(|r| r.strip_suffix(".msi")).filter(|v| v.split('.').all(|p| p.parse::<u32>().is_ok())) else { continue }; let ver = numbers(ver);
        let Some(sum) = a["digest"].as_str().and_then(|d| d.strip_prefix("sha256:")).filter(|d| d.len() == 64) else { continue };
        if u.starts_with(&format!("https://github.com/{REPO}/releases/download/")) && best.as_ref().is_none_or(|b| ver > b.version) { best = Some(Update { version: ver, name: n.into(), url: u.into(), sum: sum.to_lowercase(), notes: r["body"].as_str().unwrap_or("").into(), page: r["html_url"].as_str().unwrap_or("").into(), urgent: r["name"].as_str().is_some_and(|t| t.to_lowercase().contains("important update")) }) }
    } }
    best
}
/// Looks for a newer version. `asked`: you pressed the button, so there's always an answer.
pub(super) fn check(asked: bool) {
    let Some(main) = app(|a| { a.cfg.set("LastUpdateCheck", &chrono::Utc::now().timestamp().to_string()); a.main.0 as isize }) else { return };
    std::thread::spawn(move || {
        let r = os::get(&format!("https://api.github.com/repos/{REPO}/releases?per_page=40"), &|u| u.starts_with("https://api.github.com/")); let (u, e) = match r { Ok(t) => (serde_json::from_str::<Value>(&t).ok().as_ref().and_then(newest).filter(|u| u.version > me()), String::new()), Err(e) => (None, e) };
        *FOUND.lock().unwrap() = Some((u, e, asked)); unsafe { let _ = PostMessageW(Some(HWND(main as *mut _)), WM_DO, WPARAM(10), LPARAM(0)); }
    });
}
pub(super) fn found() {
    let Some((u, e, asked)) = FOUND.lock().unwrap().take() else { return }; let Some(main) = app(|a| a.owner()) else { return };
    match u {
        Some(u) => { let v = u.version.iter().take(3).map(|n| n.to_string()).collect::<Vec<_>>().join("."); if !asked && !u.urgent { let skip = app(|a| a.cfg.get("SkipVersion") == Some(v.as_str())).unwrap_or(false); app(|a| { if !skip { a.balloon(&crate::lang::f("GlassDesk {0} is here", &v), "Click here to see what's new.") } a.update = Some(u) }); return } offer(main, u) }
        None if !asked => {} None if e.is_empty() => os::message(main, "Updates", "You have the newest version."), None => os::message(main, "Updates", &format!("{}\n\n{}", crate::lang::t("GlassDesk couldn't look for updates."), crate::lang::t(&e))),
    }
}
pub(super) fn offer(main: HWND, u: Update) {
    let v = u.version.iter().take(3).map(|n| n.to_string()).collect::<Vec<_>>().join("."); let notes: String = u.notes.replace(['#', '*', '`'], "").lines().filter(|l| !l.trim().is_empty()).take(12).collect::<Vec<_>>().join("\n").chars().take(700).collect();
    if !os::sure(main, "Updates", &format!("{}\n\n{notes}\n\n{}", crate::lang::f("GlassDesk {0} is here. Update now?", &v), crate::lang::t("GlassDesk closes for a moment and comes back."))) { app(|a| a.cfg.set("SkipVersion", &v)); return }
    app(|a| a.balloon("GlassDesk", "The update is being downloaded…")); let n = main.0 as isize;
    std::thread::spawn(move || {
        use sha2::Digest; let f = std::env::temp_dir().join(&u.name);
        let ok = os::get_bytes(&u.url, &|x| x.starts_with("https://github.com/") || x.split('/').nth(2).is_some_and(|h| h.ends_with(".githubusercontent.com")), 80 << 20).ok().filter(|b| sha2::Sha256::digest(b).iter().map(|x| format!("{x:02x}")).collect::<String>() == u.sum).is_some_and(|b| fs::write(&f, b).is_ok());
        unsafe { if ok { os::open(&f.to_string_lossy()); } let _ = PostMessageW(Some(HWND(n as *mut _)), WM_DO, WPARAM(if ok { 12 } else { 11 }), LPARAM(0)); }
    });
}

pub(super) fn places() -> tidy::Places { let f = |id: &GUID| os::folder(id).unwrap_or_default(); let p = f(&FOLDERID_Pictures); let one = std::env::var_os("USERPROFILE").map(|u| PathBuf::from(u).join("OneDrive\\Pictures\\Screenshots")).filter(|o| !o.starts_with(&p)); tidy::Places { desktop: f(&FOLDERID_Desktop), downloads: f(&FOLDERID_Downloads), pictures: p, more_shots: one.into_iter().collect() } }
pub(super) fn old_files(on: &[String]) -> Vec<tidy::Entry> { tidy::scan(&places(), &|k| on.iter().any(|o| o == k)) }

impl App {
    pub(super) fn clean_kinds(&self) -> Vec<String> { ["CleanShots", "CleanInstallers", "CleanDesktop", "CleanBig"].iter().filter(|k| self.cfg.on(k, true)).map(|k| k.to_string()).collect() }
    pub(super) fn remove_widget(&mut self, id: &str) { self.show_widget(id, false); let f = self.home.join("widgets"); let _ = fs::remove_file(f.join(format!("{id}.glasswidget"))); let _ = fs::remove_file(f.join(format!("{id}.data"))); self.read_designs(); self.touch() }
    /// Every second. Most of it only does something now and then.
    pub(super) fn chores(&mut self) {
        let t = self.ticks;
        if t % 3 == 0 { let g = self.cfg.on("GameBanner", true) && shell::game_in_front(); if g && !self.game { self.balloon("Have fun!", "GlassDesk stops until you're done playing.") } self.game = g }
        if self.cfg.on("WallpaperOn", false) && Instant::now() >= self.wall_next { self.next_wallpaper() }
        if t % 5 == 0 { self.day_and_night() }
        if t == 20 || t % 3600 == 0 { self.backup(None) }
        if t == 60 || t % 3600 == 0 { if self.cfg.on("AutoUpdate", true) && chrono::Utc::now().timestamp() as f64 - self.cfg.num("LastUpdateCheck", 0.0).min(4e9) > 8.0 * 3600.0 { self.todo.push("gd:update quiet".into()); unsafe { let _ = PostMessageW(Some(self.main), WM_DO, WPARAM(0), LPARAM(0)); } } }
        if (t == 90 || t % 21600 == 0) && self.cfg.on("SmartCleanup", false) {
            let today = chrono::Local::now().date_naive(); let last = chrono::NaiveDate::parse_from_str(self.cfg.get("CleanLastAsk").unwrap_or("").trim(), "%Y-%m-%d").ok();
            if last.is_none_or(|l| (today - l).num_days() >= 7) { let (on, n) = (self.clean_kinds(), self.main.0 as isize); std::thread::spawn(move || { let k = old_files(&on).len(); if k >= 5 { *OLD.lock().unwrap() = k; unsafe { let _ = PostMessageW(Some(HWND(n as *mut _)), WM_DO, WPARAM(13), LPARAM(0)); } } }); }
        }
    }
    pub(super) fn remind(&mut self) { let k = std::mem::take(&mut *OLD.lock().unwrap()); if k == 0 { return } self.cfg.set("CleanLastAsk", &chrono::Local::now().format("%Y-%m-%d").to_string()); self.clean_asked = true; self.balloon(&crate::lang::f("GlassDesk can tidy {0} old files", k), "Nothing moves until you say yes. Click to see them.") }
    /// Another picture from your folder as the wallpaper.
    pub(super) fn next_wallpaper(&mut self) {
        self.wall_next = Instant::now() + Duration::from_secs(60 * self.cfg.num("WallpaperMinutes", 30.0).clamp(1.0, 1440.0) as u64);
        let dir = Some(self.cfg.text("WallpaperFolder")).filter(|d| !d.is_empty()).or_else(|| os::folder(&FOLDERID_Pictures).map(|p| p.to_string_lossy().into_owned())).unwrap_or_default(); let mut l: Vec<PathBuf> = extra::pictures(&dir, 0).into_iter().filter(|p| !p.extension().is_some_and(|e| e.eq_ignore_ascii_case("gif") || e.eq_ignore_ascii_case("webp"))).collect(); l.sort();
        let now = os::wallpaper(); if l.len() > 1 { l.retain(|p| !fence::same(&p.to_string_lossy(), &now)) } if l.is_empty() { return } let n = SystemTime::now().duration_since(SystemTime::UNIX_EPOCH).map_or(0, |d| d.subsec_nanos() as usize / 100); os::set_wallpaper(&l[n % l.len()].to_string_lossy()); self.wallpaper()
    }
    /// One wallpaper for light mode and one for dark mode.
    pub(super) fn day_and_night(&mut self) {
        let (l, d) = (self.cfg.text("WallpaperLight"), self.cfg.text("WallpaperDark")); if l.is_empty() || d.is_empty() { self.wall_mode = None; return } let dark = os::dark_mode(); if self.wall_mode == Some(dark) { return } self.wall_mode = Some(dark); let p = if dark { d } else { l };
        if Path::new(&p).exists() && !fence::same(&p, &os::wallpaper()) { os::set_wallpaper(&p); self.wallpaper() }
    }
    /// Copies the settings into the backups folder, and keeps the newest 7. Without a name: once a day.
    pub(super) fn backup(&mut self, name: Option<&str>) {
        if name.is_none() && !self.cfg.on("AutoBackup", true) { return } let dir = self.home.join("backups"); let _ = fs::create_dir_all(&dir); let day = chrono::Local::now().format("settings-%Y-%m-%d").to_string();
        let mut l: Vec<PathBuf> = fs::read_dir(&dir).map(|d| d.flatten().map(|f| f.path()).filter(|p| p.file_name().is_some_and(|n| n.to_string_lossy().starts_with("settings-"))).collect()).unwrap_or_default(); if name.is_none() && l.iter().any(|p| p.file_name().is_some_and(|n| n.to_string_lossy().starts_with(&day))) { return }
        self.cfg.save(); let to = dir.join(format!("{day}{}{}.ini", chrono::Local::now().format("-%H%M"), name.map(|n| format!("-{n}")).unwrap_or_default())); if fs::copy(self.home.join("settings.ini"), &to).is_ok() { l.push(to) } l.sort(); while l.len() > 7 { let _ = fs::remove_file(l.remove(0)); }
    }
    /// Starts again with other settings, without closing.
    pub(super) fn settings_from(&mut self, text: &str) {
        self.backup(Some("before-import")); for w in self.wins.drain(..) { unsafe { let _ = RevokeDragDrop(w.hwnd); let _ = DestroyWindow(w.hwnd); } }
        let t = text.trim_start_matches('\u{feff}').lines().filter(|l| !l.starts_with(';')).collect::<Vec<_>>().join("\r\n"); let _ = fs::write(self.home.join("settings.ini"), t); self.cfg = Cfg::open(&self.home, None); self.read_designs(); self.keys(); self.forecast = Value::Null; self.weather_next = Instant::now(); self.wall_key.0.clear(); self.wallpaper(); self.dock_apply(); self.bar_apply(); self.corners_apply(); self.sync(); self.restyle()
    }
    pub(super) fn theme(&mut self, id: &str) { if let Some(t) = themes::find(id) { t.apply(&mut self.cfg); self.wall_key.0.clear(); self.wallpaper(); self.restyle() } }
    /// The accent color that fits your wallpaper.
    pub(super) fn wall_color(&mut self) { if let Some(c) = gfx::strongest(&self.wall.soft) { self.cfg.set("Accent", &format!("{:02X}{:02X}{:02X}", c[0] as u8, c[1] as u8, c[2] as u8)) } }
}
pub(super) fn save_layout(h: HWND) {
    let Some(t) = app(|a| { a.cfg.save(); fs::read_to_string(a.home.join("settings.ini")).unwrap_or_default() }) else { return }; let Some(p) = os::save_as(h, "GlassDesk layout\0*.glassdesk\0", &format!("My GlassDesk {}.glassdesk", chrono::Local::now().format("%Y-%m-%d")), "glassdesk") else { return };
    if fs::write(&p, format!("; GlassDesk backup {}\r\n{t}", env!("CARGO_PKG_VERSION"))).is_ok() { os::message(h, "Backup", "Saved. Open this file in GlassDesk on any PC to get the same panels, rules, widgets and look.") } else { os::message(h, "Backup", "The file couldn't be saved.") }
}
pub(super) fn open_layout(h: HWND) {
    let Some(t) = os::pick(h, "GlassDesk layout\0*.glassdesk;*.ini\0").and_then(|p| fs::read_to_string(p).ok()) else { return }; if !t.trim_start_matches('\u{feff}').starts_with("; GlassDesk backup") && !t.contains("ShowClock=") && !t.contains("ShowFences=") { return os::message(h, "Backup", "This doesn't look like a GlassDesk layout.") }
    if os::sure(h, "Backup", "Replace your panels, rules, widgets and look with the ones in this file?\n\nWhat you have now is backed up first.") { app(|a| a.settings_from(&t)); os::title_bar(h) }
}
