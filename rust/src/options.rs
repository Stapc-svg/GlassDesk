//! The settings a widget made with code can have: widget({ settings: { fish: 5 } }). The rows with their switches and colors, and the window of a widget on the desktop.
use crate::{code::{color_of, Design, KEPT}, gfx::*, sheet::*};
use serde_json::{json, Value};

const COLORS: [&str; 12] = ["red", "orange", "yellow", "green", "teal", "blue", "indigo", "purple", "pink", "brown", "white", "black"];
/// What something is now: what people chose, or its first value.
fn now(s: &Value, kept: &Value) -> Value { let v = &kept[s["key"].as_str().unwrap_or("")]; if !v.is_null() && (s["kind"] == "number") == v.is_number() && (s["kind"] == "switch") == v.is_boolean() { v.clone() } else { s["start"].clone() } }
fn number(v: f64) -> String { let t = format!("{v:.3}"); t.trim_end_matches('0').trim_end_matches('.').to_string() }
/// Draws the rows. `y` moves on. Their commands start with "opt:", and `change` does them.
pub fn rows(k: &mut Kit, c: &mut Canvas, l: &Value, kept: &Value, x: f32, y: &mut f32, w: f32) {
    let Some(l) = l.as_array() else { return };
    for (i, s) in l.iter().enumerate() {
        let (key, name, v) = (s["key"].as_str().unwrap_or(""), s["name"].as_str().unwrap_or(""), now(s, kept)); if i > 0 { c.rect(x, *y - 7.0, w, 1.0, 0.0, &k.line.into()) }
        let half = w * 0.5; k.say(c, name, 13.5, Face::Text, k.ink, x, *y + 5.0, half - 10.0); let r = x + w;
        match s["kind"].as_str().unwrap_or("") {
            "switch" => { let on = v == true; k.switch(c, r - 42.0, *y + 3.0, on, &format!("opt:{key}={}", !on)) }
            "number" => {
                let (lo, hi, n) = (s["min"].as_f64().unwrap_or(0.0), s["max"].as_f64().unwrap_or(1.0), v.as_f64().unwrap_or(0.0)); let t = number(n); let sw = half - 58.0; let at = ((n - lo) / (hi - lo).max(1e-9)).clamp(0.0, 1.0) as f32; let sx = x + half;
                k.spot([sx - 8.0, *y, sw + 16.0, 30.0], &format!("slide:{key}:{sx}:{sw}")); c.rect(sx, *y + 12.0, sw, 6.0, 3.0, &alpha(k.ink, 0.16).into()); c.rect(sx, *y + 12.0, (sw * at).max(6.0), 6.0, 3.0, &k.blue.into()); c.circle(sx + sw * at, *y + 15.5, 9.0, &[0.0, 0.0, 0.0, 0.18].into()); c.circle(sx + sw * at, *y + 15.0, 8.5, &WHITE.into());
                let b = [r - 44.0, *y + 1.0, 44.0, 28.0]; k.spot(b, &format!("ask:opt.{key}\u{1}{name}\u{1}{}\u{1}{t}\u{1}", crate::lang::f2("From {0} to {1}", number(lo), number(hi)))); c.text(&t, b[0], b[1], b[2], b[3], Put::new(13.0, Face::TextBold).right().middle(), &k.ink.into())
            }
            "pick" => { let o = s["options"].as_array().map(|l| l.iter().filter_map(|o| o.as_str()).map(|o| format!("{o}\u{2}{o}")).collect::<Vec<_>>().join("\u{1}")).unwrap_or_default(); let t = v.as_str().unwrap_or(""); let b = [x + half, *y, half, 30.0]; let hot = k.spot(b, &format!("pick:opt.{key}\u{3}{t}\u{3}{o}")); c.rect(b[0], b[1], b[2], b[3], 9.0, &if hot { alpha(k.ink, 0.2) } else { k.fill }.into()); k.say(c, t, 13.0, Face::Text, k.ink, b[0] + 11.0, *y + 5.5, half - 36.0); if let Some(p) = crate::code::curve(&[(r - 19.0, *y + 13.0), (r - 15.0, *y + 17.0), (r - 11.0, *y + 13.0)], false, false) { c.stroke(&p, &k.sub.into(), 1.6, false) } }
            "color" => { let t = v.as_str().unwrap_or(""); let n = COLORS.len() + 1; let q = (half / n as f32).min(22.0); let own = !COLORS.contains(&t); let d = k.dark; for (j, o) in COLORS.iter().chain(["+"].iter()).enumerate() { let (a, b) = (r - q * (n - j) as f32 + q / 2.0, *y + 15.0); let on = if *o == "+" { own } else { t == *o }; k.spot([a - q / 2.0, *y, q, 30.0], &if *o == "+" { format!("tint:opt.{key}:{t}") } else { format!("opt:{key}={}", json!(o)) }); let z = q * 0.36; if *o == "+" && !own { c.circle(a, b, z, &k.fill.into()); c.icon("plus", a - 4.5, b - 4.5, 9.0, &k.ink.into()); } else { c.circle(a, b, z, &color_of(if own && *o == "+" { t } else { o }, d).into()); c.arc(a, b, z, 0.0, 360.0, 0.8, &alpha(k.ink, 0.25).into()) } if on { c.arc(a, b, z + 2.4, 0.0, 360.0, 1.7, &k.ink.into()) } } }
            _ => { let t = v.as_str().unwrap_or(""); k.field(c, [x + half, *y, half, 30.0], &t.replace('\n', " "), "Type something", false, &format!("ask:opt.{key}\u{1}{name}\u{1}{name}\u{1}{t}\u{1}{}", if s["lines"] == true { "many" } else { "" })) }
        }
        *y += 34.0; if let Some(a) = s["about"].as_str() { *y += k.para(c, a, 12.0, k.sub, x, *y - 3.0, half - 10.0) } *y += 14.0
    }
}
/// Does a command of a row: "opt:key=value" with a value as JSON, or "opt.key" with words someone typed. False: it isn't one.
pub fn change(l: &Value, kept: &mut Value, cmd: &str) -> bool {
    let find = |k: &str| l.as_array().and_then(|l| l.iter().find(|s| s["key"] == k)); if !kept.is_object() { *kept = json!({}) }
    if let Some((k, v)) = cmd.strip_prefix("opt:").and_then(|c| c.split_once('=')) { if find(k).is_some() { kept[k] = serde_json::from_str(v).unwrap_or(Value::Null) } return true }
    let Some((k, v)) = cmd.strip_prefix("opt.").and_then(|c| c.split_once('=')) else { return false }; let Some(s) = find(k) else { return true };
    kept[k] = match s["kind"].as_str() { Some("number") => { let Ok(n) = v.trim().replace(',', ".").parse::<f64>() else { return true }; json!(n.clamp(s["min"].as_f64().unwrap_or(f64::MIN), s["max"].as_f64().unwrap_or(f64::MAX))) } _ => json!(v) }; true
}
/// The mouse pulls a number: `held` is the command of its slider.
pub fn slide(l: &Value, kept: &mut Value, held: &str, x: f32) -> bool {
    let p: Vec<&str> = held.strip_prefix("slide:").unwrap_or("").rsplitn(3, ':').collect(); let [w, x0, key] = p[..] else { return false }; let (Ok(w), Ok(x0)) = (w.parse::<f32>(), x0.parse::<f32>()) else { return false }; let Some(s) = l.as_array().and_then(|l| l.iter().find(|s| s["key"] == *key)) else { return false };
    let (lo, hi, step) = (s["min"].as_f64().unwrap_or(0.0), s["max"].as_f64().unwrap_or(1.0), s["step"].as_f64().unwrap_or(0.0)); let mut v = lo + ((x - x0) / w).clamp(0.0, 1.0) as f64 * (hi - lo); if step > 0.0 { v = lo + ((v - lo) / step).round() * step } let v = json!((v * 1e6).round() / 1e6); if !kept.is_object() { *kept = json!({}) } if kept[key] == v { return false } kept[key] = v; true
}
/// What people chose, from what the widget remembers.
pub fn kept(store: &crate::code::Store) -> Value { store.borrow().get(KEPT).and_then(|t| serde_json::from_str(t).ok()).unwrap_or_else(|| json!({})) }
pub fn keep(store: &crate::code::Store, v: &Value) { store.borrow_mut().insert(KEPT.into(), v.to_string()); }

/// The window "Settings" of one widget on the desktop. Every change shows at once.
pub struct Options { k: Kit, d: Design, pub id: String, kept: Value, held: Option<String>, scroll: f32, tall: f32 }
impl Options {
    pub fn new(d: Design, id: &str, kept: Value) -> Options { Options { k: Kit::default(), d, id: id.into(), kept, held: None, scroll: 0.0, tall: 0.0 } }
    fn send(&self) -> Vec<String> { vec![format!("options:{}|{}", self.id, self.kept)] }
}
impl Sheet for Options {
    fn name(&self) -> String { format!("{}: settings", self.d.name) }
    fn size(&self) -> [f32; 4] { let n = self.d.settings.as_array().map_or(0, |l| l.iter().map(|s| if s["about"].is_string() { 74 } else { 48 }).sum::<i32>()) as f32; [520.0, (n + 150.0).clamp(230.0, 680.0), 420.0, 230.0] }
    fn cursor(&self) -> u8 { u8::from(self.k.hand()) }
    fn tell(&mut self, k: &str, v: &str, _e: &Host) { change(&self.d.settings, &mut self.kept, &format!("{k}={v}")); }
    fn on(&mut self, v: Ev, _e: &Host) -> (bool, Vec<String>) {
        match v {
            Ev::Key(27, ..) => return (false, vec!["close".into()]), Ev::Wheel(_, _, by) => { self.scroll = (self.scroll + by).max(0.0); return (true, vec![]) }
            Ev::Down(x, y, _) => { self.held = self.k.at(x, y).filter(|c| c.starts_with("slide:")).map(str::to_string); if let Some(h) = self.held.clone() { slide(&self.d.settings, &mut self.kept, &h, x); self.k.on(v); return (true, self.send()) } }
            Ev::Drag(x, _) => if let Some(h) = self.held.clone() { let d = slide(&self.d.settings, &mut self.kept, &h, x); return (d, if d { self.send() } else { vec![] }) }, Ev::Up(..) => if self.held.take().is_some() { self.k.on(v); return (true, vec![]) }, _ => {}
        }
        let (d, c) = self.k.on(v); let l = match c { Some(c) if c == "reset" => { self.kept = json!({}); self.send() } Some(c) if c == "close" => vec![c], Some(c) if c.starts_with("opt:") => { change(&self.d.settings, &mut self.kept, &c); self.send() } Some(c) => vec![c], None => vec![] }; (d || matches!(v, Ev::Up(..)), l)
    }
    fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, e: &Host) {
        let mut k = std::mem::take(&mut self.k); k.page(c, w, h, e); k.say(c, &self.d.name.clone(), 19.0, Face::TextBold, k.ink, 24.0, 18.0, w - 48.0); let r = [0.0, 58.0, w, h - 58.0 - 60.0]; self.scroll = self.scroll.clamp(0.0, (self.tall - r[3]).max(0.0)); let mut y = 66.0 - self.scroll; let top = y;
        k.within(Some(r)); part(c, r, |c| rows(&mut k, c, &self.d.settings, &self.kept, 24.0, &mut y, w - 48.0)); k.within(None); self.tall = y - top + 8.0; k.bar(c, r, self.tall, self.scroll);
        k.pill(c, "Done", w - 24.0, h - 48.0, Pill::Main, "close"); k.link(c, "Back to how it was", 26.0, h - 42.0, "reset"); self.k = k
    }
}
