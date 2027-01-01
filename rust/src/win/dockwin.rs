//! The dock on Windows: its window, open apps, clicks and drags, and what opens above it.
use super::*;
use crate::{dock::{self, Dock, Edge, Item, Style}, shell::{self, AppWindow, Thumb}};
use std::sync::atomic::AtomicIsize;

pub(super) static POP: AtomicIsize = AtomicIsize::new(0); // the panel that's open above the dock stays in front
pub(super) struct Shown {
    pub hwnd: HWND, pub d: Dock, st: Style, s: f32, x: i32, y: i32, pub screen: RECT, tiles: HashMap<String, dock::Tile>, raw: HashMap<String, Option<Rc<Pixmap>>>, asked: HashSet<String>, said: String,
    going: bool, visible: bool, press: Option<(usize, (i32, i32), bool)>, still: Instant, out: Instant, ticks: u64, busy: u32, pub covered: bool, mode: String,
    peek: Option<Peek>, pop: Option<String>, /** pictures of an icon pack by name */ pack: HashMap<String, String>, /** the icon you hold over another one, and since when */ merge: Option<(usize, Instant)>, front: (isize, Instant), /** the glass with your windows in it, and whether one is behind the dock */ pub live: Option<Pixmap>, pub behind: bool, /** what was there when it was made, and when */ seen: (String, Instant), /** it looked the same the last time */ pub calm: bool, tucked: bool, /** the glass as long as the window, and the size the window had when it got its place */ strip: Option<glass::Strip>, fits: f32, /** a new picture of what's behind it came in */ pub shot: u32, /** icons that couldn't be loaded: when to try again, and how often that happened */ again: HashMap<String, (Instant, u32)>, /** the first files of every panel in the dock */ inside: HashMap<String, Vec<String>>,
}
/// Small pictures of windows, taken while they were open: what a minimized one shows in the dock. They stay in memory.
static SHOTS: Mutex<Vec<(isize, Option<Pixmap>)>> = Mutex::new(vec![]);
static SHOOTING: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);
fn shoot(h: isize) {
    if SHOOTING.swap(true, Ordering::Relaxed) { return }
    std::thread::spawn(move || { let p = os::window_picture(shell::hw(h), 256); { let mut l = SHOTS.lock().unwrap(); l.retain(|s| s.0 != h); if p.is_some() { l.push((h, p)) } let n = l.len(); if n > 24 { l.drain(..n - 24); } } SHOOTING.store(false, Ordering::Relaxed) });
}
impl Shown { /** where its window is */ pub(super) fn area(&self) -> RECT { let (w, h) = self.d.window(); RECT { left: self.x, top: self.y, right: self.x + (w * self.s).ceil().max(1.0) as i32, bottom: self.y + (h * self.s).ceil().max(1.0) as i32 } } }
struct Peek { hwnd: HWND, key: String, cards: Vec<(Thumb, isize, String)>, over: Option<(usize, bool)>, s: f32 }
fn note(home: &std::path::Path) -> PathBuf { home.join("taskbar.txt") }
impl App {
    /// How much room the dock takes at its edge: (left, right, bottom).
    pub(super) fn dock_room(&self) -> (i32, i32, i32) { let Some(k) = &self.dock else { return (0, 0, 0) }; let t = ((k.d.thick() + 2.0 * dock::MARGIN) * k.s) as i32; match k.d.edge { Edge::Bottom => (0, 0, t), Edge::Left => (t, 0, 0), Edge::Right => (0, t, 0) } }
}
/// The taskbar comes back when GlassDesk ends, whatever happens.
pub(super) fn give_back(home: &std::path::Path) { shell::taskbar("keep", &note(home)) }

impl App {
    pub(super) fn dock_items(&self) -> Vec<Item> {
        let l: Vec<Item> = self.cfg.all("dock.").iter().filter_map(|x| Item::read(&x.1)).collect();
        if l.is_empty() { first() } else { l }
    }
    pub(super) fn save_dock(&mut self) {
        let Some(k) = &self.dock else { return };
        let l: Vec<String> = k.d.items.iter().filter(|i| !i.gone && !matches!(i.kind, dock::Kind::Running | dock::Kind::Minimized)).map(|i| i.write()).collect();
        self.cfg.set_list("dock.", &l); self.touch()
    }
    /// Turns the dock on or off, or gives it its new look and place.
    pub(super) fn dock_apply(&mut self) {
        if !self.cfg.on("DockOn", false) {
            self.pop_close(); if let Some(k) = self.dock.take() { unsafe { shell::reserve(k.hwnd, 3, k.screen, 0); if let Some(p) = &k.peek { let _ = DestroyWindow(p.hwnd); } let _ = RevokeDragDrop(k.hwnd); let _ = DestroyWindow(k.hwnd); } }
            give_back(&self.home); unsafe { let _ = UnregisterHotKey(Some(self.main), 4); }
            return
        }
        if self.dock.is_none() {
            unsafe {
                let me = os::GetModuleHandle();
                RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskDock"), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() });
                RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(peek_proc), hInstance: me, lpszClassName: w!("GlassDeskPeek"), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() });
                let Ok(h) = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, w!("GlassDeskDock"), w!("GlassDesk Dock"), WS_POPUP, 0, 0, 10, 10, None, None, Some(me), None) else { return };
                let t: IDropTarget = DockDrop { ok: Default::default() }.into(); let _ = RegisterDragDrop(h, &t);
                let _ = RegisterHotKey(Some(self.main), 4, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x58);
                let (screen, _) = os::screen_at(0, 0); let now = Instant::now();
                self.dock = Some(Shown { hwnd: h, d: Dock::new(self.dock_items(), &self.cfg), st: Style::from(&self.cfg, self.dark), s: 1.0, x: 0, y: 0, screen, tiles: HashMap::new(), raw: HashMap::new(), asked: HashSet::new(), said: String::new(), going: false, visible: false, press: None, still: now, out: now, ticks: 0, busy: 0, covered: false, mode: String::new(), peek: None, pop: None, pack: HashMap::new(), merge: None, front: (0, now), live: None, behind: false, seen: (String::new(), now), calm: false, tucked: false, strip: None, fits: 0.0, shot: 0, again: HashMap::new(), inside: HashMap::new() });
            }
            if self.cfg.all("dock.").is_empty() { self.save_dock() }
        }
        let homes = self.pack_homes(); let k = self.dock.as_mut().unwrap();
        k.st = Style::from(&self.cfg, self.dark); k.d.style(&self.cfg); k.tiles.clear(); k.said.clear();
        k.mode = self.cfg.get("DockTaskbar").unwrap_or("hide").trim().to_string(); shell::taskbar(&k.mode, &note(&self.home));
        for i in &mut k.d.items { resolve(i) }
        let (which, own) = (self.cfg.text("DockIconPack"), self.cfg.text("DockIconFolder")); let dir = if which == "none" { String::new() } else if !which.is_empty() { homes.iter().map(|h| h.join(&which)).find(|d| d.is_dir()).map(|d| d.to_string_lossy().into_owned()).unwrap_or_default() } else { own }; k.pack.clear();
        if !dir.is_empty() { for p in extra::pack_files(std::path::Path::new(&dir), 3) { if let Some(n) = p.file_stem() { k.pack.entry(dock::squash(&n.to_string_lossy())).or_insert_with(|| p.to_string_lossy().into_owned()); } } }
        self.dock_inside(); self.dock_windows(); self.dock_place(); self.dock_wake();
    }
    /// What the panels in the dock show in their small picture: their first four files.
    pub(super) fn dock_inside(&mut self) {
        if !self.dock.as_ref().is_some_and(|k| k.d.items.iter().any(|i| i.kind == dock::Kind::Panel)) { return }
        let l: HashMap<String, Vec<String>> = fence::organize(&self.cfg, &self.desktops, true).into_iter().map(|g| (g.id, g.items.into_iter().take(4).map(|i| i.path).collect())).collect();
        let k = self.dock.as_mut().unwrap(); if k.inside != l { k.inside = l; for i in k.d.items.iter().filter(|i| i.kind == dock::Kind::Panel) { k.tiles.remove(&i.key()); } self.dock_tiles(); self.dock_wake() }
    }
    /// Finds its place on the screen. A dock that would be too long gets smaller icons.
    fn dock_place(&mut self) {
        let Some(k) = &mut self.dock else { return };
        let (screen, _) = os::screen_at(0, 0); k.screen = screen; k.s = os::scale_at(0, 0);
        let (sw, sh) = ((screen.right - screen.left) as f32 / k.s, (screen.bottom - screen.top) as f32 / k.s);
        let room = if k.d.flat() { sw } else { sh } - 24.0;
        k.d.size = self.cfg.num("DockIcon", 48.0).clamp(28.0, 96.0) as f32;
        while k.d.full() > room && k.d.size > 24.0 { k.d.size -= 1.0 } if k.fits != k.d.size { k.fits = k.d.size; k.tiles.clear() }
        let (ww, wh) = k.d.window(); let (pw, ph) = ((ww * k.s).ceil() as i32, (wh * k.s).ceil() as i32); let old = if k.d.flat() { k.x } else { k.y };
        (k.x, k.y) = match k.d.edge { Edge::Bottom => (screen.left + (screen.right - screen.left - pw) / 2, screen.bottom - ph), Edge::Left => (screen.left, screen.top + (screen.bottom - screen.top - ph) / 2), Edge::Right => (screen.right - pw, screen.top + (screen.bottom - screen.top - ph) / 2) };
        // the window moved under the mouse: the mouse stays where it is
        let by = (old - if k.d.flat() { k.x } else { k.y }) as f32 / k.s; if by != 0.0 { let flat = k.d.flat(); if let Some(m) = &mut k.d.mouse { if flat { m.0 += by } else { m.1 += by } } k.d.anchor += by; k.strip = None }
        let keep = self.cfg.get("DockShow").unwrap_or("smart").trim() == "always" && self.cfg.on("DockReserve", true);
        let thick = ((k.d.thick() + 2.0 * dock::MARGIN) * k.s) as i32;
        shell::reserve(k.hwnd, match k.d.edge { Edge::Bottom => 3, Edge::Left => 0, Edge::Right => 2 }, screen, if keep { thick } else { 0 });
        self.dock_tiles();
    }
    /// Asks for icons it doesn't have, and makes tiles of the ones it has.
    fn dock_tiles(&mut self) {
        let w = self.world(); let timer = self.timer();
        let Some(k) = &mut self.dock else { return };
        let px = (k.d.size * k.d.most * k.s).round() as u32; let ask = (px as f32 * 0.8) as i32; let (most, scale, size) = (k.d.most, k.s, k.d.size);
        let mut data = dock::data(&w, &w.cfg["net"]); data["timer"] = timer;
        let mut want: Vec<String> = vec![];
        let signs = format!("{}{}{}{}", chrono::Local::now().format("%d%H%M"), data, k.d.flat(), px); let new = signs != k.said; k.said = signs;
        for i in &k.d.items {
            let key = i.key(); let rest = (size * k.d.rest(i) * scale).round() as u32; let flat = k.d.flat(); let st = &k.st;
            if i.kind == dock::Kind::Widget { if new || !k.tiles.contains_key(&key) { k.tiles.insert(key, dock::Tile::make(rest, most, |px| dock::widget_tile(i, st, &data, px, flat))); } continue }
            if k.tiles.contains_key(&key) { continue }
            let pack = dock::from_pack(i, &k.pack);
            let needs: Vec<String> = match i.kind { dock::Kind::Start if i.picture.is_empty() => pack.into_iter().cloned().collect(), dock::Kind::Group => i.members.iter().map(|m| m.path.clone()).collect(), dock::Kind::Panel => k.inside.get(&i.path).cloned().unwrap_or_default(), dock::Kind::Trash if i.picture.is_empty() => vec![pack.cloned().unwrap_or(fence::RECYCLE.into())], dock::Kind::App | dock::Kind::Running if i.picture.is_empty() && pack.is_some() => vec![pack.unwrap().clone()], _ if !i.picture.is_empty() => vec![i.picture.clone()], _ => vec![i.path.clone()] };
            for n in &needs { if !k.raw.contains_key(n) { want.push(n.clone()) } }
            let got: Vec<Option<Rc<Pixmap>>> = needs.iter().map(|n| k.raw.get(n).cloned().flatten().or_else(|| (i.kind == dock::Kind::Panel).then(|| { let mut c = Canvas::new(64.0, 64.0, 1.5); fence::picture(&mut c, &fence::Item::new(n, !n.rsplit(['\\', '/']).next().unwrap_or("").contains('.')), 4.0, 4.0, 56.0, &Default::default()); Rc::new(c.px) }))).collect();
            let ready = needs.iter().all(|n| k.raw.contains_key(n));
            let one = got.first().and_then(|g| g.as_deref());
            if ready { let shots = SHOTS.lock().unwrap(); let t = dock::Tile::make(rest, most, |px| match i.kind { dock::Kind::Start if one.is_some() => dock::tile(one, &i.name, st, px), dock::Kind::App | dock::Kind::Running => dock::tile(one, &i.name, st, px), dock::Kind::Minimized => dock::small_tile(one, &i.name, st, px, i.path.parse::<isize>().ok().and_then(|h| shots.iter().find(|s| s.0 == h)).and_then(|s| s.1.as_ref())), _ => dock::special(i, st, px, &got) }); drop(shots); k.tiles.insert(key, t); }
        }
        for n in want { if k.asked.insert(n.clone()) { let _ = self.icon_tx.send((format!("dock:{n}"), ask.max(48))); } }
        // one that couldn't be loaded gets two more chances: a file in the cloud, a drive that wakes up
        let now = Instant::now(); let l: Vec<String> = k.again.iter().filter(|a| a.1.0 <= now && a.1.1 < 3).map(|a| a.0.clone()).collect(); for n in l { if let Some(a) = k.again.get_mut(&n) { a.0 = now + Duration::from_secs(3600) } let _ = self.icon_tx.send((format!("dock:{n}"), ask.max(48))); }
        k.tiles.retain(|n, _| !n.starts_with("small:") || k.d.items.iter().any(|i| i.key() == *n));
    }
    pub(super) fn dock_icon(&mut self, path: String, p: Option<Pixmap>) { if let Some(k) = &mut self.dock { if p.is_none() { let e = k.again.entry(path.clone()).or_insert((Instant::now(), 0)); e.1 += 1; e.0 = Instant::now() + Duration::from_secs(6 * e.1 as u64) } else if k.again.remove(&path).is_some() { k.tiles.clear() } k.raw.insert(path, p.map(Rc::new)); } self.dock_tiles(); self.dock_wake() }
    /// The Recycle Bin got full or empty.
    pub(super) fn dock_forget(&mut self, path: &str) { if let Some(k) = &mut self.dock { k.raw.remove(path); k.asked.remove(path); k.tiles.remove(path); } self.dock_tiles(); self.dock_wake() }
    fn timer(&self) -> Value { serde_json::json!({ "text": format!("{:.0}:00", self.cfg.num("FocusMinutes", 25.0)), "part": 1.0 }) }
    /// Starts moving pictures, until everything stands still.
    pub(super) fn dock_wake(&mut self) { if let Some(k) = &mut self.dock { if !k.going { k.going = true; frames::start(k.hwnd) } } }
    fn dock_frame(&mut self) {
        // an icon that was on its way out is gone: the window gets shorter around the same middle
        if let Some(k) = &mut self.dock { if std::mem::take(&mut k.d.left) { self.dock_place() } }
        let t0 = Instant::now(); let Some(mut k) = self.dock.take() else { return };
        let n = k.d.items.len(); let go = k.d.step(); if k.d.items.len() != n { k.press = match (k.press, k.d.press) { (Some(p), Some(i)) => Some((i, p.1, p.2)), _ => None } }
        let gone = k.d.away >= 1.0;
        if gone && k.visible { k.visible = false; unsafe { let _ = ShowWindow(k.hwnd, SW_HIDE); } }
        let see = k.behind && !gone;
        if !gone {
            let (ww, wh) = k.d.window(); let mut c = Canvas::new(ww, wh, k.s);
            let (b, _) = k.d.places(); let away = std::mem::replace(&mut k.d.away, 0.0); let at = k.d.places().0; k.d.away = away;
            let q = b.map(|v| (v * k.s).round()); let l = &k.st.base; let round = k.st.radius * k.s; let live = k.live.as_ref().filter(|_| see);
            // made from your windows when they're behind it, and from the wallpaper when they aren't. The middle of it is made once, and stays while the dock slides
            let g = if k.d.lite || l.solid { None } else if k.d.flat() && l.liquid() && (live.is_some() || self.wall.sharp.is_some()) {
                let y = (at[1] * k.s).round(); let all = (c.px.width() as f32, c.px.height() as f32); let r = [0.0, y, all.0, q[3]];
                let key = format!("{}|{}|{:?}|{}|{}|{:?}{}{:?}", k.x, k.y, r, live.is_some(), if live.is_some() { k.shot } else { self.wall_new }, l.ends, l.tint, l.glass);
                if k.strip.as_ref().is_none_or(|s| s.key != key) { k.strip = if let Some(t) = live { glass::Strip::over(t, all, r, l, k.s, key) } else { let (m, q) = Self::on_screen(RECT { left: k.x, top: k.y + y as i32, right: k.x + all.0 as i32, bottom: k.y + y as i32 + q[3] as i32 }); glass::Strip::wall(&self.wall, m, q, l, k.s, key) } }
                k.strip.as_ref().map(|t| t.cut(q[0] as i32, q[2] as u32, round, k.s, l))
            } else if let Some(t) = live { Some(glass::over(t, (c.px.width() as f32, c.px.height() as f32), q, l, round, k.s)) } else { let (x, y) = (k.x + q[0] as i32, k.y + q[1] as i32); let (m, q) = Self::on_screen(RECT { left: x, top: y, right: x + q[2] as i32, bottom: y + q[3] as i32 }); Some(self.wall.back(m, q, l, round, k.s, false)) };
            k.d.draw(&mut c, &k.st, g.as_ref(), &k.tiles);
            present(k.hwnd, &c.px, k.x, k.y);
            if !k.visible { k.visible = true; unsafe { let _ = SetWindowPos(k.hwnd, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); } }
        }
        frames::note(&self.home, t0, !go);
        if !go && !k.d.left { k.going = false; frames::stop(k.hwnd) } else { frames::done(k.hwnd) }
        self.dock = Some(k);
    }

    // ---------- open windows ----------
    fn dock_windows(&mut self) {
        let (running, small) = (self.cfg.on("DockRunning", true), self.cfg.on("DockMinimized", true));
        let Some(k) = &mut self.dock else { return };
        let l = shell::windows(); let front = shell::front(); let was = signature(&k.d.items);
        for i in &mut k.d.items { i.windows.clear(); i.front = false }
        for w in &l {
            let e = w.exe.to_lowercase(); if e.is_empty() { continue }
            let at = k.d.items.iter().position(|i| match i.kind { dock::Kind::App => !i.gone && same_app(&i.exe, &e), dock::Kind::Running => same_app(&i.exe, &e), dock::Kind::Group => i.members.iter().any(|m| same_app(&m.exe, &e)), _ => false });
            // a store app got an update: its program is somewhere else now
            if let Some(i) = at.and_then(|n| k.d.items.get_mut(n)).filter(|i| i.kind == dock::Kind::App && i.exe != e) { let key = i.key(); i.exe = e.clone(); if store_app(&i.path) { i.path = w.exe.clone() } k.tiles.remove(&key); }
            let n = match at { Some(n) => n, None if running => {
                let mut i = Item::new(dock::Kind::Running, &w.exe, &nice(w)); i.exe = e; i.shown = 0.02;
                let n = k.d.items.iter().rposition(|i| i.applike()).map_or(0, |n| n + 1); k.d.insert(n, i); if let Some(p) = k.press.as_mut().filter(|p| p.0 >= n) { p.0 += 1 } n
            } None => continue };
            k.d.items[n].gone = false; k.d.items[n].windows.push(w.h); if w.h == front { k.d.items[n].front = true }
        }
        for i in &mut k.d.items { if i.kind == dock::Kind::Running && i.windows.is_empty() { i.gone = true } }
        let min: Vec<&AppWindow> = if small { l.iter().filter(|w| w.small && !w.exe.is_empty()).collect() } else { vec![] };
        for i in &mut k.d.items { if i.kind == dock::Kind::Minimized { i.gone = !min.iter().any(|w| i.path == format!("{}", w.h)) } }
        for w in min {
            let id = format!("{}", w.h);
            if let Some(i) = k.d.items.iter_mut().find(|i| i.kind == dock::Kind::Minimized && i.path == id) { i.windows = vec![w.h]; continue }
            let mut i = Item::new(dock::Kind::Minimized, &id, &w.title); i.picture = w.exe.clone(); i.windows = vec![w.h]; i.shown = 0.02;
            let n = k.d.items.iter().position(|i| i.kind == dock::Kind::Trash).unwrap_or(k.d.items.len()); k.d.insert(n, i); if let Some(p) = k.press.as_mut().filter(|p| p.0 >= n) { p.0 += 1 }
        }
        for i in &mut k.d.items { if !i.windows.is_empty() && i.kind == dock::Kind::App { i.arrive() } }
        if signature(&k.d.items) != was { if let Some(h) = k.d.hover { if h >= k.d.items.len() { k.d.hover = None } } self.dock_place(); self.dock_wake() }
    }
    /// Ten times a second: should the dock be there, and should something open or close?
    pub(super) fn dock_tick(&mut self) {
        let mode = self.cfg.get("DockShow").unwrap_or("smart").trim().to_string();
        let (previews, lite) = (self.cfg.on("DockPreviews", true), self.cfg.on("DockLiteGames", true));
        let busy = self.cfg.on("DockLiteBusy", true) && self.stats.cpu * 100.0 >= self.cfg.num("DockLiteCpu", 30.0) && self.stats.memory() * 100.0 >= self.cfg.num("DockLiteRam", 50.0); let editing = self.shown.as_ref().is_some_and(|s| s.dock_page()); let delay = self.cfg.num("DockDelay", 450.0).clamp(0.0, 3000.0) as u128; let can = live::can(&self.cfg) && self.cfg.get("DockCapture").is_none_or(|c| c.trim() != "wallpaper") && self.dock.as_ref().is_none_or(|k| k.busy <= 14);
        let Some(k) = &mut self.dock else { return };
        k.ticks += 1;
        let (mx, my) = shell::cursor(); let sc = k.screen; let (ww, wh) = k.d.window(); let (px, py) = ((mx - k.x) as f32 / k.s, (my - k.y) as f32 / k.s);
        let on = px >= 0.0 && py >= 0.0 && px < ww && py < wh && k.d.solid(px, py) && k.d.away < 0.5;
        let edge = match k.d.edge { Edge::Bottom => my >= sc.bottom - 2 && mx >= sc.left && mx < sc.right, Edge::Left => mx <= sc.left + 1, Edge::Right => mx >= sc.right - 2 };
        let inside = |h: HWND| { let mut r = RECT::default(); unsafe { let _ = GetWindowRect(h, &mut r); } mx >= r.left && my >= r.top && mx < r.right && my < r.bottom };
        let pop = POP.load(Ordering::Relaxed);
        let over_pop = pop != 0 && inside(shell::hw(pop)) || k.peek.as_ref().is_some_and(|p| inside(p.hwnd));
        let dragging = !matches!(self.press, Press::None) || k.press.is_some();
        if on || over_pop || edge || dragging { k.out = Instant::now() }
        let mut glassy = false; let mut fresh = None;
        if k.ticks % 3 == 0 {
            let full = shell::full_screen();
            let bar = { let (b, _) = (k.d.thick() + dock::MARGIN, ()); let t = (b * k.s) as i32; match k.d.edge { Edge::Bottom => RECT { left: k.x + (60.0 * k.s) as i32, top: sc.bottom - t, right: k.x + ((ww - 60.0) * k.s) as i32, bottom: sc.bottom }, Edge::Left => RECT { left: sc.left, top: k.y, right: sc.left + t, bottom: k.y + (wh * k.s) as i32 }, Edge::Right => RECT { left: sc.right - t, top: k.y, right: sc.right, bottom: k.y + (wh * k.s) as i32 } } };
            let near = k.ticks > 6 && shell::windows().iter().any(|w| !w.small && { let r = shell::bounds(shell::hw(w.h)); r.left < bar.right && r.right > bar.left && r.top < bar.bottom - 2 && r.bottom > bar.top + 2 });
            k.covered = !editing && (full || match mode.as_str() { "always" => false, "auto" => true, _ => near }); if k.behind != (near && can) { k.behind = near && can; if !near { k.live = None; k.seen.0.clear() } glassy = true }
            // the glass gets a new picture when windows move, and now and then
            if k.behind && !k.d.lite && k.visible && !k.d.hide && !k.st.base.solid { let a = k.area(); let now = live::sign(a); let wait = if k.calm { 4000 } else { 1200 }; if now != k.seen.0 || k.seen.1.elapsed().as_millis() > wait { k.seen = (now, Instant::now()); fresh = Some(a) } }
            if full && !on { k.out -= Duration::from_secs(5) }
            k.busy = if busy { (k.busy + 1).min(20) } else { k.busy.saturating_sub(1) };
            k.d.lite = lite && (full || shell::game_in_front());
        }
        // Windows likes to show its taskbar again: when you minimize something, or with the Start menu
        if k.ticks % 2 == 0 { match k.mode.as_str() { "hide" => shell::taskbar_away(true), "autohide" if k.d.edge == Edge::Bottom => { let t = on || over_pop || edge || dragging; if t || k.tucked { shell::taskbar_away(t) } k.tucked = t } _ => {} } }
        let hide = k.covered && k.out.elapsed().as_millis() > delay;
        let mut wake = hide != k.d.hide || glassy; k.d.hide = hide;
        if self.over.as_ref().is_some_and(|o| o.fan()) && k.d.hover.is_some() { k.d.hover = None; k.d.mouse = None; wake = true }
        if !on && k.d.mouse.is_some() && k.press.is_none() { k.d.mouse = None; k.d.hover = None; wake = true }
        // the windows of the app under the mouse
        let hovered = k.d.hover.filter(|_| on && k.press.is_none()).and_then(|i| k.d.items.get(i)).filter(|i| matches!(i.kind, dock::Kind::App | dock::Kind::Running) && !i.windows.is_empty()).map(|i| (i.key(), i.windows.clone()));
        let open = k.peek.as_ref().map(|p| p.key.clone());
        let show = hovered.filter(|h| previews && pop == 0 && (open.is_some() && open.as_ref() != Some(&h.0) || open.is_none() && k.still.elapsed().as_millis() > 420));
        let shut = open.is_some() && show.is_none() && k.out.elapsed().as_millis() > 300;
        let away = pop != 0 && k.out.elapsed().as_millis() > 900 && !dragging;
        let list = k.ticks % 4 == 0; let data = k.ticks % 10 == 0;
        if let Some(a) = fresh { self.live_ask(live::DOCK, a); }
        if shut { self.peek_close() }
        if let Some((key, l)) = show { self.peek_open(&key, &l) }
        if away { self.pop_close() }
        if list { self.dock_windows() }
        // a new picture of the window in front, when you go to it and now and then while you use it
        if list && self.cfg.on("DockMinimized", true) { let f = shell::front(); if let Some(k) = &mut self.dock { if k.front.0 != f { k.front = (f, Instant::now() - Duration::from_secs(9)) } else if !k.d.lite && k.front.1.elapsed().as_secs() >= 10 && k.d.items.iter().any(|i| i.windows.contains(&f)) { k.front.1 = Instant::now(); shoot(f) } } }
        // an icon held over another one: they become a group
        if let Some(k) = &mut self.dock { if let Some((n, t)) = k.merge { if t.elapsed().as_millis() > 480 && k.d.drop != Some(n) { k.d.drop = Some(n); wake = true } } }
        if data { if let Some(k) = self.dock.as_ref().filter(|k| k.visible && !k.covered) { shell::keep_up(k.hwnd) } self.dock_tiles(); wake |= self.dock.as_ref().is_some_and(|k| k.visible) }
        if wake { self.dock_wake() }
    }

    // ---------- what opens above the dock ----------
    /// The middle of an icon on the screen, and the free edge of the dock there.
    fn anchor(&self, i: usize) -> Option<(i32, i32, Edge)> {
        let k = self.dock.as_ref()?; let (b, l) = k.d.places(); let r = l.get(i)?;
        let at = |x: f32, y: f32| (k.x + (x * k.s) as i32, k.y + (y * k.s) as i32);
        let (x, y) = match k.d.edge { Edge::Bottom => at(r[0] + r[2] / 2.0, b[1] - 10.0 - (k.d.most - 1.0) * k.d.size * 0.9), Edge::Left => at(b[0] + b[2] + 10.0, r[1] + r[3] / 2.0), Edge::Right => at(b[0] - 10.0, r[1] + r[3] / 2.0) };
        Some((x, y, k.d.edge))
    }
    fn beside(a: (i32, i32, Edge), w: i32, h: i32, sc: RECT) -> (i32, i32) {
        let (x, y) = match a.2 { Edge::Bottom => (a.0 - w / 2, a.1 - h), Edge::Left => (a.0, a.1 - h / 2), Edge::Right => (a.0 - w, a.1 - h / 2) };
        (x.clamp(sc.left + 8, (sc.right - w - 8).max(sc.left + 8)), y.clamp(sc.top + 8, (sc.bottom - h - 8).max(sc.top + 8)))
    }
    pub(super) fn pop_close(&mut self) {
        POP.store(0, Ordering::Relaxed); if let Some(k) = &mut self.dock { k.pop = None }
        if let Some(i) = self.by("pop") { let w = self.wins.remove(i); unsafe { let _ = RevokeDragDrop(w.hwnd); let _ = DestroyWindow(w.hwnd); } }
    }
    /// Opens a panel or a widget above an icon.
    fn pop_open(&mut self, i: usize, mut body: Body) {
        let key = self.dock.as_ref().map(|k| k.d.items[i].key()).unwrap_or_default();
        let same = self.dock.as_ref().is_some_and(|k| k.pop.as_ref() == Some(&key));
        self.peek_close(); self.pop_close(); if same { return }
        let Some(a) = self.anchor(i) else { return };
        let s = self.dock.as_ref().unwrap().s;
        if let Body::Fence(f) = &mut body { f.w = 372.0; f.rolled = false; f.h = f.natural(); f.clamp() }
        let left = matches!(body, Body::Fence(_)); let name = match &body { Body::Fence(f) => f.caption.clone(), Body::Widget(q) => q.d.name.clone() };
        let mut w = Win { hwnd: HWND::default(), id: "pop".into(), body, x: 0, y: 0, s, next: Instant::now(), hand: false, roll: false, go: Default::default() };
        let (ww, wh) = w.size(); (w.x, w.y) = Self::beside(a, (ww * s) as i32, (wh * s) as i32, self.dock.as_ref().unwrap().screen);
        unsafe {
            w.hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, w!("GlassDeskPanel"), PCWSTR(os::w(&name).as_ptr()), WS_POPUP, w.x, w.y, 10, 10, None, None, Some(os::GetModuleHandle()), None).unwrap_or_default();
            POP.store(w.hwnd.0 as isize, Ordering::Relaxed);
            if left { let t: IDropTarget = Drop { hwnd: w.hwnd, ok: Default::default() }.into(); let _ = RegisterDragDrop(w.hwnd, &t); }
        }
        let h = w.hwnd; self.wins.push(w); let n = self.wins.len() - 1;
        self.wants(); self.paint(n); unsafe { let _ = SetWindowPos(h, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); }
        if let Some(k) = &mut self.dock { k.pop = Some(key); k.out = Instant::now() }
    }
    fn body_of(&self, i: &Item) -> Option<Body> {
        let files = |id: &str, name: &str, kind: Kind, items: Vec<fence::Item>| { let mut g = fence::Group { id: id.into(), caption: name.into(), kind, items }; fence::sort(&mut g.items, self.cfg.get(&format!("sort.{id}")).unwrap_or("name").trim()); Some(Body::Fence(Fence::new(g, &self.cfg))) };
        match i.kind {
            dock::Kind::Folder => { let id = format!("folder.{}", fence::hash(&i.path)); let mut l = fence::list(std::path::Path::new(&i.path)); if self.cfg.get(&format!("sort.{id}")).is_none() { l.sort_by(|a, b| b.modified.cmp(&a.modified)); l.truncate(60); let g = fence::Group { id, caption: i.name.clone(), kind: Kind::Folder(i.path.clone()), items: l }; return Some(Body::Fence(Fence::new(g, &self.cfg))) } files(&id, &i.name, Kind::Folder(i.path.clone()), l) }
            dock::Kind::Panel => { let g = fence::organize(&self.cfg, &self.desktops, true).into_iter().find(|g| g.id == i.path)?; Some(Body::Fence(Fence::new(g, &self.cfg))) }
            dock::Kind::Group => { let l = i.members.iter().map(|m| { let mut q = fence::Item::new(&m.path, false); q.name = m.name.clone(); q }).collect(); files("dockgroup", if i.name.is_empty() { "Group" } else { &i.name }, Kind::Folder(String::new()), l) }
            dock::Kind::Widget => { let w = self.fresh(dock::opens(&i.path))?; Some(Body::Widget(Box::new(w))) }
            _ => None,
        }
    }

    // ---------- previews ----------
    fn peek_close(&mut self) { if let Some(p) = self.dock.as_mut().and_then(|k| k.peek.take()) { drop(p.cards); unsafe { let _ = DestroyWindow(p.hwnd); } } }
    fn peek_open(&mut self, key: &str, l: &[isize]) {
        self.peek_close();
        let Some(i) = self.dock.as_ref().and_then(|k| k.d.items.iter().position(|i| i.key() == key)) else { return };
        let Some(a) = self.anchor(i) else { return }; let k = self.dock.as_ref().unwrap(); let s = k.s;
        let n = l.len().min(6); let (cw, ch) = (212.0, 158.0);
        let (w, h) = (((cw * n as f32 + 12.0) * s) as i32, ((ch + 12.0) * s) as i32);
        let (x, y) = Self::beside((a.0, a.1 - (26.0 * s) as i32 * i32::from(a.2 == Edge::Bottom), a.2), w, h, k.screen);
        unsafe {
            let Ok(hw) = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, w!("GlassDeskPeek"), w!("Open windows"), WS_POPUP, x, y, w, h, None, None, Some(os::GetModuleHandle()), None) else { return };
            shell::round(hw);
            let z = |v: f32| (v * s) as i32;
            let cards: Vec<_> = l.iter().take(n).enumerate().filter_map(|(q, id)| { let t = Thumb::new(hw, *id)?; let x0 = 6.0 + cw * q as f32; t.place(RECT { left: z(x0 + 8.0), top: z(40.0), right: z(x0 + cw - 8.0), bottom: z(ch) }, 255); Some((t, *id, shell::title(shell::hw(*id)))) }).collect();
            if cards.is_empty() { let _ = DestroyWindow(hw); return }
            let _ = SetWindowPos(hw, Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            self.dock.as_mut().unwrap().peek = Some(Peek { hwnd: hw, key: key.into(), cards, over: None, s });
        }
    }
    /// Is a desktop panel being let go over the dock? Then it lives there from now on.
    pub(super) fn dock_takes(&mut self, id: &str) -> bool {
        let (mx, my) = shell::cursor(); let Some(k) = &self.dock else { return false };
        let (px, py) = ((mx - k.x) as f32 / k.s, (my - k.y) as f32 / k.s); if k.d.away > 0.5 || !k.d.solid(px, py) || self.cfg.on("DockLocked", false) { return false }
        let Some(i) = self.by(id) else { return false };
        let item = match &self.wins[i].body { Body::Fence(f) => match &f.kind { Kind::Folder(p) => Item::new(dock::Kind::Folder, p, &f.caption), _ => Item::new(dock::Kind::Panel, id, &f.caption) }, Body::Widget(_) => match dock::WIDGETS.iter().find(|w| dock::opens(w.0) == id) { Some(w) => Item::new(dock::Kind::Widget, w.0, w.1), None => return false } };
        let panel = item.kind == dock::Kind::Panel; let widget = item.kind == dock::Kind::Widget;
        self.dock_add(item, Some((px, py))); if panel { self.cfg.set(&format!("dockfence.{id}"), "1") }
        if widget { self.show_widget(id, false) } else if !panel { self.drop_panel(id) } else { self.sync() }
        true
    }
    pub(super) fn dock_add(&mut self, mut i: Item, at: Option<(f32, f32)>) {
        resolve(&mut i); let Some(k) = &mut self.dock else { return }; { let key = i.key(); k.d.items.retain(|q| !q.gone || q.key() != key) }
        let mut n = at.map_or_else(|| k.d.items.iter().rposition(|q| q.applike() == i.applike()).map_or(k.d.items.len(), |n| n + 1), |p| k.d.slot(p.0, p.1));
        if k.d.items.iter().any(|q| q.key() == i.key() && !matches!(q.kind, dock::Kind::Running)) { return }
        if let Some(o) = k.d.items.iter().position(|q| q.kind == dock::Kind::Running && q.exe == i.exe && !i.exe.is_empty()) { k.d.items.remove(o); if o < n { n -= 1 } }
        i.shown = 0.02; let n = n.min(k.d.items.len()); k.d.items.insert(n, i); k.d.hover = None;
        self.save_dock(); self.dock_windows(); self.dock_place(); self.dock_wake()
    }
    /// Puts one app into a group with another.
    fn dock_group(&mut self, from: usize, to: usize) {
        let Some(k) = &mut self.dock else { return }; if from >= k.d.items.len() || to >= k.d.items.len() { return }
        let clean = |i: &Item| { let mut q = Item::new(dock::Kind::App, &i.path, &i.name); q.exe = i.exe.clone(); q }; let it = clean(&k.d.items[from]); let at = &mut k.d.items[to];
        if at.kind == dock::Kind::Group { if !at.members.iter().any(|m| m.path == it.path) { at.members.push(it) } } else { let mut g = Item::new(dock::Kind::Group, "", "Group"); g.members = vec![clean(at), it]; g.line = at.line; *at = g }
        k.d.items.remove(from); k.d.hover = None; self.save_dock(); self.dock_windows(); self.dock_place(); self.dock_wake()
    }
    /// The files of a folder or a panel, for the fan: newest first.
    fn fan(&mut self, n: usize) -> Option<(Box<dyn crate::views::View>, (i32, i32, Edge), RECT)> {
        if self.cfg.get("DockStackView").unwrap_or("fan").trim() == "grid" { return None } let i = self.dock.as_ref()?.d.items.get(n)?.clone();
        let (mut l, folder) = match i.kind { dock::Kind::Folder => (fence::list(std::path::Path::new(&i.path)), Some(i.path.clone())), dock::Kind::Panel => (fence::organize(&self.cfg, &self.desktops, true).into_iter().find(|g| g.id == i.path)?.items, None), _ => return None };
        if i.kind == dock::Kind::Folder { l.sort_by(|a, b| b.modified.cmp(&a.modified)) } if l.is_empty() && folder.is_none() { return None }
        // a full panel is easier to use as a panel
        let a = self.anchor(n)?; let k = self.dock.as_ref()?; let sc = k.screen; let room = match a.2 { Edge::Bottom => a.1 - sc.top - (60.0 * k.s) as i32, _ => sc.bottom - sc.top - (80.0 * k.s) as i32 }; let most = ((room as f32 / k.s - 14.0) / 58.0) as usize; let most = most.clamp(2, 11); if folder.is_none() && l.len() > most { return None }
        let side = match a.2 { Edge::Bottom => 0, Edge::Left => 1, Edge::Right => -1 }; let l = l.into_iter().map(|q| (q.name.clone(), q.path.clone())).collect(); Some((Box::new(crate::views::Fan::new(l, folder, most - 1, side, !os::animations())), a, sc))
    }
    fn dock_remove(&mut self, n: usize) {
        let Some(k) = &mut self.dock else { return }; if n >= k.d.items.len() { return }
        k.d.items[n].gone = true; let i = k.d.items[n].clone(); k.d.hover = None; k.d.press = None;
        if i.kind == dock::Kind::Panel { self.cfg.remove(&format!("dockfence.{}", i.path)); self.sync() }
        self.save_dock(); self.dock_windows(); self.dock_place(); self.dock_wake()
    }
    /// The dock for another moment: Work, Games …
    fn dock_switch(&mut self, to: &str) {
        let now = self.cfg.get("DockEnv").unwrap_or("Main").to_string(); if now == to { return }
        let mut all: Vec<(String, String)> = self.cfg.all("dockenv.").into_iter().filter_map(|(k, v)| Some((code::unescape(k.split_once('.')?.1), v))).collect();
        let next: Vec<String> = all.iter().filter(|e| e.0 == to && !e.1.is_empty()).map(|e| code::escape(&dock::plain(&e.1))).collect();
        all.retain(|e| e.0 != to && e.0 != now);
        let mine: Vec<String> = self.cfg.all("dock.").into_iter().map(|x| x.1).collect(); if mine.is_empty() { all.push((now.clone(), String::new())) } for m in mine { all.push((now.clone(), code::escape(&dock::plain(&m)))) }
        for (k, _) in self.cfg.all("dockenv.") { self.cfg.remove(&format!("dockenv.{k}")) }
        for (n, (e, v)) in all.iter().enumerate() { self.cfg.set(&format!("dockenv.{n}.{}", code::escape(e)), v) }
        self.cfg.set("DockEnv", to); self.cfg.set_list("dock.", &next);
        if let Some(k) = &mut self.dock { k.d.items = vec![] } let l = self.dock_items(); if let Some(k) = &mut self.dock { k.d.items = l; for i in &mut k.d.items { i.shown = 0.02 } }
        self.dock_apply(); self.save_dock()
    }
    /// Ctrl + Alt + X: the dock goes, the taskbar and everything else comes back.
    pub(super) fn rescue(&mut self) {
        self.cfg.set_on("DockOn", false); for (k, _) in self.cfg.all("dockfence.") { self.cfg.remove(&format!("dockfence.{k}")) }
        self.dock_apply(); self.bar_apply(); if self.hidden { self.hide(false) } self.sync(); self.balloon("GlassDesk", "The dock is off, and your taskbar is back.")
    }
}
fn signature(l: &[Item]) -> String { l.iter().map(|i| format!("{}{}{}{};", i.key(), i.windows.len(), i.front, i.gone)).collect() }
/// Programs of the Microsoft Store live in a folder with their version in its name.
fn store_app(p: &str) -> bool { p.to_lowercase().contains("\\windowsapps\\") }
/// Are these the same program? For store apps, another version is the same one.
fn same_app(a: &str, b: &str) -> bool {
    if a == b { return !a.is_empty() } if !store_app(a) || !store_app(b) { return false }
    let cut = |p: &str| -> Option<(String, String, String)> { let r = p.to_lowercase(); let r = r.split_once("\\windowsapps\\")?.1.to_string(); let (d, f) = r.split_once('\\')?; Some((d.split('_').next()?.into(), d.rsplit('_').next()?.into(), f.into())) }; cut(a).is_some() && cut(a) == cut(b)
}
fn nice(w: &AppWindow) -> String {
    if w.exe.starts_with("shell:") { return w.title.rsplit(" - ").next().unwrap_or(&w.title).to_string() }
    os::file_title(&w.exe).unwrap_or_else(|| { let b = w.exe.rsplit('\\').next().unwrap_or("").trim_end_matches(".exe").to_string(); let mut c = b.chars(); c.next().map(|f| f.to_uppercase().collect::<String>() + c.as_str()).unwrap_or(b) })
}
/// Which program an item stands for.
fn resolve(i: &mut Item) {
    for m in &mut i.members { resolve(m) }
    if i.kind != dock::Kind::App || !i.exe.is_empty() { return }
    if store_app(&i.path) { if let Some(p) = shell::store_now(&i.path) { i.path = p } }
    let p = i.path.to_lowercase();
    i.exe = if p.ends_with(".lnk") { shell::link(&i.path).map(|l| l.0.to_lowercase()).unwrap_or_default() } else { p };
    if i.exe.is_empty() && i.name == "File Explorer" { i.exe = os::folder(&FOLDERID_Windows).map(|w| w.join("explorer.exe").to_string_lossy().to_lowercase()).unwrap_or_default() }
}
/// The apps you pinned to the Windows taskbar, the first one first.
fn pins() -> Vec<String> {
    let d = os::folder(&FOLDERID_RoamingAppData).unwrap_or_default().join("Microsoft\\Internet Explorer\\Quick Launch\\User Pinned\\TaskBar");
    let mut p: Vec<(SystemTime, PathBuf)> = fs::read_dir(d).map(|d| d.flatten().filter(|f| f.path().extension().is_some_and(|e| e == "lnk")).map(|f| (f.metadata().and_then(|m| m.created()).unwrap_or(SystemTime::UNIX_EPOCH), f.path())).collect()).unwrap_or_default();
    p.sort(); p.into_iter().map(|f| f.1.to_string_lossy().into_owned()).collect()
}
/// The first dock: Start, File Explorer, your taskbar's apps, two widgets, Downloads and the Recycle Bin.
fn first() -> Vec<Item> {
    let mut l = vec![Item::new(dock::Kind::Start, "", "Start")];
    let win = os::folder(&FOLDERID_Windows).unwrap_or_default(); l.push(Item::app(&win.join("explorer.exe").to_string_lossy()));
    for f in pins() { let i = Item::app(&f); if i.name != "File Explorer" { l.push(i) } }
    if l.len() < 4 { for r in [&FOLDERID_CommonPrograms, &FOLDERID_Programs] { let Some(d) = os::folder(r) else { continue }; for n in ["Google Chrome", "Microsoft Edge", "Firefox", "Brave", "Spotify", "Steam", "Visual Studio Code"] { let f = d.join(format!("{n}.lnk")); if f.exists() && l.len() < 9 && !l.iter().any(|i| i.name == n) { l.push(Item::app(&f.to_string_lossy())) } } } }
    for w in ["clock", "weather"] { l.push(Item::new(dock::Kind::Widget, w, dock::WIDGETS.iter().find(|x| x.0 == w).unwrap().1)) }
    if let Some(d) = os::folder(&FOLDERID_Downloads) { l.push(Item::new(dock::Kind::Folder, &d.to_string_lossy(), "Downloads")) }
    l.push(Item::new(dock::Kind::Trash, "", "Recycle Bin")); l
}

/// A click on an icon.
fn click(n: usize, new: bool) {
    let Some(Some(i)) = app(|a| a.dock.as_ref().and_then(|k| k.d.items.get(n).cloned())) else { return };
    let run = || { if shell::start(&i.path, &[]) { app(|a| { if let Some(k) = &mut a.dock { if let Some(q) = k.d.items.get_mut(n) { q.bounce = Some(Instant::now()); q.land = None } } a.dock_wake() }); } else if let Some(m) = app(|a| a.owner()) { os::message(m, &i.name, "Windows can't open this. The app may be gone; you can take it out of the dock.") } };
    match i.kind {
        dock::Kind::Start => if app(|a| a.cfg.on("LaunchpadOn", true)) == Some(true) { over::launchpad() } else { *side::LET.lock().unwrap() = Some(Instant::now()); shell::start_menu() },
        dock::Kind::App | dock::Kind::Running => { app(|a| a.peek_close()); if i.windows.is_empty() || new { run() } else if !i.front { shell::activate(i.windows[0]) } else if i.windows.len() == 1 { shell::minimize(i.windows[0]) } else { shell::activate(*i.windows.last().unwrap()) } }
        dock::Kind::Minimized => shell::activate(i.windows.first().copied().unwrap_or(0)),
        dock::Kind::Trash => os::open("shell:RecycleBinFolder"),
        dock::Kind::Folder | dock::Kind::Panel if app(|a| { a.peek_close(); a.fan(n) }).flatten().map(|(v, at, sc)| over::open_at(v, |w, h, s| match at.2 { Edge::Bottom => ((at.0 - w + (112.0 * s) as i32).clamp(sc.left, (sc.right - w).max(sc.left)), at.1 - h + (6.0 * s) as i32), Edge::Left => (at.0, (at.1 - h / 2).clamp(sc.top + 8, (sc.bottom - h - 8).max(sc.top + 8))), Edge::Right => (at.0 - w, (at.1 - h / 2).clamp(sc.top + 8, (sc.bottom - h - 8).max(sc.top + 8))) })).is_some() => {}
        _ => { app(|a| if let Some(b) = a.body_of(&i) { a.pop_open(n, b) }); }
    }
    app(|a| a.dock_windows());
}
/// Everything that can go into the dock. What is there once and is there already has a check mark.
pub(super) fn add_menu() -> os::Menu {
    let (there, panels) = app(|a| { let l: Vec<(dock::Kind, String)> = a.dock.as_ref().map(|k| k.d.items.iter().filter(|i| !i.gone).map(|i| (i.kind, i.path.clone())).collect()).unwrap_or_default(); (l, fence::organize(&a.cfg, &a.desktops, true).into_iter().map(|g| (g.id, g.caption)).collect::<Vec<_>>()) }).unwrap_or_default();
    let has = |k: dock::Kind, p: &str| there.iter().any(|t| t.0 == k && (p.is_empty() || t.1 == p)); let mut m = os::Menu::new();
    m.add("App…", "addapp", false).add("Folder…", "addfolder", false); let mut s = os::Menu::new(); for (id, n) in &panels { s.add(n, &format!("addpanel:{id}"), has(dock::Kind::Panel, id)); } m.sub("Panel", s);
    let mut s = os::Menu::new(); for w in dock::WIDGETS { s.add(w.1, &format!("addwidget:{}", w.0), has(dock::Kind::Widget, w.0)); } m.sub("Widget", s);
    m.line().add("Your taskbar's apps", "addpins", false).add("Downloads", "adddown", false); if !has(dock::Kind::Start, "") { m.add("Start button", "addstart", false); } if !has(dock::Kind::Trash, "") { m.add("Recycle Bin", "addtrash", false); } m
}
pub(super) fn add_do(main: HWND, c: &str, v: &str) -> bool {
    // a second click on one that's there takes it out
    let out = |k: dock::Kind| app(|a| { let n = a.dock.as_ref().and_then(|d| d.d.items.iter().position(|i| !i.gone && i.kind == k && i.path == v)); if let Some(n) = n { a.dock_remove(n) } n.is_some() }) == Some(true);
    match c {
        "addapp" => if let Some(p) = os::pick(main, "Apps and shortcuts\0*.exe;*.lnk;*.url\0") { app(|a| a.dock_add(Item::app(&p), None)); },
        "addfolder" => if let Some(p) = os::pick_folder(main) { let name = p.rsplit('\\').next().unwrap_or(&p).to_string(); app(|a| a.dock_add(Item::new(dock::Kind::Folder, &p, &name), None)); },
        "addwidget" => if !out(dock::Kind::Widget) { let name = dock::WIDGETS.iter().find(|w| w.0 == v).map_or("", |w| w.1); app(|a| a.dock_add(Item::new(dock::Kind::Widget, v, name), None)); }
        "addpanel" => if !out(dock::Kind::Panel) { app(|a| { let Some(g) = fence::organize(&a.cfg, &a.desktops, true).into_iter().find(|g| g.id == v) else { return }; a.dock_add(Item::new(dock::Kind::Panel, v, &g.caption), None); a.cfg.set(&format!("dockfence.{v}"), "1"); a.sync() }); },
        "addpins" => { let n = app(|a| { let mut n = 0; for i in pins() { let mut i = Item::app(&i); resolve(&mut i); let there = a.dock.as_ref().is_some_and(|k| k.d.items.iter().any(|q| !q.gone && q.kind != dock::Kind::Running && std::iter::once(q).chain(&q.members).any(|q| q.path == i.path || same_app(&q.exe, &i.exe)))); if !there { a.dock_add(i, None); n += 1 } } n }).unwrap_or(0); if n == 0 { os::message(main, "GlassDesk", "All apps of your taskbar are in the dock already.") } }
        "adddown" => if let Some(d) = os::folder(&FOLDERID_Downloads) { app(|a| a.dock_add(Item::new(dock::Kind::Folder, &d.to_string_lossy(), "Downloads"), None)); },
        "addstart" => { app(|a| { if let Some(k) = &mut a.dock { let mut i = Item::new(dock::Kind::Start, "", "Start"); i.shown = 0.02; k.d.insert(0, i) } a.save_dock(); a.dock_place(); a.dock_wake() }); }
        "addtrash" => { app(|a| a.dock_add(Item::new(dock::Kind::Trash, "", "Recycle Bin"), None)); }
        _ => return false,
    }
    app(|a| a.touch()); true
}
fn env_menu(envs: &[String], env: &str) -> os::Menu { let mut s = os::Menu::new(); for e in envs { s.add(e, &format!("env:{e}"), *e == env); } s.line().add("New dock…", "newenv", false).add("Rename this dock…", "nameenv", false); if envs.len() > 1 { s.add("Delete this dock…", "delenv", false); } s }
/// The docks you have, and which one is there now.
fn env_list() -> (Vec<String>, String) { app(|a| { let env = a.cfg.get("DockEnv").unwrap_or("Main").to_string(); let mut e = vec![env.clone()]; for (x, _) in a.cfg.all("dockenv.") { if let Some((_, n)) = x.split_once('.') { let n = code::unescape(n); if !e.contains(&n) { e.push(n) } } } e.sort(); (e, env) }).unwrap_or_default() }
/// The button in the settings.
pub(super) fn envs(main: HWND) { let (l, now) = env_list(); if let Some(c) = env_menu(&l, &now).show(main) { let (c, v) = c.split_once(':').unwrap_or((&c, "")); env_do(main, c, v) } }
fn env_do(main: HWND, c: &str, v: &str) {
    let (envs, env) = env_list(); let clean = |t: String| t.replace(['=', '\n'], " ").trim().to_string();
    match c {
        "env" => { app(|a| a.dock_switch(v)); }
        "newenv" => if let Some(t) = os::ask("New dock", "Name, like Work or Games", "", false).map(clean).filter(|t| !t.is_empty()) { app(|a| a.dock_switch(&t)); },
        "nameenv" => if let Some(t) = os::ask("Rename this dock", "Name, like Work or Games", &env, false).map(clean).filter(|t| !t.is_empty() && *t != env) { if envs.contains(&t) { os::message(main, "GlassDesk", "You have a dock with this name already.") } else { app(|a| a.cfg.set("DockEnv", &t)); } },
        "delenv" if envs.len() > 1 => if os::sure(main, "Delete dock", &crate::lang::f("Delete the dock “{0}”?", &env)) { app(|a| { let to = envs.iter().find(|e| **e != env).cloned().unwrap_or("Main".into()); a.dock_switch(&to); let l: Vec<String> = a.cfg.all("dockenv.").into_iter().map(|x| x.0).filter(|k| k.split_once('.').is_some_and(|x| code::unescape(x.1) == env)).collect(); for k in l { a.cfg.remove(&format!("dockenv.{k}")) } }); },
        _ => {}
    }
    app(|a| a.touch());
}
impl App {
    fn dock_mine(&self) -> Vec<usize> { self.dock.as_ref().map(|k| k.d.items.iter().enumerate().filter(|(_, i)| !i.gone && !matches!(i.kind, dock::Kind::Running | dock::Kind::Minimized)).map(|x| x.0).collect()).unwrap_or_default() }
    /// What the settings show of the dock.
    pub(super) fn dock_facts(&self) -> Vec<crate::ui::DockFact> {
        let Some(k) = &self.dock else { return vec![] };
        self.dock_mine().into_iter().map(|n| { let i = &k.d.items[n]; let key = i.key(); crate::ui::DockFact { icon: k.tiles.get(&key).map(|t| Rc::new(t.small.clone())), key, name: if i.kind == dock::Kind::Widget { crate::lang::t(dock::WIDGETS.iter().find(|w| w.0 == i.path).map_or("", |w| w.1)).into() } else if i.name.is_empty() { crate::lang::t("Group").into() } else { i.name.clone() },
            about: match i.kind { dock::Kind::App => "App", dock::Kind::Group => "Group", dock::Kind::Panel => "Panel", dock::Kind::Folder => "Folder", dock::Kind::Widget => "Widget", _ => "" } } }).collect()
    }
    /// The arrows and the x in the settings.
    pub(super) fn dock_edit(&mut self, key: &str, by: i32) {
        let l = self.dock_mine(); let Some(k) = &mut self.dock else { return }; let Some(at) = l.iter().position(|n| k.d.items[*n].key() == key) else { return };
        if by == 0 { return self.dock_remove(l[at]) } let to = at as i32 + by; if to < 0 || to as usize >= l.len() { return }
        k.d.shift(l[at], l[to as usize]); self.save_dock(); self.dock_wake()
    }
}
fn menu(n: Option<usize>) {
    let Some(Some((main, i, locked, envs, env))) = app(|a| { let k = a.dock.as_ref()?; let mut e: Vec<String> = vec![]; for (x, _) in a.cfg.all("dockenv.") { if let Some((_, n)) = x.split_once('.') { let n = code::unescape(n); if !e.contains(&n) { e.push(n) } } } let env = a.cfg.get("DockEnv").unwrap_or("Main").to_string(); if !e.contains(&env) { e.insert(0, env.clone()) } Some((a.owner(), n.and_then(|n| k.d.items.get(n).cloned()), a.cfg.on("DockLocked", false), e, env)) }) else { return };
    app(|a| a.peek_close());
    let mut m = os::Menu::new(); let n = n.unwrap_or(usize::MAX);
    if let Some(i) = &i {
        match i.kind {
            dock::Kind::Start => { m.add("All apps", "click", false).add("Windows Start menu", "start", false); }
            dock::Kind::App | dock::Kind::Running => {
                for w in &i.windows { m.add(&shell::title(shell::hw(*w)).chars().take(60).collect::<String>(), &format!("win:{w}"), false); }
                if !i.windows.is_empty() { m.line(); }
                m.add(if i.windows.is_empty() { "Open" } else { "New window" }, "new", false); if !i.path.starts_with("shell:") { m.add("Show in folder", "where", false); }
                if i.kind == dock::Kind::Running { m.add("Keep in the dock", "keep", false); } else { m.add("Choose another icon…", "icon", false); if !i.picture.is_empty() { m.add("Use its own icon", "noicon", false); } }
                if !i.windows.is_empty() { m.line().add(if i.windows.len() == 1 { "Close window" } else { "Close all windows" }, "close", false); }
            }
            dock::Kind::Trash => { m.add("Open", "click", false).add("Empty the Recycle Bin…", "empty", false); }
            dock::Kind::Folder => { m.add("Open in File Explorer", "folder", false).add("Rename…", "name", false); }
            dock::Kind::Panel => { m.add("Put it back on the desktop", "remove", false); }
            dock::Kind::Group => { m.add("Rename…", "name", false).add("Take the group apart", "apart", false); }
            dock::Kind::Minimized => { m.add("Bring it back", "click", false).add("Close window", "close", false); }
            dock::Kind::Widget => {}
        }
        if !matches!(i.kind, dock::Kind::Running | dock::Kind::Minimized | dock::Kind::Panel) { if i.kind != dock::Kind::Widget { m.line(); } m.add("Line after this", "line", i.line).add("Remove from the dock", "remove", false); }
        m.line();
    }
    m.sub("Add to the dock", add_menu());
    let mut s = env_menu(&envs, &env); s.line().add("Save your docks in a file…", "docksave", false).add("Open a file with docks…", "dockopen", false); m.sub("Docks", s);
    { let l = app(|a| a.packs()).unwrap_or_default(); let mut s = os::Menu::new(); for (id, name, on) in &l { s.add(name, &format!("pack:{id}"), *on); } s.line().add("Choose a folder of pictures…", "packfolder", false).add("Open the icons folder", "packopen", false); m.sub("Icon pack", s); }
    for (k, t) in [("DockEdge", "Edge of the screen"), ("DockShow", "When it's there"), ("DockLook", "Glass"), ("DockIconStyle", "Icon colors"), ("DockEffect", "Under the mouse")] { let now = app(|a| crate::ui::chosen(&a.cfg, k)).unwrap_or_default(); let mut s = os::Menu::new(); for (v, n) in crate::ui::options(k) { s.add(n, &format!("set:{k}={v}"), now == *v); } m.sub(t, s); }
    { let now = app(|a| a.cfg.text("DockColor")).unwrap_or_default(); let mut s = os::Menu::new(); s.add("Automatic", "notint", now.is_empty()).line(); for (h, n) in crate::ui::DOCK_COLORS { s.add(n, &format!("set:DockColor={h}"), now.eq_ignore_ascii_case(h)); } s.line().add("Your own color…", "tintdock", false); m.sub("Dock color", s); }
    m.add("Lock the dock", "lock", locked).add("Dock settings…", "settings", false).add("Turn the dock off", "off", false);
    let Some(c) = m.show(main) else { return }; let (c, v) = c.split_once(':').map_or((c.clone(), String::new()), |x| (x.0.into(), x.1.to_string()));
    let with = |f: &dyn Fn(&mut Item)| { app(|a| { if let Some(k) = &mut a.dock { if let Some(i) = k.d.items.get_mut(n) { f(i); k.tiles.clear() } } a.save_dock(); a.dock_place(); a.dock_wake() }); };
    match c.as_str() {
        "click" => click(n, false), "new" => click(n, true), "start" => { *side::LET.lock().unwrap() = Some(Instant::now()); shell::start_menu() } "win" => shell::activate(v.parse().unwrap_or(0)),
        "where" => if let Some(i) = i { let p = if i.exe.is_empty() { i.path } else { i.exe }; os::show_in_folder(&p) },
        "keep" => { app(|a| if let Some(k) = &mut a.dock { if let Some(i) = k.d.items.get_mut(n) { i.kind = dock::Kind::App } a.save_dock(); a.dock_wake() }); }
        "icon" => if let Some(p) = os::pick(main, "Pictures and icons\0*.png;*.ico;*.jpg;*.jpeg\0") { with(&|i| i.picture = p.clone()) }, "noicon" => with(&|i| i.picture.clear()),
        "close" => for w in i.map(|i| i.windows).unwrap_or_default() { shell::close(w) },
        "empty" => { unsafe { let _ = SHEmptyRecycleBinW(Some(main), None, 0); } app(|a| { a.icons.remove(fence::RECYCLE); a.asked.remove(fence::RECYCLE); a.dock_forget(fence::RECYCLE); a.sync() }); }
        "folder" => if let Some(i) = i { os::open(&i.path) },
        "name" => if let Some(t) = os::ask("Rename", "Name in the dock", &i.map(|i| i.name).unwrap_or_default(), false).filter(|t| !t.trim().is_empty()) { with(&|i| i.name = t.trim().into()) },
        "apart" => { app(|a| { if let Some(k) = &mut a.dock { if n < k.d.items.len() { let g = k.d.items.remove(n); for (q, m) in g.members.into_iter().enumerate() { k.d.items.insert(n + q, m) } } } a.save_dock(); a.dock_windows(); a.dock_place(); a.dock_wake() }); }
        "line" => with(&|i| i.line = !i.line), "remove" => { app(|a| a.dock_remove(n)); }
        "set" => if let Some((k, v)) = v.split_once('=') { app(|a| { a.cfg.set(k, v); a.changed(k) }); },
        "pack" => { app(|a| { a.cfg.set_text("DockIconPack", &v); a.dock_apply() }); } "packfolder" => pack_folder(main), "packopen" => if let Some(d) = app(|a| a.home.join("icons")) { let _ = fs::create_dir_all(&d); os::open(&d.to_string_lossy()) },
        "tintdock" => if let Some(q) = os::pick_color(main, app(|a| gfx::hex(&a.cfg.text("DockColor"))).flatten().unwrap_or([40.0, 60.0, 120.0, 1.0])) { app(|a| { a.cfg.set("DockColor", &format!("#{q}")); a.dock_apply() }); }, "notint" => { app(|a| { a.cfg.remove("DockColor"); a.dock_apply() }); }
        "docksave" => save_docks(main), "dockopen" => open_docks(main),
        "lock" => { app(|a| { a.cfg.set_on("DockLocked", !locked); a.touch() }); } "settings" => settings::open(Some(settings::DOCK)), "off" => { app(|a| { a.cfg.set_on("DockOn", false); a.changed("DockOn") }); }
        _ => if !add_do(main, &c, &v) { env_do(main, &c, &v) }
    }
}

extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    let at = |a: &App| a.dock.as_ref().map(|k| ((lp.0 & 0xffff) as i16 as f32 / k.s, (lp.0 >> 16 & 0xffff) as i16 as f32 / k.s));
    unsafe {
        match m {
            frames::WM_FRAME => { if app(|a| a.dock_frame()).is_none() { frames::done(h) } }
            WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize),
            WM_MOUSEMOVE => { app(|a| {
                let Some((x, y)) = at(a) else { return }; let locked = a.cfg.on("DockLocked", false); let (mx, my) = shell::cursor();
                let Some(k) = &mut a.dock else { return };
                let n = k.d.at(x, y); if n != k.d.hover { k.still = Instant::now(); k.d.hover = n } k.d.mouse = Some((x, y)); k.out = Instant::now();
                let mut save = false;
                if let Some((i, from, moved)) = k.press { if !locked && (moved || (mx - from.0).abs() + (my - from.1).abs() > 8) && i < k.d.items.len() && k.d.items[i].kind != dock::Kind::Minimized {
                    // over the middle of another app: wait a moment, and they become a group
                    let apps = |q: &Item| matches!(q.kind, dock::Kind::App | dock::Kind::Running | dock::Kind::Group); let on = k.d.at(x, y).filter(|n| *n != i && k.d.items[*n].kind != dock::Kind::Minimized && apps(&k.d.items[*n]) && matches!(k.d.items[i].kind, dock::Kind::App | dock::Kind::Running)).filter(|n| { let r = k.d.places().1[*n]; if k.d.flat() { (x - r[0] - r[2] / 2.0).abs() < r[2] * 0.26 } else { (y - r[1] - r[3] / 2.0).abs() < r[3] * 0.26 } });
                    if let Some(n) = on { if k.merge.map(|m| m.0) != Some(n) { k.merge = Some((n, Instant::now())); k.d.drop = None } k.press = Some((i, from, true)); k.d.press = Some(i); a.dock_wake(); return } k.merge = None; k.d.drop = None;
                    let to = k.d.slot(x, y); let to = if to > i { to - 1 } else { to }.min(k.d.items.len() - 1);
                    if to != i && k.d.solid(x, y) { k.d.shift(i, to); save = true }
                    k.press = Some((if save { to } else { i }, from, true)); k.d.press = k.press.map(|p| p.0); k.d.lift = true;
                } }
                a.dock_wake()
            }); }
            WM_LBUTTONDOWN => { SetCapture(h); app(|a| { let Some((x, y)) = at(a) else { return }; if let Some(k) = &mut a.dock { k.press = k.d.at(x, y).map(|n| (n, shell::cursor(), false)); k.d.press = k.press.map(|p| p.0); } a.dock_wake() }); }
            WM_LBUTTONUP => {
                let _ = ReleaseCapture();
                let go = app(|a| { let (x, y) = at(a)?; let k = a.dock.as_mut()?; let p = k.press.take()?; k.d.let_go(); let into = k.merge.take().and(k.d.drop.take()).filter(|n| p.2 && *n != p.0); if let Some(n) = into { a.dock_group(p.0, n); return None } let k = a.dock.as_mut()?; let far = match k.d.edge { Edge::Bottom => y < k.d.places().0[1] - 60.0, Edge::Left => x > k.d.thick() + 90.0, Edge::Right => x < k.d.places().0[0] - 90.0 }; let same = k.d.at(x, y) == Some(p.0);
                    if p.2 { if k.d.items.get(p.0).is_some_and(|i| i.kind == dock::Kind::Running) && !far { k.d.items[p.0].kind = dock::Kind::App } if far { a.dock_remove(p.0) } else { a.save_dock(); a.dock_wake() } None } else { a.dock_wake(); same.then_some(p.0) } }).flatten();
                if let Some(n) = go { click(n, GetKeyState(16) < 0) }
            }
            WM_MBUTTONUP => if let Some(n) = app(|a| at(a).and_then(|(x, y)| a.dock.as_ref()?.d.at(x, y))).flatten() { click(n, true) },
            WM_RBUTTONUP => { let n = app(|a| at(a).and_then(|(x, y)| a.dock.as_ref()?.d.at(x, y))).flatten(); menu(n) }
            // the next dock: Work, Games …
            WM_MOUSEWHEEL => { app(|a| {
                static LAST: Mutex<Option<Instant>> = Mutex::new(None); let mut t = LAST.lock().unwrap(); if t.is_some_and(|t| t.elapsed().as_millis() < 450) { return }
                let env = a.cfg.get("DockEnv").unwrap_or("Main").to_string(); let mut e = vec![env.clone()]; for (x, _) in a.cfg.all("dockenv.") { if let Some((_, n)) = x.split_once('.') { let n = code::unescape(n); if !e.contains(&n) { e.push(n) } } } if e.len() < 2 { return } e.sort(); *t = Some(Instant::now());
                let i = e.iter().position(|n| *n == env).unwrap_or(0); let to = e[if (wp.0 >> 16) as i16 > 0 { (i + e.len() - 1) % e.len() } else { (i + 1) % e.len() }].clone(); a.dock_switch(&to)
            }); }
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
extern "system" fn peek_proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        let hit = |a: &App| { let p = a.dock.as_ref()?.peek.as_ref()?; let (x, y) = ((lp.0 & 0xffff) as i16 as f32 / p.s - 6.0, (lp.0 >> 16 & 0xffff) as i16 as f32 / p.s); if x < 0.0 { return None } let n = (x / 212.0) as usize; (n < p.cards.len()).then(|| (n, y < 36.0 && x - n as f32 * 212.0 > 180.0)) };
        match m {
            WM_PAINT => {
                let mut p = PAINTSTRUCT::default(); let dc = BeginPaint(h, &mut p);
                if let Some(Some(px)) = app(|a| { let k = a.dock.as_ref()?; let q = k.peek.as_ref()?; let mut r = RECT::default(); let _ = GetClientRect(h, &mut r); let mut c = Canvas { px: Pixmap::new(r.right.max(1) as u32, r.bottom.max(1) as u32)?, s: q.s, ox: 0.0, oy: 0.0 };
                    let (w, hh) = (r.right as f32 / q.s, r.bottom as f32 / q.s); let ink = k.st.ink();
                    c.rect(0.0, 0.0, w, hh, 0.0, &if k.st.dark { [30.0, 33.0, 46.0, 1.0] } else { [244.0, 246.0, 252.0, 1.0] }.into());
                    for (n, card) in q.cards.iter().enumerate() { let x = 6.0 + 212.0 * n as f32; if q.over.map(|o| o.0) == Some(n) { c.rect(x, 6.0, 208.0, hh - 12.0, 10.0, &gfx::alpha(ink, 0.1).into()); c.icon("x", x + 187.0, 16.0, 11.0, &gfx::alpha(ink, if q.over == Some((n, true)) { 1.0 } else { 0.55 }).into()); } c.text(&card.2, x + 10.0, 8.0, 172.0, 28.0, gfx::Put::new(12.5, gfx::Face::Text).middle(), &ink.into()) }
                    Some(c.px) }) { os::show(dc, &px) }
                let _ = EndPaint(h, &p);
            }
            WM_ERASEBKGND => return LRESULT(1),
            WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize),
            WM_MOUSEMOVE => { if app(|a| { let o = hit(a); if let Some(p) = a.dock.as_mut().and_then(|k| k.peek.as_mut()) { if p.over != o { p.over = o; return true } } false }) == Some(true) { shell::redraw(h) } }
            WM_LBUTTONUP | WM_MBUTTONUP => { if let Some(Some((id, x))) = app(|a| { let (n, x) = hit(a)?; let id = a.dock.as_ref()?.peek.as_ref()?.cards[n].1; a.peek_close(); Some((id, x || m == WM_MBUTTONUP)) }) { if x { shell::close(id) } else { shell::activate(id) } } }
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}

#[implement(IDropTarget)]
struct DockDrop { ok: std::cell::Cell<bool> }
impl DockDrop { fn show(&self, p: &POINTL, on: bool) { app(|a| { let Some(k) = &mut a.dock else { return }; let (x, y) = ((p.x - k.x) as f32 / k.s, (p.y - k.y) as f32 / k.s); k.out = Instant::now(); k.d.mouse = on.then_some((x, y)); k.d.drop = if on { k.d.at(x, y).filter(|n| matches!(k.d.items[*n].kind, dock::Kind::App | dock::Kind::Running | dock::Kind::Folder | dock::Kind::Trash)) } else { None }; a.dock_wake() }); } }
impl IDropTarget_Impl for DockDrop_Impl {
    fn DragEnter(&self, d: Ref<'_, IDataObject>, _: MODIFIERKEYS_FLAGS, p: &POINTL, e: *mut DROPEFFECT) -> Result<()> { self.ok.set(d.as_ref().is_some_and(|d| !os::dropped(d).is_empty())); self.DragOver(MODIFIERKEYS_FLAGS(0), p, e) }
    fn DragOver(&self, _: MODIFIERKEYS_FLAGS, p: &POINTL, e: *mut DROPEFFECT) -> Result<()> { self.show(p, self.ok.get()); unsafe { *e = if !self.ok.get() { DROPEFFECT_NONE } else if (*e).0 & 4 != 0 { DROPEFFECT_LINK } else { DROPEFFECT_COPY } } Ok(()) }
    fn DragLeave(&self) -> Result<()> { app(|a| { if let Some(k) = &mut a.dock { k.d.mouse = None; k.d.drop = None } a.dock_wake() }); Ok(()) }
    fn Drop(&self, d: Ref<'_, IDataObject>, k: MODIFIERKEYS_FLAGS, p: &POINTL, e: *mut DROPEFFECT) -> Result<()> {
        let l = d.as_ref().map(os::dropped).unwrap_or_default(); unsafe { *e = DROPEFFECT_NONE }
        let Some(Some((main, on, x, y))) = app(|a| { let k = a.dock.as_mut()?; let (x, y) = ((p.x - k.x) as f32 / k.s, (p.y - k.y) as f32 / k.s); let on = k.d.drop.take().and_then(|n| k.d.items.get(n).cloned()); Some((a.main, on, x, y)) }) else { return Ok(()) };
        let program = |f: &String| { let f = f.to_lowercase(); f.ends_with(".lnk") || f.ends_with(".exe") || f.ends_with(".url") };
        match on {
            Some(i) if i.kind == dock::Kind::Trash => { os::files(main, FO_DELETE, &l, None); app(|a| { a.icons.remove(fence::RECYCLE); a.asked.remove(fence::RECYCLE); a.dock_forget(fence::RECYCLE); a.sync() }); }
            Some(i) if i.kind == dock::Kind::Folder => { os::files(main, if k.0 & 8 != 0 { FO_COPY } else { FO_MOVE }, &l, Some(&i.path)); app(|a| a.sync()); }
            Some(i) if !l.iter().any(program) => { shell::start(&i.path, &l); }
            _ => { app(|a| for f in &l { let dir = std::path::Path::new(f).is_dir(); if dir { let n = f.rsplit('\\').next().unwrap_or(f).to_string(); a.dock_add(Item::new(dock::Kind::Folder, f, &n), Some((x, y))) } else if program(f) { a.dock_add(Item::app(f), Some((x, y))) } }); }
        }
        app(|a| { if let Some(k) = &mut a.dock { k.d.mouse = None } a.dock_wake() });
        Ok(())
    }
}

/// Asks for a folder with pictures named like your apps: chrome.png, spotify.png …
pub(super) fn pack_folder(h: HWND) { if let Some(p) = os::pick_folder(h) { let n = extra::pack_files(std::path::Path::new(&p), 3).len(); if n == 0 { return os::message(h, "Icon pack", "There are no pictures in this folder. An icon pack has PNG pictures named like your apps: chrome.png, spotify.png…") } app(|a| { a.cfg.set_text("DockIconFolder", &p); a.cfg.set("DockIconPack", ""); a.dock_apply(); a.touch() }); } }
impl App {
    /// The icon packs you can choose: (id, name, on).
    pub(super) fn packs(&self) -> Vec<(String, String, bool)> {
        let now = self.cfg.text("DockIconPack"); let own = self.cfg.text("DockIconFolder"); let mut l = vec![("none".to_string(), "Windows' own icons".to_string(), now == "none" || now.is_empty() && own.is_empty())];
        if !own.is_empty() { l.push((String::new(), own.rsplit('\\').next().unwrap_or(&own).to_string(), now.is_empty())) }
        for h in self.pack_homes() { if let Ok(d) = fs::read_dir(h) { for f in d.flatten().filter(|f| f.path().is_dir()) { let n = f.file_name().to_string_lossy().into_owned(); if !l.iter().any(|x| x.0 == n) { let on = now == n; l.push((n.clone(), n, on)) } } } } l
    }
    /// Where icon packs are: our own folder, and the one of the regular GlassDesk.
    fn pack_homes(&self) -> Vec<PathBuf> { let mut l = vec![self.home.join("icons")]; if let Some(d) = self.home.parent() { l.push(d.join("GlassDesk").join("icons")) } l }
}

// ---------- your docks in a file ----------
const FILES: &str = "GlassDesk dock\0*.glassdock\0";
/// The same file as in the regular GlassDesk: "env" and "item" lines.
pub(super) fn save_docks(main: HWND) {
    let Some(t) = app(|a| { let now = a.cfg.get("DockEnv").unwrap_or("Main").to_string(); let mut l = vec!["glassdock 1".to_string(), format!("env\t{now}")]; for (_, v) in a.cfg.all("dock.") { l.push(format!("item\t{now}\t{}", dock::plain(&v))) }
        let mut last = String::new(); for (k, v) in a.cfg.all("dockenv.") { let Some(n) = k.split_once('.').map(|x| code::unescape(x.1)) else { continue }; if n != last { l.push(format!("env\t{n}")); last = n.clone() } if !v.is_empty() { l.push(format!("item\t{n}\t{}", code::unescape(&v))) } } l.join("\r\n") }) else { return };
    if let Some(p) = os::save_as(main, FILES, "My dock", "glassdock") { if fs::write(&p, t).is_err() { os::message(main, "Your docks", "The file couldn't be saved here.") } }
}
pub(super) fn open_docks(main: HWND) {
    let Some(p) = os::pick(main, FILES) else { return }; let t = fs::read_to_string(&p).unwrap_or_default(); let mut l: Vec<(String, Vec<String>)> = vec![];
    for x in t.trim_start_matches('\u{feff}').lines().take(4000) { let p: Vec<&str> = x.trim_end().splitn(3, '\t').collect(); match p[..] { ["env", n] if !l.iter().any(|e| e.0 == n) => l.push((n.into(), vec![])), ["item", n, v] => if Item::read(v).is_some() { match l.iter_mut().find(|e| e.0 == n) { Some(e) => e.1.push(v.into()), None => l.push((n.into(), vec![v.into()])) } }, _ => {} } }
    if l.is_empty() || !t.trim_start_matches('\u{feff}').starts_with("glassdock") { return os::message(main, "Your docks", "This file isn't a GlassDesk dock.") }
    app(|a| {
        let first = l[0].0.clone(); let now = a.cfg.get("DockEnv").unwrap_or("Main").to_string(); if now == first { a.cfg.set("DockEnv", &format!("{now} (old)")) }
        let mut all: Vec<(String, String)> = a.cfg.all("dockenv.").into_iter().filter_map(|(k, v)| Some((code::unescape(k.split_once('.')?.1), v))).filter(|e| !l.iter().any(|n| n.0 == e.0)).collect(); for (n, v) in l { for i in v { all.push((n.clone(), code::escape(&dock::plain(&i)))) } }
        for (k, _) in a.cfg.all("dockenv.") { a.cfg.remove(&format!("dockenv.{k}")) } for (n, (e, v)) in all.iter().enumerate() { a.cfg.set(&format!("dockenv.{n}.{}", code::escape(e)), v) } a.dock_switch(&first); a.touch()
    });
}
