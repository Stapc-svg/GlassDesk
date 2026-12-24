//! Other programs' windows, the taskbar, and space at the edges of the screen.
use crate::os::{pc, w};
use std::{collections::HashMap, ffi::c_void, mem::{size_of, zeroed}, sync::Mutex};
use windows::{core::*, Win32::{Foundation::*, Graphics::{Dwm::*, Gdi::*}, System::{Com::*, Com::StructuredStorage::PropVariantToStringAlloc, Threading::*}, UI::{Shell::{*, PropertiesSystem::*}, WindowsAndMessaging::*}}};

#[derive(Clone, Debug)]
pub struct AppWindow { pub h: isize, pub exe: String, pub title: String, pub small: bool }
pub fn class(h: HWND) -> String { let mut b = [0u16; 128]; let n = unsafe { GetClassNameW(h, &mut b) } as usize; String::from_utf16_lossy(&b[..n]) }
pub fn title(h: HWND) -> String { let mut b = [0u16; 300]; let n = unsafe { GetWindowTextW(h, &mut b) } as usize; String::from_utf16_lossy(&b[..n]) }
fn desktop_class(c: &str) -> bool { matches!(c, "Progman" | "WorkerW" | "Shell_TrayWnd" | "Shell_SecondaryTrayWnd") }
/// The program of a window. Store apps all live in one program, so for them it's their own name ("shell:AppsFolder\…").
pub fn exe_of(h: HWND) -> String {
    static KNOWN: Mutex<Option<HashMap<u32, String>>> = Mutex::new(None);
    unsafe {
        let mut id = 0; GetWindowThreadProcessId(h, Some(&mut id)); if id == 0 { return String::new() }
        let mut k = KNOWN.lock().unwrap(); let k = k.get_or_insert_with(HashMap::new); if k.len() > 300 { k.clear() }
        let exe = k.entry(id).or_insert_with(|| {
            let Ok(p) = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, id) else { return String::new() };
            let mut b = [0u16; 1024]; let mut n = 1024; let r = QueryFullProcessImageNameW(p, PROCESS_NAME_WIN32, PWSTR(b.as_mut_ptr()), &mut n); let _ = CloseHandle(p);
            if r.is_ok() { String::from_utf16_lossy(&b[..n as usize]) } else { String::new() }
        }).clone();
        if exe.to_lowercase().ends_with("\\applicationframehost.exe") { if let Some(a) = store_id(h) { return format!("shell:AppsFolder\\{a}") } }
        exe
    }
}
pub fn store_id(h: HWND) -> Option<String> {
    unsafe {
        let s: IPropertyStore = SHGetPropertyStoreForWindow(h).ok()?;
        let key = PROPERTYKEY { fmtid: GUID::from_u128(0x9F4C2855_9F79_4B39_A8D0_E1D42DE1D5F3), pid: 5 };
        let v = s.GetValue(&key).ok()?; let p = PropVariantToStringAlloc(&v).ok()?; let t = p.to_string().ok(); CoTaskMemFree(Some(p.0 as *const c_void)); t.filter(|t| !t.is_empty())
    }
}
/// Every window someone would call a window: with a title, visible, not a tool, not hidden by Windows.
pub fn windows() -> Vec<AppWindow> {
    extern "system" fn each(h: HWND, l: LPARAM) -> BOOL {
        unsafe {
            let out = &mut *(l.0 as *mut Vec<HWND>);
            if !IsWindowVisible(h).as_bool() || GetWindowTextLengthW(h) == 0 { return true.into() }
            let ex = GetWindowLongPtrW(h, GWL_EXSTYLE) as u32; let app = ex & WS_EX_APPWINDOW.0 != 0;
            if !app && (ex & (WS_EX_TOOLWINDOW.0 | WS_EX_NOACTIVATE.0) != 0 || GetWindow(h, GW_OWNER).is_ok_and(|o| !o.is_invalid())) { return true.into() }
            let mut cloak = 0u32; let _ = DwmGetWindowAttribute(h, DWMWA_CLOAKED, &mut cloak as *mut _ as *mut c_void, 4);
            if cloak == 0 { out.push(h) }
            true.into()
        }
    }
    let mut l: Vec<HWND> = vec![];
    unsafe { let _ = EnumWindows(Some(each), LPARAM(&mut l as *mut _ as isize)); }
    l.into_iter().filter(|h| !desktop_class(&class(*h))).map(|h| AppWindow { h: h.0 as isize, exe: exe_of(h), title: title(h), small: unsafe { IsIconic(h) }.as_bool() }).collect()
}
/// Which of these windows are over a normal window. "Send to back" (Alt+Esc) puts a window even under the panels on the desktop.
pub fn over_windows(mine: &[isize]) -> Vec<isize> {
    struct S { mine: Vec<isize>, seen: Vec<isize>, out: Vec<isize> }
    extern "system" fn each(h: HWND, l: LPARAM) -> BOOL {
        unsafe {
            let s = &mut *(l.0 as *mut S); let k = h.0 as isize; if s.mine.contains(&k) { s.seen.push(k); return true.into() }
            if s.seen.is_empty() || !IsWindowVisible(h).as_bool() || IsIconic(h).as_bool() || GetWindowTextLengthW(h) == 0 || GetWindowLongPtrW(h, GWL_EXSTYLE) as u32 & (WS_EX_TOOLWINDOW.0 | WS_EX_NOACTIVATE.0) != 0 || desktop_class(&class(h)) { return true.into() }
            let mut cloak = 0u32; let _ = DwmGetWindowAttribute(h, DWMWA_CLOAKED, &mut cloak as *mut _ as *mut c_void, 4); if cloak == 0 { s.out.append(&mut s.seen) } true.into()
        }
    }
    let mut s = S { mine: mine.to_vec(), seen: vec![], out: vec![] }; unsafe { let _ = EnumWindows(Some(each), LPARAM(&mut s as *mut _ as isize)); } s.out
}
/// Our own panels aren't an app in front.
pub fn own_panel(h: HWND) -> bool { let c = class(h); c == "GlassDeskPanel" || c == "GlassDeskDock" || c == "GlassDeskBar" || desktop_class(&c) || h == unsafe { GetDesktopWindow() } }
pub fn hw(h: isize) -> HWND { HWND(h as *mut c_void) }
pub fn front() -> isize { unsafe { GetForegroundWindow() }.0 as isize }
/// A window without its invisible border.
pub fn bounds(h: HWND) -> RECT { let mut r = RECT::default(); unsafe { if DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, &mut r as *mut _ as *mut c_void, size_of::<RECT>() as u32).is_err() { let _ = GetWindowRect(h, &mut r); } } r }
/// A normal window got above one that should always be on top: it goes back up. Other windows that are always on top may stay where they are.
pub fn keep_up(h: HWND) {
    unsafe {
        let l: Vec<isize> = windows().iter().filter(|w| !w.small && GetWindowLongPtrW(hw(w.h), GWL_EXSTYLE) as u32 & WS_EX_TOPMOST.0 == 0).map(|w| w.h).collect(); let mut p = h;
        for _ in 0..400 { let Ok(q) = GetWindow(p, GW_HWNDPREV) else { return }; if q.is_invalid() { return } if l.contains(&(q.0 as isize)) { let _ = SetWindowPos(h, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); return } p = q }
    }
}
/// Something in front fills its whole screen: a film, a game, a browser in full screen.
pub fn full_screen() -> bool {
    unsafe {
        let h = GetForegroundWindow(); if h.is_invalid() || h == GetDesktopWindow() || h == GetShellWindow() || desktop_class(&class(h)) { return false }
        let mut id = 0; GetWindowThreadProcessId(h, Some(&mut id)); if id == GetCurrentProcessId() || !IsWindowVisible(h).as_bool() || IsIconic(h).as_bool() { return false }
        let r = bounds(h); let (m, _) = crate::os::screen_at((r.left + r.right) / 2, (r.top + r.bottom) / 2);
        if r.left > m.left || r.top > m.top || r.right < m.right || r.bottom < m.bottom { return false }
        // the Start menu, search, the lock screen and what draws over everything are as big as the screen too, but nothing you look at in full screen
        let ex = GetWindowLongPtrW(h, GWL_EXSTYLE) as u32; if ex & (WS_EX_TRANSPARENT.0 | WS_EX_NOACTIVATE.0 | WS_EX_TOOLWINDOW.0) != 0 { return false }
        let mut cloak = 0u32; let _ = DwmGetWindowAttribute(h, DWMWA_CLOAKED, &mut cloak as *mut _ as *mut c_void, 4); if cloak != 0 { return false }
        let c = class(h); if matches!(c.as_str(), "XamlExplorerHostIslandWindow" | "MultitaskingViewFrame" | "ForegroundStaging" | "TaskSwitcherWnd" | "Shell_InputSwitchTopLevelWindow" | "Windows.UI.Core.CoreWindow") { return false }
        let e = exe_of(h).to_lowercase(); if ["\\explorer.exe", "\\searchhost.exe", "\\searchapp.exe", "\\startmenuexperiencehost.exe", "\\shellexperiencehost.exe", "\\shellhost.exe", "\\textinputhost.exe", "\\lockapp.exe", "\\logonui.exe", "\\screenclippinghost.exe", "\\snippingtool.exe"].iter().any(|n| e.ends_with(n)) && c != "CabinetWClass" { return false }
        // a window made as large as it gets is still a window: it has a title or an edge. With the taskbar away it covers the whole screen
        if IsZoomed(h).as_bool() && GetWindowLongPtrW(h, GWL_STYLE) as u32 & (WS_CAPTION.0 | WS_THICKFRAME.0) != 0 {
            let mut q = RECT::default(); let _ = GetWindowRect(h, &mut q); return c == "ApplicationFrameWindow" && (q.left, q.top, q.right, q.bottom) == (m.left, m.top, m.right, m.bottom)
        }
        true
    }
}
pub fn game_in_front() -> bool {
    let e = exe_of(hw(front())).to_lowercase();
    ["\\steamapps\\", "\\epic games\\", "\\riot games\\", "\\xboxgames\\", "\\gog galaxy\\games\\", "\\ubisoft game launcher\\games\\", "\\ea games\\", "\\battle.net\\", "\\roblox\\", "\\minecraft"].iter().any(|g| e.contains(g))
}
pub fn activate(h: isize) { unsafe { let h = hw(h); if IsIconic(h).as_bool() { let _ = ShowWindow(h, SW_RESTORE); } if !SetForegroundWindow(h).as_bool() { SwitchToThisWindow(h, true) } } }
pub fn minimize(h: isize) { unsafe { let _ = ShowWindow(hw(h), SW_MINIMIZE); } }
pub fn close(h: isize) { unsafe { let _ = PostMessageW(Some(hw(h)), WM_CLOSE, WPARAM(0), LPARAM(0)); } }

/// Where a shortcut leads: (program, what it passes to it).
pub fn link(lnk: &str) -> Option<(String, String)> {
    unsafe {
        let l: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_INPROC_SERVER).ok()?;
        l.cast::<IPersistFile>().ok()?.Load(pc(&w(lnk)), STGM_READ).ok()?;
        let mut b = [0u16; 1024]; l.GetPath(&mut b, std::ptr::null_mut(), SLGP_RAWPATH.0 as u32).ok()?;
        let mut e = [0u16; 1024]; let n = windows::Win32::System::Environment::ExpandEnvironmentStringsW(PCWSTR(b.as_ptr()), Some(&mut e)) as usize;
        let mut a = [0u16; 2048]; let _ = l.GetArguments(&mut a);
        let t = |v: &[u16]| String::from_utf16_lossy(&v[..v.iter().position(|c| *c == 0).unwrap_or(v.len())]);
        Some((if n > 0 { t(&e) } else { t(&b) }, t(&a)))
    }
}
/// Starts a program, with files for it to open.
pub fn start(path: &str, files: &[String]) -> bool {
    let a = files.iter().map(|f| format!("\"{f}\"")).collect::<Vec<_>>().join(" ");
    let dir = std::path::Path::new(path).parent().map(|p| p.to_string_lossy().into_owned()).unwrap_or_default();
    unsafe { ShellExecuteW(None, None, pc(&w(path)), if a.is_empty() { PCWSTR::null() } else { pc(&w(&a)) }, if path.to_lowercase().ends_with(".exe") { pc(&w(&dir)) } else { PCWSTR::null() }, SW_SHOWNORMAL).0 as isize > 32 }
}

/// Where a store app is now, if it isn't where it was: an update puts it in another folder, with the new version in its name.
pub fn store_now(path: &str) -> Option<String> {
    use windows::Win32::Storage::Packaging::Appx::{GetPackagePathByFullName, GetPackagesByPackageFamily};
    let low = path.to_lowercase(); let at = low.find("\\windowsapps\\")? + 13; let (pack, rest) = path.get(at..)?.split_once('\\')?; if std::path::Path::new(path).exists() { return None }
    let family = w(&format!("{}_{}", pack.split('_').next()?, pack.rsplit('_').next()?));
    unsafe {
        let (mut n, mut len) = (0u32, 0u32); let _ = GetPackagesByPackageFamily(pc(&family), &mut n, None, &mut len, None); if n == 0 || len == 0 { return None }
        let (mut names, mut text) = (vec![PWSTR::null(); n as usize], vec![0u16; len as usize]); if GetPackagesByPackageFamily(pc(&family), &mut n, Some(names.as_mut_ptr()), &mut len, Some(PWSTR(text.as_mut_ptr()))) != ERROR_SUCCESS { return None }
        for p in names { let mut b = [0u16; 1024]; let mut l = 1024u32; if GetPackagePathByFullName(PCWSTR(p.0), &mut l, Some(PWSTR(b.as_mut_ptr()))) != ERROR_SUCCESS { continue } let d = String::from_utf16_lossy(&b[..(l as usize).saturating_sub(1)]); let f = format!("{d}\\{rest}"); if std::path::Path::new(&f).exists() { return Some(f) } }
    }
    None
}

// ---------- the Windows taskbar ----------
fn bars() -> Vec<HWND> { let mut l = vec![]; unsafe { if let Ok(t) = FindWindowW(w!("Shell_TrayWnd"), None) { l.push(t) } let mut s = None; while let Ok(h) = FindWindowExW(None, s, w!("Shell_SecondaryTrayWnd"), None) { l.push(h); s = Some(h) } } l }
fn hides() -> bool { unsafe { let mut d = APPBARDATA { cbSize: size_of::<APPBARDATA>() as u32, ..zeroed() }; SHAppBarMessage(ABM_GETSTATE, &mut d) & 1 != 0 } }
fn set_hides(on: bool) { unsafe { let Some(t) = bars().first().copied() else { return }; let mut d = APPBARDATA { cbSize: size_of::<APPBARDATA>() as u32, hWnd: t, lParam: LPARAM(on as isize), ..zeroed() }; SHAppBarMessage(ABM_SETSTATE, &mut d); } }
/// Puts the taskbar away while the dock is there ("hide"), lets it hide itself ("autohide"), or brings it back.
/// What it was like before is remembered in `note`, so it comes back even after a crash.
pub fn taskbar(mode: &str, note: &std::path::Path) {
    let away = mode == "hide" || mode == "autohide";
    if away {
        if !note.exists() { let _ = std::fs::write(note, if hides() { "1" } else { "0" }); }
        if !hides() { set_hides(true) }
        for b in bars() { unsafe { let _ = ShowWindow(b, if mode == "hide" { SW_HIDE } else { SW_SHOWNA }); } }
    } else if let Ok(t) = std::fs::read_to_string(note) {
        for b in bars() { unsafe { let _ = ShowWindow(b, SW_SHOWNA); } }
        if t.trim() == "0" { set_hides(false) }
        let _ = std::fs::remove_file(note);
    }
}
pub fn taskbar_visible() -> bool { bars().first().is_some_and(|b| unsafe { IsWindowVisible(*b) }.as_bool()) }
/// Hides it right away when Windows showed it again, or lets it come back.
pub fn taskbar_away(on: bool) { for b in bars() { unsafe { if IsWindowVisible(b).as_bool() == on { let _ = ShowWindow(b, if on { SW_HIDE } else { SW_SHOWNA }); } } } }
/// Is the Start menu open?
pub fn start_open() -> bool { thread_local! { static A: Option<IAppVisibility> = unsafe { CoCreateInstance(&AppVisibility, None, CLSCTX_INPROC_SERVER).ok() }; } A.with(|a| a.as_ref().is_some_and(|a| unsafe { a.IsLauncherVisible() }.is_ok_and(|v| v.as_bool()))) }
/// Brings a window to the front together with the keyboard, by sharing the input of the window that has it now.
pub fn steal(h: HWND) { unsafe { let f = GetForegroundWindow(); let (a, b) = (GetWindowThreadProcessId(f, None), GetCurrentThreadId()); let on = a != 0 && a != b && AttachThreadInput(b, a, true).as_bool(); let _ = BringWindowToTop(h); let _ = SetForegroundWindow(h); if on { let _ = AttachThreadInput(b, a, false); } } }
/// The same command that opens it closes it again.
pub fn start_close() { start_menu() }
/// Opens Windows' own Start menu.
pub fn start_menu() { unsafe { if let Some(b) = bars().first() { let _ = PostMessageW(Some(*b), WM_SYSCOMMAND, WPARAM(SC_TASKLIST as usize), LPARAM(0)); } } }

/// Keeps a strip at an edge of the screen free of maximized windows. `thick` 0: gives it back.
pub fn reserve(h: HWND, edge: u32, screen: RECT, thick: i32) {
    static ON: Mutex<Vec<isize>> = Mutex::new(vec![]);
    let mut on = ON.lock().unwrap(); let k = h.0 as isize;
    unsafe {
        let mut d = APPBARDATA { cbSize: size_of::<APPBARDATA>() as u32, hWnd: h, uEdge: edge, rc: screen, ..zeroed() };
        if thick <= 0 { if on.contains(&k) { SHAppBarMessage(ABM_REMOVE, &mut d); on.retain(|x| *x != k) } return }
        if !on.contains(&k) { SHAppBarMessage(ABM_NEW, &mut d); on.push(k) }
        match edge { ABE_LEFT => d.rc.right = d.rc.left + thick, ABE_RIGHT => d.rc.left = d.rc.right - thick, ABE_TOP => d.rc.bottom = d.rc.top + thick, _ => d.rc.top = d.rc.bottom - thick }
        SHAppBarMessage(ABM_SETPOS, &mut d);
    }
}

// ---------- live pictures of windows ----------
pub struct Thumb(isize);
impl Drop for Thumb { fn drop(&mut self) { unsafe { let _ = DwmUnregisterThumbnail(self.0); } } }
impl Thumb {
    pub fn new(on: HWND, of: isize) -> Option<Thumb> { unsafe { DwmRegisterThumbnail(on, hw(of)).ok().map(Thumb) } }
    pub fn size(&self) -> (i32, i32) { unsafe { DwmQueryThumbnailSourceSize(self.0) }.map(|s| (s.cx, s.cy)).unwrap_or((0, 0)) }
    /// Shows it inside a box, as big as it fits.
    pub fn place(&self, r: RECT, opacity: u8) {
        let (iw, ih) = self.size(); let (bw, bh) = (r.right - r.left, r.bottom - r.top); if iw <= 0 || ih <= 0 { return }
        let k = (bw as f32 / iw as f32).min(bh as f32 / ih as f32).min(1.0); let (dw, dh) = ((iw as f32 * k) as i32, (ih as f32 * k) as i32);
        let (x, y) = (r.left + (bw - dw) / 2, r.top + (bh - dh) / 2);
        let p = DWM_THUMBNAIL_PROPERTIES { dwFlags: DWM_TNP_RECTDESTINATION | DWM_TNP_VISIBLE | DWM_TNP_OPACITY, rcDestination: RECT { left: x, top: y, right: x + dw, bottom: y + dh }, opacity, fVisible: true.into(), ..Default::default() };
        unsafe { let _ = DwmUpdateThumbnailProperties(self.0, &p); }
    }
}
/// Round corners from Windows 11 itself, for our normal windows.
pub fn round(h: HWND) { let v = 2u32; unsafe { let _ = DwmSetWindowAttribute(h, DWMWA_WINDOW_CORNER_PREFERENCE, &v as *const _ as *const c_void, 4); } }
pub fn cursor() -> (i32, i32) { let mut p = POINT::default(); unsafe { let _ = GetCursorPos(&mut p); } (p.x, p.y) }
#[allow(dead_code)]
pub fn redraw(h: HWND) { unsafe { let _ = InvalidateRect(Some(h), None, false); } }
/// Win + D, without pressing it: every window gets small, or comes back.
pub fn show_desktop() { unsafe { if let Ok(s) = CoCreateInstance::<_, IShellDispatch4>(&Shell, None, CLSCTX_INPROC_SERVER) { let _ = s.ToggleDesktop(); } } }
/// Goes to the next window of the app in front.
pub fn next_window() { let f = front(); let e = exe_of(hw(f)); let l: Vec<isize> = windows().into_iter().filter(|w| w.exe == e && !w.small).map(|w| w.h).collect(); if l.len() > 1 { activate(*l.last().unwrap()) } }
