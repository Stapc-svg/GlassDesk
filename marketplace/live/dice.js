widget({
  name: "Dice", size: "small", refresh: 3600, category: "Fun", author: "GlassDesk",
  about: "Dice for board games. Click and they roll. Choose how many there are, from one to five, in the settings.",
  settings: { dice: { name: "How many dice", start: 2, min: 1, max: 5, step: 1 }, sound: true }
})

const spots = { 1: [[0, 0]], 2: [[-1, -1], [1, 1]], 3: [[-1, -1], [0, 0], [1, 1]], 4: [[-1, -1], [1, -1], [-1, 1], [1, 1]], 5: [[-1, -1], [1, -1], [0, 0], [-1, 1], [1, 1]], 6: [[-1, -1], [1, -1], [-1, 0], [1, 0], [-1, 1], [1, 1]] }
const colors = [["#ff6a5b", "#e5263d"], ["#5aa9ff", "#1a62e8"], ["#4fd98a", "#159a55"], ["#ffc247", "#f08a1c"], ["#b58bff", "#7a45e0"]]
const places = { 1: [[85, 64]], 2: [[49, 64], [121, 64]], 3: [[49, 40], [121, 40], [85, 88]], 4: [[52, 38], [118, 38], [52, 92], [118, 92]], 5: [[38, 36], [132, 36], [85, 65], [38, 94], [132, 94]] }
let rolls = 0

function draw() {
  const { dice, sound: loud } = settings(), kept = store.get("dice", [5, 3]), faces = [...Array(dice)].map((_, i) => kept[i] ?? 1 + i % 6), size = [0, 84, 62, 50, 46, 42][dice]
  // from 0, when they leave your hand, to 1, when they lie still
  const way = animate("roll", rolls, { time: 950, style: "linear" }) - rolls + 1, moving = way < 0.995
  places[dice].forEach(([x, y], i) => {
    const left = Math.max(0, 1 - way * (1 + i * 0.06)), jump = Math.abs(Math.sin(way * Math.PI * 2.5 + i)) * left * 30, face = moving && left > 0.12 ? 1 + Math.floor(noise(Math.floor(way * 13) + rolls * 31, i) * 6) : faces[i], h = size / 2
    rect(x - h + 1, y - h + 4, size, size, { color: alpha("black", 0.22 - jump * 0.004), radius: size * 0.26 })
    group({ x: x + Math.sin(way * 9 + i * 2) * left * 16, y: y - jump, rotate: left * left * 560 * (i % 2 ? -1 : 1) }, () => { rect(-h, -h, size, size, { color: gradient(colors[i]), radius: size * 0.26 }); for (const [a, b] of spots[face]) circle(a * size * 0.26, b * size * 0.26, size * 0.087, { color: "white" }) })
  })
  const sum = faces.reduce((a, b) => a + b, 0), same = dice > 1 && faces.every(f => f === faces[0]); text(moving ? "…" : sum, width / 2, dice > 2 ? 116 : 100, { size: dice > 2 ? 24 : 30, weight: "bold", align: "center", swap: "sum" })
  text(moving ? "Rolling" : same ? dice === 2 ? "Double!" : "All the same!" : "Click to roll", width / 2, 144, { size: 12, color: same && !moving ? "orange" : "secondary", align: "center", swap: "words" })
  tap(0, 0, width, height, () => { if (moving) return; const l = [...Array(dice)].map(() => random(1, 6)); store.set("dice", l); rolls++; if (loud) sound("whoosh"); if (dice > 1 && l.every(f => f === l[0])) after(950, () => confetti()) })
}
