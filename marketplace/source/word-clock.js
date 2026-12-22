widget({
  name: "Word clock", size: "small", refresh: 5, category: "Time", author: "GlassDesk",
  about: "Tells the time in words, to the nearest five minutes."
})

const rows = ["ITLISASTIME", "ACQUARTERDC", "TWENTYFIVEX", "HALFBTENFTO", "PASTERUNINE", "ONESIXTHREE", "FOURFIVETWO", "EIGHTELEVEN", "SEVENTWELVE", "TENSEOCLOCK"]
const hours = { 1: [5, 0, 3], 2: [6, 8, 3], 3: [5, 6, 5], 4: [6, 0, 4], 5: [6, 4, 4], 6: [5, 3, 3], 7: [8, 0, 5], 8: [7, 0, 5], 9: [4, 7, 4], 10: [9, 0, 3], 11: [7, 5, 6], 12: [8, 5, 6] }
const minutes = { 5: [[2, 6, 4]], 10: [[3, 5, 3]], 15: [[1, 0, 1], [1, 2, 7]], 20: [[2, 0, 6]], 25: [[2, 0, 10]], 30: [[3, 0, 4]] }

function draw() {
  const t = now(); let h = t.getHours(), m = Math.floor(t.getMinutes() / 5) * 5
  const lit = [[0, 0, 2], [0, 3, 2]]
  if (m == 0) lit.push([9, 5, 6])
  else if (m <= 30) lit.push(...minutes[m], [4, 0, 4])
  else { lit.push(...minutes[60 - m], [3, 9, 2]); h++ }
  lit.push(hours[(h + 11) % 12 + 1])

  background(gradient(["#1c1c20", "#0c0c0e"]))
  rows.forEach((row, y) => {
    for (let x = 0; x < 11; x++) {
      const on = lit.some(([r, c, n]) => r == y && x >= c && x < c + n)
      text(row[x], 18 + x * 13.4, 13 + y * 14.5, { size: 11, weight: on ? "bold" : "regular", align: "center", color: on ? "#ffd60a" : alpha("white", 0.2) })
    }
  })
}
