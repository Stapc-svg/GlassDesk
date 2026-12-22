widget({
  name: "Tic-tac-toe", size: "small", refresh: 3600, category: "Fun", author: "GlassDesk",
  about: "A quick game against your PC. You're blue. It plays well, but it can be beaten."
})

const lines = [[0, 1, 2], [3, 4, 5], [6, 7, 8], [0, 3, 6], [1, 4, 7], [2, 5, 8], [0, 4, 8], [2, 4, 6]]
const winner = b => lines.find(([x, y, z]) => b[x] && b[x] == b[y] && b[y] == b[z])
const free = b => b.map((v, i) => v ? -1 : i).filter(i => i >= 0)

function answer(b) {
  for (const who of ["O", "X"]) for (const i of free(b)) { const t = [...b]; t[i] = who; if (winner(t)) return i }
  if (!b[4] && Math.random() < 0.8) return 4
  const left = free(b); return left[Math.floor(Math.random() * left.length)]
}

function draw() {
  let board = store.get("board", Array.from({ length: 9 }, () => ""), ["X", "", "O", "", "X", "", "", "O", ""])
  const won = winner(board), over = won || free(board).length == 0
  const s = 46, x0 = 16, y0 = 16

  for (let i = 0; i < 9; i++) {
    const x = x0 + (i % 3) * s, y = y0 + Math.floor(i / 3) * s, cx = x + s / 2, cy = y + s / 2, lit = won?.includes(i)
    rect(x + 2, y + 2, s - 4, s - 4, { color: lit ? alpha(board[i] == "X" ? "blue" : "red", 0.24) : "track", radius: 10 })
    if (board[i] == "X") { line(cx - 9, cy - 9, cx + 9, cy + 9, { color: "blue", line: 4.5 }); line(cx + 9, cy - 9, cx - 9, cy + 9, { color: "blue", line: 4.5 }) }
    if (board[i] == "O") circle(cx, cy, 10, { stroke: "red", line: 4.5 })
    if (!over && !board[i]) tap(x, y, s, s, () => {
      board[i] = "X"
      if (!winner(board) && free(board).length) board[answer(board)] = "O"
      store.set("board", board)
    })
  }
  if (over) {
    if (!won) rect(x0, y0, s * 3, s * 3, { color: alpha("gray", 0.25), radius: 12 })
    tap(0, 0, width, height, () => store.remove("board"))
  }
}
