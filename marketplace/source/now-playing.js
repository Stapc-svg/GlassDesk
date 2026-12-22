widget({
  name: "Now playing mini", size: "small", refresh: 2, category: "Other", author: "GlassDesk",
  about: "The song that's on, in a small square. Pause or skip it with a click.",
  uses: ["music"]
})

function draw() {
  const song = music()
  background(gradient(["#ff5f6d", "#a0246e"], 60))
  icon("music", 18, 18, 22, { color: "white" })
  if (!song) { text("Nothing is playing", 18, 84, { size: 15, weight: "semibold", color: "white", width: 134, wrap: true }); return }

  if (song.playing) for (let i = 0; i < 4; i++) { const h = 7 + (i * 7 + now().getSeconds() * 5) % 13; rect(128 + i * 6.5, 38 - h, 4, h, { color: alpha("white", 0.85), radius: 2 }) }
  text(song.title, 18, 58, { size: 16, weight: "semibold", color: "white", width: 136 })
  text(song.artist, 18, 80, { size: 12.5, color: alpha("white", 0.75), width: 136 })
  button("", 16, 116, 62, 38, () => playPause(), { icon: song.playing ? "pause" : "play", color: alpha("white", 0.25), style: "filled", size: 16 })
  button("", 90, 116, 62, 38, () => nextSong(), { icon: "next", color: alpha("white", 0.25), style: "filled", size: 16 })
}
