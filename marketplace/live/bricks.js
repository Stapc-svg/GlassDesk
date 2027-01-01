widget({
  name: "Bricks", size: [320, 340], refresh: 3600, category: "Fun", author: "GlassDesk",
  about: "The old game with the ball and the wall. Move your mouse to move the bar, and don't let the ball fall. Every wall is a little faster, and it keeps your best score."
})

const colors = ["#ff375f", "#ff9f0a", "#ffd60a", "#30d158", "#40c8e0", "#5e5ce6"], COLS = 8, BW = 35, BH = 14
let bricks = [], ball = null, bar = 160, level = 1, points = 0, lives = 3, state = "start", bits = [], trail = []

const wall = () => { bricks = []; for (let r = 0; r < 6; r++) for (let c = 0; c < COLS; c++) bricks.push({ x: 20 + c * BW, y: 56 + r * 18, c: colors[r], r }) }
const serve = () => { ball = { x: bar, y: 292, vx: random([-1, 1]) * 90, vy: -190 - level * 22, wait: 0.6 }; trail = [] }
function start() { level = 1; points = 0; lives = 3; state = "play"; wall(); serve() }

function step(dt) {
  if (ball.wait > 0) { ball.wait -= dt; ball.x = bar; return }
  ball.x += ball.vx * dt; ball.y += ball.vy * dt
  if (ball.x < 13) { ball.x = 13; ball.vx = Math.abs(ball.vx) } if (ball.x > 307) { ball.x = 307; ball.vx = -Math.abs(ball.vx) } if (ball.y < 45) { ball.y = 45; ball.vy = Math.abs(ball.vy) }
  // the bar: where the ball hits it decides where it goes
  if (ball.vy > 0 && ball.y > 296 && ball.y < 308 && Math.abs(ball.x - bar) < 36) { const speed = Math.hypot(ball.vx, ball.vy) * 1.01, a = (ball.x - bar) / 36 * 1.05; ball.vx = Math.sin(a) * speed; ball.vy = -Math.cos(a) * speed }
  const hit = bricks.find(b => ball.x > b.x - 5 && ball.x < b.x + BW + 2 && ball.y > b.y - 5 && ball.y < b.y + BH + 5)
  if (hit) {
    bricks = bricks.filter(b => b !== hit); points += (6 - hit.r) * 10; if (ball.x < hit.x || ball.x > hit.x + BW - 3) ball.vx = -ball.vx; else ball.vy = -ball.vy
    for (let i = 0; i < 7; i++) bits.push({ x: hit.x + Math.random() * BW, y: hit.y + 6, vx: (Math.random() - 0.5) * 120, vy: -Math.random() * 80, c: hit.c, age: 0 })
    if (!bricks.length) { level++; wall(); serve(); confetti(160, 120) }
  }
  if (ball.y > 350) { if (--lives > 0) serve(); else { state = "over"; store.set("best", Math.max(points, store.get("best", 0))) } }
}

function draw() {
  background(gradient(["#1d1b3a", "#0c0b1c"])); const m = mouse(); if (m) bar = clamp(m.x, 44, 276); const at = animate("bar", bar, 45)
  text(String(points), 20, 14, { size: 18, weight: "bold", color: "white", swap: "points" }); text("Best " + Math.max(points, store.get("best", 0)), width / 2, 17, { size: 12.5, align: "center", color: alpha("white", 0.55) })
  for (let i = 0; i < 3; i++) icon("heart", width - 34 - i * 20, 17, 14, { color: i < lives ? "#ff375f" : alpha("white", 0.18) })
  if (state === "start" && !bricks.length) wall()
  // the game stops when your mouse is somewhere else, so you don't lose while you work
  const on = state === "play" && m; if (on) { live(60); every(8, () => { if (state === "play") step(0.008) }) }
  for (const b of bricks) { rect(b.x + 1, b.y, BW - 3, BH, { radius: 4, color: b.c }); rect(b.x + 3, b.y + 1.5, BW - 7, 3, { radius: 1.5, color: alpha("white", 0.28) }) }
  if (bits.length) { live(60); for (const q of bits) { q.age += 0.02; q.x += q.vx * 0.017; q.y += q.vy * 0.017; q.vy += 5; rect(q.x, q.y, 4, 4, { radius: 1, color: alpha(q.c, Math.max(0, 1 - q.age * 1.3)) }) } bits = bits.filter(q => q.age < 0.75) }
  rect(at - 32, 300, 64, 9, { radius: 4.5, color: gradient(["#ffffff", "#b9b6ff"]) })
  if (state === "play" && ball) { trail.push([ball.x, ball.y]); trail = trail.slice(-9); trail.forEach(([x, y], i) => circle(x, y, i * 0.55, { color: alpha("#b9b6ff", i * 0.05) })); circle(ball.x, ball.y, 5.5, { color: "white" }) }
  if (state === "play" && !m) { rect(90, 196, 140, 34, { radius: 17, color: alpha("black", 0.55) }); text("Paused", width / 2, 203, { size: 14, weight: "semibold", align: "center", color: "white" }) }
  if (state !== "play") { text(state === "over" ? "Game over" : "Bricks", width / 2, 184, { size: 27, weight: "bold", align: "center", color: "white" }); text(state === "over" ? points + " points" : "Move your mouse to move the bar", width / 2, 218, { size: 13, align: "center", color: alpha("white", 0.65) }); button("Play", width / 2 - 52, 246, 104, 38, start, { style: "filled", size: 15, color: "#5e5ce6" }) }
}
