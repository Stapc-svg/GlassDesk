//! Dates and times in words.
use chrono::{DateTime, Datelike, Local, NaiveDate, NaiveDateTime, Timelike};

/// The same letters as in the C# app: "dddd, d MMMM", "HH:mm" …
pub fn format(d: &DateTime<Local>, f: &str) -> String {
    let (c, mut o, mut i): (Vec<char>, String, usize) = (f.chars().collect(), String::new(), 0);
    while i < c.len() {
        let k = c[i];
        if k == '\'' || k == '"' { let e = c[i + 1..].iter().position(|q| *q == k).map_or(c.len(), |p| i + 1 + p); o.extend(&c[i + 1..e]); i = e + 1; continue }
        if k == '\\' && i + 1 < c.len() { o.push(c[i + 1]); i += 2; continue }
        let n = c[i..].iter().take_while(|q| **q == k).count();
        let h = d.hour(); let w = crate::lang::names(); let day = d.weekday().num_days_from_sunday() as usize; let mon = d.month0() as usize;
        let s = match (k, n) {
            ('d', 3) if w.is_some() => w.unwrap().short_days[day].clone(), ('d', 4..) if w.is_some() => w.unwrap().days[day].clone(), ('M', 3) if w.is_some() => w.unwrap().short_months[mon].clone(), ('M', 4..) if w.is_some() => w.unwrap().months[mon].clone(),
            ('d', 1) => d.day().to_string(), ('d', 2) => d.format("%d").to_string(), ('d', 3) => d.format("%a").to_string(), ('d', _) => d.format("%A").to_string(),
            ('M', 1) => d.month().to_string(), ('M', 2) => d.format("%m").to_string(), ('M', 3) => d.format("%b").to_string(), ('M', _) => d.format("%B").to_string(),
            ('y', 1 | 2) => d.format("%y").to_string(), ('y', _) => d.format("%Y").to_string(),
            ('h', 1) => ((h + 11) % 12 + 1).to_string(), ('h', _) => d.format("%I").to_string(), ('H', 1) => h.to_string(), ('H', _) => d.format("%H").to_string(),
            ('m', 1) => d.minute().to_string(), ('m', _) => d.format("%M").to_string(), ('s', 1) => d.second().to_string(), ('s', _) => d.format("%S").to_string(),
            ('t', 1) => (if h < 12 { "A" } else { "P" }).into(), ('t', _) => (if h < 12 { "AM" } else { "PM" }).into(), ('%', _) => String::new(),
            _ => c[i..i + n].iter().collect(),
        };
        o.push_str(&s);
        i += n;
    }
    o
}
/// How long until a day: ("38", "days"), ("Today", ""), ("3", "days ago").
pub fn until(when: &str, now: &DateTime<Local>) -> (String, String) {
    let t = NaiveDateTime::parse_from_str(when.trim(), "%Y-%m-%d %H:%M").ok().or_else(|| NaiveDate::parse_from_str(when.trim().get(..10).unwrap_or(""), "%Y-%m-%d").ok().and_then(|d| d.and_hms_opt(0, 0, 0)));
    let Some(t) = t else { return ("–".into(), String::new()) };
    let n = now.naive_local();
    let (left, days) = ((t - n).num_seconds(), (t.date() - n.date()).num_days());
    let many = |k: i64, s: &str| (k.to_string(), if k == 1 { s.to_string() } else { format!("{s}s") });
    if left <= 0 { if days == 0 { ("Today".into(), String::new()) } else { let (a, u) = many(-days, "day"); (a, u + " ago") } }
    else if left >= 86400 { many(days, "day") } else if left >= 3600 { many(left / 3600, "hour") } else { many((left + 59) / 60, "minute") }
}
