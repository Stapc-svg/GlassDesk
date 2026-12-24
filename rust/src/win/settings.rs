//! The settings window on Windows, and what its buttons do.
use super::*;
use crate::ui::{self, Act, Facts, Key, PanelFact, Ui, WidgetFact};

pub(super) const DOCK: usize = 4;
pub(super) struct Shown { hwnd: HWND, ui: Ui, own: (f64, f64, Option<(f64, Instant)>), /** the wallpaper behind the window, and where that was */ behind: Option<((i32, i32, i32, i32, u32), Option<Pixmap>)> }

impl Shown { /** someone is changing the dock */ pub(super) fn dock_page(&self) -> bool { self.ui.page == DOCK && shell::front() == self.hwnd.0 as isize } pub(super) fn forget(&mut self) { self.ui.forget() } }
/// Opens the settings, or brings them to the front.
pub(super) fn open(page: Option<usize>) {
    let there = app(|a| a.shown.as_mut().map(|s| { if let Some(p) = page { let mut u = Ui::new(p); u.pics = std::mem::take(&mut s.ui.pics); s.ui = u } s.hwnd })).flatten();
    unsafe {
        if let Some(h) = there { if IsIconic(h).as_bool() { let _ = ShowWindow(h, SW_RESTORE); } let _ = SetForegroundWindow(h); let _ = InvalidateRect(Some(h), None, false); return }
        let me = os::GetModuleHandle();
        let c = WNDCLASSW { lpfnWndProc: Some(proc), hInstance: me, lpszClassName: w!("GlassDeskSettings"), hIcon: os::app_icon(), hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(), ..Default::default() };
        RegisterClassW(&c);
        let mut p = POINT::default(); let _ = GetCursorPos(&mut p);
        let (s, (_, wa)) = (os::scale_at(p.x, p.y), os::screen_at(p.x, p.y));
        let (ww, wh) = (((920.0 * s) as i32).min(wa.right - wa.left - 20), ((700.0 * s) as i32).min(wa.bottom - wa.top - 20));
        let Ok(h) = CreateWindowExW(Default::default(), w!("GlassDeskSettings"), w!("GlassDesk settings"), WS_OVERLAPPEDWINDOW, (wa.left + wa.right - ww) / 2, (wa.top + wa.bottom - wh) / 2, ww, wh, None, None, Some(me), None) else { return };
        app(|a| { a.shown = Some(Shown { hwnd: h, ui: Ui::new(page.unwrap_or(0)), own: (0.0, 0.0, None), behind: None }); a.measure() });
        os::title_bar(h);
        let _ = ShowWindow(h, SW_SHOW); let _ = SetForegroundWindow(h);
    }
}
impl App {
    /// Something changed that the settings may show.
    pub(super) fn touch(&self) { if let Some(s) = &self.shown { unsafe { let _ = InvalidateRect(Some(s.hwnd), None, false); } } }
    /// How much GlassDesk uses itself, for the Energy page.
    pub(super) fn measure(&mut self) {
        let Some(s) = &mut self.shown else { return };
        if s.ui.page != 8 { s.own.2 = None; return }
        let (mb, cpu, now) = (os::own_memory(), os::own_cpu(), Instant::now());
        if let Some((c, t)) = s.own.2 { let d = (now - t).as_secs_f64(); if d < 0.9 { return } s.own.1 = s.own.1 * 0.6 + 0.4 * (cpu - c) / d * 100.0; }
        s.own.0 = mb; s.own.2 = Some((cpu, now));
        self.touch()
    }
    fn facts(&self, u: &mut Ui, own: (f64, f64)) -> Facts {
        let (c, look) = (&self.cfg, !u.find.is_empty());
        let n = info::builtin().len();
        let widgets = if u.page != 2 && !look { vec![] } else { self.designs.iter().enumerate().map(|(i, (id, name, d))| {
            let mine = i >= n;
            let pic = u.pics.entry((id.clone(), self.dark)).or_insert_with(|| Rc::new(info::picture(d, !mine, self.dark, 1.5))).clone();
            WidgetFact { id: id.clone(), name: name.clone(), about: if mine { if d.author.is_empty() { d.about.clone() } else { format!("{} · by {}", d.about, d.author) } } else { ui::about(id).into() }, on: self.widget_on(id), mine, pic: Some(pic) }
        }).collect() };
        let title = |id: &str, def: &str| { let t = c.text(&format!("title.{id}")); if t.is_empty() { def.to_string() } else { t } };
        let panels = if u.page != 3 && !look { vec![] } else {
            let g = fence::organize(c, &self.desktops, true);
            let cats = fence::CATEGORIES.iter().map(|k| { let id = format!("cat.{}", k.0); PanelFact { files: g.iter().find(|x| x.id == id).map_or(0, |x| x.items.len()), name: title(&id, k.1), on: c.on(&id, true), id } });
            cats.chain(g.iter().filter(|x| x.kind != Kind::Category).map(|x| PanelFact { id: x.id.clone(), name: x.caption.clone(), files: x.items.len(), on: true })).collect()
        };
        let name = |id: &str| fence::CATEGORIES.iter().find(|k| format!("cat.{}", k.0) == id).map_or_else(|| title(id, "My panel"), |k| title(id, k.1));
        Facts { widgets, panels, rules: fence::rules(c).into_iter().map(|(p, f)| (p, name(&f))).collect(), startup: os::startup_on(), place: Some(c.text("WeatherPlace")).filter(|p| !p.is_empty()).unwrap_or(c.text("WeatherCity")),
            countdown: if c.text("CountdownTitle").is_empty() { String::new() } else { format!("{} · {}", c.text("CountdownTitle"), c.text("CountdownDate")) }, taken: self.taken.clone(), memory: own.0, cpu: own.1, old: self.old.as_ref().is_some_and(|o| o.join("settings.ini").exists()), still: !os::animations(), spot: self.spot.into(), env: c.get("DockEnv").unwrap_or("Main").trim().into(), dock: if u.page == DOCK || look { self.dock_facts() } else { vec![] } }
    }
    /// The soft wallpaper behind a window. It's small: the window makes it as big as it is.
    pub(super) fn behind(&self, at: POINT, w: i32, h: i32) -> Option<Pixmap> { if self.wall.soft.width() <= 8 || w < 8 || h < 8 { return None } let (m, r) = Self::on_screen(RECT { left: at.x, top: at.y, right: at.x + w, bottom: at.y + h }); Some(self.wall.blurred((m.0 / 4.0, m.1 / 4.0), r.map(|v| v / 4.0))) }
    fn picture(&mut self, h: HWND) -> Option<Pixmap> {
        let mut s = self.shown.take().filter(|s| s.hwnd == h)?;
        let mut r = RECT::default(); let mut at = POINT::default(); unsafe { let _ = GetClientRect(h, &mut r); let _ = ClientToScreen(h, &mut at); }
        let z = scale(h);
        let out = Pixmap::new(r.right.max(1) as u32, r.bottom.max(1) as u32).map(|px| {
            let mut c = Canvas { px, s: z, ox: 0.0, oy: 0.0 };
            let f = self.facts(&mut s.ui, (s.own.0, s.own.1));
            if s.behind.as_ref().is_none_or(|b| b.0 != (at.x, at.y, r.right, r.bottom, self.wall_new)) { s.behind = Some(((at.x, at.y, r.right, r.bottom, self.wall_new), self.behind(at, r.right, r.bottom))) }
            s.ui.draw(&mut c, r.right as f32 / z, r.bottom as f32 / z, &f, &self.cfg, &self.look, s.behind.as_ref().and_then(|b| b.1.as_ref()));
            os::title_like(h, &c.px); c.px
        });
        unsafe { if s.ui.moving { SetTimer(Some(h), 1, 15, None); } else { let _ = KillTimer(Some(h), 1); } }
        self.shown = Some(s); out
    }
    /// A setting changed: do what belongs to it.
    pub(super) fn changed(&mut self, k: &str) {
        match k {
            "WallAccent" => { self.wall_key.0.clear(); self.wallpaper(); self.restyle() } "GlassStyle" | "LiquidKind" => { if k == "GlassStyle" { self.cfg.remove("GlassLook") } self.look = Look::from(&self.cfg, self.dark); self.wall_key.0.clear(); self.wallpaper(); self.restyle() } "WidgetLook" => { self.cfg.remove("GlassLook"); for (k, _) in self.cfg.all("wstyle.") { self.cfg.remove(&format!("wstyle.{k}")) } self.sync() }
            "WallpaperOn" | "WallpaperMinutes" => self.wall_next = Instant::now() + Duration::from_secs(if k == "WallpaperOn" { 1 } else { 60 * self.cfg.num("WallpaperMinutes", 30.0) as u64 }), "PhotoMinutes" => self.photo_next = Instant::now() + Duration::from_secs(60 * self.cfg.num("PhotoMinutes", 10.0) as u64), "PerDisplayLayouts" => self.monitors(), "Language" => { crate::lang::choose(&self.cfg); if let Some(s) = &mut self.shown { s.forget() } self.restyle(); self.sync() }
            "RealGlass" => { if let Some(d) = &mut self.dock { d.behind = false; d.live = None } self.dock_wake() } "ClockStyle" | "WeatherScene" => { self.scenes.clear(); if k == "ClockStyle" { self.cfg.set("wstyle.clock", "glass") } else if self.cfg.on(k, true) { self.cfg.set("wstyle.weather", "glass") } self.sync() } "HideDesktopIcons" => self.sync(), "KeepBehindWindows" => { let up = !self.cfg.on(k, true); ABOVE.store(up, Ordering::Relaxed); if !up { for w in self.wins.iter().filter(|w| w.id != "pop") { unsafe { let _ = SetWindowPos(w.hwnd, Some(HWND_BOTTOM), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } } } } "AllDrives" => self.redraw(), "GlassLook" => self.look_everywhere(),
            "Theme" | "Accent" | "Radius" | "Opacity" | "Clock24" | "ShowSeconds" => self.restyle(),
            "UiScale" => self.rescale(),
            "Hotkey" | "PeekHotkey" => self.keys(),
            "WeatherF" => { self.forecast = Value::Null; self.weather_next = Instant::now(); self.ask_weather() }
            "FocusMinutes" | "BreakMinutes" => if let Some(i) = self.by("focus") { self.paint(i) },
            "ShowFences" => { if self.cfg.on(k, false) { self.cfg.set_on("HideDesktopIcons", true) } self.sync() } "HideEmptyFences" | "Stacks" => self.sync(), k if k.starts_with("cat.") => self.sync(),
            "MenuBarOn" => self.bar_apply(), "ScreenCorners" => self.corners_apply(), "SpotlightOn" | "SearchHotkey" | "CycleKey" => self.keys(), k if k.starts_with("MenuBar") => self.bar_apply(),
            "DockOn" => { self.dock_apply(); self.bar_apply(); self.sync(); self.reflow(); self.redraw() }
            k if k.starts_with("Dock") => if self.dock.is_some() { self.dock_apply() },
            _ => {}
        }
        self.touch()
    }
    /// One look for everything.
    fn look_everywhere(&mut self) {
        let Some(k) = self.cfg.get("GlassLook").map(|k| k.trim().to_string()).filter(|k| !k.is_empty()) else { return }; glass::everywhere(&mut self.cfg, &k);
        self.dark = Self::is_dark(&self.cfg); self.look = Look::from(&self.cfg, self.dark); self.wall_key.0.clear(); self.wallpaper(); self.sync(); self.restyle()
    }
    /// Panels or widgets go back to where a new GlassDesk would put them.
    fn tidy(&mut self, panels: bool) {
        for (id, _) in self.cfg.all("pos.") { if ["cat.", "cust.", "folder."].iter().any(|s| id.starts_with(s)) == panels { self.cfg.remove(&format!("pos.{id}")) } }
        if panels { for w in &mut self.wins { if let Body::Fence(f) = &mut w.body { f.w = 372.0; f.h = f.natural(); f.clamp() } } }
        self.reflow(); self.redraw()
    }
    fn import(&mut self) {
        let Some(o) = self.old.clone() else { return };
        for w in self.wins.drain(..) { unsafe { let _ = RevokeDragDrop(w.hwnd); let _ = DestroyWindow(w.hwnd); } }
        let _ = fs::copy(o.join("settings.ini"), self.home.join("settings.ini"));
        copy_widgets(&o, &self.home);
        self.cfg = Cfg::open(&self.home, None);
        self.read_designs(); self.keys(); self.forecast = Value::Null; self.weather_next = Instant::now(); self.sync(); self.restyle()
    }
}
fn scale(h: HWND) -> f32 { (unsafe { windows::Win32::UI::HiDpi::GetDpiForWindow(h) } as f32 / 96.0).clamp(0.5, 5.0) }

/// Does what a click in the settings asks for.
fn perform(h: HWND, a: Act) {
    match a {
        Act::Flip(k, def) => { app(|a| { let v = !a.cfg.on(&k, def); a.cfg.set_on(&k, v); a.changed(&k) }); }
        Act::Set(k, v) => { app(|a| if a.cfg.get(&k) != Some(v.as_str()) { a.cfg.set(&k, &v); if k == "Accent" { a.cfg.set_on("WallAccent", false) } a.changed(&k) }); if k == "Theme" { os::title_bar(h) } }
        Act::Do(s) => { let (k, id) = s.split_once(':').unwrap_or((&s, "")); command(h, k, id); app(|a| a.touch()); }
        _ => {}
    }
}
fn command(h: HWND, k: &str, id: &str) {
    match k {
        "gd" => over::command(&format!("gd:{id}")),
        "choose" => {
            let Some(now) = app(|a| ui::chosen(&a.cfg, id)) else { return }; let mut m = os::Menu::new(); for (v, n) in ui::options(id) { m.add(n, v, *v == now); }
            let Some(v) = m.show(h) else { return };
            if id == "ClockStyle" && v == "mine" && app(|a| a.cfg.text("ClockPhotos").is_empty()) != Some(false) { return my_photos(h) }
            app(|a| if let Some(n) = id.strip_prefix("corner").and_then(|n| n.parse::<usize>().ok()) { let mut l: Vec<String> = (0..4).map(|i| ui::chosen(&a.cfg, &format!("corner{i}"))).collect(); l[n] = v.clone(); a.cfg.set("HotCorners", &l.join(",")); a.touch() } else { a.cfg.set(id, &v); a.changed(id) });
        }
        "list" => { let (k, v) = id.split_once(':').unwrap_or((id, "")); app(|a| { let def = if k == "MenuBarShows" { "app,title,tray,battery,wifi,volume,search,control,date" } else { "cpu,ram" }; let mut l: Vec<String> = a.cfg.get(k).unwrap_or(def).split(',').map(|x| x.trim().to_string()).filter(|x| !x.is_empty()).collect(); if let Some(i) = l.iter().position(|x| x == v) { l.remove(i); } else { l.push(v.into()) } a.cfg.set(k, &l.join(",")); a.changed(k) }); }
        "tint" => { let old = app(|a| gfx::hex(a.cfg.get("DockIconTint").unwrap_or("#3D8BFF")).unwrap_or(gfx::WHITE)).unwrap_or(gfx::WHITE); if let Some(c) = os::pick_color(h, old) { app(|a| { a.cfg.set("DockIconTint", &format!("#{c}")); a.cfg.set("DockIconStyle", "tinted"); a.changed("DockIconTint") }); } }
        "envs" => dockwin::envs(h), "dockadd" => if let Some(c) = dockwin::add_menu().show(h) { let (c, v) = c.split_once(':').unwrap_or((&c, "")); dockwin::add_do(h, c, v); }, "dockpins" => { dockwin::add_do(h, "addpins", ""); }
        "dockup" => { app(|a| a.dock_edit(id, -1)); } "dockdown" => { app(|a| a.dock_edit(id, 1)); } "dockdel" => { app(|a| a.dock_edit(id, 0)); } "rescue" => { app(|a| a.rescue()); }
        "docklook" => if os::sure(h, "The normal look again", "Give the dock its normal glass, colors, sizes and icons again? What's in it stays.") { app(|a| { for k in ui::DOCK_LOOK { a.cfg.remove(k) } a.changed("DockLook") }); },
        "dockcolor" => { let old = app(|a| gfx::hex(&a.cfg.text("DockColor"))).flatten().unwrap_or([40.0, 60.0, 120.0, 1.0]); if let Some(c) = os::pick_color(h, old) { app(|a| { a.cfg.set("DockColor", &format!("#{c}")); a.changed("DockColor") }); } }
        "resetdock" => if os::sure(h, "Reset the dock", "Take everything out of this dock and start with the first one again?") { app(|a| { for (k, _) in a.cfg.all("dockfence.") { a.cfg.remove(&format!("dockfence.{k}")) } a.cfg.set_list("dock.", &[]); a.cfg.set_on("DockOn", false); a.dock_apply(); a.cfg.set_on("DockOn", true); a.changed("DockOn") }); },
        "startup" => if !os::startup_set(!os::startup_on()) { os::message(h, "Start with Windows", "Windows didn't let GlassDesk change this.") },
        "widget" => { app(|a| { let on = a.widget_on(id); a.show_widget(id, !on) }); }
        "delwidget" => delete_widget(h, id), "theme" => { app(|a| a.theme(id)); os::title_bar(h) }
        "mymenu" => { let mut m = os::Menu::new(); m.add("Edit…", "edit", false).add("Share…", "share", false).line().add("Delete…", "delete", false); match m.show(h).as_deref() { Some("edit") => sheets::edit_mine(id), Some("share") => sheets::share(id), Some("delete") => delete_widget(h, id), _ => {} } }
        "packs" => { let l = app(|a| a.packs()).unwrap_or_default(); let mut m = os::Menu::new(); for (id, n, on) in &l { m.add(n, &format!("p:{id}"), *on); } m.line().add("Choose a folder of pictures…", "folder", false); match m.show(h).as_deref() { Some("folder") => dockwin::pack_folder(h), Some(p) => { let p = p[2..].to_string(); app(|a| { a.cfg.set_text("DockIconPack", &p); a.changed("DockIconPack") }); } None => {} } }
        "studio" => sheets::studio("blank"), "code" => sheets::edit(None, ""), "photofolder" | "calendars" => extra::act(h, k, ""), "ghuser" => extra::act(h, "github", ""), "organize" => sheets::organize(), "cleanup" => sheets::cleanup(), "keys" => sheets::news(1),
        "check" => more::check(true), "export" => more::save_layout(h), "importfile" => more::open_layout(h), "backups" => { if let Some(p) = app(|a| { a.backup(None); a.home.join("backups") }) { let _ = fs::create_dir_all(&p); os::open(&p.to_string_lossy()) } }
        "wallfolder" => if let Some(p) = os::pick_folder(h) { app(|a| { a.cfg.set_text("WallpaperFolder", &p); a.cfg.set_on("WallpaperOn", true); a.next_wallpaper() }); }, "wallnext" => { app(|a| a.next_wallpaper()); } "wallnone" => { app(|a| { a.cfg.remove("WallpaperLight"); a.cfg.remove("WallpaperDark") }); }
        "walllight" | "walldark" => if let Some(p) = os::pick(h, "Pictures\0*.jpg;*.jpeg;*.png;*.bmp\0") { app(|a| { a.cfg.set_text(if k == "walllight" { "WallpaperLight" } else { "WallpaperDark" }, &p); a.wall_mode = None; a.day_and_night() }); },
        "city" | "countdown" => act(k, ""), "notes" | "todo" => act("edit", k),
        "market" => sheets::marketplace(None), "github" => os::open("https://github.com/Stapc-svg/GlassDesk"),
        "folder" => { if let Some(p) = app(|a| a.home.clone()) { os::open(&p.to_string_lossy()) } }
        "addfile" => add_file(h), "paste" => add_code(h),
        "color" => { let old = app(|a| ui::accent(&a.cfg)).unwrap_or(gfx::WHITE); if let Some(c) = os::pick_color(h, old) { app(|a| { a.cfg.set("Accent", &c); a.changed("Accent") }); } }
        "newpanel" => { new_panel(); }
        "addfolder" => if let Some(p) = os::pick_folder(h) { app(|a| {
            let mut l: Vec<String> = a.cfg.all("folder.").into_iter().map(|x| x.1).collect();
            if !l.iter().any(|q| fence::same(&code::unescape(q), &p)) { l.push(code::escape(&p)); a.cfg.set_list("folder.", &l) }
            a.turn_panels(true); a.sync()
        }); },
        "rename" => rename_panel(id), "delpanel" => { if os::sure(h, "Delete panel", "Delete this panel? The files in it stay on your desktop.") { app(|a| a.drop_panel(id)); } } "unfolder" => { app(|a| a.drop_panel(id)); }
        "addrule" => {
            let Some(p) = os::ask("New rule", "File names, like *.pdf or Screenshot*", "", false).filter(|p| !p.trim().is_empty()) else { return };
            let l = app(|a| a.facts(&mut Ui::new(3), (0.0, 0.0)).panels).unwrap_or_default();
            let mut m = os::Menu::new(); m.note(&format!("{} goes to", p.trim())).line();
            for q in l.iter().filter(|q| q.on && !q.id.starts_with("folder.")) { m.add(&q.name, &q.id, false); }
            let Some(to) = m.show(h) else { return };
            app(|a| { let mut l: Vec<String> = a.cfg.all("rule.").into_iter().map(|x| x.1).collect(); l.push(format!("{to}|{}", code::escape(p.trim()))); a.cfg.set_list("rule.", &l); a.sync() });
        }
        "delrule" => { app(|a| { let mut l: Vec<String> = a.cfg.all("rule.").into_iter().map(|x| x.1).collect(); if let Ok(i) = id.parse::<usize>() { if i < l.len() { l.remove(i); } } a.cfg.set_list("rule.", &l); a.sync() }); }
        "resetpanels" => { app(|a| a.tidy(true)); } "resetwidgets" => { app(|a| a.tidy(false)); }
        "resetsizes" => { app(|a| { for (id, _) in a.cfg.all("zoom.") { a.cfg.remove(&format!("zoom.{id}")) } a.rescale(); for (id, _) in a.cfg.all("wsize.") { a.cfg.remove(&format!("wsize.{id}")); a.again(&id) } }); }
        "myphotos" => my_photos(h), "docksave" => dockwin::save_docks(h), "dockopen" => dockwin::open_docks(h), "rescan" => { app(|a| { a.icons.clear(); a.asked.clear(); a.sync() }); } "exit" => unsafe { PostQuitMessage(0) },
        "captures" => { let n = app(|a| { let mut l: Vec<String> = a.cfg.all("folder.").into_iter().map(|x| x.1).collect(); let mut n = 0; for p in side::captures() { let p = p.to_string_lossy().into_owned(); if !l.iter().any(|q| fence::same(&code::unescape(q), &p)) { l.push(code::escape(&p)); n += 1 } } if n > 0 { a.cfg.set_list("folder.", &l); a.turn_panels(true); a.sync() } n }).unwrap_or(0); if n == 0 { os::message(h, "Screenshots of games", "There are no other folders with screenshots. Windows, Xbox Game Bar, NVIDIA, AMD and Steam were looked at.") } }
        "import" => if os::sure(h, "Settings from GlassDesk 3", "Replace the settings here with a new copy of the ones from GlassDesk 3?\n\nYour GlassDesk 3 settings stay as they are.") { app(|a| a.import()); os::title_bar(h) },
        _ => {}
    }
}

extern "system" fn proc(h: HWND, m: u32, wp: WPARAM, lp: LPARAM) -> LRESULT {
    unsafe {
        let at = || { let z = scale(h); ((lp.0 & 0xffff) as i16 as f32 / z, (lp.0 >> 16 & 0xffff) as i16 as f32 / z) };
        let ui = |f: &mut dyn FnMut(&mut Ui) -> (bool, Option<Act>)| {
            let (draw, act) = app(|a| a.shown.as_mut().map(|s| f(&mut s.ui))).flatten().unwrap_or((false, None));
            if draw { let _ = InvalidateRect(Some(h), None, false); }
            if let Some(a) = act { perform(h, a) }
        };
        match m {
            WM_PAINT => {
                let mut p = PAINTSTRUCT::default(); let dc = BeginPaint(h, &mut p);
                if let Some(Some(px)) = app(|a| a.picture(h)) {
                    os::show(dc, &px);
                }
                let _ = EndPaint(h, &p);
            }
            WM_ERASEBKGND => return LRESULT(1),
            WM_SIZE | WM_TIMER | WM_EXITSIZEMOVE => { let _ = InvalidateRect(Some(h), None, false); }
            WM_DPICHANGED => { let r = *(lp.0 as *const RECT); let _ = SetWindowPos(h, None, r.left, r.top, r.right - r.left, r.bottom - r.top, SWP_NOZORDER | SWP_NOACTIVATE); }
            WM_GETMINMAXINFO => { let z = scale(h); let i = &mut *(lp.0 as *mut MINMAXINFO); i.ptMinTrackSize = POINT { x: (740.0 * z) as i32, y: (440.0 * z) as i32 }; }
            WM_MOUSEMOVE => { let (x, y) = at(); let mut t = TRACKMOUSEEVENT { cbSize: std::mem::size_of::<TRACKMOUSEEVENT>() as u32, dwFlags: TME_LEAVE, hwndTrack: h, dwHoverTime: 0 }; let _ = TrackMouseEvent(&mut t); ui(&mut |u| u.over(x, y)) }
            WM_MOUSELEAVE => ui(&mut |u| { u.leave(); (true, None) }),
            WM_LBUTTONDOWN => { let (x, y) = at(); SetCapture(h); ui(&mut |u| { let a = u.press(x, y); (true, a) }) }
            WM_LBUTTONUP => { let (x, y) = at(); let _ = ReleaseCapture(); ui(&mut |u| { let a = u.release(x, y); (true, a) }) }
            WM_MOUSEWHEEL => { let d = (wp.0 >> 16) as i16 as f32; ui(&mut |u| (u.wheel(-d / 120.0 * 72.0), None)) }
            WM_CHAR => { if let Some(c) = char::from_u32(wp.0 as u32) { ui(&mut |u| (u.letter(c), None)) } }
            WM_KEYDOWN => {
                let (ctrl, shift) = (GetKeyState(17) < 0, GetKeyState(16) < 0);
                let k = match wp.0 { 9 => Key::Tab(shift), 13 => Key::Enter, 32 => Key::Space, 27 => Key::Esc, 33 => Key::PageUp, 34 => Key::PageDown, 37 => Key::Left, 38 => Key::Up, 39 => Key::Right, 40 => Key::Down, 70 if ctrl => Key::Find, _ => return LRESULT(0) };
                ui(&mut |u| u.key(k));
            }
            WM_SETCURSOR if lp.0 & 0xffff == 1 => { let hand = app(|a| a.shown.as_ref().is_some_and(|s| s.ui.hand())).unwrap_or(false); SetCursor(LoadCursorW(None, if hand { IDC_HAND } else { IDC_ARROW }).ok()); return LRESULT(1) }
            WM_DESTROY => { app(|a| a.shown = None); }
            _ => return DefWindowProcW(h, m, wp, lp),
        }
        LRESULT(0)
    }
}
