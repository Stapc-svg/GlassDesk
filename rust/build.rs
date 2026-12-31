// Gives the Windows program its icon, its details (right-click > Properties) and its manifest.
fn main() {
    println!("cargo:rerun-if-changed=build.rs");
    println!("cargo:rerun-if-changed=assets/GlassDesk.ico");
    println!("cargo:rerun-if-changed=assets/GlassDesk.manifest");
    market();
    languages();
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() != Ok("windows") { return }
    let mut r = winresource::WindowsResource::new();
    r.set_icon("assets/GlassDesk.ico").set_manifest_file("assets/GlassDesk.manifest");
    r.set("ProductName", "GlassDesk").set("FileDescription", "GlassDesk").set("CompanyName", "Stapc-svg").set("LegalCopyright", "MIT license").set("OriginalFilename", "GlassDesk.exe").set("Comments", "https://github.com/Stapc-svg/GlassDesk");
    r.compile().expect("the icon and the details of the program");
}
/// Packs the marketplace's own widgets into one small file, so they work without internet.
fn market() {
    use std::io::Write;
    let from = std::path::Path::new("../marketplace"); println!("cargo:rerun-if-changed=../marketplace/index.json"); println!("cargo:rerun-if-changed=../marketplace/widgets"); println!("cargo:rerun-if-changed=../marketplace/live");
    let mut t = format!("index.json\u{2}{}", std::fs::read_to_string(from.join("index.json")).expect("the marketplace's list"));
    for d in ["widgets", "live"] {
        let mut l: Vec<_> = std::fs::read_dir(from.join(d)).expect("the marketplace's widgets").flatten().map(|f| f.path()).filter(|f| f.extension().is_some_and(|e| e == "glasswidget")).collect(); l.sort();
        for f in l { t.push_str(&format!("\u{1}{d}/{}\u{2}{}", f.file_name().unwrap().to_string_lossy(), std::fs::read_to_string(&f).unwrap())) }
    }
    let mut z = flate2::write::DeflateEncoder::new(vec![], flate2::Compression::best()); z.write_all(t.as_bytes()).unwrap();
    std::fs::write(std::path::Path::new(&std::env::var("OUT_DIR").unwrap()).join("market.bin"), z.finish().unwrap()).unwrap();
}
/// Packs the translations: the regular GlassDesk's, and the words only this version has.
fn languages() {
    use std::io::Write; let mut t = String::new(); println!("cargo:rerun-if-changed=../assets/lang"); println!("cargo:rerun-if-changed=lang");
    for l in ["zh", "es", "ru", "de", "fr", "pt", "ja", "he"] { t.push_str(l); for d in ["../assets/lang", "lang"] { if let Ok(f) = std::fs::read_to_string(format!("{d}/{l}.txt")) { for q in f.lines().filter(|q| !q.starts_with('#') && q.contains('\t')) { t.push('\n'); t.push_str(q) } } } t.push('\u{1}') }
    let mut z = flate2::write::DeflateEncoder::new(vec![], flate2::Compression::best()); z.write_all(t.as_bytes()).unwrap(); std::fs::write(std::path::Path::new(&std::env::var("OUT_DIR").unwrap()).join("lang.bin"), z.finish().unwrap()).unwrap();
}
