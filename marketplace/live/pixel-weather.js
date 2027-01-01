widget({
  name: "Pixel weather", size: [324, 393], refresh: 60, category: "Weather", author: "GlassDesk",
  about: "Today's weather as a living pixel picture of a lighthouse bay. Pull the sun over the sky or slide along the hours, and click the sky to watch the whole day go by. Click the city to change it, and the temperature for °C or °F. Weather by Open-Meteo.",
  uses: ["weather"], sites: ["geocoding-api.open-meteo.com", "api.open-meteo.com"]
})

// made-up weather for the marketplace picture
const town = { results: [{ latitude: 1, longitude: 1 }] }
const sample = { daily: { sunrise: ["2026-12-22T06:24"], sunset: ["2026-12-22T19:48"] }, hourly: { temperature_2m: [9, 8, 8, 7, 7, 7, 8, 9, 11, 13, 15, 17, 18, 19, 19, 17, 15, 14, 14, 13, 12, 11, 10, 9], weather_code: [0, 0, 0, 0, 45, 45, 0, 0, 0, 1, 2, 2, 2, 1, 0, 0, 61, 61, 2, 0, 0, 0, 0, 0] } }

// pixels, as rows of numbers: every 1 in a number is one dot
const dots = (rows, wide) => rows.map(n => [...Array(wide)].map((_, i) => n >> i & 1 ? "#" : ".").join(""))
const digit = [[508, 1022, 2046, 1806, 1806, 1806, 1806, 1806, 1806, 1806, 1806, 1806, 1806, 1934, 2046, 1020, 504], [112, 120, 124, 124, 124, 112, 112, 112, 112, 112, 112, 112, 112, 112, 1022, 1022, 1020], [508, 1022, 2046, 1806, 1806, 1798, 1920, 960, 480, 224, 240, 120, 60, 28, 2046, 2046, 1022], [508, 1022, 2046, 1806, 1792, 1792, 1920, 2040, 1016, 2032, 1792, 1792, 1798, 1934, 2046, 1020, 504], [448, 480, 480, 496, 496, 504, 504, 508, 476, 1022, 2046, 2046, 448, 448, 448, 448, 192], [1022, 1022, 1022, 14, 14, 254, 510, 1022, 2046, 1792, 1792, 1792, 1798, 1934, 1022, 508, 248], [448, 496, 504, 124, 28, 28, 510, 1022, 2046, 1934, 1806, 1806, 1806, 1934, 2046, 1020, 504], [2046, 2046, 2046, 896, 896, 960, 448, 448, 480, 224, 224, 240, 112, 112, 120, 56, 48], [504, 1020, 2046, 1806, 1806, 1806, 1806, 2046, 1020, 2046, 1806, 1806, 1806, 1806, 2046, 1020, 504], [508, 1022, 2046, 1806, 1806, 1806, 1806, 2046, 2046, 1020, 896, 960, 480, 496, 252, 60, 24]].map(r => dots(r, 11))
const minus = dots([0, 0, 0, 0, 0, 0, 0, 508, 510, 510], 11), degree = dots([14, 31, 27, 31, 14], 5)
const signs = { sun: [56, 254, 254, 511, 511, 511, 254, 254, 56], moon: [28, 14, 7, 7, 7, 271, 510, 254, 124], cloud: [0, 48, 120, 254, 511, 511, 511, 254, 0], rain: [16, 16, 56, 56, 124, 254, 254, 254, 124], storm: [48, 56, 28, 30, 126, 120, 56, 28, 12], snow: [16, 146, 84, 56, 511, 56, 84, 146, 16] }
for (const k in signs) signs[k] = dots(signs[k], 9)

const kinds = c => c <= 1 ? "clear" : c == 2 ? "partly" : c == 3 ? "cloudy" : c <= 48 ? "fog" : c >= 95 ? "storm" : (c >= 71 && c <= 77) || c == 85 || c == 86 ? "snow" : "rain"
const names = { partly: "Some clouds", cloudy: "Clouding over", fog: "Misty", rain: "Rain", storm: "Thunderstorm", snow: "Snow" }
const hourOf = s => Number(s.slice(11, 13)) + Number(s.slice(14, 16)) / 60, fit = (v, a, b) => Math.max(a, Math.min(b, v)), step = (a, b, x) => { const t = fit((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t) }
const clock = h => { const m = Math.floor(h * 60 + 0.5), a = Math.floor(m / 60) % 24, b = String(m % 60).padStart(2, "0"); return clock24() ? a + ":" + b : (a % 12 || 12) + (m % 60 ? ":" + b : "") + (a < 12 ? " am" : " pm") }

// pick: the hour you chose. pulled: where you hold the sun now. movie: when the day started to run
let pick = null, until = 0, pulled = null, movie = null, last = 12
const X = 18, W = 12, FLOOR = 366 // the hours: where they start, how wide one is, and what they stand on

function draw() {
  // your own city, or the one of the Weather widget
  const own = store.get("city", ""), city = own || (weather()?.city ?? ""), find = "https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + encodeURIComponent(city)
  const found = city ? load(find, 86400, town) : null, spot = found?.results?.[0]
  const url = spot ? "https://api.open-meteo.com/v1/forecast?latitude=" + spot.latitude.toFixed(2) + "&longitude=" + spot.longitude.toFixed(2) + "&hourly=temperature_2m,weather_code&daily=sunrise,sunset&timezone=auto&forecast_days=1" : ""
  const data = url ? load(url, 1800, sample) : null, ok = data?.hourly?.temperature_2m?.length >= 24
  let rise = ok ? hourOf(data.daily.sunrise[0]) : 6.4, set = ok ? hourOf(data.daily.sunset[0]) : 19.8
  if (!(set > rise + 1)) { rise = 6; set = 18 }

  // which hour the picture shows. It starts with the time in that city
  const here = now(), ms = here.getTime(), t = data?.utc_offset_seconds == null ? here : new Date(ms + (data.utc_offset_seconds + here.getTimezoneOffset() * 60) * 1000), inside = hover(0, 0, width, height), s = live(movie != null || inside ? 30 : 10)
  if (pick != null && ms > until && pulled == null) pick = null
  if (movie != null && s - movie > 11) movie = null
  const goal = pulled ?? pick ?? t.getHours(), run = movie != null, way = animate("hour", goal, { time: pulled != null ? 300 : 700 + Math.abs(goal - last) * 90 }), at = run ? (goal + (s - movie) / 11 * 24) % 24 : way
  last = goal
  const h = fit(Math.round(at), 0, 23), code = ok ? data.hourly.weather_code[h] : 0, kind = kinds(code)

  // the bay, with the sun or the moon where it is at that hour
  const bay = scene(0, 0, 324, 306, { hour: at, weather: code, sunrise: rise, sunset: set }), ink = bay.colors
  background(ink[0]); rect(0, 304, 324, 89, { color: ink[0] })
  tap(0, 60, 324, 240, () => { movie = run ? null : s; pick = null })
  // take the sun and pull it along its way over the sky
  const choose = (hour, done) => { pulled = done ? null : hour; pick = done ? fit(Math.round(hour), 0, 23) : hour; until = ms + 120000; movie = null }
  drag(bay.x - 27, bay.y - 27, 54, 54, (x, y, done) => choose(fit(bay.hourAt(x, y), 0, 23.4), done))
  const ring = animate("ring", hover(bay.x - 27, bay.y - 27, 54, 54) || pulled != null ? 1 : 0, 200)
  if (ring > .02) circle(bay.x, bay.y, 21 + 4 * ring, { stroke: alpha(ink[3], .6 * ring), line: 1.5 })

  // words
  const near = x => Math.abs(at - x) <= 0.6
  const words = !city ? "Click to choose a city" : found && !spot ? "I can't find this place" : !ok ? loadError(url || find) ?? "Loading…" : kind != "clear" ? names[kind] : near(rise) ? "Sunrise " + clock(rise) : near(set) ? "Sunset " + clock(set) : at > rise && at < set ? "Sunny" : "Clear night"
  const label = (words, x, y, o) => { text(words, x + 1.5, y + 1.5, { ...o, color: ink[0], swap: o.swap + "0" }); text(words, x, y, o) }
  const place = animate("place", hover(8, 8, 180, 56) ? 1 : 0, 180), wide = Math.min(170, Math.max(textWidth(city || "Where are you?", { size: 20 }), textWidth(words, { size: 13.5 }))) + 20
  if (place > .01) rect(8, 8, wide, 56, { radius: 12, color: alpha(ink[0], .3 * place) })
  label(city || "Where are you?", 18, 14, { size: 20, width: 170, color: ink[3], swap: "city" })
  label(words, 18, 40, { size: 13.5, width: 190, color: ink[3], swap: "words" })
  tap(8, 8, 180, 56, () => ask("Which city? Leave it empty for the one in the Weather widget.", own, v => store.set("city", v.trim().slice(0, 60))))

  // the temperature counts along
  const temps = ok ? data.hourly.temperature_2m : []
  if (ok) {
    const F = store.get("fahrenheit", false), f = animate("unit", F ? 1 : 0, 700), a = Math.floor(at) % 24, now0 = temps[a] + (temps[(a + 1) % 24] - temps[a]) * (at % 1)
    const deg = String(Math.round(now0 + (now0 * 0.8 + 32) * f)), x0 = 92 - deg.length * 12
    for (const [d, color] of [[3, ink[0]], [0, ink[3]]]) {
      deg.split("").forEach((c, i) => sprite(c == "-" ? minus : digit[c], (x0 + i * 12) * 3 + d, 18 + d, { color }))
      sprite(degree, 279 + d, 18 + d, { color })
    }
    tap(x0 * 3, 12, (102 - x0) * 3, 60, () => store.set("fahrenheit", !F))
  }

  // the hours. They make room for the sun, wherever it is. Without the weather they grow with the day, so there's always something to pull
  const low = Math.min(...temps), high = Math.max(...temps, low + 1), grown = animate("grown", ok ? 1 : 0, 700)
  for (let i = 0; i < 24; i++) {
    const day = 4 + 10 * Math.sin(fit((i - rise) / (set - rise), 0, 1) * Math.PI), v = ok ? 8 + 32 * (temps[i] - low) / (high - low) : day
    const room = step(.35, 1.9, Math.abs(i - at)), tall = Math.round((day + (v - day) * grown) * room / 1.5) * 1.5 + 3, color = ink[i <= at + .02 ? 2 : 1], x = X + i * W, wet = ok && ["rain", "storm", "snow"].includes(kinds(data.hourly.weather_code[i]))
    if (wet) group({ clip: [x, FLOOR - tall, 9, tall] }, () => sprite([...Array(Math.ceil(tall / 3))].map((_, r) => r % 2 ? "#.#" : ".#."), x, FLOOR - Math.ceil(tall / 3) * 3, { color })); else rect(x, FLOOR - tall, 9, tall, { color })
  }
  drag(0, 306, 324, 87, (x, y, done) => choose(fit((x - X - 4.5) / W, 0, 23), done))
  const mark = X + at * W + 4.5, sign = kind == "clear" || kind == "partly" ? bay.sun ? "sun" : "moon" : kind == "fog" || kind == "cloudy" ? "cloud" : kind
  for (const k in signs) { const v = animate("sign " + k, k == sign ? 1 : 0, 420); if (v > .01) group({ clip: [0, 320, 324, FLOOR - 320] }, () => sprite(signs[k], mark - 13.5, 336 + (1 - v) * 32, { color: ink[3] })) }
  text(h == 12 && !clock24() ? "Noon" : clock(h), fit(mark, 30, 294), 308, { size: 14, align: "center", color: ink[3] })
  ;[0, 6, 12, 18].forEach(i => text(i == 12 && !clock24() ? "Noon" : clock(i), X + i * W, 371, { size: 11, color: ink[2] }))
  if (!ok) return
  const left = animate("credit", at > 12 ? 1 : 0, 400)
  if (left > .02) text("Weather by Open-Meteo", 18, 309, { size: 10, color: alpha(ink[2], left) })
  if (left < .98) text("Weather by Open-Meteo", 306, 309, { size: 10, align: "right", color: alpha(ink[2], 1 - left) })
  if (pick == null) tap(at > 12 ? 18 : 196, 306, 110, 16, () => open("https://open-meteo.com"))
}
