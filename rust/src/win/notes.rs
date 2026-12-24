//! The notifications Windows keeps, for the widget panel. Windows has a door for this: it asks you, and you can close it again.
//! They're only read while the panel is open, they aren't saved, and they never leave the computer.
use super::*;
use std::sync::{atomic::AtomicBool, OnceLock};
use windows::UI::Notifications::{Management::*, KnownNotificationBindings, NotificationKinds, UserNotification};

pub(super) const WM_NOTES: u32 = WM_APP + 41;
pub(super) static NOW: Mutex<Value> = Mutex::new(Value::Null);
pub(super) static OPEN: AtomicBool = AtomicBool::new(false);
pub(super) enum Ask { Look, Drop(u32), Clear }

pub(super) fn ask(main: HWND, what: Ask) {
    static TO: OnceLock<Mutex<mpsc::Sender<Ask>>> = OnceLock::new(); let main = main.0 as isize;
    let _ = TO.get_or_init(|| { let (tx, rx) = mpsc::channel(); std::thread::spawn(move || run(rx, main)); Mutex::new(tx) }).lock().unwrap().send(what);
}
fn run(rx: mpsc::Receiver<Ask>, main: isize) {
    unsafe { let _ = windows::Win32::System::Com::CoInitializeEx(None, windows::Win32::System::Com::COINIT_MULTITHREADED); }
    let mut l: Option<UserNotificationListener> = None; let mut gone: HashSet<u32> = HashSet::new(); // the ones you cleared: they stay away, even if Windows is slow to forget them
    loop {
        // while the panel is open it looks every one and a half seconds, and never when it's closed
        let a = if OPEN.load(Ordering::Relaxed) { match rx.recv_timeout(Duration::from_millis(1500)) { Ok(a) => a, Err(mpsc::RecvTimeoutError::Timeout) => Ask::Look, Err(_) => return } } else { match rx.recv() { Ok(a) => a, Err(_) => return } };
        if l.is_none() { l = UserNotificationListener::Current().ok() }
        let new = match &l { None => json!({ "state": "none" }), Some(l) => {
            match a { Ask::Drop(id) => { gone.insert(id); trace("remove", l.RemoveNotification(id)) } Ask::Clear => {
                let ids: Vec<u32> = l.GetNotificationsAsync(NotificationKinds::Toast).and_then(|o| o.get()).map(|v| v.into_iter().filter_map(|n| n.Id().ok()).collect()).unwrap_or_default();
                trace("clear", l.ClearNotifications()); for id in ids { gone.insert(id); trace("remove", l.RemoveNotification(id)) }
            } Ask::Look => {} }
            match look(l, &mut gone) { Ok(v) => v, Err(e) => { trace("look", Err(e.clone())); json!({ "state": "none", "why": e.to_string() }) } }
        } };
        let mut n = NOW.lock().unwrap(); if *n != new { *n = new; drop(n); unsafe { let _ = PostMessageW(Some(shell::hw(main)), WM_NOTES, WPARAM(0), LPARAM(0)); } }
    }
}
/// Only in tests: what Windows said.
fn trace(what: &str, r: Result<()>) { if let (Err(e), Some(h)) = (r, std::env::var_os("GLASSDESK_HOME").filter(|h| !h.is_empty())) { use std::io::Write; if let Ok(mut f) = fs::OpenOptions::new().create(true).append(true).open(PathBuf::from(h).join("notes.txt")) { let _ = writeln!(f, "{what}: {e}"); } } }
fn look(l: &UserNotificationListener, gone: &mut HashSet<u32>) -> Result<Value> {
    let mut s = l.GetAccessStatus()?; if s == UserNotificationListenerAccessStatus::Unspecified { s = l.RequestAccessAsync()?.get()? }
    if s != UserNotificationListenerAccessStatus::Allowed { return Ok(json!({ "state": "off" })) }
    let mut all: Vec<(i64, Value)> = l.GetNotificationsAsync(NotificationKinds::Toast)?.get()?.into_iter().filter_map(|n| one(&n).ok()).collect();
    let left = all.iter().filter(|n| gone.contains(&(n.1["id"].as_u64().unwrap_or(0) as u32))).count(); if left > 0 { trace("Windows still has", Err(Error::new(E_FAIL, format!("{left}")))) }
    gone.retain(|g| all.iter().any(|n| n.1["id"] == *g)); all.retain(|n| !gone.contains(&(n.1["id"].as_u64().unwrap_or(0) as u32)));
    all.sort_by_key(|n| std::cmp::Reverse(n.0)); all.truncate(40); Ok(json!({ "state": "on", "list": all.into_iter().map(|n| n.1).collect::<Vec<_>>() }))
}
fn one(n: &UserNotification) -> Result<(i64, Value)> {
    let when = n.CreationTime().map(|t| t.UniversalTime / 10_000_000 - 11_644_473_600).unwrap_or(0);
    let app = n.AppInfo().ok(); let id = app.as_ref().and_then(|a| a.AppUserModelId().ok()).map(|a| a.to_string()).unwrap_or_default();
    let name = app.as_ref().and_then(|a| a.DisplayInfo().ok()).and_then(|d| d.DisplayName().ok()).map(|d| d.to_string()).filter(|d| !d.trim().is_empty()).unwrap_or_else(|| id.rsplit(['\\', '!', '.']).next().unwrap_or("Windows").to_string());
    let mut t = vec![]; if let Ok(b) = n.Notification()?.Visual()?.GetBinding(&KnownNotificationBindings::ToastGeneric()?) { for e in b.GetTextElements()? { if let Ok(x) = e.Text() { let x = x.to_string().trim().chars().take(400).collect::<String>(); if !x.is_empty() { t.push(x) } } } }
    let title = if t.is_empty() { String::new() } else { t.remove(0) };
    Ok((when, json!({ "id": n.Id()?, "app": name, "aumid": id, "title": title, "text": t.join(" "), "when": when })))
}
/// A click on one: its app comes to the front. (Windows doesn't let anyone else press the notification itself.)
pub(super) fn open(main: HWND, id: u32) {
    let app = NOW.lock().unwrap()["list"].as_array().and_then(|l| l.iter().find(|n| n["id"] == id)).and_then(|n| n["aumid"].as_str().map(str::to_string)).unwrap_or_default();
    ask(main, Ask::Drop(id)); if app.is_empty() { return }
    let low = app.to_lowercase(); let there = shell::windows().into_iter().find(|w| shell::store_id(shell::hw(w.h)).is_some_and(|i| i.to_lowercase() == low));
    match there { Some(w) => shell::activate(w.h), None => os::open(&format!("shell:AppsFolder\\{app}")) }
}
