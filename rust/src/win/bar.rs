//! The top bar on Windows, the background apps in it, hot corners and rounded screen corners.
use super::*;
use crate::{bar::{self, Spot}, dock::Style, shell, sys};
use windows::Win32::System::{ProcessStatus::K32EnumProcesses, Registry::*, Threading::*};

pub(super) struct Shown { hwnd: HWND, st: Style, s: f32, w: i32, h: i32, sc: RECT, spots: Vec<Spot>, over: Option<usize>, strip: Option<Back>, visible: bool, said: String, /** how often in a row something filled the screen */ full: u32 }
#[derive(Clone, Default, PartialEq)]
pub(super) struct Tray { exe: String, name: String }

impl App {
    pub(super) fn bar_apply(&mut self) {
        let on = self.cfg.on("DockOn", false) && self.cfg.on("MenuBarOn", true);
        if !on { if let Some(b) = self.bar.take() { shell::reserve(b.hwnd, 1, b.sc, 0); unsafe { let _ = DestroyWindow(b.hwnd); } } return }
        let (sc, _) = os::screen_at(0, 0); let s = os::scale_at(0, 0); let h = (self.cfg.num("MenuBarHeight", 28.0).clamp(22.0, 40.0) as f32 * s).round() as i32;
        if self.bar.is_none() { unsafe {
            let me = os::GetModuleHandle(); RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskBar"), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() });
            let Ok(hw) = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, w!("GlassDeskBar"), w!("GlassDesk top bar"), WS_POPUP, sc.left, sc.top, 10, 10, None, None, Some(me), None) else { return };
            self.bar = Some(Shown { hwnd: hw, st: bar::style(&self.cfg, self.dark), s, w: 0, h: 0, sc, spots: vec![], over: None, strip: None, visible: false, said: String::new(), full: 0 });
            sys::ask("look:", self.main.0 as isize, WM_SYS);
        } }
        let b = self.bar.as_mut().unwrap(); b.st = bar::style(&self.cfg, self.dark); b.s = s; b.sc = sc; b.w = sc.right - sc.left; b.h = h; b.strip = None; b.said.clear();
        shell::reserve(b.hwnd, 1, sc, h); self.bar_draw()
    }
    pub(super) fn bar_height(&self) -> i32 { self.bar.as_ref().map_or(0, |b| b.h) }
    fn bar_data(&self) -> Value {
        let mut d = sys::now(); let c = &self.cfg; let w = self.world();
        let front = shell::hw(shell::front()); let front = if shell::class(front) == "GlassDeskMenu" { popup::before() } else { front };
        // what opens over the desktop for a moment isn't the app you use: its name stays
        static LAST: std::sync::atomic::AtomicIsize = std::sync::atomic::AtomicIsize::new(0); let front = if shell::class(front) == "GlassDeskOver" { shell::hw(LAST.load(Ordering::Relaxed)) } else { LAST.store(front.0 as isize, Ordering::Relaxed); front };
        let exe = shell::exe_of(front); let title = shell::title(front);
        let desk = shell::own_panel(front) || exe.to_lowercase().ends_with("\\explorer.exe") && (title.is_empty() || title == "Program Manager");
        d["shows"] = json!(c.get("MenuBarShows").unwrap_or("app,title,tray,battery,wifi,volume,search,control,date")); d["app"] = json!(if desk || exe.is_empty() { "Desktop".to_string() } else if exe.starts_with("shell:") { title.clone() } else { self.names.borrow_mut().entry(exe.clone()).or_insert_with(|| os::file_title(&exe).unwrap_or_else(|| exe.rsplit('\\').next().unwrap_or("").trim_end_matches(".exe").to_string())).clone() });
        d["title"] = json!(if desk { "" } else { &title }); let now = chrono::Local::now(); let t = if c.on("Clock24", true) { "HH:mm" } else { "h:mm tt" };
        let shows = d["shows"].as_str().unwrap_or("").to_string(); d["date"] = json!(crate::when::format(&now, &if shows.contains("date") { format!("ddd d MMM  {t}") } else { t.to_string() }));
        d["battery"] = w.system["battery"].clone(); d["charging"] = w.system["charging"].clone(); d["system"] = w.system; d["net"] = w.cfg["net"].clone(); d["music"] = self.music.clone();
        d["island"] = json!(c.get("MenuBarIsland").unwrap_or("notch")); d["isleshows"] = json!(c.get("MenuBarIslandShows").unwrap_or("cpu,ram")); d["batstyle"] = json!(c.get("MenuBarBattery").unwrap_or("percent"));
        let hidden = c.get("MenuBarTrayHidden").unwrap_or("").to_lowercase(); d["tray"] = json!(self.tray_apps.iter().filter(|t| { let n = t.exe.rsplit('\\').next().unwrap_or("").to_lowercase(); !hidden.split(',').any(|h| h.trim() == n) }).map(|t| json!({ "name": t.name, "exe": t.exe, "icon": t.exe })).collect::<Vec<_>>());
        d
    }
    pub(super) fn bar_draw(&mut self) {
        if self.bar.is_none() { return } let d = self.bar_data(); let Some(mut b) = self.bar.take() else { return };
        let sign = format!("{d}{:?}{}", b.over, b.visible);
        if sign != b.said || b.strip.is_none() {
            b.said = sign; if b.strip.is_none() { let (m, q) = Self::on_screen(RECT { left: b.sc.left, top: b.sc.top, right: b.sc.right, bottom: b.sc.top + b.h }); b.strip = Some(self.wall.back(m, q, &b.st.base, 0.0, b.s, true)) }
            for t in d["tray"].as_array().into_iter().flatten() { let e = t["exe"].as_str().unwrap_or("").to_string(); let k = format!("over:{e}"); if !self.pics.contains_key(&e) && self.asked.insert(k.clone()) { let _ = self.icon_tx.send((k, 72)); } }
            if let Some(px) = Pixmap::new(b.w.max(1) as u32, b.h.max(1) as u32) {
                let mut c = Canvas { px, s: b.s, ox: 0.0, oy: 0.0 }; let pics = &self.pics;
                b.spots = bar::draw(&mut c, &b.st, b.w as f32 / b.s, b.h as f32 / b.s, b.strip.as_ref(), &d, &|i| pics.get(i).cloned().flatten(), b.over);
                present(b.hwnd, &c.px, b.sc.left, b.sc.top);
            }
        }
        self.bar = Some(b)
    }
    /// Three times a second: another app in front? A film over the whole screen?
    pub(super) fn bar_tick(&mut self) {
        self.corners_tick(); if self.bar.is_none() { return }
        self.bar_ticks += 1; if self.bar_ticks % 3 != 0 { return }
        let b = self.bar.as_mut().unwrap(); b.full = if shell::full_screen() { b.full + 1 } else { 0 };
        // it only goes when something stays in full screen: clicking from one window to another doesn't move it
        let show = b.full < 3; if show && b.visible && self.bar_ticks % 9 == 0 { shell::keep_up(b.hwnd) }
        if show != b.visible { b.visible = show; unsafe { if show { let _ = SetWindowPos(b.hwnd, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); } else { let _ = ShowWindow(b.hwnd, SW_HIDE); } } }
        if self.bar_ticks % 60 == 3 { let l = tray(); if l != self.tray_apps { self.tray_apps = l } } if self.bar_ticks % 150 == 0 { sys::ask("look:", self.main.0 as isize, WM_SYS) }
        if show { self.bar_draw() }
    }

    // ---------- corners ----------
    fn corners_tick(&mut self) {
        let Some(l) = self.cfg.get("HotCorners").filter(|l| l.split(',').any(|c| c.trim() != "none" && !c.trim().is_empty())).map(str::to_string) else { return };
        let (x, y) = shell::cursor(); let (s, _) = os::screen_at(x, y); let (left, right, top, bottom) = (x <= s.left + 1, x >= s.right - 2, y <= s.top + 1, y >= s.bottom - 2);
        let c = if top && left { 0 } else if top && right { 1 } else if bottom && left { 2 } else if bottom && right { 3 } else { usize::MAX };
        if c != self.corner.0 { self.corner = (c, Instant::now(), false); return }
        if c == usize::MAX || self.corner.2 || self.corner.1.elapsed().as_millis() < 180 { return } self.corner.2 = true;
        if shell::full_screen() || shell::game_in_front() || unsafe { GetKeyState(1) } < 0 { return }
        let k = match l.split(',').nth(c).map(str::trim).unwrap_or("none") { "mission" => "gd:mission", "launchpad" => "gd:apps", "spotlight" => "gd:search", "desktop" => "gd:desktop", "widgets" => "gd:widgets", "control" => "gd:control", _ => return };
        unsafe { let _ = PostMessageW(Some(self.main), WM_DO, WPARAM(0), LPARAM(0)); } self.todo.push(k.into());
    }
    /// Black corners over every screen, like the display of a Mac. They let every click through.
    pub(super) fn corners_apply(&mut self) {
        for h in self.round.drain(..) { unsafe { let _ = DestroyWindow(h); } }
        let r = self.cfg.num("ScreenCorners", 0.0).clamp(0.0, 40.0) as f32; if r < 1.0 { return }
        unsafe {
            let me = os::GetModuleHandle(); RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(DefWindowProcA_), hInstance: me, lpszClassName: w!("GlassDeskCorner"), ..Default::default() });
            for sc in os::screens() { let s = os::scale_at(sc.left, sc.top); let d = (r * s).ceil() as i32; for k in 0..4 {
                let (x, y) = (if k % 2 == 0 { sc.left } else { sc.right - d }, if k < 2 { sc.top } else { sc.bottom - d });
                let Ok(h) = CreateWindowExW(WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, w!("GlassDeskCorner"), None, WS_POPUP, x, y, d, d, None, None, Some(me), None) else { continue };
                let _ = SetWindowDisplayAffinity(h, WDA_EXCLUDEFROMCAPTURE);
                if let Some(mut p) = Pixmap::new(d as u32, d as u32) { let (cx, cy) = (if k % 2 == 0 { d as f32 } else { 0.0 }, if k < 2 { d as f32 } else { 0.0 }); for yy in 0..d { for xx in 0..d { let a = ((((xx as f32 + 0.5 - cx).powi(2) + (yy as f32 + 0.5 - cy).powi(2)).sqrt() - d as f32) + 0.5).clamp(0.0, 1.0); p.data_mut()[((yy * d + xx) * 4 + 3) as usize] = (a * 255.0) as u8 } } present(h, &p, x, y) }
                let _ = SetWindowPos(h, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); self.round.push(h)
            } }
        }
    }
}
#[allow(non_snake_case)]
extern "system" fn DefWindowProcA_(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT { unsafe { DefWindowProcW(h, m, wp, lp) } }

/// The apps with an icon next to the clock that are running now. Windows 11 keeps a list of them.
fn tray() -> Vec<Tray> {
    let mut known: Vec<(bool, String)> = vec![];
    unsafe {
        let mut k = HKEY::default(); if RegOpenKeyExW(HKEY_CURRENT_USER, w!("Control Panel\\NotifyIconSettings"), None, KEY_READ, &mut k).is_err() { return vec![] }
        for i in 0..400 {
            let mut b = [0u16; 64]; let mut n = 64; if RegEnumKeyExW(k, i, Some(PWSTR(b.as_mut_ptr())), &mut n, None, None, None, None).is_err() { break }
            let mut t = [0u16; 1024]; let mut l = 2048u32; if RegGetValueW(k, PCWSTR(b.as_ptr()), w!("ExecutablePath"), RRF_RT_REG_SZ, None, Some(t.as_mut_ptr() as *mut _), Some(&mut l)).is_err() { continue }
            let mut p = String::from_utf16_lossy(&t[..t.iter().position(|c| *c == 0).unwrap_or(0)]);
            // "{6D809377-…}\Program\app.exe": the first part stands for a folder
            if p.starts_with('{') { if let Some((g, r)) = p.clone().split_once('\\') { if let Some(d) = GUID::try_from(g.trim_matches(['{', '}'])).ok().and_then(|g| os::folder(&g)) { p = d.join(r).to_string_lossy().into_owned() } } }
            let mut on = 0u32; let mut l = 4u32; let _ = RegGetValueW(k, PCWSTR(b.as_ptr()), w!("IsPromoted"), RRF_RT_REG_DWORD, None, Some(&mut on as *mut _ as *mut _), Some(&mut l)); known.push((on == 1, p));
        }
        let _ = RegCloseKey(k);
        let mut ids = vec![0u32; 2048]; let mut n = 0u32; if !K32EnumProcesses(ids.as_mut_ptr(), (ids.len() * 4) as u32, &mut n).as_bool() { return vec![] }
        let mut running = HashSet::new(); for id in &ids[..n as usize / 4] { if let Ok(p) = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, *id) { let mut b = [0u16; 1024]; let mut l = 1024; if QueryFullProcessImageNameW(p, PROCESS_NAME_WIN32, PWSTR(b.as_mut_ptr()), &mut l).is_ok() { running.insert(String::from_utf16_lossy(&b[..l as usize]).to_lowercase()); } let _ = CloseHandle(p); } }
        known.sort_by_key(|k| !k.0); let mut seen = HashSet::new();
        known.into_iter().filter(|(_, p)| { let l = p.to_lowercase(); running.contains(&l) && !l.contains("\\windows\\") && !l.ends_with("glassdesk.exe") && seen.insert(l) }).map(|(_, p)| Tray { name: os::file_title(&p).unwrap_or_else(|| p.rsplit('\\').next().unwrap_or("").trim_end_matches(".exe").into()), exe: p }).collect()
    }
}
fn menu(cmd: &str) {
    let Some((main, look, shows, isle, islands, bat, hidden)) = app(|a| { let g = |k: &str, d: &str| a.cfg.get(k).unwrap_or(d).trim().to_string(); (a.main, g("MenuBarLook", "auto"), g("MenuBarShows", "app,title,tray,battery,wifi,volume,search,control,date"), g("MenuBarIsland", "notch"), g("MenuBarIslandShows", "cpu,ram"), g("MenuBarBattery", "percent"), g("MenuBarTrayHidden", "")) }) else { return };
    let mut m = os::Menu::new(); if let Some(e) = cmd.strip_prefix("tray:") { m.add("Open", "tray", false).add("Hide this icon", "trayhide", false).line(); let _ = e; }
    let mut s = os::Menu::new(); for (k, n) in [("auto", "Like the dock"), ("dark", "Dark"), ("light", "Light"), ("clear", "Clear"), ("black", "Black")] { s.add(n, &format!("MenuBarLook:{k}"), k == look); } m.sub("Look", s);
    let mut s = os::Menu::new(); for (k, n) in bar::SHOWS { s.add(n, &format!("show:{k}"), shows.split(',').any(|x| x.trim() == k)); } if !hidden.is_empty() { s.line().add("Show hidden background apps again", "trayall", false); } m.sub("What it shows", s);
    let mut s = os::Menu::new(); for (k, n) in [("notch", "Notch"), ("pill", "Pill"), ("off", "Nothing")] { s.add(n, &format!("MenuBarIsland:{k}"), k == isle); } s.line(); for (k, n) in [("cpu", "Processor"), ("ram", "Memory"), ("net", "Network speed"), ("music", "Music")] { s.add(n, &format!("isle:{k}"), islands.split(',').any(|x| x.trim() == k)); } m.sub("In the middle", s);
    let mut s = os::Menu::new(); for (k, n) in [("percent", "Picture and number"), ("icon", "Picture"), ("text", "Number")] { s.add(n, &format!("MenuBarBattery:{k}"), k == bat); } m.sub("Battery", s);
    m.line().add("Top bar settings…", "settings", false).add("Turn the top bar off", "off", false);
    let Some(r) = m.show(main) else { return }; let (k, v) = r.split_once(':').unwrap_or((&r, ""));
    let flip = |all: &str, v: &str| { let mut l: Vec<&str> = all.split(',').map(str::trim).filter(|x| !x.is_empty()).collect(); if let Some(i) = l.iter().position(|x| *x == v) { l.remove(i); } else { l.push(v) } l.join(",") };
    match k {
        "tray" => over::command(&cmd.to_string()), "trayhide" => { let n = cmd.rsplit('\\').next().unwrap_or("").to_string(); app(|a| { a.cfg.set("MenuBarTrayHidden", &flip(&hidden, &n)); a.bar_draw() }); } "trayall" => { app(|a| { a.cfg.set("MenuBarTrayHidden", ""); a.bar_draw() }); }
        "show" => { let n = flip(&shows, v); app(|a| { a.cfg.set("MenuBarShows", &n); a.bar_apply(); a.touch() }); } "isle" => { let n = flip(&islands, v); app(|a| { a.cfg.set("MenuBarIslandShows", &n); a.bar_apply(); a.touch() }); }
        "settings" => settings::open(Some(settings::DOCK + 1)), "off" => { app(|a| { a.cfg.set_on("MenuBarOn", false); a.bar_apply(); a.touch() }); }
        k => { app(|a| { a.cfg.set(k, v); a.bar_apply(); a.touch() }); }
    }
}
extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    let at = |a: &App| a.bar.as_ref().and_then(|b| { let (x, y) = ((lp.0 & 0xffff) as i16 as f32 / b.s, (lp.0 >> 16 & 0xffff) as i16 as f32 / b.s); b.spots.iter().rposition(|s| x >= s.r[0] && x < s.r[0] + s.r[2] && y >= 0.0 && y < s.r[3] + 2.0) });
    unsafe {
        match m {
            WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize),
            WM_MOUSEMOVE => { let mut t = TRACKMOUSEEVENT { cbSize: std::mem::size_of::<TRACKMOUSEEVENT>() as u32, dwFlags: TME_LEAVE, hwndTrack: h, dwHoverTime: 0 }; let _ = TrackMouseEvent(&mut t); app(|a| { let n = at(a); if let Some(b) = &mut a.bar { if b.over != n { b.over = n; a.bar_draw() } } }); }
            WM_MOUSELEAVE => { app(|a| { if let Some(b) = &mut a.bar { b.over = None } a.bar_draw() }); }
            WM_LBUTTONUP => { if let Some(c) = app(|a| { let n = at(a)?; a.bar.as_ref().map(|b| b.spots[n].cmd.clone()) }).flatten() { if c == "bar:app" { menu(&c) } else { over::command(&c) } } }
            WM_RBUTTONUP => { let c = app(|a| { let n = at(a)?; a.bar.as_ref().map(|b| b.spots[n].cmd.clone()) }).flatten().unwrap_or_default(); menu(&c) }
            WM_MOUSEWHEEL => { let d = (wp.0 >> 16) as i16; if app(|a| a.bar.as_ref().is_some_and(|b| b.over.is_some_and(|n| b.spots[n].cmd == "volume:"))) == Some(true) { over::command(if d > 0 { "volby:4" } else { "volby:-4" }) } }
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
