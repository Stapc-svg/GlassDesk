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
    u.draw(&mut gfx::Canvas::new(w, h, 1.0), w, h, &crate::ui::sample(|_, _| None), &c, true);
    (u, c)
}
#[test]
fn every_page_of_the_settings() {
    for page in 0..10 { for (w, h) in [(740.0, 440.0), (1600.0, 1000.0)] { for dark in [true, false] {
        let (mut u, c) = window(page, "", w, h);
        let mut p = gfx::Canvas::new(w, h, 1.0); u.draw(&mut p, w, h, &crate::ui::sample(|_, _| None), &c, dark);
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
    let (mut u, _) = window(0, "corners of your file panels", 900.0, 600.0);
    u.key(Key::Tab(true));
    assert_eq!(u.key(Key::Right).1, Some(Act::Set("Radius".into(), "18".into())));
    assert_eq!(u.key(Key::Left).1, Some(Act::Set("Radius".into(), "14".into())));
    // Tab reaches everything and comes back
    let (mut u, c) = window(3, "", 900.0, 600.0);
    for _ in 0..200 { u.key(Key::Tab(false)); u.draw(&mut gfx::Canvas::new(900.0, 600.0, 1.0), 900.0, 600.0, &crate::ui::sample(|_, _| None), &c, true); }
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
