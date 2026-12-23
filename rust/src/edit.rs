//! A small text editor for code: typing, selecting, undo, and colors for the words.
use crate::gfx::*;

type At = (usize, usize); // row, column
#[derive(Default)]
pub struct Edit { rows: Vec<Vec<char>>, pub at: At, from: At, undo: Vec<(String, At)>, redo: Vec<(String, At)>, typing: bool, pub top: f32, pub left: f32, pub bad: usize, size: (f32, f32), /** counts every change */ pub turn: u32 }
pub const SIZE: f32 = 13.5; pub const ROW: f32 = 20.0; pub const GUTTER: f32 = 50.0;
const WORDS: [&str; 34] = ["function", "const", "let", "var", "return", "if", "else", "for", "of", "in", "while", "do", "switch", "case", "break", "continue", "default", "new", "typeof", "true", "false", "null", "undefined", "class", "try", "catch", "finally", "throw", "this", "instanceof", "delete", "void", "static", "async"];
const OURS: [&str; 34] = ["widget", "draw", "background", "gradient", "alpha", "text", "textWidth", "rect", "circle", "line", "shape", "ring", "bar", "icon", "weatherIcon", "tap", "button", "now", "format", "timeIn", "clock24", "system", "weather", "music", "playPause", "nextSong", "open", "load", "loadError", "store", "width", "height", "dark", "Math"];

fn wide() -> f32 { thread_local! { static W: std::cell::Cell<f32> = const { std::cell::Cell::new(0.0) }; } W.with(|w| { if w.get() == 0.0 { w.set(text_width("MMMMMMMMMMMMMMMMMMMM", SIZE, Face::Mono) / 20.0) } w.get() }) }

impl Edit {
    pub fn new(s: &str) -> Edit { let mut e = Edit::default(); e.fill(s); e }
    fn fill(&mut self, s: &str) { self.rows = s.replace('\r', "").replace('\t', "  ").split('\n').map(|l| l.chars().collect()).collect(); }
    pub fn text(&self) -> String { self.rows.iter().map(|r| r.iter().collect::<String>()).collect::<Vec<_>>().join("\n") }
    pub fn set(&mut self, s: &str) { *self = Edit { size: self.size, turn: self.turn + 1, ..Edit::new(s) } }
    pub fn changed(&self) -> bool { !self.undo.is_empty() }
    fn keep(&mut self, typing: bool) { if !(typing && self.typing) { self.undo.push((self.text(), self.at)); if self.undo.len() > 200 { self.undo.remove(0); } } self.redo.clear(); self.typing = typing; self.turn += 1 }
    fn span(&self) -> (At, At) { if self.at < self.from { (self.at, self.from) } else { (self.from, self.at) } }
    pub fn picked(&self) -> String { let (a, b) = self.span(); if a == b { return String::new() } if a.0 == b.0 { return self.rows[a.0][a.1..b.1].iter().collect() } let mut o: Vec<String> = vec![self.rows[a.0][a.1..].iter().collect()]; o.extend(self.rows[a.0 + 1..b.0].iter().map(|r| r.iter().collect())); o.push(self.rows[b.0][..b.1].iter().collect()); o.join("\n") }
    fn cut(&mut self) -> bool { let (a, b) = self.span(); if a == b { return false } let tail: Vec<char> = self.rows[b.0][b.1..].to_vec(); self.rows[a.0].truncate(a.1); self.rows[a.0].extend(tail); self.rows.drain(a.0 + 1..=b.0); self.at = a; self.from = a; true }
    fn put(&mut self, s: &str) {
        self.cut(); let (r, c) = self.at; let tail: Vec<char> = self.rows[r].split_off(c); let l: Vec<Vec<char>> = s.replace('\r', "").replace('\t', "  ").split('\n').map(|l| l.chars().collect()).collect(); let n = l.len();
        for (i, p) in l.into_iter().enumerate() { if i == 0 { self.rows[r].extend(p) } else { self.rows.insert(r + i, p) } }
        self.at = (r + n - 1, self.rows[r + n - 1].len()); self.rows[r + n - 1].extend(tail); self.from = self.at
    }
    pub fn paste(&mut self, s: &str) { if s.is_empty() || s.len() > 200_000 { return } self.keep(false); self.put(s); self.show() }
    /// Puts a line of code under the one you're on.
    pub fn snippet(&mut self, s: &str) {
        self.keep(false); let r = self.at.0; let deep: String = self.rows[r].iter().take_while(|c| **c == ' ').collect(); let blank = self.rows[r].iter().all(|c| *c == ' ');
        let t = s.lines().map(|l| format!("{deep}{l}")).collect::<Vec<_>>().join("\n"); if blank { self.at = (r, 0); self.from = (r, self.rows[r].len()); self.put(&t) } else { self.at = (r, self.rows[r].len()); self.from = self.at; self.put(&format!("\n{t}")) } self.show()
    }
    pub fn letter(&mut self, c: char) -> bool {
        if c.is_control() { return false }
        self.keep(c.is_alphanumeric());
        // a closing bracket on an empty line goes back one step
        let r = self.at.0; if matches!(c, '}' | ')' | ']') && self.at == self.from && self.at.1 >= 2 && self.rows[r][..self.at.1].iter().all(|x| *x == ' ') { self.from = (r, self.at.1 - 2) }
        self.put(&c.to_string()); self.show(); true
    }
    fn word(&self, (r, c): At, back: bool) -> At {
        let l = &self.rows[r]; let kind = |x: char| if x.is_alphanumeric() || x == '_' { 1 } else if x == ' ' { 0 } else { 2 };
        if back { if c == 0 { return if r > 0 { (r - 1, self.rows[r - 1].len()) } else { (0, 0) } } let mut i = c; while i > 0 && l[i - 1] == ' ' { i -= 1 } if i > 0 { let k = kind(l[i - 1]); while i > 0 && kind(l[i - 1]) == k { i -= 1 } } (r, i) }
        else { if c >= l.len() { return if r + 1 < self.rows.len() { (r + 1, 0) } else { (r, c) } } let mut i = c; let k = kind(l[i]); while i < l.len() && kind(l[i]) == k { i += 1 } while i < l.len() && l[i] == ' ' { i += 1 } (r, i) }
    }
    /// A key, as Windows numbers them. Gives back text to copy.
    pub fn key(&mut self, k: u32, ctrl: bool, shift: bool) -> (bool, Option<String>) {
        let (r, c) = self.at; let page = ((self.size.1 / ROW) as usize).max(2) - 1; let last = self.rows.len() - 1; let go = |s: &mut Self, to: At| { let to = (to.0.min(last), to.1); s.at = (to.0, to.1.min(s.rows[to.0].len())); if !shift { s.from = s.at } s.typing = false; s.show(); (true, None) };
        match k {
            37 => { if !shift && self.at != self.from { let a = self.span().0; return go(self, a) } let to = if ctrl { self.word(self.at, true) } else if c > 0 { (r, c - 1) } else if r > 0 { (r - 1, self.rows[r - 1].len()) } else { (0, 0) }; go(self, to) }
            39 => { if !shift && self.at != self.from { let b = self.span().1; return go(self, b) } let to = if ctrl { self.word(self.at, false) } else if c < self.rows[r].len() { (r, c + 1) } else if r < last { (r + 1, 0) } else { (r, c) }; go(self, to) }
            38 => go(self, if r == 0 { (0, 0) } else { (r - 1, c) }), 40 => go(self, if r == last { (r, usize::MAX) } else { (r + 1, c) }), 33 => go(self, (r.saturating_sub(page), c)), 34 => go(self, (r + page, c)),
            36 => { let first = self.rows[r].iter().take_while(|x| **x == ' ').count(); go(self, if ctrl { (0, 0) } else if c == first { (r, 0) } else { (r, first) }) } 35 => go(self, if ctrl { (last, usize::MAX) } else { (r, usize::MAX) }),
            8 | 46 => { self.keep(false); if !self.cut() { let to = if k == 8 { if ctrl { self.word(self.at, true) } else if c >= 2 && c % 2 == 0 && self.rows[r][..c].iter().all(|x| *x == ' ') { (r, c - 2) } else if c > 0 { (r, c - 1) } else if r > 0 { (r - 1, self.rows[r - 1].len()) } else { return (false, None) } } else if ctrl { self.word(self.at, false) } else if c < self.rows[r].len() { (r, c + 1) } else if r < last { (r + 1, 0) } else { return (false, None) }; self.from = to; self.cut(); } self.show(); (true, None) }
            13 => { self.keep(false); let l = &self.rows[r]; let mut deep = l.iter().take_while(|x| **x == ' ').count().min(c); let open = l[..c].iter().rev().find(|x| **x != ' ').is_some_and(|x| matches!(x, '{' | '(' | '[')); let shut = l[c..].iter().find(|x| **x != ' ').is_some_and(|x| matches!(x, '}' | ')' | ']')); if open { deep += 2 } self.put(&format!("\n{}", " ".repeat(deep))); if open && shut { let here = self.at; self.put(&format!("\n{}", " ".repeat(deep - 2))); self.at = here; self.from = here } self.show(); (true, None) }
            9 => { let (a, b) = self.span(); if a.0 == b.0 && !shift { self.keep(false); let n = 2 - self.at.1 % 2; self.put(&" ".repeat(n)) } else { self.keep(false); for i in a.0..=b.0 { if shift { let n = self.rows[i].iter().take(2).take_while(|x| **x == ' ').count(); self.rows[i].drain(..n); } else if !self.rows[i].is_empty() { self.rows[i].splice(0..0, [' ', ' ']); } } self.from = (a.0, 0); self.at = (b.0, self.rows[b.0].len()) } self.show(); (true, None) }
            65 if ctrl => { self.from = (0, 0); self.at = (last, self.rows[last].len()); (true, None) }
            67 | 88 if ctrl => { let mut t = self.picked(); if t.is_empty() { t = self.rows[r].iter().collect::<String>() + "\n"; if k == 88 { self.keep(false); if last > 0 { self.rows.remove(r); } else { self.rows[0].clear() } self.at = (r.min(self.rows.len() - 1), 0); self.from = self.at } } else if k == 88 { self.keep(false); self.cut(); } self.show(); (true, Some(t)) }
            90 if ctrl && !shift => { if let Some((t, at)) = self.undo.pop() { self.redo.push((self.text(), self.at)); self.fill(&t); self.at = at; self.from = at; self.typing = false; self.turn += 1; self.show() } (true, None) }
            89 | 90 if ctrl => { if let Some((t, at)) = self.redo.pop() { self.undo.push((self.text(), self.at)); self.fill(&t); self.at = (at.0.min(self.rows.len() - 1), 0); self.at.1 = at.1.min(self.rows[self.at.0].len()); self.from = self.at; self.typing = false; self.turn += 1; self.show() } (true, None) }
            191 if ctrl => { self.keep(false); let (a, b) = self.span(); let all = (a.0..=b.0).filter(|i| self.rows[*i].iter().any(|x| *x != ' ')).all(|i| self.rows[i].iter().collect::<String>().trim_start().starts_with("//")); for i in a.0..=b.0 { let n = self.rows[i].iter().take_while(|x| **x == ' ').count(); if all { let m = if self.rows[i].get(n + 2) == Some(&' ') { 3 } else { 2 }; if self.rows[i].len() >= n + 2 { let e = (n + m).min(self.rows[i].len()); self.rows[i].drain(n..e); } } else if n < self.rows[i].len() { self.rows[i].splice(n..n, ['/', '/', ' ']); } } self.from = (a.0, 0); self.at = (b.0, self.rows[b.0].len()); (true, None) }
            _ => (false, None),
        }
    }
    pub fn go(&mut self, line: usize) { self.at = (line.saturating_sub(1).min(self.rows.len() - 1), 0); self.from = self.at; self.show() }
    /// Scrolls so the caret can be seen.
    fn show(&mut self) {
        let (y, x) = (self.at.0 as f32 * ROW, self.at.1 as f32 * wide()); let (w, h) = (self.size.0 - GUTTER - 24.0, self.size.1 - 16.0); if h < ROW { return }
        if y < self.top { self.top = y } else if y + ROW > self.top + h { self.top = y + ROW - h } if x < self.left + 20.0 { self.left = (x - 40.0).max(0.0) } else if x > self.left + w { self.left = x - w + 40.0 }
    }
    pub fn wheel(&mut self, by: f32) { self.top = (self.top + by).clamp(0.0, (self.rows.len() as f32 * ROW - self.size.1 + 60.0).max(0.0)) }
    fn spot(&self, x: f32, y: f32) -> At { let r = (((y - 8.0 + self.top) / ROW).max(0.0) as usize).min(self.rows.len() - 1); (r, (((x - GUTTER + self.left) / wide() + 0.5).max(0.0) as usize).min(self.rows[r].len())) }
    pub fn press(&mut self, x: f32, y: f32, shift: bool) { self.at = self.spot(x, y); if !shift { self.from = self.at } self.typing = false }
    pub fn drag(&mut self, x: f32, y: f32) { self.at = self.spot(x, y); if y < 4.0 { self.wheel(-ROW) } else if y > self.size.1 - 4.0 { self.wheel(ROW) } }
    /// Double-click: the whole word.
    pub fn twice(&mut self, x: f32, y: f32) { let (r, c) = self.spot(x, y); let l = &self.rows[r]; let ok = |i: usize| l.get(i).is_some_and(|c| c.is_alphanumeric() || *c == '_'); let (mut a, mut b) = (c, c); while a > 0 && ok(a - 1) { a -= 1 } while ok(b) { b += 1 } self.from = (r, a); self.at = (r, b) }

    /// Draws it with its top left corner at 0,0 of the canvas, as big as the canvas says.
    pub fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, dark: bool, focus: bool) {
        self.size = (w, h); let cw = wide(); let p = |s: &str| hex(s).unwrap();
        let (back, side, ink, num) = if dark { (p("#1B1B1F"), p("#1F1F24"), p("#E6E6EA"), p("#6A6A74")) } else { (p("#FFFFFF"), p("#F7F7F9"), p("#1D1D22"), p("#A0A0AA")) };
        let (word, ours, string, digit, note) = if dark { (p("#FF7AB2"), p("#67B7DC"), p("#FF8170"), p("#D9C97C"), p("#7F8C98")) } else { (p("#AD3DA4"), p("#0B6296"), p("#C41A16"), p("#7A5B00"), p("#6A7683")) };
        c.rect(0.0, 0.0, w, h, 0.0, &back.into());
        let (a, b) = self.span(); let first = (self.top / ROW) as usize; let n = (h / ROW) as usize + 2;
        // is the first line on the screen inside a /* note */ or a `long text`?
        let mut state = 0u8; for r in &self.rows[..first.min(self.rows.len())] { state = pieces(r, state).1 }
        for i in first..(first + n).min(self.rows.len()) {
            let y = 8.0 + i as f32 * ROW - self.top; let r = &self.rows[i]; let x0 = GUTTER - self.left;
            if self.bad == i + 1 { c.rect(0.0, y, w, ROW, 0.0, &[255.0, 69.0, 58.0, 0.16].into()) } else if focus && a == b && self.at.0 == i { c.rect(GUTTER - 6.0, y, w, ROW, 0.0, &alpha(ink, 0.05).into()) }
            if a != b && i >= a.0 && i <= b.0 { let s = if i == a.0 { a.1 } else { 0 }; let e = if i == b.0 { b.1 } else { r.len() + 1 }; c.rect(x0 + s as f32 * cw, y, (e - s) as f32 * cw, ROW, 3.0, &if dark { [70.0, 110.0, 200.0, 0.5] } else { [150.0, 190.0, 255.0, 0.55] }.into()) }
            let (l, next) = pieces(r, state); state = next;
            for (s, e, k) in l { let t: String = r[s..e].iter().collect(); if t.trim().is_empty() { continue } let x = x0 + s as f32 * cw; if x > w || x0 + e as f32 * cw < 0.0 { continue } c.text(&t, x, y, 4000.0, ROW, Put::new(SIZE, Face::Mono).middle(), &match k { 1 => word, 2 => ours, 3 => string, 4 => digit, 5 => note, _ => ink }.into()) }
            if focus && self.at.0 == i { c.rect(x0 + self.at.1 as f32 * cw - 0.8, y + 1.5, 1.8, ROW - 3.0, 0.0, &p("#0A84FF").into()) }
        }
        c.rect(0.0, 0.0, GUTTER - 8.0, h, 0.0, &side.into());
        for i in first..(first + n).min(self.rows.len()) { let y = 8.0 + i as f32 * ROW - self.top; c.text(&(i + 1).to_string(), 0.0, y, GUTTER - 16.0, ROW, Put::new(11.5, Face::Mono).right().middle(), &if self.bad == i + 1 { p("#FF453A") } else { num }.into()) }
        let all = self.rows.len() as f32 * ROW + 60.0; if all > h { let t = (h * h / all).max(30.0); c.rect(w - 9.0, 3.0 + (h - 6.0 - t) * self.top / (all - h).max(1.0), 5.0, t, 2.5, &alpha(ink, 0.22).into()) }
    }
}
/// Cuts a line into pieces with a kind: 1 word of the language, 2 one of ours, 3 text, 4 number, 5 note. The state goes on to the next line.
fn pieces(r: &[char], mut state: u8) -> (Vec<(usize, usize, u8)>, u8) {
    let (mut l, mut i) = (vec![], 0); let n = r.len();
    while i < n {
        let s = i;
        if state == 1 { while i < n { if r[i] == '*' && r.get(i + 1) == Some(&'/') { i += 2; state = 0; break } i += 1 } l.push((s, i, 5)); continue }
        if state == 2 { while i < n { if r[i] == '\\' { i += 2; continue } if r[i] == '`' { i += 1; state = 0; break } i += 1 } i = i.min(n); l.push((s, i, 3)); continue }
        let c = r[i];
        if c == '/' && r.get(i + 1) == Some(&'/') { l.push((s, n, 5)); break }
        if c == '/' && r.get(i + 1) == Some(&'*') { state = 1; i += 2; l.push((s, i, 5)); continue }
        if c == '`' { state = 2; i += 1; l.push((s, i, 3)); continue }
        if c == '"' || c == '\'' { i += 1; while i < n && r[i] != c { if r[i] == '\\' { i += 1 } i += 1 } i = (i + 1).min(n); l.push((s, i, 3)); continue }
        if c.is_ascii_digit() { while i < n && (r[i].is_ascii_alphanumeric() || r[i] == '.') { i += 1 } l.push((s, i, 4)); continue }
        if c.is_alphabetic() || c == '_' || c == '$' { while i < n && (r[i].is_alphanumeric() || r[i] == '_' || r[i] == '$') { i += 1 } let w: String = r[s..i].iter().collect(); let dot = s > 0 && r[s - 1] == '.'; l.push((s, i, if WORDS.contains(&w.as_str()) { 1 } else if !dot && OURS.contains(&w.as_str()) { 2 } else { 0 })); continue }
        while i < n && !(r[i].is_alphanumeric() || matches!(r[i], '_' | '$' | '"' | '\'' | '`' | '/')) { i += 1 } if i == s { i += 1 } l.push((s, i, 0));
    }
    (l, state)
}
