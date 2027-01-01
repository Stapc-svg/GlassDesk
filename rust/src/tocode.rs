//! "Turn it into code": writes the code of a widget from the Studio. The functions of its blocks come along, so all of it can be changed.
use crate::code::{Block, Design};

const FILES: [&str; 2] = [include_str!("studio.js"), include_str!("studio_code.js")];
/// Small things the functions use, in the order they have to be in.
const HELPERS: [&str; 14] = ["ink", "hue", "lines", "today", "amount", "steady", "knob", "past", "suns", "turns", "spins", "PETS", "alive", "kicks"];

fn uses(code: &str, name: &str) -> bool { code.split(|c: char| !c.is_alphanumeric() && c != '_' && c != '$').any(|w| w == name) }
/// A function or a constant from those files, with the line over it that says what it does.
fn piece(name: &str) -> Option<String> {
    FILES.iter().find_map(|f| {
        let f = f.replace('\r', ""); let at = [format!("\nfunction {name}("), format!("\nconst {name} = ")].iter().find_map(|h| f.find(h))? + 1; let line = f[at..].find('\n')? + at; let end = if f[at..line].ends_with('{') { f[at..].find("\n}")? + at + 2 } else { line };
        let mut from = at; while let Some(p) = f[..from - 1].rfind('\n') { let l = &f[p + 1..from - 1]; if l.starts_with("//") && !l.starts_with("// ---") { from = p + 1 } else { break } } Some(f[from..end].to_string())
    })
}
fn n(v: f32) -> String { let t = format!("{v:.1}"); t.trim_end_matches('0').trim_end_matches('.').to_string() }
fn s(t: &str) -> String { serde_json::to_string(t).unwrap_or_default() }
/// The color the way code writes it. Empty: the usual one.
fn color(b: &Block) -> String { let c = match b.color.as_str() { "auto" | "" => "text", "sub" => "secondary", c => c }; if b.opacity < 100.0 { format!("alpha({}, {})", s(c), format!("{:.2}", b.opacity / 100.0).trim_end_matches('0')) } else if c == "text" { String::new() } else { s(c) } }
/// { a: 1, b: "x" } from the parts that say something.
fn list(l: &[(&str, String)]) -> String { let l: Vec<String> = l.iter().filter(|p| !p.1.is_empty()).map(|p| format!("{}: {}", p.0, p.1)).collect(); format!("{{ {} }}", l.join(", ")) }
fn yes(on: bool) -> String { if on { "true".into() } else { String::new() } }
fn words(b: &Block, what: &str, wrap: bool) -> String {
    format!("text({what}, {}, {}, {})", n(b.r[0] + b.size * 0.16), n(b.r[1]), list(&[("size", n(b.size)), ("weight", if b.bold { s("bold") } else { String::new() }), ("color", color(b)), ("align", if b.align == "left" { String::new() } else { s(&b.align) }), ("width", n((b.r[2] - b.size * 0.3).max(4.0))), ("height", n(b.r[3])), ("wrap", yes(wrap)), ("middle", "true".into())]))
}
/// A block as one line of code.
fn call(b: &Block, i: usize) -> String {
    let [x, y, w, h] = b.r; let id = if b.id.is_empty() { format!("{}{i}", b.kind) } else { b.id.clone() }; let own = match b.color.as_str() { "auto" | "" => String::new(), c => s(c) }; let at = |more: &[(&str, String)]| { let mut l = vec![("id", s(&id)), ("x", n(x)), ("y", n(y)), ("w", n(w)), ("h", n(h))]; l.extend(more.iter().cloned()); list(&l) };
    let (text, size, goal, step, daily, bold) = (("text", if b.text.is_empty() { String::new() } else { s(&b.text) }), ("size", n(b.size)), ("goal", if b.goal > 0.0 { n(b.goal) } else { String::new() }), ("step", if b.step != 0.0 && b.step != 1.0 { n(b.step) } else { String::new() }), ("daily", yes(b.daily)), ("bold", yes(b.bold))); let hue = ("color", own); let source = ("source", s(&b.source)); let format = ("format", s(&b.format)); let radius = ("radius", if b.radius > 0.0 { n(b.radius) } else { String::new() });
    match b.kind.as_str() {
        "text" => words(b, &s(&b.text), true), "time" => words(b, &if b.format.is_empty() || b.format == "auto" { "format(now(), clock24() ? \"HH:mm\" : \"h:mm\")".into() } else { format!("format(now(), {})", s(&b.format)) }, false), "date" => words(b, &format!("format(now(), {})", s(if b.format.is_empty() { "dddd, d MMMM" } else { &b.format })), false),
        "value" => words(b, &format!("{}Math.round(amount({}) * 100) + \"%\"", if b.text.is_empty() { String::new() } else { format!("{} + ", s(&format!("{}  ", b.text))) }, s(&b.source)), false),
        "icon" => { let d = w.min(h); let c = color(b); format!("icon({}, {}, {}, {}{})", s(&b.icon), n(x + (w - d) / 2.0), n(y + (h - d) / 2.0), n(d), if c.is_empty() { c } else { format!(", {{ color: {c} }}") }) }
        "shape" => { let c = color(b); let c = if c.is_empty() { s("text") } else { c }; match b.shape.as_str() { "line" => if w >= h { format!("line({}, {}, {}, {}, {{ color: {c}, line: {} }})", n(x), n(y + h / 2.0), n(x + w), n(y + h / 2.0), n((b.thick * 0.3).max(1.0))) } else { format!("line({}, {}, {}, {}, {{ color: {c}, line: {} }})", n(x + w / 2.0), n(y), n(x + w / 2.0), n(y + h), n((b.thick * 0.3).max(1.0))) }, "circle" if (w - h).abs() < 1.0 => format!("circle({}, {}, {}, {{ color: {c} }})", n(x + w / 2.0), n(y + h / 2.0), n(w / 2.0)), k => format!("rect({}, {}, {}, {}, {{ color: {c}, radius: {} }})", n(x), n(y), n(w), n(h), n(if k == "circle" { w.min(h) / 2.0 } else { b.radius })) } }
        "image" => format!("image(\"https://example.com/picture.jpg\", {}, {}, {}, {}, {{ radius: {} }}) // code can't hold your picture: put it on the internet, and its site in sites: [\"…\"]", n(x), n(y), n(w), n(h), n(b.radius)),
        "button" => { let web = b.target.starts_with("https://"); let act = match b.click.as_str() { "" | "open" => if web { format!("open({})", s(&b.target)) } else { String::new() }, "music" => "playPause()".into(), "next" => "nextSong()".into(), "confetti" => "confetti()".into(), "ding" => "sound(\"ding\")".into(), _ => String::new() }; let c = if b.format == "accent" { String::new() } else if color(b).is_empty() { s("text") } else { color(b) };
            format!("button({}, {}, {}, {}, {}, () => {{ {act}{} }}, {})", s(&b.text), n(x), n(y), n(w), n(h), if act.is_empty() { "/* only widgets from the Studio can open apps and folders */" } else { "" }, list(&[("size", n(b.size)), ("icon", if b.icon.is_empty() { String::new() } else { s(&b.icon) }), ("style", match b.format.as_str() { "accent" => s("filled"), "text" => s("plain"), _ => String::new() }), ("color", c)])) }
        "analog" => format!("clockface({})", at(&[hue, ("seconds", yes(b.seconds))])), "ring" => format!("gauge({})", at(&[source, text, hue, ("line", n(b.thick))])), "bar" => format!("meter({})", at(&[source, text, hue, ("line", n(b.thick))])),
        "countdown" => format!("countdown({})", at(&[("until", s(&b.when.replace(' ', "T"))), text, size, bold, hue, ("align", s(&b.align))])), "weather" => format!("forecast({})", at(&[("shows", s(&b.format)), size, bold, hue])), "music" => format!("playing({})", at(&[size, hue])),
        "list" => format!("checklist({})", at(&[text, size, bold, hue])), "counter" => format!("counter({})", at(&[text, size, goal, step, daily, hue])), "switch" => format!("onoff({})", at(&[text, size, bold, ("icon", if b.icon.is_empty() { String::new() } else { s(&b.icon) }), hue])), "slider" => format!("fader({})", at(&[text, ("icon", if b.icon.is_empty() { String::new() } else { s(&b.icon) }), hue])),
        "timer" => format!("timer({})", at(&[text, goal, hue])), "stopwatch" => format!("stopwatch({})", at(&[text, size, hue])), "city" => format!("citytime({})", at(&[source, text, size, hue])), "graph" => format!("livegraph({})", at(&[source, text, hue])), "scene" => format!("landscape({})", at(&[format, ("seconds", yes(b.seconds)), radius])),
        "pet" => format!("pet({})", at(&[format, text, hue, daily])), "water" => format!("water({})", at(&[source, goal, text, size, ("shape", s(&b.shape)), radius, daily, hue])), "words" => format!("words({})", at(&[text, format, daily, size, bold, ("align", s(&b.align)), hue])), "effect" => format!("effect({})", at(&[format, goal, radius, hue])),
        "wheel" => format!("wheel({})", at(&[text])), "note" => format!("sticky({})", at(&[("text", s(&b.text)), size, bold, hue])), "week" => format!("week({})", at(&[text, hue])), "search" => format!("search({})", at(&[text, format, size, hue])), k => format!("// {k}"),
    }
}
pub fn write(d: &Design) -> String {
    // short names in place of the ones the Studio gave: list, timer, timer2
    let mut d = d.clone(); let mut have: std::collections::HashMap<String, u32> = Default::default(); for b in &mut d.blocks { let n = have.entry(b.kind.clone()).or_insert(0); *n += 1; b.id = if *n == 1 { b.kind.clone() } else { format!("{}{n}", b.kind) } } let d = &d;
    let mut body = String::new(); if !d.back.is_empty() { let l: Vec<String> = d.back.split(',').map(s).collect(); body += &if l.len() > 1 { format!("  background(gradient([{}], 120))\n", l.join(", ")) } else { format!("  background({})\n", l[0]) } }
    for (i, b) in d.blocks.iter().enumerate() {
        let c = call(b, i); let [x, y, w, h] = b.r; let old = !["button", "music", "list", "counter", "switch", "slider", "timer", "stopwatch", "city", "graph", "scene", "pet", "water", "words", "effect", "wheel", "note", "week", "search"].contains(&b.kind.as_str()); let place = format!("{}, {}, {}, {}", n(x), n(y), n(w), n(h)); let id = if b.id.is_empty() { format!("{}{i}", b.kind) } else { b.id.clone() };
        let click = match b.click.as_str() { "open" if old && b.target.starts_with("https://") => format!("open({})", s(&b.target)), "music" if old => "playPause()".into(), "next" if old => "nextSong()".into(), "confetti" if old => format!("confetti({}, {})", n(x + w / 2.0), n(y + h / 2.0)), "ding" if old => "sound(\"ding\")".into(), k @ ("jump" | "spin" | "pop") => format!("kicks[{}] = {{ t: live(), how: \"{k}\" }}", s(&id)), _ => String::new() };
        let tap = if click.is_empty() { String::new() } else { format!("tap({place}, () => {{ {click} }})") }; let kicks = matches!(b.click.as_str(), "jump" | "spin" | "pop");
        if b.go.is_empty() && b.hover.is_empty() && !kicks { body += &format!("  {c}\n"); if !tap.is_empty() { body += &format!("  {tap}\n") } continue }
        let how = list(&[("id", s(&id)), ("i", i.to_string()), ("x", n(x)), ("y", n(y)), ("w", n(w)), ("h", n(h)), ("move", if b.go.is_empty() { String::new() } else { s(&b.go) }), ("speed", if matches!(b.speed.as_str(), "slow" | "fast") { s(&b.speed) } else { String::new() }), ("hover", if b.hover.is_empty() { String::new() } else { s(&b.hover) })]);
        body += &format!("  moving({how}, () => {{\n    {c}\n{}  }})\n", if tap.is_empty() { String::new() } else { format!("    {tap}\n") })
    }
    // the functions it uses, and what those use
    let all = ["moving", "clockface", "gauge", "meter", "countdown", "forecast", "playing", "checklist", "counter", "onoff", "fader", "timer", "stopwatch", "citytime", "livegraph", "landscape", "pet", "water", "words", "effect", "wheel", "sticky", "week", "search"]; let mut code: Vec<String> = all.iter().filter(|f| uses(&body, f) && body.contains(&format!("{f}("))).filter_map(|f| piece(f)).collect();
    let mut help: Vec<String> = vec![]; loop { let have = format!("{body}{}{}", code.join("\n"), help.join("\n")); let next = HELPERS.iter().filter(|h| uses(&have, h)).filter_map(|h| piece(h)).collect::<Vec<_>>(); if next.len() == help.len() { break } help = next }
    let text = format!("{body}{}", code.join("\n")); let mut u = vec![]; for (f, k) in [("weather()", "weather"), ("music()", "music"), ("playPause()", "music"), ("nextSong()", "music"), ("notify(", "notify")] { if text.contains(f) && !u.contains(&s(k)) { u.push(s(k)) } }
    let size = match (d.w as i32, d.h as i32) { (170, 170) => s("small"), (360, 170) => s("medium"), (360, 360) => s("large"), _ => format!("[{}, {}]", n(d.w), n(d.h)) };
    let head = list(&[("name", s(&d.name)), ("size", size), ("look", d.dark().map_or(String::new(), |k| s(if k { "dark" } else { "light" }))), ("refresh", n(d.pulse())), ("author", if d.author.is_empty() { String::new() } else { s(&d.author) }), ("about", if d.about.is_empty() { String::new() } else { s(&d.about) }), ("category", if d.category.is_empty() { String::new() } else { s(&d.category) }), ("uses", if u.is_empty() { String::new() } else { format!("[{}]", u.join(", ")) })]);
    code.insert(0, help.join("\n")); code.retain(|c| !c.is_empty()); format!("// Made in the Widget Studio and turned into code. draw() puts every block in its place{}\nwidget({head})\n\nfunction draw() {{\n{body}}}\n{}", if code.is_empty() { "." } else { ";\n// the functions under it draw them." }, code.iter().map(|c| format!("\n{c}\n")).collect::<String>())
}
