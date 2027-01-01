//! Windows for the pages in sheet.rs: the marketplace, the code editor, the Widget Studio, tidying up. And what their buttons do.
use super::*;
use crate::{sys, editor::{self, Editor}, maker::{self, Maker, Share}, market::{self, Market}, news::News, sheet::*, tidy::{self, Tidy}};
use base64::Engine;

const WM_TOLD: u32 = WM_APP + 20;
pub(super) struct Open { pub hwnd: HWND, kind: String, sheet: Option<Box<dyn Sheet>>, cursor: u8, /** the unsaved work that was written down last */ kept: u64 }
static TOLD: Mutex<Vec<(isize, String, String)>> = Mutex::new(vec![]);
fn later_tell(h: isize, k: String, v: String) { TOLD.lock().unwrap().push((h, k, v)); unsafe { let _ = PostMessageW(Some(HWND(h as *mut _)), WM_TOLD, WPARAM(0), LPARAM(0)); } }
/// The internet for a widget you're writing: its own list of sites is checked before it comes here.
struct Free(Rc<WinNet>);
impl Net for Free { fn load(&self, u: &str, s: f32) -> Option<String> { let host = u.strip_prefix("https://")?.split(['/', '?', '#']).next()?.to_lowercase(); Sites { net: self.0.clone(), sites: vec![host] }.load(u, s) } fn error(&self, u: &str) -> Option<String> { Sites { net: self.0.clone(), sites: vec![] }.error(u) } fn picture(&self, u: &str, s: f32) -> Option<Rc<Pixmap>> { let host = u.strip_prefix("https://")?.split(['/', '?', '#']).next()?.to_lowercase(); self.0.picture(u, s, &[host]) } }
fn scale(h: HWND) -> f32 { (unsafe { windows::Win32::UI::HiDpi::GetDpiForWindow(h) } as f32 / 96.0).clamp(0.5, 5.0) }

/// Opens a window, or brings the one of this kind to the front.
pub(super) fn open(kind: &str, make: impl FnOnce() -> Box<dyn Sheet>) -> Option<HWND> {
    unsafe {
        if let Some(h) = app(|a| a.sheets.iter().find(|s| s.kind == kind).map(|s| s.hwnd)).flatten() { if IsIconic(h).as_bool() { let _ = ShowWindow(h, SW_RESTORE); } let _ = SetForegroundWindow(h); return Some(h) }
        let sheet = make(); let me = os::GetModuleHandle();
        RegisterClassW(&WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskSheet"), hIcon: os::app_icon(), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), style: CS_DBLCLKS, ..Default::default() });
        let mut p = POINT::default(); let _ = GetCursorPos(&mut p); let (s, (_, wa)) = (os::scale_at(p.x, p.y), os::screen_at(p.x, p.y)); let z = sheet.size();
        let mut r = RECT { left: 0, top: 0, right: (z[0] * s) as i32, bottom: (z[1] * s) as i32 }; let _ = windows::Win32::UI::HiDpi::AdjustWindowRectExForDpi(&mut r, WS_OVERLAPPEDWINDOW, false, Default::default(), (96.0 * s) as u32);
        let (ww, wh) = ((r.right - r.left).min(wa.right - wa.left - 16), (r.bottom - r.top).min(wa.bottom - wa.top - 16)); let every = sheet.every();
        let h = CreateWindowExW(Default::default(), w!("GlassDeskSheet"), os::pc(&os::w(crate::lang::t(&sheet.name()))), WS_OVERLAPPEDWINDOW, (wa.left + wa.right - ww) / 2, (wa.top + wa.bottom - wh) / 2, ww, wh, None, None, Some(me), None).ok()?;
        app(|a| a.sheets.push(Open { hwnd: h, kind: kind.into(), sheet: Some(sheet), cursor: 0, kept: 0 })); os::title_bar(h); if every > 0 { SetTimer(Some(h), 1, every, None); }
        let _ = ShowWindow(h, SW_SHOW);
        // in front of everything, also when Windows doesn't give a new app the keyboard
        for t in [HWND_TOPMOST, HWND_NOTOPMOST] { let _ = SetWindowPos(h, Some(t), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } let _ = SetForegroundWindow(h); Some(h)
    }
}
/// Tells a page something: an answer, a file that came in.
pub(super) fn tell(h: HWND, k: &str, v: &str) { app(|a| { a.with_sheet(h, |s, e| s.tell(k, v, e)); }); unsafe { let _ = InvalidateRect(Some(h), None, false); } }
fn tell_kind(kind: &str, k: &str, v: &str) { if let Some(h) = app(|a| a.sheets.iter().find(|s| s.kind == kind).map(|s| s.hwnd)).flatten() { tell(h, k, v) } }
impl App {
    fn with_sheet<R>(&mut self, h: HWND, f: impl FnOnce(&mut dyn Sheet, &Host) -> R) -> Option<R> { self.sheet_with(h, None, f) }
    fn sheet_with<R>(&mut self, h: HWND, behind: Option<&Pixmap>, f: impl FnOnce(&mut dyn Sheet, &Host) -> R) -> Option<R> {
        let i = self.sheets.iter().position(|s| s.hwnd == h)?; let mut s = self.sheets[i].sheet.take()?;
        let wanted: RefCell<Vec<String>> = Default::default(); let mut world = self.world(); if s.pc() && world.cfg["sys"].is_null() { let mut q = sys::now(); q["dark"] = json!(os::dark_mode()); world.cfg["sys"] = q } let icons = &self.icons; let icon = |p: &str| { let i = icons.get(p).cloned(); if i.is_none() { wanted.borrow_mut().push(p.into()) } i.flatten() };
        let host = Host { dark: self.dark, accent: self.look.accent, look: &self.look, behind, cfg: &self.cfg, icon: &icon, wall: Some(self.wall.sharp.as_ref().map_or(&self.wall.soft, |p| &p.0)).filter(|w| w.width() > 8), net: Rc::new(Free(self.net.clone())), world: &world };
        let r = f(&mut *s, &host); for p in wanted.into_inner() { if self.asked.insert(p.clone()) { let _ = self.icon_tx.send((p, 48)); } }
        if let Some(q) = self.sheets.iter_mut().find(|s| s.hwnd == h) { q.cursor = s.cursor(); q.sheet = Some(s) } Some(r)
    }
    fn page(&mut self, h: HWND) -> Option<Pixmap> { let mut r = RECT::default(); unsafe { let _ = GetClientRect(h, &mut r); } let z = scale(h); let mut c = Canvas { px: Pixmap::new(r.right.max(1) as u32, r.bottom.max(1) as u32)?, s: z, ox: 0.0, oy: 0.0 }; let mut at = POINT::default(); unsafe { let _ = ClientToScreen(h, &mut at); } let b = self.behind(at, r.right, r.bottom); self.sheet_with(h, b.as_ref(), |s, e| s.draw(&mut c, r.right as f32 / z, r.bottom as f32 / z, e))?; os::title_like(h, &c.px); Some(c.px) }
    /// When something on a page moves, its window gets a message for every picture the screen shows.
    fn sheet_pace(&self, h: HWND) {
        let ms = self.sheets.iter().find(|s| s.hwnd == h).and_then(|s| s.sheet.as_ref()?.wants()).filter(|_| !unsafe { IsIconic(h) }.as_bool());
        unsafe { match ms { Some(ms) if ms < 45.0 => { let _ = KillTimer(Some(h), 2); frames::start(h) } Some(ms) => { frames::stop(h); SetTimer(Some(h), 2, ms as u32, None); } None => { let _ = KillTimer(Some(h), 2); frames::stop(h) } } }
    }
    /// The next picture of what moves on a page. Only that part of the window is painted.
    fn sheet_frame(&mut self, h: HWND) {
        if let Some(r) = self.sheets.iter_mut().find(|s| s.hwnd == h).and_then(|s| s.sheet.as_mut()?.step()) {
            let z = scale(h); let (x, y) = ((r[0] * z).floor(), (r[1] * z).floor()); let (pw, ph) = (((r[0] + r[2]) * z).ceil() - x, ((r[1] + r[3]) * z).ceil() - y);
            if let Some(px) = Pixmap::new(pw.max(1.0) as u32, ph.max(1.0) as u32) { let mut c = Canvas { px, s: z, ox: -x / z, oy: -y / z }; self.with_sheet(h, |s, e| s.part(&mut c, e)); unsafe { let dc = GetDC(Some(h)); os::show_at(dc, &c.px, x as i32, y as i32); ReleaseDC(Some(h), dc); } }
        } self.sheet_pace(h)
    }
    fn draft_file(&self, kind: &str) -> PathBuf { self.home.join(format!("unsaved-{kind}.txt")) }
    /// Writes down what isn't saved yet in an editor, when it's something new.
    fn keep_draft(&mut self, h: HWND) {
        let Some(i) = self.sheets.iter().position(|s| s.hwnd == h) else { return }; let Some(q) = &self.sheets[i].sheet else { return }; let t = q.draft().map(|t| format!("Of={}\r\n{t}", q.doc().0)); let f = self.draft_file(&self.sheets[i].kind); let s = &mut self.sheets[i];
        match t { Some(t) => { let m = code::mark(&t); if m != s.kept && fs::write(&f, t).is_ok() { s.kept = m } } None if s.kept != 0 => { let _ = fs::remove_file(&f); s.kept = 0 } None => {} }
    }
    /// A window that you closed yourself: what wasn't saved in it isn't needed any more.
    fn sheet_gone(&mut self, h: HWND) { if let Some(i) = self.sheets.iter().position(|s| s.hwnd == h) { let s = self.sheets.remove(i); if s.kept != 0 { let _ = fs::remove_file(self.draft_file(&s.kind)); } } }
    /// The widgets you made or added, for the marketplace.
    fn mine(&self) -> String { let n = info::builtin().len(); json!(self.designs.iter().skip(n).map(|(id, _, d)| json!({ "id": id, "store": d.store.0, "sum": d.store.1, "on": self.widget_on(id) })).collect::<Vec<_>>()).to_string() }
    /// Something changed: every open page draws itself again.
    pub(super) fn sheets_draw(&self) { for s in &self.sheets { unsafe { let _ = InvalidateRect(Some(s.hwnd), None, false); } } }
    /// Widgets from GlassDesk itself that were added before 3.8 become the ones that move, once. They keep what they remember, and never get to see more than before.
    pub(super) fn enliven(&mut self) {
        if self.cfg.text("WidgetsOf") == crate::news::ABOUT { return } self.cfg.set_text("WidgetsOf", crate::news::ABOUT);
        let mine: Vec<(String, String, Design)> = self.designs.iter().skip(info::builtin().len()).map(|d| (d.0.clone(), d.2.store.1.clone(), d.2.clone())).collect();
        for (id, sum, d) in mine { if let Some(t) = market::newer(&d).filter(|t| !t.contains(&format!("StoreHash={sum}\r\n"))) { self.store_widget(&id, &t, false); } }
    }
    /// Writes a widget's file and shows it on the desktop, when asked.
    fn store_widget(&mut self, id: &str, text: &str, show: bool) -> Option<String> {
        let id = if id.is_empty() { format!("w{}", fence::hash(&format!("{:?}{}", SystemTime::now(), text.len()))) } else { id.to_string() }; let dir = self.home.join("widgets"); let _ = fs::create_dir_all(&dir); let f = dir.join(format!("{id}.glasswidget")); let tmp = dir.join(format!("{id}.new")); fs::write(&tmp, text).and_then(|_| fs::rename(&tmp, &f)).ok()?;
        self.read_designs(); if let Some(i) = self.by(&id) { let w = self.wins.remove(i); unsafe { let _ = DestroyWindow(w.hwnd); } } if let Some(s) = &mut self.shown { s.forget() } if show || self.widget_on(&id) { self.show_widget(&id, true) } self.touch(); Some(id)
    }
}

// ---------- what opens them ----------
pub(super) fn marketplace(id: Option<&str>) {
    let ok = app(|a| a.cfg.num("MarketTerms", 0.0) as i32 >= market::TERMS).unwrap_or(false);
    let h = open("market", || Box::new(Market::new(ok))); let mine = app(|a| a.mine()).unwrap_or_default(); if let Some(h) = h { tell(h, "mine", &mine); if let Some(i) = id { tell(h, "open", i) } }
}
pub(super) fn edit(text: Option<&str>, id: &str) {
    let h = match text { None => open("code", || Box::new(Editor::fresh("hello"))), Some(t) => { let Ok(mut d) = Design::parse(t) else { return }; if id.is_empty() { d.strange = false; d.store = Default::default() } let kind = if d.code.is_empty() { "make" } else { "code" }; if !drop_unsaved(kind) { return } if d.code.is_empty() { open(kind, || Box::new(Maker::new(d, id))) } else { open(kind, || Box::new(Editor::new(d, id))) } } }; let _ = h;
}
/// What wasn't saved in the editors when GlassDesk or Windows closed.
pub(super) fn drafts() {
    for kind in ["make", "code"] {
        let Some(Some((t, on))) = app(|a| { let t = fs::read_to_string(a.draft_file(kind)).ok()?; let (of, t) = t.split_once("\r\n")?; let id = of.strip_prefix("Of=")?; let there = a.designs.iter().any(|d| d.0 == id); Some((t.to_string(), if there { id.to_string() } else { String::new() })) }) else { continue };
        if let Ok(d) = Design::parse(&t) { open(kind, || if kind == "make" { Box::new(Maker::back(d, &on)) } else { Box::new(Editor::back(d, &on)) }); }
    }
}
pub(super) fn edit_mine(id: &str) { if let Some(Some(t)) = app(|a| fs::read_to_string(a.home.join("widgets").join(format!("{id}.glasswidget"))).ok()) { edit(Some(&t), id) } }
pub(super) fn studio(start: &str) { if !drop_unsaved("make") { return } open("make", || Box::new(Maker::new(maker::start(start), ""))); }
/// The settings a widget has, from widget({ settings: … }) in its code.
pub(super) fn options(id: &str) { let Some(Some((d, k))) = app(|a| { let i = a.by(id)?; let Body::Widget(x) = &a.wins[i].body else { return None }; Some((x.d.clone(), crate::options::kept(&x.store))) }) else { return }; open(&format!("options {id}"), || Box::new(crate::options::Options::new(d, id, k))); }
impl App {
    pub(super) fn has_options(&self, id: &str) -> bool { self.designs.iter().any(|d| d.0 == id && d.2.settings.as_array().is_some_and(|l| !l.is_empty())) }
    /// Someone changed a setting: the widget shows it at once.
    fn set_options(&mut self, id: &str, v: &str) -> Later { let Some(i) = self.by(id) else { return Later::Nothing }; if let Body::Widget(x) = &mut self.wins[i].body { x.store.borrow_mut().insert(code::KEPT.into(), v.into()); x.store_dirty.set(true) } self.happen(i, code::Did::Nothing) }
}
/// An open editor makes room for another widget. False: you want to keep what's in it.
fn drop_unsaved(kind: &str) -> bool {
    let Some((h, q)) = app(|a| a.sheets.iter().find(|s| s.kind == kind).map(|s| (s.hwnd, s.sheet.as_ref().and_then(|s| s.unsaved())))).flatten() else { return true };
    if let Some(q) = q { if !os::sure(h, "GlassDesk", &q) { return false } } app(|a| a.sheet_gone(h)); unsafe { let _ = DestroyWindow(h); } true
}
pub(super) fn share(id: &str) {
    let Some(Some((d, who))) = app(|a| { let d = a.designs.iter().find(|d| d.0 == id)?.2.clone(); Some((d, a.cfg.text("GitHubUser"))) }) else { return }; share_design(d, &who)
}
fn share_design(d: Design, who: &str) { app(|a| { if let Some(i) = a.sheets.iter().position(|s| s.kind == "share") { let s = a.sheets.remove(i); unsafe { let _ = DestroyWindow(s.hwnd); } } }); open("share", || Box::new(Share::new(d, who))); }
pub(super) fn news(page: u8) { let spot = app(|a| a.spot.to_string()).unwrap_or_default(); app(|a| { if let Some(i) = a.sheets.iter().position(|s| s.kind == "news") { let s = a.sheets.remove(i); unsafe { let _ = DestroyWindow(s.hwnd); } } }); let count = app(|a| a.moved()).unwrap_or_default(); let h = open("news", || { let mut n = News::new(page, &spot); n.count = count; Box::new(n) }); if let Some(h) = h.filter(|_| page == 3) { let mine = app(|a| a.mine()).unwrap_or_default(); tell(h, "mine", &mine) } }
pub(super) fn cleanup() {
    let undo = app(|a| a.home.join("cleanup-undo.txt").exists()).unwrap_or(false); let Some(h) = open("cleanup", || Box::new(Tidy::new(tidy::Kind::Cleanup, vec![], vec![], undo, true))) else { return }; let on = app(|a| a.clean_kinds()).unwrap_or_default(); let n = h.0 as isize;
    std::thread::spawn(move || { let l = more::old_files(&on); let v = json!(l.iter().map(|e| json!([e.path, e.name, e.to, e.note, e.size, e.on])).collect::<Vec<_>>()).to_string(); later_tell(n, "list".into(), v) });
}
pub(super) fn organize() {
    let Some((l, p)) = app(|a| { let g = fence::organize(&a.cfg, &a.desktops, true); let un = "cust.unsorted"; let cats: Vec<(String, String)> = fence::CATEGORIES.iter().map(|c| { let id = format!("cat.{}", c.0); let t = a.cfg.text(&format!("title.{id}")); (id, if t.is_empty() { c.1.to_string() } else { t }) }).chain(g.iter().filter(|x| x.kind == Kind::Custom && x.id != un).map(|x| (x.id.clone(), x.caption.clone()))).collect();
        // files that wait in "Unsorted" show where they would go
        let mut plain = a.cfg.clone(); let pins: Vec<String> = a.cfg.all("pin.").into_iter().map(|x| x.1).filter(|v| !v.starts_with("cust.unsorted|")).collect(); plain.set_list("pin.", &pins); let kept: Vec<String> = fence::pins(&a.cfg).into_iter().filter(|p| p.1 == un).map(|p| p.0).collect();
        let l = fence::organize(&plain, &a.desktops, true).into_iter().filter(|x| !matches!(x.kind, Kind::Folder(_)) && x.id != un).flat_map(|x| { let id = x.id.clone(); let kept = kept.clone(); x.items.into_iter().filter(|i| i.path != fence::RECYCLE).map(move |i| tidy::Entry { on: !kept.iter().any(|k| fence::same(k, &i.path)), path: i.path.clone(), name: i.file_name(), to: id.clone(), ..Default::default() }) }).collect::<Vec<_>>(); (l, cats) }) else { return };
    open("organize", || Box::new(Tidy::new(tidy::Kind::Organize, l, p, false, false)));
}

/// Does what a page asks for.
fn perform(h: HWND, c: &str) {
    let (k, v) = c.split_once(':').unwrap_or((c, "")); let n = h.0 as isize; let kind = app(|a| a.sheets.iter().find(|s| s.hwnd == h).map(|s| s.kind.clone())).flatten().unwrap_or_default();
    match k {
        "close" => unsafe { let _ = PostMessageW(Some(h), WM_CLOSE, WPARAM(0), LPARAM(0)); }, "copy" => sys::copy_text(v), "start" => { if drop_unsaved("code") { open("code", || Box::new(Editor::fresh(v))); } } "code" => { if drop_unsaved("code") { if let Ok(d) = Design::parse(v) { open("code", || Box::new(Editor::new(d, ""))); } } }
        // what a widget in this window asked for
        "try" => { let (k, v) = v.split_once('|').unwrap_or((v, "")); match k { "open" | "go" if v.starts_with("https://") => os::open(v), "sound" => act(k, v), "sys" => sys::ask(v, app(|a| a.main).unwrap_or_default().0 as isize, WM_SYS), "ask" => { if let Ok(q) = serde_json::from_str::<Value>(v) { if let Some(t) = os::ask("Your widget", q[0].as_str().unwrap_or(""), q[1].as_str().unwrap_or(""), q[2] == true) { tell(h, "answer", &t) } } } "choose" => if let Some(t) = motion::choice(h, v) { tell(h, "answer", &t) }, "notify" => { let q: Value = serde_json::from_str(v).unwrap_or_default(); tell(h, "say", &crate::lang::f("Message: {0}", format!("{}  {}", q[0].as_str().unwrap_or(""), q[1].as_str().unwrap_or("")))) } _ => {} } }
        "paste" => tell(h, "paste", &os::clipboard()), "web" => os::open(v),
        "menu" => menu(h, v, &kind),
        "save" => { let Some(Some((id, d))) = app(|a| a.with_sheet(h, |s, _| s.doc())) else { return }; let Some((id, d)) = d.map(|d| (id, d)) else { return }; match app(|a| a.store_widget(&id, &d, v == "show")).flatten() { Some(id) => { tell(h, if v == "show" { "shown" } else { "saved" }, &id); let m = app(|a| a.mine()).unwrap_or_default(); tell_kind("market", "mine", &m) } None => os::message(h, "GlassDesk", "The widget couldn't be saved.") } }
        "ask" => { let p: Vec<&str> = v.split('\u{1}').collect(); if let [key, title, label, old, many] = p[..] { if let Some(t) = os::ask(title, label, old, many == "many") { if t != old { tell(h, key, &t) } } } }
        "pick" => { let p: Vec<&str> = v.split('\u{3}').collect(); if let [key, now, l] = p[..] { let mut m = os::Menu::new(); for o in l.split('\u{1}') { if let Some((id, t)) = o.split_once('\u{2}') { m.add(t, id, id == now); } } if let Some(x) = m.show(h) { tell(h, key, &x) } } }
        "options" => { if let Some((id, v)) = v.split_once('|') { if let Some(l) = app(|a| a.set_options(id, v)) { later(l) } } }
        "tint" => { let (key, now) = v.split_once(':').unwrap_or((v, "")); if let Some(c) = os::pick_color(h, crate::code::color_of(now, true)) { tell(h, key, &format!("#{c}")) } }
        "color" => if let Some(c) = os::pick_color(h, crate::code::color_of(v, true)) { tell(h, "color", &format!("#{c}")) },
        "picture" => if let Some(p) = os::pick(h, "Pictures\0*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif\0") { match fs::read(&p).ok().and_then(|b| gfx::small_picture(&b, 900)) { Some(b) => tell(h, "picture", &base64::engine::general_purpose::STANDARD.encode(b)), None => os::message(h, "GlassDesk", "This picture can't be opened.") } },
        "target" => { let mut m = os::Menu::new(); m.add("A web page…", "web", v.starts_with("http")).add("An app or a file…", "file", false).add("A folder…", "folder", false); let t = match m.show(h).as_deref() { Some("web") => os::ask("Button", "The address of the page", if v.starts_with("http") { v } else { "https://" }, false).filter(|t| t.starts_with("https://") || t.starts_with("http://")), Some("file") => os::pick(h, "All files\0*.*\0"), Some("folder") => os::pick_folder(h), _ => None }; if let Some(t) = t { tell(h, "target", &t) } }
        "send" => { let t = v.to_string(); std::thread::spawn(move || { let r = os::post(&format!("{}submit", market::PEOPLE), t.as_bytes()); later_tell(n, "sent".into(), r.to_string()) }); }
        "export" => { let name = Design::parse(v).map(|d| d.name).unwrap_or_default(); let clean: String = name.to_lowercase().chars().map(|c| if c.is_alphanumeric() { c } else { '-' }).collect(); if let Some(p) = os::save_as(h, "GlassDesk widgets\0*.glasswidget\0", &format!("{}.glasswidget", clean.trim_matches('-')), "glasswidget") { if fs::write(&p, v).is_ok() { tell(h, "say", "Saved") } else { os::message(h, "GlassDesk", "The file couldn't be saved.") } } }
        // the marketplace
        "list" => { let (what, url) = v.split_once(':').unwrap_or((v, "")); let (what, url) = (what.to_string(), url.to_string()); let dir = app(|a| a.home.join("marketplace")).unwrap_or_default(); std::thread::spawn(move || { let f = dir.join(format!("{what}.json")); let t = match os::get(&url, &|u| u.starts_with("https://raw.githubusercontent.com/Stapc-svg/") || u.starts_with(market::PEOPLE)) { Ok(t) => { let _ = fs::create_dir_all(&dir); let _ = fs::write(&f, &t); t } Err(_) => fs::read_to_string(&f).unwrap_or_default() }; later_tell(n, format!("list:{what}"), t) }); }
        "file" => { let mut p = v.splitn(3, ':'); let (Some(id), Some(sum), Some(url)) = (p.next(), p.next(), p.next()) else { return }; let (id, sum, url) = (id.to_string(), sum.to_string(), url.to_string()); let dir = app(|a| a.home.join("marketplace")).unwrap_or_default(); std::thread::spawn(move || { let f = dir.join(format!("{id}.glasswidget")); let t = fs::read_to_string(&f).ok().filter(|t| market::sum(t) == sum).or_else(|| { let t = os::get(&url, &|u| u.starts_with("https://raw.githubusercontent.com/Stapc-svg/") || u.starts_with(market::PEOPLE)).ok()?; if market::sum(&t) == sum { let _ = fs::create_dir_all(&dir); let _ = fs::write(&f, &t); } Some(t) }); later_tell(n, format!("file:{id}"), t.unwrap_or_default()) }); }
        "agree" => { app(|a| a.cfg.set("MarketTerms", &market::TERMS.to_string())); }
        "add" => { let (old, t) = v.split_once(':').unwrap_or(("", v)); app(|a| a.store_widget(old, t, true)); let m = app(|a| a.mine()).unwrap_or_default(); tell(h, "mine", &m) }
        "show" => { app(|a| { let on = a.widget_on(v); a.show_widget(v, !on); a.touch() }); let m = app(|a| a.mine()).unwrap_or_default(); tell(h, "mine", &m) }
        "drop" => { app(|a| a.remove_widget(v)); let m = app(|a| a.mine()).unwrap_or_default(); tell(h, "mine", &m) }
        "edit" => edit(Some(v), ""), "make" => menu(h, "make", ""), "share" => menu(h, "sharemine", ""), "sharecode" => { add_code_asked(h); let m = app(|a| a.mine()).unwrap_or_default(); tell(h, "mine", &m) }
        "report" => if os::sure(h, "Marketplace", "Report this widget? Do this if it's harmful, hateful, stolen or broken.") { let id = v.to_string(); std::thread::spawn(move || { let ok = os::post(&format!("{}report", market::PEOPLE), format!("{{\"id\":\"{id}\"}}").as_bytes()) == 200; later_tell(n, "say".into(), if ok { "Thanks. It will be looked at." } else { "Couldn't send it. Try again later." }.into()) }); },
        // tidying up
        "tidy" => { let l = app(|a| a.with_sheet(h, |s, _| s.entries())).flatten().unwrap_or_default(); let p = more::places(); let (done, moved) = tidy::go(&p, &l, &mut |b| os::files(h, FO_DELETE, b, None)); app(|a| { let _ = fs::write(a.home.join("cleanup-undo.txt"), moved.iter().map(|(a, b)| format!("{a}|{b}")).collect::<Vec<_>>().join("\n")); a.sync() }); tell(h, "done", &if done == 1 { "Done. 1 file is tidy now.".to_string() } else { crate::lang::f("Done. {0} files are tidy now.", done) }) }
        "undo" => { let f = app(|a| a.home.join("cleanup-undo.txt")).unwrap_or_default(); let l: Vec<(String, String)> = fs::read_to_string(&f).unwrap_or_default().lines().filter_map(|l| l.split_once('|')).map(|(a, b)| (a.into(), b.into())).collect(); let k = tidy::undo(&l); let _ = fs::remove_file(&f); app(|a| a.sync()); tell(h, "undone", &if k == 1 { "1 file is back where it was.".to_string() } else { crate::lang::f("{0} files are back where they were.", k) }) }
        "organize" => { let l = app(|a| a.with_sheet(h, |s, _| s.entries())).flatten().unwrap_or_default(); app(|a| {
            let un = "cust.unsorted"; let off: Vec<String> = l.iter().filter(|e| !e.on).map(|e| e.path.clone()).collect();
            let mut pins: Vec<String> = a.cfg.all("pin.").into_iter().map(|x| x.1).filter(|v| !v.starts_with("cust.unsorted|")).collect(); pins.retain(|p| !off.iter().any(|o| p.split_once('|').is_some_and(|q| fence::same(&code::unescape(q.1), o)))); pins.extend(off.iter().map(|o| format!("{un}|{}", code::escape(o)))); a.cfg.set_list("pin.", &pins);
            let mut c: Vec<String> = a.cfg.all("custom.").into_iter().map(|x| x.1).filter(|x| x.trim() != un).collect(); if !off.is_empty() { c.push(un.into()); if a.cfg.text(&format!("title.{un}")).is_empty() { a.cfg.set_text(&format!("title.{un}"), "Unsorted") } } a.cfg.set_list("custom.", &c); a.cfg.set_on("ShowFences", true); a.changed("ShowFences") }); unsafe { let _ = PostMessageW(Some(h), WM_CLOSE, WPARAM(0), LPARAM(0)); } }
        // the welcome
        "keys" => news(1), "whatsnew" => news(3), "changes" => os::open("https://github.com/Stapc-svg/GlassDesk/blob/main/CHANGELOG.md"), "market" => marketplace(None), "oldcopy" => moving::open_copy(),
        "turn" => { match v { "startup" => { let on = !os::startup_on(); os::startup_set(on); app(|a| { a.cfg.set_on("_startup", on) }); } "widgets" => { app(|a| { let on = !a.cfg.on("ShowClock", true); for w in ["clock", "calendar", "system", "weather", "todo"] { a.show_widget(w, on) } }); } k => { app(|a| { let on = !a.cfg.on(k, false); a.cfg.set_on(k, on); a.changed(k) }); } } unsafe { let _ = InvalidateRect(Some(h), None, false); } }
        _ => {}
    }
}
fn add_code_asked(h: HWND) { let t = os::clipboard(); let t = if t.trim().starts_with("GLASSDESK1.") { t } else { match os::ask("Add a share code", "Paste the code someone sent you", "", true) { Some(t) => t, None => return } }; add_widget(h, Design::from_share_code(&t)) }
/// The menus of the editors and the marketplace.
fn menu(h: HWND, which: &str, kind: &str) {
    let mut m = os::Menu::new(); let n = info::builtin().len(); let mine: Vec<(String, String, bool)> = app(|a| a.designs.iter().skip(n).map(|d| (d.0.clone(), d.1.clone(), d.2.code.is_empty())).collect()).unwrap_or_default();
    match which {
        "start" => { for s in editor::STARTS { m.add(s.1, &format!("code:{}", s.0), false); } m.line().add("With blocks, no code…", "blocks:blank", false); }
        "blocks" => { for s in maker::STARTS { m.add(s.1, &format!("blocks:{}", s.0), false); } m.line().add("With code…", "code:hello", false); }
        "make" => { m.add("With blocks, no code…", "blocks:blank", false).add("With code…", "code:hello", false); }
        "mine" => { for w in &mine { m.add(&w.1, &format!("open:{}", w.0), false); } if mine.is_empty() { m.note("You haven't made a widget yet"); } }
        "sharemine" => { for w in &mine { m.add(&w.1, &format!("sharemine:{}", w.0), false); } if mine.is_empty() { m.note("Make a widget first, then share it here"); } }
        "share" => { m.add("Share this widget…", "share", false).add("Save it as a file…", "export", false); if kind == "code" { m.add("Copy the code", "copycode", false); } if app(|a| a.with_sheet(h, |s, _| s.doc()).is_some_and(|d| !d.0.is_empty())).unwrap_or(false) { m.line().add("Delete this widget…", "delete", false); } }
        _ => return,
    }
    let Some(r) = m.show(h) else { return }; let (k, v) = r.split_once(':').unwrap_or((&r, ""));
    match k {
        "code" => { if !drop_unsaved("code") { return } open("code", || Box::new(Editor::fresh(v))); } "blocks" => studio(v), "open" => edit_mine(v), "sharemine" => share(v),
        _ => { let Some(Some((id, Some(d)))) = app(|a| a.with_sheet(h, |s, _| s.doc())) else { tell(h, "say", "Fix the mistake first"); return }; match k { "share" => { let who = app(|a| a.cfg.text("GitHubUser")).unwrap_or_default(); if let Ok(d) = Design::parse(&d) { share_design(d, &who) } } "export" => perform(h, &format!("export:{d}")), "copycode" => if let Ok(d) = Design::parse(&d) { sys::copy_text(&d.code) }, "delete" => if os::sure(h, "Delete widget", "Delete this widget and everything it remembers?") { app(|a| { a.remove_widget(&id); a.sheet_gone(h) }); unsafe { let _ = DestroyWindow(h); } }, _ => {} } }
    }
}

extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        let at = || { let z = scale(h); ((lp.0 & 0xffff) as i16 as f32 / z, (lp.0 >> 16 & 0xffff) as i16 as f32 / z) };
        let ev = |v: Ev| { let r = app(|a| a.with_sheet(h, |s, e| s.on(v, e))).flatten(); if let Some((d, l)) = r { if d { let _ = InvalidateRect(Some(h), None, false); } for c in l { perform(h, &c) } } app(|a| a.sheet_pace(h)); };
        match m {
            WM_PAINT => { let mut p = PAINTSTRUCT::default(); let dc = BeginPaint(h, &mut p); if let Some(Some(px)) = app(|a| a.page(h)) { os::show(dc, &px) } let _ = EndPaint(h, &p); app(|a| a.sheet_pace(h)); }
            frames::WM_FRAME => { app(|a| a.sheet_frame(h)); frames::done(h) }
            WM_ERASEBKGND => return LRESULT(1), WM_SIZE | WM_EXITSIZEMOVE => { let _ = InvalidateRect(Some(h), None, false); }
            WM_TIMER if wp.0 == 2 => { let _ = KillTimer(Some(h), 2); app(|a| a.sheet_frame(h)); }
            // first it's written down, and then it runs: code can freeze everything
            WM_TIMER => { app(|a| a.keep_draft(h)); if !IsIconic(h).as_bool() { ev(Ev::Tick) } }
            WM_DPICHANGED => { let r = *(lp.0 as *const RECT); let _ = SetWindowPos(h, None, r.left, r.top, r.right - r.left, r.bottom - r.top, SWP_NOZORDER | SWP_NOACTIVATE); }
            WM_GETMINMAXINFO => { let z = scale(h); let s = app(|a| a.sheets.iter().find(|s| s.hwnd == h).and_then(|s| s.sheet.as_ref().map(|s| s.size()))).flatten().unwrap_or([0.0, 0.0, 400.0, 300.0]); let i = &mut *(lp.0 as *mut MINMAXINFO); i.ptMinTrackSize = POINT { x: (s[2] * z) as i32, y: (s[3] * z) as i32 }; }
            WM_MOUSEMOVE => { let (x, y) = at(); let mut t = TRACKMOUSEEVENT { cbSize: std::mem::size_of::<TRACKMOUSEEVENT>() as u32, dwFlags: TME_LEAVE, hwndTrack: h, dwHoverTime: 0 }; let _ = TrackMouseEvent(&mut t); ev(if wp.0 & 1 != 0 { Ev::Drag(x, y) } else { Ev::Over(x, y) }) }
            WM_MOUSELEAVE => ev(Ev::Leave), WM_LBUTTONDOWN => { SetCapture(h); let (x, y) = at(); ev(if wp.0 & 8 != 0 { Ev::Ctrl(x, y) } else { Ev::Down(x, y, wp.0 & 4 != 0) }) } WM_LBUTTONDBLCLK => { SetCapture(h); let (x, y) = at(); ev(Ev::Twice(x, y)) } WM_LBUTTONUP => { let _ = ReleaseCapture(); let (x, y) = at(); ev(Ev::Up(x, y)) } WM_RBUTTONUP => { let (x, y) = at(); ev(Ev::Right(x, y)) }
            WM_MOUSEWHEEL => { let mut p = POINT { x: (lp.0 & 0xffff) as i16 as i32, y: (lp.0 >> 16 & 0xffff) as i16 as i32 }; let _ = ScreenToClient(h, &mut p); let z = scale(h); ev(Ev::Wheel(p.x as f32 / z, p.y as f32 / z, -((wp.0 >> 16) as i16 as f32) / 120.0 * 72.0)) }
            WM_CHAR => { if let Some(c) = char::from_u32(wp.0 as u32) { if !c.is_control() { ev(Ev::Letter(c)) } } }
            WM_SYSKEYDOWN if matches!(wp.0, 38 | 40) => ev(Ev::Key(wp.0 as u32 | ALT, false, GetKeyState(16) < 0)),
            WM_KEYDOWN => ev(Ev::Key(wp.0 as u32, GetKeyState(17) < 0, GetKeyState(16) < 0)),
            WM_SETCURSOR if lp.0 & 0xffff == 1 => { let c = app(|a| a.sheets.iter().find(|s| s.hwnd == h).map(|s| s.cursor)).flatten().unwrap_or(0); SetCursor(LoadCursorW(None, match c { 1 => IDC_HAND, 2 => IDC_IBEAM, 3 => IDC_SIZEALL, 4 => IDC_SIZEWE, 5 => IDC_SIZENS, 6 => IDC_SIZENWSE, _ => IDC_ARROW }).ok()); return LRESULT(1) }
            WM_TOLD => { let l: Vec<(isize, String, String)> = { let mut t = TOLD.lock().unwrap(); let (mine, rest) = std::mem::take(&mut *t).into_iter().partition(|x| x.0 == h.0 as isize); *t = rest; mine }; for (_, k, v) in l { tell(h, &k, &v) } }
            WM_CLOSE => { let q = app(|a| a.sheets.iter().find(|s| s.hwnd == h).and_then(|s| s.sheet.as_ref().and_then(|s| s.unsaved()))).flatten(); if q.is_some_and(|q| !os::sure(h, "GlassDesk", &q)) { return LRESULT(0) } app(|a| a.sheet_gone(h)); let _ = DestroyWindow(h); }
            WM_DESTROY => { let _ = KillTimer(Some(h), 1); let _ = KillTimer(Some(h), 2); frames::stop(h) }
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
