//! Sound, brightness, Wi-Fi, Bluetooth and a few switches of Windows itself. Slow things run on a thread of their own.
use crate::os::{pc, w};
use serde_json::{json, Value};
use std::{ffi::c_void, mem::size_of, sync::{mpsc, Mutex, OnceLock}};
use windows::{core::*, Devices::Radios::*, Networking::Connectivity::NetworkInformation, Win32::{Devices::Display::*, Foundation::*, Graphics::Gdi::*, Media::Audio::{Endpoints::IAudioEndpointVolume, *}, Storage::FileSystem::*, System::{Com::*, IO::DeviceIoControl, Power::*, Registry::*, Shutdown::LockWorkStation}, UI::WindowsAndMessaging::*}};

/// What Control Center and the top bar show. Null: this PC doesn't have it.
static NOW: Mutex<Value> = Mutex::new(Value::Null);
static JOBS: OnceLock<mpsc::Sender<String>> = OnceLock::new();
pub fn now() -> Value { let v = NOW.lock().unwrap().clone(); if v.is_null() { json!({}) } else { v } }
/// Does something ("vol:40", "wifi:", "look:" only looks again) and tells `main` with message `m` when it's done.
pub fn ask(what: &str, main: isize, m: u32) {
    let tx = JOBS.get_or_init(|| {
        let (tx, rx) = mpsc::channel::<String>();
        std::thread::spawn(move || {
            unsafe { let _ = CoInitializeEx(None, COINIT_MULTITHREADED); }
            while let Ok(mut j) = rx.recv() {
                // while a slider moves, only the newest value counts
                let mut rest = vec![]; while let Ok(n) = rx.try_recv() { if n.split(':').next() == j.split(':').next() { j = n } else { rest.push(n) } }
                for j in std::iter::once(j).chain(rest) { run(&j) }
                look(); unsafe { let _ = PostMessageW(Some(HWND(main as *mut c_void)), m, WPARAM(0), LPARAM(0)); }
            }
        });
        tx
    });
    let _ = tx.send(what.into());
}
fn run(j: &str) {
    let (k, v) = j.split_once(':').unwrap_or((j, "")); let n = v.parse::<f32>().unwrap_or(0.0) / 100.0;
    match k {
        "vol" => if let Some(a) = speaker() { unsafe { let _ = a.SetMasterVolumeLevelScalar(n.clamp(0.0, 1.0), std::ptr::null()); if n > 0.0 { let _ = a.SetMute(false, std::ptr::null()); } } },
        "volby" => if let Some(a) = speaker() { unsafe { let o = a.GetMasterVolumeLevelScalar().unwrap_or(0.0); let _ = a.SetMasterVolumeLevelScalar((o + n).clamp(0.0, 1.0), std::ptr::null()); } },
        "mute" => if let Some(a) = speaker() { unsafe { let m = a.GetMute().map(|b| b.as_bool()).unwrap_or(false); let _ = a.SetMute(!m, std::ptr::null()); } },
        "bright" => bright(Some(n.clamp(0.0, 1.0))).map_or((), |_| ()),
        "wifi" => radio(RadioKind::WiFi, true).map_or((), |_| ()), "bt" => radio(RadioKind::Bluetooth, true).map_or((), |_| ()),
        "dark" => dark(),
        _ => {}
    }
}
fn look() {
    let v = speaker().map(|a| unsafe { (a.GetMasterVolumeLevelScalar().unwrap_or(0.0), a.GetMute().map(|b| b.as_bool()).unwrap_or(false)) });
    let net = NetworkInformation::GetInternetConnectionProfile().ok(); let name = net.as_ref().and_then(|p| p.ProfileName().ok()).map(|n| n.to_string()); let over_air = net.as_ref().is_some_and(|p| p.IsWlanConnectionProfile().unwrap_or(false));
    let bars = net.as_ref().and_then(|p| p.GetSignalBars().ok()).and_then(|b| b.Value().ok());
    let n = json!({ "vol": v.map(|v| v.0), "mute": v.map(|v| v.1), "bright": bright(None), "wifi": radio(RadioKind::WiFi, false), "bt": radio(RadioKind::Bluetooth, false), "ssid": if over_air { name.clone() } else { None }, "online": net.is_some(), "air": over_air, "bars": bars, "dark": crate::os::dark_mode() });
    *NOW.lock().unwrap() = n;
}
fn speaker() -> Option<IAudioEndpointVolume> { unsafe { let e: IMMDeviceEnumerator = CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL).ok()?; e.GetDefaultAudioEndpoint(eRender, eMultimedia).ok()?.Activate(CLSCTX_ALL, None).ok() } }
/// Is it on? With `flip`: turns it on or off first.
fn radio(kind: RadioKind, flip: bool) -> Option<bool> {
    static MAY: OnceLock<bool> = OnceLock::new();
    if !MAY.get_or_init(|| Radio::RequestAccessAsync().and_then(|a| a.get()).is_ok_and(|a| a == RadioAccessStatus::Allowed)) { return None }
    let r = Radio::GetRadiosAsync().ok()?.get().ok()?.into_iter().find(|r| r.Kind().is_ok_and(|k| k == kind))?;
    let on = r.State().ok()? == RadioState::On;
    if !flip { return Some(on) }
    let _ = r.SetStateAsync(if on { RadioState::Off } else { RadioState::On }).ok()?.get(); Some(!on)
}
/// The brightness from 0 to 1: first the way laptops do it, then the way screens with a cable do it.
fn bright(set: Option<f32>) -> Option<f32> {
    unsafe {
        if let Ok(h) = CreateFileW(w!("\\\\.\\LCD"), (GENERIC_READ | GENERIC_WRITE).0, FILE_SHARE_READ | FILE_SHARE_WRITE, None, OPEN_EXISTING, Default::default(), None) {
            let mut n = 0u32; let mut b = [0u8; 3]; let got = DeviceIoControl(h, 0x0023_0498, None, 0, Some(b.as_mut_ptr() as *mut c_void), 3, Some(&mut n), None).is_ok() && n >= 3 && b.iter().any(|x| *x != 0);
            let out = got.then(|| { let v = set.map_or(if b[0] == 2 { b[2] } else { b[1] }, |s| (s * 100.0) as u8); if set.is_some() { let q = [3u8, v, v]; let _ = DeviceIoControl(h, 0x0023_049C, Some(q.as_ptr() as *const c_void), 3, None, 0, Some(&mut n), None); } v as f32 / 100.0 });
            let _ = CloseHandle(h); if out.is_some() { return out }
        }
        let m = MonitorFromPoint(POINT::default(), MONITOR_DEFAULTTOPRIMARY); let mut c = 0u32; GetNumberOfPhysicalMonitorsFromHMONITOR(m, &mut c).ok()?; if c == 0 { return None }
        let mut l = vec![PHYSICAL_MONITOR::default(); c as usize]; GetPhysicalMonitorsFromHMONITOR(m, &mut l).ok()?;
        let p = l[0].hPhysicalMonitor; let (mut a, mut n, mut z) = (0u32, 0u32, 0u32);
        let r = (GetMonitorBrightness(p, &mut a, &mut n, &mut z) != 0 && z > a).then(|| { let v = set.unwrap_or((n - a) as f32 / (z - a) as f32); if set.is_some() { SetMonitorBrightness(p, a + ((z - a) as f32 * v) as u32); } v });
        let _ = DestroyPhysicalMonitors(&l); r
    }
}
/// Switches Windows and its apps between light and dark.
fn dark() {
    let v = u32::from(crate::os::dark_mode());
    unsafe {
        for n in [w!("AppsUseLightTheme"), w!("SystemUsesLightTheme")] { let _ = RegSetKeyValueW(HKEY_CURRENT_USER, w!("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"), n, REG_DWORD.0, Some(&v as *const _ as *const c_void), 4); }
        let t = w("ImmersiveColorSet"); SendMessageTimeoutW(HWND_BROADCAST, WM_SETTINGCHANGE, WPARAM(0), LPARAM(t.as_ptr() as isize), SMTO_ABORTIFHUNG, 200, None);
    }
}
pub fn awake(on: bool) { unsafe { SetThreadExecutionState(if on { ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED } else { ES_CONTINUOUS }); } }
pub fn lock() { unsafe { let _ = LockWorkStation(); } }
pub fn sleep() { unsafe { let _ = SetSuspendState(false, false, false); } }
pub fn copy_text(t: &str) {
    use windows::Win32::System::{DataExchange::*, Memory::*};
    unsafe {
        if OpenClipboard(None).is_err() { return } let _ = EmptyClipboard(); let v = w(&t.replace("\r\n", "\n").replace('\n', "\r\n"));
        if let Ok(g) = GlobalAlloc(GMEM_MOVEABLE, v.len() * 2) { let p = GlobalLock(g) as *mut u16; if !p.is_null() { std::ptr::copy_nonoverlapping(v.as_ptr(), p, v.len()); let _ = GlobalUnlock(g); let _ = SetClipboardData(13, Some(HANDLE(g.0))); } }
        let _ = CloseClipboard();
    }
}
/// The text on the clipboard, unless a password manager asked not to look at it.
pub fn copied() -> Option<String> {
    use windows::Win32::System::DataExchange::*;
    unsafe { for f in ["ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore"] { if IsClipboardFormatAvailable(RegisterClipboardFormatW(pc(&w(f)))).is_ok() { return None } } IsClipboardFormatAvailable(13).ok()?; }
    Some(crate::os::clipboard()).filter(|t| !t.trim().is_empty() && t.len() < 20_000)
}
#[allow(dead_code)] const _: usize = size_of::<HMONITOR>();
