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
    NOW.store(p, Ordering::Release);
}
fn read(l: &str) -> Words {
    use std::io::Read; let mut t = String::new(); let _ = flate2::read::DeflateDecoder::new(&include_bytes!(concat!(env!("OUT_DIR"), "/lang.bin"))[..]).read_to_string(&mut t);
    let part = t.split('\u{1}').find_map(|p| p.strip_prefix(l).and_then(|p| p.strip_prefix('\n'))).unwrap_or("").replace("\\n", "\n\u{3}"); let part: &'static str = Box::leak(part.into_boxed_str());
    // a new line inside a word was marked, so it isn't the end of the entry
    let mut m = Words::new(); let mut from = 0; let b = part.as_bytes(); let mut i = 0;
    while i <= b.len() { if i == b.len() || b[i] == b'\n' && b.get(i + 1) != Some(&3) { if let Some((k, v)) = part[from..i].split_once('\t') { if !v.is_empty() && !k.contains('\u{3}') && !v.contains('\u{3}') { m.insert(k, v); } } from = i + 1 } i += 1 } m
}
#[cfg(windows)] fn system() -> String { let mut b = [0u16; 85]; let n = unsafe { windows::Win32::Globalization::GetUserDefaultLocaleName(&mut b) }; String::from_utf16_lossy(&b[..(n.max(1) - 1) as usize]).to_lowercase() }
#[cfg(not(windows))] fn system() -> String { String::new() }
/// The same words in the language you chose.
#[cfg(not(windows))] pub static MISSING: std::sync::Mutex<std::collections::BTreeSet<String>> = std::sync::Mutex::new(std::collections::BTreeSet::new());
pub fn t(s: &str) -> &str { #[cfg(not(windows))] { let p = NOW.load(Ordering::Acquire); if !p.is_null() && !unsafe { &*p }.contains_key(s) { MISSING.lock().unwrap().insert(s.into()); } } let p = NOW.load(Ordering::Acquire); if p.is_null() { s } else { unsafe { &*p }.get(s).copied().unwrap_or(s) } }
