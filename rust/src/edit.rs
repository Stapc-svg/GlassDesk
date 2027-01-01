//! A small text editor for code: typing, selecting, undo, and colors for the words.
use crate::gfx::*;

type At = (usize, usize); // row, column
const COLORS: [&str; 16] = ["red", "orange", "yellow", "green", "mint", "teal", "cyan", "blue", "accent", "indigo", "purple", "pink", "brown", "gray", "white", "black"];
fn p_dark() -> Rgba { hex("#2A2A30").unwrap() }
#[derive(Default)]
pub struct Edit { rows: Vec<Vec<char>>, pub at: At, from: At, undo: Vec<(String, At)>, redo: Vec<(String, At)>, typing: bool, pub top: f32, pub left: f32, pub bad: usize, size: (f32, f32), /** counts every change */ pub turn: u32,
    /** words to choose from while you type */ pub pop: Option<Pop>, /** what's being looked for */ pub find: String, /** a number you change by pulling it: its place, what it was, where you took it */ pulled: Option<((usize, usize, usize), f64, usize, f32)> }
/// The list under the word you're typing: (word, how it's used).
pub struct Pop { pub list: Vec<(String, String)>, pub i: usize, from: usize }
pub const SIZE: f32 = 13.5; pub const ROW: f32 = 20.0; pub const GUTTER: f32 = 50.0;
const WORDS: [&str; 34] = ["function", "const", "let", "var", "return", "if", "else", "for", "of", "in", "while", "do", "switch", "case", "break", "continue", "default", "new", "typeof", "true", "false", "null", "undefined", "class", "try", "catch", "finally", "throw", "this", "instanceof", "delete", "void", "static", "async"];
/// Names that aren't functions. The functions come from the help: see editor.rs.
const OURS: [&str; 5] = ["width", "height", "dark", "Math", "draw"];
/// Every function a widget can use, with how it's written.
fn known(w: &str) -> bool { OURS.contains(&w) || crate::editor::hints().iter().any(|h| h.0 == w) }

fn wide() -> f32 { thread_local! { static W: std::cell::Cell<f32> = const { std::cell::Cell::new(0.0) }; } W.with(|w| { if w.get() == 0.0 { w.set(text_width("MMMMMMMMMMMMMMMMMMMM", SIZE, Face::Mono) / 20.0) } w.get() }) }

impl Edit {
    pub fn new(s: &str) -> Edit { let mut e = Edit::default(); e.fill(s); e }
    fn fill(&mut self, s: &str) { self.rows = s.replace('\r', "").replace('\t', "  ").split('\n').map(|l| l.chars().collect()).collect(); }
    pub fn text(&self) -> String { self.rows.iter().map(|r| r.iter().collect::<String>()).collect::<Vec<_>>().join("\n") }
    #[cfg(test)]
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
        // what closes is there already: go over it
        let (r, x) = self.at; let next = self.rows[r].get(x).copied(); if self.at == self.from && next == Some(c) && matches!(c, ')' | ']' | '}' | '"' | '\'' | '`') { self.at.1 += 1; self.from = self.at; self.pop = None; return true }
        self.keep(c.is_alphanumeric()); let free = next.is_none_or(|n| n == ' ' || matches!(n, ')' | ']' | '}' | ',' | ';')); let shut = match c { '(' => ')', '[' => ']', '{' => '}', '"' | '\'' | '`' => c, _ => '\0' };
        if shut != '\0' && self.at != self.from { let t = self.picked(); self.put(&format!("{c}{t}{shut}")); self.at.1 -= 1; self.from = self.at; self.pop = None; self.show(); return true }
        let quote = matches!(c, '"' | '\'' | '`'); if shut != '\0' && free && self.at == self.from && !(quote && x > 0 && (self.rows[r][x - 1].is_alphanumeric() || self.rows[r][x - 1] == c)) && self.inside().is_none() { self.put(&format!("{c}{shut}")); self.at.1 -= 1; self.from = self.at; self.pop = None; self.show(); return true }
        // a closing bracket on an empty line goes back one step
        let r = self.at.0; if matches!(c, '}' | ')' | ']') && self.at == self.from && self.at.1 >= 2 && self.rows[r][..self.at.1].iter().all(|x| *x == ' ') { self.from = (r, self.at.1 - 2) }
        self.put(&c.to_string()); self.show(); self.suggest(); true
    }
    /// The kind of the piece the caret is in, when that's words or a note.
    fn inside(&self) -> Option<u8> { let mut state = 0; for r in &self.rows[..self.at.0] { state = pieces(r, state).1 } let c = self.at.1; pieces(&self.rows[self.at.0], state).0.into_iter().find(|p| c > p.0 && (c < p.1 || c == p.1 && p.2 == 5) && matches!(p.2, 3 | 5)).map(|p| p.2) }
    /// Looks for words that start like the one you're typing.
    fn suggest(&mut self) {
        self.pop = None; let (r, c) = self.at; let l = &self.rows[r]; let mut a = c; while a > 0 && (l[a - 1].is_alphanumeric() || l[a - 1] == '_') { a -= 1 } if c - a < 2 || l[a].is_ascii_digit() || a > 0 && l[a - 1] == '.' || self.inside().is_some() { return }
        let w: String = l[a..c].iter().collect(); let low = w.to_lowercase(); let mut list: Vec<(String, String)> = crate::editor::hints().iter().filter(|h| h.0.to_lowercase().starts_with(&low)).map(|h| (h.0.to_string(), h.1.to_string())).collect(); for o in OURS.iter().chain(WORDS.iter()) { if o.starts_with(&w) && o.len() > 3 { list.push((o.to_string(), String::new())) } }
        // and names from your own code
        let mut own: Vec<String> = vec![]; for (i, q) in self.rows.iter().enumerate() { for (s, e, k) in pieces(q, 0).0 { if k == 0 && e - s > 2 && !(i == r && s == a) { let t: String = q[s..e].iter().collect(); if t.starts_with(&w) && t.chars().all(|c| c.is_alphanumeric() || c == '_') && !own.contains(&t) && !list.iter().any(|l| l.0 == t) { own.push(t) } } } } list.extend(own.into_iter().take(6).map(|t| (t, String::new())));
        list.truncate(8); if list.is_empty() || list.len() == 1 && list[0].0 == w { return } self.pop = Some(Pop { list, i: 0, from: a })
    }
    /// Takes a word from the list. A function gets its brackets, with the caret between them.
    pub fn take(&mut self, i: usize) {
        let Some(p) = self.pop.take() else { return }; let Some((w, how)) = p.list.get(i) else { return }; self.keep(false); let (r, c) = self.at; self.from = (r, p.from); let call = !how.is_empty() && self.rows[r].get(c) != Some(&'('); self.put(&if call { format!("{w}()") } else { w.clone() }); if call { self.at.1 -= 1; self.from = self.at } self.show()
    }
    /// The function whose brackets the caret is in.
    pub fn calls(&self) -> Option<String> {
        let (r0, c0) = self.at; let mut deep = 0; for r in (r0.saturating_sub(12)..=r0).rev() { let l = &self.rows[r]; let end = if r == r0 { c0.min(l.len()) } else { l.len() }; for i in (0..end).rev() { match l[i] { ')' | ']' | '}' => deep += 1, '[' | '{' => deep = (deep - 1).max(0), '(' => { if deep > 0 { deep -= 1; continue } let mut a = i; while a > 0 && (l[a - 1].is_alphanumeric() || l[a - 1] == '_' || l[a - 1] == '.') { a -= 1 } if a == i { continue } let w: String = l[a..i].iter().collect(); if ["if", "for", "while", "switch", "function", "catch"].contains(&w.as_str()) { return None } return Some(w) } _ => {} } } } None
    }
    // ---------- looking for something ----------
    fn places(&self) -> Vec<(usize, usize)> { let f: Vec<char> = self.find.to_lowercase().chars().collect(); let n = f.len(); if n == 0 { return vec![] } let mut o = vec![]; for (r, l) in self.rows.iter().enumerate() { if l.len() < n { continue } let mut i = 0; while i + n <= l.len() { if l[i..i + n].iter().zip(&f).all(|(a, b)| a.to_lowercase().next() == Some(*b)) { o.push((r, i)); i += n } else { i += 1 } } } o }
    /// Goes to the next place, or the one before. Gives back which one it is, and how many there are.
    pub fn next(&mut self, back: bool, stay: bool) -> (usize, usize) {
        let l = self.places(); if l.is_empty() { return (0, 0) } let n = self.find.chars().count(); let at = if stay { self.span().0 } else if back { self.span().0 } else { self.span().1 };
        let i = if back { l.iter().rposition(|p| *p < at).unwrap_or(l.len() - 1) } else { l.iter().position(|p| *p >= at).unwrap_or(0) }; self.from = l[i]; self.at = (l[i].0, l[i].1 + n); self.show(); (i + 1, l.len())
    }
    /// Puts other words in all those places.
    pub fn replace(&mut self, with: &str) -> usize { let l = self.places(); if l.is_empty() { return 0 } self.keep(false); let n = self.find.chars().count(); let w: Vec<char> = with.chars().collect(); for (r, c) in l.iter().rev() { self.rows[*r].splice(*c..*c + n, w.iter().copied()); } self.at = (0, 0); self.from = self.at; l.len() }
    // ---------- numbers and colors you can pull ----------
    /// Ctrl and the mouse on a number: it's taken. On a color: the answer is that color.
    pub fn grab(&mut self, x: f32, y: f32) -> Option<String> {
        let (r, c) = self.spot(x, y); let mut state = 0; for q in &self.rows[..r] { state = pieces(q, state).1 } let l = &self.rows[r]; let (a, b, k) = pieces(l, state).0.into_iter().find(|p| c >= p.0 && c <= p.1 && matches!(p.2, 3 | 4))?; let t: String = l[a..b].iter().collect();
        if k == 3 { let t = t.trim_matches(['"', '\'', '`']); if hex(t).is_some() || COLORS.contains(&t) { self.from = (r, a + 1); self.at = (r, b - 1); return Some(t.into()) } return None }
        let minus = a > 0 && l[a - 1] == '-' && l[..a - 1].iter().rev().find(|c| **c != ' ').is_none_or(|c| matches!(c, '(' | ',' | '[' | '=' | ':' | '?')); let a = if minus || a > 0 && l[a - 1] == '.' { a - 1 } else { a }; let t: String = l[a..b].iter().collect(); let v: f64 = t.parse().ok()?; let dec = t.split_once('.').map_or(0, |d| d.1.len()); self.keep(false); self.pulled = Some(((r, a, b), v, dec, x)); self.from = (r, a); self.at = (r, b); None
    }
    pub fn pulls(&self) -> bool { self.pulled.is_some() }
    pub fn release(&mut self) { self.pulled = None }
    /// Pulls the number: to the right it gets bigger.
    pub fn pull(&mut self, x: f32) -> bool {
        let Some(((r, a, b), v, dec, x0)) = self.pulled else { return false }; let step = 0.1f64.powi(dec as i32) * if v.abs() >= 1000.0 && dec == 0 { 10.0 } else { 1.0 }; let n = v + ((x - x0) / 4.0).round() as f64 * step; let t = format!("{n:.dec$}"); let t = if t.trim_start_matches(['-', '0', '.']).is_empty() { t.trim_start_matches('-').to_string() } else { t }; let w: Vec<char> = t.chars().collect(); let len = w.len(); if self.rows[r][a..b] == w[..] { return false }
        self.rows[r].splice(a..b, w); self.pulled = Some(((r, a, a + len), v, dec, x0)); self.from = (r, a); self.at = (r, a + len); self.turn += 1; true
    }
    /// Another color in the place of the one that was taken.
    pub fn recolor(&mut self, s: &str) { self.keep(false); let a = self.span().0; self.put(s); self.from = a; self.show() }
    /// Moves every line to where it belongs.
    pub fn tidy(&mut self) {
        // for every open bracket: the line it's on. Several that open on one line only move the next one once
        self.keep(false); let (mut open, mut state): (Vec<usize>, u8) = (vec![], 0); let deep = |l: &[usize]| { let mut n = 0; for (i, a) in l.iter().enumerate() { if i == 0 || l[i - 1] != *a { n += 1 } } n };
        for (i, r) in self.rows.iter_mut().enumerate() {
            let (l, next) = pieces(r, state); let mut led = true; let mut here = open.clone();
            for (s, e, k) in &l { if matches!(k, 3 | 5) { led = false; continue } for c in &r[*s..*e] { match c { '(' | '[' | '{' => { open.push(i); led = false } ')' | ']' | '}' => { open.pop(); if led { here.pop(); } } ' ' => {} _ => led = false } } }
            if state == 0 { let own: Vec<char> = r.iter().copied().skip_while(|c| *c == ' ').collect(); let more = matches!(own.first(), Some('.' | '?' | ':')) || own.starts_with(&['&', '&']) || own.starts_with(&['|', '|']); let n = if own.is_empty() { 0 } else { (deep(&here) + usize::from(more)) * 2 }; *r = std::iter::repeat_n(' ', n).chain(own).collect() }
            state = next
        }
        // the caret stays on its line
        self.at.1 = self.at.1.min(self.rows[self.at.0].len()); self.from = self.at
    }
    fn word(&self, (r, c): At, back: bool) -> At {
        let l = &self.rows[r]; let kind = |x: char| if x.is_alphanumeric() || x == '_' { 1 } else if x == ' ' { 0 } else { 2 };
        if back { if c == 0 { return if r > 0 { (r - 1, self.rows[r - 1].len()) } else { (0, 0) } } let mut i = c; while i > 0 && l[i - 1] == ' ' { i -= 1 } if i > 0 { let k = kind(l[i - 1]); while i > 0 && kind(l[i - 1]) == k { i -= 1 } } (r, i) }
        else { if c >= l.len() { return if r + 1 < self.rows.len() { (r + 1, 0) } else { (r, c) } } let mut i = c; let k = kind(l[i]); while i < l.len() && kind(l[i]) == k { i += 1 } while i < l.len() && l[i] == ' ' { i += 1 } (r, i) }
    }
    /// A key, as Windows numbers them. Gives back text to copy.
    pub fn key(&mut self, k: u32, ctrl: bool, shift: bool) -> (bool, Option<String>) {
        if let Some(p) = &mut self.pop { let n = p.list.len(); match k { 40 => { p.i = (p.i + 1) % n; return (true, None) } 38 => { p.i = (p.i + n - 1) % n; return (true, None) } 27 => { self.pop = None; return (true, None) } 9 => { let i = p.i; self.take(i); return (true, None) }
            13 => { let i = p.i; let w: String = self.rows[self.at.0][p.from..self.at.1].iter().collect(); if p.list[i].0 != w { self.take(i); return (true, None) } self.pop = None } 16..=18 => return (false, None), _ => {} } }
        if !matches!(k, 16..=18) && !(k == 8 && !ctrl) { self.pop = None }
        let (r, c) = self.at; let page = ((self.size.1 / ROW) as usize).max(2) - 1; let last = self.rows.len() - 1; let go = |s: &mut Self, to: At| { let to = (to.0.min(last), to.1); s.at = (to.0, to.1.min(s.rows[to.0].len())); if !shift { s.from = s.at } s.typing = false; s.show(); (true, None) };
        match k {
            37 => { if !shift && self.at != self.from { let a = self.span().0; return go(self, a) } let to = if ctrl { self.word(self.at, true) } else if c > 0 { (r, c - 1) } else if r > 0 { (r - 1, self.rows[r - 1].len()) } else { (0, 0) }; go(self, to) }
            39 => { if !shift && self.at != self.from { let b = self.span().1; return go(self, b) } let to = if ctrl { self.word(self.at, false) } else if c < self.rows[r].len() { (r, c + 1) } else if r < last { (r + 1, 0) } else { (r, c) }; go(self, to) }
            38 => go(self, if r == 0 { (0, 0) } else { (r - 1, c) }), 40 => go(self, if r == last { (r, usize::MAX) } else { (r + 1, c) }), 33 => go(self, (r.saturating_sub(page), c)), 34 => go(self, (r + page, c)),
            36 => { let first = self.rows[r].iter().take_while(|x| **x == ' ').count(); go(self, if ctrl { (0, 0) } else if c == first { (r, 0) } else { (r, first) }) } 35 => go(self, if ctrl { (last, usize::MAX) } else { (r, usize::MAX) }),
            // an empty pair of brackets goes together
            8 if !ctrl && self.at == self.from && c > 0 && matches!((self.rows[r][c - 1], self.rows[r].get(c)), ('(', Some(')')) | ('[', Some(']')) | ('{', Some('}')) | ('"', Some('"')) | ('\'', Some('\'')) | ('`', Some('`'))) => { self.keep(false); self.from = (r, c - 1); self.at = (r, c + 1); self.cut(); self.show(); (true, None) }
            8 | 46 => { let small = k == 8 && !ctrl && self.pop.is_some(); self.keep(false); if !self.cut() { let to = if k == 8 { if ctrl { self.word(self.at, true) } else if c >= 2 && c % 2 == 0 && self.rows[r][..c].iter().all(|x| *x == ' ') { (r, c - 2) } else if c > 0 { (r, c - 1) } else if r > 0 { (r - 1, self.rows[r - 1].len()) } else { return (false, None) } } else if ctrl { self.word(self.at, false) } else if c < self.rows[r].len() { (r, c + 1) } else if r < last { (r + 1, 0) } else { return (false, None) }; self.from = to; self.cut(); } self.show(); if small { self.suggest() } (true, None) }
            13 => { self.keep(false); let l = &self.rows[r]; let mut deep = l.iter().take_while(|x| **x == ' ').count().min(c); let open = l[..c].iter().rev().find(|x| **x != ' ').is_some_and(|x| matches!(x, '{' | '(' | '[')); let shut = l[c..].iter().find(|x| **x != ' ').is_some_and(|x| matches!(x, '}' | ')' | ']')); if open { deep += 2 } self.put(&format!("\n{}", " ".repeat(deep))); if open && shut { let here = self.at; self.put(&format!("\n{}", " ".repeat(deep - 2))); self.at = here; self.from = here } self.show(); (true, None) }
            9 => { let (a, b) = self.span(); if a.0 == b.0 && !shift { self.keep(false); let n = 2 - self.at.1 % 2; self.put(&" ".repeat(n)) } else { self.keep(false); for i in a.0..=b.0 { if shift { let n = self.rows[i].iter().take(2).take_while(|x| **x == ' ').count(); self.rows[i].drain(..n); } else if !self.rows[i].is_empty() { self.rows[i].splice(0..0, [' ', ' ']); } } self.from = (a.0, 0); self.at = (b.0, self.rows[b.0].len()) } self.show(); (true, None) }
            // the same lines again, and lines that change places
            68 if ctrl => { self.keep(false); let (a, b) = self.span(); let l: Vec<Vec<char>> = self.rows[a.0..=b.0].to_vec(); let n = l.len(); for (i, q) in l.into_iter().enumerate() { self.rows.insert(b.0 + 1 + i, q) } self.at.0 += n; self.from.0 += n; self.show(); (true, None) }
            k if k & crate::sheet::ALT != 0 => { let (a, b) = self.span(); let up = k & 0xfff == 38; if up && a.0 == 0 || !up && b.0 == last { return (false, None) } self.keep(false); if up { let q = self.rows.remove(a.0 - 1); self.rows.insert(b.0, q); self.at.0 -= 1; self.from.0 -= 1 } else { let q = self.rows.remove(b.0 + 1); self.rows.insert(a.0, q); self.at.0 += 1; self.from.0 += 1 } self.show(); (true, None) }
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
    pub fn press(&mut self, x: f32, y: f32, shift: bool) { self.pop = None; self.at = self.spot(x, y); if !shift { self.from = self.at } self.typing = false }
    pub fn drag(&mut self, x: f32, y: f32) { self.at = self.spot(x, y); if y < 4.0 { self.wheel(-ROW) } else if y > self.size.1 - 4.0 { self.wheel(ROW) } }
    /// Double-click: the whole word.
    pub fn twice(&mut self, x: f32, y: f32) { let (r, c) = self.spot(x, y); let l = &self.rows[r]; let ok = |i: usize| l.get(i).is_some_and(|c| c.is_alphanumeric() || *c == '_'); let (mut a, mut b) = (c, c); while a > 0 && ok(a - 1) { a -= 1 } while ok(b) { b += 1 } self.from = (r, a); self.at = (r, b) }

    /// The brackets that belong together, when the caret is next to one.
    fn pair(&self) -> Vec<At> {
        let (r, c) = self.at; let l = &self.rows[r]; let is = |i: usize| l.get(i).is_some_and(|c| "()[]{}".contains(*c)); let i = if c > 0 && is(c - 1) { c - 1 } else if is(c) { c } else { return vec![] }; let q = l[i]; let fwd = "([{".contains(q); let mate = match q { '(' => ')', ')' => '(', '[' => ']', ']' => '[', '{' => '}', _ => '{' };
        let (mut n, mut y, mut x) = (0, r as isize, i as isize); for _ in 0..40_000 { let row = &self.rows[y as usize]; if x >= 0 && (x as usize) < row.len() { let k = row[x as usize]; if k == q { n += 1 } else if k == mate { n -= 1; if n == 0 { return vec![(r, i), (y as usize, x as usize)] } } } if fwd { x += 1; if x as usize >= row.len() { y += 1; x = 0; if y as usize >= self.rows.len() { break } } } else { x -= 1; if x < 0 { y -= 1; if y < 0 { break } x = self.rows[y as usize].len() as isize - 1 } } } vec![]
    }
    /// Where the list of words is. A click in it takes one: see `pop_at`.
    fn pop_box(&self) -> Option<[f32; 4]> { let p = self.pop.as_ref()?; let w = p.list.iter().map(|l| l.0.chars().count() + l.1.split_once('(').map_or(0, |h| h.1.chars().count())).max().unwrap_or(10) as f32 * 7.2 + 40.0; let w = w.clamp(150.0, (self.size.0 - GUTTER - 10.0).clamp(150.0, 520.0)); let h = p.list.len() as f32 * 23.0 + 8.0; let x = (GUTTER - self.left + p.from as f32 * wide() - 12.0).clamp(4.0, (self.size.0 - w - 12.0).max(4.0)); let y = 8.0 + (self.at.0 + 1) as f32 * ROW - self.top + 2.0; Some([x, if y + h > self.size.1 - 4.0 { y - h - ROW - 4.0 } else { y }, w, h]) }
    pub fn pop_at(&self, x: f32, y: f32) -> Option<usize> { let b = self.pop_box()?; (x >= b[0] && x < b[0] + b[2] && y >= b[1] && y < b[1] + b[3]).then(|| (((y - b[1] - 4.0) / 23.0).max(0.0) as usize).min(self.pop.as_ref().unwrap().list.len() - 1)) }
    /// Draws it with its top left corner at 0,0 of the canvas, as big as the canvas says.
    pub fn draw(&mut self, c: &mut Canvas, w: f32, h: f32, dark: bool, focus: bool) {
        self.size = (w, h); let cw = wide(); let p = |s: &str| hex(s).unwrap();
        let (back, side, ink, num) = if dark { (p("#1B1B1F"), p("#1F1F24"), p("#E6E6EA"), p("#6A6A74")) } else { (p("#FFFFFF"), p("#F7F7F9"), p("#1D1D22"), p("#A0A0AA")) };
        let (word, ours, string, digit, note) = if dark { (p("#FF7AB2"), p("#67B7DC"), p("#FF8170"), p("#D9C97C"), p("#7F8C98")) } else { (p("#AD3DA4"), p("#0B6296"), p("#C41A16"), p("#7A5B00"), p("#6A7683")) };
        c.rect(0.0, 0.0, w, h, 0.0, &back.into());
        let (a, b) = self.span(); let first = (self.top / ROW) as usize; let n = (h / ROW) as usize + 2;
        let found = self.places(); let pair = if focus { self.pair() } else { vec![] };
        // is the first line on the screen inside a /* note */ or a `long text`?
        let mut state = 0u8; for r in &self.rows[..first.min(self.rows.len())] { state = pieces(r, state).1 }
        for i in first..(first + n).min(self.rows.len()) {
            let y = 8.0 + i as f32 * ROW - self.top; let r = &self.rows[i]; let x0 = GUTTER - self.left;
            if self.bad == i + 1 { c.rect(0.0, y, w, ROW, 0.0, &[255.0, 69.0, 58.0, 0.16].into()) } else if focus && a == b && self.at.0 == i { c.rect(GUTTER - 6.0, y, w, ROW, 0.0, &alpha(ink, 0.05).into()) }
            if a != b && i >= a.0 && i <= b.0 { let s = if i == a.0 { a.1 } else { 0 }; let e = if i == b.0 { b.1 } else { r.len() + 1 }; c.rect(x0 + s as f32 * cw, y, (e - s) as f32 * cw, ROW, 3.0, &if dark { [70.0, 110.0, 200.0, 0.5] } else { [150.0, 190.0, 255.0, 0.55] }.into()) }
            if !self.find.is_empty() { let n = self.find.chars().count(); for (_, x) in found.iter().filter(|p| p.0 == i) { c.rect(x0 + *x as f32 * cw - 1.0, y + 1.0, n as f32 * cw + 2.0, ROW - 2.0, 3.0, &[255.0, 200.0, 40.0, 0.32].into()) } }
            for p in &pair { if p.0 == i { c.rect(x0 + p.1 as f32 * cw - 0.5, y + 1.5, cw + 1.0, ROW - 3.0, 3.0, &alpha(ink, 0.18).into()) } }
            let (l, next) = pieces(r, state); state = next;
            for (s, e, k) in l {
                // a color shows itself under its name
                if k == 3 { let t: String = r[s..e].iter().filter(|c| !matches!(c, '"' | '\'' | '`')).collect(); if let Some(q) = hex(&t).or_else(|| COLORS.contains(&t.as_str()).then(|| crate::code::sys(&t, dark))) { c.rect(x0 + (s + 1) as f32 * cw, y + ROW - 3.5, (e - s).saturating_sub(2) as f32 * cw, 3.0, 1.5, &q.into()) } } let t: String = r[s..e].iter().collect(); if t.trim().is_empty() { continue } let x = x0 + s as f32 * cw; if x > w || x0 + e as f32 * cw < 0.0 { continue } c.text(&t, x, y, 4000.0, ROW, Put::new(SIZE, Face::Mono).middle(), &match k { 1 => word, 2 => ours, 3 => string, 4 => digit, 5 => note, _ => ink }.into()) }
            if focus && self.at.0 == i { c.rect(x0 + self.at.1 as f32 * cw - 0.8, y + 1.5, 1.8, ROW - 3.0, 0.0, &p("#0A84FF").into()) }
        }
        c.rect(0.0, 0.0, GUTTER - 8.0, h, 0.0, &side.into());
        for i in first..(first + n).min(self.rows.len()) { let y = 8.0 + i as f32 * ROW - self.top; c.text(&(i + 1).to_string(), 0.0, y, GUTTER - 16.0, ROW, Put::new(11.5, Face::Mono).right().middle(), &if self.bad == i + 1 { p("#FF453A") } else { num }.into()) }
        if let Some(p) = self.pop.as_ref().filter(|_| focus) {
            let b = self.pop_box().unwrap(); c.shadow(b[0], b[1], b[2], b[3], 9.0, 12.0, 0.35); c.rect(b[0], b[1], b[2], b[3], 9.0, &if dark { p_dark() } else { WHITE }.into()); c.frame(b[0] + 0.5, b[1] + 0.5, b[2] - 1.0, b[3] - 1.0, 8.5, &alpha(ink, 0.16).into(), 1.0);
            for (i, (w, how)) in p.list.iter().enumerate() { let y = b[1] + 4.0 + i as f32 * 23.0; if i == p.i { c.rect(b[0] + 4.0, y, b[2] - 8.0, 23.0, 6.0, &[10.0, 132.0, 255.0, if dark { 0.42 } else { 0.2 }].into()) } c.text(w, b[0] + 12.0, y, 180.0, 23.0, Put::new(12.5, Face::Mono).middle(), &if how.is_empty() { ink } else { ours }.into()); if !how.is_empty() { let x = b[0] + 22.0 + w.chars().count() as f32 * 7.55; c.text(how.split_once('(').map_or(how.as_str(), |h| h.1).trim_end_matches(')'), x, y, b[0] + b[2] - 10.0 - x, 23.0, Put::new(11.5, Face::Mono).middle(), &alpha(ink, 0.5).into()) } }
        }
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
        if c.is_alphabetic() || c == '_' || c == '$' { while i < n && (r[i].is_alphanumeric() || r[i] == '_' || r[i] == '$') { i += 1 } let w: String = r[s..i].iter().collect(); let dot = s > 0 && r[s - 1] == '.'; l.push((s, i, if WORDS.contains(&w.as_str()) { 1 } else if !dot && known(&w) { 2 } else { 0 })); continue }
        while i < n && !(r[i].is_alphanumeric() || matches!(r[i], '_' | '$' | '"' | '\'' | '`' | '/')) { i += 1 } if i == s { i += 1 } l.push((s, i, 0));
    }
    (l, state)
}
