//! Talking to Windows: files and icons, the internet, how busy the PC is, music, and small dialogs.
use crate::gfx;
use serde_json::{json, Value};
use std::{ffi::c_void, mem::{size_of, zeroed}, path::PathBuf, ptr::{null, null_mut}, sync::{atomic::{AtomicBool, Ordering}, Mutex}};
use tiny_skia::Pixmap;
use windows::{core::*, Win32::{
    Foundation::*, Graphics::Gdi::*, NetworkManagement::IpHelper::*, Networking::WinHttp::*, Storage::FileSystem::*, System::{Com::*, Ole::*, Power::*, Registry::*, SystemInformation::*, Threading::*},
    UI::{HiDpi::*, Input::KeyboardAndMouse::*, Shell::*, WindowsAndMessaging::*},
}};

pub fn w(s: &str) -> Vec<u16> { s.encode_utf16().chain([0]).collect() }
pub fn pc(v: &[u16]) -> PCWSTR { PCWSTR(v.as_ptr()) }

// ---------- folders, wallpaper, dark mode ----------
pub fn folder(id: &GUID) -> Option<PathBuf> {
    unsafe { let p = SHGetKnownFolderPath(id, KF_FLAG_DEFAULT, None).ok()?; let s = p.to_string().ok(); CoTaskMemFree(Some(p.0 as *const c_void)); s.map(PathBuf::from) }
}
pub fn wallpaper() -> String {
    let mut b = [0u16; 1024];
    unsafe { let _ = SystemParametersInfoW(SPI_GETDESKWALLPAPER, b.len() as u32, Some(b.as_mut_ptr() as *mut c_void), Default::default()); }
    String::from_utf16_lossy(&b[..b.iter().position(|c| *c == 0).unwrap_or(0)])
}
pub fn desktop_color() -> [f32; 4] { let c = unsafe { GetSysColor(COLOR_BACKGROUND) }; [(c & 255) as f32, (c >> 8 & 255) as f32, (c >> 16 & 255) as f32, 1.0] }
pub fn dark_mode() -> bool {
    let (mut v, mut n) = (1u32, 4u32);
    unsafe { RegGetValueW(HKEY_CURRENT_USER, w!("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"), w!("AppsUseLightTheme"), RRF_RT_REG_DWORD, None, Some(&mut v as *mut _ as *mut c_void), Some(&mut n)) }.is_ok() && v == 0
}
pub fn scale_at(x: i32, y: i32) -> f32 {
    unsafe { let m = MonitorFromPoint(POINT { x, y }, MONITOR_DEFAULTTONEAREST); let (mut a, mut b) = (96, 96); let _ = GetDpiForMonitor(m, MDT_EFFECTIVE_DPI, &mut a, &mut b); (a as f32 / 96.0).clamp(0.5, 5.0) }
}
/// The screen a point is on: all of it, and the part without the taskbar.
pub fn screen_at(x: i32, y: i32) -> (RECT, RECT) {
    unsafe { let m = MonitorFromPoint(POINT { x, y }, MONITOR_DEFAULTTONEAREST); let mut i = MONITORINFO { cbSize: size_of::<MONITORINFO>() as u32, ..zeroed() }; let _ = GetMonitorInfoW(m, &mut i); (i.rcMonitor, i.rcWork) }
}
pub fn on_a_screen(r: RECT) -> bool { unsafe { !MonitorFromRect(&r, MONITOR_DEFAULTTONULL).is_invalid() } }
/// A game, a film or a presentation fills the screen: nobody can see the desktop.
pub fn busy_screen() -> bool { unsafe { SHQueryUserNotificationState() }.is_ok_and(|s| s == QUNS_RUNNING_D3D_FULL_SCREEN || s == QUNS_PRESENTATION_MODE || s == QUNS_BUSY) }

fn icon_list() -> Option<HWND> {
    unsafe {
        let mut view = FindWindowW(w!("Progman"), None).ok().and_then(|p| FindWindowExW(Some(p), None, w!("SHELLDLL_DefView"), None).ok());
        let mut worker = None;
        while view.is_none() { worker = Some(FindWindowExW(None, worker, w!("WorkerW"), None).ok()?); view = FindWindowExW(worker, None, w!("SHELLDLL_DefView"), None).ok() }
        FindWindowExW(view, None, w!("SysListView32"), None).ok()
    }
}
/// Hides Windows' own desktop icons while the panels show them. Not a setting: they're back when GlassDesk closes.
pub fn desktop_icons(show: bool) { if let Some(l) = icon_list() { unsafe { let _ = ShowWindow(l, if show { SW_SHOWNA } else { SW_HIDE }); } } }

pub fn open(what: &str) { unsafe { ShellExecuteW(None, w!("open"), pc(&w(what)), None, None, SW_SHOWNORMAL); } }
pub fn message(owner: HWND, title: &str, text: &str) { unsafe { MessageBoxW(Some(owner), pc(&w(text)), pc(&w(title)), MB_OK | MB_ICONINFORMATION); } }
pub fn sure(owner: HWND, title: &str, text: &str) -> bool { unsafe { MessageBoxW(Some(owner), pc(&w(text)), pc(&w(title)), MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2) == IDYES } }

/// Moves, copies or deletes files the way File Explorer does: with its progress window, its questions and Ctrl+Z.
pub fn files(owner: HWND, what: u32, from: &[String], to: Option<&str>) -> bool {
    let from: Vec<u16> = from.iter().flat_map(|f| w(f)).chain([0]).collect();
    let to: Vec<u16> = to.map(|t| w(t).into_iter().chain([0]).collect()).unwrap_or(vec![0, 0]);
    let mut o = SHFILEOPSTRUCTW { hwnd: owner, wFunc: what, pFrom: pc(&from), pTo: pc(&to), fFlags: FOF_ALLOWUNDO.0 as u16, ..Default::default() };
    unsafe { SHFileOperationW(&mut o) == 0 && !o.fAnyOperationsAborted.as_bool() }
}

// ---------- icons ----------
fn from_bitmap(b: HBITMAP) -> Option<Pixmap> {
    unsafe {
        let mut m: BITMAP = zeroed();
        if GetObjectW(b.into(), size_of::<BITMAP>() as i32, Some(&mut m as *mut _ as *mut c_void)) == 0 || m.bmWidth <= 0 || m.bmHeight == 0 { return None }
        let (iw, ih) = (m.bmWidth, m.bmHeight.abs());
        let mut i = BITMAPINFO { bmiHeader: BITMAPINFOHEADER { biSize: size_of::<BITMAPINFOHEADER>() as u32, biWidth: iw, biHeight: -ih, biPlanes: 1, biBitCount: 32, ..Default::default() }, ..Default::default() };
        let mut p = Pixmap::new(iw as u32, ih as u32)?;
        let dc = GetDC(None);
        let n = GetDIBits(dc, b, 0, ih as u32, Some(p.data_mut().as_mut_ptr() as *mut c_void), &mut i, DIB_RGB_COLORS);
        ReleaseDC(None, dc);
        if n == 0 { return None }
        if p.data().iter().all(|q| *q == 0) { return None } // nothing in it: we draw our own icon
        let solid = p.data().chunks_exact(4).all(|q| q[3] == 0);
        for q in p.data_mut().chunks_exact_mut(4) { q.swap(0, 2); if solid { q[3] = 255 } for k in 0..3 { q[k] = q[k].min(q[3]) } }
        Some(p)
    }
}
fn from_icon(i: HICON) -> Option<Pixmap> { unsafe { let mut n: ICONINFO = zeroed(); GetIconInfo(i, &mut n).ok()?; let p = from_bitmap(n.hbmColor); let _ = DeleteObject(n.hbmColor.into()); let _ = DeleteObject(n.hbmMask.into()); p } }
pub fn icon(path: &str, size: i32) -> Option<Pixmap> {
    unsafe {
        if path == crate::fence::RECYCLE {
            let mut q = SHQUERYRBINFO { cbSize: size_of::<SHQUERYRBINFO>() as u32, ..Default::default() };
            let full = SHQueryRecycleBinW(None, &mut q).is_ok() && q.i64NumItems > 0;
            let mut s = SHSTOCKICONINFO { cbSize: size_of::<SHSTOCKICONINFO>() as u32, ..zeroed() };
            SHGetStockIconInfo(if full { SIID_RECYCLERFULL } else { SIID_RECYCLER }, SHGSI_ICON, &mut s).ok()?;
            let p = from_icon(s.hIcon); let _ = DestroyIcon(s.hIcon); return p;
        }
        let f: IShellItemImageFactory = SHCreateItemFromParsingName(pc(&w(path)), None).ok()?;
        let b = f.GetImage(SIZE { cx: size, cy: size }, SIIGBF_RESIZETOFIT).ok()?;
        let p = from_bitmap(b); let _ = DeleteObject(b.into()); p
    }
}

// ---------- the internet ----------
/// Gets a page over https. Every address, also the ones a site sends us on to, must pass `allowed`.
pub fn get(url: &str, allowed: &dyn Fn(&str) -> bool) -> std::result::Result<String, String> {
    let mut url = url.to_string();
    for _ in 0..4 {
        if !allowed(&url) { return Err("The site sent us on to an address that isn't in this widget's list".into()) }
        match once(&url)? { (301..=308, _, Some(to)) => url = to, (200..=299, body, _) => return Ok(body), (n, ..) => return Err(format!("The site answered {n}")) }
    }
    Err("The site keeps sending us somewhere else".into())
}
struct Handle(*mut c_void);
impl Drop for Handle { fn drop(&mut self) { if !self.0.is_null() { unsafe { let _ = WinHttpCloseHandle(self.0); } } } }
fn once(url: &str) -> std::result::Result<(u32, String, Option<String>), String> {
    let gone = || "The site can't be reached".to_string();
    let rest = url.strip_prefix("https://").ok_or("Only https addresses work")?;
    let (host, path) = match rest.find(['/', '?']) { Some(i) => (&rest[..i], if rest[i..].starts_with('?') { format!("/{}", &rest[i..]) } else { rest[i..].to_string() }), None => (rest, "/".into()) };
    let path = path.split('#').next().unwrap_or("/").replace(' ', "%20");
    unsafe {
        let s = Handle(WinHttpOpen(pc(&w(concat!("GlassDesk/", env!("CARGO_PKG_VERSION")))), WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, None, None, 0)); if s.0.is_null() { return Err(gone()) }
        let _ = WinHttpSetTimeouts(s.0, 10000, 10000, 15000, 15000);
        let c = Handle(WinHttpConnect(s.0, pc(&w(host)), INTERNET_DEFAULT_HTTPS_PORT, 0)); if c.0.is_null() { return Err(gone()) }
        let r = Handle(WinHttpOpenRequest(c.0, w!("GET"), pc(&w(&path)), None, None, null(), WINHTTP_FLAG_SECURE)); if r.0.is_null() { return Err(gone()) }
        // no cookies, no Windows sign-in, and we follow redirects ourselves
        let off = WINHTTP_DISABLE_COOKIES | WINHTTP_DISABLE_REDIRECTS | WINHTTP_DISABLE_AUTHENTICATION;
        let _ = WinHttpSetOption(Some(r.0), WINHTTP_OPTION_DISABLE_FEATURE, Some(&off.to_ne_bytes()));
        WinHttpSendRequest(r.0, None, None, 0, 0, 0).map_err(|_| gone())?;
        WinHttpReceiveResponse(r.0, null_mut()).map_err(|_| gone())?;
        let (mut code, mut n) = (0u32, 4u32);
        WinHttpQueryHeaders(r.0, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, None, Some(&mut code as *mut _ as *mut c_void), &mut n, null_mut()).map_err(|_| gone())?;
        let mut to = None;
        if (301..=308).contains(&code) { let mut b = [0u16; 2100]; let mut n = 4200u32; if WinHttpQueryHeaders(r.0, WINHTTP_QUERY_LOCATION, None, Some(b.as_mut_ptr() as *mut c_void), &mut n, null_mut()).is_ok() { let l = String::from_utf16_lossy(&b[..n as usize / 2]); to = Some(if l.starts_with('/') { format!("https://{host}{l}") } else { l }) } }
        let (mut body, mut b) = (Vec::new(), vec![0u8; 32768]);
        loop {
            let mut n = 0;
            WinHttpReadData(r.0, b.as_mut_ptr() as *mut c_void, b.len() as u32, &mut n).map_err(|_| gone())?;
            if n == 0 { break }
            body.extend_from_slice(&b[..n as usize]);
            if body.len() > 2_000_000 { return Err("This page is too big".into()) }
        }
        Ok((code, String::from_utf8_lossy(&body).into_owned(), to))
    }
}
/// True when a name leads to your own network: widgets from other people may not look there.
pub fn private(url: &str) -> bool {
    use std::net::{IpAddr, ToSocketAddrs};
    let host = url.trim_start_matches("https://").split(['/', '?']).next().unwrap_or("");
    let own = |i: IpAddr| match i { IpAddr::V4(a) => a.is_private() || a.is_loopback() || a.is_link_local() || a.is_unspecified() || a.is_multicast() || a.octets()[0] == 100 && a.octets()[1] & 0xc0 == 64, IpAddr::V6(a) => a.is_loopback() || a.is_unspecified() || a.segments()[0] & 0xfe00 == 0xfc00 || a.segments()[0] & 0xffc0 == 0xfe80 || a.to_ipv4_mapped().is_some_and(|v| v.is_private() || v.is_loopback()) };
    (host, 443).to_socket_addrs().map(|mut l| l.any(|a| own(a.ip()))).unwrap_or(false)
}

// ---------- how the PC is doing ----------
#[derive(Default)]
pub struct Stats { idle: u64, all: u64, pub cpu: f64, inn: u64, out: u64, at: Option<std::time::Instant>, down: Vec<f64>, up: Vec<f64> }
impl Stats {
    pub fn tick(&mut self, net: bool) {
        let t = |f: FILETIME| (f.dwHighDateTime as u64) << 32 | f.dwLowDateTime as u64;
        unsafe {
            let (mut i, mut k, mut u) = (zeroed(), zeroed(), zeroed());
            if GetSystemTimes(Some(&mut i), Some(&mut k), Some(&mut u)).is_ok() {
                let (idle, all) = (t(i), t(k) + t(u));
                let (di, da) = (idle.saturating_sub(self.idle), all.saturating_sub(self.all));
                if self.all > 0 && da > 0 { self.cpu = self.cpu * 0.4 + 0.6 * (1.0 - di as f64 / da as f64).clamp(0.0, 1.0) }
                self.idle = idle; self.all = all;
            }
            if !net { return }
            let mut p: *mut MIB_IF_TABLE2 = null_mut();
            if GetIfTable2(&mut p).is_ok() && !p.is_null() {
                let rows = std::slice::from_raw_parts((*p).Table.as_ptr(), (*p).NumEntries as usize);
                // only real network cards that are connected; Windows also lists filters on top of them
                let l: Vec<_> = rows.iter().filter(|r| r.OperStatus.0 == 1 && r.InterfaceAndOperStatusFlags._bitfield & 1 == 1 && r.InterfaceAndOperStatusFlags._bitfield & 2 == 0).collect();
                let (a, b) = (l.iter().map(|r| r.InOctets).sum::<u64>(), l.iter().map(|r| r.OutOctets).sum::<u64>());
                FreeMibTable(p as *const c_void);
                let now = std::time::Instant::now();
                if let Some(at) = self.at { let s = (now - at).as_secs_f64().max(0.1); if self.inn > 0 { self.down.push(a.saturating_sub(self.inn) as f64 / s); self.up.push(b.saturating_sub(self.out) as f64 / s) } }
                for v in [&mut self.down, &mut self.up] { while v.len() < 32 { v.insert(0, 0.0) } if v.len() > 32 { v.remove(0); } }
                self.at = Some(now); self.inn = a; self.out = b;
            }
        }
    }
    pub fn net(&self) -> Value { json!({ "down": self.down.last().unwrap_or(&0.0), "up": self.up.last().unwrap_or(&0.0), "hd": if self.down.is_empty() { vec![0.0; 32] } else { self.down.clone() }, "hu": if self.up.is_empty() { vec![0.0; 32] } else { self.up.clone() } }) }
    pub fn system(&self, drives: &[Value]) -> Value {
        unsafe {
            let mut m = MEMORYSTATUSEX { dwLength: size_of::<MEMORYSTATUSEX>() as u32, ..Default::default() }; let _ = GlobalMemoryStatusEx(&mut m);
            let mut p: SYSTEM_POWER_STATUS = zeroed(); let _ = GetSystemPowerStatus(&mut p);
            let has = p.BatteryFlag != 128 && p.BatteryLifePercent <= 100;
            let d = drives.first().map(|d| 1.0 - d["free"].as_f64().unwrap_or(0.0) / d["total"].as_f64().unwrap_or(1.0).max(1.0)).unwrap_or(0.0);
            json!({ "cpu": self.cpu, "memory": if m.ullTotalPhys > 0 { 1.0 - m.ullAvailPhys as f64 / m.ullTotalPhys as f64 } else { 0.0 }, "disk": d, "battery": if has { json!(p.BatteryLifePercent as f64 / 100.0) } else { Value::Null }, "charging": has && p.ACLineStatus == 1 })
        }
    }
}
pub fn drives() -> Vec<Value> {
    let mask = unsafe { GetLogicalDrives() };
    (0..26).filter(|i| mask >> i & 1 == 1).filter_map(|i| {
        let root = format!("{}:\\", (b'A' + i as u8) as char);
        unsafe {
            if !matches!(GetDriveTypeW(pc(&w(&root))), 2 | 3) { return None } // built in, or a USB stick
            let (mut free, mut total) = (0u64, 0u64);
            GetDiskFreeSpaceExW(pc(&w(&root)), Some(&mut free), Some(&mut total), None).ok()?;
            (total > 0).then(|| json!({ "name": &root[..2], "total": total, "free": free }))
        }
    }).collect()
}

// ---------- music ----------
pub static MUSIC_ON: AtomicBool = AtomicBool::new(false);
pub static MUSIC: Mutex<(Value, Vec<String>)> = Mutex::new((Value::Null, vec![]));
/// Listens to whatever plays music (Spotify, a browser …) on a thread of its own, only while a widget needs it.
pub fn music_thread() {
    std::thread::spawn(|| {
        use windows::Media::Control::*;
        unsafe { let _ = CoInitializeEx(None, COINIT_MULTITHREADED); }
        let mut m: Option<GlobalSystemMediaTransportControlsSessionManager> = None;
        loop {
            std::thread::sleep(std::time::Duration::from_millis(500));
            if !MUSIC_ON.load(Ordering::Relaxed) { continue }
            if m.is_none() { m = GlobalSystemMediaTransportControlsSessionManager::RequestAsync().and_then(|o| o.get()).ok(); if m.is_none() { std::thread::sleep(std::time::Duration::from_secs(20)); continue } }
            let Ok(s) = m.as_ref().unwrap().GetCurrentSession() else { MUSIC.lock().unwrap().0 = Value::Null; continue };
            let todo = std::mem::take(&mut MUSIC.lock().unwrap().1);
            for t in todo { let _ = if t == "nextSong" { s.TrySkipNextAsync() } else { s.TryTogglePlayPauseAsync() }.and_then(|o| o.get()); }
            let v = (|| -> Result<Value> { let p = s.TryGetMediaPropertiesAsync()?.get()?; let on = s.GetPlaybackInfo()?.PlaybackStatus()? == GlobalSystemMediaTransportControlsSessionPlaybackStatus::Playing; Ok(json!({ "title": p.Title()?.to_string(), "artist": p.Artist()?.to_string(), "playing": on })) })().unwrap_or(Value::Null);
            MUSIC.lock().unwrap().0 = if v["title"].as_str().is_none_or(str::is_empty) { Value::Null } else { v };
        }
    });
}

// ---------- dragging files ----------
/// Asks the folder that holds some files for their data (to drag) or for their menu.
fn from_shell<T: Interface>(owner: HWND, paths: &[String]) -> Result<T> {
    unsafe {
        let mut l = vec![];
        for p in paths { let mut i = null_mut(); if SHParseDisplayName(pc(&w(p)), None, &mut i, 0, None).is_ok() { l.push(i) } }
        let r = (|| {
            let first = *l.first().ok_or(Error::from(E_FAIL))?;
            let mut last = null_mut();
            let folder: IShellFolder = SHBindToParent(first, Some(&mut last))?;
            let children: Vec<*const _> = l.iter().map(|i| ILFindLastID(*i) as *const _).collect();
            folder.GetUIObjectOf::<T>(owner, &children, None)
        })();
        for i in l { CoTaskMemFree(Some(i as *const c_void)) }
        r
    }
}
/// Starts dragging files, to anywhere: another panel, a folder, an e-mail.
pub fn drag(hwnd: HWND, paths: &[String]) {
    // one folder at a time: your own desktop and the one all users share are two folders
    let parent = |p: &String| std::path::Path::new(p).parent().map(|q| q.to_path_buf());
    let l: Vec<String> = paths.iter().filter(|p| parent(p) == parent(&paths[0])).cloned().collect();
    unsafe { if let Ok(d) = from_shell::<IDataObject>(hwnd, &l) { let src: IDropSource = Source.into(); let mut e = DROPEFFECT_NONE; let _ = DoDragDrop(&d, &src, DROPEFFECT_COPY | DROPEFFECT_MOVE | DROPEFFECT_LINK, &mut e); } }
}
#[implement(IDropSource)]
struct Source;
impl IDropSource_Impl for Source_Impl {
    fn QueryContinueDrag(&self, esc: BOOL, k: windows::Win32::System::SystemServices::MODIFIERKEYS_FLAGS) -> HRESULT { if esc.as_bool() { DRAGDROP_S_CANCEL } else if k.0 & 1 == 0 { DRAGDROP_S_DROP } else { S_OK } }
    fn GiveFeedback(&self, _: DROPEFFECT) -> HRESULT { DRAGDROP_S_USEDEFAULTCURSORS }
}
pub fn dropped(d: &IDataObject) -> Vec<String> {
    unsafe {
        let f = FORMATETC { cfFormat: 15, ptd: null_mut(), dwAspect: DVASPECT_CONTENT.0, lindex: -1, tymed: TYMED_HGLOBAL.0 as u32 };
        let Ok(mut m) = d.GetData(&f) else { return vec![] };
        let h = HDROP(m.u.hGlobal.0);
        let out = (0..DragQueryFileW(h, u32::MAX, None)).map(|i| { let mut b = vec![0u16; DragQueryFileW(h, i, None) as usize + 1]; let n = DragQueryFileW(h, i, Some(&mut b)) as usize; String::from_utf16_lossy(&b[..n]) }).collect();
        ReleaseStgMedium(&mut m);
        out
    }
}

// ---------- menus ----------
pub struct Menu { pub h: HMENU, pub ids: Vec<(usize, String)> }
thread_local! { static NEXT: std::cell::Cell<usize> = const { std::cell::Cell::new(5000) }; }
impl Menu {
    pub fn new() -> Menu { Menu { h: unsafe { CreatePopupMenu() }.unwrap_or_default(), ids: vec![] } }
    pub fn add(&mut self, text: &str, what: &str, tick: bool) -> &mut Menu {
        let n = NEXT.with(|c| { let n = if c.get() > 30000 { 5000 } else { c.get() }; c.set(n + 1); n });
        let _ = unsafe { AppendMenuW(self.h, MF_STRING | if tick { MF_CHECKED } else { MF_UNCHECKED }, n, pc(&w(&text.replace('&', "&&")))) };
        self.ids.push((n, what.into())); self
    }
    pub fn line(&mut self) -> &mut Menu { let _ = unsafe { AppendMenuW(self.h, MF_SEPARATOR, 0, None) }; self }
    pub fn sub(&mut self, text: &str, m: Menu) -> &mut Menu { let _ = unsafe { AppendMenuW(self.h, MF_POPUP, m.h.0 as usize, pc(&w(text))) }; self.ids.extend(m.ids); self }
    pub fn show(&self, owner: HWND) -> Option<String> { let n = self.track(owner); self.ids.iter().find(|i| i.0 == n).map(|i| i.1.clone()) }
    fn track(&self, owner: HWND) -> usize {
        unsafe {
            let mut p = POINT::default(); let _ = GetCursorPos(&mut p); let _ = SetForegroundWindow(owner);
            let n = TrackPopupMenu(self.h, TPM_RETURNCMD | TPM_RIGHTBUTTON, p.x, p.y, None, owner, None).0 as usize;
            let _ = PostMessageW(Some(owner), WM_NULL, WPARAM(0), LPARAM(0)); let _ = DestroyMenu(self.h); n
        }
    }
}
thread_local! { static SHELL: std::cell::RefCell<Option<IContextMenu2>> = const { std::cell::RefCell::new(None) }; }
/// "Open with" and "Send to" fill themselves while the menu is open.
pub fn menu_message(m: u32, wp: WPARAM, lp: LPARAM) -> bool { if !matches!(m, WM_INITMENUPOPUP | WM_DRAWITEM | WM_MEASUREITEM) { return false } let s = SHELL.with(|s| s.borrow().clone()); s.is_some_and(|c| unsafe { c.HandleMenuMsg(m, wp, lp) }.is_ok()) }
/// Our own lines first, then the real Windows menu of the file.
pub fn file_menu(owner: HWND, path: &str, mut own: Menu) -> Option<String> {
    unsafe {
        let shell = from_shell::<IContextMenu>(owner, &[path.to_string()]).ok();
        if let Some(s) = &shell { own.line(); let n = GetMenuItemCount(Some(own.h)).max(0) as u32; let _ = s.QueryContextMenu(own.h, n, 1, 4999, CMF_NORMAL); SHELL.with(|c| *c.borrow_mut() = s.cast().ok()) }
        let n = own.track(owner);
        SHELL.with(|c| *c.borrow_mut() = None);
        if n == 0 { return None }
        if n >= 5000 { return own.ids.iter().find(|i| i.0 == n).map(|i| i.1.clone()) }
        if let Some(s) = shell { let c = CMINVOKECOMMANDINFO { cbSize: size_of::<CMINVOKECOMMANDINFO>() as u32, hwnd: owner, lpVerb: PCSTR((n - 1) as *const u8), nShow: SW_SHOWNORMAL.0, ..Default::default() }; let _ = s.InvokeCommand(&c); }
        None
    }
}

// ---------- a small window that asks for a text ----------
struct Ask { edit: HWND, out: Option<String>, done: bool, many: bool }
thread_local! { static ASK: std::cell::RefCell<Option<Ask>> = const { std::cell::RefCell::new(None) }; }
extern "system" fn ask_proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        match m {
            WM_COMMAND if wp.0 & 0xffff == 1 || wp.0 & 0xffff == 2 => {
                let ok = wp.0 & 0xffff == 1; let e = ASK.with(|a| a.borrow().as_ref().map(|a| a.edit));
                if let Some(e) = e { let mut b = vec![0u16; GetWindowTextLengthW(e) as usize + 1]; let n = GetWindowTextW(e, &mut b) as usize; ASK.with(|a| if let Some(a) = a.borrow_mut().as_mut() { if ok { a.out = Some(String::from_utf16_lossy(&b[..n])) } a.done = true }) }
                LRESULT(0)
            }
            WM_CLOSE => { ASK.with(|a| if let Some(a) = a.borrow_mut().as_mut() { a.done = true }); LRESULT(0) }
            _ => DefWindowProcW(h, m, wp, lp),
        }
    }
}
/// Asks for one line, or for a longer text with `many`. None: the person pressed Cancel.
pub fn ask(title: &str, label: &str, text: &str, many: bool) -> Option<String> {
    unsafe {
        if ASK.with(|a| a.borrow().is_some()) { return None }
        let me = GetModuleHandle();
        let c = WNDCLASSW { lpfnWndProc: Some(ask_proc), hInstance: me, lpszClassName: w!("GlassDeskAsk"), hbrBackground: HBRUSH((COLOR_BTNFACE.0 + 1) as *mut c_void), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), hIcon: app_icon(), ..Default::default() };
        RegisterClassW(&c);
        let mut p = POINT::default(); let _ = GetCursorPos(&mut p);
        let (s, (_, wa)) = (scale_at(p.x, p.y), screen_at(p.x, p.y)); let z = |v: i32| (v as f32 * s) as i32;
        let (cw, ch) = (z(440), z(if many { 340 } else { 150 }));
        let (x, y) = ((wa.left + wa.right - cw) / 2, (wa.top + wa.bottom - ch) / 2);
        let h = CreateWindowExW(WS_EX_TOPMOST | WS_EX_DLGMODALFRAME, w!("GlassDeskAsk"), pc(&w(title)), WS_POPUP | WS_CAPTION | WS_SYSMENU, x, y, cw, ch, None, None, Some(me), None).ok()?;
        let mut r = RECT::default(); let _ = GetClientRect(h, &mut r);
        let font = { let mut f = LOGFONTW { lfHeight: -z(14), lfQuality: CLEARTYPE_QUALITY, ..Default::default() }; for (d, c) in f.lfFaceName.iter_mut().zip("Segoe UI".encode_utf16()) { *d = c } CreateFontIndirectW(&f) };
        let put = |class: PCWSTR, t: &str, st: u32, x: i32, y: i32, cw: i32, ch: i32, id: isize, ex: WINDOW_EX_STYLE| { let c = CreateWindowExW(ex, class, pc(&w(t)), WS_CHILD | WS_VISIBLE | WINDOW_STYLE(st), x, y, cw, ch, Some(h), Some(HMENU(id as *mut c_void)), Some(me), None).unwrap_or_default(); SendMessageW(c, WM_SETFONT, Some(WPARAM(font.0 as usize)), Some(LPARAM(1))); c };
        let (m, bw, bh) = (z(16), z(92), z(32));
        put(w!("STATIC"), label, 0, m, z(12), r.right - 2 * m, z(20), 0, Default::default());
        let eh = if many { r.bottom - z(36) - bh - 2 * m } else { z(28) };
        let e = put(w!("EDIT"), &text.replace('\r', "").replace('\n', "\r\n"), WS_TABSTOP.0 | if many { (ES_MULTILINE | ES_AUTOVSCROLL | ES_WANTRETURN) as u32 | WS_VSCROLL.0 } else { ES_AUTOHSCROLL as u32 }, m, z(36), r.right - 2 * m, eh, 100, WS_EX_CLIENTEDGE);
        put(w!("BUTTON"), if many { "Save" } else { "OK" }, WS_TABSTOP.0 | BS_DEFPUSHBUTTON as u32, r.right - m - 2 * bw - z(8), r.bottom - m - bh, bw, bh, 1, Default::default());
        put(w!("BUTTON"), "Cancel", WS_TABSTOP.0, r.right - m - bw, r.bottom - m - bh, bw, bh, 2, Default::default());
        ASK.with(|a| *a.borrow_mut() = Some(Ask { edit: e, out: None, done: false, many }));
        let _ = ShowWindow(h, SW_SHOW); let _ = SetForegroundWindow(h); let _ = SetFocus(Some(e));
        if !many { SendMessageW(e, 0xB1, Some(WPARAM(0)), Some(LPARAM(-1))); }
        let mut msg = MSG::default();
        while !ASK.with(|a| a.borrow().as_ref().is_none_or(|a| a.done)) {
            if !GetMessageW(&mut msg, None, 0, 0).as_bool() { PostQuitMessage(0); break }
            if msg.message == WM_KEYDOWN && msg.wParam.0 == 27 { ASK.with(|a| if let Some(a) = a.borrow_mut().as_mut() { a.done = true }); continue }
            if msg.message == WM_KEYDOWN && msg.wParam.0 == 13 && (GetKeyState(17) < 0 || !ASK.with(|a| a.borrow().as_ref().is_some_and(|a| a.many))) { SendMessageW(h, WM_COMMAND, Some(WPARAM(1)), None); continue }
            if !IsDialogMessageW(h, &msg).as_bool() { let _ = TranslateMessage(&msg); DispatchMessageW(&msg); }
        }
        let out = ASK.with(|a| a.borrow_mut().take()).and_then(|a| a.out);
        let _ = DestroyWindow(h); let _ = DeleteObject(font.into());
        out.map(|t| t.replace('\r', ""))
    }
}
#[allow(non_snake_case)]
pub fn GetModuleHandle() -> HINSTANCE { unsafe { windows::Win32::System::LibraryLoader::GetModuleHandleW(None) }.map(|m| m.into()).unwrap_or_default() }

/// Our icon, made from the same picture as the logo.
pub fn app_icon() -> HICON {
    thread_local! { static I: HICON = make_icon(); }
    I.with(|i| *i)
}
fn make_icon() -> HICON {
    unsafe {
        let Some(l) = gfx::decode(include_bytes!("../assets/logo.png")) else { return Default::default() };
        let n = GetSystemMetrics(SM_CXICON).max(32); let p = gfx::shrink(&l, 0, 0, l.width(), l.height(), n as u32, n as u32);
        let (b, bits) = dib(n, n); if bits.is_null() { return Default::default() }
        copy(&p, bits);
        let mask = CreateBitmap(n, n, 1, 1, None);
        let i = CreateIconIndirect(&ICONINFO { fIcon: true.into(), xHotspot: 0, yHotspot: 0, hbmMask: mask, hbmColor: b }).unwrap_or_default();
        let _ = DeleteObject(b.into()); let _ = DeleteObject(mask.into()); i
    }
}
pub fn dib(iw: i32, ih: i32) -> (HBITMAP, *mut u8) {
    let i = BITMAPINFO { bmiHeader: BITMAPINFOHEADER { biSize: size_of::<BITMAPINFOHEADER>() as u32, biWidth: iw, biHeight: -ih, biPlanes: 1, biBitCount: 32, ..Default::default() }, ..Default::default() };
    let mut p = null_mut();
    let b = unsafe { CreateDIBSection(None, &i, DIB_RGB_COLORS, &mut p, None, 0) }.unwrap_or_default();
    (b, p as *mut u8)
}
pub fn copy(p: &Pixmap, to: *mut u8) { let d = unsafe { std::slice::from_raw_parts_mut(to, p.data().len()) }; for (d, s) in d.chunks_exact_mut(4).zip(p.data().chunks_exact(4)) { d.copy_from_slice(&[s[2], s[1], s[0], s[3]]) } }

pub fn clipboard() -> String {
    use windows::Win32::System::{DataExchange::*, Memory::*};
    unsafe {
        if OpenClipboard(None).is_err() { return String::new() }
        let s = GetClipboardData(13).ok().map(|h| { let g = HGLOBAL(h.0); let p = GlobalLock(g) as *const u16; let s = if p.is_null() { String::new() } else { PCWSTR(p).to_string().unwrap_or_default() }; let _ = GlobalUnlock(g); s }).unwrap_or_default();
        let _ = CloseClipboard(); s
    }
}
/// Lets you pick a widget file.
pub fn pick_file(owner: HWND) -> Option<String> {
    use windows::Win32::UI::Controls::Dialogs::*;
    let mut b = [0u16; 1024];
    let filter = w("GlassDesk widgets\0*.glasswidget\0");
    let mut o = OPENFILENAMEW { lStructSize: size_of::<OPENFILENAMEW>() as u32, hwndOwner: owner, lpstrFilter: pc(&filter), lpstrFile: PWSTR(b.as_mut_ptr()), nMaxFile: 1024, Flags: OFN_FILEMUSTEXIST | OFN_NOCHANGEDIR | OFN_EXPLORER, ..Default::default() };
    unsafe { GetOpenFileNameW(&mut o) }.as_bool().then(|| String::from_utf16_lossy(&b[..b.iter().position(|c| *c == 0).unwrap_or(0)]))
}
/// Only one GlassDesk at a time. The C# version has its own name for this.
pub fn alone(name: &str) -> bool { unsafe { let m = CreateMutexW(None, false, pc(&w(name))); let there = GetLastError() == ERROR_ALREADY_EXISTS; if let Ok(m) = m { if there { let _ = CloseHandle(m); } } !there } }
pub fn there(name: &str) -> bool { unsafe { OpenMutexW(SYNCHRONIZATION_SYNCHRONIZE, false, pc(&w(name))).map(|m| { let _ = CloseHandle(m); }).is_ok() } }
