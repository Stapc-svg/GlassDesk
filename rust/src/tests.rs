//! cargo test: the parts that must never break, and widgets that try to misbehave.
use crate::{cfg::Cfg, code::*, fence, gfx, info};
use std::{cell::RefCell, fs, path::PathBuf, rc::Rc, time::Instant};

fn folder(name: &str) -> PathBuf { let p = std::env::temp_dir().join(format!("gd-test-{}-{name}", std::process::id())); let _ = fs::remove_dir_all(&p); fs::create_dir_all(&p).unwrap(); p }
fn widget(code: &str, more: &str) -> Widget { Widget::new(Design::parse(&format!("GlassWidget=1\nName=T\nSize=170,170\n{more}Code={}", escape(code))).unwrap(), Rc::new(NoNet)) }
fn run(code: &str) -> Widget { let mut w = widget(&format!("{code}\nfunction draw() {{}}"), ""); w.run(&World::sample(true), None); w }

#[test]
fn settings_are_kept() {
    let (old, new) = (folder("old"), folder("new"));
    let text = "Theme=Dark\r\nSomethingNewer=a=b\r\npin.0=cat.docs|C:\\\\Users\\\\me\\\\Desktop\\\\x.pdf\r\n";
    fs::write(old.join("settings.ini"), text).unwrap();
    let mut c = Cfg::open(&new, Some(&old));
    c.set_text("NotesText", "one\ntwo \\ three");
    c.save();
    let c = Cfg::open(&new, Some(&old));
    assert_eq!((c.get("SomethingNewer"), c.text("NotesText").as_str()), (Some("a=b"), "one\ntwo \\ three"));
    assert_eq!(fence::pins(&c), [("C:\\Users\\me\\Desktop\\x.pdf".to_string(), "cat.docs".to_string())]);
    assert_eq!(fs::read_to_string(old.join("settings.ini")).unwrap(), text, "the C# app's settings must not change");
}
#[test]
fn files_go_to_the_right_panel() {
    let d = folder("desk");
    for f in ["photo 10.png", "photo 2.png", "a.pdf", "b.zip", "game.exe", "strange.xyz", "homework 1.txt"] { fs::write(d.join(f), "x").unwrap() }
    fs::create_dir(d.join("Stuff")).unwrap();
    let mut c = Cfg::open(&folder("cfg"), None);
    c.set_list("custom.", &["cust.1".into()]);
    c.set("rule.0", "cust.1|homework*");
    c.set("pin.0", &format!("cat.docs|{}", escape(&d.join("b.zip").to_string_lossy())));
    let g = fence::organize(&c, &[d.clone()], false);
    let names = |id: &str| g.iter().find(|x| x.id == id).unwrap().items.iter().map(|i| i.name.clone()).collect::<Vec<_>>();
    assert_eq!(names("cat.images"), ["photo 2.png", "photo 10.png"]);
    assert_eq!(names("cat.docs"), ["a.pdf", "b.zip"]);
    assert_eq!((names("cust.1"), names("cat.other"), names("cat.folders"), names("cat.apps")), (vec!["homework 1.txt".to_string()], vec!["strange.xyz".to_string()], vec!["Stuff".to_string()], vec!["game.exe".to_string()]));
    assert_eq!(g.iter().map(|x| x.items.len()).sum::<usize>(), 8, "no file may get lost");
}
#[test]
fn name_patterns() {
    for (p, n, yes) in [("*.pdf", "A.PDF", true), ("*.pdf", "a.pdf.exe", false), ("photo-??.jpg", "photo-12.jpg", true), ("photo-??.jpg", "photo-1.jpg", false), ("school", "Old school.txt", true), ("", "a", false), ("a*b*c", "aXbYbZc", true)] { assert_eq!(fence::matches(p, n), yes, "{p} {n}") }
}
#[test]
fn widgets_from_the_marketplace_work() {
    let mut n = 0;
    for f in fs::read_dir(concat!(env!("CARGO_MANIFEST_DIR"), "/../marketplace/widgets")).unwrap().flatten() {
        let mut w = Widget::new(Design::parse(&fs::read_to_string(f.path()).unwrap()).unwrap(), Rc::new(NoNet));
        for dark in [true, false] { let e = World::sample(dark); w.run(&e, None); assert_eq!(w.error, None, "{:?}", f.path()); let mut c = gfx::Canvas::new(w.d.w, w.d.h, 1.0); w.draw(&mut c, &e); assert!(c.px.data().iter().any(|p| *p != 0)) }
        n += 1;
    }
    assert!(n >= 10);
}
#[test]
fn own_widgets_work() {
    for (id, _, d) in info::builtin() { let mut w = Widget::new(d, Rc::new(NoNet)); w.ours = true; w.run(&World { cfg: info::sample(), ..World::sample(true) }, None); assert_eq!(w.error, None, "{id}") }
}
#[test]
fn bad_widgets_are_stopped() {
    let t = Instant::now();
    let e = |c: &str| run(c).error.unwrap_or_default();
    assert_eq!(run("let a = 1").error, None);
    assert_eq!(e("while (true) {}"), "This widget takes too long.");
    for c in ["let s = 'x'; while (true) s += s", "let l = []; while (true) l.push(new Array(100000).fill(1))", "function f() { return f() + 1 }\nf()"] { let m = e(c); println!("{c}: {m}"); assert!(!m.is_empty(), "{c}") }
    assert!(e("store.set('a', 'x'.repeat(100000))").contains("60,000"));
    // one that behaves at first and hangs later, and still works again after that
    let mut w = widget("let n = 0\nfunction draw() { n++; if (n == 2) while (true) {} }", "");
    let s = World::sample(true);
    w.run(&s, None); assert_eq!(w.error, None); w.run(&s, None); assert!(w.error.is_some()); w.run(&s, None); assert_eq!(w.error, None);
    assert!(t.elapsed().as_secs() < 20);
}
#[test]
fn widgets_cannot_reach_the_pc() {
    // nothing of a browser, of Node or of the QuickJS tools; and no way to our own widgets' commands
    for n in ["require", "process", "fetch", "XMLHttpRequest", "std", "os", "scriptArgs", "Deno", "WebSocket", "document", "window"] { let w = run(&format!("if (typeof {n} != 'undefined') throw Error('there: ' + {n})")); assert_eq!(w.error, None, "{n}") }
    for c in ["app('todo', '1')", "rect.constructor('return this')().app('todo', '1')", "import('fs')\napp('x', 'y')"] { let w = run(c); assert!(w.error.is_some(), "{c}"); assert!(w.acts.borrow().is_empty(), "{c}") }
}
#[test]
fn only_the_named_sites() {
    let l = vec!["example.com".to_string()];
    for (u, yes) in [("https://example.com/a", true), ("https://api.example.com/?q=1", true), ("http://example.com/", false), ("https://notexample.com/", false), ("https://example.com.evil.net/", false), ("https://example.com@evil.net/", false), ("https://example.com:8443/", false), ("https://evil.net/?example.com", false), ("file:///c:/x", false), ("https://evil.net\\.example.com/", false)] { assert_eq!(site_allowed(u, &l), yes, "{u}") }
    struct Spy(RefCell<Vec<String>>);
    impl Net for Spy { fn load(&self, u: &str, _: f32) -> Option<String> { self.0.borrow_mut().push(u.into()); Some("{}".into()) } fn error(&self, _: &str) -> Option<String> { None } }
    let spy = Rc::new(Spy(Default::default()));
    let mut w = Widget::new(Design::parse("GlassWidget=1\nSites=example.com\nCode=function draw() { load('https://example.com/ok'); load('https://evil.net/') }").unwrap(), spy.clone());
    w.run(&World { sample: false, ..World::sample(true) }, None);
    assert!(w.error.as_ref().is_some_and(|e| e.contains("sites")), "{:?}", w.error);
    assert_eq!(*spy.0.borrow(), ["https://example.com/ok"]);
}
#[test]
fn copied_codes_are_checked() {
    use {base64::Engine, sha2::Digest, std::io::Write};
    let file = "GlassWidget=1\nName=Hi\nCode=text('hi')";
    let mut z = flate2::write::DeflateEncoder::new(vec![], Default::default()); z.write_all(file.as_bytes()).unwrap();
    let sum: String = sha2::Sha256::digest(file).iter().take(4).map(|b| format!("{b:02x}")).collect();
    let code = format!("GLASSDESK1.{sum}{}", base64::engine::general_purpose::URL_SAFE_NO_PAD.encode(z.finish().unwrap()));
    assert_eq!(Design::from_share_code(&format!(" {}\n{} ", &code[..20], &code[20..])).unwrap().0.name, "Hi");
    assert!(Design::from_share_code(&code[..code.len() - 3]).is_err());
    assert!(Design::from_share_code(&code.replacen(&sum, "00000000", 1)).is_err());
    assert!(Design::from_share_code("hello").is_err());
}
/// cargo test --profile fast -- --ignored --nocapture speed
#[test] #[ignore]
fn speed() {
    let e = World { cfg: info::sample(), ..World::sample(true) };
    for (id, _, d) in info::builtin() {
        let mut w = Widget::new(d, Rc::new(NoNet)); w.ours = true; w.run(&e, None);
        let mut c = gfx::Canvas::new(w.d.w, w.d.h, 1.0);
        let t = Instant::now(); for _ in 0..50 { w.run(&e, None) } let a = t.elapsed();
        let t = Instant::now(); for _ in 0..50 { w.draw(&mut c, &e) } let b = t.elapsed();
        println!("{id:10} refresh {:6} s   code {:5.2} ms   drawing {:5.2} ms", w.d.refresh, a.as_secs_f64() * 20.0, b.as_secs_f64() * 20.0);
    }
}

// ---------- the settings window ----------
fn window(page: usize, find: &str, w: f32, h: f32) -> (crate::ui::Ui, Cfg) {
    let c = Cfg::open(&folder(&format!("ui{page}{find}{w}")), None);
    let mut u = crate::ui::Ui::new(page); u.find = find.into();
    u.draw(&mut gfx::Canvas::new(w, h, 1.0), w, h, &crate::ui::sample(|_, _| None), &c, &crate::fence::Look::from(&c, true), None);
    (u, c)
}
#[test]
fn every_page_of_the_settings() {
    for page in 0..10 { for (w, h) in [(740.0, 440.0), (1600.0, 1000.0)] { for dark in [true, false] {
        let (mut u, c) = window(page, "", w, h);
        let mut p = gfx::Canvas::new(w, h, 1.0); u.draw(&mut p, w, h, &crate::ui::sample(|_, _| None), &c, &crate::fence::Look::from(&c, dark), None);
        assert!(p.px.pixels().iter().all(|q| q.alpha() == 255), "a hole in page {page}");
    } } }
    let (mut u, _) = window(0, "", 900.0, 600.0);
    for l in "qqqq".chars() { assert!(u.letter(l)) }
    assert_eq!(u.find, "qqqq"); assert_eq!(u.key(crate::ui::Key::Esc), (true, None)); assert_eq!(u.find, "");
}
#[test]
fn settings_without_a_mouse() {
    use crate::ui::{Act, Key};
    // the search finds one row; Tab goes to its switch, and the space bar presses it
    let (mut u, _) = window(0, "single click", 900.0, 600.0);
    u.key(Key::Tab(true));
    assert_eq!(u.key(Key::Space), (true, Some(Act::Flip("SingleClickOpen".into(), false))));
    // arrows move a slider by one step
    let (mut u, _) = window(0, "corners of your panels", 900.0, 600.0);
    u.key(Key::Tab(true));
    assert_eq!(u.key(Key::Right).1, Some(Act::Set("Radius".into(), "18".into())));
    assert_eq!(u.key(Key::Left).1, Some(Act::Set("Radius".into(), "14".into())));
    // Tab reaches everything and comes back
    let (mut u, c) = window(3, "", 900.0, 600.0);
    for _ in 0..200 { u.key(Key::Tab(false)); u.draw(&mut gfx::Canvas::new(900.0, 600.0, 1.0), 900.0, 600.0, &crate::ui::sample(|_, _| None), &c, &crate::fence::Look::from(&c, true), None); }
}
#[test]
fn sliders_stop_at_their_ends() {
    use crate::ui::Act;
    let (mut u, _) = window(0, "glass tint", 900.0, 600.0);
    let y = (100..200).find(|y| matches!(u.press(700.0, *y as f32), Some(Act::Set(..)))).expect("the slider") as f32;
    let v = |a: Option<Act>| if let Some(Act::Set(k, v)) = a { assert_eq!(k, "Opacity"); v.parse::<i32>().unwrap() } else { panic!("nothing") };
    assert_eq!(v(u.over(-500.0, y).1), 5); assert_eq!(v(u.over(5000.0, y).1), 95);
    for x in 600..900 { assert_eq!(v(u.over(x as f32, y).1) % 5, 0) }
}
#[test]
fn accent_colors() {
    for (v, first) in [("7C9CFF", 124.0), ("#EC4899", 236.0), ("", 124.0), ("nonsense", 124.0)] { let mut c = Cfg::open(&folder("accent"), None); c.set("Accent", v); assert_eq!(crate::ui::accent(&c)[0], first, "{v}") }
}

#[test]
fn online_calendars() {
    let d = |s: &str| chrono::NaiveDate::parse_from_str(s, "%Y-%m-%d").unwrap();
    let ics = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nDTSTART;VALUE=DATE:20261224\r\nSUMMARY:Holiday\\, at\r\n  last\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nDTSTART:20261201T170000\r\nRRULE:FREQ=WEEKLY;BYDAY=TU,TH;COUNT=9\r\nEXDATE:20261229T170000\r\nSUMMARY:Lesson\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nDTSTART:20200110T090000\r\nRRULE:FREQ=YEARLY\r\nSUMMARY:Birthday\r\nEND:VEVENT\r\nEND:VCALENDAR";
    let l = info::events(ics, d("2026-12-20")).unwrap(); let t: Vec<String> = l.iter().map(|e| format!("{} {}", e.at.format("%m-%d %H:%M"), e.title)).collect();
    assert_eq!(t, ["12-22 17:00 Lesson", "12-24 00:00 Holiday, at last", "12-24 17:00 Lesson", "01-10 09:00 Birthday"]);
    assert!(info::events("<html>", d("2026-12-20")).is_none()); assert!(info::events("BEGIN:VCALENDAR\nBEGIN:VEVENT\nDTSTART:20260101T000000\nRRULE:FREQ=DAILY;INTERVAL=0\nEND:VEVENT", d("2026-12-20")).unwrap().len() <= 400);
}
#[test]
fn sums() {
    use crate::views::{calculate, fit, number};
    for (q, a) in [("12*(3+4)", "84"), ("15% of 80", "12"), ("2^10", "1024"), ("0.1+0.2", "0.3"), ("sqrt(81)/3", "3"), ("-4+10", "6"), ("7/2", "3.5"), ("1,000*3", "3000")] { assert_eq!(calculate(q).map(number).as_deref(), Some(a), "{q}") }
    for q in ["hello", "2026", "1/0", "((((", "", "a+b", &"(".repeat(5000)] { assert_eq!(calculate(q), None, "{q}") }
    assert!(fit("Visual Studio Code", "vis") > fit("My visit.txt", "vis")); assert!(fit("Visual Studio Code", "vsc") > 0); assert!(fit("Visual Studio Code", "studio co") > 0); assert_eq!(fit("Word", "xyz"), 0);
}
#[test]
fn dock_lines() {
    use crate::dock::Item;
    for l in ["start||Start", "app|C:\\A B\\x.exe|My app", "app|x.lnk|A%7Cb|C:\\i.png|sep", "group|Tools|a.lnk*A*b.lnk*B|sep", "folder|C:\\D|D", "trash||Recycle Bin", "widget|clock|Clock"] { assert_eq!(Item::parse(l).unwrap().save(), l) }
    // as the regular GlassDesk writes it, and as test versions did
    for (l, p) in [("app|C:\\\\WINDOWS\\\\explorer.exe|File Explorer", "C:\\WINDOWS\\explorer.exe"), ("app|C:\\WINDOWS\\new.exe|New", "C:\\WINDOWS\\new.exe"), ("folder|\\\\\\\\server\\\\files|F", "\\\\server\\files"), ("folder|\\\\server\\files|F", "\\\\server\\files")] { let i = Item::read(l).unwrap(); assert_eq!(i.path, p); assert_eq!(Item::read(&i.write()).unwrap().path, p) }
    for l in ["", "x", "nothing|a|b", "group|Empty|"] { assert!(Item::parse(l).is_none(), "{l}") }
}

#[test]
fn mistakes_name_their_line() {
    use crate::code::{Design, NoNet, Widget, World};
    for (code, line) in [("function draw() {\n  const a = 1\n  nope()\n}", 3), ("widget({ name: \"x\" })\nfunction draw() {\n  const t = nowx()\n}", 3), ("function draw() {\n  text(\"a\", 1, 1)\n  let x = null\n\n  x.y = 2\n}", 5), ("function draw() {\n  icon(\"nothing\", 1, 1, 2)\n}", 2)] {
        let mut w = Widget::new(Design { code: code.into(), w: 100.0, h: 100.0, ..Default::default() }, std::rc::Rc::new(NoNet)); w.run(&World::sample(true), None); let e = w.error.clone().unwrap_or_default(); assert!(e.ends_with(&format!("(line {line})")), "{code}: {e}");
    }
    let d = Design::inspect("widget({ name: \"A\", size: [200, 90], refresh: 5, sites: [\"https://api.example.com/\"], uses: [\"music\"], category: \"Fun\" })\nfunction draw() {}").unwrap(); assert_eq!((d.name.as_str(), d.w, d.h, d.refresh, d.sites.len(), d.uses.len(), d.category.as_str()), ("A", 200.0, 90.0, 5.0, 1, 1, "Fun"));
    assert!(Design::inspect("widget({ size: \"huge\" })\nfunction draw() {}").is_err()); assert!(Design::inspect("while (true) {}\nfunction draw() {}").is_err());
}
#[test]
fn widgets_are_written_and_shared() {
    use crate::code::Design;
    for s in crate::maker::STARTS { let d = crate::maker::start(s.0); let f = d.write(); let e = Design::parse(&f).unwrap(); assert_eq!(e.write(), f, "{}", s.0); let (g, t) = Design::from_share_code(&d.share_code()).unwrap(); assert_eq!(t, f); assert_eq!(g.blocks.len(), d.blocks.len()) }
    let l = crate::market::read(&crate::market::packed("index.json").unwrap(), false).unwrap(); assert!(l.len() > 10);
    for mut i in l { let t = crate::market::packed(&format!("{}.glasswidget", i.id)).unwrap(); i.take(&t); assert!(i.problem.is_none(), "{}: {:?}", i.id, i.problem) }
}
#[test]
fn typing_code() {
    let mut e = crate::edit::Edit::new("a {\n}"); e.key(35, false, false); e.key(13, false, false); for c in "b(1)".chars() { e.letter(c); } assert_eq!(e.text(), "a {\n  b(1)\n}");
    e.key(90, true, false); assert_ne!(e.text(), "a {\n  b(1)\n}"); e.key(65, true, false); assert_eq!(e.key(88, true, false).1.unwrap().lines().count(), e.picked().len().max(1) + 2); assert_eq!(e.text(), ""); e.key(90, true, false); assert!(e.text().starts_with("a {"));
    e.set("x\ny"); e.key(65, true, false); e.key(191, true, false); assert_eq!(e.text(), "// x\n// y"); e.key(191, true, false); assert_eq!(e.text(), "x\ny"); for k in [8, 46, 37, 39, 38, 40, 33, 34, 35, 36, 9, 13] { for _ in 0..4 { e.key(k, k % 2 == 0, k % 3 == 0); } }
}

#[test]
fn old_files_move_and_come_back() {
    use crate::tidy::*;
    let d = std::env::temp_dir().join(format!("gd-tidy-{}", std::process::id())); let _ = std::fs::remove_dir_all(&d); let p = Places { desktop: d.join("Desktop"), downloads: d.join("Downloads"), pictures: d.join("Pictures"), more_shots: vec![] };
    for f in ["Desktop", "Downloads", "Pictures/Screenshots", "Downloads/Old installers"] { std::fs::create_dir_all(d.join(f)).unwrap() }
    let old = std::time::SystemTime::now() - std::time::Duration::from_secs(86400 * 90); let put = |n: &str, aged: bool| { let f = std::fs::File::create(d.join(n)).unwrap(); if aged { f.set_times(std::fs::FileTimes::new().set_accessed(old).set_modified(old)).unwrap() } };
    for (n, a) in [("Desktop/essay.docx", true), ("Desktop/new.docx", false), ("Desktop/Steam.lnk", true), ("Downloads/setup.exe", true), ("Downloads/fresh.exe", false), ("Pictures/Screenshots/a.png", true), ("Downloads/Screenshot 1.png", true), ("Downloads/Old installers/setup.exe", true)] { put(n, a) }
    let l = scan(&p, &|_| true); let mut n: Vec<String> = l.iter().map(|e| format!("{} {}", e.to, e.name)).collect(); n.sort(); assert_eq!(n, ["desktop essay.docx", "installers setup.exe", "shots Screenshot 1.png", "shots a.png"]);
    let (k, moved) = go(&p, &l, &mut |_| true); assert_eq!((k, moved.len()), (4, 4)); assert!(d.join("Downloads/Old installers/setup (2).exe").exists() && !d.join("Downloads/setup.exe").exists()); assert_eq!(undo(&moved), 4); assert!(d.join("Desktop/essay.docx").exists() && d.join("Pictures/Screenshots/a.png").exists());
    let _ = std::fs::remove_dir_all(&d);
}

// ---------- the glass and the menus ----------
#[test]
fn it_bends_only_at_the_rim() {
    use crate::{cfg::Cfg, fence::Look, glass::Wall};
    // stripes, so bending can be seen
    let mut p = tiny_skia::Pixmap::new(400, 300).unwrap(); for (i, q) in p.data_mut().chunks_exact_mut(4).enumerate() { let v = if (i % 400) / 10 % 2 == 0 { 40 } else { 90 }; q.copy_from_slice(&[v, v, v, 255]) }
    let mut c = Cfg::default(); c.set("Opacity", "5"); let l = Look::from(&c, true); assert!(l.liquid()); let b = Wall::from(&p, (400.0, 300.0), true).back((400.0, 300.0), [40.0, 40.0, 240.0, 160.0], &l, 16.0, 1.0, false); assert!(b.done);
    let row = |from: usize, to: usize| -> Vec<i32> { (from..to).map(|x| b.pic.data()[(80 * 240 + x) * 4] as i32).collect() }; let turns = |v: Vec<i32>| { let m = v.iter().sum::<i32>() / v.len() as i32; v.windows(2).filter(|q| (q[0] > m) != (q[1] > m)).count() };
    let mid = row(100, 140); assert!(mid.iter().max().unwrap() - mid.iter().min().unwrap() > 20, "{mid:?}"); assert!(turns(row(1, 26)) > turns(row(108, 133)), "{:?} {:?}", row(1, 26), row(108, 133));
}
#[test]
fn words_on_glass_stay_readable() {
    use crate::{cfg::Cfg, fence::Look, glass::Wall};
    for dark in [true, false] {
        let l = Look::from(&Cfg::default(), dark); let v = if dark { 250 } else { 5 }; let mut p = tiny_skia::Pixmap::new(300, 200).unwrap(); p.fill(tiny_skia::Color::from_rgba8(v, v, v, 255));
        let b = Wall::from(&p, (300.0, 200.0), true).back((300.0, 200.0), [20.0, 20.0, 200.0, 120.0], &l, 16.0, 1.0, false); let g = b.pic.data()[(60 * 200 + 100) * 4]; assert!(if dark { g < 125 } else { g > 140 }, "{dark} {g}")
    }
}
#[test]
fn one_look_for_everything_once() {
    use crate::{cfg::Cfg, fence::Look, glass::one_look};
    let mut c = Cfg::default(); for (k, v) in [("DockLook", "frosted"), ("GlassStyle", "frosted"), ("wstyle.clock", "card"), ("Look", "ocean"), ("Accent", "4FC3F7")] { c.set(k, v) }
    assert!(one_look(&mut c)); assert_eq!((c.get("GlassStyle"), c.get("DockLook"), c.get("wstyle.clock"), c.get("Look")), (Some("liquid"), None, None, Some("ocean")));
    c.set("GlassStyle", "frosted"); assert!(!one_look(&mut c)); assert_eq!(c.get("GlassStyle"), Some("frosted"));
    // a theme changes the colors, not the kind of glass
    c.set("GlassStyle", "liquid"); crate::themes::find("midnight").unwrap().apply(&mut c); assert!(Look::from(&c, true).liquid());
    let mut c = Cfg::default(); c.set("GlassLook", "solid"); one_look(&mut c); assert!(Look::from(&c, true).solid)
}
#[test]
fn menus_with_mouse_and_keys() {
    use crate::menu::*;
    let mut m = Sheet::new(sample(), 900.0); assert_eq!(m.lines[0].cmd, "Marketplace"); let r = m.row(0); assert_eq!(m.hit(r[0] + 20.0, r[1] + 5.0).map(|i| m.click(i)), Some(Do::Choose("Marketplace".into())));
    // the line between two parts can't be clicked, and the arrows go over it
    let r = m.row(1); assert_eq!(m.hit(50.0, r[1] + 4.0), None); m.key(Key::Down, true); m.key(Key::Down, true); assert_eq!(m.at, Some(2)); m.key(Key::End, true); assert_eq!(m.key(Key::Enter, true), Do::Choose("Exit".into())); m.key(Key::Down, true); assert_eq!(m.at, Some(0));
    let w = m.lines.iter().position(|l| l.text == "Widgets").unwrap(); m.at = Some(w); assert_eq!(m.key(Key::In, true), Do::Open(w)); assert_eq!(m.key(Key::Out, true), Do::Nothing); assert_eq!(m.key(Key::Out, false), Do::Close);
    assert_eq!(m.key(Key::Letter('n'), true), Do::Choose("New panel…".into()));
    // too long for the screen: it scrolls to the chosen line
    let mut m = Sheet::new(sample(), 300.0); assert_eq!(m.h, 300.0); m.key(Key::End, true); let r = m.row(m.at.unwrap()); assert!(r[1] + r[3] <= 300.0 && r[1] > 200.0);
}

#[test]
fn finding_a_city() {
    use crate::info::{city_pick, city_tries};
    let t: Vec<String> = city_tries("kiryat yam").into_iter().map(|t| format!("{}|{}", t.0, t.1)).collect(); assert_eq!(t, ["kiryat yam|", "Qiryat yam|", "kiryat|yam"]);
    let l = serde_json::json!({ "results": [{ "name": "Qiryat Gat", "country": "Israel", "admin1": "Southern District", "country_code": "IL" }, { "name": "Paris", "country": "France", "admin1": "Ile-de-France", "country_code": "FR" }] });
    assert_eq!(city_pick(&l, ""), Some(l["results"][0].clone())); assert!(city_pick(&l, "yam").is_none(), "another Kiryat isn't Kiryat Yam");
    assert_eq!(city_pick(&l, "france").unwrap()["name"], "Paris"); assert_eq!(city_tries("Paris, France")[1], ("Paris".into(), "France".into())); assert!(city_pick(&serde_json::json!({ "generationtime_ms": 0.1 }), "").is_none());
}

#[test]
fn an_icon_hops_once_when_the_mouse_comes() {
    let mut c = Cfg::blank(); c.set("DockEffect", "bounce"); c.set("DockGap", "12"); let mut d = crate::dock::Dock::new(crate::dock::sample(), &c); d.away = 0.0;
    d.hover = Some(1); assert!(d.step()); assert!(d.items[1].bounce.is_some() && d.items[0].bounce.is_none());
    std::thread::sleep(std::time::Duration::from_millis(520)); d.step(); assert!(d.items[1].bounce.is_none()); d.step(); assert!(d.items[1].bounce.is_none(), "only once");
    // white glass gets dark words, also in dark mode
    c.set("DockColor", "#FAFAFC"); assert!(!crate::dock::Style::from(&c, true).dark); c.set("DockColor", "#1C1C20"); assert!(crate::dock::Style::from(&c, false).dark);
}
/// cargo test --profile fast -- --ignored --nocapture painting
#[test] #[ignore]
fn painting() {
    let mut s = crate::bay::Scene::new("bay", 216, 204); let mut v = vec![15.0f32, 61.0, 73.0, 28.0, 127.0, 156.0, 134.0, 207.0, 193.0, 255.0, 246.0, 221.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.16, 0.0, 0.0, 0.0, 0.0, 0.0, 140.0, 60.0, 1.0];
    for (n, l) in [("day", 1.0), ("night", 0.0)] { v[15] = l; let t = Instant::now(); for i in 0..100 { s.paint(&v, i as f32 * 0.1); } println!("{n}: {:.2} ms", t.elapsed().as_secs_f64() * 10.0); }
    let p = s.paint(&v, 1.0).clone(); let mut c = gfx::Canvas::new(324.0, 393.0, 1.5); let t = Instant::now(); for _ in 0..100 { c.cells(&p, 0.0, 0.0, 1.5, 1.0) } println!("cells {:.2} ms", t.elapsed().as_secs_f64() * 10.0);
    let t = Instant::now(); for _ in 0..100 { c.clip(0.0, 0.0, 324.0, 393.0, 24.0) } println!("clip {:.2} ms", t.elapsed().as_secs_f64() * 10.0);
    let t = Instant::now(); for _ in 0..100 { c.rect(0.0, 0.0, 324.0, 393.0, 24.0, &gfx::Brush::across(vec![gfx::WHITE, [0.0, 0.0, 0.0, 1.0]], 90.0, 0.0, 0.0, 324.0, 393.0)) } println!("card {:.2} ms", t.elapsed().as_secs_f64() * 10.0);
    let t = Instant::now(); for _ in 0..100 { c.frame(0.5, 0.5, 323.0, 392.0, 24.0, &gfx::WHITE.into(), 1.0) } println!("frame {:.2} ms", t.elapsed().as_secs_f64() * 10.0);
    let t = Instant::now(); for _ in 0..100 { c.text("Weather by Open-Meteo", 18.0, 300.0, 200.0, 20.0, gfx::Put::new(10.0, gfx::Face::Text), &gfx::WHITE.into()) } println!("text {:.3} ms", t.elapsed().as_secs_f64() * 10.0);
    let t = Instant::now(); for _ in 0..100 { let _ = gfx::Canvas::new(324.0, 393.0, 1.5); } println!("new {:.3} ms", t.elapsed().as_secs_f64() * 10.0);
}
#[test] #[ignore]
fn writing() { let mut c = gfx::Canvas::new(324.0, 393.0, 1.5); for i in 0..2 { let t = Instant::now(); for _ in 0..200 { c.text("Weather by Open-Meteo", 18.0, 300.0, 200.0, 20.0, gfx::Put::new(10.0, gfx::Face::Text), &gfx::WHITE.into()) } println!("text {i} {:.3} ms", t.elapsed().as_secs_f64() * 5.0); } }
