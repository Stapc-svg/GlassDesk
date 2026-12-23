//! The built-in widgets, and turning a weather forecast into what they show.
use crate::code::Design;
use serde_json::{json, Value};

/// (id, name, design) of every built-in widget. They are small scripts, like everyone else's.
pub fn builtin() -> Vec<(String, String, Design)> {
    include_str!("widgets.js").split("//# ").skip(1).map(|p| {
        let (head, code) = p.split_once('\n').unwrap();
        let h: Vec<&str> = head.trim().split('|').collect();
        (h[0].into(), h[1].into(), Design { name: h[1].into(), author: "GlassDesk".into(), w: h[2].parse().unwrap(), h: h[3].parse().unwrap(), refresh: h[4].parse().unwrap(), uses: if h[5].is_empty() { vec![] } else { vec![h[5].into()] }, code: code.into(), ..Default::default() })
    }).collect()
}
pub fn describe(code: i64) -> &'static str {
    match code { 0 => "Clear", 1 => "Mostly clear", 2 => "Partly cloudy", 3 => "Cloudy", 45 | 48 => "Fog", 51..=57 => "Drizzle", 61 | 63 | 66 => "Rain", 65 | 67 => "Heavy rain", 71 | 73 | 77 => "Snow", 75 => "Heavy snow", 80 | 81 => "Showers", 82 => "Heavy showers", 85 | 86 => "Snow showers", 95.. => "Thunderstorm", _ => "Cloudy" }
}
pub fn forecast_url(lat: f64, lon: f64, f: bool) -> String {
    format!("https://api.open-meteo.com/v1/forecast?latitude={lat:.3}&longitude={lon:.3}&current=temperature_2m,weather_code,is_day&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=5{}", if f { "&temperature_unit=fahrenheit" } else { "" })
}
/// Open-Meteo's answer, the way the weather widget wants it.
pub fn forecast(v: &Value, city: &str, f: bool) -> Option<Value> {
    let (c, h, d) = (&v["current"], &v["hourly"], &v["daily"]);
    let code = c["weather_code"].as_i64()?;
    let now = c["time"].as_str()?;
    let start = h["time"].as_array()?.iter().position(|t| t.as_str().is_some_and(|t| t > now)).unwrap_or(0);
    let hours: Vec<Value> = (start..start + 5).filter_map(|i| Some(json!({ "h": h["time"][i].as_str()?.get(11..13)?.parse::<i64>().ok()?, "temp": h["temperature_2m"][i], "code": h["weather_code"][i], "day": h["is_day"][i] == 1 }))).collect();
    let days: Vec<Value> = (0..5).filter_map(|i| Some(json!({ "name": chrono::NaiveDate::parse_from_str(d["time"][i].as_str()?, "%Y-%m-%d").ok()?.format("%a").to_string(), "code": d["weather_code"][i], "low": d["temperature_2m_min"][i].as_f64()?, "high": d["temperature_2m_max"][i].as_f64()? }))).collect();
    let today = days.first()?.clone();
    Some(json!({ "city": city, "temp": c["temperature_2m"].as_f64()?, "code": code, "day": c["is_day"] != 0, "text": describe(code), "high": today["high"], "low": today["low"], "f": f, "hours": hours, "days": days }))
}
/// Made-up data for pictures and tests.
pub fn sample() -> Value {
    let wave = |a: f64| (0..32).map(|i| 1.0e6 * (2.4 + a * (i as f64 * 0.5).sin() + (i as f64 * 0.23).cos())).collect::<Vec<_>>();
    let days: Vec<Value> = [("Thu", 2, 15, 24), ("Fri", 0, 14, 26), ("Sat", 61, 13, 19), ("Sun", 3, 11, 18), ("Mon", 1, 12, 22)].iter().map(|d| json!({ "name": d.0, "code": d.1, "low": d.2, "high": d.3 })).collect();
    json!({ "seconds": true, "todo": "[ ] Science project slides\n[ ] Return library books\n[x] Pay phone bill\n[ ] Back up photos", "notes": "Weekend trip\n- Pack the tent and the small lamp\n- Ask Noa about the car\n- Buy snacks", "countdown": { "title": "Summer trip", "date": "2026-11-29" }, "city": "Lisbon", "focusMin": 25, "breakMin": 5,
        "drives": [{ "name": "C:", "total": 476u64 << 30, "free": 212u64 << 30 }, { "name": "D:", "total": 1863u64 << 30, "free": 640u64 << 30 }], "net": { "down": 5033164.0, "up": 628736.0, "hd": wave(1.4), "hu": wave(0.3).iter().map(|v| v / 8.0).collect::<Vec<_>>() },
        "forecast": { "city": "Lisbon", "temp": 21.3, "code": 2, "day": true, "text": "Partly cloudy", "high": 24, "low": 15, "f": false, "hours": (10..15).map(|h| json!({ "h": h, "temp": 9 + h, "code": if h < 12 { 1 } else { 2 }, "day": true })).collect::<Vec<_>>(),
            "days": days } })
}
/// A small picture of a widget, with made-up data, for the settings.
pub fn picture(d: &Design, ours: bool, dark: bool, s: f32) -> tiny_skia::Pixmap {
    use crate::{code::*, gfx::Canvas};
    let w = World { cfg: sample(), ..World::sample(dark) };
    let k = (96.0 / d.w).min(56.0 / d.h) * s;
    let mut x = Widget::new(d.clone(), std::rc::Rc::new(NoNet));
    x.ours = ours; x.run(&w, None);
    let mut c = Canvas::new(d.w, d.h, k); x.draw(&mut c, &w); c.px
}
