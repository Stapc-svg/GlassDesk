//! The widget panel at the right of the screen, what the Task Manager sign in the top bar shows, and the Windows key.
use super::*;
use crate::{shell, views};
use windows::Win32::{System::{ProcessStatus::*, RemoteDesktop::ProcessIdToSessionId, Threading::*}, UI::Accessibility::{SetWinEventHook, HWINEVENTHOOK}};

pub(super) const SHOWS: &str = "clock,calendar,weather,system,music,todo";
/// How much bigger a widget is in the panel.
fn fit(w: f32) -> f32 { (340.0 / w).min(1.25) }
impl App {
    pub(super) fn side_list(&self) -> Vec<String> { self.cfg.get("WidgetPanelShows").unwrap_or(SHOWS).split(',').map(|x| x.trim().to_string()).filter(|x| self.designs.iter().any(|d| d.0 == *x)).collect() }
    pub(super) fn side_open(&self) -> bool { self.over.as_ref().is_some_and(|o| o.side()) }
    /// Widgets that aren't on the desktop get a copy that lives as long as the panel is open.
    fn side_fill(&mut self) {
        for id in self.side_list() {
            if self.wins.iter().any(|w| w.id == id && !w.roll) || self.side.iter().any(|s| s.0 == id) { continue }
            if let Some(w) = self.fresh(&id) { self.side.push((id, Box::new(w), Instant::now())) }
        }
    }
    /// A new widget from its design, with its own size and what it remembered.
    pub(super) fn fresh(&self, id: &str) -> Option<Widget> {
        let (i, mut d) = self.designs.iter().enumerate().find(|(_, d)| d.0 == id).map(|(i, d)| (i, d.2.clone()))?; let sites = d.sites.clone();
        if let Some((w, h)) = self.cfg.get(&format!("wsize.{id}")).and_then(|k| info::size(id, k.trim())) { d.w = w; d.h = h }
        let mut w = Widget::new(d, Rc::new(Sites { net: self.net.clone(), sites })); w.ours = i < info::builtin().len();
        if id == "photos" { if let Some(p) = &self.photo.0 { w.pics.insert("photo".into(), p.clone()); } }
        if let Ok(Value::Object(o)) = fs::read_to_string(self.data(id)).map(|t| serde_json::from_str(&t).unwrap_or(Value::Null)) { *w.store.borrow_mut() = o.into_iter().map(|(k, v)| (k, v.to_string())).collect() }
        Some(w)
    }
    /// Pictures of all of them, for the panel.
    pub(super) fn side_feed(&mut self) {
        if !self.side_open() { self.side.clear(); return } self.side_fill(); let now = Instant::now(); let w = self.world(); let mut out = vec![]; let s = self.over.as_ref().map_or(1.0, |o| o.scale());
        for id in self.side_list() {
            let draw = |x: &Widget| { let z = fit(x.d.w); let mut c = Canvas::new(x.d.w, x.d.h, z * s); x.draw(&mut c, &w); (id.clone(), Rc::new(c.px), x.d.w * z, x.d.h * z) };
            if let Some(q) = self.wins.iter().find(|q| q.id == id && !q.roll) { if let Body::Widget(x) = &q.body { out.push(draw(x)); continue } }
            if let Some(q) = self.side.iter_mut().find(|q| q.0 == id) { if now >= q.2 { q.1.run(&w, None); q.2 = now + Duration::from_secs_f32(q.1.d.refresh.max(1.0)) } out.push(draw(&q.1)) }
        }
        if let Some(o) = &mut self.over { o.pictures(out) } self.over_draw()
    }
    /// A click on a widget in the panel. It answers with what the widget wants to do.
    pub(super) fn side_click(&mut self, id: &str, x: f32, y: f32) -> Vec<(String, String)> {
        let w = self.world(); let at = |q: &Widget| Some((x / fit(q.d.w), y / fit(q.d.w)));
        let acts = if let Some(i) = self.wins.iter().position(|q| q.id == id && !q.roll) { let a = if let Body::Widget(q) = &mut self.wins[i].body { let p = at(q); q.run(&w, p); std::mem::take(&mut *q.acts.borrow_mut()) } else { vec![] }; self.draw(i); a } else if let Some(q) = self.side.iter_mut().find(|q| q.0 == id) { let p = at(&q.1); q.1.run(&w, p); q.2 = Instant::now(); std::mem::take(&mut *q.1.acts.borrow_mut()) } else { vec![] };
        self.save_side(); self.side_feed(); acts
    }
    fn save_side(&mut self) { for (id, x, _) in &self.side { if x.store_dirty.replace(false) { let j: serde_json::Map<String, Value> = x.store.borrow().iter().filter_map(|(k, v)| Some((k.clone(), serde_json::from_str(v).ok()?))).collect(); let _ = fs::create_dir_all(self.home.join("widgets")); let _ = fs::write(self.data(id), Value::Object(j).to_string()); } } }
}
/// Which widgets are in the panel.
pub(super) fn edit(main: HWND) {
    let Some((all, on)) = app(|a| (a.designs.iter().map(|d| (d.0.clone(), d.1.clone())).collect::<Vec<_>>(), a.side_list())) else { return };
    let mut m = os::Menu::new(); for (id, n) in &all { m.add(n, id, on.contains(id)); } let r = m.show(main);
    app(|a| { a.over_front(); if let Some(id) = r { let mut l = on; if let Some(i) = l.iter().position(|x| *x == id) { l.remove(i); } else { l.push(id) } a.cfg.set("WidgetPanelShows", &l.join(",")); a.touch(); a.weather_next = a.weather_next.min(Instant::now() + Duration::from_secs(if a.forecast.is_null() { 0 } else { 1800 })); a.side_feed() } });
}

// ---------- Task Manager in the top bar ----------
/// The apps of this user that use the most memory: (program, bytes).
fn heavy() -> Vec<(String, u64)> {
    let mut l: HashMap<String, u64> = HashMap::new();
    unsafe {
        let mut mine = 0; let _ = ProcessIdToSessionId(GetCurrentProcessId(), &mut mine); let mut ids = vec![0u32; 4096]; let mut n = 0u32; if !K32EnumProcesses(ids.as_mut_ptr(), (ids.len() * 4) as u32, &mut n).as_bool() { return vec![] }
        for id in &ids[..n as usize / 4] {
            let mut s = u32::MAX; if ProcessIdToSessionId(*id, &mut s).is_err() || s != mine { continue } let Ok(p) = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, *id) else { continue };
            let mut b = [0u16; 1024]; let mut c = 1024; let ok = QueryFullProcessImageNameW(p, PROCESS_NAME_WIN32, PWSTR(b.as_mut_ptr()), &mut c).is_ok(); let mut m = PROCESS_MEMORY_COUNTERS { cb: std::mem::size_of::<PROCESS_MEMORY_COUNTERS>() as u32, ..Default::default() }; let got = K32GetProcessMemoryInfo(p, &mut m, m.cb).as_bool(); let _ = CloseHandle(p);
            if ok && got { let e = String::from_utf16_lossy(&b[..c as usize]); if !e.to_lowercase().contains("\\windows\\system") && !e.to_lowercase().contains("\\systemapps\\") { *l.entry(e).or_default() += m.WorkingSetSize as u64 } }
        }
    }
    let mut l: Vec<_> = l.into_iter().collect(); l.sort_by_key(|x| std::cmp::Reverse(x.1)); l.truncate(9); l
}
fn size(b: u64) -> String { if b >= 1 << 30 { format!("{:.1} GB", b as f64 / (1u64 << 30) as f64) } else { format!("{} MB", b >> 20) } }
pub(super) fn tasks(main: HWND) {
    let Some(w) = app(|a| a.world()) else { return }; let l = heavy(); let open = shell::windows(); let mut m = os::Menu::new(); let pc = |k: &str| format!("{:.0} %", w.system[k].as_f64().unwrap_or(0.0) * 100.0); use crate::lang::t;
    m.note(&format!("{}  {}      {}  {}", t("Processor"), pc("cpu"), t("Memory"), pc("memory"))).line().note(t("Using the most memory"));
    for (i, (e, b)) in l.iter().enumerate() {
        let n = os::file_title(e).unwrap_or_else(|| e.rsplit('\\').next().unwrap_or("").trim_end_matches(".exe").into()); let has = open.iter().any(|w| w.exe.eq_ignore_ascii_case(e));
        let mut s = os::Menu::new(); s.add(if has { "Switch to it" } else { "Open" }, &format!("go:{i}"), false); if has { s.add("Close it", &format!("end:{i}"), false); } s.add("Show in folder", &format!("where:{i}"), false); m.sub(&format!("{n}   {}", size(*b)), s);
    }
    m.line().add("Open Task Manager", "tm", false).add("Startup apps", "start", false); let Some(r) = m.show(main) else { return }; let (k, i) = r.split_once(':').map_or((r.as_str(), 0), |x| (x.0, x.1.parse::<usize>().unwrap_or(0)));
    let mine = || open.iter().filter(|w| l.get(i).is_some_and(|x| w.exe.eq_ignore_ascii_case(&x.0)));
    match k { "tm" => { shell::start("taskmgr.exe", &[]); } "start" => os::open("ms-settings:startupapps"), "go" => match mine().next() { Some(w) => shell::activate(w.h), None => if let Some(x) = l.get(i) { shell::start(&x.0, &[]); } }, "end" => for w in mine() { shell::close(w.h) }, "where" => if let Some(x) = l.get(i) { os::show_in_folder(&x.0) }, _ => {} }
}

// ---------- the Windows key ----------
// Windows says which window comes to the front. When that's the Start menu, Applications opens in its place. No keys are read.
thread_local! { static HOOK: std::cell::Cell<bool> = const { std::cell::Cell::new(false) }; }
/// Opening the real Start menu on purpose lets it through for a moment.
pub(super) static LET: Mutex<Option<Instant>> = Mutex::new(None);
extern "system" fn came(_: HWINEVENTHOOK, _: u32, h: HWND, _: i32, _: i32, _: u32, _: u32) {
    if h.is_invalid() || LET.lock().unwrap().is_some_and(|t| t.elapsed().as_millis() < 1500) { return }
    // on newer Windows the search box in the Start menu comes to the front, which is another program
    let e = shell::exe_of(h).to_lowercase(); say(&e); if !["\\startmenuexperiencehost.exe", "\\searchhost.exe", "\\searchapp.exe", "\\shellexperiencehost.exe"].iter().any(|n| e.ends_with(n)) { return }
    let Some(Some(main)) = app(|a| (a.cfg.on("DockOn", false) && a.cfg.on("WinKeyLaunchpad", true) && a.cfg.on("LaunchpadOn", true)).then_some(a.main)) else { return };
    TRIES.with(|t| t.set(12)); OURS.with(|o| o.set(false)); start_check(main); unsafe { SetTimer(Some(main), 3, 30, None); }
}
thread_local! { static TRIES: std::cell::Cell<u32> = const { std::cell::Cell::new(0) }; }
/// Is it really the Start menu, and not the search? It needs a moment to open.
pub(super) fn start_check(main: HWND) {
    let left = TRIES.with(|t| { let n = t.get(); t.set(n.saturating_sub(1)); n }); if left == 0 { unsafe { let _ = KillTimer(Some(main), 3); } return }
    let open = shell::start_open(); say(&format!("{left} open {open} ours {} front {}", OURS.with(|o| o.get()), shell::exe_of(shell::hw(shell::front()))));
    // Applications is there: the Start menu goes, and the keyboard comes to ours
    let way = std::env::var("GLASSDESK_START").unwrap_or("A".into());
    if OURS.with(|o| o.get()) {
        app(|a| a.over_stay()); if !open { TRIES.with(|t| t.set(0)); if way == "D" && !app(|a| a.over.is_some()).unwrap_or(false) { over::open("apps", "") } app(|a| a.over_front()); say(&format!("done, front {}", shell::exe_of(shell::hw(shell::front())))); return }
        match way.as_str() { "A" | "D" => if left == 28 || left == 8 { say("toggle"); shell::start_close() }, "B" => if left % 6 == 4 { shell::steal(app(|a| a.over.as_ref().map(|o| o.hwnd())).flatten().unwrap_or_default()); say("steal") }, _ => if left == 28 || left == 14 { say("shell"); unsafe { let _ = SetForegroundWindow(GetShellWindow()); } } } return
    }
    if !open { return }
    // pressed again: it closes, like the Start menu
    if over::just_closed("apps") { TRIES.with(|t| t.set(0)); *LET.lock().unwrap() = Some(Instant::now()); shell::start_close(); return }
    *LET.lock().unwrap() = Some(Instant::now()); if way != "D" { over::open("apps", ""); app(|a| a.over_front()); } OURS.with(|o| o.set(true)); TRIES.with(|t| t.set(30)); unsafe { SetTimer(Some(main), 3, 40, None); }
}
fn say(t: &str) { if std::env::var_os("GLASSDESK_HOME").is_some_and(|h| !h.is_empty()) { app(|a| { use std::io::Write; if let Ok(mut f) = fs::OpenOptions::new().append(true).create(true).open(a.home.join("start.txt")) { let _ = writeln!(f, "{} {t}", chrono::Local::now().format("%S%.3f")); } }); } }
thread_local! { static OURS: std::cell::Cell<bool> = const { std::cell::Cell::new(false) }; }
pub(super) fn listen() { if HOOK.with(|h| h.replace(true)) { return } unsafe { SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, None, Some(came), 0, 0, WINEVENT_OUTOFCONTEXT); } }

/// Where Windows and games put screenshots.
pub(super) fn captures() -> Vec<PathBuf> {
    let f = |k: &GUID| os::folder(k).unwrap_or_default(); let (v, p, h) = (f(&FOLDERID_Videos), f(&FOLDERID_Pictures), f(&FOLDERID_Profile)); let mut l = vec![v.join("Captures"), v.join("NVIDIA"), v.join("Radeon ReLive"), p.join("Screenshots"), h.join("OneDrive").join("Pictures").join("Screenshots"), p.join("Steam Screenshots")]; l.retain(|d| d.is_dir()); l.dedup(); l
}
/// The panel as a view: the day, your widgets, and a button to choose them.
pub(super) fn view(h: f32) -> Box<dyn views::View> { Box::new(views::Side::new(h)) }
