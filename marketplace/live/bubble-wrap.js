widget({
  name: "Bubble wrap", size: [300, 316], refresh: 3600, category: "Fun", author: "GlassDesk",
  about: "Pop, pop, pop. Click the bubbles or pull your mouse over them. When all of them are gone, a new sheet comes in.",
  settings: { color: "blue", sound: true }
})

const N = 7, S = 36, X0 = 42, Y0 = 74
let popped = {}, sheet = 0, count = store.get("count", 0)

function pop(key) {
  if (popped[key]) return; popped[key] = true; count++
  if (settings().sound) sound(500 + random(0, 500), 45)
  if (Object.keys(popped).length < N * N) return
  store.set("count", count); after(650, () => { popped = {}; sheet++ })
}

function draw() {
  const { color } = settings(), way = animate("sheet", sheet, { time: 1100, style: "linear" }) - sheet + 1
  background(gradient([mix(color, "white", 0.72), mix(color, "white", 0.4)], 115))
  const ink = mix(color, "black", 0.55); text("Bubble wrap", 22, 16, { size: 16, weight: "bold", color: ink }); text(format(count) + " popped", width - 22, 18, { size: 13, align: "right", color: alpha(ink, 0.75), swap: "count" })

  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const key = i + "," + j, x = X0 + i * S, y = Y0 + j * S, grow = clamp(way * 2.6 - (i + j) * 0.13)
    const flat = animate(key, popped[key] ? 1 : 0, { time: popped[key] ? 160 : 60, style: "smooth" }), r = 16 * (0.6 + 0.4 * grow) * (1 - flat * 0.06), hot = !popped[key] && hover(x - 17, y - 17, 34, 34)
    // full: round and shiny. Popped: flat, with a small fold in it
    circle(x + 1, y + 2.5 * (1 - flat), r, { color: alpha(ink, 0.2 * (1 - flat)) })
    circle(x, y, r, { color: mix(gradientStep(color, hot), mix(color, "white", 0.45), flat), stroke: alpha("white", 0.5 + flat * 0.2), line: 1 })
    if (flat < 0.98) { circle(x - 5, y - 6, 4.4 * (1 - flat), { color: alpha("white", 0.85 * (1 - flat)) }); circle(x + 6, y + 7, 2 * (1 - flat), { color: alpha("white", 0.45 * (1 - flat)) }) }
    if (flat > 0.02) { const a = noise(i, j) * 6.28; shape([[x - Math.cos(a) * 8, y - Math.sin(a) * 8], [x + Math.sin(a) * 3, y - Math.cos(a) * 3], [x + Math.cos(a) * 8, y + Math.sin(a) * 8]], { color: alpha(ink, 0.3 * flat), line: 1.6, smooth: true }) }
  }
  drag(X0 - 18, Y0 - 18, N * S, N * S, (x, y) => { const i = Math.round((x - X0) / S), j = Math.round((y - Y0) / S); if (i >= 0 && j >= 0 && i < N && j < N && Math.hypot(x - X0 - i * S, y - Y0 - j * S) < 17) pop(i + "," + j) })
}
const gradientStep = (color, hot) => mix(color, "white", hot ? 0.42 : 0.3)
