//! Settings: "name=value" lines, the same names as in the C# app. Lines this version doesn't know are kept.
use crate::code::{escape, unescape};
use std::{fs, path::{Path, PathBuf}};

#[derive(Default, Clone)]
pub struct Cfg { lines: Vec<(String, String)>, pub file: PathBuf, pub dirty: bool }
impl Cfg {
    /// Settings that aren't in a file.
    pub fn blank() -> Cfg { Cfg { lines: vec![], file: PathBuf::new(), dirty: false } }
    /// Opens the settings. The first time, it starts with a copy of the C# app's settings (and never writes to those).
    pub fn open(folder: &Path, old: Option<&Path>) -> Cfg {
        let file = folder.join("settings.ini");
        let _ = fs::create_dir_all(folder);
        let first = !file.exists();
        let text = fs::read_to_string(&file).ok().or_else(|| old.filter(|_| first).and_then(|o| fs::read_to_string(o.join("settings.ini")).ok())).unwrap_or_default();
        Cfg { lines: text.trim_start_matches('\u{feff}').lines().filter_map(|l| l.split_once('=')).map(|(k, v)| (k.trim().to_string(), v.to_string())).filter(|(k, _)| !k.is_empty()).collect(), file, dirty: first }
    }
    pub fn save(&mut self) {
        if !self.dirty || self.file.as_os_str().is_empty() { return }
        let text: String = self.lines.iter().map(|(k, v)| format!("{k}={v}\r\n")).collect();
        // write beside it first, so a crash can't leave half a file
        let tmp = self.file.with_extension("new");
        if fs::write(&tmp, text).and_then(|_| fs::rename(&tmp, &self.file)).is_ok() { self.dirty = false }
    }
    pub fn get(&self, k: &str) -> Option<&str> { self.lines.iter().find(|l| l.0 == k).map(|l| l.1.as_str()) }
    pub fn set(&mut self, k: &str, v: &str) {
        match self.lines.iter_mut().find(|l| l.0 == k) { Some(l) if l.1 == v => return, Some(l) => l.1 = v.into(), None => self.lines.push((k.into(), v.into())) }
        self.dirty = true;
    }
    pub fn remove(&mut self, k: &str) { let n = self.lines.len(); self.lines.retain(|l| l.0 != k); self.dirty |= n != self.lines.len() }
    pub fn on(&self, k: &str, def: bool) -> bool { self.get(k).map_or(def, |v| v.trim() == "1") }
    pub fn set_on(&mut self, k: &str, v: bool) { self.set(k, if v { "1" } else { "0" }) }
    pub fn num(&self, k: &str, def: f64) -> f64 { self.get(k).and_then(|v| v.trim().parse().ok()).filter(|v: &f64| v.is_finite()).unwrap_or(def) }
    pub fn text(&self, k: &str) -> String { self.get(k).map(unescape).unwrap_or_default() }
    pub fn set_text(&mut self, k: &str, v: &str) { self.set(k, &escape(v)) }
    /// All lines that start with a word: ("cat.docs", "1") for "cat." gives ("docs", "1").
    pub fn all(&self, start: &str) -> Vec<(String, String)> { self.lines.iter().filter_map(|(k, v)| k.strip_prefix(start).map(|r| (r.to_string(), v.clone()))).collect() }
    /// Replaces a numbered list, like rule.0, rule.1 …
    pub fn set_list(&mut self, start: &str, l: &[String]) { self.lines.retain(|x| !x.0.starts_with(start)); for (i, v) in l.iter().enumerate() { self.lines.push((format!("{start}{i}"), v.clone())) } self.dirty = true }
    pub fn rect(&self, id: &str) -> Option<[i32; 4]> { let p: Vec<i32> = self.get(&format!("pos.{id}"))?.split(',').filter_map(|n| n.trim().parse().ok()).collect(); p.try_into().ok() }
    pub fn set_rect(&mut self, id: &str, r: [i32; 4]) { self.set(&format!("pos.{id}"), &format!("{},{},{},{}", r[0], r[1], r[2], r[3])) }
}
