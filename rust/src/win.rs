//! The app on Windows: a window for every panel and widget, the tray icon, and everything that happens when you click.
use crate::{cfg::Cfg, code::{self, Design, Net, Widget, World}, fence::{self, Fence, Hit, Icons, Kind, Look, Tile}, gfx::{self, Canvas}, glass::{self, Back, Wall}, info, os};
use serde_json::{json, Value};
use std::{cell::RefCell, collections::{HashMap, HashSet}, fs, path::PathBuf, rc::Rc, sync::{atomic::Ordering, mpsc, Arc, Mutex}, time::{Duration, Instant, SystemTime}};
use tiny_skia::Pixmap;
use windows::{core::*, Win32::{Foundation::*, Graphics::Gdi::*, System::{Com::IDataObject, Ole::*, SystemServices::MODIFIERKEYS_FLAGS}, UI::{Controls::WM_MOUSELEAVE, Input::KeyboardAndMouse::*, Shell::*, WindowsAndMessaging::*}}};

mod bar;
mod dockwin;
mod extra;
mod guard;
mod live;
mod more;
mod moving;
pub use moving::move_in;
mod notes;
mod sheets;
mod side;
mod frames;
mod motion;
mod over;
mod popup;
mod settings;
use crate::shell;

const PAD: f32 = 16.0; // room around a panel for its shadow
const WM_NET: u32 = WM_APP + 1;
const WM_ICONS: u32 = WM_APP + 2;
const WM_TRAY: u32 = WM_APP + 3;
const WM_INDEX: u32 = WM_APP + 5;
const WM_DO: u32 = WM_APP + 7;
const WM_SYS: u32 = WM_APP + 6;
pub const WM_SETTINGS: u32 = WM_APP + 4; // GlassDesk was started a second time
static PEEK: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);
/// Panels may come in front of other windows when you click them.
static ABOVE: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);
/// The mouse is on the corner that makes a widget bigger.
static CORNER: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);

enum Body { Fence(Fence), Widget(Box<Widget>) }
struct Win { hwnd: HWND, id: String, body: Body, x: i32, y: i32, s: f32, next: Instant, hand: bool, roll: bool, go: motion::Go }
impl Win {
    fn size(&self) -> (f32, f32) { match &self.body { Body::Fence(f) => (f.w, f.height()), Body::Widget(w) => if self.roll { (w.d.w.min(230.0), 44.0) } else { (w.d.w, w.d.h) } } }
    fn rect(&self) -> RECT { let (w, h) = self.size(); RECT { left: self.x, top: self.y, right: self.x + (w * self.s) as i32, bottom: self.y + (h * self.s) as i32 } }
    /// From a place in the window to a place on the panel, in points.
    fn at(&self, lp: LPARAM) -> (f32, f32) { let (x, y) = xy(lp); (x as f32 / self.s - PAD, y as f32 / self.s - PAD) }
}
fn xy(lp: LPARAM) -> (i32, i32) { ((lp.0 & 0xffff) as i16 as i32, (lp.0 >> 16 & 0xffff) as i16 as i32) }

/// What the mouse button is doing right now.
enum Press { None, Move { id: String, dx: i32, dy: i32, from: (i32, i32), moved: bool }, Size { id: String, right: bool, bottom: bool }, Tile { id: String, i: usize, from: (i32, i32) }, Tap { id: String, x: f32, y: f32, from: (i32, i32) }, /** something in a widget is on the mouse */ Pull { id: String } }

// ---------- data from the internet for widgets ----------
struct Entry { data: Option<String>, error: Option<String>, at: Option<Instant>, busy: bool, fails: u32 }
/// After how many seconds to try again when something can't be loaded. Soon at first: when Windows starts, Wi-Fi comes a moment later than GlassDesk. A site that says "too often" isn't answered by asking again every minute.
fn wait_for(fails: u32, error: &str) -> f32 { if error.contains("403") || error.contains("429") { 900.0 } else { [5.0, 10.0, 20.0, 40.0, 60.0][fails.clamp(1, 5) as usize - 1] } }
type Answers = Arc<Mutex<Vec<(String, std::result::Result<String, String>)>>>;
struct Shot { pic: Option<Rc<Pixmap>>, at: Option<Instant>, busy: bool, fails: u32 }
type Shots = Arc<Mutex<Vec<(String, Option<Pixmap>)>>>;
struct WinNet { main: isize, all: RefCell<HashMap<String, Entry>>, answers: Answers, pics: RefCell<HashMap<String, Shot>>, shots: Shots }
impl WinNet {
    fn fetch(&self, url: &str, sites: Vec<String>, ours: bool) {
        let (u, out, main) = (url.to_string(), self.answers.clone(), self.main);
        std::thread::spawn(move || {
            let r = os::get(&u, &|x| code::site_allowed(x, &sites) && (ours || !os::private(x)));
            out.lock().unwrap().push((u, r));
            unsafe { let _ = PostMessageW(Some(HWND(main as *mut _)), WM_NET, WPARAM(0), LPARAM(0)); }
        });
    }
    /// The same for a picture. It's made small enough for a widget before anyone draws it.
    fn fetch_picture(&self, url: &str, sites: Vec<String>) {
        let (u, out, main) = (url.to_string(), self.shots.clone(), self.main);
        std::thread::spawn(move || {
            let p = os::get_bytes(&u, &|x| code::site_allowed(x, &sites) && !os::private(x), 8 << 20).ok().and_then(|b| gfx::decode_turned(&b)).map(|p| { let k = 1000.0 / p.width().max(p.height()) as f32; if k >= 1.0 { p } else { gfx::shrink(&p, 0, 0, p.width(), p.height(), ((p.width() as f32 * k) as u32).max(1), ((p.height() as f32 * k) as u32).max(1)) } });
            out.lock().unwrap().push((u, p)); unsafe { let _ = PostMessageW(Some(HWND(main as *mut _)), WM_NET, WPARAM(0), LPARAM(0)); }
        });
    }
    fn picture(&self, url: &str, seconds: f32, sites: &[String]) -> Option<Rc<Pixmap>> {
        let mut all = self.pics.borrow_mut(); if all.len() > 60 { all.retain(|_, e| e.busy || e.at.is_some_and(|t| t.elapsed().as_secs() < 600)) }
        let e = all.entry(url.into()).or_insert(Shot { pic: None, at: None, busy: false, fails: 0 }); let wait = if e.fails > 0 { wait_for(e.fails, "") } else { seconds.max(30.0) };
        if !e.busy && e.at.is_none_or(|t| t.elapsed().as_secs_f32() >= wait) { e.busy = true; self.fetch_picture(url, sites.to_vec()) } e.pic.clone()
    }
}
/// One widget's own view of the internet: only the sites in its list.
struct Sites { net: Rc<WinNet>, sites: Vec<String> }
impl Net for Sites {
    fn load(&self, url: &str, seconds: f32) -> Option<String> {
        let mut all = self.net.all.borrow_mut();
        if all.len() > 300 { all.retain(|_, e| e.busy || e.at.is_some_and(|t| t.elapsed().as_secs() < 3600)) }
        let e = all.entry(url.into()).or_insert(Entry { data: None, error: None, at: None, busy: false, fails: 0 });
        let wait = match &e.error { Some(x) => wait_for(e.fails, x), None => seconds.max(30.0) };
        if !e.busy && e.at.is_none_or(|t| t.elapsed().as_secs_f32() >= wait) { e.busy = true; self.net.fetch(url, self.sites.clone(), false) }
        e.data.clone()
    }
    fn error(&self, url: &str) -> Option<String> { self.net.all.borrow().get(url).and_then(|e| e.error.clone()) }
    fn picture(&self, url: &str, seconds: f32) -> Option<Rc<Pixmap>> { self.net.picture(url, seconds, &self.sites) }
}

struct App {
    cfg: Cfg, home: PathBuf, main: HWND, wins: Vec<Win>, press: Press, look: Look, dark: bool, hidden: bool,
    icons: Icons, asked: HashSet<String>, icon_tx: mpsc::Sender<(String, i32)>, icon_rx: Arc<Mutex<Vec<(String, Option<Pixmap>)>>>,
    wall: Wall, wall_key: (String, Option<SystemTime>), /** goes up with every new wallpaper */ wall_new: u32, backs: RefCell<Vec<(String, Instant, Back)>>, net: Rc<WinNet>, stats: os::Stats, drives: Vec<Value>, music: Value, forecast: Value, weather_error: String, weather_next: Instant, /** how often in a row the weather couldn't be loaded */ weather_fails: u32, /** which way of writing the city it looks for now, and the place from before */ city_try: usize, city_old: Option<(String, String, String)>,
    desktops: Vec<PathBuf>, stamp: Vec<Option<SystemTime>>, designs: Vec<(String, String, Design)>, ticks: u64, shown: Option<settings::Shown>, taken: Vec<String>, peek: bool, photo: (Option<Rc<Pixmap>>, usize), photo_next: Instant, events: Vec<info::Event>, events_next: Instant, feeds: Vec<(String, Vec<info::Event>)>, calendar_error: bool, calendar_fails: u32, flip: Option<(String, usize)>, sheets: Vec<sheets::Open>, game: bool, wall_next: Instant, wall_mode: Option<bool>, update: Option<more::Update>, clean_asked: bool, closing: bool, scenes: Vec<(String, String, Rc<Pixmap>)>, side: Vec<(String, Box<Widget>, Instant)>, stacks: Vec<Vec<String>>, dock: Option<dockwin::Shown>, over: Option<over::Shown>, index: Rc<crate::views::Index>, index_at: Option<Instant>, used: HashMap<String, u32>, clips: Vec<String>, pics: HashMap<String, Option<Rc<Pixmap>>>, awake: bool, spot: &'static str, bar: Option<bar::Shown>, bar_ticks: u64, tray_apps: Vec<bar::Tray>, names: RefCell<HashMap<String, String>>, corner: (usize, Instant, bool), round: Vec<HWND>, todo: Vec<String>, /** what widgets want to do without a click */ wishes: Vec<(String, String)>, /** when each widget sent its last message */ told: HashMap<String, Instant>,
}
thread_local! { static APP: RefCell<Option<App>> = const { RefCell::new(None) }; }
/// Everything goes through here. When Windows calls us in the middle of something, there's nothing to do (None).
fn app<R>(f: impl FnOnce(&mut App) -> R) -> Option<R> { APP.with(|a| a.try_borrow_mut().ok().and_then(|mut a| a.as_mut().map(f))) }

/// Things to do after the app is let go again, because they open windows of their own.
enum Later { Nothing, Stack(String, String), Turn(String, usize), Open(String), Drag(HWND, Vec<String>), Menu(String, Option<usize>), Acts(Vec<(String, String)>) }

/// Gives Windows its desktop icons and its taskbar back, whatever happened.
pub fn restore(home: &std::path::Path) { os::desktop_icons(true); dockwin::give_back(home) }
/// `again`: why it had to start again by itself, or nothing.
pub fn run(home: PathBuf, hello: bool, moved: bool, again: &str) {
    let seen = hello; let hello = hello && !home.join("settings.ini").exists();
    unsafe {
        let _ = windows::Win32::UI::HiDpi::SetProcessDpiAwarenessContext(windows::Win32::UI::HiDpi::DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        let _ = OleInitialize(None);
        let me = os::GetModuleHandle();
        let c = WNDCLASSW { lpfnWndProc: Some(main_proc), hInstance: me, lpszClassName: w!("GlassDeskRust"), hIcon: os::app_icon(), ..Default::default() };
        RegisterClassW(&c);
        let c = WNDCLASSW { lpfnWndProc: Some(panel_proc), hInstance: me, lpszClassName: w!("GlassDeskPanel"), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), style: CS_DBLCLKS, ..Default::default() };
        RegisterClassW(&c);
        let Ok(main) = CreateWindowExW(WS_EX_TOOLWINDOW, w!("GlassDeskRust"), w!("GlassDesk"), WS_POPUP, 0, 0, 0, 0, None, None, Some(me), None) else { return };
        // if anything goes wrong, Windows gets its desktop icons back
        let hook = std::panic::take_hook();
        let (log, back) = (home.join("error.log"), home.clone()); let (me, born) = (std::thread::current().id(), Instant::now());
        std::panic::set_hook(Box::new(move |i| { let _ = fs::write(&log, format!("{i}")); if std::thread::current().id() == me { os::desktop_icons(true); dockwin::give_back(&back); if born.elapsed().as_secs() > 30 { guard::again("crash"); } } hook(i) }));
        guard::read(&home); guard::watch(home.clone(), main.0 as isize);

        let _ = os::OWN.set(popup::show); let a = App::new(home, main);
        APP.with(|x| *x.borrow_mut() = Some(a));
        app(|a| { a.monitors(); a.wallpaper(); a.colors(); a.dock_apply(); a.bar_apply(); a.sync(); a.tray(NIM_ADD); a.keys(); a.corners_apply(); ABOVE.store(!a.cfg.on("KeepBehindWindows", true), Ordering::Relaxed); }); side::listen();
        SetTimer(Some(main), 2, 100, None); let _ = windows::Win32::System::DataExchange::AddClipboardFormatListener(main);
        os::music_thread();
        SetTimer(Some(main), 1, 1000, None);
        if moved { app(|a| a.settle()); }
        app(|a| a.enliven());
        match again { "" => {} "frozen" => { app(|a| a.balloon("GlassDesk", "A widget froze GlassDesk, so it started again without it.")); } _ => { app(|a| a.balloon("GlassDesk", "Something went wrong, so GlassDesk started again.")); } }
        sheets::drafts();
        // the first time, after the C# version, or once after an update with something big. Not while Windows starts
        let news = seen && app(|a| { let n = a.cfg.text("News") != crate::news::ABOUT; if n { a.cfg.set_text("News", crate::news::ABOUT) } n }) == Some(true);
        if hello || moved || news { app(|a| a.todo.push(if moved { "gd:moved" } else if hello { "gd:welcome" } else { "gd:news" }.into())); let _ = PostMessageW(Some(main), WM_DO, WPARAM(0), LPARAM(0)); }
        // tests can ask for something to open right away
        if std::env::var_os("GLASSDESK_HOME").is_some_and(|h| !h.is_empty()) { if let Ok(d) = std::env::var("GLASSDESK_DO") { app(|a| a.todo.extend(d.split(';').filter(|x| !x.is_empty()).map(str::to_string))); let _ = PostMessageW(Some(main), WM_DO, WPARAM(0), LPARAM(0)); } }
        let mut m = MSG::default();
        while GetMessageW(&mut m, None, 0, 0).as_bool() { let _ = TranslateMessage(&m); DispatchMessageW(&m); }
        app(|a| { a.save(true); a.tray(NIM_DELETE); dockwin::give_back(&a.home); });
        os::desktop_icons(true);
    }
}

impl App {
    fn new(home: PathBuf, main: HWND) -> App {
        let mut cfg = Cfg::open(&home, None);
        glass::one_look(&mut cfg); crate::lang::choose(&cfg); let dark = Self::is_dark(&cfg);
        let (tx, rx) = mpsc::channel::<(String, i32)>();
        let out: Arc<Mutex<Vec<(String, Option<Pixmap>)>>> = Default::default();
        let (o, h) = (out.clone(), main.0 as isize);
        std::thread::spawn(move || {
            unsafe { let _ = OleInitialize(None); }
            for (p, s) in rx { let i = match p.strip_prefix("dock:") { Some(f) => dock_picture(f, s), None => os::icon(p.strip_prefix("over:").unwrap_or(&p), s) }; o.lock().unwrap().push((p, i)); unsafe { let _ = PostMessageW(Some(HWND(h as *mut _)), WM_ICONS, WPARAM(0), LPARAM(0)); } }
        });
        let desktops = [&FOLDERID_Desktop, &FOLDERID_PublicDesktop].iter().filter_map(|f| os::folder(f)).filter(|p| p.is_dir()).collect();
        let mut a = App { look: Look::from(&cfg, dark), cfg, home, main, wins: vec![], press: Press::None, dark, hidden: false, icons: HashMap::new(), asked: HashSet::new(), icon_tx: tx, icon_rx: out, wall: Wall::color([20.0, 24.0, 40.0, 1.0]), wall_key: Default::default(), wall_new: 0, backs: Default::default(),
            net: Rc::new(WinNet { main: main.0 as isize, all: Default::default(), answers: Default::default(), pics: Default::default(), shots: Default::default() }), stats: Default::default(), drives: os::drives(), music: Value::Null, forecast: Value::Null, weather_error: String::new(), weather_next: Instant::now(), weather_fails: 0, city_try: 0, city_old: None, desktops, stamp: vec![], designs: vec![], ticks: 0, shown: None, taken: vec![], peek: false, photo: (None, 0), photo_next: Instant::now(), events: vec![], events_next: Instant::now(), feeds: vec![], calendar_error: false, calendar_fails: 0, flip: None, sheets: vec![], game: false, wall_next: Instant::now() + Duration::from_secs(20), wall_mode: None, update: None, clean_asked: false, closing: false, scenes: vec![], side: vec![], stacks: vec![], dock: None, over: None, index: Default::default(), index_at: None, used: HashMap::new(), clips: vec![], pics: HashMap::new(), awake: false, spot: "", bar: None, bar_ticks: 0, tray_apps: vec![], names: Default::default(), corner: (usize::MAX, Instant::now(), false), round: vec![], todo: vec![], wishes: vec![], told: HashMap::new() };
        a.used = fs::read_to_string(a.home.join("used.json")).ok().and_then(|t| serde_json::from_str(&t).ok()).unwrap_or_default();
        // the C# version looked for "Kiryat" when it didn't find "Kiryat Yam", and kept the wrong place: it's looked up once more
        if a.cfg.get("CityCheck").is_none() { a.cfg.set("CityCheck", "1"); let (x, y) = (a.cfg.text("WeatherLat"), a.cfg.text("WeatherLon")); if !x.is_empty() && a.cfg.text("WeatherCity").trim().contains([' ', '-', ',']) { a.city_old = Some((x, y, a.cfg.text("WeatherPlace"))); a.cfg.remove("WeatherLat"); a.cfg.remove("WeatherLon") } }
        a.mark_moved();
        a.stats.tick(true);
        a.read_designs();
        a
    }
    fn is_dark(c: &Cfg) -> bool { match c.get("Theme").unwrap_or("Auto").trim() { "Dark" => true, "Light" => false, _ => os::dark_mode() } }
    fn owner(&self) -> HWND { self.main }
    /// The small question window has the same colors.
    fn colors(&self) { os::DARK.store(self.dark, Ordering::Relaxed); *os::ACCENT.lock().unwrap() = self.look.accent; let p = self.look.page(); *os::PAGE.lock().unwrap() = [p.back, p.side]; }

    fn tray(&self, what: NOTIFY_ICON_MESSAGE) {
        let mut n = NOTIFYICONDATAW { cbSize: std::mem::size_of::<NOTIFYICONDATAW>() as u32, hWnd: self.main, uID: 1, uFlags: NIF_ICON | NIF_MESSAGE | NIF_TIP, uCallbackMessage: WM_TRAY, hIcon: os::app_icon(), ..Default::default() };
        for (d, s) in n.szTip.iter_mut().zip("GlassDesk".encode_utf16()) { *d = s }
        unsafe { let _ = Shell_NotifyIconW(what, &n); }
    }
    fn balloon(&self, title: &str, text: &str) {
        let mut n = NOTIFYICONDATAW { cbSize: std::mem::size_of::<NOTIFYICONDATAW>() as u32, hWnd: self.main, uID: 1, uFlags: NIF_INFO, ..Default::default() };
        for (d, s) in n.szInfoTitle.iter_mut().zip(crate::lang::t(title).encode_utf16().take(62)) { *d = s }
        for (d, s) in n.szInfo.iter_mut().zip(crate::lang::t(text).encode_utf16().take(254)) { *d = s }
        unsafe { let _ = Shell_NotifyIconW(NIM_MODIFY, &n); }
    }

    // ---------- which windows there should be ----------
    fn widget_on(&self, id: &str) -> bool {
        // the names of these settings are the C# app's
        match extra::NAMES.iter().find(|n| n.0 == id) { Some(n) => self.cfg.on(n.1, n.2), None => self.cfg.on(&format!("mywidget.{id}"), false) }
    }
    fn show_widget(&mut self, id: &str, on: bool) {
        match extra::NAMES.iter().find(|n| n.0 == id) { Some(n) => self.cfg.set_on(n.1, on), None => self.cfg.set_on(&format!("mywidget.{id}"), on) }
        if on { if let Some(d) = self.designs.iter().find(|d| d.0 == id) { guard::forgive(&self.home, &d.2) } }
        match id { "photos" => self.photo_next = Instant::now(), "music" => os::COVER_NEW.store(os::COVER.lock().unwrap().is_some(), Ordering::Relaxed), _ => {} }
        self.sync();
    }
    fn read_designs(&mut self) {
        self.designs = info::builtin();
        let Ok(d) = fs::read_dir(self.home.join("widgets")) else { return };
        let mut l: Vec<_> = d.flatten().map(|f| f.path()).filter(|p| p.extension().is_some_and(|e| e == "glasswidget")).filter_map(|p| Some((p.file_stem()?.to_string_lossy().into_owned(), Design::parse(&fs::read_to_string(&p).ok()?).ok()?))).collect();
        l.sort_by_key(|x| x.1.name.to_lowercase());
        self.designs.extend(l.into_iter().map(|(id, d)| (id, d.name.clone(), d)));
    }
    /// Opens and closes windows so they match the settings and the files on the desktop.
    fn sync(&mut self) {
        let fences = self.cfg.on("ShowFences", false);
        self.stamp = self.watch();
        let empty = self.cfg.on("HideEmptyFences", true);
        let mut groups: Vec<fence::Group> = if fences { fence::organize(&self.cfg, &self.desktops, true).into_iter().filter(|g| !g.items.is_empty() || g.kind != Kind::Category || !empty).collect() } else { vec![] };
        // the ones that live in the dock open from there
        let docked: Vec<String> = if self.dock.is_some() || self.cfg.on("DockOn", false) { self.cfg.all("dockfence.").into_iter().map(|x| x.0).collect() } else { vec![] };
        groups.retain(|g| !docked.contains(&g.id));
        let mut want: Vec<String> = self.designs.iter().map(|d| d.0.clone()).filter(|id| self.widget_on(id)).collect();
        let behind = { let here: HashSet<String> = want.iter().cloned().chain(groups.iter().map(|g| g.id.clone())).collect(); self.stack_up(&|id| here.contains(id)) };
        want.retain(|id| !behind.contains(id)); groups.retain(|g| !behind.contains(&g.id));
        if self.wants_sharp() != self.wall.sharp.is_some() && self.wall.soft.width() > 8 { self.wall_key.0 = "?".into(); self.wallpaper() }
        self.wins.retain(|w| { let keep = w.id == "pop" || match &w.body { Body::Fence(_) => groups.iter().any(|g| g.id == w.id) , Body::Widget(_) => want.contains(&w.id) }; if !keep { unsafe { let _ = RevokeDragDrop(w.hwnd); let _ = DestroyWindow(w.hwnd); } } keep });
        let mut grown = vec![];
        for w in self.wins.iter_mut().filter(|w| w.id != "pop") { if let Body::Fence(f) = &mut w.body { if let Some(i) = groups.iter().position(|g| g.id == f.id) {
            // a panel you haven't resized yourself always fits its files
            let (fits, old) = ((f.h - f.natural()).abs() < 1.0, f.h);
            f.update(groups.remove(i), &self.cfg);
            if fits { f.h = f.natural(); f.clamp(); if f.h != old { grown.push(w.id.clone()) } }
        } } }
        for id in &grown { if self.cfg.rect(id).is_some() { self.keep(id) } }
        if !grown.is_empty() && matches!(self.press, Press::None) { self.reflow() }
        for g in groups { let f = Fence::new(g, &self.cfg); self.make(f.id.clone(), Body::Fence(f)) }
        for id in want {
            if self.wins.iter().any(|w| w.id == id) { continue }
            let Some(w) = self.fresh(&id) else { continue };
            self.make(id, Body::Widget(Box::new(w)));
        }
        os::desktop_icons(!self.icons_away()); self.dock_inside();
        self.wants();
        for i in 0..self.wins.len() { self.paint(i) }
        self.touch();
    }
    /// Makes a widget's window again, for another size. It stays where it is.
    fn again(&mut self, id: &str) { if let Some(i) = self.by(id) { self.save(false); let w = self.wins.remove(i); unsafe { let _ = DestroyWindow(w.hwnd); } self.scenes.retain(|s| s.0 != id) } self.sync(); if self.cfg.rect(id).is_none() { self.reflow(); self.redraw() } else { self.keep(id) } }
    fn data(&self, id: &str) -> PathBuf { self.home.join("widgets").join(format!("{id}.data")) }
    fn make(&mut self, id: String, mut body: Body) {
        let left = matches!(body, Body::Fence(_));
        let saved = self.cfg.rect(&id).filter(|r| os::on_a_screen(RECT { left: r[0] + 20, top: r[1] + 10, right: r[0] + r[2].max(60) - 20, bottom: r[1] + 40 }));
        let zoom = self.cfg.num(&format!("zoom.{id}"), 100.0).clamp(60.0, 220.0) as f32 / 100.0;
        let ui = self.cfg.num("UiScale", 100.0).clamp(80.0, 150.0) as f32 / 100.0;
        let (px, py) = saved.map_or((0, 0), |r| (r[0], r[1]));
        let s = os::scale_at(px, py) * ui * if left { 1.0 } else { zoom };
        if let (Body::Fence(f), Some(r)) = (&mut body, saved) { f.w = (r[2] as f32 / s).max(170.0); if !f.rolled { f.h = (r[3] as f32 / s).max(110.0) } f.clamp() }
        let mut w = Win { hwnd: HWND::default(), id: id.clone(), body, x: px, y: py, s, next: Instant::now(), hand: false, roll: !left && self.cfg.on(&format!("col.{id}"), false), go: Default::default() };
        if saved.is_none() { let (x, y) = self.free(&w, left); w.x = x; w.y = y }
        let me = os::GetModuleHandle();
        let name = match &w.body { Body::Fence(f) => f.caption.clone(), Body::Widget(q) => q.d.name.clone() };
        unsafe {
            w.hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, w!("GlassDeskPanel"), PCWSTR(os::w(&name).as_ptr()), WS_POPUP, w.x, w.y, 10, 10, None, None, Some(me), None).unwrap_or_default();
            // owned by the desktop, so "Show desktop" (Win + D) leaves it there
            if let Ok(p) = FindWindowW(w!("Progman"), None) { SetWindowLongPtrW(w.hwnd, GWLP_HWNDPARENT, p.0 as isize); }
            if left { let t: IDropTarget = Drop { hwnd: w.hwnd, ok: Default::default() }.into(); let _ = RegisterDragDrop(w.hwnd, &t); }
            if !self.hidden { let _ = SetWindowPos(w.hwnd, Some(HWND_BOTTOM), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); }
        }
        self.wins.push(w);
    }
    /// Panels you haven't moved yourself line up again, so none covers another.
    fn reflow(&mut self) {
        let (kept, loose): (Vec<Win>, Vec<Win>) = std::mem::take(&mut self.wins).into_iter().partition(|w| w.id == "pop" || self.cfg.rect(&w.id).is_some());
        self.wins = kept;
        for mut w in loose { (w.x, w.y) = self.free(&w, matches!(w.body, Body::Fence(_))); self.wins.push(w) }
    }
    fn drop_panel(&mut self, id: &str) {
        let l: Vec<String> = self.cfg.all("custom.").into_iter().map(|x| x.1).filter(|x| x.trim() != id).collect(); self.cfg.set_list("custom.", &l);
        let l: Vec<String> = self.cfg.all("folder.").into_iter().map(|x| x.1).filter(|x| format!("folder.{}", fence::hash(&code::unescape(x))) != id).collect(); self.cfg.set_list("folder.", &l);
        self.sync(); self.touch()
    }
    /// The keys that work everywhere in Windows. The ones another app already has are remembered, so the settings can say it.
    fn keys(&mut self) {
        self.taken.clear();
        // Spotlight: Win + Space, or Ctrl + Shift + Space when Windows keeps that one for itself
        unsafe {
            for n in 5..=9 { let _ = UnregisterHotKey(Some(self.main), n); } let r = |n, k, vk| RegisterHotKey(Some(self.main), n, k | MOD_NOREPEAT, vk).is_ok(); let ca = MOD_CONTROL | MOD_ALT;
            self.spot = if !self.cfg.on("SpotlightOn", true) { "" } else if r(5, MOD_WIN, 0x20) { "Win + Space" } else if r(5, MOD_CONTROL | MOD_SHIFT, 0x20) { "Ctrl + Shift + Space" } else { "" };
            if self.cfg.on("SearchHotkey", true) && !r(6, ca, 0x46) { self.taken.push("Ctrl + Alt + F".into()) } if !r(7, ca, 0x4C) { self.taken.push("Ctrl + Alt + L".into()) } if !r(8, ca, 0x26) { self.taken.push("Ctrl + Alt + ↑".into()) } if self.cfg.on("CycleKey", true) { r(9, MOD_WIN, 0xC0); }
        }
        for (n, k, vk, name) in [(1, "Hotkey", 0x47, "Ctrl + Alt + G"), (2, "PeekHotkey", 0x20, "Ctrl + Alt + Space")] {
            unsafe { let _ = UnregisterHotKey(Some(self.main), n); if self.cfg.on(k, true) && RegisterHotKey(Some(self.main), n, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, vk).is_err() { self.taken.push(name.into()) } }
        }
    }
    /// Brings everything in front of the open windows for a moment.
    fn peek(&mut self, on: bool) {
        if on == self.peek { return }
        if on && self.hidden { self.hide(false) }
        self.peek = on; PEEK.store(true, Ordering::Relaxed);
        let keep = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE;
        unsafe {
            for w in &self.wins { let _ = SetWindowPos(w.hwnd, Some(if on { HWND_TOPMOST } else { HWND_NOTOPMOST }), 0, 0, 0, 0, keep); }
            if on { let _ = RegisterHotKey(Some(self.main), 3, HOT_KEY_MODIFIERS(0), 27); return }
            let _ = UnregisterHotKey(Some(self.main), 3); PEEK.store(false, Ordering::Relaxed);
            for w in &self.wins { let _ = SetWindowPos(w.hwnd, Some(HWND_BOTTOM), 0, 0, 0, 0, keep); }
        }
    }
    fn scale_of(&self, w: &Win) -> f32 { os::scale_at(w.x, w.y) * self.cfg.num("UiScale", 100.0).clamp(80.0, 150.0) as f32 / 100.0 * if matches!(w.body, Body::Fence(_)) { 1.0 } else { self.cfg.num(&format!("zoom.{}", w.id), 100.0).clamp(60.0, 220.0) as f32 / 100.0 } }
    fn rescale(&mut self) { self.pop_close(); for i in 0..self.wins.len() { self.wins[i].s = self.scale_of(&self.wins[i]) } self.reflow(); self.wants(); self.redraw() }
    fn redraw(&mut self) { if !self.hidden { for i in 0..self.wins.len() { self.draw(i) } } }
    /// When Windows Explorer starts again, the windows it owned are gone. This makes them again.
    fn revive(&mut self) {
        if unsafe { FindWindowW(w!("Progman"), None) }.is_err() { return }
        let (ok, gone): (Vec<Win>, Vec<Win>) = std::mem::take(&mut self.wins).into_iter().partition(|w| unsafe { IsWindow(Some(w.hwnd)) }.as_bool());
        self.wins = ok;
        for w in gone { self.make(w.id, w.body) }
        self.sync();
    }
    /// The first free place: panels fill the screen from the left, widgets from the right.
    fn free(&self, w: &Win, left: bool) -> (i32, i32) {
        let (sc, mut wa) = os::screen_at(0, 0); let (dl, dr, db) = self.dock_room();
        wa.top = wa.top.max(sc.top + self.bar_height()); wa.left = wa.left.max(sc.left + dl); wa.right = wa.right.min(sc.right - dr); wa.bottom = wa.bottom.min(sc.bottom - db);
        let (sw, sh) = w.size();
        let (cw, ch, gap) = ((sw * w.s) as i32, (sh * w.s) as i32, (20.0 * w.s) as i32);
        let col = ((if left { 372.0 } else { 320.0 }) * w.s) as i32 + gap;
        for c in 0..12 {
            let x = if left { wa.left + gap + c * col } else { wa.right - gap - cw - c * col };
            if x < wa.left || x + cw > wa.right { break }
            let mut y = wa.top + gap;
            while y + ch <= wa.bottom {
                let r = RECT { left: x - gap / 2, top: y - gap / 2, right: x + cw + gap / 2, bottom: y + ch + gap / 2 };
                match self.wins.iter().map(|o| o.rect()).filter(|o| o.left < r.right && o.right > r.left && o.top < r.bottom && o.bottom > r.top).map(|o| o.bottom).max() { Some(b) => y = b + gap, None => return (x, y) }
            }
        }
        let n = self.wins.len() as i32 * 24 % 300;
        (wa.left + gap + n, wa.top + gap + n)
    }

    // ---------- drawing ----------
    fn world(&self) -> World {
        let c = &self.cfg;
        let cd = (!c.text("CountdownTitle").is_empty() && c.text("CountdownDate").len() == 10).then(|| json!({ "title": c.text("CountdownTitle"), "date": c.text("CountdownDate") }));
        let w = &self.forecast;
        let mut z = World { dark: self.dark, clock24: c.on("Clock24", true), sample: false, still: !motion::ON.load(Ordering::Relaxed), now: None, system: self.stats.system(&self.drives), music: self.music.clone(),
            weather: if w.is_null() { Value::Null } else { json!({ "temp": w["temp"], "high": w["high"], "low": w["low"], "city": w["city"], "text": w["text"], "code": w["code"], "day": w["day"] }) },
            cfg: json!({ "seconds": c.on("ShowSeconds", false), "todo": c.get("TodoText").map(code::unescape).unwrap_or_else(|| format!("[ ] {}\n[ ] {}", crate::lang::plain("Click the circle when it's done"), crate::lang::plain("Click + to add your own"))), "notes": c.text("NotesText"), "countdown": cd, "city": c.text("WeatherCity"), "weatherError": self.weather_error, "forecast": w, "drives": if c.on("AllDrives", true) { &self.drives[..] } else { &self.drives[..self.drives.len().min(1)] }, "week": crate::lang::t("Week {0}"), "first": crate::lang::FIRST.load(Ordering::Relaxed), "letters": crate::lang::names().map(|n| n.letters.clone()), "net": self.stats.net(), "focusMin": c.num("FocusMinutes", 25.0), "breakMin": c.num("BreakMinutes", 5.0) }) };
        self.more(&mut z.cfg); z
    }
    /// Where a box is on its screen, and how big that screen is.
    fn on_screen(r: RECT) -> ((f32, f32), [f32; 4]) { let (m, _) = os::screen_at((r.left + r.right) / 2, (r.top + r.bottom) / 2); (((m.right - m.left) as f32, (m.bottom - m.top) as f32), [(r.left - m.left) as f32, (r.top - m.top) as f32, (r.right - r.left) as f32, (r.bottom - r.top) as f32]) }
    /// The blurred wallpaper behind a piece of the desktop.
    fn glass(&self, r: RECT) -> Pixmap { let (m, r) = Self::on_screen(r); self.wall.blurred(m, r) }
    /// The glass for a piece of the desktop, in the kind and color of this look. It's kept for a few seconds, because most things draw themselves again soon.
    fn back(&self, r: RECT, l: &Look, radius: f32, s: f32) -> Back {
        let key = format!("{r:?}{radius}{s}{:?}{:?}{}{}{}", l.glass, l.ends, l.tint, l.dark, self.wall_new); let now = Instant::now();
        if let Some(b) = self.backs.borrow_mut().iter_mut().find(|b| b.0 == key) { b.1 = now; return b.2.clone() }
        let (m, q) = Self::on_screen(r); let b = self.wall.back(m, q, l, radius * s, s, false); if matches!(self.press, Press::Move { .. } | Press::Size { .. }) { return b } let mut k = self.backs.borrow_mut(); if k.len() > 20 { k.remove(0); } k.push((key, now, b.clone())); b
    }
    fn paint(&mut self, i: usize) { if !self.hidden { self.run(i); self.draw(i); self.pace(i) } }
    /// Runs a widget again, and draws it only if it looks different now.
    fn refresh(&mut self, i: usize) { self.run(i); if matches!(&self.wins[i].body, Body::Widget(x) if x.changed) { self.draw(i) } self.pace(i) }
    /// What one widget may know: the PC, and its own look.
    fn world_for(&self, i: usize) -> World { let mut w = self.world(); let id = &self.wins[i].id; if id == "pop" { w.cfg["same"] = json!(true) } else { let look = self.look_of(id); w.cfg["look"] = json!(look); w.cfg["same"] = json!(look == "same"); w.cfg["scene"] = json!(self.scene_of(id)); } w }
    fn run(&mut self, i: usize) {
        if let Body::Widget(x) = &self.wins[i].body {
            // the code works with the colors of its glass, so it has to have some before it runs for the first time
            if x.glass.is_none() { let g = self.plain_glass(i); if let Body::Widget(x) = &mut self.wins[i].body { x.glass = g } }
            let w = self.world_for(i); let mut l = vec![]; let id = self.wins[i].id.clone(); if let Body::Widget(x) = &mut self.wins[i].body { x.run(&w, None); l = motion::vet(&id, x, std::mem::take(&mut *x.acts.borrow_mut())) } self.after(i); self.soon(l, false)
        }
    }
    /// The next picture of something that moves: the glass under it is still the same.
    fn draw_again(&mut self, i: usize) { let kept = matches!(&self.wins[i].body, Body::Widget(x) if x.glass.as_ref().is_none_or(|g| g.back.is_some())); self.draw_with(i, kept) }
    fn draw(&mut self, i: usize) { self.draw_with(i, false) }
    fn draw_with(&mut self, i: usize, dressed: bool) {
        if matches!(self.wins[i].body, Body::Widget(_)) && !self.wins[i].roll && !dressed { self.dress(i) }
        let (w, h) = self.wins[i].size();
        let (s, x, y) = (self.wins[i].s, self.wins[i].x, self.wins[i].y);
        let mut c = Canvas::new(w + 2.0 * PAD, h + 2.0 * PAD, s);
        c.ox = PAD; c.oy = PAD;
        let r = match &self.wins[i].body { Body::Fence(_) => self.look.radius, Body::Widget(w) => if self.wins[i].roll { self.look.radius } else { w.round() } };
        c.window_shadow(PAD, r);
        let look = self.look_for(i); if self.wins[i].roll { let g = self.back(self.wins[i].rect(), &look, look.radius, s); self.rolled(&mut c, i, &g) } else { match &self.wins[i].body {
            Body::Fence(f) => { let g = self.back(self.wins[i].rect(), &look, look.radius, s); f.draw(&mut c, &look, Some(&g), &self.icons) }
            Body::Widget(x) => { let mut t = Canvas::new(w, h, s); x.draw(&mut t, &self.world()); let p = (PAD * s).round() as i32; c.px.draw_pixmap(p, p, t.px.as_ref(), &Default::default(), Default::default(), None) }
        } }
        // the dots under a stack: one for each panel in it
        if let Some((l, now)) = self.stack_of(&self.wins[i].id) { let x0 = w / 2.0 - l.len() as f32 * 6.0 + 6.0; c.rect(x0 - 12.0, h + 2.0, l.len() as f32 * 12.0 + 12.0, 12.0, 6.0, &[0.0, 0.0, 0.0, 0.42].into()); for k in 0..l.len() { c.circle(x0 + k as f32 * 12.0, h + 8.0, if k == now { 3.4 } else { 2.6 }, &[255.0, 255.0, 255.0, if k == now { 1.0 } else { 0.5 }].into()) } }
        if let Body::Widget(w) = &mut self.wins[i].body { if w.wants().is_none() { if let Some(g) = &mut w.glass { g.back = None } } }
        let p = (PAD * s).round() as i32;
        present(self.wins[i].hwnd, &c.px, x - p, y - p);
    }
    /// A widget rolled up: only its name is left.
    fn rolled(&self, c: &mut Canvas, i: usize, g: &Back) {
        let (w, h) = self.wins[i].size(); let Body::Widget(q) = &self.wins[i].body else { return }; let l = &self.look; l.skin(c, [0.0, 0.0, w, h], l.radius, Some(g), None);
        c.circle(22.0, h / 2.0, 4.0, &l.accent.into()); c.text(&q.d.name, 36.0, 0.0, w - 70.0, h, gfx::Put::new(14.0, gfx::Face::TextBold).middle(), &l.text().into());
        if let Some(p) = code::curve(&[(w - 26.5, h / 2.0 - 2.2), (w - 22.0, h / 2.0 + 2.2), (w - 17.5, h / 2.0 - 2.2)], false, false) { c.stroke(&p, &l.sub().into(), 1.6, false) }
    }
    /// After a widget ran: when it's due again, and saving what it wants to remember.
    fn after(&mut self, i: usize) {
        let Body::Widget(w) = &self.wins[i].body else { return };
        // a clock without a second hand only changes with the minute
        let every = if w.ours && self.wins[i].id == "clock" && !self.cfg.on("ShowSeconds", false) { 60.0 } else { w.d.refresh.max(1.0) };
        let live = matches!(self.wins[i].id.as_str(), "system" | "network" | "music") || w.d.uses.iter().any(|u| u == "system");
        let every = if live && self.cfg.on("LowPower", false) { every.max(5.0) } else { every };
        // slow ones start with a new minute, so the time on them is never behind
        let early = if every >= 60.0 { (chrono::Local::now().timestamp_millis() % 60_000) as u64 } else { 120 };
        self.wins[i].next = Instant::now() + Duration::from_secs_f32(every) - Duration::from_millis(early);
    }
    fn wallpaper(&mut self) {
        let p = os::wallpaper();
        let key = (p.clone(), fs::metadata(&p).and_then(|m| m.modified()).ok());
        if key == self.wall_key { return }
        self.wall_key = key;
        // Windows keeps a copy of your wallpaper that can always be read. It helps when the picture itself can't be (HEIC, AVIF, a file that's gone)
        let read = |p: PathBuf| fs::read(p).ok().and_then(|b| gfx::decode(&b)); let copy = || os::folder(&FOLDERID_RoamingAppData).map(|d| d.join("Microsoft\\Windows\\Themes\\TranscodedWallpaper"));
        let big = if p.is_empty() { None } else { read(PathBuf::from(&p)).or_else(|| copy().and_then(read)) }; let (m, _) = os::screen_at(0, 0);
        self.wall = match big { Some(b) => Wall::from(&b, ((m.right - m.left) as f32, (m.bottom - m.top) as f32), self.wants_sharp()), None => Wall::color(os::desktop_color()) };
        self.wall_new += 1; self.backs.borrow_mut().clear();
        if self.cfg.on("WallAccent", false) { self.wall_color(); self.look = Look::from(&self.cfg, self.dark); self.colors() }
        for i in 0..self.wins.len() { self.draw(i) }
        if self.dock.is_some() { self.dock_apply() } self.bar_apply()
    }
    fn wants(&mut self) {
        for w in &self.wins { if let Body::Fence(f) = &w.body { let d = (48.0 * f.zoom * w.s) as i32; for p in f.wants() { if !self.icons.contains_key(&p) && self.asked.insert(p.clone()) { let _ = self.icon_tx.send((p, d.max(48))); } } } }
    }

    // ---------- time ----------
    fn watch(&self) -> Vec<Option<SystemTime>> {
        let more = self.cfg.all("folder.").into_iter().map(|(_, v)| PathBuf::from(code::unescape(&v)));
        self.desktops.iter().cloned().chain(more).map(|d| fs::metadata(d).and_then(|m| m.modified()).ok()).collect()
    }
    fn tick(&mut self) {
        self.ticks += 1;
        if !self.hidden && !ABOVE.load(Ordering::Relaxed) && !PEEK.load(Ordering::Relaxed) && matches!(self.press, Press::None) { let l: Vec<isize> = self.wins.iter().filter(|w| w.id != "pop").map(|w| w.hwnd.0 as isize).collect(); for h in shell::over_windows(&l) { unsafe { let _ = SetWindowPos(shell::hw(h), Some(HWND_BOTTOM), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } } }
        if !self.side_open() { notes::OPEN.store(false, Ordering::Relaxed) }
        if self.ticks % 2 == 0 && self.icons_away() && os::desktop_icons_seen() { os::desktop_icons(false) }
        let now = self.watch();
        if now != self.stamp && self.cfg.on("ShowFences", false) { self.sync() } else { self.stamp = now }
        if self.ticks % 5 == 0 { self.wallpaper(); self.drives = if self.ticks % 30 == 0 { os::drives() } else { std::mem::take(&mut self.drives) }; self.save(false) }
        self.backs.borrow_mut().retain(|b| b.1.elapsed().as_secs() < 8); self.measure(); self.motion_check();
        if self.hidden || self.cfg.on("PauseFullscreen", true) && os::busy_screen() { return }
        let on = |id: &str| self.wins.iter().any(|w| w.id == id);
        let net = on("network");
        let side = if self.side_open() { self.side_list() } else { vec![] }; let music = side.iter().any(|s| s == "music") || self.wins.iter().any(|w| matches!(&w.body, Body::Widget(x) if x.d.uses.iter().any(|u| u == "music")));
        let weather = side.iter().any(|s| s == "weather") || self.wins.iter().any(|w| w.id == "weather" || matches!(&w.body, Body::Widget(x) if x.d.uses.iter().any(|u| u == "weather")));
        self.stats.tick(net); self.feed(); self.chores();
        os::MUSIC_ON.store(music, Ordering::Relaxed);
        if music { self.music = os::MUSIC.lock().unwrap().0.clone() }
        if weather && Instant::now() >= self.weather_next { self.ask_weather() }
        let t = Instant::now();
        for i in 0..self.wins.len() { if matches!(self.wins[i].body, Body::Widget(_)) && t >= self.wins[i].next { self.refresh(i) } }
        if !side.is_empty() { self.side_feed() }
    }
    fn save(&mut self, all: bool) {
        self.cfg.save();
        for w in &self.wins {
            let Body::Widget(x) = &w.body else { continue };
            if !x.store_dirty.replace(false) { continue }
            let j: serde_json::Map<String, Value> = x.store.borrow().iter().filter_map(|(k, v)| Some((k.clone(), serde_json::from_str(v).ok()?))).collect();
            let _ = fs::create_dir_all(self.home.join("widgets"));
            if fs::write(self.data(&w.id), Value::Object(j).to_string()).is_err() && !all { x.store_dirty.set(true) }
        }
    }

    // ---------- weather ----------
    fn ask_weather(&mut self) {
        self.weather_next = Instant::now() + Duration::from_secs(1800);
        let (city, f) = (self.cfg.text("WeatherCity"), self.cfg.on("WeatherF", false));
        let (lat, lon) = (self.cfg.num("WeatherLat", f64::NAN), self.cfg.num("WeatherLon", f64::NAN));
        let url = if lat.is_finite() && lon.is_finite() { info::forecast_url(lat, lon, f) } else if !city.is_empty() { let l = info::city_tries(&city); let Some((n, _)) = l.get(self.city_try.min(l.len().saturating_sub(1))) else { return }; format!("https://geocoding-api.open-meteo.com/v1/search?count=10&language=en&format=json&name={}", encode(n)) } else { return };
        self.net.fetch(&url, vec!["open-meteo.com".into()], true);
    }
    /// It couldn't be loaded: soon once more.
    fn weather_again(&mut self) { self.weather_fails += 1; self.weather_next = Instant::now() + Duration::from_secs_f32(wait_for(self.weather_fails, "")) }
    fn answers(&mut self) {
        // what couldn't be loaded, and in how many seconds it's tried again
        let mut again: Vec<(String, f32)> = vec![];
        let l = std::mem::take(&mut *self.net.answers.lock().unwrap()); for (u, p) in std::mem::take(&mut *self.net.shots.lock().unwrap()) { if let Some(e) = self.net.pics.borrow_mut().get_mut(&u) { e.busy = false; e.at = Some(Instant::now()); match p { Some(p) => { e.pic = Some(Rc::new(p)); e.fails = 0 } None => { e.fails += 1; again.push((u, wait_for(e.fails, ""))) } } } }
        for (u, r) in l {
            if self.calendar_in(&u, &r) { if let Some(i) = self.by("calendar") { self.paint(i) } continue }
            if let Some(e) = self.net.all.borrow_mut().get_mut(&u) { e.busy = false; e.at = Some(Instant::now()); match r { Ok(d) => { e.data = Some(d); e.error = None; e.fails = 0 } Err(x) => { e.fails += 1; again.push((u, wait_for(e.fails, &x))); e.error = Some(x) } } continue }
            let v: Value = r.as_ref().ok().and_then(|t| serde_json::from_str(t).ok()).unwrap_or(Value::Null);
            if u.contains("geocoding-api") {
                let l = info::city_tries(&self.cfg.text("WeatherCity")); let p = l.get(self.city_try).and_then(|t| info::city_pick(&v, &t.1)).unwrap_or(Value::Null);
                if let (Some(a), Some(b)) = (p["latitude"].as_f64(), p["longitude"].as_f64()) { self.city_try = 0; self.city_old = None; self.cfg.set("WeatherLat", &a.to_string()); self.cfg.set("WeatherLon", &b.to_string()); self.cfg.set_text("WeatherPlace", p["name"].as_str().unwrap_or("")); self.ask_weather() }
                else if r.is_ok() && self.city_try + 1 < l.len() { self.city_try += 1; self.ask_weather() }
                // the place from before is better than none
                else if let Some((a, b, n)) = self.city_old.take() { self.city_try = 0; self.cfg.set("WeatherLat", &a); self.cfg.set("WeatherLon", &b); self.cfg.set_text("WeatherPlace", &n); if r.is_err() { self.cfg.remove("CityCheck") } self.ask_weather() }
                else { self.city_try = 0; self.weather_error = match r { Ok(_) => "Can't find this city. Try a bigger one nearby.".into(), Err(e) => { self.weather_again(); e } } }
            } else if let Some(w) = info::forecast(&v, &Some(self.cfg.text("WeatherPlace")).filter(|p| !p.is_empty()).unwrap_or(self.cfg.text("WeatherCity")), self.cfg.on("WeatherF", false)) { self.forecast = w; self.weather_fails = 0; self.weather_error.clear() }
            else if let Some(w) = info::spare(&v, &Some(self.cfg.text("WeatherPlace")).filter(|p| !p.is_empty()).unwrap_or(self.cfg.text("WeatherCity")), self.cfg.on("WeatherF", false)) { self.forecast = w; self.weather_fails = 0; self.weather_error.clear() }
            else if u.contains("api.open-meteo") { let (a, b) = (self.cfg.num("WeatherLat", 0.0), self.cfg.num("WeatherLon", 0.0)); self.net.fetch(&format!("https://wttr.in/{a:.3},{b:.3}?format=j1"), vec!["wttr.in".into()], true) }
            else { self.weather_again(); if self.forecast.is_null() { self.weather_error = r.err().unwrap_or("The weather can't be loaded right now.".into()) } }
        }
        for i in 0..self.wins.len() { if matches!(&self.wins[i].body, Body::Widget(x) if !x.d.sites.is_empty() || self.wins[i].id == "weather" || x.d.uses.iter().any(|u| u == "weather")) { self.paint(i) } }
        for (u, s) in again { for w in &mut self.wins { if matches!(&w.body, Body::Widget(x) if code::site_allowed(&u, &x.d.sites)) { w.next = w.next.min(Instant::now() + Duration::from_secs_f32(s + 0.1)) } } }
        for q in &mut self.side { q.2 = Instant::now() } self.side_feed()
    }

    // ---------- the mouse ----------
    fn find(&self, h: HWND) -> Option<usize> { self.wins.iter().position(|w| w.hwnd == h) }
    fn by(&self, id: &str) -> Option<usize> { self.wins.iter().position(|w| w.id == id) }
    fn down(&mut self, h: HWND, lp: LPARAM) -> Later {
        let Some(i) = self.find(h) else { return Later::Nothing };
        let (x, y) = self.wins[i].at(lp);
        let mut p = POINT::default(); unsafe { let _ = GetCursorPos(&mut p); SetCapture(h); }
        let w = &self.wins[i];
        let (id, locked) = (w.id.clone(), w.id == "pop" || self.cfg.on("LockPositions", false));
        let go = Press::Move { id: id.clone(), dx: p.x - w.x, dy: p.y - w.y, from: (p.x, p.y), moved: false };
        // the dots of a stack
        if let Some((l, _)) = self.stack_of(&id) { let (sw, sh) = w.size(); if y > sh { let k = ((x - (sw / 2.0 - l.len() as f32 * 6.0)) / 12.0).floor().clamp(0.0, l.len() as f32 - 1.0) as usize; self.press = Press::None; let _ = unsafe { ReleaseCapture() }; self.flip = Some((id, k)); return Later::Nothing } }
        if w.roll { self.press = go; return Later::Nothing }
        self.press = match &w.body {
            Body::Widget(q) => if !locked && x > q.d.w - 16.0 && y > q.d.h - 16.0 { Press::Size { id, right: true, bottom: true } } else if q.grabs(x, y) { Press::Pull { id } } else if q.hit(x, y) { Press::Tap { id, x, y, from: (p.x, p.y) } } else if locked { Press::None } else { go },
            Body::Fence(f) => {
                let (right, bottom) = (x > f.w - 7.0, y > f.height() - 7.0);
                if !f.rolled && !locked && (right || bottom || x > f.w - 18.0 && y > f.height() - 18.0) { let corner = !right && !bottom; Press::Size { id, right: right || corner, bottom: bottom || corner } }
                else { match f.hit(x, y) { Hit::Tile(t) => Press::Tile { id, i: t, from: (p.x, p.y) }, Hit::Title | Hit::Chevron => go, Hit::Empty => Press::None } }
            }
        };
        match &self.press { Press::Pull { .. } => self.grab(i, x, y), Press::Tap { .. } => { self.mouse_at(i, Some((x, y)), Some(true)); Later::Nothing } _ => Later::Nothing }
    }
    fn moving(&mut self, h: HWND, lp: LPARAM) -> Later {
        let mut p = POINT::default(); unsafe { let _ = GetCursorPos(&mut p); }
        let far = |f: (i32, i32)| (p.x - f.0).abs() + (p.y - f.1).abs() > 6;
        match &self.press {
            Press::Move { id, dx, dy, from, moved } if *moved || far(*from) => {
                let (id, dx, dy, from) = (id.clone(), *dx, *dy, *from);
                if id == "pop" || self.cfg.on("LockPositions", false) { return Later::Nothing }
                let Some(i) = self.by(&id) else { return Later::Nothing };
                (self.wins[i].x, self.wins[i].y) = self.snap(i, p.x - dx, p.y - dy);
                self.press = Press::Move { id, dx, dy, from, moved: true };
                let w = &self.wins[i]; let pad = (PAD * w.s).round() as i32;
                unsafe { let _ = SetWindowPos(w.hwnd, None, w.x - pad, w.y - pad, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER); }
                self.draw(i) // the glass shows what's behind it now
            }
            // something to click on: moving the mouse moves the widget, or the knob of a slider
            Press::Tap { id, x, y, from } if far(*from) => {
                let (id, x, y, from) = (id.clone(), *x, *y, *from); let Some(i) = self.by(&id) else { return Later::Nothing }; let (a, _) = self.wins[i].at(lp);
                let to = if let Body::Widget(q) = &self.wins[i].body { q.slides(x, y).map(|r| (a.clamp(r.0, r.1), q.tap_at(x, y))) } else { None };
                if let Some((a, old)) = to { if matches!(&self.wins[i].body, Body::Widget(q) if q.tap_at(a, y) != old) { self.press = Press::Tap { id: id.clone(), x: a, y, from }; return self.tapped(&id, a, y) } return Later::Nothing }
                if matches!(&self.wins[i].body, Body::Widget(q) if q.grabs_under(x, y)) { self.press = Press::Pull { id }; let l = self.grab(i, x, y); let (a, b) = self.wins[i].at(lp); self.pull(i, a, b); return l }
                if id == "pop" || self.cfg.on("LockPositions", false) { return Later::Nothing }
                self.mouse_at(i, None, Some(false)); let w = &self.wins[i]; self.press = Press::Move { dx: from.0 - w.x, dy: from.1 - w.y, id, from, moved: true }; return self.moving(h, lp)
            }
            Press::Pull { id } => { let id = id.clone(); if let Some(i) = self.by(&id) { let (x, y) = self.wins[i].at(lp); self.pull(i, x, y) } }
            Press::Size { id, right, bottom } => {
                let (r, b) = (*right, *bottom); let id = id.clone();
                // everything in a widget grows with it
                if let Some((i, w)) = self.by(&id).and_then(|i| if let Body::Widget(q) = &self.wins[i].body { Some((i, q.d.w)) } else { None }) {
                    let (one, old) = (os::scale_at(self.wins[i].x, self.wins[i].y) * self.cfg.num("UiScale", 100.0).clamp(80.0, 150.0) as f32 / 100.0, self.cfg.num(&format!("zoom.{id}"), 100.0)); let z = (((p.x - self.wins[i].x) as f32 + 4.0) / (w * one) * 100.0).clamp(60.0, 220.0); let z = (z / 5.0).round() as f64 * 5.0;
                    if z != old { self.cfg.set(&format!("zoom.{id}"), &z.to_string()); self.wins[i].s = self.scale_of(&self.wins[i]); self.draw(i) } return Later::Nothing
                }
                if let Some(i) = self.by(&id) {
                    let (wx, wy, s) = (self.wins[i].x, self.wins[i].y, self.wins[i].s);
                    if let Body::Fence(f) = &mut self.wins[i].body { if r { f.w = ((p.x - wx) as f32 / s + 2.0).clamp(170.0, 1600.0) } if b { f.h = ((p.y - wy) as f32 / s + 2.0).clamp(110.0, 1600.0) } f.clamp() }
                    self.wants(); self.draw(i)
                }
            }
            Press::Tile { id, i: t, from } if far(*from) => {
                let Some(k) = self.by(id) else { return Later::Nothing };
                let Body::Fence(f) = &self.wins[k].body else { return Later::Nothing };
                let l: Vec<String> = match f.tiles.get(*t) { Some(Tile::File(n)) => vec![f.items[*n].path.clone()], Some(Tile::Stack { ext, .. }) => f.items.iter().filter(|q| q.ext == *ext).map(|q| q.path.clone()).collect(), None => vec![] };
                self.press = Press::None;
                if !l.is_empty() && l[0] != fence::RECYCLE { return Later::Drag(h, l) }
            }
            Press::None => {
                let Some(i) = self.find(h) else { return Later::Nothing };
                let (x, y) = self.wins[i].at(lp);
                unsafe { let mut t = TRACKMOUSEEVENT { cbSize: std::mem::size_of::<TRACKMOUSEEVENT>() as u32, dwFlags: TME_LEAVE, hwndTrack: h, dwHoverTime: 0 }; let _ = TrackMouseEvent(&mut t); }
                let mut again = false; if !self.wins[i].roll { self.mouse_at(i, Some((x, y)), Some(false)) }
                match &mut self.wins[i].body {
                    Body::Widget(w) => { let hand = w.hit(x, y) || w.grabs(x, y); CORNER.store(x > w.d.w - 16.0 && y > w.d.h - 16.0, Ordering::Relaxed); self.wins[i].hand = hand }
                    Body::Fence(f) => { f.inside = true; if f.auto && f.rolled { f.rolled = false; f.clamp(); again = true } let hit = f.hit(x, y); let (t, o) = (matches!(hit, Hit::Title | Hit::Chevron), if let Hit::Tile(n) = hit { Some(n) } else { None }); if t != f.hover_title || o != f.hover { f.hover_title = t; f.hover = o; again = true } }
                }
                if again { self.wants(); self.draw(i); if matches!(&self.wins[i].body, Body::Fence(f) if f.auto) { self.raise(i) } }
            }
            _ => {}
        }
        Later::Nothing
    }
    /// Lines a panel up with the edges of the screen and of the others.
    fn snap(&self, i: usize, x: i32, y: i32) -> (i32, i32) {
        let me = self.wins[i].rect();
        let (w, h, s) = (me.right - me.left, me.bottom - me.top, self.wins[i].s);
        let (near, gap) = ((9.0 * s) as i32, (20.0 * s) as i32);
        let (_, wa) = os::screen_at(x + w / 2, y + h / 2);
        let (mut xs, mut ys) = (vec![wa.left + gap, wa.right - gap - w], vec![wa.top + gap, wa.bottom - gap - h]);
        for (k, o) in self.wins.iter().enumerate() { if k != i { let r = o.rect(); xs.extend([r.left, r.right - w, r.right + gap, r.left - gap - w]); ys.extend([r.top, r.bottom - h, r.bottom + gap, r.top - gap - h]) } }
        let best = |v: i32, l: Vec<i32>| l.into_iter().filter(|q| (q - v).abs() <= near).min_by_key(|q| (q - v).abs()).unwrap_or(v);
        (best(x, xs), best(y, ys))
    }
    fn up(&mut self, h: HWND, lp: LPARAM) -> Later {
        let press = std::mem::replace(&mut self.press, Press::None);
        unsafe { let _ = ReleaseCapture(); }
        if let Some((id, k)) = self.flip.take() { return Later::Turn(id, k) }
        match press {
            Press::Move { id, moved: false, .. } if self.by(&id).is_some_and(|i| self.wins[i].roll) => self.roll(&id),
            Press::Move { id, moved: true, .. } => if !self.dock_takes(&id) { self.keep(&id); if let Some(to) = self.under(&id) { return Later::Stack(id, to) } }, Press::Size { id, .. } => self.keep(&id),
            Press::Move { id, .. } => if let Some(i) = self.by(&id) { let (x, y) = self.wins[i].at(lp); if let Body::Fence(f) = &mut self.wins[i].body { if f.hit(x, y) == Hit::Chevron { f.rolled = !f.rolled; f.clamp(); let on = f.rolled; if on { self.cfg.set(&format!("col.{id}"), "1") } else { self.cfg.remove(&format!("col.{id}")) } self.wants(); self.draw(i) } } },
            Press::Tile { id, i: t, .. } => {
                let one = self.cfg.on("SingleClickOpen", false);
                if let Some(k) = self.by(&id) { if let Body::Fence(f) = &mut self.wins[k].body { if let Some(Tile::Stack { ext, .. }) = f.tiles.get(t) { let e = ext.clone(); if !f.open.remove(&e) { f.open.insert(e); } f.tile(); self.wants(); self.draw(k) } else if one { if let Some(it) = f.at(t) { return Later::Open(it.path.clone()) } } } }
            }
            Press::Pull { id } => if let Some(i) = self.by(&id) { let (x, y) = self.wins[i].at(lp); return self.let_go(i, x, y) }
            Press::Tap { id, x, y, .. } => if let Some(i) = self.by(&id) { let (a, b) = self.wins[i].at(lp); self.mouse_at(i, Some((a, b)), Some(false)); let slider = matches!(&self.wins[i].body, Body::Widget(q) if q.slides(x, y).is_some()); if !slider && (a - x).abs() + (b - y).abs() < 24.0 && self.find(h) == Some(i) || slider { return self.tapped(&id, x, y) } }
            Press::None => {}
        }
        Later::Nothing
    }
    /// A click on something in a widget.
    fn tapped(&mut self, id: &str, x: f32, y: f32) -> Later {
        let Some(i) = self.by(id) else { return Later::Nothing }; self.happen(i, code::Did::Tap(x, y))
    }
    fn double(&mut self, h: HWND, lp: LPARAM) -> Later {
        let Some(i) = self.find(h) else { return Later::Nothing };
        let (x, y) = self.wins[i].at(lp);
        let Body::Fence(f) = &self.wins[i].body else { return self.down(h, lp) };
        match f.hit(x, y) { Hit::Tile(t) if !self.cfg.on("SingleClickOpen", false) => f.at(t).map_or(Later::Nothing, |it| Later::Open(it.path.clone())), Hit::Tile(_) => Later::Nothing, _ => { self.down(h, lp); Later::Nothing } }
    }
    fn keep(&mut self, id: &str) {
        if id == "pop" { return }
        let Some(i) = self.by(id) else { return };
        let r = self.wins[i].rect();
        let h = match &self.wins[i].body { Body::Fence(f) => (f.h * self.wins[i].s) as i32, _ => r.bottom - r.top };
        self.cfg.set_rect(id, [r.left, r.top, r.right - r.left, h]);
        // another screen can have another scale
        let s = self.scale_of(&self.wins[i]);
        if (s - self.wins[i].s).abs() > 0.01 { self.wins[i].s = s; self.draw(i) }
    }
    /// Turns the panels on or off. They take the place of the normal icons.
    pub(crate) fn turn_panels(&mut self, on: bool) { if on && !self.cfg.on("ShowFences", false) { self.cfg.set_on("HideDesktopIcons", true) } self.cfg.set_on("ShowFences", on) }
    fn icons_away(&self) -> bool { self.cfg.on("ShowFences", false) && !self.hidden && self.cfg.on("HideDesktopIcons", true) }
    fn hide(&mut self, hide: bool) {
        self.peek(false);
        self.hidden = hide;
        for w in &self.wins { unsafe { let _ = ShowWindow(w.hwnd, if hide { SW_HIDE } else { SW_SHOWNOACTIVATE }); } } for i in 0..self.wins.len() { self.pace(i) }
        if self.cfg.on("ShowFences", false) { os::desktop_icons(!self.icons_away()) }
        if !hide { for i in 0..self.wins.len() { self.paint(i) } }
    }
    fn restyle(&mut self) { self.pop_close(); self.dark = Self::is_dark(&self.cfg); self.look = Look::from(&self.cfg, self.dark); self.colors(); for i in 0..self.wins.len() { self.paint(i) } if self.dock.is_some() { self.dock_apply() } self.bar_apply(); self.sheets_draw(); self.touch() }

    /// Files dropped on a panel: they go into it.
    fn take(&mut self, h: HWND, x: f32, y: f32) -> Option<(String, Kind, Option<String>)> {
        let i = self.find(h)?;
        let Body::Fence(f) = &self.wins[i].body else { return None };
        let into = if let Hit::Tile(t) = f.hit(x, y) { f.at(t).filter(|q| q.dir).map(|q| q.path.clone()) } else { None };
        Some((f.id.clone(), f.kind.clone(), into))
    }
    fn pin(&mut self, paths: &[String], id: &str) {
        let mut l: Vec<(String, String)> = fence::pins(&self.cfg).into_iter().filter(|(p, _)| !paths.iter().any(|q| fence::same(p, q))).collect();
        l.extend(paths.iter().map(|p| (p.clone(), id.to_string())));
        self.cfg.set_list("pin.", &l.iter().map(|(p, f)| format!("{f}|{}", code::escape(p))).collect::<Vec<_>>());
        self.sync();
    }
    /// In front of our other panels, but still behind every window.
    fn raise(&self, i: usize) { for (k, w) in self.wins.iter().enumerate() { if k != i { unsafe { let _ = SetWindowPos(w.hwnd, Some(HWND_BOTTOM), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } } } }
    fn name_of(&self, id: &str) -> String { self.by(id).map(|i| match &self.wins[i].body { Body::Fence(f) => f.caption.clone(), Body::Widget(w) => w.d.name.clone() }).unwrap_or_default() }
    fn panels(&self) -> Vec<(String, String)> { self.wins.iter().filter_map(|w| if let Body::Fence(f) = &w.body { (!matches!(f.kind, Kind::Folder(_))).then(|| (f.id.clone(), f.caption.clone())) } else { None }).collect() }
}
/// An icon in the dock. A picture of an icon pack is itself, not what Windows shows for a picture.
fn dock_picture(p: &str, size: i32) -> Option<Pixmap> {
    let e = p.rsplit('.').next().unwrap_or("").to_lowercase(); if !matches!(e.as_str(), "png" | "webp" | "jpg" | "jpeg" | "bmp" | "gif") { return os::icon(p, size) }
    let i = fs::read(p).ok().filter(|b| b.len() < 30 << 20).and_then(|b| gfx::decode(&b)); let Some(i) = i else { return os::icon(p, size) };
    let (w, h) = (i.width(), i.height()); let k = size.max(16) as f32 / w.max(h) as f32; if k >= 1.0 { return Some(i) } Some(gfx::shrink(&i, 0, 0, w, h, ((w as f32 * k).round() as u32).max(1), ((h as f32 * k).round() as u32).max(1)))
}
fn encode(s: &str) -> String { s.bytes().map(|b| if b.is_ascii_alphanumeric() || b"-_.~".contains(&b) { (b as char).to_string() } else { format!("%{b:02X}") }).collect() }

/// Puts a picture on the screen as a see-through window.
fn present(h: HWND, p: &Pixmap, x: i32, y: i32) {
    unsafe {
        let (iw, ih) = (p.width() as i32, p.height() as i32);
        let (b, bits) = os::dib(iw, ih);
        if bits.is_null() { return }
        os::copy(p, bits);
        let dc = CreateCompatibleDC(None);
        let old = SelectObject(dc, b.into());
        let blend = BLENDFUNCTION { BlendOp: AC_SRC_OVER as u8, BlendFlags: 0, SourceConstantAlpha: 255, AlphaFormat: AC_SRC_ALPHA as u8 };
        let _ = UpdateLayeredWindow(h, None, Some(&POINT { x, y }), Some(&SIZE { cx: iw, cy: ih }), Some(dc), Some(&POINT::default()), COLORREF(0), Some(&blend), ULW_ALPHA);
        SelectObject(dc, old); let _ = DeleteDC(dc); let _ = DeleteObject(b.into());
    }
}

// ---------- things that open windows of their own ----------
fn later(l: Later) {
    match l {
        Later::Nothing => {}
        Later::Turn(id, k) => { app(|a| a.turn(&id, k)); }
        Later::Stack(id, to) => { let Some((main, a, b)) = app(|a| (a.owner(), a.name_of(&id), a.name_of(&to))) else { return }; if os::sure(main, "Make a stack", &format!("{}\n\n{}", crate::lang::f2("Put “{0}” and “{1}” in one stack?", &a, &b), crate::lang::t("You see one at a time. Click the dots under it, or turn the mouse wheel over them, for the next one."))) { app(|a| a.join(&id, &to)); } }
        Later::Open(p) if { app(|a| a.pop_close()); false } => drop(p), Later::Open(p) => os::open(if p == fence::RECYCLE { "shell:RecycleBinFolder" } else { &p }),
        Later::Drag(h, l) => { os::drag(h, &l); app(|a| { a.sync() }); }
        Later::Menu(id, t) => menu(&id, t),
        Later::Acts(l) => for (k, v) in l { act(&k, &v) },
    }
}
fn act(k: &str, v: &str) {
    let Some(main) = app(|a| a.owner()) else { return };
    let text = |k: &str| app(|a| a.cfg.text(k)).unwrap_or_default();
    match k {
        "open" => if v.starts_with("https://") || v.starts_with("http://") { os::open(v) },
        "go" => go(main, v), "ask" => motion::question(v), "choose" => motion::chosen(main, v), "notify" => motion::tell(v), "sound" => { if app(|a| a.cfg.on("WidgetSounds", true)) == Some(true) { let p: Vec<&str> = v.split(':').collect(); if let [n, f, ms] = p[..] { os::sound(crate::sound::wav(n, f.parse().unwrap_or(440.0), ms.parse().unwrap_or(300.0))) } } }
        "playPause" | "nextSong" => os::MUSIC.lock().unwrap().1.push(k.into()),
        "todo" => { app(|a| { a.cfg.set_text("TodoText", v); if let Some(i) = a.by("todo") { a.paint(i) } }); }
        "photofolder" | "nextphoto" | "github" | "sys" | "copy" | "calendars" => extra::act(main, k, v),
        "bell" => { unsafe { let _ = windows::Win32::System::Diagnostics::Debug::MessageBeep(MB_ICONINFORMATION); } app(|a| a.balloon("Focus timer", v)); }
        "edit" => {
            let (key, title, label, wid) = if v == "todo" { ("TodoText", "To-do", "One thing on each line", "todo") } else { ("NotesText", "Notes", "The first line is the title", "notes") };
            let old = text(key);
            // people shouldn't have to see [x] and [ ]
            let done: HashSet<String> = old.lines().filter_map(|l| l.strip_prefix("[x] ").or(l.strip_prefix("[X] "))).map(str::to_string).collect();
            let clean = if v == "todo" { old.lines().map(|l| l.strip_prefix("[x] ").or(l.strip_prefix("[X] ")).or(l.strip_prefix("[ ] ")).unwrap_or(l)).collect::<Vec<_>>().join("\n") } else { old };
            if let Some(t) = os::ask(title, label, &clean, true) {
                let t = if v == "todo" { t.lines().map(str::trim).filter(|l| !l.is_empty()).map(|l| format!("{} {l}", if done.contains(l) { "[x]" } else { "[ ]" })).collect::<Vec<_>>().join("\n") } else { t };
                app(|a| { a.cfg.set_text(key, &t); if let Some(i) = a.by(wid) { a.paint(i) } });
            }
        }
        "city" => if let Some(c) = os::ask("Weather", "Your city", &text("WeatherCity"), false) {
            app(|a| { a.city_try = 0; a.city_old = None; a.cfg.set_text("WeatherCity", c.trim()); for k in ["WeatherLat", "WeatherLon", "WeatherPlace"] { a.cfg.remove(k) } a.forecast = Value::Null; a.weather_error.clear(); a.ask_weather(); if let Some(i) = a.by("weather") { a.paint(i) } });
        },
        "countdown" => {
            let Some(t) = os::ask("Countdown", "What are you counting down to?", &text("CountdownTitle"), false) else { return };
            let old = text("CountdownDate");
            if t.trim().is_empty() { app(|a| { a.cfg.remove("CountdownTitle"); a.cfg.remove("CountdownDate"); if let Some(i) = a.by("countdown") { a.paint(i) } }); return }
            let Some(d) = os::ask("Countdown", "Which day? Year-month-day, like 2027-07-20", &old, false) else { return };
            if chrono::NaiveDate::parse_from_str(d.trim(), "%Y-%m-%d").is_err() || d.trim().len() != 10 { return os::message(main, "Countdown", "Write the day like this: 2027-07-20") }
            app(|a| { a.cfg.set_text("CountdownTitle", t.trim()); a.cfg.set("CountdownDate", d.trim()); if let Some(i) = a.by("countdown") { a.paint(i) } });
        }
        _ => {}
    }
}
/// A button in a widget made of blocks: opens a page, a file, a folder or an app. Widgets from other people ask first, once for each thing.
fn go(main: HWND, v: &str) {
    let (id, t) = v.split_once('|').unwrap_or(("", v)); let mut p = t.trim().trim_matches('"').to_string(); let web = p.starts_with("https://") || p.starts_with("http://"); let Some(Some((name, strange))) = app(|a| a.designs.iter().find(|d| d.0 == id).map(|d| (d.1.clone(), d.2.strange))) else { return };
    if !web { while let Some((a, b)) = p.find('%').and_then(|a| p[a + 1..].find('%').map(|b| (a, a + 1 + b))) { let Ok(x) = std::env::var(&p[a + 1..b]) else { break }; p = format!("{}{x}{}", &p[..a], &p[b + 1..]) } if !std::path::Path::new(&p).exists() { return os::message(main, &name, &crate::lang::f("This button opens “{0}”, but it isn't on this PC.", t)) } }
    let key = format!("allowed.{id}.{}", fence::hash(&p)); if strange && !app(|a| a.cfg.on(&key, false)).unwrap_or(false) { if !os::sure(main, &name, &format!("{}\n\n{p}\n\n{}", crate::lang::f("“{0}” came from someone else. Its button wants to open:", &name), crate::lang::t("Open it? You'll only be asked once."))) { return } app(|a| a.cfg.set_on(&key, true)); }
    os::open(&p)
}
/// The menu of a panel, a file or a widget.
fn menu(id: &str, tile: Option<usize>) {
    let Some(Some((main, file, fence, custom, folder, panels, lock, zoom, sort, size, mine, stacked, look, auto))) = app(|a| {
        let i = a.by(id)?;
        let f = if let Body::Fence(f) = &a.wins[i].body { Some(f) } else { None };
        let file = tile.and_then(|t| f.and_then(|f| f.at(t))).map(|i| (i.path.clone(), i.file_name()));
        Some((a.owner(), file, f.is_some(), f.is_some_and(|f| f.kind == Kind::Custom), f.is_some_and(|f| matches!(f.kind, Kind::Folder(_))), a.panels(), a.cfg.on("LockPositions", false), a.cfg.num(&format!("zoom.{id}"), 100.0) as i32,
            a.cfg.get(&format!("sort.{id}")).unwrap_or("name").to_string(), a.cfg.get(&format!("ficon.{id}")).unwrap_or("medium").to_string(), a.designs.iter().position(|d| d.0 == id).is_some_and(|k| k >= info::builtin().len()),
            a.stack_of(id).is_some(), a.cfg.get(&format!("wstyle.{id}")).or(a.cfg.get("WidgetLook")).unwrap_or("same").trim().to_string(), a.cfg.on(&format!("fauto.{id}"), false)))
    }) else { return };
    let mut m = os::Menu::new();
    if let Some((path, name)) = file {
        if path == fence::RECYCLE { m.add("Open", "open", false).icon("folder").add("Empty the Recycle Bin…", "empty", false).icon("x"); }
        else {
            if !folder { let mut s = os::Menu::new(); for (p, n) in &panels { s.add(n, &format!("put:{p}"), p == id); } s.line().add("New panel…", "putnew", false); m.sub("Put in panel", s); }
            m.add("Rename…", "name", false);
        }
        let got = if path == fence::RECYCLE { m.show(main) } else { os::file_menu(main, &path, m) };
        match got.as_deref() {
            Some("open") => later(Later::Open(path)),
            Some("empty") => { unsafe { let _ = SHEmptyRecycleBinW(Some(main), None, 0); } app(|a| { a.icons.remove(fence::RECYCLE); a.asked.remove(fence::RECYCLE); a.sync() }); }
            Some("putnew") => if let Some(n) = new_panel() { app(|a| a.pin(&[path], &n)); },
            Some("name") => if let Some(n) = os::ask("Rename", "New name", &name, false).filter(|n| !n.trim().is_empty() && *n != name) {
                if n.contains(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) { os::message(main, "Rename", "A file name can't have any of these: \\ / : * ? \" < > |") }
                else { let to = PathBuf::from(&path).with_file_name(n.trim()).to_string_lossy().into_owned(); if os::files(main, FO_RENAME, &[path.clone()], Some(&to)) { app(|a| { let p = fence::pins(&a.cfg).into_iter().find(|p| fence::same(&p.0, &path)); if let Some((_, f)) = p { a.pin(&[to], &f) } else { a.sync() } }); } }
            },
            Some(p) if p.starts_with("put:") => { let p = p[4..].to_string(); app(|a| a.pin(&[path], &p)); }
            _ => { app(|a| a.sync()); }
        }
        return;
    }
    if fence {
        m.add("Rename…", "title", false).icon("note");
        let mut s = os::Menu::new(); for (k, n) in [("name", "Name"), ("date", "Newest first"), ("type", "Type"), ("size", "Biggest first")] { s.add(n, &format!("sort:{k}"), sort == k); } m.sub("Sort by", s).icon("list");
        let mut s = os::Menu::new(); for (k, n) in [("small", "Small"), ("medium", "Medium"), ("large", "Large")] { s.add(n, &format!("icons:{k}"), size == k); } m.sub("Icon size", s).icon("widgets");
        let mut s = os::Menu::new(); for (k, n) in [("", "None"), ("5E9BFF", "Blue"), ("22BE82", "Green"), ("FFB020", "Orange"), ("FF5C7A", "Pink"), ("A078FF", "Purple")] { s.add(n, &format!("color:{k}"), false).icon(&if k.is_empty() { "x".into() } else { format!("#{k}") }); } m.sub("Color", s).icon("drop");
        m.add("Open only while the mouse is on it", "auto", auto).icon("eye");
        m.line().add("New panel…", "new", false).icon("plus");
        if custom { m.add("Delete this panel (files stay on the desktop)", "delete", false).icon("x"); }
        if folder { m.add("Take this folder off the desktop", "unfolder", false).icon("x"); }
    } else {
        if app(|a| a.has_options(id)) == Some(true) { m.add("Widget settings…", "options", false).icon("gear").line(); }
        let kind = app(|a| a.cfg.get(&format!("wsize.{id}")).map(|k| k.trim().to_string())).flatten().unwrap_or(if id == "clock" { "medium" } else { "large" }.into());
        let mut s = os::Menu::new(); if info::size(id, "small").is_some() { for (k, n) in [("small", "Small"), ("medium", "Medium"), ("large", "Large")] { s.add(n, &format!("wsize:{k}"), kind == k); } s.line(); } for z in [75, 100, 125, 150, 200] { s.add(&format!("{z} %"), &format!("zoom:{z}"), zoom == z); } m.sub("Size", s).icon("up");
        let mut s = os::Menu::new(); for (k, n) in [("same", "Same as the panels"), ("card", "Card"), ("mac", "Liquid glass"), ("glass", "Glass")] { s.add(n, &format!("style:{k}"), look == k); } m.sub("Style", s).icon("drop");
        match id { "clock" => { let now = app(|a| a.cfg.get("ClockStyle").unwrap_or("photo").trim().to_string()).unwrap_or_default(); let mut s = os::Menu::new(); for (k, n) in crate::ui::options("ClockStyle") { if *k != "mine" { s.add(n, &format!("scene:{k}"), look == "glass" && *k == now); } } s.line().add("My own photos…", "myphotos", look == "glass" && now == "mine"); m.sub("Behind the time", s).icon("photo"); } "photos" => { m.add("Choose a folder…", "act:photofolder", false).icon("folder").add("Next picture", "act:nextphoto", false).icon("next"); } "github" => { m.add("Your username…", "act:github", false).icon("person"); } "calendar" => { m.add("Online calendars…", "act:calendars", false).icon("calendar"); } "weather" => { m.add("Your city…", "act:city", false).icon("pin"); } _ => {} }
        m.add("Roll up", "roll", false).icon("minus");
        m.add("Hide this widget", "off", false).icon("eye-off");
        if mine { m.line().add("Edit…", "editmine", false).icon("note").add("Share…", "sharemine", false).icon("up").add("Delete this widget…", "trash", false).icon("x"); }
        m.line().add("Marketplace", "store", false).icon("market");
    }
    if stacked { m.line().add("Next in the stack", "next", false).icon("next").add("Take it out of the stack", "unstack", false).icon("stack"); }
    m.line().add("Lock positions", "lock", lock).icon("pin").add("Settings…", "settings", false).icon("gear");
    let Some(k) = m.show(main) else { return };
    let (k, v) = k.split_once(':').map(|(a, b)| (a.to_string(), b.to_string())).unwrap_or((k.clone(), String::new()));
    match k.as_str() {
        "title" => rename_panel(id), "settings" => settings::open(Some(if fence { 3 } else { 2 })),
        "new" => { new_panel(); }
        "trash" => delete_widget(main, id), "editmine" => sheets::edit_mine(id), "options" => sheets::options(id), "sharemine" => sheets::share(id), "store" => sheets::marketplace(None), "act" => act(&v, ""), "roll" => { app(|a| a.roll(id)); } "next" => { app(|a| if let Some((l, n)) = a.stack_of(id) { a.turn(id, (n + 1) % l.len()) }); } "unstack" => { app(|a| a.leave_stack(id)); }
        "style" => { app(|a| { a.cfg.set(&format!("wstyle.{id}"), &v); a.sync() }); }
        "wsize" => { app(|a| { a.cfg.set(&format!("wsize.{id}"), &v); a.again(id) }); } "scene" => { app(|a| { a.cfg.set("ClockStyle", &v); a.cfg.set("wstyle.clock", "glass"); a.sync() }); } "myphotos" => my_photos(main), "auto" => { app(|a| { a.cfg.set_on(&format!("fauto.{id}"), !auto); if auto { a.cfg.remove(&format!("fauto.{id}")) } a.sync(); a.redraw() }); }
        _ => { app(|a| {
            match k.as_str() {
                "sort" => a.cfg.set(&format!("sort.{id}"), &v), "icons" => a.cfg.set(&format!("ficon.{id}"), &v), "color" => if v.is_empty() { a.cfg.remove(&format!("fcolor.{id}")) } else { a.cfg.set(&format!("fcolor.{id}"), &v) },
                "delete" | "unfolder" => return a.drop_panel(id),
                "zoom" => { a.cfg.set(&format!("zoom.{id}"), &v); if let Some(i) = a.by(id) { a.wins[i].s = 0.0; a.keep(id); a.draw(i) } return }
                "off" => { a.show_widget(id, false); return }
                "lock" => { let n = !a.cfg.on("LockPositions", false); a.cfg.set_on("LockPositions", n) }
                _ => {}
            }
            a.sync()
        }); }
    }
}
/// Your own pictures behind the time.
fn my_photos(main: HWND) { if let Some(p) = os::pick_folder(main) { app(|a| { a.cfg.set_text("ClockPhotos", &p); a.cfg.set("ClockStyle", "mine"); a.cfg.set("wstyle.clock", "glass"); a.scenes.clear(); a.touch(); a.sync() }); } }
fn new_panel() -> Option<String> {
    let n = os::ask("New panel", "Name of the panel", "", false).filter(|n| !n.trim().is_empty())?;
    app(|a| {
        let id = format!("cust.{}", fence::hash(&format!("{n}{:?}", SystemTime::now())));
        let mut l: Vec<String> = a.cfg.all("custom.").into_iter().map(|x| x.1).collect(); l.push(id.clone());
        a.cfg.set_list("custom.", &l); a.cfg.set_text(&format!("title.{id}"), n.trim()); a.turn_panels(true); a.sync(); id
    })
}
/// Asks, then adds a widget someone made.
fn add_widget(main: HWND, r: std::result::Result<(Design, String), String>) {
    match r {
        Err(e) => os::message(main, "GlassDesk", &e),
        Ok((d, _)) if d.newer().is_some() => os::message(main, "GlassDesk", &crate::lang::f(crate::market::NEWER, &d.asks)),
        Ok((d, text)) => {
            let more = if d.sites.is_empty() { String::new() } else { format!("\n\n{}", crate::lang::f("It gets data from: {0}", d.sites.join(", "))) };
            let who = if d.author.is_empty() { crate::lang::plain("someone").to_string() } else { d.author.clone() }; let more = format!("{more}\n\n{}\n{}", crate::lang::t("What it can do:"), d.rights().iter().map(|r| format!("•  {}", crate::lang::t(&r.1))).collect::<Vec<_>>().join("\n"));
            if !os::sure(main, "Add widget", &format!("{}\n\n{}{more}\n\n{}", crate::lang::f2("Add “{0}” by {1}?", &d.name, &who), d.about, crate::lang::t("Only add widgets from people you trust."))) { return }
            app(|a| { let id = format!("w{}", fence::hash(&text)); let f = a.home.join("widgets"); let _ = fs::create_dir_all(&f); let text = { let mut d = d.clone(); d.strange = true; d.write() }; if fs::write(f.join(format!("{id}.glasswidget")), &text).is_ok() { a.read_designs(); a.show_widget(&id, true); a.touch() } });
        }
    }
}
fn add_file(main: HWND) { if let Some(p) = os::pick_file(main) { add_widget(main, fs::read_to_string(&p).map_err(|_| "This file can't be read.".to_string()).and_then(|t| Ok((Design::parse(&t)?, t)))) } }
fn add_code(main: HWND) { add_widget(main, Design::from_share_code(&os::clipboard())) }
fn delete_widget(main: HWND, id: &str) {
    if !os::sure(main, "Delete widget", "Delete this widget and everything it remembers?") { return }
    app(|a| a.remove_widget(id));
}
fn rename_panel(id: &str) {
    let old = app(|a| a.wins.iter().find_map(|w| if let Body::Fence(f) = &w.body { (f.id == id).then(|| f.caption.clone()) } else { None }).unwrap_or_else(|| a.cfg.text(&format!("title.{id}")))).unwrap_or_default();
    if let Some(n) = os::ask("Rename", "Name of this panel. Leave it empty for the normal name", &old, false) { app(|a| { if n.trim().is_empty() { a.cfg.remove(&format!("title.{id}")) } else { a.cfg.set_text(&format!("title.{id}"), n.trim()) } a.sync() }); }
}
/// The menu of the tray icon.
fn tray_menu() {
    let Some((now, main, hidden, fences, theme, names, h24, stacks, sec)) = app(|a| (crate::themes::now(&a.cfg).id, a.owner(), a.hidden, a.cfg.on("ShowFences", false), a.cfg.get("Theme").unwrap_or("Auto").trim().to_string(), a.designs.iter().map(|d| (d.0.clone(), d.1.clone(), a.widget_on(&d.0))).collect::<Vec<_>>(), a.cfg.on("Clock24", true), a.cfg.on("Stacks", true), a.cfg.on("ShowSeconds", false))) else { return };
    let (n, mut m) = (info::builtin().len(), os::Menu::new());
    // the marketplace has its own place, at the top
    m.add("Marketplace", "market", false).icon("market").about("Get more widgets, all free").line();
    m.add(if hidden { "Show everything" } else { "Hide everything" }, "hide", false).icon(if hidden { "eye" } else { "eye-off" }).add("Tidy the desktop into panels", "fences", fences).icon("panels");
    if fences { m.add("New panel…", "new", false).icon("plus").add("Stack files of the same type", "stacks", stacks).icon("stack"); }
    let mut s = os::Menu::new();
    for (i, (id, name, on)) in names.iter().enumerate() { if i == n { s.line(); } s.add(name, &format!("w:{id}"), *on); }
    m.line().sub("Widgets", s).icon("widgets").add("Make a widget…", "make", false).icon("star").add("Write a widget with code…", "code", false).icon("code");
    m.line().add("Organize the desktop…", "organize", false).icon("folder").add("Tidy up old files…", "cleanup", false).icon("broom");
    m.line().add("Search", "find", false).icon("find").add("Applications", "apps", false).icon("apps").add("Control Center", "control", false).icon("control");
    let mut s = os::Menu::new(); for (k, t) in [("Auto", "Same as Windows"), ("Dark", "Dark"), ("Light", "Light")] { s.add(t, &format!("theme:{k}"), theme == k); }
    s.line(); for t in crate::themes::ALL.iter().filter(|t| !t.windows()) { s.add(t.name, &format!("look:{}", t.id), t.id == now).icon(&format!("#{}", t.accent)); }
    m.line().sub("Theme", s).icon("dark").add("24-hour clock", "h24", h24).icon("clock").add("Second hand", "sec", sec).icon("clock");
    m.line().add("Good to know", "keys", false).icon("about").add("Look for updates…", "update", false).icon("refresh").add("Settings…", "settings", false).icon("gear").add("Exit", "exit", false).icon("exit");
    let Some(k) = m.show(main) else { return };
    match k.split_once(':').unwrap_or((&k, "")) {
        ("hide", _) => { app(|a| a.hide(!hidden)); }
        ("fences", _) => { app(|a| { a.turn_panels(!fences); a.sync() }); }
        ("stacks", _) => { app(|a| { a.cfg.set_on("Stacks", !stacks); a.sync() }); }
        ("new", _) => { new_panel(); }
        ("w", id) => { app(|a| { let on = a.widget_on(id); a.show_widget(id, !on) }); }
        ("settings", _) => settings::open(None), ("make", _) => sheets::studio("blank"), ("code", _) => sheets::edit(None, ""), ("organize", _) => sheets::organize(), ("cleanup", _) => sheets::cleanup(), ("keys", _) => sheets::news(1), ("update", _) => more::check(true),
        ("market", _) => sheets::marketplace(None), ("find", _) => over::open("search", ""), ("apps", _) => over::launchpad(), ("control", _) => over::open("control", ""),
        ("theme", t) => { app(|a| { a.cfg.set("Theme", t); a.restyle() }); } ("look", t) => { app(|a| a.theme(t)); }
        ("h24", _) => { app(|a| { a.cfg.set_on("Clock24", !h24); a.restyle() }); }
        ("sec", _) => { app(|a| { a.cfg.set_on("ShowSeconds", !sec); a.restyle() }); }
        ("exit", _) => unsafe { PostQuitMessage(0) },
        _ => {}
    }
}

// ---------- dropping files ----------
#[implement(IDropTarget)]
struct Drop { hwnd: HWND, ok: std::cell::Cell<bool> }
impl Drop {
    fn light(&self, on: bool) { let h = self.hwnd; app(|a| if let Some(i) = a.find(h) { if let Body::Fence(f) = &mut a.wins[i].body { if f.drop != on { f.drop = on; a.draw(i) } } }); }
    fn effect(k: MODIFIERKEYS_FLAGS, allowed: DROPEFFECT) -> DROPEFFECT { let copy = k.0 & 8 != 0; if copy && allowed.0 & 1 != 0 || allowed.0 & 2 == 0 { DROPEFFECT_COPY } else { DROPEFFECT_MOVE } }
}
impl IDropTarget_Impl for Drop_Impl {
    fn DragEnter(&self, d: Ref<'_, IDataObject>, k: MODIFIERKEYS_FLAGS, _: &POINTL, e: *mut DROPEFFECT) -> Result<()> {
        self.ok.set(d.as_ref().is_some_and(|d| !os::dropped(d).is_empty()));
        unsafe { *e = if self.ok.get() { Drop::effect(k, *e) } else { DROPEFFECT_NONE } }
        self.light(self.ok.get()); Ok(())
    }
    fn DragOver(&self, k: MODIFIERKEYS_FLAGS, _: &POINTL, e: *mut DROPEFFECT) -> Result<()> { unsafe { *e = if self.ok.get() { Drop::effect(k, *e) } else { DROPEFFECT_NONE } } Ok(()) }
    fn DragLeave(&self) -> Result<()> { self.light(false); Ok(()) }
    fn Drop(&self, d: Ref<'_, IDataObject>, k: MODIFIERKEYS_FLAGS, p: &POINTL, e: *mut DROPEFFECT) -> Result<()> {
        self.light(false);
        let l = d.as_ref().map(os::dropped).unwrap_or_default();
        let copy = unsafe { Drop::effect(k, *e) } == DROPEFFECT_COPY;
        // we move the files ourselves, so the place they came from has nothing left to do
        unsafe { *e = if copy { DROPEFFECT_COPY } else { DROPEFFECT_NONE } }
        let h = self.hwnd;
        let Some(Some((main, (id, kind, into), desks))) = app(|a| { let i = a.find(h)?; let (s, x, y) = (a.wins[i].s, a.wins[i].x, a.wins[i].y); Some((a.owner(), a.take(h, (p.x - x) as f32 / s, (p.y - y) as f32 / s)?, a.desktops.clone())) }) else { return Ok(()) };
        let what = if copy { FO_COPY } else { FO_MOVE };
        let on_desk = |q: &str| std::path::Path::new(q).parent().is_some_and(|f| desks.iter().any(|d| fence::same(&d.to_string_lossy(), &f.to_string_lossy())));
        let to = into.or(if let Kind::Folder(f) = &kind { Some(f.clone()) } else { None });
        if let Some(t) = to {
            if t == fence::RECYCLE { os::files(main, FO_DELETE, &l, None); } else if !l.iter().any(|q| fence::same(q, &t)) { os::files(main, what, &l, Some(&t)); }
            app(|a| { a.icons.remove(fence::RECYCLE); a.asked.remove(fence::RECYCLE); a.sync() });
            return Ok(());
        }
        let (here, away): (Vec<String>, Vec<String>) = l.into_iter().partition(|q| on_desk(q));
        let mut pin = here;
        if !away.is_empty() { if let Some(d) = desks.first() { let d = d.to_string_lossy().into_owned(); if os::files(main, what, &away, Some(&d)) { pin.extend(away.iter().filter_map(|q| Some(PathBuf::from(&d).join(std::path::Path::new(q).file_name()?).to_string_lossy().into_owned()))) } } }
        app(|a| a.pin(&pin, &id));
        Ok(())
    }
}

// ---------- messages from Windows ----------
extern "system" fn panel_proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        let next = match m {
            // stay under every normal window
            WM_WINDOWPOSCHANGING => { if ABOVE.load(Ordering::Relaxed) || PEEK.load(Ordering::Relaxed) || dockwin::POP.load(Ordering::Relaxed) == h.0 as isize { return LRESULT(0) } let p = &mut *(lp.0 as *mut WINDOWPOS); p.hwndInsertAfter = HWND_BOTTOM; p.flags &= !SWP_NOZORDER; return LRESULT(0) }
            WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize),
            WM_LBUTTONDOWN => { if ABOVE.load(Ordering::Relaxed) { let _ = SetWindowPos(h, Some(HWND_TOP), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } app(|a| a.down(h, lp)) }
            WM_LBUTTONDBLCLK => app(|a| a.double(h, lp)),
            WM_MOUSEMOVE => app(|a| a.moving(h, lp)),
            WM_LBUTTONUP => app(|a| a.up(h, lp)),
            WM_RBUTTONUP => app(|a| { let i = a.find(h)?; let (x, y) = a.wins[i].at(lp); let t = if let Body::Fence(f) = &a.wins[i].body { if let Hit::Tile(t) = f.hit(x, y) { f.at(t).map(|_| t) } else { None } } else { None }; Some(Later::Menu(a.wins[i].id.clone(), t)) }).flatten(),
            WM_MOUSEWHEEL => { let d = (wp.0 >> 16) as i16 as f32; app(|a| if let Some(i) = a.find(h) {
                // over the dots, or over a widget: the next one in the stack
                let mut p = POINT { x: (lp.0 & 0xffff) as i16 as i32, y: (lp.0 >> 16 & 0xffff) as i16 as i32 }; let _ = ScreenToClient(h, &mut p); let (x, y) = (p.x as f32 / a.wins[i].s - PAD, p.y as f32 / a.wins[i].s - PAD); let id = a.wins[i].id.clone();
                if matches!(&a.wins[i].body, Body::Widget(q) if q.rolls(x, y)) && !a.wins[i].roll { a.happen(i, code::Did::Wheel(x, y, -d / 120.0)); return }
                if let Some((l, now)) = a.stack_of(&id).filter(|_| y > a.wins[i].size().1 || matches!(a.wins[i].body, Body::Widget(_))) { let n = l.len(); a.turn(&id, if d < 0.0 { (now + 1) % n } else { (now + n - 1) % n }); return }
                if let Body::Fence(f) = &mut a.wins[i].body { if f.wheel(-d / 120.0 * 84.0) { a.wants(); a.draw(i) } }
            }); None }
            WM_TIMER if wp.0 == motion::TIMER => { app(|a| a.step(h)); None }
            frames::WM_FRAME => { app(|a| a.step(h)); frames::done(h); None }
            // the mouse was taken away in the middle of a drag
            WM_CAPTURECHANGED => app(|a| { if !matches!(a.press, Press::Pull { .. }) || lp.0 == h.0 as isize { return None } a.press = Press::None; let i = a.find(h)?; let (x, y) = if let Body::Widget(w) = &a.wins[i].body { w.mouse?.at } else { return None }; Some(a.let_go(i, x, y)) }).flatten(),
            WM_MOUSELEAVE => { app(|a| if let Some(i) = a.find(h) { if matches!(a.press, Press::None) { a.mouse_at(i, None, Some(false)) } if let Body::Fence(f) = &mut a.wins[i].body { f.inside = false; let shut = f.auto && !f.rolled; f.rolled |= f.auto; if shut || f.hover.is_some() || f.hover_title { f.hover = None; f.hover_title = false; a.draw(i) } } }); None }
            WM_SETCURSOR => { if CORNER.load(Ordering::Relaxed) && app(|a| a.find(h).is_some_and(|i| matches!(a.wins[i].body, Body::Widget(_)) && a.wins[i].id != "pop") && !a.cfg.on("LockPositions", false)) == Some(true) { SetCursor(LoadCursorW(None, IDC_SIZENWSE).ok()); return LRESULT(1) } if app(|a| a.find(h).is_some_and(|i| a.wins[i].hand)).unwrap_or(false) { SetCursor(LoadCursorW(None, IDC_HAND).ok()); return LRESULT(1) } return DefWindowProcW(h, m, wp, lp) }
            _ => return DefWindowProcW(h, m, wp, lp),
        };
        if let Some(l) = next { later(l) }
        LRESULT(0)
    }
}
extern "system" fn main_proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        if os::menu_message(m, wp, lp) { return LRESULT(0) }
        match m {
            WM_TIMER if wp.0 == 3 => side::start_check(h),
            WM_TIMER => { app(|a| if wp.0 == 2 { a.dock_tick(); a.bar_tick() } else { a.tick() }); }
            WM_NET => { app(|a| a.answers()); }
            notes::WM_NOTES => { app(|a| if a.side_open() { a.over_draw() }); }
            WM_ICONS => { app(|a| { let (own, l): (Vec<_>, Vec<_>) = std::mem::take(&mut *a.icon_rx.lock().unwrap()).into_iter().partition(|x| x.0.starts_with("dock:") || x.0.starts_with("over:")); for (p, i) in own { if p.starts_with("dock:") { a.dock_icon(p[5..].to_string(), i) } else { a.over_icon(p[5..].to_string(), i) } } let got: HashSet<String> = l.iter().map(|x| x.0.clone()).collect(); for (p, i) in l { a.icons.insert(p, i.map(Rc::new)); } for i in 0..a.wins.len() { if matches!(&a.wins[i].body, Body::Fence(f) if f.items.iter().any(|q| got.contains(&q.path))) { a.draw(i) } } }); }
            WM_TRAY => match lp.0 as u32 { WM_RBUTTONUP | WM_CONTEXTMENU => tray_menu(), WM_LBUTTONUP => { app(|a| { let n = !a.hidden; a.hide(n) }); } 0x405 => { let (u, c) = app(|a| (a.update.take(), std::mem::take(&mut a.clean_asked))).unwrap_or_default(); if let Some(u) = u { more::offer(h, u) } else if c { sheets::cleanup() } } _ => {} },
            WM_DO if wp.0 == 9 => { app(|a| a.feed()); }
            WM_DO if wp.0 == 10 => more::found(), WM_DO if wp.0 == 11 => os::message(h, "Updates", "The update couldn't be downloaded. Try again later."), WM_DO if wp.0 == 12 => PostQuitMessage(0), WM_DO if wp.0 == 13 => { app(|a| a.remind()); }
            WM_DO if wp.0 == 15 => { app(|a| a.live_in()); popup::live_in(); }
            WM_DO if wp.0 == 16 => later(Later::Acts(app(|a| std::mem::take(&mut a.wishes)).unwrap_or_default())),
            WM_DO => { for c in app(|a| std::mem::take(&mut a.todo)).unwrap_or_default() { over::command(&c) } }
            WM_INDEX => { app(|a| a.index_mix()); }
            WM_SYS => { app(|a| { a.over_draw(); a.bar_draw(); for i in 0..a.wins.len() { if a.wins[i].id == "quick" || matches!(&a.wins[i].body, Body::Widget(x) if x.shows_pc()) { a.paint(i) } } }); }
            WM_CLIPBOARDUPDATE => { app(|a| { a.copied(); if let Some(i) = a.by("clip") { a.paint(i) } }); }
            WM_HOTKEY if wp.0 >= 5 => match wp.0 { 5 | 6 => over::open("search", ""), 7 => over::launchpad(), 8 => over::mission(), 9 => shell::next_window(), _ => {} },
            WM_HOTKEY => { app(|a| match wp.0 { 1 => { let n = !a.hidden; a.hide(n) } 2 => { let n = !a.peek; a.peek(n) } 4 => a.rescue(), _ => a.peek(false) }); }
            WM_SETTINGS => settings::open(None),
            WM_SETTINGCHANGE => { app(|a| { let d = App::is_dark(&a.cfg); if d != a.dark { a.restyle() } a.wallpaper() }); }
            WM_DISPLAYCHANGE => { app(|a| { a.monitors(); a.wallpaper(); let l: Vec<String> = a.wins.iter().filter(|w| !os::on_a_screen(w.rect())).map(|w| w.id.clone()).collect(); for id in l { if let Some(i) = a.by(&id) { let (x, y) = a.free(&a.wins[i], matches!(a.wins[i].body, Body::Fence(_))); a.wins[i].x = x; a.wins[i].y = y; a.draw(i) } } }); }
            WM_CLOSE | WM_ENDSESSION => { app(|a| a.save(true)); if m == WM_CLOSE { PostQuitMessage(0) } }
            // Explorer started again: it forgot the tray icon and took our windows with it
            m if m != 0 && m == RegisterWindowMessageW(w!("TaskbarCreated")) => { app(|a| { a.tray(NIM_ADD); a.revive(); a.dock_apply(); a.bar_apply() }); }
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
