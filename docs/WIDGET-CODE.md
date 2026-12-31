# Write a widget with code

Open the code editor from the tray icon (**Widgets › Code editor…**) or from **Settings › Widgets**. The code is on the left. The widget on the right is alive: click it, pull things in it, and it changes as you type.

```js
widget({ name: "Hello", size: "medium", refresh: 1 })

function draw() {
  text("Hello!", 24, 22, { size: 30, weight: "bold" })
  text(format(now(), "HH:mm:ss"), 24, 64, { color: "secondary" })
}
```

`widget({ … })` says what your widget is. `draw()` draws it, and runs again every `refresh` seconds, after every click, and for as long as something moves. `0, 0` is the top left corner. Sizes are for a widget at its normal size, and everything grows with it when someone makes it bigger.

**No code?** Make a widget from blocks in the **Widget Studio**, then press **Turn it into code…** to see how it's written.

## The language

It's JavaScript: `let`, `const`, functions and `() => arrows`, `if`, `for`, `while`, lists, objects, `` `text with ${values}` ``, `...spread`, `a?.b`, `a ?? b`, `Math`, `JSON`, `Date`, and the usual functions for text and lists.

It isn't a browser. There's no `window`, `document`, `fetch` or `setTimeout` (use `load()`, `after()` and `every()`), and no `async` or `import`.

## widget({ … })

| | |
| --- | --- |
| `name` | What it's called |
| `size` | `"small"` (170 × 170), `"medium"` (360 × 170), `"large"` (360 × 360) or `[width, height]` |
| `refresh` | Draw again every this many seconds, from 1 to 86400. Use the biggest number that still looks right, because it saves battery. Things that move don't need it |
| `look` | `"dark"` or `"light"`: it always looks like that. Leave it out, and it goes with Windows |
| `settings` | What people can change with a right click. [More about that](#settings) |
| `sites` | Sites `load()` and `image()` may use, like `["api.example.com"]`. Up to 5 |
| `uses` | `["weather"]`, `["music"]` and `["notify"]`, if you need them |
| `about`, `author`, `category` | For the marketplace |

## Make it move

Functions with a 🆕 came with GlassDesk 3.8.

### animate()

`animate(name, value)` goes to a new value smoothly instead of at once. Use it wherever you'd write a number, a color or a list of numbers:

```js
widget({ name: "Slide", size: "medium" })

function draw() {
  const on = store.get("on", false)
  const x = animate("x", on ? width - 80 : 20, { style: "spring" })
  const color = animate("color", on ? "green" : "blue")
  rect(x, 55, 60, 60, { radius: 16, color })
  tap(0, 0, width, height, () => store.set("on", !on))
}
```

The name says which movement it is, so every moving thing needs its own. `time` is how long it takes, in milliseconds. `style` is `"smooth"`, `"spring"`, `"bounce"` or `"linear"`. `from` is where it starts the first time.

### live()

`live(30)` draws your widget 30 times a second and gives you the seconds that passed. Use it for things that never stop: waves, fish, a game.

```js
widget({ name: "Ball", size: "small" })

function draw() {
  const t = live(30)
  circle(85 + Math.cos(t) * 50, 85 + Math.sin(t * 2) * 30, 14, { color: "orange" })
}
```

You don't have to think about the battery: nothing moves when the widget can't be seen, in games, in low power mode, or when animations are off in Windows. Many moving widgets share the time they get.

| | |
| --- | --- |
| 🆕 `animate(name, value, { time, style, from })` | Goes there smoothly |
| 🆕 `live(pictures)` | Draws this many pictures a second. Gives back the seconds that passed |
| 🆕 `every(ms, () => { … })` | Does something again and again |
| 🆕 `after(ms, () => { … })` | Does something once, a little later |
| 🆕 `group({ x, y, scale, rotate, alpha, clip }, () => { … })` | Moves, turns or fades everything inside it together. `clip: [x, y, w, h, radius]` hides what's outside |
| 🆕 `mix(a, b, 0.5)` | Something between two colors or two numbers |
| 🆕 `confetti(x, y)` | A little party |

**Words and icons that change** can roll over to the new one: give them a name with `swap`, like `text(n, 20, 20, { swap: "n" })` or `icon(on ? "pause" : "play", 20, 20, 24, { swap: "button" })`.

## Clicks and the mouse

| | |
| --- | --- |
| `button(words, x, y, w, h, () => { … }, { color, icon, style })` | A button. style: tinted, filled or plain |
| `tap(x, y, w, h, () => { … })` | Makes any place clickable |
| 🆕 `drag(x, y, w, h, (x, y, done) => { … })` | Something to pull. `done` is true when you let go |
| 🆕 `hover(x, y, w, h)` | Is the mouse on this place? |
| 🆕 `mouse()` | Where the mouse is: `{ x, y, down }`, or `null` |
| 🆕 `scroll(x, y, w, h, by => { … })` | The mouse wheel. `by` is 1 or -1 for every step |
| 🆕 `tip(x, y, w, h, words)` | A few words next to the mouse |
| `open("https://…")` | Opens a web page. Only inside a button or tap |

A sun you can pull over the sky:

```js
widget({ name: "Sun", size: "medium" })

function draw() {
  const at = store.get("at", 0.5), x = animate("x", 30 + at * (width - 60), { time: 200 })
  const high = Math.sin((x - 30) / (width - 60) * Math.PI)
  background(mix("#1b2a5a", "#64b5ff", high))
  circle(x, 140 - high * 100, 18, { color: mix("orange", "yellow", high) })
  drag(0, 0, width, height, x => store.set("at", clamp((x - 30) / (width - 60), 0, 1)))
}
```

### Ready to use

| | |
| --- | --- |
| 🆕 `toggle(x, y, on, value => { … }, { size, color })` | A switch |
| 🆕 `check(x, y, on, value => { … }, { size, color, square })` | A box to tick |
| 🆕 `slider(x, y, w, value, value => { … }, { min, max, step, color })` | A slider |
| 🆕 `scrollArea(x, y, w, h, { width, height }, () => { … })` | A place with more in it than you can see |
| 🆕 `choose(list, now, value => { … })` | A menu to choose from. Only inside a button or tap |
| 🆕 `ask(question, start, words => { … })` | A window to type in. Only inside a button or tap |
| 🆕 `sound(name)` | pop, tick, ding, win, no, whoosh, or a tone: `sound(440, 300)`. Only after a click |

```js
toggle(20, 20, store.get("on", false), v => store.set("on", v))
slider(20, 80, 200, store.get("level", 0.5), v => store.set("level", v))
```

<a id="settings"></a>

## Settings people can change

Write names and first values under `settings`. GlassDesk makes the window for it: right-click the widget › **Widget settings…**

```js
widget({
  name: "Greeting", size: "medium",
  settings: {
    name: "Alex",                          // words
    color: "purple",                       // a color
    size: { start: 30, min: 16, max: 48 }, // a number, from and to
    mood: ["Friendly", "Pirate"],          // one from a list. The first one is chosen
    showClock: true                        // yes or no
  }
})

function draw() {
  const { name, color, size, mood, showClock } = settings()
  background(animate("back", color))
  text((mood === "Pirate" ? "Ahoy, " : "Hi ") + name + "!", 24, 26, { size, weight: "bold", color: "white" })
  if (showClock) text(format(now(), "HH:mm"), 24, height - 44, { color: "white" })
}
```

`showClock` becomes “Show clock” in the window. For another name, write `{ name: "Show the clock", start: true }`.

## Draw

| | |
| --- | --- |
| `text(words, x, y, { size, weight, color, align, width, wrap, middle, swap })` | Words. weight: light, regular, semibold, bold |
| `textWidth(words, { size, weight })` | How wide words are |
| `rect(x, y, w, h, { color, radius, stroke, line })` | A box, with round corners if you like |
| `circle(x, y, r, { color, stroke, line })` | A circle around x, y |
| `line(x1, y1, x2, y2, { color, line, dash })` | A line |
| `shape(points, { color, fill, line, smooth, closed })` | A line through many points: waves, stars, mountains |
| `ring(x, y, r, value, { color, line, from, sweep })` | A progress ring. value goes from 0 to 1 |
| `bar(x, y, w, value, { color, height })` | A progress bar. value goes from 0 to 1 |
| 🆕 `chart(numbers, x, y, w, h, { color, bars, fill, min, max })` | A list of numbers as a line, or as bars |
| `icon(name, x, y, size, { color, swap })` | heart, star, sun, moon, bolt, check, clock, drop, flame, leaf… |
| 🆕 `path(svg, x, y, size, { color, line, box })` | Any icon from the web: paste the `d="…"` of its SVG |
| 🆕 `sprite(rows, x, y, { size, colors, flip })` | Pixel art: every letter is a dot with its own color |
| 🆕 `image(url, x, y, w, h, { radius, fit, alpha })` | A picture from one of your `sites` |
| 🆕 `scene(x, y, w, h, { place, hour, weather, dot })` | A living pixel landscape. place: bay, mountains or city |
| `weatherIcon(x, y, size, code, day)` | A colored picture for a kind of weather |
| `background(color)` | Fills the whole widget with a color or a gradient |

`color` can be a name, `"#rrggbb"`, `gradient(…)`, `alpha(…)` or `mix(…)`. `align` is `"left"`, `"center"` or `"right"`: `x` is then where the text starts, its middle, or where it ends. With a `width`, `x` is always the left side of that box, and long text gets “…”. Add `wrap: true` for text on several lines, and a `height` with `middle: true` to put it in the middle of a place.

A heart in pixels:

```js
sprite([
  ".r.r.",
  "rrrrr",
  ".rrr.",
  "..r.."
], 20, 20, { size: 8, colors: { r: "red" } })
```

Icons: `heart`, `star`, `sun`, `moon`, `cloud`, `bolt`, `music`, `home`, `mail`, `bell`, `check`, `play`, `folder`, `gear`, `game`, `coffee`, `photo`, `globe`, `drop`, `flame`, `leaf`, `clock`, `calendar`, `chart`, `up`, `down`, `plus`, `minus`, `x`, `refresh`, `list`, `note`, `book`, `person`, `pin`, `chip`, `memory`, `disk`, `battery`, `heat`, `speaker`, `next`, `pause`.

### Colors

| | |
| --- | --- |
| `text, secondary, track, accent, white, black` | Change with the light and dark look by themselves |
| `red orange yellow green mint teal cyan blue …` | Also indigo, purple, pink, brown, gray, or "#ff8800" |
| `gradient([a, b], angle)` | From one color to the next |
| `alpha(color, 0.5)` | The same color, see-through |

## Remember

| | |
| --- | --- |
| `store.get(name, start, example)` `store.set(name, value)` | Kept even after a restart. example is for the marketplace picture |

Something that's only for now, like where a ball is in a game, can be a normal `let` above `draw()`.

## Time

| | |
| --- | --- |
| `now()` `format(date, "HH:mm")` | The time. Also "dddd", "d MMMM", "HH:mm:ss" |
| `timeIn("Tokyo")` | The time in another city: London, New York, Dubai, Sydney… |
| `clock24()` | Whether this PC uses the 24-hour clock |
| 🆕 `language()` | The language of GlassDesk, like `"en"`. `language({ en: "Water", he: "מים" })` picks the right words |

Cities for `timeIn()`: Los Angeles, Denver, Chicago, New York, São Paulo, London, Paris, Berlin, Madrid, Rome, Moscow, Istanbul, Jerusalem, Cairo, Johannesburg, Dubai, Delhi, Bangkok, Singapore, Beijing, Seoul, Tokyo, Sydney, Auckland.

## Your PC

| | |
| --- | --- |
| `system().cpu  .memory  .disk  .battery` | Numbers from 0 to 1. battery is null without one |
| `weather().temp  .high  .low  .city  .text  .code` | Needs `uses: ["weather"]` |
| `music().title  .artist  .playing` `playPause()` `nextSong()` | Needs `uses: ["music"]` |
| 🆕 `notify(title, words)` | A message from Windows. Needs `uses: ["notify"]` |

## Internet

| | |
| --- | --- |
| `load("https://…", seconds)` | Data from a site (null until it's there). Needs `sites: ["…"]` |

`load()` doesn't wait: it gives you `null` first and draws again when the data arrives. JSON becomes objects and lists, anything else is text. `loadError(address)` tells you what went wrong. A third value, `load(address, seconds, example)`, is used for the picture in the marketplace, where nothing is really loaded.

## Numbers

| | |
| --- | --- |
| 🆕 `random(1, 6)` | A whole number by chance. With a list: one thing from it |
| 🆕 `noise(x, y)` | Soft chance: near places have near numbers |
| 🆕 `clamp(value, from, to)` | Keeps a number between two others |

## The editor

- **Suggestions** come up while you type. <kbd>Tab</kbd> or <kbd>Enter</kbd> takes one. The line at the bottom shows what a function wants.
- **Functions** and **Examples** are on the right. A click on a function puts it into your code. There are 15 examples, from a clock to a game.
- **Output** shows what `print("hello", width)` says.
- **Pull a number:** hold <kbd>Ctrl</kbd> and drag a number left or right, and watch the widget. <kbd>Ctrl</kbd> + click on a color opens the colors.
- **Keys:** <kbd>Ctrl</kbd>+<kbd>S</kbd> saves, <kbd>Ctrl</kbd>+<kbd>Z</kbd> undoes, <kbd>Ctrl</kbd>+<kbd>F</kbd> finds and replaces, <kbd>Ctrl</kbd>+<kbd>D</kbd> copies a line, <kbd>Alt</kbd>+<kbd>↑</kbd> <kbd>↓</kbd> moves it, <kbd>Ctrl</kbd>+<kbd>/</kbd> makes it a comment, <kbd>Tab</kbd> indents.

## Good to know

- **Something's wrong?** The line turns red and the reason is at the bottom. If the widget is on the desktop, it shows the same message.
- **Limits:** a widget that takes too long, draws more than 3000 things or collects too much data is stopped. If your code freezes GlassDesk, it starts again without that widget after a few seconds. Change the code, and it runs again.
- **What you didn't save is kept.** If GlassDesk or Windows closes, the editor opens again with your code the next time.
- **Light and dark:** use `"text"`, `"secondary"` and `"track"` for colors and your widget looks right in both. Try the sun and moon button in the preview.
- **What a widget can't do:** see your files or other windows, start programs, read what you copied, or make a sound or open anything without a click.
- **Older versions:** a widget with something from the 🆕 list needs GlassDesk 3.8. Its file says so.
- **Share it:** [how the marketplace works](../marketplace/README.md). The widgets in [`marketplace/live`](../marketplace/live) are all written this way.
