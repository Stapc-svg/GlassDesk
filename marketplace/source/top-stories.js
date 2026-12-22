widget({
  name: "Top tech stories", size: "large", refresh: 600, category: "News", author: "GlassDesk",
  about: "The six stories Hacker News is talking about right now. Click one to read it.",
  sites: ["hacker-news.firebaseio.com"]
})

const site = "https://hacker-news.firebaseio.com/v0/"
const example = ["A tiny game that fits in a QR code", "What I learned from drawing one icon a day", "Why old keyboards feel so good", "A map of every lighthouse in Europe", "How satellites find their way home", "Teaching a robot to fold paper planes"]

function draw() {
  icon("book", 18, 17, 18, { color: "orange" })
  text("Top stories", 44, 15, { size: 16, weight: "semibold", color: "orange" })

  const ids = load(site + "topstories.json", 900, [1, 2, 3, 4, 5, 6])
  if (!ids) { text(loadError(site + "topstories.json") ?? "Loading…", 18, 56, { color: "secondary" }); return }
  ids.slice(0, 6).forEach((id, i) => {
    const y = 50 + i * 50
    if (i > 0) line(18, y - 3, width - 18, y - 3, { color: "track" })
    const story = load(site + "item/" + id + ".json", 3600, { title: example[i], score: 412 - i * 57, descendants: 180 - i * 23 })
    if (!story) { text("…", 18, y + 10, { color: "secondary" }); return }
    text(story.title, 18, y + 4, { size: 13.5, weight: "semibold", width: width - 36 })
    text(`${story.score} points  ·  ${story.descendants ?? 0} comments`, 18, y + 24, { size: 11, color: "secondary" })
    tap(8, y - 2, width - 16, 48, () => open("https://news.ycombinator.com/item?id=" + id))
  })
}
