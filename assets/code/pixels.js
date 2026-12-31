// Pixel art: every letter is one dot. colors says what the letters mean.
widget({ name: "Snail", size: [300, 120] })

const snail = [
  "....sss.....e.e",
  "...srrrs....b.b",
  "..srsssrs...b.b",
  "..srsrsrs..bbbb",
  "..srrrsrs.bbbwk",
  "...sssss..bbbbb",
  ".bbbbbbbbbbbbb.",
  "bbbbbbbbbbbbb.."
]
const colors = { s: "#8a4b2a", r: "#d98a4e", b: "#e8c39a", w: "white", k: "black", e: "#6b4a35" }

let hiding = false

function draw() {
  const t = live(12)
  background(gradient(["#bfe7ff", "#eaf8ff"]))
  rect(0, 92, width, 28, { color: "#6cc04a" })

  // it goes from left to right and starts again. A click scares it
  const x = (t * 14 + 130) % (width + 80) - 70
  const squeeze = animate("hide", hiding ? 0.55 : 1, { time: 300, style: "spring" })
  group({ x: x + 30, y: 94, scale: squeeze }, () => sprite(snail, -30, -32, { size: 4, colors }))

  tap(x, 58, 64, 40, () => { hiding = true; after(1200, () => hiding = false) })
  tip(x, 58, 64, 40, "Boo!")
}
