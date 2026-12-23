//! More for the widgets: your photos, GitHub, the quick settings, the graphics card, your online calendars, and how widgets look, stack and roll up.
use super::*;
use crate::{code::Glassy, fence::Glass, sys};
use std::sync::atomic::AtomicBool;

pub(super) const NAMES: [(&str, &str, bool); 17] = [("clock", "ShowClock", true), ("calendar", "ShowCalendar", true), ("system", "ShowSystem", true), ("weather", "ShowWeather", true), ("todo", "ShowTodo", true), ("notes", "ShowNotes", false), ("countdown", "ShowCountdown", false), ("quote", "ShowQuote", false),
    ("network", "ShowNetwork", false), ("focus", "ShowFocus", false), ("music", "ShowMusic", false), ("day", "ShowDay", false), ("photos", "ShowPhotos", false), ("github", "ShowGitHub", false), ("quick", "ShowQuick", false), ("game", "ShowGame", false), ("clip", "ShowClip", false)];
static PHOTO: Mutex<Option<(String, Option<Pixmap>)>> = Mutex::new(None);

// ---------- the graphics card ----------
static GPU: Mutex<Value> = Mutex::new(Value::Null);
static GPU_ON: AtomicBool = AtomicBool::new(false);
/// Load and memory come from the counters Task Manager uses, for every brand. Heat comes from the NVIDIA driver, when there is one.
fn gpu_thread() {
    use windows::Win32::System::{LibraryLoader::*, Performance::*, Registry::*};
    static STARTED: AtomicBool = AtomicBool::new(false); if STARTED.swap(true, Ordering::Relaxed) { return }
    std::thread::spawn(|| unsafe {
        // the card with the most memory: its name and how much it has
        let (mut name, mut total) = (String::new(), 0u64);
        for i in 0..12 {
            let k = os::w(&format!("SYSTEM\\CurrentControlSet\\Control\\Class\\{{4d36e968-e325-11ce-bfc1-08002be10318}}\\{i:04}")); let mut b = [0u8; 512]; let mut n = 8u32;
            let m = if RegGetValueW(HKEY_LOCAL_MACHINE, os::pc(&k), w!("HardwareInformation.qwMemorySize"), RRF_RT_ANY, None, Some(b.as_mut_ptr() as *mut _), Some(&mut n)).is_ok() && n == 8 { u64::from_le_bytes(b[..8].try_into().unwrap()) } else { 0 };
            let mut n = 512u32; if RegGetValueW(HKEY_LOCAL_MACHINE, os::pc(&k), w!("DriverDesc"), RRF_RT_REG_SZ, None, Some(b.as_mut_ptr() as *mut _), Some(&mut n)).is_err() { continue }
            let d: Vec<u16> = b[..n as usize].chunks_exact(2).map(|c| u16::from_le_bytes([c[0], c[1]])).take_while(|c| *c != 0).collect();
            if m > total || name.is_empty() { total = m; name = String::from_utf16_lossy(&d).replace("(R)", "").replace("(TM)", "").trim().to_string() }
        }
        let mut q = PDH_HQUERY::default(); let (mut load, mut mem) = (PDH_HCOUNTER::default(), PDH_HCOUNTER::default());
        if PdhOpenQueryW(None, 0, &mut q) != 0 { return }
        let a = PdhAddEnglishCounterW(q, w!("\\GPU Engine(*)\\Utilization Percentage"), 0, &mut load) == 0; let b = PdhAddEnglishCounterW(q, w!("\\GPU Adapter Memory(*)\\Dedicated Usage"), 0, &mut mem) == 0;
        PdhCollectQueryData(q);
        let all = |c: PDH_HCOUNTER| -> Vec<(String, f64)> {
            let (mut size, mut n) = (0u32, 0u32); let kind = PDH_FMT(PDH_FMT_DOUBLE.0 | 0x8000); PdhGetFormattedCounterArrayW(c, kind, &mut size, &mut n, None); if size == 0 || size > 8 << 20 { return vec![] }
            let mut buf = vec![0u64; size as usize / 8 + 2]; let p = buf.as_mut_ptr() as *mut PDH_FMT_COUNTERVALUE_ITEM_W;
            if PdhGetFormattedCounterArrayW(c, kind, &mut size, &mut n, Some(p)) != 0 { return vec![] }
            std::slice::from_raw_parts(p, n as usize).iter().filter(|i| i.FmtValue.CStatus <= 1).map(|i| (i.szName.to_string().unwrap_or_default(), i.FmtValue.Anonymous.doubleValue)).collect()
        };
        type Init = unsafe extern "C" fn() -> i32; type Get = unsafe extern "C" fn(u32, *mut *mut std::ffi::c_void) -> i32; type Heat = unsafe extern "C" fn(*mut std::ffi::c_void, i32, *mut u32) -> i32;
        let heat: Option<(Heat, *mut std::ffi::c_void)> = (|| {
            let l = LoadLibraryExW(w!("nvml.dll"), None, LOAD_LIBRARY_SEARCH_SYSTEM32).ok()?;
            let init: Init = std::mem::transmute(GetProcAddress(l, s!("nvmlInit_v2"))?); let get: Get = std::mem::transmute(GetProcAddress(l, s!("nvmlDeviceGetHandleByIndex_v2"))?); let heat: Heat = std::mem::transmute(GetProcAddress(l, s!("nvmlDeviceGetTemperature"))?);
            let mut d = std::ptr::null_mut(); (init() == 0 && get(0, &mut d) == 0).then_some((heat, d))
        })();
        loop {
            std::thread::sleep(Duration::from_secs(2));
            if !GPU_ON.load(Ordering::Relaxed) || PdhCollectQueryData(q) != 0 { continue }
            // like Task Manager: every app on one engine together, then the busiest engine
            let mut e: HashMap<String, f64> = HashMap::new(); if a { for (n, v) in all(load) { *e.entry(n.find("luid_").map_or(n.clone(), |i| n[i..].to_string())).or_default() += v } }
            let used = if b { all(mem).into_iter().map(|x| x.1).fold(0.0, f64::max) } else { 0.0 };
            let t = heat.and_then(|(f, d)| { let mut t = 0u32; (f(d, 0, &mut t) == 0).then_some(t) });
            let mut v = json!({ "name": name, "used": used, "total": total, "temp": t });
            if !e.is_empty() { v["load"] = json!((e.values().cloned().fold(0.0, f64::max) / 100.0).min(1.0)) }
            *GPU.lock().unwrap() = v;
        }
    });
}

impl App {
    /// What our own widgets may know, besides the settings.
    pub(super) fn more(&self, cfg: &mut Value) {
        let c = &self.cfg; let on = |id| self.by(id).is_some();
        cfg["github"] = json!(c.text("GitHubUser").trim()); cfg["cover"] = json!(self.wins.iter().any(|w| w.id == "music" && matches!(&w.body, Body::Widget(x) if x.pics.contains_key("cover"))));
        if on("clip") || on("pop") { cfg["clips"] = json!(self.clips.iter().take(8).map(|t| t.split_whitespace().collect::<Vec<_>>().join(" ").chars().take(90).collect::<String>()).collect::<Vec<_>>()) }
        if on("quick") || on("pop") { let mut s = sys::now(); s["dark"] = json!(os::dark_mode()); cfg["sys"] = s }
        if on("game") || on("pop") { cfg["gpu"] = GPU.lock().unwrap().clone() }
        cfg["photo"] = json!(self.photo.0.is_some());
        if !self.events.is_empty() {
            let now = chrono::Local::now().naive_local(); let h24 = c.on("Clock24", true);
            let l: Vec<Value> = self.events.iter().filter(|e| e.all_day || e.at + chrono::Duration::hours(1) > now).take(80).map(|e| json!({ "day": e.at.format("%Y-%m-%d").to_string(), "time": if e.all_day { String::new() } else { e.at.format(if h24 { "%H:%M" } else { "%-I:%M %p" }).to_string() }, "title": e.title })).collect();
            cfg["events"] = json!(l)
        }
    }
    /// Every second: what the widgets on the screen need next.
    pub(super) fn feed(&mut self) {
        let on = |a: &App, id: &str| a.by(id).is_some();
        let game = on(self, "game"); GPU_ON.store(game, Ordering::Relaxed); if game { gpu_thread() }
        if on(self, "quick") && self.ticks % 15 == 1 { sys::ask("look:", self.main.0 as isize, WM_SYS) }
        if on(self, "photos") && Instant::now() >= self.photo_next { self.photo(false) }
        if let Some((_, p)) = PHOTO.lock().unwrap().take() { self.photo.0 = p.map(Rc::new); if let Some(i) = self.by("photos") { if let Body::Widget(w) = &mut self.wins[i].body { match &self.photo.0 { Some(p) => { w.pics.insert("photo".into(), p.clone()); } None => { w.pics.remove("photo"); } } } self.paint(i) } }
        if on(self, "music") && os::COVER_NEW.swap(false, Ordering::Relaxed) { let p = os::COVER.lock().unwrap().take().map(Rc::new); if let Some(i) = self.by("music") { if let Body::Widget(w) = &mut self.wins[i].body { match p { Some(p) => { w.pics.insert("cover".into(), p); } None => { w.pics.remove("cover"); } } } self.paint(i) } }
        if (on(self, "calendar") || on(self, "pop")) && Instant::now() >= self.events_next { self.calendars() }
    }
    /// Takes another picture from your folder. It's made smaller on another thread.
    pub(super) fn photo(&mut self, soon: bool) {
        self.photo_next = Instant::now() + Duration::from_secs(60 * self.cfg.num("PhotoMinutes", 10.0).clamp(1.0, 240.0) as u64);
        let dir = self.cfg.text("PhotoFolder"); if dir.is_empty() { return }
        let last = self.photo.1; self.photo.1 += 1; let s = self.by("photos").map_or(1.5, |i| self.wins[i].s).max(1.0); let (main, seed) = (self.main.0 as isize, SystemTime::now().duration_since(SystemTime::UNIX_EPOCH).map_or(0, |d| d.subsec_nanos() as usize / 1000)); let _ = soon;
        std::thread::spawn(move || {
            let mut l = pictures(&dir, 2); l.sort(); let p = if l.is_empty() { None } else { (0..4).find_map(|k| { let f = &l[(seed + last + k * 7) % l.len()]; if fs::metadata(f).ok()?.len() > 60 << 20 { return None } let b = gfx::decode_turned(&fs::read(f).ok()?)?; let k = (320.0 * s / b.width() as f32).max(240.0 * s / b.height() as f32).min(1.0); Some(gfx::shrink(&b, 0, 0, b.width(), b.height(), (b.width() as f32 * k) as u32, (b.height() as f32 * k) as u32)) }) };
            *PHOTO.lock().unwrap() = Some((dir, p)); unsafe { let _ = PostMessageW(Some(HWND(main as *mut _)), WM_DO, WPARAM(9), LPARAM(0)); }
        });
    }
    /// Asks for the calendars you connected, every half hour.
    pub(super) fn calendars(&mut self) {
        self.events_next = Instant::now() + Duration::from_secs(1800); self.feeds.clear();
        for u in self.cfg.get("CalendarIcs").unwrap_or("").split(['|', ' ']).map(str::trim).filter(|u| !u.is_empty()) {
            let u = u.replacen("webcal://", "https://", 1); let Some(host) = u.strip_prefix("https://").and_then(|r| r.split(['/', '?']).next()) else { continue };
            self.feeds.push((u.clone(), vec![])); self.net.fetch(&u, vec![host.to_lowercase()], false);
        }
        if self.feeds.is_empty() && !self.events.is_empty() { self.events.clear(); if let Some(i) = self.by("calendar") { self.paint(i) } }
    }
    /// A calendar came in. True when this address was one of them.
    pub(super) fn calendar_in(&mut self, u: &str, r: &std::result::Result<String, String>) -> bool {
        let Some(f) = self.feeds.iter_mut().find(|f| f.0 == u) else { return false };
        match r.as_ref().ok().and_then(|t| info::events(t, chrono::Local::now().date_naive())) { Some(l) => { f.1 = l; self.events = self.feeds.iter().flat_map(|f| f.1.iter().cloned()).collect(); self.events.sort_by(|a, b| a.at.cmp(&b.at)); self.calendar_error = false } None => { self.calendar_error = true; self.events_next = Instant::now() + Duration::from_secs(300) } }
        self.touch(); true
    }

    // ---------- glass ----------
    /// What lies behind a piece of the desktop, seen through this kind of glass.
    pub(super) fn pane(&self, r: RECT, g: Glass, radius: f32, s: f32) -> Pixmap {
        let Some(sharp) = self.sharp.as_ref().filter(|_| g != Glass::Frosted) else { return self.glass(r) };
        let (m, _) = os::screen_at((r.left + r.right) / 2, (r.top + r.bottom) / 2);
        let (mw, mh, iw, ih) = ((m.right - m.left) as f32, (m.bottom - m.top) as f32, sharp.width() as f32, sharp.height() as f32); let k = (mw / iw).max(mh / ih);
        let (x, y) = ((iw - mw / k) / 2.0 + (r.left - m.left) as f32 / k, (ih - mh / k) / 2.0 + (r.top - m.top) as f32 / k); let (w, h) = ((r.right - r.left).max(1) as u32, (r.bottom - r.top).max(1) as u32);
        if g == Glass::Clear { let mut c = Canvas::new(w as f32, h as f32, 1.0); let t = tiny_skia::Transform::from_row(k, 0.0, 0.0, k, -x * k, -y * k); c.px.draw_pixmap(0, 0, sharp.as_ref(), &tiny_skia::PixmapPaint { quality: tiny_skia::FilterQuality::Bilinear, ..Default::default() }, t, None); return c.px }
        let mut p = gfx::lens(sharp, [x, y, w as f32 / k, h as f32 / k], w, h, radius * s, s);
        if g == Glass::LiquidSoft { let edge = p.clone(); gfx::blur(&mut p, (3.0 * s) as usize); rim(&mut p, &edge, (3.0 * s) as usize, radius * s) }
        p
    }
    pub(super) fn style_of(&self, id: &str) -> Option<Glass> { match self.look_of(id) { "mac" | "liquid" => Some(if self.cfg.get("LiquidKind").is_some_and(|k| k.trim() == "regular") { Glass::LiquidSoft } else { Glass::Liquid }), "glass" => Some(match self.look.glass { Glass::Clear => Glass::Clear, _ => Glass::Frosted }), _ => None } }
    /// The look of a widget: "card", "mac" (liquid glass) or "glass". A clock with your own photos is on glass until you choose something else.
    pub(super) fn look_of(&self, id: &str) -> &str { self.cfg.get(&format!("wstyle.{id}")).or(self.cfg.get("WidgetLook").filter(|_| id != "clock" || self.cfg.get("ClockStyle").is_none_or(|c| c.trim() != "mine"))).unwrap_or(if id == "clock" && self.cfg.get("ClockStyle").is_some_and(|c| c.trim() == "mine") { "glass" } else { "card" }).trim() }
    /// What a widget on glass has behind it: "photo", "sky" or nothing.
    pub(super) fn scene_of(&self, id: &str) -> Option<&'static str> {
        if self.look_of(id) != "glass" { return None }
        match id { "clock" => match self.cfg.get("ClockStyle").unwrap_or("photo").trim() { "off" => None, "drawn" => Some("sky"), _ => Some("photo") }, "weather" if self.cfg.on("WeatherScene", true) && !self.forecast.is_null() => Some("photo"), _ => None }
    }
    /// The picture for that, as big as the widget. It's kept until the time of day or the weather needs another one.
    fn scene(&mut self, id: &str, w: u32, h: u32) -> Option<Rc<Pixmap>> {
        use {crate::scenes, chrono::Timelike}; let now = chrono::Local::now(); let kind = self.scene_of(id)?;
        let key = if id == "weather" { scenes::kind(self.forecast["code"].as_i64().unwrap_or(2), self.forecast["day"] != false).to_string() } else if kind == "sky" { format!("{:.1}", now.hour() as f32 + (now.minute() / 6) as f32 / 10.0) }
            else if self.cfg.get("ClockStyle").is_some_and(|c| c.trim() == "mine") { let mut l = pictures(&self.cfg.text("ClockPhotos"), 1); l.sort_by_key(|p| p.to_string_lossy().to_lowercase()); if l.is_empty() { scenes::photo_name(now.hour()).into() } else { use chrono::Datelike; l[(now.ordinal() as usize * 48 + now.hour() as usize * 2 + now.minute() as usize / 30) % l.len()].to_string_lossy().into_owned() } } else { scenes::photo_name(now.hour()).to_string() };
        let sign = format!("{key}|{w}|{h}"); if let Some(s) = self.scenes.iter().find(|s| s.0 == id && s.1 == sign) { return Some(s.2.clone()) }
        let p = if id == "weather" { scenes::weather(&key, w, h) } else if kind == "sky" { scenes::sky(key.parse().unwrap_or(12.0), w, h) } else { let own = if key.contains(['\\', '/']) { fs::read(&key).ok().filter(|b| b.len() < 60 << 20).and_then(|b| gfx::decode_turned(&b)) } else { None }; scenes::cover(&own.or_else(|| scenes::photo(if key.contains(['\\', '/']) { "day" } else { &key }))?, w, h) };
        let p = Rc::new(p); self.scenes.retain(|s| s.0 != id); self.scenes.push((id.into(), sign, p.clone())); Some(p)
    }
    pub(super) fn wants_sharp(&self) -> bool { self.cfg.on("DockOn", false) && self.cfg.get("DockLook").is_some_and(|l| l.trim() == "clear") || self.look.glass != Glass::Frosted && self.cfg.on("ShowFences", false) || self.designs.iter().any(|d| self.widget_on(&d.0) && self.style_of(&d.0).is_some_and(|g| g != Glass::Frosted)) }
    pub(super) fn dress(&mut self, i: usize) {
        let g = self.style_of(&self.wins[i].id).filter(|_| self.wins[i].id != "pop"); let (r, s) = (self.wins[i].rect(), self.wins[i].s);
        let new = g.map(|g| { let liquid = matches!(g, Glass::Liquid | Glass::LiquidSoft); let pic = self.pane(r, g, 24.0, s); let a = if g == Glass::Liquid { 0.3 } else if liquid { 0.34 } else { (self.look.tint + if self.dark { 0.12 } else { 0.3 }).min(0.9) }; let a = gfx::readable(&pic, self.dark, a); (pic, a, liquid) });
        let art = g.and_then(|_| { let id = self.wins[i].id.clone(); self.scene(&id, (r.right - r.left).max(1) as u32, (r.bottom - r.top).max(1) as u32) });
        let new = new.map(|(mut pic, mut a, liquid)| { if let Some(p) = art { let id = self.wins[i].id.as_str(); let (w, h) = (pic.width() as f32, pic.height() as f32); let mut t = Canvas { px: pic, s: 1.0, ox: 0.0, oy: 0.0 }; t.rect(0.0, 0.0, w, h, 0.0, &gfx::Brush::across(vec![gfx::alpha(self.look.ends[0], a * 0.85), gfx::alpha(self.look.ends[1], a)], 90.0, 0.0, 0.0, w, h)); pic = t.px; let (from, to) = if id == "weather" { (0.3, 0.62) } else if self.scene_of(id) == Some("sky") { (1.0, 2.0) } else { (0.4, 0.86) }; crate::scenes::over(&mut pic, (*p).clone(), from, to); a = 0.0 }
            Glassy { pic, ends: self.look.ends, a, liquid } });
        if let Body::Widget(w) = &mut self.wins[i].body { w.glass = new }
    }

    // ---------- stacks ----------
    fn stack_lists(&self) -> Vec<Vec<String>> { self.cfg.all("group.").into_iter().map(|x| x.1.split(',').map(|i| i.trim().to_string()).filter(|i| !i.is_empty()).collect::<Vec<_>>()).filter(|l| l.len() > 1).collect() }
    /// Which panels and widgets are behind another one in a stack now.
    pub(super) fn stack_up(&mut self, there: &dyn Fn(&str) -> bool) -> Vec<String> {
        self.stacks = self.stack_lists().into_iter().map(|l| l.into_iter().filter(|i| there(i)).collect::<Vec<_>>()).filter(|l| l.len() > 1).collect();
        self.stacks.iter().flat_map(|l| l[1..].iter().cloned()).collect()
    }
    /// The stack a panel shows: its members in an order that stays the same, and which one it is.
    pub(super) fn stack_of(&self, id: &str) -> Option<(Vec<String>, usize)> {
        let l = self.stacks.iter().find(|l| l[0] == id)?; let low = l.iter().enumerate().min_by_key(|x| x.1.clone())?.0; let n = l.len();
        Some(((0..n).map(|k| l[(low + k) % n].clone()).collect(), (n - low) % n))
    }
    pub(super) fn turn(&mut self, id: &str, to: usize) {
        let Some((l, now)) = self.stack_of(id) else { return }; if to == now { return } let next = l[to % l.len()].clone(); let Some(i) = self.by(id) else { return }; let r = self.wins[i].rect();
        let all: Vec<String> = self.stack_lists().into_iter().map(|mut l| { if l.iter().any(|x| x == id) { while l[0] != next { l.rotate_left(1) } } l.join(",") }).collect(); self.cfg.set_list("group.", &all);
        let old = self.cfg.rect(&next); let same = matches!(self.wins[i].body, Body::Fence(_)); let (w, h) = if same { (r.right - r.left, if let Body::Fence(f) = &self.wins[i].body { (f.h * self.wins[i].s) as i32 } else { 0 }) } else { old.map_or((0, 0), |o| (o[2], o[3])) };
        self.cfg.set_rect(&next, [r.left, r.top, w, h]); self.sync()
    }
    /// The panel or widget under the middle of the one you let go, if they can be stacked.
    pub(super) fn under(&self, id: &str) -> Option<String> {
        let i = self.by(id)?; let r = self.wins[i].rect(); let (x, y) = ((r.left + r.right) / 2, (r.top + r.bottom) / 2); let fence = matches!(self.wins[i].body, Body::Fence(_));
        self.wins.iter().filter(|w| w.id != id && w.id != "pop" && matches!(w.body, Body::Fence(_)) == fence).find(|w| { let q = w.rect(); let (a, b) = ((q.right - q.left) / 4, (q.bottom - q.top) / 4); x > q.left + a && x < q.right - a && y > q.top + b && y < q.bottom - b }).map(|w| w.id.clone())
    }
    pub(super) fn join(&mut self, id: &str, to: &str) {
        let mut l = self.stack_lists(); for g in &mut l { g.retain(|x| x != id) }
        match l.iter_mut().find(|g| g.iter().any(|x| x == to)) { Some(g) => g.insert(0, id.into()), None => l.push(vec![id.into(), to.into()]) }
        l.retain(|g| g.len() > 1); self.cfg.set_list("group.", &l.iter().map(|g| g.join(",")).collect::<Vec<_>>());
        if let (Some(a), Some(b)) = (self.by(id), self.by(to)) { let (r, q) = (self.wins[b].rect(), self.wins[a].rect()); self.cfg.set_rect(id, if matches!(self.wins[a].body, Body::Fence(_)) { [r.left, r.top, r.right - r.left, if let Body::Fence(f) = &self.wins[b].body { (f.h * self.wins[b].s) as i32 } else { 0 }] } else { [r.left, r.top, q.right - q.left, q.bottom - q.top] }); let id = id.to_string(); self.place(&id) }
        self.sync()
    }
    /// Puts a panel where the settings say it is.
    pub(super) fn place(&mut self, id: &str) { if let (Some(i), Some(r)) = (self.by(id), self.cfg.rect(id)) { let w = &mut self.wins[i]; w.x = r[0]; w.y = r[1]; let s = w.s; if let Body::Fence(f) = &mut w.body { f.w = (r[2] as f32 / s).max(170.0); f.h = (r[3] as f32 / s).max(110.0); f.clamp() } self.draw(i) } }
    pub(super) fn leave_stack(&mut self, id: &str) {
        let mut l = self.stack_lists(); for g in &mut l { g.retain(|x| x != id) } l.retain(|g| g.len() > 1); self.cfg.set_list("group.", &l.iter().map(|g| g.join(",")).collect::<Vec<_>>());
        if let Some(r) = self.cfg.rect(id) { let d = (36.0 * self.by(id).map_or(1.0, |i| self.wins[i].s)) as i32; self.cfg.set_rect(id, [r[0] + d, r[1] + d, r[2], r[3]]); let id = id.to_string(); self.place(&id) }
        self.sync()
    }
    pub(super) fn roll(&mut self, id: &str) {
        let Some(i) = self.by(id) else { return }; let on = !self.wins[i].roll; self.wins[i].roll = on; if !on { self.raise(i) } if on { self.cfg.set(&format!("col.{id}"), "1") } else { self.cfg.remove(&format!("col.{id}")) } self.paint(i)
    }

    // ---------- other monitors ----------
    /// Docked or undocked: every set of monitors keeps its own places for the panels.
    pub(super) fn monitors(&mut self) {
        if !self.cfg.on("PerDisplayLayouts", true) { return }
        let mut l: Vec<String> = os::screens().iter().map(|r| format!("{}_{}_{}_{}", r.left, r.top, r.right - r.left, r.bottom - r.top)).collect(); l.sort();
        let mut h = 2166136261u32; for c in l.join("|").bytes() { h = (h ^ c as u32).wrapping_mul(16777619) } let key = format!("d{h:08x}");
        let old = self.cfg.get("DisplayKey").unwrap_or("").trim().to_string(); if key == old { return }
        if !old.is_empty() {
            for (k, _) in self.cfg.all(&format!("lay.{old}.")) { self.cfg.remove(&format!("lay.{old}.{k}")) }
            for (k, v) in self.cfg.all("pos.") { self.cfg.set(&format!("lay.{old}.{k}"), &v) }
            let saved = self.cfg.all(&format!("lay.{key}."));
            if !saved.is_empty() { for (k, _) in self.cfg.all("pos.") { self.cfg.remove(&format!("pos.{k}")) } for (k, v) in saved { self.cfg.set(&format!("pos.{k}"), &v) } }
        }
        self.cfg.set("DisplayKey", &key);
        for id in self.wins.iter().map(|w| w.id.clone()).collect::<Vec<_>>() { self.place(&id) }
    }
}
/// Keeps the sharp edge of the glass on a blurred picture.
fn rim(p: &mut Pixmap, sharp: &Pixmap, n: usize, r: f32) {
    let (w, h) = (p.width() as usize, p.height() as usize); let (d, s) = (p.data_mut(), sharp.data()); let r = r as usize;
    for y in 0..h { for x in 0..w { let (ex, ey) = (x.min(w - 1 - x), y.min(h - 1 - y)); let e = if ex < r && ey < r { let (a, b) = ((r - ex) as f32, (r - ey) as f32); (r as f32 - (a * a + b * b).sqrt()).max(0.0) as usize } else { ex.min(ey) }; if e < n { let i = (y * w + x) * 4; let k = 1.0 - e as f32 / n as f32; for c in 0..3 { d[i + c] = (d[i + c] as f32 * (1.0 - k) + s[i + c] as f32 * k) as u8 } } } }
}
pub(super) fn pictures(dir: &str, deep: u32) -> Vec<PathBuf> {
    let Ok(d) = fs::read_dir(dir) else { return vec![] }; let mut l = vec![];
    for f in d.flatten().take(5000) { let p = f.path(); if p.is_dir() { if deep > 0 && l.len() < 5000 { l.extend(pictures(&p.to_string_lossy(), deep - 1)) } } else if p.extension().is_some_and(|e| ["jpg", "jpeg", "png", "webp", "bmp", "gif"].contains(&e.to_string_lossy().to_lowercase().as_str())) { l.push(p) } }
    l
}
/// Things the clicks on these widgets ask for.
pub(super) fn act(main: HWND, k: &str, v: &str) {
    match k {
        "photofolder" => if let Some(p) = os::pick_folder(main) { app(|a| { a.cfg.set_text("PhotoFolder", &p); a.photo(true); a.touch() }); },
        "nextphoto" => { app(|a| a.photo(true)); }
        "github" => if let Some(n) = os::ask("GitHub", "Your username on GitHub. Only public numbers are shown, no sign-in", &app(|a| a.cfg.text("GitHubUser")).unwrap_or_default(), false) { let n: String = n.trim().trim_start_matches('@').rsplit('/').next().unwrap_or("").chars().filter(|c| c.is_ascii_alphanumeric() || *c == '-').take(39).collect(); app(|a| { a.cfg.set_text("GitHubUser", &n); a.touch(); if let Some(i) = a.by("github") { a.paint(i) } }); },
        "sys" => sys::ask(v, main.0 as isize, WM_SYS),
        "copy" => { if let Some(Some(t)) = app(|a| a.clips.get(v.parse::<usize>().unwrap_or(99)).cloned()) { sys::copy_text(&t); } }
        "calendars" => if let Some(t) = os::ask("Online calendars", "The private iCal link of your Google, Outlook or iCloud calendar. One on each line. Leave it empty for none", &app(|a| a.cfg.get("CalendarIcs").unwrap_or("").split(['|', ' ']).filter(|x| !x.is_empty()).collect::<Vec<_>>().join("\n")).unwrap_or_default(), true) {
            let l: Vec<String> = t.lines().map(|l| l.trim().replacen("webcal://", "https://", 1)).filter(|l| !l.is_empty()).collect();
            if l.iter().any(|u| !u.starts_with("https://") || u.contains(['|', ' '])) { return os::message(main, "Online calendars", "A calendar link starts with https:// or webcal://.\n\nGoogle Calendar: Settings › your calendar › Secret address in iCal format.") }
            app(|a| { a.cfg.set("CalendarIcs", &l.join(" ")); a.calendars(); a.touch() });
        },
        _ => {}
    }
}

/// Every picture in an icon pack, the ones nearer the top first.
pub(super) fn pack_files(dir: &std::path::Path, deep: u32) -> Vec<PathBuf> {
    let Ok(d) = fs::read_dir(dir) else { return vec![] }; let (mut l, mut more) = (vec![], vec![]);
    for f in d.flatten().take(4000) { let p = f.path(); if p.is_dir() { more.push(p) } else if p.extension().is_some_and(|e| ["png", "ico", "jpg", "jpeg", "webp"].contains(&e.to_string_lossy().to_lowercase().as_str())) { l.push(p) } } l.sort(); if deep > 0 { for m in more { l.extend(pack_files(&m, deep - 1)); if l.len() > 6000 { break } } } l
}
