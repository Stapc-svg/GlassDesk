// settings: names and first values. People change them with a right click on
// your widget, and in this window under Settings. No extra code needed.
widget({
  name: "Greeting", size: "medium", refresh: 30,
  settings: {
    name: "Alex",                                    // words
    color: "purple",                                 // a color
    size: { start: 30, min: 16, max: 48 },           // a number, from and to
    mood: ["Friendly", "Pirate", "Robot"],           // one from a list
    showClock: true                                  // yes or no
  }
})

function draw() {
  const { name, color, size, mood, showClock } = settings()

  const hello = {
    Friendly: `Hi ${name}!`,
    Pirate: `Ahoy, ${name}!`,
    Robot: `HELLO UNIT ${name.toUpperCase()}`
  }[mood]

  background(animate("back", gradient([color, mix(color, "black", 0.35)], 60)))
  text(hello, 24, 26, { size: animate("size", size), weight: "bold", color: "white", width: width - 48, swap: "hello" })
  if (showClock) text(format(now(), "dddd HH:mm"), 24, height - 44, { size: 16, color: "#ffffffc0" })
}
