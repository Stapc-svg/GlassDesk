//! Small sounds for widgets, made from numbers: a pop, a tick, a bell, or a note. No Windows code.
const RATE: f32 = 22050.0;
/// The sounds sound() knows.
pub const NAMES: [&str; 6] = ["pop", "tick", "ding", "win", "no", "whoosh"];
/// A sound as a .wav file in memory. `note`: how high it is, for "note".
pub fn wav(name: &str, note: f32, ms: f32) -> Vec<u8> {
    use std::f32::consts::TAU; let long = match name { "pop" => 0.09, "tick" => 0.03, "ding" => 0.7, "win" => 0.75, "no" => 0.28, "whoosh" => 0.3, _ => ms / 1000.0 + 0.12 }; let n = (long * RATE) as usize; let mut turn = 0f32; let mut r = 7u32; let mut low = 0f32;
    let l: Vec<i16> = (0..n).map(|i| {
        let t = i as f32 / RATE; let p = t / long; let mut tone = |f: f32| { turn += f / RATE; (turn * TAU).sin() };
        let v = match name {
            "pop" => tone(620.0 - 380.0 * p) * (1.0 - p).powi(2), "tick" => tone(1900.0) * (1.0 - p).powi(3) * 0.6, "ding" => (tone(1046.5) + 0.45 * (t * 2093.0 * TAU).sin() + 0.2 * (t * 3139.0 * TAU).sin()) * (-t * 7.0).exp() * 0.7,
            "win" => { let k = ((t / 0.12) as usize).min(3); let f = [523.3, 659.3, 784.0, 1046.5][k]; let s = t - k as f32 * 0.12; tone(f) * (-s * if k == 3 { 5.0 } else { 9.0 }).exp() * 0.8 } "no" => { let f = if t < 0.13 { 220.0 } else { 165.0 }; let s = if t < 0.13 { t } else { t - 0.13 }; (tone(f) + 0.3 * (t * f * 3.0 * TAU).sin()) * (-s * 12.0).exp() * 0.8 }
            "whoosh" => { r = r.wrapping_mul(1664525).wrapping_add(1013904223); let w = (r >> 16) as f32 / 32768.0 - 1.0; low += (w - low) * (0.05 + 0.3 * (p * std::f32::consts::PI).sin()); low * (p * std::f32::consts::PI).sin() * 1.6 }
            // a note like a soft piano
            _ => { let h = |k: f32, a: f32, d: f32| a * (t * note * k * TAU).sin() * (-t * d).exp(); (h(1.0, 1.0, 3.2) + h(2.0, 0.42, 5.0) + h(3.0, 0.16, 7.5) + h(4.0, 0.07, 10.0)) * 0.62 }
        };
        let edge = (t * 400.0).min(1.0) * ((long - t) * 40.0).min(1.0); (v * edge * 0.3 * 32767.0).clamp(-32767.0, 32767.0) as i16
    }).collect();
    let size = (l.len() * 2) as u32; let mut o = Vec::with_capacity(44 + l.len() * 2); o.extend(b"RIFF"); o.extend((36 + size).to_le_bytes()); o.extend(b"WAVEfmt "); o.extend(16u32.to_le_bytes()); for v in [1u16, 1] { o.extend(v.to_le_bytes()) } o.extend((RATE as u32).to_le_bytes()); o.extend((RATE as u32 * 2).to_le_bytes()); for v in [2u16, 16] { o.extend(v.to_le_bytes()) } o.extend(b"data"); o.extend(size.to_le_bytes()); for v in l { o.extend(v.to_le_bytes()) } o
}
