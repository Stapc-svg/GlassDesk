//! Other languages. The words come from the regular GlassDesk's own translations, and what's missing stays in English.
use crate::cfg::Cfg;
use std::{collections::HashMap, sync::{atomic::{AtomicPtr, Ordering}}};

type Words = HashMap<&'static str, &'static str>;
static NOW: AtomicPtr<Words> = AtomicPtr::new(std::ptr::null_mut());
pub const ALL: [&str; 8] = ["zh", "es", "ru", "de", "fr", "pt", "ja", "he"];
/// Takes the language from the settings. Each one is read once and stays, so words can be handed out without copying.
pub fn choose(c: &Cfg) {
    let want = c.get("Language").unwrap_or("auto").trim().to_string(); let want = if want == "auto" { system() } else { want }; let l = ALL.iter().find(|l| want.starts_with(**l));
    let p = l.map_or(std::ptr::null_mut(), |l| { thread_local! { static HAVE: std::cell::RefCell<HashMap<&'static str, usize>> = Default::default(); } HAVE.with(|h| *h.borrow_mut().entry(l).or_insert_with(|| Box::into_raw(Box::new(read(l))) as usize)) as *mut Words });
    NOW.store(p, Ordering::Release); *CODE.lock().unwrap() = l.copied().unwrap_or("en"); learn(l.copied());
}
fn read(l: &str) -> Words {
    use std::io::Read; let mut t = String::new(); let _ = flate2::read::DeflateDecoder::new(&include_bytes!(concat!(env!("OUT_DIR"), "/lang.bin"))[..]).read_to_string(&mut t);
    let part = t.split('\u{1}').find_map(|p| p.strip_prefix(l).and_then(|p| p.strip_prefix('\n'))).unwrap_or("").replace("\\n", "\n\u{3}"); let part = if l == "he" { part.replace('\t', "\t\u{200F}") } else { part }; // Hebrew sentences that start with an English word still run from right to left
    let part: &'static str = Box::leak(part.into_boxed_str());
    // a new line inside a word was marked, so it isn't the end of the entry
    let mut m = Words::new(); let mut from = 0; let b = part.as_bytes(); let mut i = 0;
    while i <= b.len() { if i == b.len() || b[i] == b'\n' && b.get(i + 1) != Some(&3) { if let Some((k, v)) = part[from..i].split_once('\t') { if !v.is_empty() && !k.contains('\u{3}') && !v.contains('\u{3}') { m.insert(k, v); } } from = i + 1 } i += 1 } m
}
#[cfg(windows)] fn system() -> String { let mut b = [0u16; 85]; let n = unsafe { windows::Win32::Globalization::GetUserDefaultLocaleName(&mut b) }; String::from_utf16_lossy(&b[..(n.max(1) - 1) as usize]).to_lowercase() }
#[cfg(not(windows))] fn system() -> String { String::new() }
/// The same words in the language you chose.
#[cfg(not(windows))] pub static MISSING: std::sync::Mutex<std::collections::BTreeSet<String>> = std::sync::Mutex::new(std::collections::BTreeSet::new());
thread_local! { static QUIET: std::cell::Cell<bool> = const { std::cell::Cell::new(false) }; }
/// Your own words are never translated, even when they look like ours.
pub fn quiet(on: bool) { QUIET.with(|q| q.set(on)) }
pub fn t(s: &str) -> &str { if QUIET.with(|q| q.get()) { return s } #[cfg(not(windows))] { let p = NOW.load(Ordering::Acquire); if !p.is_null() && !unsafe { &*p }.contains_key(s) { MISSING.lock().unwrap().insert(s.into()); } } let p = NOW.load(Ordering::Acquire); if p.is_null() { s } else { unsafe { &*p }.get(s).copied().unwrap_or(s) } }
/// The same without the mark that says "this runs from right to left": for words that are kept, like the name of a new widget.
pub fn plain(s: &str) -> &str { t(s).trim_start_matches('\u{200F}') }
/// The language as a widget sees it, and the words the blocks of the Studio say.
static CODE: std::sync::Mutex<&'static str> = std::sync::Mutex::new("en");
pub fn code() -> &'static str { *CODE.lock().unwrap() }
const SAID: [&str; 14] = ["Add", "of {0}", "What do you want to add?", "Timer", "The time is up", "Again", "Today", "Tomorrow", "Yesterday", "{0} h", "Now", "Click to write", "Your note", "Search"];
pub fn said() -> serde_json::Value { if code() == "en" { return serde_json::Value::Null } SAID.iter().filter(|w| t(w) != **w).map(|w| (w.to_string(), serde_json::Value::from(t(w)))).collect::<serde_json::Map<_, _>>().into() }
/// The same, with something in the place of {0}: f("{0} files", 12).
pub fn f(s: &str, x: impl std::fmt::Display) -> String { t(s).replace("{0}", &x.to_string()) }
/// Two of them: {0} and {1}.
pub fn f2(s: &str, x: impl std::fmt::Display, y: impl std::fmt::Display) -> String { t(s).replace("{1}", &y.to_string()).replace("{0}", &x.to_string()) }
/// The names of the days (Sunday first), the months, and both short, in the language you chose. Windows knows them.
pub struct Names { pub days: Vec<String>, pub months: Vec<String>, pub short_days: Vec<String>, pub short_months: Vec<String>, /** one letter for each day, for calendars */ pub letters: Vec<String> }
/// The day the week starts with where you live: 0 is Sunday.
pub static FIRST: std::sync::atomic::AtomicU32 = std::sync::atomic::AtomicU32::new(0);
static NAMES: std::sync::Mutex<Option<std::sync::Arc<Names>>> = std::sync::Mutex::new(None);
pub fn names() -> Option<std::sync::Arc<Names>> { NAMES.lock().unwrap().clone() }
#[cfg(windows)] fn learn(l: Option<&str>) {
    use windows::Win32::Globalization::*; { let mut b = [0u16; 8]; let n = unsafe { GetLocaleInfoEx(None, LOCALE_IFIRSTDAYOFWEEK, Some(&mut b)) }; if n > 1 { FIRST.store((b[0].saturating_sub(48) as u32 + 1) % 7, Ordering::Relaxed) } } let n = l.map(|l| {
        let code: Vec<u16> = match l { "he" => "he-IL", "es" => "es-ES", "fr" => "fr-FR", "de" => "de-DE", "pt" => "pt-BR", "ru" => "ru-RU", "zh" => "zh-CN", "ja" => "ja-JP", o => o }.encode_utf16().chain([0]).collect();
        let get = |k: u32| { let mut b = [0u16; 90]; let n = unsafe { GetLocaleInfoEx(windows::core::PCWSTR(code.as_ptr()), k, Some(&mut b)) }; String::from_utf16_lossy(&b[..(n.max(1) - 1) as usize]) };
        // Windows starts the week on Monday
        let week = |k: u32| (0..7).map(|i| get(k + (i + 6) % 7)).collect(); let year = |k: u32| (0..12).map(|i| get(k + i)).collect(); std::sync::Arc::new(Names { days: week(LOCALE_SDAYNAME1), months: year(LOCALE_SMONTHNAME1), short_days: week(LOCALE_SABBREVDAYNAME1), short_months: year(LOCALE_SABBREVMONTHNAME1), letters: week(LOCALE_SSHORTESTDAYNAME1).into_iter().map(|d: String| d.chars().take(1).collect::<String>().to_uppercase()).collect() })
    }).filter(|n| n.days.iter().chain(&n.months).all(|x| !x.is_empty())); *NAMES.lock().unwrap() = n
}
#[cfg(not(windows))] fn learn(_: Option<&str>) {}
