//! The themes: a color, the glass, the tint and the corners, all with one click. The same ones as in the regular GlassDesk.
use crate::{cfg::Cfg, gfx::*};

pub struct Theme { pub id: &'static str, pub name: &'static str, pub about: &'static str, pub accent: &'static str, dark: [&'static str; 2], light: [&'static str; 2], /** the second color of its glow; "-1": no glow */ glow: &'static str, pub mode: &'static str, pub glass: &'static str, pub tint: u8, pub radius: u8, kind: &'static str }
const fn t(id: &'static str, name: &'static str, about: &'static str, accent: &'static str, dark: [&'static str; 2], light: [&'static str; 2], glow: &'static str, mode: &'static str, glass: &'static str, tint: u8, radius: u8, kind: &'static str) -> Theme { Theme { id, name, about, accent, dark, light, glow, mode, glass, tint, radius, kind } }
pub static ALL: [Theme; 26] = [
    t("glassdesk", "GlassDesk", "Frosted navy glass with a soft glow", "7C9CFF", ["1A2140", "0C1022"], ["FFFFFF", "ECF0FA"], "B06CFF", "Dark", "frosted", 45, 18, ""),
    t("clean", "Clean", "Bright, flat and rounded", "007AFF", ["1C1C1E", "1C1C1E"], ["FFFFFF", "FFFFFF"], "-1", "Auto", "frosted", 95, 22, "solid"),
    t("midnight", "Midnight", "Deep violet glass", "A78BFA", ["241446", "0E0820"], ["F4EEFF", "E4DAFA"], "FF6FA8", "Dark", "frosted", 50, 16, ""),
    t("ocean", "Ocean", "Teal water and cyan light", "4FC3F7", ["0A3450", "061628"], ["E8F8FF", "D2ECF8"], "2DD4BF", "Dark", "frosted", 40, 18, ""),
    t("sunset", "Sunset", "Warm coral evening glow", "FF8A65", ["5C2632", "28101E"], ["FFF0E8", "FFE0D6"], "FFC46B", "Dark", "frosted", 38, 20, ""),
    t("forest", "Forest", "Green glass, fresh and calm", "5BD68A", ["123C2C", "081A14"], ["ECFAF0", "D6F0DE"], "C6F68D", "Dark", "frosted", 42, 14, ""),
    t("rose", "Rose", "Soft pink and lilac", "F48FB1", ["501E3A", "220C1C"], ["FFECF4", "FADAE8"], "C77DFF", "Dark", "frosted", 38, 22, ""),
    t("aurora", "Aurora", "Northern lights, teal to purple", "2DD4BF", ["102C48", "2C1242"], ["E6FAFF", "F0E4FF"], "C77DFF", "Dark", "frosted", 40, 18, ""),
    t("frost", "Frost", "Icy white glass", "3B82F6", ["1E2838", "121824"], ["F6FAFF", "E2ECFA"], "7DD3FC", "Light", "frosted", 45, 22, ""),
    t("ember", "Ember", "Glowing coals, red and amber", "FF6B4A", ["3A1410", "160806"], ["FFF1EC", "FFE2D8"], "FFB347", "Dark", "frosted", 48, 16, ""),
    t("lavender", "Lavender", "Light lilac glass", "8B5CF6", ["2A2140", "16122A"], ["F7F2FF", "EDE4FF"], "F0ABFC", "Light", "frosted", 42, 20, ""),
    t("mint", "Mint", "Cool, fresh and light", "10B981", ["123A34", "081C18"], ["F0FFF9", "DDF7EE"], "67E8F9", "Light", "frosted", 42, 20, ""),
    t("neon", "Neon", "Black glass with a glowing edge", "FF2BD6", ["0A0814", "04040A"], ["FAF5FF", "F0E8FA"], "00E5FF", "Dark", "frosted", 70, 14, "neon"),
    t("graphite", "Graphite", "Quiet gray, no color", "98989D", ["2C2C30", "1C1C20"], ["F0F0F2", "E2E2E6"], "-1", "Dark", "frosted", 50, 12, ""),
    t("paper", "Paper", "Warm, solid and easy to read", "D97706", ["24211C", "24211C"], ["FAF7F0", "FAF7F0"], "-1", "Light", "frosted", 95, 10, "solid"),
    t("classic", "Classic", "The original GlassDesk 1.7 look", "7C9CFF", ["12141C", "12141C"], ["F8F9FC", "F8F9FC"], "-1", "Auto", "frosted", 30, 16, ""),
    t("mica", "Mica material", "Calm and mostly solid", "60CDFF", ["202020", "1C1C1C"], ["F3F3F3", "EEEEEE"], "-1", "Auto", "frosted", 82, 8, "win"),
    t("acrylic", "Acrylic material", "Fully blurred, see-through", "60CDFF", ["2C2C2C", "202020"], ["FCFCFC", "F3F3F3"], "-1", "Auto", "blur", 30, 8, "win"),
    t("mica-alt", "Mica Alt", "Deeper, darker Mica", "60CDFF", ["0A0A0A", "141414"], ["E8E8E8", "DADADA"], "-1", "Dark", "frosted", 88, 8, "win"),
    t("win-light", "Windows Light", "Default light", "0078D4", ["2B2B2B", "202020"], ["FFFFFF", "F3F3F3"], "-1", "Light", "frosted", 78, 8, "win"),
    t("win-dark", "Windows Dark", "Default dark", "4CC2FF", ["2B2B2B", "1F1F1F"], ["F9F9F9", "EFEFEF"], "-1", "Dark", "frosted", 78, 8, "win"),
    t("bloom", "Bloom", "Blue Windows 11 flower", "0078D4", ["0B2A5C", "061630"], ["EAF3FF", "D6E6FA"], "-1", "Dark", "blur", 50, 8, "win"),
    t("glow", "Glow", "Purple light, soft acrylic", "C48BFF", ["2A1846", "140A26"], ["F6EEFF", "E8DAFA"], "-1", "Dark", "blur", 48, 8, "win"),
    t("sunrise", "Sunrise", "Warm orange morning", "FF9A3C", ["4A2410", "200E06"], ["FFF3E8", "FFE4CC"], "-1", "Light", "blur", 48, 8, "win"),
    t("flow", "Flow", "Fresh blue-green waves", "00B7C3", ["08343C", "041A1E"], ["E6FBFC", "CFF2F4"], "-1", "Dark", "blur", 48, 8, "win"),
    t("captured-motion", "Captured Motion", "Dark with deep pink motion", "E3008C", ["2A0A20", "10040C"], ["FFEAF6", "F8D6EA"], "-1", "Dark", "frosted", 62, 8, "win"),
];
impl Theme {
    pub fn solid(&self) -> bool { self.kind == "solid" }
    pub fn neon(&self) -> bool { self.kind == "neon" }
    pub fn windows(&self) -> bool { self.kind == "win" }
    pub fn colors(&self, dark: bool) -> [Rgba; 2] { let c = if dark { &self.dark } else { &self.light }; [k(c[0]), k(c[1])] }
    pub fn glow(&self) -> Option<Rgba> { (self.glow != "-1").then(|| k(self.glow)) }
    pub fn apply(&self, c: &mut Cfg) { for (k, v) in [("Look", self.id), ("Accent", self.accent), ("GlassStyle", self.glass), ("Theme", self.mode)] { c.set(k, v) } c.set("Opacity", &self.tint.to_string()); c.set("Radius", &self.radius.to_string()); }
}
fn k(s: &str) -> Rgba { hex(&format!("#{s}")).unwrap_or(WHITE) }
pub fn find(id: &str) -> Option<&'static Theme> { ALL.iter().find(|t| t.id.eq_ignore_ascii_case(id.trim())) }
/// The theme now. People who never chose one have the quiet look GlassDesk Rust started with.
pub fn now(c: &Cfg) -> &'static Theme { c.get("Look").and_then(find).unwrap_or_else(|| find("classic").unwrap()) }
