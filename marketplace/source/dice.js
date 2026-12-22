widget({
  name: "Dice", size: "small", refresh: 3600, category: "Fun", author: "GlassDesk",
  about: "Two dice for board games. Click to roll."
})

const spots = { 1: [[0, 0]], 2: [[-1, -1], [1, 1]], 3: [[-1, -1], [0, 0], [1, 1]], 4: [[-1, -1], [1, -1], [-1, 1], [1, 1]], 5: [[-1, -1], [1, -1], [0, 0], [-1, 1], [1, 1]], 6: [[-1, -1], [1, -1], [-1, 0], [1, 0], [-1, 1], [1, 1]] }

function die(n, x, y, color) {
  rect(x + 1, y + 3, 62, 62, { color: alpha("black", 0.22), radius: 16 })
  rect(x, y, 62, 62, { color, radius: 16 })
  spots[n].forEach(([dx, dy]) => circle(x + 31 + dx * 16, y + 31 + dy * 16, 5.4, { color: "white" }))
}

function draw() {
  const [a, b] = store.get("dice", [5, 3])
  die(a, 18, 26, gradient(["#ff6a5b", "#e5263d"]))
  die(b, 90, 26, gradient(["#5aa9ff", "#1a62e8"]))
  text(a + b, width / 2, 100, { size: 30, weight: "bold", align: "center" })
  text(a == b ? "Double!" : "Click to roll", width / 2, 138, { size: 12, color: a == b ? "orange" : "secondary", align: "center" })
  tap(0, 0, width, height, () => store.set("dice", [1 + Math.floor(Math.random() * 6), 1 + Math.floor(Math.random() * 6)]))
}
