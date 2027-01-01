//! Talking to Windows: files and icons, the internet, how busy the PC is, music, and small dialogs.
use crate::{gfx, menu::Line};
use serde_json::{json, Value};
use std::{ffi::c_void, mem::{size_of, zeroed}, path::PathBuf, ptr::{null, null_mut}, sync::{atomic::{AtomicBool, Ordering}, Mutex}};
use tiny_skia::Pixmap;
use windows::{core::*, Win32::{
    Foundation::*, Graphics::Gdi::*, NetworkManagement::IpHelper::*, Networking::WinHttp::*, Storage::FileSystem::*, System::{Com::*, LibraryLoader::{GetProcAddress, LoadLibraryExW, LOAD_LIBRARY_SEARCH_SYSTEM32}, Ole::*, Power::*, Registry::*, SystemInformation::*, Threading::*},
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
/// Windows' own "Transparency effects".
pub fn see_through() -> bool {
    let (mut v, mut n) = (1u32, 4u32);
    unsafe { RegGetValueW(HKEY_CURRENT_USER, w!("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"), w!("EnableTransparency"), RRF_RT_REG_DWORD, None, Some(&mut v as *mut _ as *mut c_void), Some(&mut n)) }.is_err() || v != 0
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
/// Explorer shows them again when it starts anew, and some programs do too.
pub fn desktop_icons_seen() -> bool { icon_list().is_some_and(|l| unsafe { IsWindowVisible(l) }.as_bool()) }
pub fn desktop_icons(show: bool) { if let Some(l) = icon_list() { unsafe { let _ = ShowWindow(l, if show { SW_SHOWNA } else { SW_HIDE }); } } }

pub fn open(what: &str) { unsafe { ShellExecuteW(None, w!("open"), pc(&w(what)), None, None, SW_SHOWNORMAL); } }
pub fn message(owner: HWND, title: &str, text: &str) { unsafe { MessageBoxW(Some(owner), pc(&w(crate::lang::t(text))), pc(&w(crate::lang::t(title))), MB_OK | MB_ICONINFORMATION); } }
pub fn sure(owner: HWND, title: &str, text: &str) -> bool { unsafe { MessageBoxW(Some(owner), pc(&w(crate::lang::t(text))), pc(&w(crate::lang::t(title))), MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2) == IDYES } }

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
pub fn get(url: &str, allowed: &dyn Fn(&str) -> bool) -> std::result::Result<String, String> { get_bytes(url, allowed, 3_000_000).map(|b| String::from_utf8(b).unwrap_or_else(|e| String::from_utf8_lossy(e.as_bytes()).into_owned())) }
/// Sends something to the community server. Gives back the answer's number, 0 without a connection.
pub fn post(url: &str, body: &[u8]) -> u32 { once(url, Some(body), 100_000).map_or(0, |r| r.0) }
pub fn get_bytes(url: &str, allowed: &dyn Fn(&str) -> bool, most: usize) -> std::result::Result<Vec<u8>, String> {
    let mut url = url.to_string();
    for _ in 0..4 {
        if !allowed(&url) { return Err("The site sent us on to an address that isn't in this widget's list".into()) }
        match once(&url, None, most)? { (301..=308, _, Some(to)) => url = to, (200..=299, body, _) => return Ok(body), (n, ..) => return Err(crate::lang::f("The site answered {0}", n)) }
    }
    Err("The site keeps sending us somewhere else".into())
}
struct Handle(*mut c_void);
impl Drop for Handle { fn drop(&mut self) { if !self.0.is_null() { unsafe { let _ = WinHttpCloseHandle(self.0); } } } }
fn once(url: &str, send: Option<&[u8]>, most: usize) -> std::result::Result<(u32, Vec<u8>, Option<String>), String> {
    // tests write down why
    let gone = || { let e = unsafe { GetLastError() }; if let Some(h) = std::env::var_os("GLASSDESK_HOME").filter(|h| !h.is_empty()) { use std::io::Write; if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(std::path::Path::new(&h).join("net.txt")) { let _ = writeln!(f, "{} error {}", url.split('?').next().unwrap_or(url), e.0); } } "The site can't be reached".to_string() };
    let rest = url.strip_prefix("https://").ok_or("Only https addresses work")?;
    let (host, path) = match rest.find(['/', '?']) { Some(i) => (&rest[..i], if rest[i..].starts_with('?') { format!("/{}", &rest[i..]) } else { rest[i..].to_string() }), None => (rest, "/".into()) };
    let path = path.split('#').next().unwrap_or("/").replace(' ', "%20");
    unsafe {
        let s = Handle(WinHttpOpen(pc(&w(concat!("GlassDesk/", env!("CARGO_PKG_VERSION")))), WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, None, None, 0)); if s.0.is_null() { return Err(gone()) }
        let _ = WinHttpSetTimeouts(s.0, 10000, 10000, 15000, 15000);
        let c = Handle(WinHttpConnect(s.0, pc(&w(host)), INTERNET_DEFAULT_HTTPS_PORT, 0)); if c.0.is_null() { return Err(gone()) }
        let r = Handle(WinHttpOpenRequest(c.0, if send.is_some() { w!("POST") } else { w!("GET") }, pc(&w(&path)), None, None, null(), WINHTTP_FLAG_SECURE)); if r.0.is_null() { return Err(gone()) }
        // no cookies, no Windows sign-in, and we follow redirects ourselves
        let off = WINHTTP_DISABLE_COOKIES | WINHTTP_DISABLE_REDIRECTS | WINHTTP_DISABLE_AUTHENTICATION;
        let _ = WinHttpSetOption(Some(r.0), WINHTTP_OPTION_DISABLE_FEATURE, Some(&off.to_ne_bytes()));
        match send { Some(b) => { let h = w("Content-Type: text/plain; charset=utf-8"); WinHttpSendRequest(r.0, Some(&h[..h.len() - 1]), Some(b.as_ptr() as *const c_void), b.len() as u32, b.len() as u32, 0).map_err(|_| gone())? } None => WinHttpSendRequest(r.0, None, None, 0, 0, 0).map_err(|_| gone())? };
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
            if body.len() > most { return Err("This page is too big".into()) }
        }
        Ok((code, body, to))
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
    /// How full the memory is, from 0 to 1.
    pub fn memory(&self) -> f64 { let mut m = MEMORYSTATUSEX { dwLength: size_of::<MEMORYSTATUSEX>() as u32, ..Default::default() }; unsafe { let _ = GlobalMemoryStatusEx(&mut m); } if m.ullTotalPhys > 0 { 1.0 - m.ullAvailPhys as f64 / m.ullTotalPhys as f64 } else { 0.0 } }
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
pub static COVER: Mutex<Option<Pixmap>> = Mutex::new(None);
pub static COVER_NEW: AtomicBool = AtomicBool::new(false);
pub static MUSIC: Mutex<(Value, Vec<String>)> = Mutex::new((Value::Null, vec![]));
/// Listens to whatever plays music (Spotify, a browser …) on a thread of its own, only while a widget needs it.
fn cover(s: &windows::Media::Control::GlobalSystemMediaTransportControlsSession) -> Option<Pixmap> {
    use windows::Storage::Streams::DataReader;
    let t = s.TryGetMediaPropertiesAsync().ok()?.get().ok()?.Thumbnail().ok()?.OpenReadAsync().ok()?.get().ok()?; let n = t.Size().ok()?.min(8 << 20) as u32; if n == 0 { return None }
    let r = DataReader::CreateDataReader(&t.GetInputStreamAt(0).ok()?).ok()?; let n = r.LoadAsync(n).ok()?.get().ok()?; let mut b = vec![0u8; n as usize]; r.ReadBytes(&mut b).ok()?;
    let p = crate::gfx::decode(&b)?; let k = (320.0 / p.width() as f32).min(1.0); Some(crate::gfx::shrink(&p, 0, 0, p.width(), p.height(), (p.width() as f32 * k) as u32, (p.height() as f32 * k) as u32))
}
pub fn music_thread() {
    std::thread::spawn(|| {
        use windows::Media::Control::*;
        unsafe { let _ = CoInitializeEx(None, COINIT_MULTITHREADED); }
        let mut m: Option<GlobalSystemMediaTransportControlsSessionManager> = None; let (mut song, mut tries) = (String::new(), 0);
        loop {
            std::thread::sleep(std::time::Duration::from_millis(500));
            if !MUSIC_ON.load(Ordering::Relaxed) { continue }
            if m.is_none() { m = GlobalSystemMediaTransportControlsSessionManager::RequestAsync().and_then(|o| o.get()).ok(); if m.is_none() { std::thread::sleep(std::time::Duration::from_secs(20)); continue } }
            let Ok(s) = m.as_ref().unwrap().GetCurrentSession() else { MUSIC.lock().unwrap().0 = Value::Null; continue };
            let todo = std::mem::take(&mut MUSIC.lock().unwrap().1);
            for t in todo { let _ = if t == "nextSong" { s.TrySkipNextAsync() } else { s.TryTogglePlayPauseAsync() }.and_then(|o| o.get()); }
            let v = (|| -> Result<Value> { let p = s.TryGetMediaPropertiesAsync()?.get()?; let on = s.GetPlaybackInfo()?.PlaybackStatus()? == GlobalSystemMediaTransportControlsSessionPlaybackStatus::Playing; Ok(json!({ "title": p.Title()?.to_string(), "artist": p.Artist()?.to_string(), "playing": on })) })().unwrap_or(Value::Null);
            // the cover often comes a moment after the title
            let now = format!("{}|{}", v["title"], v["artist"]);
            if now != song { song = now; tries = 6; if COVER.lock().unwrap().take().is_some() || !v.is_null() { COVER_NEW.store(true, Ordering::Relaxed) } }
            if tries > 0 && !v.is_null() { tries -= 1; if let Some(p) = cover(&s) { *COVER.lock().unwrap() = Some(p); COVER_NEW.store(true, Ordering::Relaxed); tries = 0 } }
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
#[derive(Default)]
pub struct Menu { pub lines: Vec<Line> }
/// Shows a menu in our own look. The app sets this. None: it can't now, so Windows shows it.
pub static OWN: std::sync::OnceLock<fn(HWND, Vec<Line>) -> Option<Option<String>>> = std::sync::OnceLock::new();
impl Menu {
    pub fn new() -> Menu { Menu::default() }
    pub fn add(&mut self, text: &str, what: &str, tick: bool) -> &mut Menu { self.lines.push(Line { text: text.into(), cmd: what.into(), tick, ..Default::default() }); self }
    /// The picture of the line that was just added.
    pub fn icon(&mut self, n: &str) -> &mut Menu { if let Some(l) = self.lines.last_mut() { l.icon = n.into() } self }
    /// A second line under it, with its picture as a colored tile.
    pub fn about(&mut self, s: &str) -> &mut Menu { if let Some(l) = self.lines.last_mut() { l.about = s.into() } self }
    /// A line that only explains.
    pub fn note(&mut self, text: &str) -> &mut Menu { self.lines.push(Line { text: text.into(), note: true, ..Default::default() }); self }
    pub fn line(&mut self) -> &mut Menu { self.lines.push(Line { gap: true, ..Default::default() }); self }
    pub fn sub(&mut self, text: &str, m: Menu) -> &mut Menu { self.lines.push(Line { text: text.into(), sub: Some(m.lines), ..Default::default() }); self }
    /// Shows it at the mouse and waits. What was chosen, if anything.
    pub fn show(&self, owner: HWND) -> Option<String> {
        // a screen reader can read the menus of Windows, not pictures of them
        let mut reader = BOOL(0); let _ = unsafe { SystemParametersInfoW(SPI_GETSCREENREADER, 0, Some(&mut reader as *mut _ as *mut c_void), Default::default()) };
        if !reader.as_bool() { if let Some(r) = OWN.get().and_then(|f| f(owner, self.lines.clone())) { return r } }
        let (h, ids) = native(&self.lines); let n = track(h, owner); ids.into_iter().find(|i| i.0 == n).map(|i| i.1)
    }
}
/// The same menu, made by Windows.
fn native(l: &[Line]) -> (HMENU, Vec<(usize, String)>) {
    thread_local! { static NEXT: std::cell::Cell<usize> = const { std::cell::Cell::new(5000) }; }
    let h = unsafe { CreatePopupMenu() }.unwrap_or_default(); let mut ids = vec![];
    for l in l {
        let text = w(&crate::lang::t(&l.text).replace('&', "&&"));
        unsafe {
            if l.gap { let _ = AppendMenuW(h, MF_SEPARATOR, 0, None); } else if l.note { let _ = AppendMenuW(h, MF_STRING | MF_GRAYED, 0, pc(&text)); }
            else if let Some(s) = &l.sub { let (m, more) = native(s); let _ = AppendMenuW(h, MF_POPUP, m.0 as usize, pc(&text)); ids.extend(more) }
            else { let n = NEXT.with(|c| { let n = if c.get() > 30000 { 5000 } else { c.get() }; c.set(n + 1); n }); let _ = AppendMenuW(h, MF_STRING | if l.tick { MF_CHECKED } else { MF_UNCHECKED }, n, pc(&text)); ids.push((n, l.cmd.clone())) }
        }
    }
    (h, ids)
}
fn track(h: HMENU, owner: HWND) -> usize {
    unsafe {
        dark_menus(); let mut p = POINT::default(); let _ = GetCursorPos(&mut p); let _ = SetForegroundWindow(owner);
        let n = TrackPopupMenu(h, TPM_RETURNCMD | TPM_RIGHTBUTTON, p.x, p.y, None, owner, None).0 as usize;
        let _ = PostMessageW(Some(owner), WM_NULL, WPARAM(0), LPARAM(0)); let _ = DestroyMenu(h); n
    }
}
/// The menus of Windows (the one of a file) get dark or light, like everything else. Explorer does it the same way: these two have numbers instead of names.
fn dark_menus() {
    type Mode = unsafe extern "system" fn(i32) -> i32; type Flush = unsafe extern "system" fn();
    unsafe {
        let Ok(l) = LoadLibraryExW(w!("uxtheme.dll"), None, LOAD_LIBRARY_SEARCH_SYSTEM32) else { return };
        if let (Some(m), Some(f)) = (GetProcAddress(l, PCSTR(135 as *const u8)), GetProcAddress(l, PCSTR(136 as *const u8))) { std::mem::transmute::<unsafe extern "system" fn() -> isize, Mode>(m)(if DARK.load(Ordering::Relaxed) { 2 } else { 3 }); std::mem::transmute::<unsafe extern "system" fn() -> isize, Flush>(f)() }
    }
}
thread_local! { static SHELL: std::cell::RefCell<Option<IContextMenu2>> = const { std::cell::RefCell::new(None) }; }
/// "Open with" and "Send to" fill themselves while the menu is open.
pub fn menu_message(m: u32, wp: WPARAM, lp: LPARAM) -> bool { if !matches!(m, WM_INITMENUPOPUP | WM_DRAWITEM | WM_MEASUREITEM) { return false } let s = SHELL.with(|s| s.borrow().clone()); s.is_some_and(|c| unsafe { c.HandleMenuMsg(m, wp, lp) }.is_ok()) }
/// Our own lines first, then the real Windows menu of the file.
pub fn file_menu(owner: HWND, path: &str, mut own: Menu) -> Option<String> {
    unsafe {
        let shell = from_shell::<IContextMenu>(owner, &[path.to_string()]).ok(); if shell.is_some() { own.line(); } let (h, ids) = native(&own.lines);
        if let Some(s) = &shell { let n = GetMenuItemCount(Some(h)).max(0) as u32; let _ = s.QueryContextMenu(h, n, 1, 4999, CMF_NORMAL); SHELL.with(|c| *c.borrow_mut() = s.cast().ok()) }
        let n = track(h, owner);
        SHELL.with(|c| *c.borrow_mut() = None);
        if n == 0 { return None }
        if n >= 5000 { return ids.into_iter().find(|i| i.0 == n).map(|i| i.1) }
        if let Some(s) = shell { let c = CMINVOKECOMMANDINFO { cbSize: size_of::<CMINVOKECOMMANDINFO>() as u32, hwnd: owner, lpVerb: PCSTR((n - 1) as *const u8), nShow: SW_SHOWNORMAL.0, ..Default::default() }; let _ = s.InvokeCommand(&c); }
        None
    }
}

// ---------- a small window that asks for a text ----------
/// The app sets this, so the window has the same look.
pub static DARK: AtomicBool = AtomicBool::new(true);
pub static ACCENT: Mutex<gfx::Rgba> = Mutex::new([124.0, 156.0, 255.0, 1.0]);
/// The colors of a page in the theme: its back and the boxes on it.
pub static PAGE: Mutex<[gfx::Rgba; 2]> = Mutex::new([[20.0, 24.0, 41.0, 1.0], [34.0, 39.0, 59.0, 1.0]]);
/// `at`: where the keyboard is: 0 = the text, 1 = OK, 2 = Cancel. `over`: the button under the mouse.
struct Ask { edit: HWND, label: String, out: Option<String>, done: bool, many: bool, at: u8, over: u8, down: u8, back: HBRUSH }
thread_local! { static ASK: std::cell::RefCell<Option<Ask>> = const { std::cell::RefCell::new(None) }; }
const ASK_W: f32 = 440.0;
fn ask_high(many: bool) -> f32 { if many { 372.0 } else { 156.0 } }
fn ask_button(n: u8, many: bool) -> [f32; 4] { [ASK_W - 20.0 - if n == 1 { 204.0 } else { 98.0 }, ask_high(many) - 52.0, 98.0, 32.0] }
fn ask_end(ok: bool) {
    let Some(e) = ASK.with(|a| a.borrow().as_ref().map(|a| a.edit)) else { return };
    let t = unsafe { let mut b = vec![0u16; GetWindowTextLengthW(e) as usize + 1]; let n = GetWindowTextW(e, &mut b) as usize; String::from_utf16_lossy(&b[..n]) };
    ASK.with(|a| if let Some(a) = a.borrow_mut().as_mut() { if ok { a.out = Some(t) } a.done = true })
}
fn ask_colors() -> (gfx::Rgba, gfx::Rgba, gfx::Rgba) { let p = *PAGE.lock().unwrap(); (p[0], p[1], gfx::hex(if DARK.load(Ordering::Relaxed) { "#F0F2FA" } else { "#14161E" }).unwrap()) }
fn rgb(c: gfx::Rgba) -> COLORREF { COLORREF(c[0] as u32 | (c[1] as u32) << 8 | (c[2] as u32) << 16) }
extern "system" fn ask_proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        let hit = || { let s = GetDpiForWindow(h) as f32 / 96.0; let (x, y) = ((lp.0 & 0xffff) as i16 as f32 / s, (lp.0 >> 16 & 0xffff) as i16 as f32 / s); ASK.with(|a| { let a = a.borrow(); let many = a.as_ref().is_some_and(|a| a.many); [1u8, 2].into_iter().find(|n| { let r = ask_button(*n, many); x >= r[0] && y >= r[1] && x < r[0] + r[2] && y < r[1] + r[3] }).unwrap_or(0) }) };
        let set = |f: &dyn Fn(&mut Ask)| { ASK.with(|a| if let Some(a) = a.borrow_mut().as_mut() { f(a) }); let _ = InvalidateRect(Some(h), None, false); };
        match m {
            WM_PAINT => {
                let mut p = PAINTSTRUCT::default(); let dc = BeginPaint(h, &mut p);
                ASK.with(|a| if let Some(a) = a.borrow().as_ref() { show(dc, &ask_picture(h, a)) });
                let _ = EndPaint(h, &p); LRESULT(0)
            }
            WM_ERASEBKGND => LRESULT(1),
            WM_CTLCOLOREDIT | WM_CTLCOLORSTATIC => { let (_, box_, ink) = ask_colors(); let dc = HDC(wp.0 as *mut c_void); SetTextColor(dc, rgb(ink)); SetBkColor(dc, rgb(box_)); LRESULT(ASK.with(|a| a.borrow().as_ref().map_or(0, |a| a.back.0 as isize))) }
            WM_MOUSEMOVE => { let n = hit(); if ASK.with(|a| a.borrow().as_ref().is_some_and(|a| a.over != n)) { set(&|a| a.over = n) } LRESULT(0) }
            WM_LBUTTONDOWN => { let n = hit(); set(&|a| a.down = n); LRESULT(0) }
            WM_LBUTTONUP => { let n = hit(); let d = ASK.with(|a| a.borrow().as_ref().map_or(0, |a| a.down)); set(&|a| a.down = 0); if n > 0 && n == d { ask_end(n == 1) } LRESULT(0) }
            WM_CLOSE => { ask_end(false); LRESULT(0) }
            _ => DefWindowProcW(h, m, wp, lp),
        }
    }
}
fn ask_picture(h: HWND, a: &Ask) -> Pixmap {
    use gfx::*;
    let s = unsafe { GetDpiForWindow(h) } as f32 / 96.0;
    let (back, field, ink) = ask_colors(); let ac = *ACCENT.lock().unwrap(); let (fill, on) = crate::ui::deep(ac);
    let hh = ask_high(a.many);
    let mut c = Canvas::new(ASK_W, hh, s);
    c.rect(0.0, 0.0, ASK_W, hh, 0.0, &back.into());
    c.text(&a.label, 20.0, 18.0, ASK_W - 40.0, 20.0, Put::new(13.5, Face::Text), &ink.into());
    let eh = hh - 46.0 - 68.0;
    c.rect(20.0, 46.0, ASK_W - 40.0, eh, 9.0, &field.into());
    c.frame(20.75, 46.75, ASK_W - 41.5, eh - 1.5, 8.5, &if a.at == 0 { ac } else { alpha(ink, 0.2) }.into(), 1.5);
    for (n, t) in [(1u8, if a.many { "Save" } else { "OK" }), (2, "Cancel")] {
        let r = ask_button(n, a.many); let main = n == 1; let k = if main { on } else { ink };
        c.rect(r[0], r[1], r[2], r[3], 16.0, &if main { fill } else { alpha(ink, 0.1) }.into());
        if a.over == n { c.rect(r[0], r[1], r[2], r[3], 16.0, &alpha(k, if a.down == n { 0.16 } else { 0.08 }).into()) }
        if a.at == n { c.frame(r[0] - 2.5, r[1] - 2.5, r[2] + 5.0, r[3] + 5.0, 18.0, &ink.into(), 2.0) }
        c.text(t, r[0], r[1], r[2], r[3], Put::new(13.0, Face::Text).center().middle(), &k.into());
    }
    c.px
}
/// Puts a picture into a normal window.
pub fn show(dc: HDC, p: &Pixmap) { show_at(dc, p, 0, 0) }
/// The same, on a part of the window.
pub fn show_at(dc: HDC, p: &Pixmap, x: i32, y: i32) {
    let (iw, ih) = (p.width() as i32, p.height() as i32);
    let mut b = vec![0u8; p.data().len()]; copy(p, b.as_mut_ptr());
    let i = BITMAPINFO { bmiHeader: BITMAPINFOHEADER { biSize: size_of::<BITMAPINFOHEADER>() as u32, biWidth: iw, biHeight: -ih, biPlanes: 1, biBitCount: 32, ..Default::default() }, ..Default::default() };
    unsafe { SetDIBitsToDevice(dc, x, y, iw as u32, ih as u32, 0, 0, 0, ih as u32, b.as_ptr() as *const _, &i, DIB_RGB_COLORS); }
}
/// The title bar gets the color of the window.
pub fn title_bar(h: HWND) { title_color(h, ask_colors().0) }
pub fn title_color(h: HWND, c: gfx::Rgba) {
    use windows::Win32::Graphics::Dwm::*;
    let (d, c) = (BOOL::from(DARK.load(Ordering::Relaxed)), rgb(c).0);
    unsafe { let _ = DwmSetWindowAttribute(h, DWMWA_USE_IMMERSIVE_DARK_MODE, &d as *const _ as *const c_void, 4); let _ = DwmSetWindowAttribute(h, DWMWA_CAPTION_COLOR, &c as *const _ as *const c_void, 4); }
}
/// The title bar goes on where the picture under it ends.
pub fn title_like(h: HWND, p: &Pixmap) {
    let l = &p.data()[..(p.width() as usize * 4).min(p.data().len())]; let n = (l.len() / 4).max(1) as f32; let mut t = [0f32; 3]; for q in l.chunks_exact(4) { for (t, v) in t.iter_mut().zip(q) { *t += *v as f32 } } title_color(h, [(t[0] / n).round(), (t[1] / n).round(), (t[2] / n).round(), 1.0])
}
/// Asks for one line, or for a longer text with `many`. None: the person pressed Cancel.
pub fn ask(title: &str, label: &str, text: &str, many: bool) -> Option<String> {
    let (title, label) = (crate::lang::t(title), crate::lang::t(label));
    unsafe {
        if ASK.with(|a| a.borrow().is_some()) { return None }
        let me = GetModuleHandle();
        let c = WNDCLASSW { lpfnWndProc: Some(ask_proc), hInstance: me, lpszClassName: w!("GlassDeskAsk"), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), hIcon: app_icon(), ..Default::default() };
        RegisterClassW(&c);
        let mut p = POINT::default(); let _ = GetCursorPos(&mut p);
        let (s, (_, wa)) = (scale_at(p.x, p.y), screen_at(p.x, p.y)); let z = |v: f32| (v * s).round() as i32;
        let (st, ex) = (WS_POPUP | WS_CAPTION | WS_SYSMENU | WS_CLIPCHILDREN, WS_EX_TOPMOST | WS_EX_DLGMODALFRAME);
        let mut r = RECT { left: 0, top: 0, right: z(ASK_W), bottom: z(ask_high(many)) }; let _ = AdjustWindowRectExForDpi(&mut r, st, false, ex, (s * 96.0) as u32);
        let (cw, ch) = (r.right - r.left, r.bottom - r.top);
        // the window that was in front waits, like with every question in Windows
        let front = Some(GetForegroundWindow()).filter(|h| { let mut id = 0; GetWindowThreadProcessId(*h, Some(&mut id)); id == GetCurrentProcessId() });
        let h = CreateWindowExW(ex, w!("GlassDeskAsk"), pc(&w(title)), st, (wa.left + wa.right - cw) / 2, (wa.top + wa.bottom - ch) / 2, cw, ch, front, None, Some(me), None).ok()?;
        let font = { let mut f = LOGFONTW { lfHeight: -z(14.0), lfQuality: CLEARTYPE_QUALITY, ..Default::default() }; for (d, c) in f.lfFaceName.iter_mut().zip("Segoe UI".encode_utf16()) { *d = c } CreateFontIndirectW(&f) };
        let (lh, eh) = (z(20.0), ask_high(many) - 46.0 - 68.0);
        let (y, hh) = if many { (z(54.0), z(eh - 16.0)) } else { (z(46.0 + eh / 2.0) - lh / 2, lh) };
        let e = CreateWindowExW(Default::default(), w!("EDIT"), pc(&w(&text.replace('\r', "").replace('\n', "\r\n"))), WS_CHILD | WS_VISIBLE | WINDOW_STYLE(if many { ES_MULTILINE | ES_AUTOVSCROLL | ES_WANTRETURN } else { ES_AUTOHSCROLL } as u32), z(32.0), y, z(ASK_W - 64.0), hh, Some(h), None, Some(me), None).unwrap_or_default();
        SendMessageW(e, WM_SETFONT, Some(WPARAM(font.0 as usize)), Some(LPARAM(1)));
        let back = CreateSolidBrush(rgb(ask_colors().1));
        ASK.with(|a| *a.borrow_mut() = Some(Ask { edit: e, label: label.into(), out: None, done: false, many, at: 0, over: 0, down: 0, back }));
        title_bar(h);
        if let Some(f) = front { let _ = EnableWindow(f, false); }
        let _ = ShowWindow(h, SW_SHOW); let _ = SetForegroundWindow(h); let _ = SetFocus(Some(e));
        SendMessageW(e, 0xB1, Some(WPARAM(if many { text.encode_utf16().count() + text.matches('\n').count() } else { 0 })), Some(LPARAM(-1)));
        let mut msg = MSG::default();
        while !ASK.with(|a| a.borrow().as_ref().is_none_or(|a| a.done)) {
            if !GetMessageW(&mut msg, None, 0, 0).as_bool() { PostQuitMessage(0); break }
            if msg.message == WM_KEYDOWN && (msg.hwnd == h || msg.hwnd == e) {
                let at = ASK.with(|a| a.borrow().as_ref().map_or(0, |a| a.at));
                match msg.wParam.0 {
                    27 => { ask_end(false); continue }
                    // Enter: OK. In a long text it's a new line, and Ctrl + Enter is OK
                    13 if at > 0 || !many || GetKeyState(17) < 0 => { ask_end(at != 2); continue }
                    32 if at > 0 => { ask_end(at == 1); continue }
                    9 => { let n = (at + if GetKeyState(16) < 0 { 2 } else { 1 }) % 3; ASK.with(|a| if let Some(a) = a.borrow_mut().as_mut() { a.at = n }); let _ = SetFocus(Some(if n == 0 { e } else { h })); let _ = InvalidateRect(Some(h), None, false); continue }
                    _ => {}
                }
            }
            let _ = TranslateMessage(&msg); DispatchMessageW(&msg);
        }
        if let Some(f) = front { let _ = EnableWindow(f, true); let _ = SetForegroundWindow(f); }
        let out = ASK.with(|a| a.borrow_mut().take()).and_then(|a| a.out);
        let _ = DestroyWindow(h); let _ = DeleteObject(font.into()); let _ = DeleteObject(back.into());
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
/// Lets you pick a file. The filter is "Name\0*.ext\0".
pub fn pick(owner: HWND, filter: &str) -> Option<String> {
    use windows::Win32::UI::Controls::Dialogs::*;
    let mut b = [0u16; 1024]; let filter = w(filter);
    let mut o = OPENFILENAMEW { lStructSize: size_of::<OPENFILENAMEW>() as u32, hwndOwner: owner, lpstrFilter: pc(&filter), lpstrFile: PWSTR(b.as_mut_ptr()), nMaxFile: 1024, Flags: OFN_FILEMUSTEXIST | OFN_NOCHANGEDIR | OFN_EXPLORER | OFN_NODEREFERENCELINKS, ..Default::default() };
    unsafe { GetOpenFileNameW(&mut o) }.as_bool().then(|| String::from_utf16_lossy(&b[..b.iter().position(|c| *c == 0).unwrap_or(0)]))
}
/// A small picture of one app's window, never of the screen. It asks the window itself to draw, so it runs beside the app.
pub fn window_picture(h: HWND, most: u32) -> Option<Pixmap> {
    use windows::Win32::{Storage::Xps::*, UI::WindowsAndMessaging::*};
    unsafe {
        if IsIconic(h).as_bool() || !IsWindow(Some(h)).as_bool() || IsHungAppWindow(h).as_bool() { return None } let mut r = RECT::default(); GetWindowRect(h, &mut r).ok()?; let (iw, ih) = (r.right - r.left, r.bottom - r.top); if iw < 40 || ih < 40 || iw > 8000 || ih > 8000 { return None }
        let (b, bits) = dib(iw, ih); if bits.is_null() { return None } let dc = CreateCompatibleDC(None); let old = SelectObject(dc, b.into()); let ok = PrintWindow(h, dc, PRINT_WINDOW_FLAGS(2)).as_bool(); SelectObject(dc, old); let _ = DeleteDC(dc);
        let p = ok.then(|| { let d = std::slice::from_raw_parts(bits, (iw * ih * 4) as usize); let mut p = Pixmap::new(iw as u32, ih as u32)?; let mut any = false; for (o, s) in p.data_mut().chunks_exact_mut(4).zip(d.chunks_exact(4)) { any |= s[0] | s[1] | s[2] != 0; o.copy_from_slice(&[s[2], s[1], s[0], 255]) } any.then_some(p) }).flatten(); let _ = DeleteObject(b.into());
        let p = p?; let edge = if IsZoomed(h).as_bool() { 8 } else { 7 }; let (x, w, y) = (edge.min(p.width() / 4), p.width() - 2 * edge.min(p.width() / 4), 0); let ph = p.height() - edge.min(p.height() / 4); let k = (most as f32 / w as f32).min(1.0); Some(gfx::shrink(&p, x, y, w, ph, ((w as f32 * k) as u32).max(1), ((ph as f32 * k) as u32).max(1)))
    }
}
/// Asks where to save a file.
pub fn save_as(owner: HWND, filter: &str, name: &str, ext: &str) -> Option<String> {
    use windows::Win32::UI::Controls::Dialogs::*;
    let mut b = [0u16; 1024]; for (d, s) in b.iter_mut().zip(name.encode_utf16().take(200)) { *d = s } let (filter, ext) = (w(filter), w(ext));
    let mut o = OPENFILENAMEW { lStructSize: size_of::<OPENFILENAMEW>() as u32, hwndOwner: owner, lpstrFilter: pc(&filter), lpstrFile: PWSTR(b.as_mut_ptr()), nMaxFile: 1024, lpstrDefExt: pc(&ext), Flags: OFN_OVERWRITEPROMPT | OFN_NOCHANGEDIR | OFN_EXPLORER | OFN_PATHMUSTEXIST, ..Default::default() };
    unsafe { GetSaveFileNameW(&mut o) }.as_bool().then(|| String::from_utf16_lossy(&b[..b.iter().position(|c| *c == 0).unwrap_or(0)]))
}
pub fn set_wallpaper(p: &str) { let v = w(p); unsafe { let _ = SystemParametersInfoW(SPI_SETDESKWALLPAPER, 0, Some(v.as_ptr() as *mut c_void), SPIF_UPDATEINIFILE | SPIF_SENDCHANGE); } }
pub fn pick_file(owner: HWND) -> Option<String> { pick(owner, "GlassDesk widgets\0*.glasswidget\0") }
/// Opens File Explorer with this file selected.
pub fn show_in_folder(path: &str) { unsafe { let i = ILCreateFromPathW(pc(&w(path))); if !i.is_null() { let _ = SHOpenFolderAndSelectItems(i, None, 0); ILFree(Some(i)) } } }
/// The name a program gives itself: "Google Chrome" for chrome.exe.
pub fn file_title(exe: &str) -> Option<String> {
    unsafe {
        let p = w(exe); let n = GetFileVersionInfoSizeW(pc(&p), None); if n == 0 { return None }
        let mut b = vec![0u8; n as usize]; GetFileVersionInfoW(pc(&p), None, n, b.as_mut_ptr() as *mut c_void).ok()?;
        let (mut q, mut l) = (null_mut::<c_void>(), 0u32);
        let lang = if VerQueryValueW(b.as_ptr() as *const c_void, w!("\\VarFileInfo\\Translation"), &mut q, &mut l).as_bool() && l >= 4 { let t = *(q as *const [u16; 2]); format!("{:04x}{:04x}", t[0], t[1]) } else { "040904b0".into() };
        VerQueryValueW(b.as_ptr() as *const c_void, pc(&w(&format!("\\StringFileInfo\\{lang}\\FileDescription"))), &mut q, &mut l).ok().ok()?;
        let t = String::from_utf16_lossy(std::slice::from_raw_parts(q as *const u16, l as usize)).trim_end_matches('\0').trim().to_string();
        (!t.is_empty() && t.chars().count() < 40).then_some(t)
    }
}
/// Only one GlassDesk at a time. The C# version has its own name for this.
pub fn alone(name: &str) -> bool { unsafe { let m = CreateMutexW(None, false, pc(&w(name))); let there = GetLastError() == ERROR_ALREADY_EXISTS; if let Ok(m) = m { if there { let _ = CloseHandle(m); } } !there } }
pub fn there(name: &str) -> bool { unsafe { OpenMutexW(SYNCHRONIZATION_SYNCHRONIZE, false, pc(&w(name))).map(|m| { let _ = CloseHandle(m); }).is_ok() } }

/// The C# GlassDesk waits for this to close.
pub fn signal(name: &str) { use windows::Win32::System::Threading::{OpenEventW, SetEvent, EVENT_MODIFY_STATE}; unsafe { if let Ok(e) = OpenEventW(EVENT_MODIFY_STATE, false, pc(&w(name))) { let _ = SetEvent(e); let _ = CloseHandle(e); } } }
/// Sends a small message to the GlassDesk that's already open.
pub fn tell(class: &str, m: u32) { unsafe { if let Ok(h) = FindWindowW(pc(&w(class)), None) { let _ = AllowSetForegroundWindow(ASFW_ANY); let _ = PostMessageW(Some(h), m, WPARAM(0), LPARAM(0)); } } }

// ---------- for the settings ----------
/// "Start with Windows" is a normal shortcut in the Startup folder, like most apps have. No registry.
fn startup_file() -> Option<PathBuf> { Some(folder(&FOLDERID_Startup)?.join("GlassDesk.lnk")) }
pub fn startup_on() -> bool { startup_file().is_some_and(|f| f.exists()) }
pub fn startup_set(on: bool) -> bool {
    let Some(f) = startup_file() else { return false };
    if !on { return std::fs::remove_file(f).is_ok() }
    let Ok(exe) = std::env::current_exe() else { return false };
    make_link(&f, &exe.to_string_lossy(), "--startup") && f.exists()
}
/// A test version that started with Windows had a shortcut of its own. Now there's one.
pub fn old_startup() { if let Some(o) = folder(&FOLDERID_Startup).map(|f| f.join("GlassDesk Rust.lnk")).filter(|o| o.exists()) { if startup_on() || startup_set(true) { let _ = std::fs::remove_file(o); } } }
/// The memory only GlassDesk uses, in MB.
pub fn own_memory() -> f64 {
    use windows::Win32::System::ProcessStatus::*;
    unsafe { let mut m = PROCESS_MEMORY_COUNTERS_EX { cb: size_of::<PROCESS_MEMORY_COUNTERS_EX>() as u32, ..zeroed() }; let _ = K32GetProcessMemoryInfo(GetCurrentProcess(), &mut m as *mut _ as *mut PROCESS_MEMORY_COUNTERS, m.cb); m.PrivateUsage as f64 / 1048576.0 }
}
/// The seconds of processor time GlassDesk has used, as a part of all processors.
pub fn own_cpu() -> f64 {
    let t = |f: FILETIME| ((f.dwHighDateTime as u64) << 32 | f.dwLowDateTime as u64) as f64 / 1e7;
    unsafe { let (mut a, mut b, mut k, mut u) = (zeroed(), zeroed(), zeroed(), zeroed()); let _ = GetProcessTimes(GetCurrentProcess(), &mut a, &mut b, &mut k, &mut u); (t(k) + t(u)) / std::thread::available_parallelism().map_or(1.0, |n| n.get() as f64) }
}
/// Off when someone turned animations off in Windows.
/// Is it running on its battery, and is Windows' battery saver on?
pub fn power() -> (bool, bool) { let mut p = windows::Win32::System::Power::SYSTEM_POWER_STATUS::default(); unsafe { let _ = windows::Win32::System::Power::GetSystemPowerStatus(&mut p); } (p.ACLineStatus == 0, p.SystemStatusFlag == 1) }
/// Plays a small sound from memory. A new one ends the one before.
pub fn sound(wav: Vec<u8>) {
    use windows::Win32::Media::Audio::*; static NOW: Mutex<Vec<u8>> = Mutex::new(vec![]);
    // Windows reads it while it plays, so the old one may only go when the new one has taken its place
    let mut now = NOW.lock().unwrap(); unsafe { let _ = PlaySoundW(None, None, SND_ASYNC); } *now = wav; unsafe { let _ = PlaySoundW(PCWSTR(now.as_ptr() as *const u16), None, SND_MEMORY | SND_ASYNC | SND_NODEFAULT); }
}
pub fn animations() -> bool { let mut b = BOOL(1); unsafe { let _ = SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, Some(&mut b as *mut _ as *mut c_void), Default::default()); } b.as_bool() }
pub fn pick_folder(owner: HWND) -> Option<String> {
    unsafe {
        let d: IFileOpenDialog = CoCreateInstance(&FileOpenDialog, None, CLSCTX_INPROC_SERVER).ok()?;
        d.SetOptions(d.GetOptions().ok()? | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM).ok()?;
        d.Show(Some(owner)).ok()?;
        let p = d.GetResult().ok()?.GetDisplayName(SIGDN_FILESYSPATH).ok()?;
        let s = p.to_string().ok(); CoTaskMemFree(Some(p.0 as *const c_void)); s
    }
}
/// A color as "7C9CFF".
pub fn pick_color(owner: HWND, now: gfx::Rgba) -> Option<String> {
    use windows::Win32::UI::Controls::Dialogs::*;
    let mut own = [COLORREF(0x00FFFFFF); 16];
    let c = COLORREF(now[0] as u32 | (now[1] as u32) << 8 | (now[2] as u32) << 16); own[0] = c;
    let mut o = CHOOSECOLORW { lStructSize: size_of::<CHOOSECOLORW>() as u32, hwndOwner: owner, rgbResult: c, lpCustColors: own.as_mut_ptr(), Flags: CC_RGBINIT | CC_FULLOPEN, ..Default::default() };
    unsafe { ChooseColorW(&mut o) }.as_bool().then(|| { let c = o.rgbResult.0; format!("{:02X}{:02X}{:02X}", c & 255, c >> 8 & 255, c >> 16 & 255) })
}
/// Makes a shortcut. The target is a program or "shell:AppsFolder\\…".
pub fn make_link(at: &std::path::Path, to: &str, args: &str) -> bool {
    let make = || -> Result<()> { unsafe {
        let l: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_INPROC_SERVER)?;
        if to.starts_with("shell:") { let mut i = null_mut(); SHParseDisplayName(pc(&w(to)), None, &mut i, 0, None)?; let r = l.SetIDList(i); CoTaskMemFree(Some(i as *const c_void)); r? }
        else { l.SetPath(pc(&w(to)))?; if let Some(d) = std::path::Path::new(to).parent() { l.SetWorkingDirectory(pc(&w(&d.to_string_lossy())))?; } }
        if !args.is_empty() { l.SetArguments(pc(&w(args)))?; }
        l.cast::<IPersistFile>()?.Save(pc(&w(&at.to_string_lossy())), true)
    } };
    make().is_ok()
}
/// Windows' own question: shut down, restart, sleep …
pub fn shut_down() { unsafe { if let Ok(s) = CoCreateInstance::<_, IShellDispatch>(&Shell, None, CLSCTX_INPROC_SERVER) { let _ = s.ShutdownWindows(); } } }
/// Every screen, all of it.
pub fn screens() -> Vec<RECT> {
    extern "system" fn each(_: HMONITOR, _: HDC, r: *mut RECT, l: LPARAM) -> BOOL { unsafe { (*(l.0 as *mut Vec<RECT>)).push(*r) } true.into() }
    let mut v: Vec<RECT> = vec![]; unsafe { let _ = EnumDisplayMonitors(None, None, Some(each), LPARAM(&mut v as *mut _ as isize)); } v
}
