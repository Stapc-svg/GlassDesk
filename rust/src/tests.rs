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
    for mut i in l { let t = crate::market::packed(&i.file()).unwrap(); i.take(&t); assert!(i.problem.is_none(), "{}: {:?}", i.id, i.problem) }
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

// ---------- widgets that move ----------
/// A clock that only goes on when the test says so, and what the widget did last.
fn lives(code: &str, more: &str) -> (Widget, World) { let mut w = widget(code, more); w.clock = Some(0.0); let e = World { still: false, sample: false, now: Some(1_792_662_060_000), ..World::sample(true) }; w.run(&e, None); (w, e) }
fn at(w: &mut Widget, ms: f64) -> String { w.clock = Some(ms); w.frame(); w.log.join("|") }
#[test]
fn things_glide() {
    let (mut w, e) = lives("let to = 0\nfunction draw() { print(Math.round(animate('x', to, 400))); tap(0, 0, 100, 100, () => to = 100) }", ""); assert_eq!((w.error.clone(), w.log.join(""), w.wants()), (None, "0".into(), None));
    w.go(Some(&e), Did::Tap(5.0, 5.0)); assert_eq!(w.wants(), Some(0.0)); let l: Vec<i32> = [100.0, 200.0, 300.0, 700.0].map(|t| at(&mut w, t).parse().unwrap()).to_vec(); assert!(l.windows(2).all(|p| p[0] < p[1]) && l[0] > 5 && l[3] == 100, "{l:?}"); assert_eq!(w.wants(), None);
    // battery saver: everything is where it belongs at once
    w.run(&World { still: true, ..e.clone() }, Some((5.0, 5.0))); assert_eq!((w.log.join(""), w.wants()), ("100".into(), None));
}
#[test]
fn time_goes_on_by_itself() {
    let (mut w, _) = lives("let n = 0, late = 0\nafter(500, () => late++)\nfunction draw() { every(100, () => n++); print(n, late) }", ""); assert_eq!((w.error.clone(), w.wants()), (None, Some(100.0)));
    assert_eq!(at(&mut w, 350.0), "3  0"); assert_eq!(at(&mut w, 520.0), "5  1"); assert_eq!(w.wants(), Some(80.0));
}
#[test]
fn the_mouse_can_pull_things() {
    let (mut w, e) = lives("let v = .5\nfunction draw() { slider(10, 20, 100, v, q => v = q, { step: .1 }); print(v, hover(0, 0, 50, 50)) }", ""); assert!(w.grabs(60.0, 23.0) && !w.grabs(60.0, 90.0));
    w.go(Some(&e), Did::Grab(60.0, 23.0)); w.go(None, Did::Pull(92.0, 40.0)); assert_eq!(w.log.join(""), "0.8  false"); w.go(Some(&e), Did::Drop(400.0, 0.0)); assert_eq!(w.log.join(""), "1  false");
    let m = |x| Some(Mouse { at: (x, 10.0), from: (0.0, 0.0), down: false }); w.mouse = m(20.0); assert!(w.cares(None, Some((20.0, 10.0)))); w.frame(); assert_eq!(w.log.join(""), "1  true"); assert!(!w.cares(Some((20.0, 10.0)), Some((30.0, 10.0))));
}
#[test]
fn widgets_have_settings() {
    let code = "widget({ name: 'A', settings: { fish: 5, color: 'blue', food: ['Pizza', 'Sushi'], night: false, name: 'Bo', size: { start: 20, min: 10, max: 30 } } })\nfunction draw() { const s = settings(); print(s.fish, s.color, s.food, s.night, s.name, s.size) }";
    let d = Design::inspect(code).unwrap(); let l = d.settings.as_array().unwrap(); assert_eq!(l.iter().map(|s| s["kind"].as_str().unwrap()).collect::<Vec<_>>(), ["number", "color", "pick", "switch", "text", "number"]);
    let d = Design::parse(&d.write()).unwrap(); assert_eq!(d.settings.as_array().unwrap().len(), 6, "they are kept in the file"); let mut w = Widget::new(d.clone(), Rc::new(NoNet)); let e = World::sample(true); w.run(&e, None); assert_eq!((w.error.clone(), w.log.join("")), (None, "5  blue  Pizza  false  Bo  20".into()));
    use crate::options::{change, keep, kept, slide}; let mut k = kept(&w.store); for c in ["opt:night=true", "opt.food=Sushi", "opt.fish=7", "opt.size=99"] { assert!(change(&d.settings, &mut k, c)) } assert!(slide(&d.settings, &mut k, "slide:fish:100:50", 125.0)); keep(&w.store, &k); w.run(&e, None); assert_eq!(w.log.join(""), "10  blue  Sushi  true  Bo  30");
    // something that isn't in the list, or that code wrote itself, is not taken
    keep(&w.store, &serde_json::json!({ "food": "Stones", "fish": "many", "color": 5 })); w.run(&e, None); assert_eq!(w.log.join(""), "5  blue  Pizza  false  Bo  20"); assert!(run(&format!("store.set('{KEPT}', 1)")).error.is_some());
}
#[test]
fn other_peoples_widgets_ask_first() {
    let e = |c: &str| run(c).error.unwrap_or_default();
    for f in ["ask('Password?', '', () => {})", "choose(['a'], 'a', () => {})", "sound('pop')", "open('https://example.com')"] { assert!(e(f).contains("only works when someone clicks"), "{f}") } assert!(e("notify('a', 'b')").contains("uses")); assert!(e("image('https://evil.net/x.png', 0, 0, 9, 9)").is_empty(), "made-up pictures in the marketplace");
    let (w, _) = lives("function draw() { image('https://evil.net/x.png', 0, 0, 9, 9) }", ""); assert!(w.error.unwrap().contains("sites"));
}
#[test]
fn too_much_is_stopped() {
    let e = |c: &str| { let (w, _) = lives(&format!("function draw() {{ {c} }}"), ""); w.error.unwrap_or_default() };
    assert!(e("for (let i = 0; i < 4000; i++) rect(0, 0, 1, 1)").contains("3000")); assert!(e("const f = n => group({}, () => f(n + 1)); f(0)").contains("groups")); assert!(e("for (let i = 0; i < 9999; i++) animate('a' + i, i)").contains("animates")); assert!(e("for (let i = 0; i < 200; i++) after(1, () => {})").contains("after")); assert_eq!(e("every(10, () => { while (true) {} })"), "");
    let (mut w, _) = lives("function draw() { every(10, () => { while (true) {} }) }", ""); w.clock = Some(100.0); w.frame(); assert_eq!(w.error.as_deref(), Some("This widget takes too long."));
}
#[test]
fn every_example_works() {
    use crate::help::{hints, DOCS, STARTS};
    for (id, _, _, code) in STARTS { let d = Design::inspect(code).unwrap_or_else(|e| panic!("{id}: {e}")); for still in [true, false] { let mut w = Widget::new(d.clone(), Rc::new(NoNet)); w.clock = Some(0.0); let e = World { still, ..World::sample(still) }; w.run(&e, None); w.clock = Some(400.0); w.frame(); assert_eq!(w.error, None, "{id}"); let mut c = gfx::Canvas::new(w.d.w, w.d.h, 1.0); w.draw(&mut c, &e) } }
    // what a click in the list of functions adds has to be right too
    for (_, how, what, code) in DOCS { if code.starts_with("widget(") || code.starts_with("function draw") { continue } let click = how.starts_with("open(") || how.starts_with("ask(") || how.starts_with("choose(") || how.starts_with("sound(") || how.starts_with("playPause") || how.starts_with("nextSong"); let body = if click { format!("tap(0, 0, 9, 9, () => {{ {code} }})") } else { code.to_string() }; let w = widget(&format!("function draw() {{ {body}\n}}"), "Uses=weather|music|notify\nSites=example.com|api.example.com\n"); let mut w = w; w.run(&World::sample(true), None); assert_eq!(w.error, None, "{how}"); assert!(what.len() > 5) }
    assert!(hints().iter().any(|h| h.0 == "slider") && hints().iter().any(|h| h.0 == "store") && !hints().iter().any(|h| h.0.contains(' ')));
}

// ---------- the Studio ----------
#[test]
fn studio_widgets_play_and_become_code() {
    for (id, _) in crate::maker::STARTS {
        let d = crate::maker::start(id); let back = Design::parse(&d.write()).unwrap(); assert_eq!((back.blocks.len(), back.back.clone(), back.write()), (d.blocks.len(), d.back.clone(), d.write()), "{id}"); assert!(d.blocks.iter().all(|b| !b.id.is_empty()));
        let code = crate::tocode::write(&d); let c = Design::inspect(&code).unwrap_or_else(|e| panic!("{id}: {e}\n{code}"));
        for x in [&d, &c] { for still in [true, false] { let mut w = Widget::new(x.clone(), Rc::new(NoNet)); w.clock = Some(0.0); let e = World { still, ..World::sample(still) }; w.run(&e, None); w.clock = Some(500.0); w.frame(); assert_eq!(w.error, None, "{id}\n{}", x.code); let mut c = gfx::Canvas::new(w.d.w, w.d.h, 1.0); w.draw(&mut c, &e); assert!(c.px.data().iter().any(|p| *p != 0)) } }
    }
}
#[test]
fn blocks_remember_and_react() {
    let d = |b: &str| Design::parse(&format!("GlassWidget=1\nName=T\nSize=200,200\n[block]\n{b}")).unwrap(); let e = World { still: false, sample: false, now: Some(1_792_662_060_000), ..World::sample(true) };
    let mut w = Widget::new(d("Kind=counter\nRect=0,0,200,80\nFontSize=30\nId=c1\nGoal=3\nStep=1"), Rc::new(NoNet)); w.clock = Some(0.0); w.run(&e, None); let plus = *w.taps.last().unwrap(); for _ in 0..3 { w.run(&e, Some((plus[0] + 4.0, plus[1] + 4.0))) } assert_eq!(w.error, None); assert!(w.store.borrow()["c1"].contains("\"n\":3"), "{:?}", w.store.borrow()); assert!(w.store_dirty.get());
    // a click on an old block does what was chosen, and an unknown block doesn't break the others
    let mut w = Widget::new(d("Kind=text\nRect=0,0,100,30\nText=Hi\nClick=open\nTarget=https://example.com\nMove=float\n[block]\nKind=somethingnew\nRect=0,40,10,10\n[block]\nKind=button\nRect=0,100,100,30\nText=B\nTarget=C:\\\\x"), Rc::new(NoNet)); w.clock = Some(0.0); w.run(&e, Some((10.0, 10.0))); w.run(&e, Some((10.0, 10.0))); w.run(&e, Some((10.0, 110.0))); assert_eq!(w.error, None); assert_eq!(*w.acts.borrow(), [("go".to_string(), "https://example.com".to_string()), ("go".to_string(), "C:\\x".to_string())]);
    assert_eq!((d("Kind=analog\nRect=0,0,9,9\nSeconds=1").refresh, d("Kind=text\nRect=0,0,9,9").refresh), (1.0, 60.0));
}

// ---------- the code editor ----------
#[test]
fn the_editor_helps() {
    use crate::edit::Edit; let mut e = Edit::new(""); for c in "ani".chars() { e.letter(c); } assert_eq!(e.pop.as_ref().unwrap().list[0].0, "animate"); e.key(9, false, false); assert_eq!(e.text(), "animate()"); for c in "\"x\", 5)".chars() { e.letter(c); } assert_eq!(e.text(), "animate(\"x\", 5)", "brackets and quotes that are there already aren't doubled");
    let mut e = Edit::new("function draw() {\nif (a) {\nrect(1,\n2)\n}\n// }\n}"); e.tidy(); assert_eq!(e.text(), "function draw() {\n  if (a) {\n    rect(1,\n      2)\n  }\n  // }\n}");
    let mut e = Edit::new("a = 1\nb = 2\nA = 3"); e.find = "a".into(); assert_eq!((e.next(false, true), e.replace("zz"), e.text()), ((1, 2), 2, "zz = 1\nb = 2\nzz = 3".into())); e.key(90, true, false); assert_eq!(e.text(), "a = 1\nb = 2\nA = 3");
    e.go(1); e.key(crate::sheet::ALT | 40, false, false); assert_eq!(e.text(), "b = 2\na = 1\nA = 3"); e.key(68, true, false); assert_eq!(e.text(), "b = 2\na = 1\na = 1\nA = 3");
    let mut e = Edit::new("  // it's (fine)\ncircle(1, "); e.go(2); e.key(35, false, false); assert_eq!(e.calls().as_deref(), Some("circle")); for c in "it's".chars() { e.letter(c); } assert!(e.text().ends_with("circle(1, it's"));
}
#[test]
fn icons_from_the_web() {
    let b = |d: &str| gfx::svg(d, 1.0, 0.0, 0.0).map(|p| { let b = p.bounds(); [b.left(), b.top(), b.right(), b.bottom()].map(|v| (v * 10.0).round() / 10.0) });
    assert_eq!(b("M2 2h20v20H2z"), Some([2.0, 2.0, 22.0, 22.0])); assert_eq!(b("M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20z"), Some([2.0, 2.0, 22.0, 22.0])); assert_eq!(b("m1-1.5.5.5L3,4"), Some([1.0, -1.5, 3.0, 4.0])); assert_eq!(b("M0 0C0 10 10 10 10 0S20-10 20 0"), Some([0.0, -10.0, 20.0, 10.0])); assert_eq!(b("nonsense"), None); assert!(b("M0 0L5 5 L oops").is_some());
}
#[test]
fn live_widgets_replace_the_older_ones() {
    use crate::market::read; let w = |id: &str, n: &str| format!("{{\"id\":\"{id}\",\"name\":\"{n}\",\"sha256\":\"{}\"}}", "a".repeat(64)); let t = format!("{{\"widgets\":[{},{}],\"live\":[{},{}]}}", w("dice", "Old"), w("moon", "Moon"), w("dice", "New"), w("fish", "Fish"));
    let l = read(&t, false).unwrap(); assert_eq!(l.iter().map(|i| (i.name.as_str(), i.live)).collect::<Vec<_>>(), [("New", true), ("Fish", true), ("Moon", false)]); assert!(l[0].address().ends_with("live/dice.glasswidget")); assert!(l[2].address().ends_with("widgets/moon.glasswidget")); assert!(!read(&t, true).unwrap().iter().any(|i| i.live), "the community can't put widgets in that list"); let l = read(&t.replace("\"name\":\"Moon\"", "\"name\":\"Moon\",\"live\":true"), true).unwrap(); assert!(l.iter().any(|i| i.name == "Moon" && i.live && i.address().ends_with("widgets/moon.glasswidget")), "one of the community that moves");
    let l = read(&crate::market::packed("index.json").unwrap(), false).unwrap(); for i in &l { let t = crate::market::packed(&i.file()).unwrap_or_else(|| panic!("{}", i.id)); assert_eq!(crate::market::sum(&t), i.sum, "{}", i.id); let mut w = Widget::new(Design::parse(&t).unwrap(), Rc::new(NoNet)); w.clock = Some(0.0); let e = World { still: false, ..World::sample(true) }; w.run(&e, None); w.clock = Some(300.0); w.frame(); assert_eq!(w.error, None, "{}", i.id) } assert!(l.iter().filter(|i| i.live).count() >= 8);
}

/// Files say which GlassDesk they need, so older ones and the website can tell.
#[test]
fn files_say_what_they_need() {
    let c = |code: &str| Design { code: code.into(), w: 170.0, h: 170.0, refresh: 60.0, ..Default::default() }.needs();
    assert_eq!(c("function draw() { text(\"live(30) and mix(1)\", 1, 1) } // animate(\"x\", 1)\n/* hover(1) */"), ""); assert_eq!(c("function mix(a, b) { return a }\nfunction draw() { text(mix(1, 2), 1, 1) }"), ""); assert_eq!(c("const o = { check: 1 }; function draw() { o.check(); text(1, 1, 1) }"), "");
    assert_eq!(c("function draw() { rect(0, 0, animate(\"w\", 20), 5) }"), "3.8"); assert_eq!(c("function draw() { text(`${language({ en: \"a\" })}`, 1, 1) }"), "3.8"); assert_eq!(c("function draw() { const l = [...random([1, 2])]; print (l) }"), "3.8");
    // all the old ones work in every version, all the new ones say it
    let l = crate::market::read(&crate::market::packed("index.json").unwrap(), false).unwrap(); for i in &l { let d = Design::parse(&crate::market::packed(&i.file()).unwrap()).unwrap(); assert_eq!(d.needs(), if i.live { "3.8" } else { "" }, "{}", i.id); assert!(d.newer().is_none()) }
    assert_eq!(crate::maker::start("clock").needs(), ""); assert_eq!(crate::maker::start("today").needs(), "3.8");
    let d = Design::parse("GlassWidget=1\nName=T\nNeeds=99.1\nCode=function draw() { }").unwrap(); assert_eq!(d.newer(), Some("99.1")); assert!(!d.write().contains("99.1"));
}

/// Words can always be read: a card with a color of its own decides whether they are white or black, and code can choose a look.
#[test]
fn a_look_of_its_own() {
    let d = |b: &str| { let mut d = crate::maker::start("today"); d.back = b.into(); d }; assert_eq!((d("").dark(), d("#1C1C1E").dark(), d("#FFFFFF").dark(), d("#FF9A9E,#FAD0C4").dark(), d("#0F2027,#2C5364").dark()), (None, Some(true), Some(false), Some(false), Some(true)));
    let c = Design::inspect("widget({ name: \"T\", look: \"dark\" })\nfunction draw() { }").unwrap(); assert_eq!(c.dark(), Some(true)); assert_eq!(Design::parse(&c.write()).unwrap().dark(), Some(true)); assert!(Design::inspect("widget({ look: \"blue\" })\nfunction draw() { }").is_err());
    let t = crate::tocode::write(&d("#FFFFFF")); assert!(t.contains("look: \"light\""), "{}", &t[..200]); assert!(!crate::tocode::write(&d("")).contains("look:"));
    // the widget itself knows it too
    let mut w = Widget::new(Design::parse(&format!("GlassWidget=1\nName=T\nSize=170,170\nLook=light\nCode={}", escape("function draw() { print(dark) }"))).unwrap(), Rc::new(NoNet)); w.run(&World::sample(true), None); assert_eq!((w.error.clone(), w.log.clone()), (None, vec!["false".to_string()]));
}

/// The widgets of GlassDesk that people have already become the ones that move, with everything they remember.
#[test]
fn old_widgets_come_alive() {
    use crate::market::{newer, packed}; let old = |id: &str| { let t = packed(&format!("widgets/{id}.glasswidget")).unwrap(); let mut d = Design::parse(&t).unwrap(); d.store = (id.into(), crate::market::sum(&t)); d };
    for id in ["pixel-weather", "water", "dice", "stopwatch"] { let d = old(id); let t = newer(&d).unwrap_or_else(|| panic!("{id}")); let n = Design::parse(&t).unwrap(); assert_eq!((n.store.0.as_str(), n.needs(), n.name.clone()), (id, "3.8", d.name.clone())); assert!(newer(&n).is_none(), "only once: {id}") }
    // water still knows how many glasses it were
    let n = Design::parse(&newer(&old("water")).unwrap()).unwrap(); let mut w = Widget::new(n, Rc::new(NoNet)); w.clock = Some(0.0); let e = World { sample: false, now: Some(1_792_662_060_000), ..World::sample(true) }; let day = crate::when::format(&chrono::DateTime::from_timestamp_millis(1_792_662_060_000).unwrap().with_timezone(&chrono::Local), "yyyy-MM-dd"); w.store.borrow_mut().insert("water".into(), format!("{{\"day\":\"{day}\",\"glasses\":3}}")); w.run(&e, None); assert_eq!(w.error, None); w.run(&e, Some((60.0, 90.0))); assert!(w.store.borrow()["water"].contains("4"), "{:?}", w.store.borrow());
    // someone else's widget with the same name, or an old one that could do less, stays as it is
    let mut d = old("water"); d.author = "Someone".into(); assert!(newer(&d).is_none()); let mut d = old("pixel-weather"); d.sites.clear(); assert!(newer(&d).is_none()); assert!(newer(&old("moon")).is_none());
}

/// Text that changes its size all the time doesn't fill the memory, and only what can be seen is drawn: things as big as a house don't take longer.
#[test]
fn drawing_stays_small() {
    use gfx::{Canvas, Face, Put, WHITE}; let mut c = Canvas::new(100.0, 60.0, 1.5); for i in 0..5000 { c.text("Beat 123", 0.0, 10.0, 100.0, 40.0, Put::new(14.0 + i as f32 * 0.003, Face::Text), &WHITE.into()) }
    let n = gfx::letters(); assert!(n > 500_000 && n < 7 << 20, "{n} bytes of letters");
    let mut w = widget("function draw() { live(60); const all = z => { icon('star', -50, -50, 100, { color: 'red' }); text('Hello', -50, -50, { size: 90 }); weatherIcon(-40, -40, 80, 3, 12) }; group({ x: 80, y: 80, scale: 5000, rotate: 30, alpha: .5 }, all); group({ x: 80, y: 80, scale: 900 }, all); group({ x: 80, y: 80, scale: 40, rotate: 200 }, all); line(0, 0, 1e9, 1e9, { width: .001, dash: true }) }", "");
    let e = World { still: false, ..World::sample(true) }; w.run(&e, None); assert_eq!(w.error, None); let t = Instant::now(); for _ in 0..5 { let mut c = Canvas::new(170.0, 170.0, 2.0); w.draw(&mut c, &e); } assert!(t.elapsed().as_millis() < 3000, "{:?}", t.elapsed());
}

/// Code that froze GlassDesk doesn't run again until it's changed, and what isn't saved in the editors comes back.
#[test]
fn frozen_code_and_kept_work() {
    use crate::{editor::Editor, maker::{self, Maker}, sheet::*}; let code = "widget({ name: \"Ice\" })\nfunction draw() { print(\"it ran\") }"; let d = Design { code: code.into(), w: 170.0, h: 170.0, refresh: 60.0, ..Default::default() }; FROZEN.lock().unwrap().push(d.mark());
    let mut w = Widget::new(d.clone(), Rc::new(NoNet)); w.run(&World::sample(true), None); assert_eq!((w.error.as_deref(), w.log.len()), (Some(FROZE), 0)); assert_eq!(Design::inspect(code).err().as_deref(), Some(FROZE));
    let mut w = Widget::new(Design { code: code.replace("ran", "runs"), ..d }, Rc::new(NoNet)); w.run(&World::sample(true), None); assert_eq!((w.error.clone(), w.log.clone()), (None, vec!["it runs".to_string()]));
    let (cfg, world) = (Cfg::blank(), World::sample(true)); let look = fence::Look::from(&cfg, true); let h = Host { dark: true, accent: look.accent, look: &look, behind: None, cfg: &cfg, icon: &|_| None, wall: None, net: Rc::new(NoNet), world: &world };
    let mut e = Editor::fresh("hello"); assert!(e.draft().is_none()); e.on(Ev::Letter('q'), &h); let t = e.draft().expect("something was typed"); let d = Design::parse(&t).unwrap(); assert!(d.code.starts_with('q'), "{}", &d.code[..20]);
    let mut b = Editor::back(d, ""); assert!(b.draft().is_some() && b.unsaved().is_some(), "it still isn't saved"); b.tell("saved", "w1", &h); assert!(b.draft().is_none() && b.unsaved().is_none());
    let m = Maker::new(maker::start("today"), ""); assert!(m.draft().is_none()); let mut m = Maker::back(maker::start("today"), ""); let d = Design::parse(&m.draft().unwrap()).unwrap(); assert_eq!(d.blocks.len(), maker::start("today").blocks.len()); m.tell("shown", "w2", &h); assert!(m.draft().is_none());
}

/// What the question about an update shows of a release's text.
#[test]
fn release_notes_become_plain() {
    let t = "## Widgets you can play with\r\n\r\n![Live](https://a.b/c.webp)\n<img src=x>\n- **All** of them `move`, see [the guide](https://a.b/(x)) and [more](y)\n> Quiet\n";
    assert_eq!(crate::news::plain(t), "Widgets you can play with\n- All of them move, see the guide) and more\nQuiet"); let l = crate::news::plain(&"- a line of about thirty letters\n".repeat(40)); assert_eq!(l.lines().count(), 12); assert!(crate::news::plain(&format!("{}\n{}", "a".repeat(600), "b".repeat(300))).ends_with('a')); assert_eq!(crate::news::plain("[a] and (b)"), "[a] and (b)");
}
