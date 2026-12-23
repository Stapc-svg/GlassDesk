// Gives the Windows program its icon, its details (right-click > Properties) and its manifest.
fn main() {
    println!("cargo:rerun-if-changed=build.rs");
    println!("cargo:rerun-if-changed=assets/GlassDesk.ico");
    println!("cargo:rerun-if-changed=assets/GlassDesk.manifest");
    market();
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() != Ok("windows") { return }
    let mut r = winresource::WindowsResource::new();
    r.set_icon("assets/GlassDesk.ico").set_manifest_file("assets/GlassDesk.manifest");
    r.set("ProductName", "GlassDesk").set("FileDescription", "GlassDesk").set("CompanyName", "Stapc-svg").set("LegalCopyright", "MIT license").set("OriginalFilename", "GlassDesk.exe").set("Comments", "https://github.com/Stapc-svg/GlassDesk");
    r.compile().expect("the icon and the details of the program");
}
/// Packs the marketplace's own widgets into one small file, so they work without internet.
fn market() {
    use std::io::Write;
    let from = std::path::Path::new("../marketplace"); println!("cargo:rerun-if-changed=../marketplace/index.json"); println!("cargo:rerun-if-changed=../marketplace/widgets");
    let mut t = format!("index.json\u{2}{}", std::fs::read_to_string(from.join("index.json")).expect("the marketplace's list"));
    let mut l: Vec<_> = std::fs::read_dir(from.join("widgets")).expect("the marketplace's widgets").flatten().map(|f| f.path()).collect(); l.sort();
    for f in l { t.push_str(&format!("\u{1}{}\u{2}{}", f.file_name().unwrap().to_string_lossy(), std::fs::read_to_string(&f).unwrap())) }
    let mut z = flate2::write::DeflateEncoder::new(vec![], flate2::Compression::best()); z.write_all(t.as_bytes()).unwrap();
    std::fs::write(std::path::Path::new(&std::env::var("OUT_DIR").unwrap()).join("market.bin"), z.finish().unwrap()).unwrap();
}
