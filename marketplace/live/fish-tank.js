widget({
  name: "Fish tank", size: [360, 230], refresh: 60, category: "Fun", author: "GlassDesk",
  about: "Your own little sea. The fish come to look at your mouse, and a click drops food for them. Choose how many fish there are and the color of the water in its settings.",
  settings: { fish: { start: 7, min: 1, max: 16, step: 1 }, water: { name: "Color of the water", kind: "color", start: "#1c7fc4" }, bubbles: true }
})

const colors = [["#ff8a3d", "#ffd2a8"], ["#ffd23f", "#fff2b8"], ["#ff5d73", "#ffc2cb"], ["#8f7bff", "#d7ceff"], ["#4fe0c0", "#d2fff4"], ["#ff9ee0", "#ffe2f6"]]
const floor = 206
let fish = [], food = [], hearts = [], last = 0

// a new fish looks a little different from all the others
const born = n => ({ n, x: 40 + noise(n, 1) * 280, y: 40 + noise(n, 2) * 130, vx: noise(n, 3) < 0.5 ? -20 : 20, vy: 0, size: 15 + noise(n, 4) * 13, pace: 0.75 + noise(n, 5) * 0.6, color: colors[n % colors.length], side: 1 })

function step(dt, t, at) {
  for (const f of food) { f.y = Math.min(floor - 3, f.y + 22 * dt); f.x += Math.sin(t * 2 + f.n) * 7 * dt; f.age += dt }
  food = food.filter(f => f.age < 14 && !f.eaten)
  for (const f of fish) {
    // where it wants to go: to food, to your mouse, or just somewhere
    let goal = null, best = 1e9
    for (const q of food) { const d = Math.hypot(q.x - f.x, q.y - f.y); if (d < best) { best = d; goal = q } }
    if (goal && best < f.size * 0.7 && !goal.eaten) { goal.eaten = true; f.size = Math.min(34, f.size + 0.6); hearts.push({ x: f.x, y: f.y - 8, t }); goal = null }
    const free = { x: 180 + (noise(f.n * 9 + t * 0.09, 3) * 2 - 1) * 190, y: 105 + (noise(f.n * 5 + t * 0.12, 8) * 2 - 1) * 95 }
    const near = at && Math.hypot(at.x - f.x, at.y - f.y)
    const to = goal ?? (at && near > 34 && f.n % 3 != 1 ? at : free), hurry = goal ? 3 : at && to === at ? 1.5 : 1
    const dx = to.x - f.x, dy = to.y - f.y, d = Math.hypot(dx, dy) || 1, speed = 36 * f.pace * hurry
    f.vx += (dx / d * speed - f.vx) * Math.min(1, dt * 1.6); f.vy += (dy / d * speed * 0.7 - f.vy) * Math.min(1, dt * 1.6)
    // not all in the same place
    for (const o of fish) if (o !== f) { const a = f.x - o.x, b = f.y - o.y, q = a * a + b * b; if (q < 900 && q > 0.01) { f.vx += a / q * 260 * dt * 4; f.vy += b / q * 260 * dt * 4 } }
    f.x = clamp(f.x + f.vx * dt, 14, 346); f.y = clamp(f.y + f.vy * dt, 22, floor - 14)
    f.side += (Math.sign(f.vx || 1) - f.side) * Math.min(1, dt * 7)
  }
}

function drawFish(f, t) {
  const s = f.size, k = Math.abs(f.side) < 0.18 ? 0.18 * (Math.sign(f.side) || 1) : f.side, wag = Math.sin(t * (5 + Math.hypot(f.vx, f.vy) * 0.12) + f.n) * 0.28, [dark, light] = f.color
  const p = (x, y) => [x * s * k, y * s]
  group({ x: f.x, y: f.y, rotate: clamp(f.vy / 60, -0.5, 0.5) * 26 * Math.sign(k) }, () => {
    shape([p(-0.62, 0), p(-1.22, -0.44 + wag), p(-1.02, wag * 0.7), p(-1.22, 0.44 + wag)], { fill: dark, closed: true, smooth: true })
    shape([p(0.1, -0.42), p(-0.28, -0.78), p(-0.48, -0.32)], { fill: dark, closed: true, smooth: true })
    shape([p(0.86, 0.04), p(0.42, -0.4), p(-0.2, -0.45), p(-0.78, 0), p(-0.2, 0.45), p(0.42, 0.42)], { fill: gradient([dark, light]), closed: true, smooth: true })
    shape([p(0.02, 0.1), p(-0.3, 0.36 + wag * 0.4), p(-0.26, 0.02)], { fill: alpha(dark, 0.85), closed: true, smooth: true })
    circle(0.5 * s * k, -0.1 * s, s * 0.13, { color: "white" }); circle(0.54 * s * k, -0.1 * s, s * 0.07, { color: "#1b1b22" })
  })
}

function draw() {
  const o = settings(), t = live(30), m = mouse(), sea = o.water
  while (fish.length < o.fish) fish.push(born(fish.length)); fish.length = o.fish
  const dt = Math.min(0.08, t - (last || t)); last = t; step(dt, t, m && m.y < floor ? m : null)

  background(gradient([mix(sea, "white", 0.28), sea, mix(sea, "#04122b", 0.62)], 90))
  // light from above
  for (let i = 0; i < 4; i++) { const x = 40 + i * 92 + Math.sin(t * 0.3 + i) * 14; shape([[x, -4], [x + 34, -4], [x + 6 + i * 6, floor], [x - 46 + i * 6, floor]], { fill: gradient([alpha("white", 0.13), alpha("white", 0)]), closed: true }) }
  // sand, stones and plants that move with the water
  shape([[-5, floor + 2], [70, floor - 5], [170, floor + 3], [270, floor - 6], [365, floor + 2], [365, 240], [-5, 240]], { fill: gradient(["#e9cf97", "#bd9a5c"]), closed: true })
  for (const [x, r, c] of [[262, 15, "#8a93a3"], [284, 10, "#a3abba"], [92, 9, "#98a1b1"]]) circle(x, floor + 2, r, { color: gradient([c, mix(c, "black", 0.35)]) })
  for (const [x, h, c] of [[30, 84, "#2fae66"], [44, 58, "#54c97f"], [312, 98, "#24935a"], [328, 66, "#4cc07a"], [150, 42, "#3cb56f"]]) {
    const l = []; for (let i = 0; i <= 6; i++) l.push([x + Math.sin(t * 0.9 + x + i * 0.55) * i * 1.7, floor + 6 - h * i / 6]); shape(l, { color: c, line: 7, smooth: true }); shape(l, { color: alpha("white", 0.18), line: 2, smooth: true })
  }
  if (o.bubbles) for (let i = 0; i < 9; i++) { const q = (noise(i, 1) + t * (0.05 + noise(i, 2) * 0.06)) % 1, x = 284 + Math.sin(t * 1.4 + i * 2) * 5 + (i % 3 - 1) * 9; circle(x, floor - 14 - q * floor, 1.5 + noise(i, 3) * 3, { color: alpha("white", 0.16), stroke: alpha("white", 0.55 * (1 - q * 0.6)), line: 1 }) }

  for (const f of food) circle(f.x, f.y, 2.4, { color: "#c9713d" })
  for (const f of [...fish].sort((a, b) => a.size - b.size)) drawFish(f, t)
  hearts = hearts.filter(h => t - h.t < 1.2); for (const h of hearts) { const q = (t - h.t) / 1.2; icon("heart", h.x - 6, h.y - 6 - q * 22, 12, { color: alpha("#ff4d6d", 1 - q) }) }

  tap(0, 0, width, floor, () => { const m = mouse(); if (!m) return; for (let i = 0; i < 4; i++) food.push({ n: random(1, 99), x: m.x + random(-12, 12), y: Math.max(8, m.y - 6 + random(-6, 6)), age: 0 }); sound("pop"); store.set("fed", store.get("fed", 0) + 1) })
}
