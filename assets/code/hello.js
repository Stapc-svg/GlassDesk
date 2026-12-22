// A widget is a script with a function called draw().
// Change something and watch it on the right.

widget({ name: "Hello", size: "medium", refresh: 1 })

function draw() {
  const time = now()

  text("Hello!", 24, 22, { size: 30, weight: "bold" })
  text("It's " + format(time, "HH:mm:ss"), 24, 64, { size: 15, color: "secondary" })

  // a ring that goes round once a minute
  ring(294, 84, 44, time.getSeconds() / 60, { color: "orange", line: 10 })

  bar(24, 128, 190, time.getMinutes() / 60, { color: "blue" })
}
