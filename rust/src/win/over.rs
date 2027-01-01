//! The windows that open over everything (search, all apps, Control Center), what their commands do, and Mission Control.
use super::*;
use crate::{dock::{self, Item, Style}, shell::{self, Thumb}, sys, ui::Key, views::{self, Entry, Env, Index, View}};

pub(super) struct Shown { hwnd: HWND, kind: &'static str, view: Box<dyn View>, s: f32, x: i32, y: i32, held: bool, st: Style, born: Instant, /** the glass with your windows in it */ pub live: Option<Pixmap>, /** goes up when the glass changes */ stamp: u64 }
pub(super) static FOUND: Mutex<Option<Vec<Entry>>> = Mutex::new(None);
const ICON: i32 = 72;
impl Shown { pub(super) fn fan(&self) -> bool { self.kind == "fan" } pub(super) fn side(&self) -> bool { self.kind == "widgets" } pub(super) fn scale(&self) -> f32 { self.s } pub(super) fn fresh(&mut self) { self.stamp += 1 } pub(super) fn apps(&self) -> bool { self.kind == "apps" } pub(super) fn area(&self) -> RECT { let (w, h) = self.view.size(); RECT { left: self.x, top: self.y, right: self.x + (w * self.s).ceil().max(1.0) as i32, bottom: self.y + (h * self.s).ceil().max(1.0) as i32 } } pub(super) fn pictures(&mut self, l: Vec<(String, Rc<Pixmap>, f32, f32)>) { self.view.pictures(l) } }
/// What closed last, and when: the key that opened it closes it too.
static CLOSED: Mutex<Option<(&'static str, Instant)>> = Mutex::new(None);
pub(super) fn closed_now(k: &'static str) { *CLOSED.lock().unwrap() = Some((k, Instant::now())) }
pub(super) fn just_closed(k: &str) -> bool { CLOSED.lock().unwrap().is_some_and(|c| c.0 == k && c.1.elapsed().as_millis() < 500) }

/// Opens one of them, or closes it when it's already open.
pub(super) fn open(kind: &'static str, text: &str) {
    views::forget(); let old = app(|a| { let o = a.over.take(); a.pop_close(); o }).flatten();
    if let Some(o) = old { unsafe { let _ = DestroyWindow(o.hwnd); } if o.kind == kind { return } }
    unsafe {
        let me = os::GetModuleHandle();
        RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskOver"), hIcon: os::app_icon(), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() });
        let (cx, cy) = shell::cursor(); let (s, (sc, _)) = (os::scale_at(cx, cy), os::screen_at(cx, cy));
        let (sw, sh) = ((sc.right - sc.left) as f32 / s, (sc.bottom - sc.top) as f32 / s);
        let Some((view, st, top)) = app(|a| {
            a.index_fresh(); if kind == "control" { sys::ask("look:", a.main.0 as isize, WM_SYS) }
            let i = a.index.clone();
            let v: Box<dyn View> = match kind { "search" => Box::new(views::Search::new(i, text)), "widgets" => side::view(((sh - a.bar_height() as f32 / s - 8.0) - if a.dock.as_ref().is_some_and(|d| d.d.flat()) { 78.0 } else { 0.0 }).clamp(320.0, 1100.0)), "apps" => Box::new(views::Apps::new(i, (sw * 0.8).clamp(480.0, 1010.0), (sh * 0.76).clamp(360.0, 700.0))), _ => Box::<views::Control>::default() };
            (v, Style::from(&a.cfg, a.dark), a.bar_height())
        }) else { return };
        let (w, h) = view.size(); let (pw, ph) = ((w * s) as i32, (h * s) as i32);
        let (x, y) = match kind { "widgets" => (sc.right - pw, sc.top + top), "control" => (sc.right - pw, if top > 0 { sc.top + top } else { sc.bottom - ph - (96.0 * s) as i32 }), "apps" => (sc.left + (sc.right - sc.left - pw) / 2, sc.top + ((sc.bottom - sc.top - ph) as f32 * 0.42) as i32), _ => (sc.left + (sc.right - sc.left - pw) / 2, sc.top + ((sh * 0.17) * s) as i32) };
        let name = match kind { "search" => w!("GlassDesk search"), "apps" => w!("Applications"), "widgets" => w!("Your widgets"), _ => w!("Control Center") };
        let Ok(hw) = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST, w!("GlassDeskOver"), name, WS_POPUP, x, y, pw, ph, None, None, Some(me), None) else { return };
        app(|a| { let mut o = Shown { hwnd: hw, kind, view, s, x, y, held: false, st, born: Instant::now(), live: None, stamp: 1 }; let r = o.area(); if live::can(&a.cfg) && !live::sign(r).is_empty() { o.live = a.live_now(live::OVER, r) } a.over = Some(o); if kind == "widgets" { if a.cfg.on("PanelNotes", true) { notes::OPEN.store(true, Ordering::Relaxed); notes::ask(a.main, notes::Ask::Look) } if a.forecast.is_null() { a.weather_next = Instant::now() } a.side_feed() } else { a.over_draw() } });
        let _ = SetWindowPos(hw, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW); let _ = SetForegroundWindow(hw); let _ = SetFocus(Some(hw)); app(|a| a.over_draw()); if kind == "widgets" { frames::start(hw) }
    }
}
pub(super) fn launchpad() { open("apps", "") }
/// Opens a view with its middle bottom (or its side) at a place on the screen: the fan of a folder in the dock.
pub(super) fn open_at(view: Box<dyn View>, place: impl FnOnce(i32, i32, f32) -> (i32, i32)) {
    views::forget(); let old = app(|a| { let o = a.over.take(); a.pop_close(); o }).flatten(); if let Some(o) = old { unsafe { let _ = DestroyWindow(o.hwnd); } if o.kind == "fan" { return } }
    unsafe {
        let me = os::GetModuleHandle(); RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskOver"), hIcon: os::app_icon(), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() });
        let (cx, cy) = shell::cursor(); let s = os::scale_at(cx, cy); let (w, h) = view.size(); let (pw, ph) = ((w * s) as i32, (h * s) as i32); let (x, y) = place(pw, ph, s);
        let Ok(hw) = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST, w!("GlassDeskOver"), w!("Files"), WS_POPUP, x, y, pw, ph, None, None, Some(me), None) else { return };
        app(|a| { let st = Style::from(&a.cfg, a.dark); a.over = Some(Shown { hwnd: hw, kind: "fan", view, s, x, y, held: false, st, born: Instant::now(), live: None, stamp: 1 }); a.over_draw() }); frames::start(hw);
        let _ = SetWindowPos(hw, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW); let _ = SetForegroundWindow(hw); let _ = SetFocus(Some(hw));
    }
}

impl App {
    pub(super) fn over_draw(&mut self) {
        let Some(mut o) = self.over.take() else { return };
        for w in o.view.wants() { let k = format!("over:{w}"); if !self.pics.contains_key(&w) && self.asked.insert(k.clone()) { let _ = self.icon_tx.send((k, ICON)); } }
        let mut d = sys::now(); d["awake"] = json!(self.awake); d["music"] = self.music.clone(); if o.side() { d["notes"] = if self.cfg.on("PanelNotes", true) { notes::NOW.lock().unwrap().clone() } else { json!({ "state": "hidden" }) } }
        let (w, h) = o.view.size(); let mut c = Canvas::new(w, h, o.s);
        let s = o.s; let (live, l) = (o.live.as_ref(), &o.st.base); let (x, y, all) = (o.x, o.y, (c.px.width() as f32, c.px.height() as f32));
        let glass = |r: [f32; 4], round: f32| { let q = r.map(|v| (v * s).round()); if l.solid { return None } Some(if let Some(t) = live { glass::over(t, all, q, l, round * s, s) } else { let (x, y) = (x + q[0] as i32, y + q[1] as i32); let (m, q) = Self::on_screen(RECT { left: x, top: y, right: x + q[2] as i32, bottom: y + q[3] as i32 }); self.wall.back(m, q, l, round * s, s, false) }) };
        let pics = &self.pics; o.view.draw(&mut c, &Env { st: &o.st, icon: &|i| pics.get(i).cloned().flatten(), data: &d, glass: &glass, stamp: o.stamp });
        present(o.hwnd, &c.px, o.x, o.y); self.over = Some(o)
    }
    pub(super) fn over_icon(&mut self, p: String, i: Option<Pixmap>) { self.pics.insert(p, i.map(Rc::new)); if let Some(o) = &self.over { unsafe { SetTimer(Some(o.hwnd), 1, 30, None); } } }
    /// Makes sure what opened has the keyboard, also when something else came to the front meanwhile.
    pub(super) fn over_front(&mut self) { if let Some(o) = &mut self.over { o.born = Instant::now(); if shell::front() != o.hwnd.0 as isize { shell::steal(o.hwnd) } if shell::front() != o.hwnd.0 as isize { shell::activate(o.hwnd.0 as isize) } } }
    pub(super) fn over_close(&mut self) { self.side.clear(); notes::OPEN.store(false, Ordering::Relaxed); views::forget(); if let Some(o) = self.over.take() { *CLOSED.lock().unwrap() = Some((o.kind, Instant::now())); unsafe { let _ = DestroyWindow(o.hwnd); } } if self.pics.len() > 400 { self.pics.clear(); self.asked.retain(|a| !a.starts_with("over:")) } }
    /// Looks for apps and files again when the last time was a while ago. It happens beside the app, so nothing waits.
    pub(super) fn index_fresh(&mut self) {
        if self.index_at.is_some_and(|t| t.elapsed().as_secs() < 90) { return self.index_mix() }
        self.index_at = Some(Instant::now()); let main = self.main.0 as isize; let desk = self.desktops.clone();
        std::thread::spawn(move || { let l = find(&desk); *FOUND.lock().unwrap() = Some(l); unsafe { let _ = PostMessageW(Some(shell::hw(main)), WM_INDEX, WPARAM(0), LPARAM(0)); } });
        self.index_mix()
    }
    /// Apps and files, plus what GlassDesk and Windows can do, plus what you copied.
    pub(super) fn index_mix(&mut self) {
        let mut all = FOUND.lock().unwrap().clone().unwrap_or_default();
        let act = |n: &str, s: &str, i: &str, c: &str| Entry { name: n.into(), sub: s.into(), icon: format!("glyph:{i}"), cmd: c.into(), kind: views::ACTION };
        let on = |k: &str, d: bool| self.cfg.on(k, d);
        for (n, i, c) in [("GlassDesk settings", "gear/#6b7080", "gd:settings"), (if self.hidden { "Show everything" } else { "Hide everything" }, "home/#5E9BFF", "gd:hide"), ("New panel", "plus/#5E9BFF", "gd:panel"), (if on("DockOn", false) { "Turn the dock off" } else { "Turn the dock on" }, "home/#5E9BFF", "gd:dock"), ("Applications", "home/#5E9BFF", "gd:apps"), ("Mission Control", "chart/#5E9BFF", "gd:mission"), ("Control Center", "gear/#5E9BFF", "gd:control"), ("Tidy the desktop into panels", "folder/#FF9F0A", "gd:fences")] { all.push(act(n, "GlassDesk", i, c)) }
        for (id, n, _) in &self.designs { all.push(act(&format!("{} widget", n), if self.widget_on(id) { "GlassDesk · on, Enter hides it" } else { "GlassDesk · Enter shows it" }, "star/#BF5AF2", &format!("gd:widget {id}"))) }
        for (n, k, i, c) in [("Lock", "PC", "person/#FF453A", "sys:lock"), ("Sleep", "PC", "moon/#5E5CE6", "sys:sleep"), ("Shut down or restart", "PC", "bolt/#FF453A", "sys:off"), ("Empty the Recycle Bin", "PC", "x/#FF453A", "sys:empty"), ("Dark mode on or off", "PC", "moon/#3A3A3C", "dark:"), ("Take a screenshot", "PC", "photo/#30B0C7", "shot:"), ("Task Manager", "PC", "chart/#30D158", "app:taskmgr.exe")] { all.push(act(n, k, i, c)) }
        for (n, i, p) in SETTINGS { all.push(act(n, "Windows setting", i, &format!("url:ms-settings:{p}"))) }
        for t in &self.clips { let one: String = t.split_whitespace().collect::<Vec<_>>().join(" ").chars().take(90).collect(); all.push(Entry { name: one, sub: crate::lang::f("{0} letters · Enter copies it again", t.chars().count()), icon: "glyph:note/#FF9F0A".into(), cmd: format!("copy:{t}"), kind: views::CLIP }) }
        self.index = Rc::new(Index { all, used: self.used.clone() });
        let i = self.index.clone(); if let Some(o) = &mut self.over { o.view.learn(&i); self.over_draw() }
    }
    pub(super) fn copied(&mut self) { if let Some(t) = sys::copied() { self.clips.retain(|c| *c != t); self.clips.insert(0, t); self.clips.truncate(30) } }
    fn count(&mut self, c: &str) {
        *self.used.entry(c.into()).or_default() += 1; if self.used.len() > 400 { self.used.retain(|_, n| *n > 1) }
        let _ = fs::write(self.home.join("used.json"), serde_json::to_string(&self.used).unwrap_or_default());
    }
}
const SETTINGS: [(&str, &str, &str); 26] = [("Sound", "speaker/#FF375F", "sound"), ("Display", "sun/#0A84FF", "display"), ("Wi-Fi", "globe/#0A84FF", "network-wifi"), ("Bluetooth and devices", "chip/#0A84FF", "bluetooth"), ("Network and internet", "globe/#30B0C7", "network-status"), ("Windows Update", "refresh/#30D158", "windowsupdate"), ("Apps", "home/#5E5CE6", "appsfeatures"), ("Default apps", "check/#5E5CE6", "defaultapps"), ("Startup apps", "bolt/#5E5CE6", "startupapps"), ("Background and wallpaper", "photo/#BF5AF2", "personalization-background"), ("Colors", "drop/#BF5AF2", "colors"), ("Taskbar", "list/#6b7080", "taskbar"), ("Lock screen", "clock/#BF5AF2", "lockscreen"), ("Mouse", "gear/#6b7080", "mousetouchpad"), ("Keyboard", "gear/#6b7080", "typing"), ("Language", "globe/#6b7080", "regionlanguage"), ("Date and time", "clock/#FF9F0A", "dateandtime"), ("Power and battery", "battery/#30D158", "powersleep"), ("Storage", "disk/#6b7080", "storagesense"), ("Notifications", "bell/#FF453A", "notifications"), ("Focus", "moon/#5E5CE6", "quiethours"), ("Printers", "gear/#6b7080", "printers"), ("Privacy", "person/#0A84FF", "privacy"), ("Accounts", "person/#30B0C7", "yourinfo"), ("Night light", "sun/#FF9F0A", "nightlight"), ("About this PC", "chip/#6b7080", "about")];

/// Every app Windows knows, and the files in your own folders.
fn find(desk: &[PathBuf]) -> Vec<Entry> {
    let mut out: Vec<Entry> = vec![];
    unsafe {
        let _ = OleInitialize(None);
        let mut apps = || -> Result<()> {
            let f: IShellItem = SHGetKnownFolderItem(&FOLDERID_AppsFolder, KF_FLAG_DEFAULT, None)?; let e: IEnumShellItems = f.BindToHandler(None, &BHID_EnumItems)?;
            loop {
                let mut l = [None]; let mut n = 0; e.Next(&mut l, Some(&mut n))?; let Some(i) = l[0].take() else { return Ok(()) };
                let t = |k| i.GetDisplayName(k).ok().and_then(|p| { let s = p.to_string().ok(); windows::Win32::System::Com::CoTaskMemFree(Some(p.0 as *const _)); s });
                let (Some(name), Some(id)) = (t(SIGDN_NORMALDISPLAY), t(SIGDN_PARENTRELATIVEPARSING)) else { continue };
                let low = name.to_lowercase(); if id.starts_with("http") || ["uninstall", "readme", "release notes", "website", "documentation"].iter().any(|b| low.contains(b)) { continue }
                let p = format!("shell:AppsFolder\\{id}"); out.push(Entry { name, sub: "App".into(), icon: p.clone(), cmd: format!("app:{p}"), kind: views::APP });
            }
        };
        let _ = apps();
    }
    if out.is_empty() { for r in [&FOLDERID_CommonPrograms, &FOLDERID_Programs] { if let Some(d) = os::folder(r) { walk(&d, 4, &mut |p, dir| { if !dir && p.extension().is_some_and(|e| e == "lnk") { let n = p.file_stem().unwrap_or_default().to_string_lossy().into_owned(); if !n.to_lowercase().contains("uninstall") && !out.iter().any(|e| e.name == n) { let p = p.to_string_lossy().into_owned(); out.push(Entry { name: n, sub: "App".into(), icon: p.clone(), cmd: format!("app:{p}"), kind: views::APP }) } } true }) } } }
    let mut files = 0; let mut seen = HashSet::new();
    let own: Vec<PathBuf> = desk.iter().cloned().chain([&FOLDERID_Documents, &FOLDERID_Downloads, &FOLDERID_Pictures, &FOLDERID_Videos, &FOLDERID_Music].iter().filter_map(|f| os::folder(f))).collect();
    for d in own { let home = d.file_name().map(|n| n.to_string_lossy().into_owned()).unwrap_or_default(); walk(&d, 5, &mut |p, _| {
        files += 1; let full = p.to_string_lossy().into_owned(); if !seen.insert(full.clone()) { return true }
        let i = fence::Item::new(&full, false); let at = p.parent().and_then(|q| q.strip_prefix(&d).ok()).map(|q| q.to_string_lossy().replace('\\', " › ")).unwrap_or_default();
        out.push(Entry { name: i.name, sub: if at.is_empty() { home.clone() } else { format!("{home} › {at}") }, icon: full.clone(), cmd: format!("file:{full}"), kind: views::FILE }); files < 20_000
    }) }
    out
}
/// Goes through a folder and the folders in it. `f` says false to stop.
fn walk(d: &std::path::Path, deep: u32, f: &mut dyn FnMut(&std::path::Path, bool) -> bool) {
    let Ok(l) = fs::read_dir(d) else { return };
    for e in l.flatten() {
        use std::os::windows::fs::MetadataExt; let Ok(m) = e.metadata() else { continue }; let n = e.file_name().to_string_lossy().into_owned();
        if m.file_attributes() & 6 != 0 || n.starts_with('.') || n == "node_modules" || n == "__pycache__" { continue }
        if !f(&e.path(), m.is_dir()) { return }
        // a link to another folder could lead back here
        if m.is_dir() && deep > 0 && m.file_attributes() & 0x400 == 0 { walk(&e.path(), deep - 1, f) }
    }
}

/// Does what a command says. Everything here comes from our own lists or from what you typed or copied yourself.
pub(super) fn command(c: &str) {
    let (k, v) = c.split_once(':').unwrap_or((c, "")); let Some(main) = app(|a| a.owner()) else { return };
    let close = || { app(|a| a.over_close()); };
    match k {
        "close" => close(),
        "app" | "file" => { close(); app(|a| a.count(c)); if !shell::start(v, &[]) { os::message(main, "GlassDesk", "Windows can't open this.") } }
        "url" => { close(); os::open(v) }
        "copy" => { close(); sys::copy_text(v) }
        "menu" => {
            let (kind, p) = v.split_once(':').unwrap_or((v, "")); let mut m = os::Menu::new(); let is_app = kind == "app";
            m.add("Open", "open", false); if !p.starts_with("shell:") { m.add("Show in folder", "where", false); } if app(|a| a.dock.is_some()) == Some(true) && is_app { m.add("Add to the dock", "dock", false); } if is_app { m.add("Put it on the desktop", "desk", false); }
            let r = m.show(main); app(|a| if let Some(o) = &mut a.over { o.born = Instant::now(); unsafe { let _ = SetForegroundWindow(o.hwnd); } });
            match r.as_deref() { Some("open") => command(v), Some("where") => { close(); os::show_in_folder(p) }
                Some("dock") => { app(|a| { let name = a.index.all.iter().find(|e| e.cmd == v).map(|e| e.name.clone()).unwrap_or_default(); let mut i = Item::new(dock::Kind::App, p, &name); if !p.starts_with("shell:") { i = Item::app(p) } a.dock_add(i, None) }); }
                Some("desk") => { let name = app(|a| a.index.all.iter().find(|e| e.cmd == v).map(|e| e.name.clone())).flatten().unwrap_or("App".into()); let d = app(|a| a.desktops.first().cloned()).flatten(); if let Some(d) = d { let clean: String = name.chars().filter(|c| !"\\/:*?\"<>|".contains(*c)).collect(); if !os::make_link(&d.join(format!("{clean}.lnk")), p, "") { os::message(main, "GlassDesk", "The shortcut couldn't be made.") } } } _ => {} }
        }
        "vol" | "bright" | "mute" | "wifi" | "bt" | "dark" | "volby" => sys::ask(c, main.0 as isize, WM_SYS),
        "awake" => { app(|a| { a.awake = !a.awake; sys::awake(a.awake); a.over_draw() }); }
        "quiet" => { close(); os::open("ms-settings:quiethours") } "shot" => { close(); os::open("ms-screenclip:") } "lock" => { close(); sys::lock() }
        "volume" => os::open("ms-settings:sound"), "tasks" => side::tasks(main), "sideedit" => side::edit(main),
        "note" => { let (k, id) = v.split_once(' ').unwrap_or((v, "")); let id = id.parse().unwrap_or(0); match k { "x" => notes::ask(main, notes::Ask::Drop(id)), "clear" => notes::ask(main, notes::Ask::Clear), "allow" => { close(); os::open("ms-settings:privacy-notifications") } _ => { close(); notes::open(main, id) } } }
        "side" => { let mut p = v.splitn(3, ','); let (x, y, id) = (p.next().and_then(|n| n.parse().ok()).unwrap_or(0.0), p.next().and_then(|n| n.parse().ok()).unwrap_or(0.0), p.next().unwrap_or("")); let l = app(|a| a.side_click(id, x, y)).unwrap_or_default(); if l.iter().any(|a| !matches!(a.0.as_str(), "playPause" | "nextSong" | "todo" | "sys" | "copy" | "bell" | "notify" | "sound")) { close() } for (k, v) in l { act(&k, &v) } app(|a| a.side_feed()); }
        "tray" => { let e = v.to_lowercase(); match shell::windows().into_iter().find(|w| w.exe.to_lowercase() == e) { Some(w) => shell::activate(w.h), None => { shell::start(v, &[]); } } }
        "music" => os::MUSIC.lock().unwrap().1.push(v.into()),
        "sys" => { close(); match v { "lock" => sys::lock(), "sleep" => sys::sleep(), "off" => os::shut_down(), "empty" => { unsafe { let _ = SHEmptyRecycleBinW(Some(main), None, 0); } app(|a| { a.icons.remove(fence::RECYCLE); a.asked.remove(fence::RECYCLE); a.dock_forget(fence::RECYCLE); a.sync() }); } _ => {} } }
        "gd" => { close(); let (v, id) = v.split_once(' ').unwrap_or((v, "")); match v {
            "settings" => settings::open(id.parse().ok()), "welcome" => sheets::news(0), "moved" => sheets::news(2), "news" => sheets::news(3), "studio" => sheets::studio(id), "share" => sheets::share(id), "editmine" => sheets::edit_mine(id), "hide" => { app(|a| { let n = !a.hidden; a.hide(n) }); } "panel" => { new_panel(); } "apps" => open("apps", ""), "control" => open("control", ""), "search" => open("search", ""), "mission" => mission(),
            "dock" => { app(|a| { let v = !a.cfg.on("DockOn", false); a.cfg.set_on("DockOn", v); a.changed("DockOn") }); } "fences" => { app(|a| { let v = !a.cfg.on("ShowFences", false); a.cfg.set_on("ShowFences", v); a.changed("ShowFences") }); } "widget" => { app(|a| { let on = a.widget_on(id); a.show_widget(id, !on) }); }
            "market" => sheets::marketplace(None), "code" => sheets::edit(None, ""), "make" => sheets::studio("blank"), "organize" => sheets::organize(), "cleanup" => sheets::cleanup(), "keys" => sheets::news(1), "menu" => tray_menu(), "update" => more::check(id.is_empty()), "wallpaper" => { app(|a| a.next_wallpaper()); } "theme" => { app(|a| a.theme(id)); } "desktop" => shell::show_desktop(), "widgets" => open("widgets", ""), "peek" => { app(|a| { let n = !a.peek; a.peek(n) }); } _ => {}
        } }
        _ => {}
    }
}
extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        let ask = |f: &mut dyn FnMut(&mut Shown, f32, f32) -> views::Answer| {
            let r = app(|a| { let o = a.over.as_mut().filter(|o| o.hwnd == h)?; let (x, y) = ((lp.0 & 0xffff) as i16 as f32 / o.s, (lp.0 >> 16 & 0xffff) as i16 as f32 / o.s); let r = f(o, x, y); if r.0 { a.over_draw() } r.1 }).flatten();
            if let Some(c) = r { command(&c) }
        };
        match m {
            WM_MOUSEMOVE => ask(&mut |o, x, y| { let held = o.held; o.view.over(x, y, held) }),
            WM_LBUTTONDOWN => { SetCapture(h); ask(&mut |o, x, y| { o.held = true; o.view.press(x, y) }) }
            WM_LBUTTONUP => { let _ = ReleaseCapture(); ask(&mut |o, x, y| { o.held = false; o.view.click(x, y, false) }) }
            WM_RBUTTONUP => ask(&mut |o, x, y| o.view.click(x, y, true)),
            WM_MOUSEWHEEL => { let d = (wp.0 >> 16) as i16 as f32; ask(&mut |o, _, _| (o.view.wheel(-d / 120.0 * 72.0), None)) }
            WM_CHAR => if let Some(c) = char::from_u32(wp.0 as u32) { ask(&mut |o, _, _| (o.view.letter(c), None)) },
            WM_KEYDOWN => { let k = match wp.0 { 9 => Key::Tab(GetKeyState(16) < 0), 13 => Key::Enter, 27 => Key::Esc, 33 => Key::PageUp, 34 => Key::PageDown, 37 => Key::Left, 38 => Key::Up, 39 => Key::Right, 40 => Key::Down, 86 if GetKeyState(17) < 0 => { let t = os::clipboard(); ask(&mut |o, _, _| { for c in t.chars().take(200) { o.view.letter(c); } (true, None) }); return LRESULT(0) } _ => return LRESULT(0) }; ask(&mut |o, _, _| o.view.key(k)) }
            frames::WM_FRAME => { if app(|a| { a.over_draw(); a.over.as_ref().is_none_or(|o| !o.view.moving()) }) == Some(true) { frames::stop(h) } else { frames::done(h) } }
            WM_TIMER => { if app(|a| { a.over_draw(); a.over.as_ref().is_none_or(|o| !o.view.moving()) }) != Some(false) { let _ = KillTimer(Some(h), 1); } }
            // clicking anywhere else closes it
            WM_ACTIVATE if wp.0 & 0xffff == 0 => { if app(|a| a.over.as_ref().is_some_and(|o| o.hwnd == h && o.born.elapsed().as_millis() > 250)) == Some(true) && !menu_open() { let _ = PostMessageW(Some(h), WM_CLOSE, WPARAM(0), LPARAM(0)); } }
            WM_CLOSE => { app(|a| if a.over.as_ref().is_some_and(|o| o.hwnd == h) { a.over_close() }); }
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
fn menu_open() -> bool { unsafe { FindWindowW(w!("#32768"), None).is_ok_and(|h| IsWindowVisible(h).as_bool()) } }

// ---------- Mission Control ----------
struct Mission { hwnd: HWND, cards: Vec<(Thumb, isize, String, RECT, RECT)>, over: Option<usize>, at: Instant, back: Pixmap, s: f32, done: bool }
thread_local! { static MISSION: RefCell<Option<Mission>> = const { RefCell::new(None) }; }
/// Every open window side by side. Click one to go there.
pub(super) fn mission() {
    if let Some(m) = MISSION.with(|m| m.borrow_mut().take()) { unsafe { let _ = DestroyWindow(m.hwnd); } return }
    unsafe {
        let me = os::GetModuleHandle(); RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(mission_proc), hInstance: me, lpszClassName: w!("GlassDeskMission"), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() });
        let (cx, cy) = shell::cursor(); let (s, (sc, _)) = (os::scale_at(cx, cy), os::screen_at(cx, cy)); let (sw, sh) = (sc.right - sc.left, sc.bottom - sc.top);
        let l: Vec<_> = shell::windows().into_iter().filter(|w| !w.small).take(24).collect();
        let Some(back) = app(|a| { a.over_close(); let g = a.glass(sc); let mut c = Canvas { px: g, s: 1.0, ox: 0.0, oy: 0.0 }; c.rect(0.0, 0.0, sw as f32, sh as f32, 0.0, &[8.0, 10.0, 20.0, 0.5].into()); c.px }) else { return };
        let Ok(h) = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_TOPMOST, w!("GlassDeskMission"), w!("Mission Control"), WS_POPUP, sc.left, sc.top, sw, sh, None, None, Some(me), None) else { return };
        let mut t: Vec<(Thumb, isize, String, RECT)> = l.iter().filter_map(|w| { let r = shell::bounds(shell::hw(w.h)); Some((Thumb::new(h, w.h)?, w.h, w.title.clone(), RECT { left: r.left - sc.left, top: r.top - sc.top, right: r.right - sc.left, bottom: r.bottom - sc.top })) }).collect();
        // rows of equal height, as few as look good
        let n = t.len().max(1); let rows = ((n as f32 * sh as f32 / sw as f32 * 1.5).sqrt().round() as usize).clamp(1, 4); let per = n.div_ceil(rows); let gap = (34.0 * s) as i32;
        let hh = ((sh - (130.0 * s) as i32) / rows as i32 - gap * 2).max(60); let mut cards = vec![]; let mut y = (56.0 * s) as i32;
        while !t.is_empty() {
            let row: Vec<_> = t.drain(..per.min(t.len())).collect();
            let mut wide: Vec<f32> = row.iter().map(|c| { let (a, b) = c.0.size(); if b > 0 { a as f32 / b as f32 * hh as f32 } else { hh as f32 * 1.5 } }).collect();
            let all: f32 = wide.iter().sum::<f32>() + (gap * (row.len() as i32 - 1)) as f32; let k = ((sw as f32 - 2.0 * gap as f32) / all).min(1.0); for w in &mut wide { *w *= k } let rh = (hh as f32 * k) as i32;
            let mut x = (sw as f32 - wide.iter().sum::<f32>() - (gap * (row.len() as i32 - 1)) as f32) / 2.0; let top = y + (hh - rh) / 2;
            for (c, w) in row.into_iter().zip(wide) { cards.push((c.0, c.1, c.2, c.3, RECT { left: x as i32, top, right: (x + w) as i32, bottom: top + rh })); x += w + gap as f32 }
            y += hh + gap * 2;
        }
        MISSION.with(|m| *m.borrow_mut() = Some(Mission { hwnd: h, cards, over: None, at: Instant::now(), back, s, done: false }));
        mission_step(); let _ = SetWindowPos(h, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW); let _ = SetForegroundWindow(h); SetTimer(Some(h), 1, 10, None);
    }
}
/// The windows glide from where they are to their place in the overview.
fn mission_step() {
    MISSION.with(|m| if let Some(m) = m.borrow_mut().as_mut() {
        let t = if os::animations() { (m.at.elapsed().as_secs_f32() / 0.22).min(1.0) } else { 1.0 }; let e = 1.0 - (1.0 - t).powi(3); let mix = |a: i32, b: i32| (a as f32 + (b - a) as f32 * e) as i32;
        for c in &m.cards { c.0.place(RECT { left: mix(c.3.left, c.4.left), top: mix(c.3.top, c.4.top), right: mix(c.3.right, c.4.right), bottom: mix(c.3.bottom, c.4.bottom) }, 255) }
        if t >= 1.0 && !m.done { m.done = true; unsafe { let _ = KillTimer(Some(m.hwnd), 1); let _ = InvalidateRect(Some(m.hwnd), None, false); } }
    })
}
extern "system" fn mission_proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    let hit = || { let (x, y) = ((lp.0 & 0xffff) as i16 as i32, (lp.0 >> 16 & 0xffff) as i16 as i32); MISSION.with(|m| m.borrow().as_ref().and_then(|m| m.cards.iter().position(|c| x >= c.4.left && y >= c.4.top && x < c.4.right && y < c.4.bottom + (30.0 * m.s) as i32))) };
    let end = || { if let Some(m) = MISSION.with(|m| m.borrow_mut().take()) { unsafe { let _ = DestroyWindow(m.hwnd); } } };
    let go = |n: Option<usize>| { let w = MISSION.with(|m| m.borrow().as_ref().and_then(|m| n.and_then(|n| m.cards.get(n).map(|c| c.1)))); end(); if let Some(w) = w { shell::activate(w) } };
    unsafe {
        match m {
            WM_PAINT => {
                let mut p = PAINTSTRUCT::default(); let dc = BeginPaint(h, &mut p);
                MISSION.with(|m| if let Some(m) = m.borrow().as_ref() {
                    let mut c = Canvas { px: m.back.clone(), s: m.s, ox: 0.0, oy: 0.0 }; let z = |v: i32| v as f32 / m.s;
                    if m.done { for (n, k) in m.cards.iter().enumerate() { let r = k.4; if m.over == Some(n) { c.rect(z(r.left) - 7.0, z(r.top) - 7.0, z(r.right - r.left) + 14.0, z(r.bottom - r.top) + 14.0, 12.0, &[94.0, 155.0, 255.0, 0.95].into()) } c.text(&k.2, z(r.left), z(r.bottom) + 9.0, z(r.right - r.left), 20.0, gfx::Put::new(13.0, gfx::Face::TextBold).center(), &gfx::WHITE.into()) } }
                    if m.cards.is_empty() { c.text("No open windows", 0.0, 0.0, z(m.back.width() as i32), z(m.back.height() as i32), gfx::Put::new(24.0, gfx::Face::Display).center().middle(), &gfx::WHITE.into()) }
                    os::show(dc, &c.px)
                }); let _ = EndPaint(h, &p);
            }
            WM_ERASEBKGND => return LRESULT(1),
            WM_TIMER => mission_step(),
            WM_MOUSEMOVE => { let n = hit(); if MISSION.with(|m| m.borrow_mut().as_mut().is_some_and(|m| { let c = m.over != n; m.over = n; c && m.done })) { let _ = InvalidateRect(Some(h), None, false); } }
            WM_LBUTTONUP => go(hit()),
            WM_MBUTTONUP => { if let Some(n) = hit() { let w = MISSION.with(|m| m.borrow().as_ref().map(|m| m.cards[n].1)); if let Some(w) = w { shell::close(w) } end() } }
            WM_KEYDOWN => { let (n, o) = MISSION.with(|m| m.borrow().as_ref().map_or((0, None), |m| (m.cards.len(), m.over))); match wp.0 { 27 => end(), 13 => go(o), 9 | 39 | 40 if n > 0 => { MISSION.with(|m| if let Some(m) = m.borrow_mut().as_mut() { m.over = Some(o.map_or(0, |o| (o + 1) % n)) }); let _ = InvalidateRect(Some(h), None, false); } 37 | 38 if n > 0 => { MISSION.with(|m| if let Some(m) = m.borrow_mut().as_mut() { m.over = Some(o.map_or(n - 1, |o| (o + n - 1) % n)) }); let _ = InvalidateRect(Some(h), None, false); } _ => {} } }
            WM_ACTIVATE if wp.0 & 0xffff == 0 => { let _ = PostMessageW(Some(h), WM_CLOSE, WPARAM(0), LPARAM(0)); }
            WM_CLOSE => end(),
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
