// Gives the Windows program its icon, its details (right-click > Properties) and its manifest.
fn main() {
    println!("cargo:rerun-if-changed=build.rs");
    println!("cargo:rerun-if-changed=assets/GlassDesk.ico");
    println!("cargo:rerun-if-changed=assets/GlassDesk.manifest");
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() != Ok("windows") { return }
    let mut r = winresource::WindowsResource::new();
    r.set_icon("assets/GlassDesk.ico").set_manifest_file("assets/GlassDesk.manifest");
    r.set("ProductName", "GlassDesk").set("FileDescription", "GlassDesk").set("CompanyName", "Stapc-svg").set("LegalCopyright", "MIT license").set("OriginalFilename", "GlassDesk.exe").set("Comments", "https://github.com/Stapc-svg/GlassDesk");
    r.compile().expect("the icon and the details of the program");
}
