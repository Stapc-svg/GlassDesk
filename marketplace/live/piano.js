widget({
  name: "Piano", size: [420, 190], refresh: 3600, category: "Fun", author: "GlassDesk",
  about: "A real little piano. Click the keys or pull your mouse over them. Choose a song and the piano shows you which key comes next.",
  settings: { names: { name: "Names on the keys", start: true }, color: "blue" }
})

// from C4 to E5: the white keys, and the black ones between them
const white = ["C4", "D4", "E4", "F4", "G4", "A4", "B4", "C5", "D5", "E5"], black = { 0: "C#4", 1: "D#4", 3: "F#4", 4: "G#4", 5: "A#4", 7: "C#5", 8: "D#5" }
const steps = { C: -9, "C#": -8, D: -7, "D#": -6, E: -5, F: -4, "F#": -3, G: -2, "G#": -1, A: 0, "A#": 1, B: 2 }
const tone = n => 440 * 2 ** (steps[n.slice(0, -1)] / 12 + Number(n.slice(-1)) - 4)
// old songs that everybody knows
const songs = {
  "Twinkle twinkle": "C4 C4 G4 G4 A4 A4 G4 F4 F4 E4 E4 D4 D4 C4 G4 G4 F4 F4 E4 E4 D4 G4 G4 F4 F4 E4 E4 D4 C4 C4 G4 G4 A4 A4 G4 F4 F4 E4 E4 D4 D4 C4",
  "Ode to joy": "E4 E4 F4 G4 G4 F4 E4 D4 C4 C4 D4 E4 E4 D4 D4 E4 E4 F4 G4 G4 F4 E4 D4 C4 C4 D4 E4 D4 C4 C4",
  "Brother John": "C4 D4 E4 C4 C4 D4 E4 C4 E4 F4 G4 E4 F4 G4 G4 A4 G4 F4 E4 C4 G4 A4 G4 F4 E4 C4 C4 G4 C4 C4 G4 C4"
}
const X = 10, Y = 52, W = 40, H = 128, BH = 78, BW = 25
let song = null, place = 0, held = null, played = {}

function play(n) {
  held = n; played[n] = live(); sound(tone(n), 650)
  if (!song) return; const l = songs[song].split(" "); if (n !== l[place]) return
  if (++place >= l.length) { place = 0; song = null; confetti(width / 2, 60) }
}
const keyAt = (x, y) => { const i = Math.floor((x - X) / W); if (y < Y || y > Y + H) return null; if (y < Y + BH) for (const k in black) { const b = X + (Number(k) + 1) * W - BW / 2; if (x >= b && x <= b + BW) return black[k] } return white[i] ?? null }

function draw() {
  const { names, color } = settings(), next = song ? songs[song].split(" ")[place] : null
  background(gradient(["#2c2c33", "#17171b"]))
  text("Piano", 16, 14, { size: 17, weight: "bold", color: "white" })
  if (song) { const n = songs[song].split(" ").length; bar(84, 23, 150, animate("way", place / n), { height: 5, color, track: "#ffffff22" }) }
  button(song ?? "Learn a song", width - 166, 12, 150, 28, () => choose([...Object.keys(songs), "Just play"], song ?? "Just play", v => { song = songs[v] ? v : null; place = 0 }), { icon: "music", size: 12.5, color: "white" })

  const down = n => animate("key" + n, held === n ? 1 : 0, held === n ? 50 : 260), glow = n => animate("next" + n, next === n ? 1 : 0, 250)
  white.forEach((n, i) => {
    const x = X + i * W, d = down(n), g = glow(n); rect(x + 1, Y, W - 2, H, { radius: 7, color: "#8d8d96" }); rect(x + 1, Y, W - 2, H - 5 + d * 3, { radius: 7, color: gradient([mix("#ffffff", color, d * 0.55), mix("#ececf0", color, Math.max(d * 0.75, g * 0.6))]) })
    if (g > 0.02) circle(x + W / 2, Y + H - 44, 6 * g, { color }); if (names) text(n[0], x + W / 2, Y + H - 28 + d * 3, { size: 12, weight: "semibold", align: "center", color: mix("#8a8a92", "#ffffff", d) })
  })
  for (const k in black) { const n = black[k], x = X + (Number(k) + 1) * W - BW / 2, d = down(n); rect(x, Y - 1, BW, BH, { radius: 5, color: "#050507" }); rect(x + 2, Y - 1, BW - 4, BH - 7 + d * 4, { radius: 4, color: gradient([mix("#3c3c44", color, d * 0.6), mix("#19191d", color, d * 0.8)]) }) }

  // pulling the mouse over the keys plays them all
  drag(X, Y, W * white.length, H, (x, y, done) => { const n = done ? null : keyAt(x, y); if (n && n !== held) play(n); else held = n })
}
