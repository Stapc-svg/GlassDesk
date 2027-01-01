//! The built-in widgets, and turning a weather forecast into what they show.
use crate::code::Design;
use serde_json::{json, Value};

/// (id, name, design) of every built-in widget. They are small scripts, like everyone else's.
pub fn builtin() -> Vec<(String, String, Design)> {
    include_str!("widgets.js").split("//# ").skip(1).map(|p| {
        let (head, code) = p.split_once('\n').unwrap();
        let h: Vec<&str> = head.trim().split('|').collect();
        (h[0].into(), h[1].into(), Design { name: h[1].into(), author: "GlassDesk".into(), w: h[2].parse().unwrap(), h: h[3].parse().unwrap(), refresh: h[4].parse().unwrap(), uses: if h[5].is_empty() { vec![] } else { vec![h[5].into()] }, code: code.into(), sites: h.get(6).filter(|s| !s.is_empty()).map(|s| vec![s.to_string()]).unwrap_or_default(), ..Default::default() })
    }).collect()
}
pub fn describe(code: i64) -> &'static str {
    match code { 0 => "Clear", 1 => "Mostly clear", 2 => "Partly cloudy", 3 => "Cloudy", 45 | 48 => "Fog", 51..=57 => "Drizzle", 61 | 63 | 66 => "Rain", 65 | 67 => "Heavy rain", 71 | 73 | 77 => "Snow", 75 => "Heavy snow", 80 | 81 => "Showers", 82 => "Heavy showers", 85 | 86 => "Snow showers", 95.. => "Thunderstorm", _ => "Cloudy" }
}
/// What to look for when you type a city: (name, the country or region it has to be in). The search only knows plain names, so "Paris, France" is looked for as Paris in France.
/// It never makes do with just the first word: "Kiryat Yam" isn't the first Kiryat it finds.
pub fn city_tries(text: &str) -> Vec<(String, String)> {
    let text = text.trim(); let mut l: Vec<(String, String)> = vec![(text.into(), String::new())];
    if let Some((a, b)) = text.split_once(',') { l.push((a.trim().into(), b.trim().into())) } else { let w: Vec<&str> = text.split_whitespace().collect(); for n in (1..w.len()).rev() { l.push((w[..n].join(" "), w[n..].join(" "))) } }
    // Hebrew names are written in more than one way in English
    let mut out: Vec<(String, String)> = vec![]; for (n, r) in l { let low = n.to_lowercase(); let more = ["kiryat ", "kiriat ", "kiryat-", "qiryat-", "kiriat-"].iter().find(|k| low.starts_with(**k)).map(|k| format!("Qiryat {}", &n[k.len()..])); for q in std::iter::once(n.clone()).chain(more).chain(n.contains('-').then(|| n.replace('-', " "))) { if q.chars().count() > 1 && !out.iter().any(|o| o.0 == q && o.1 == r) { out.push((q, r.clone())) } } } out
}
/// The right one of the cities that were found.
pub fn city_pick(found: &Value, place: &str) -> Option<Value> {
    let l = found["results"].as_array()?; if place.is_empty() { return l.first().cloned() } let p = place.to_lowercase();
    l.iter().find(|r| ["country", "country_code", "admin1"].iter().any(|k| r[*k].as_str().is_some_and(|v| { let v = v.to_lowercase(); if *k == "country_code" { v == p } else { v.contains(&p) } }))).cloned()
}
pub fn forecast_url(lat: f64, lon: f64, f: bool) -> String {
    format!("https://api.open-meteo.com/v1/forecast?latitude={lat:.3}&longitude={lon:.3}&current=temperature_2m,weather_code,is_day,apparent_temperature,relative_humidity_2m,wind_speed_10m&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset,precipitation_probability_max&timezone=auto&forecast_days=5{}", if f { "&temperature_unit=fahrenheit&wind_speed_unit=mph" } else { "" })
}
/// Open-Meteo's answer, the way the weather widget wants it.
pub fn forecast(v: &Value, city: &str, f: bool) -> Option<Value> {
    let (c, h, d) = (&v["current"], &v["hourly"], &v["daily"]);
    let code = c["weather_code"].as_i64()?;
    let now = c["time"].as_str()?;
    let start = h["time"].as_array()?.iter().position(|t| t.as_str().is_some_and(|t| t > now)).unwrap_or(0);
    let hours: Vec<Value> = (start..start + 24).filter_map(|i| Some(json!({ "h": h["time"][i].as_str()?.get(11..13)?.parse::<i64>().ok()?, "temp": h["temperature_2m"][i], "code": h["weather_code"][i], "day": h["is_day"][i] == 1 }))).collect();
    let days: Vec<Value> = (0..5).filter_map(|i| Some(json!({ "name": day_name(d["time"][i].as_str()?)?, "code": d["weather_code"][i], "low": d["temperature_2m_min"][i].as_f64()?, "high": d["temperature_2m_max"][i].as_f64()? }))).collect();
    let today = days.first()?.clone();
    Some(json!({ "city": city, "temp": c["temperature_2m"].as_f64()?, "code": code, "day": c["is_day"] != 0, "text": describe(code), "high": today["high"], "low": today["low"], "f": f, "feels": c["apparent_temperature"], "humidity": c["relative_humidity_2m"], "wind": c["wind_speed_10m"], "rain": d["precipitation_probability_max"][0], "rise": d["sunrise"][0].as_str().and_then(|t| t.get(11..16)), "set": d["sunset"][0].as_str().and_then(|t| t.get(11..16)), "hours": hours, "days": days }))
}
/// Another weather service's answer (wttr.in), for when the first one can't be reached.
pub fn spare(v: &Value, city: &str, f: bool) -> Option<Value> {
    let n = |v: &Value| v.as_str().and_then(|t| t.trim().parse::<f64>().ok()); let c = &v["current_condition"][0]; let u = if f { "F" } else { "C" };
    // its own numbers for the weather, in the ones everybody else uses
    let sky = |v: &Value| -> i64 { match n(v).unwrap_or(116.0) as i64 { 113 => 0, 116 => 2, 119 | 122 => 3, 143 | 248 | 260 => 45, 176 | 263 | 266 | 353 => 80, 293 | 296 | 299 | 302 => 61, 305 | 308 | 356 | 359 => 65, 179 | 227 | 323 | 326 | 329 | 332 | 368 => 71, 230 | 335 | 338 | 371 => 75, 200 | 386 | 389 | 392 | 395 => 95, _ => 63 } };
    let hour = c["observation_time"].as_str().and(c["localObsDateTime"].as_str()).and_then(|t| { let h: i64 = t.get(11..13)?.trim().parse().ok()?; Some(if t.contains("PM") { h % 12 + 12 } else if t.contains("AM") { h % 12 } else { h }) }).unwrap_or(12); let light = |h: i64| (6..19).contains(&h);
    let days: Vec<Value> = v["weather"].as_array()?.iter().filter_map(|d| Some(json!({ "name": day_name(d["date"].as_str()?)?, "code": sky(&d["hourly"][4]["weatherCode"]), "low": n(&d[format!("mintemp{u}")])?, "high": n(&d[format!("maxtemp{u}")])? }))).collect();
    let hours: Vec<Value> = v["weather"].as_array()?.iter().enumerate().flat_map(|(i, d)| d["hourly"].as_array().into_iter().flatten().filter_map(move |h| Some((i as i64 * 24 + n(&h["time"])? as i64 / 100, h.clone()))).collect::<Vec<_>>()).filter(|(t, _)| *t > hour).take(12).filter_map(|(t, h)| Some(json!({ "h": t % 24, "temp": n(&h[format!("temp{u}")])?, "code": sky(&h["weatherCode"]), "day": light(t % 24) }))).collect();
    let (today, a) = (days.first()?.clone(), &v["weather"][0]["astronomy"][0]); let clock = |k: &str| a[k].as_str().and_then(|t| { let (h, m) = (t.get(..2)?.parse::<u32>().ok()?, t.get(3..5)?); Some(format!("{:02}:{m}", if t.contains("PM") { h % 12 + 12 } else { h % 12 })) }); let code = sky(&c["weatherCode"]);
    Some(json!({ "city": city, "temp": n(&c[format!("temp_{u}")])?, "code": code, "day": light(hour), "text": describe(code), "high": today["high"], "low": today["low"], "f": f, "feels": n(&c[format!("FeelsLike{u}")]), "humidity": n(&c["humidity"]), "wind": n(&c[if f { "windspeedMiles" } else { "windspeedKmph" }]), "rain": n(&v["weather"][0]["hourly"][4]["chanceofrain"]), "rise": clock("sunrise"), "set": clock("sunset"), "hours": hours, "days": days }))
}
/// The size a widget has for "small", "medium" or "large". Only these three have a drawing of their own for each.
pub fn size(id: &str, kind: &str) -> Option<(f32, f32)> {
    Some(match (id, kind) { ("clock" | "calendar" | "weather", "small") => (170.0, 170.0), ("clock", "medium") => (320.0, 150.0), ("clock", "large") => (330.0, 360.0), ("calendar" | "weather", "medium") => (360.0, 170.0), ("calendar", "large") => (320.0, 356.0), ("weather", "large") => (320.0, 322.0), _ => return None })
}
/// Made-up data for pictures and tests.
pub fn sample() -> Value {
    let wave = |a: f64| (0..32).map(|i| 1.0e6 * (2.4 + a * (i as f64 * 0.5).sin() + (i as f64 * 0.23).cos())).collect::<Vec<_>>();
    let days: Vec<Value> = [("Thu", 2, 15, 24), ("Fri", 0, 14, 26), ("Sat", 61, 13, 19), ("Sun", 3, 11, 18), ("Mon", 1, 12, 22)].iter().map(|d| json!({ "name": d.0, "code": d.1, "low": d.2, "high": d.3 })).collect();
    json!({ "week": "Week {0}", "first": 0, "github": "octocat", "clips": ["Pick up the cake at 5", "https://example.com/recipe", "#7C9CFF"], "sys": { "wifi": true, "bt": false, "dark": true, "mute": false, "vol": 0.55, "bright": 0.7 }, "gpu": { "name": "Graphics card", "load": 0.62, "used": 5u64 << 30, "total": 8u64 << 30, "temp": 58.0 }, "events": [{ "day": "2026-10-22", "time": "16:30", "title": "Piano lesson" }], "seconds": true, "todo": "[ ] Science project slides\n[ ] Return library books\n[x] Pay phone bill\n[ ] Back up photos", "notes": "Weekend trip\n- Pack the tent and the small lamp\n- Ask Noa about the car\n- Buy snacks", "countdown": { "title": "Summer trip", "date": "2026-11-29" }, "city": "Lisbon", "focusMin": 25, "breakMin": 5,
        "drives": [{ "name": "C:", "total": 476u64 << 30, "free": 212u64 << 30 }, { "name": "D:", "total": 1863u64 << 30, "free": 640u64 << 30 }], "net": { "down": 5033164.0, "up": 628736.0, "hd": wave(1.4), "hu": wave(0.3).iter().map(|v| v / 8.0).collect::<Vec<_>>() },
        "forecast": { "city": "Lisbon", "temp": 21.3, "code": 2, "day": true, "text": "Partly cloudy", "high": 24, "low": 15, "f": false, "feels": 20, "humidity": 58, "wind": 11, "rain": 12, "rise": "06:42", "set": "18:51", "hours": (10..34).map(|h| { let q = h % 24; json!({ "h": q, "temp": if h < 16 { 9 + h } else { (24 - (h - 15)).max(14) }, "code": if h < 12 { 1 } else if h < 17 { 2 } else if h < 19 { 61 } else { 0 }, "day": (7..19).contains(&q) }) }).collect::<Vec<_>>(),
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

// ---------- online calendars ----------
#[derive(Clone, Debug, PartialEq)]
pub struct Event { pub at: chrono::NaiveDateTime, pub all_day: bool, pub title: String }
/// Reads a calendar (.ics) from Google, Outlook or iCloud: what happens from today on, for a year. Repeating events are worked out.
pub fn events(ics: &str, today: chrono::NaiveDate) -> Option<Vec<Event>> {
    use chrono::{Datelike, Duration, Months, NaiveDate, NaiveDateTime, TimeZone};
    if !ics.to_uppercase().contains("BEGIN:VCALENDAR") { return None }
    let text = ics.replace("\r\n", "\n").replace("\n ", "").replace("\n\t", "");
    let time = |k: &str, v: &str| -> Option<(NaiveDateTime, bool)> {
        let v = v.trim(); if v.len() == 8 { return Some((NaiveDate::parse_from_str(v, "%Y%m%d").ok()?.and_hms_opt(0, 0, 0)?, true)) }
        let t = NaiveDateTime::parse_from_str(v.trim_end_matches('Z'), "%Y%m%dT%H%M%S").ok()?;
        if v.ends_with('Z') { return Some((chrono::Utc.from_utc_datetime(&t).with_timezone(&chrono::Local).naive_local(), false)) }
        if let Some(z) = k.split("TZID=").nth(1).map(|z| z.split(';').next().unwrap_or("").trim_matches('"')).and_then(|z| z.parse::<chrono_tz::Tz>().ok()) { if let Some(l) = z.from_local_datetime(&t).earliest() { return Some((l.with_timezone(&chrono::Local).naive_local(), false)) } }
        Some((t, false))
    };
    let end = today + Duration::days(370); let mut out: Vec<Event> = vec![];
    for b in text.split("BEGIN:VEVENT").skip(1) {
        let (mut start, mut title, mut rule, mut skip) = (None, String::new(), String::new(), vec![]);
        for l in b.split("END:VEVENT").next().unwrap_or("").split("BEGIN:VALARM").next().unwrap_or("").lines() {
            let Some((k, v)) = l.split_once(':') else { continue };
            match k.split(';').next().unwrap_or("") { "DTSTART" => start = time(k, v), "SUMMARY" => title = v.replace("\\,", ",").replace("\\;", ";").replace("\\n", " ").replace("\\\\", "\\").trim().to_string(), "RRULE" => rule = v.to_string(), "EXDATE" => skip.extend(v.split(',').filter_map(|x| time(k, x)).map(|x| x.0)), _ => {} }
        }
        let Some((at, all_day)) = start else { continue };
        let mut push = |t: NaiveDateTime| if t.date() >= today && t.date() <= end && !skip.contains(&t) { out.push(Event { at: t, all_day, title: title.clone() }) };
        if rule.is_empty() { push(at); continue }
        let get = |k: &str| rule.split(';').find_map(|p| p.split_once('=').filter(|x| x.0 == k).map(|x| x.1.to_string()));
        let every = get("INTERVAL").and_then(|v| v.parse::<u32>().ok()).unwrap_or(1).max(1); let most = get("COUNT").and_then(|v| v.parse::<u32>().ok()).unwrap_or(u32::MAX);
        let last = get("UNTIL").and_then(|v| time("", &v)).map_or(end, |t| t.0.date().min(end)); let days: Vec<u32> = get("BYDAY").map(|v| v.split(',').filter_map(|d| ["MO", "TU", "WE", "TH", "FR", "SA", "SU"].iter().position(|x| d.ends_with(x)).map(|n| n as u32)).collect()).unwrap_or_default();
        let (mut n, mut step) = (0u32, 0u32);
        // at most 20 years of days, whatever the file says
        while step < 7400 && n < most {
            let t = match get("FREQ").as_deref() { Some("DAILY") => at + Duration::days((step * every) as i64), Some("WEEKLY") => { let t = at + Duration::days(step as i64); let monday = |d: NaiveDate| d - Duration::days(d.weekday().num_days_from_monday() as i64); let week = (monday(t.date()) - monday(at.date())).num_days() / 7; step += 1; if t.date() > last { break } let on = if days.is_empty() { t.weekday() == at.weekday() } else { days.contains(&t.weekday().num_days_from_monday()) }; if week as u32 % every != 0 || !on { continue } n += 1; push(t); continue }
                Some("MONTHLY") => match at.checked_add_months(Months::new(step * every)) { Some(t) => t, None => break }, Some("YEARLY") => match at.checked_add_months(Months::new(step * every * 12)) { Some(t) => t, None => break }, _ => { push(at); break } };
            if t.date() > last { break } n += 1; step += 1; push(t)
        }
    }
    out.sort_by(|a, b| a.at.cmp(&b.at)); out.truncate(400); Some(out)
}

fn day_name(d: &str) -> Option<String> { let t = chrono::NaiveDate::parse_from_str(d, "%Y-%m-%d").ok()?; Some(crate::lang::names().map_or_else(|| t.format("%a").to_string(), |n| n.short_days[chrono::Datelike::weekday(&t).num_days_from_sunday() as usize].clone())) }
