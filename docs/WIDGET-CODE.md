# Write a widget with code

Open the code editor from the tray icon (**Widgets › Code editor…**) or from **Settings › Widgets**. The code is on the left, and the widget on the right changes as you type.

```js
widget({ name: "Hello", size: "medium", refresh: 1 })

function draw() {
  text("Hello!", 24, 22, { size: 30, weight: "bold" })
  text(format(now(), "HH:mm:ss"), 24, 64, { color: "secondary" })
}
```

`widget({ … })` says what your widget is. `draw()` draws it, and runs again every `refresh` seconds and after every click. `0, 0` is the top left corner. Sizes are for a widget at its normal size, and everything grows with it when someone makes it bigger.

## The language

It looks like JavaScript: `let`, `const`, functions and `() => arrows`, `if`, `for`, `while`, `switch`, `try`, lists, objects, `` `text with ${values}` ``, `...spread`, `a?.b`, `a ?? b`, `Math`, `JSON`, `Date`, and the usual functions for text and lists (`map`, `filter`, `slice`, `split`, `padStart`…).

It isn't a browser. There's no `window`, `document` or `fetch`, and no `class`, `this`, `async`, `import` or regular expressions.

## widget({ … })

| | |
| --- | --- |
| `name` | What it's called |
| `size` | `"small"` (170 × 170), `"medium"` (360 × 170), `"large"` (360 × 360) or `[width, height]` |
| `refresh` | Draw again every this many seconds, from 1 to 86400. Use the biggest number that still looks right, because it saves battery |
| `sites` | Sites `load()` may use, like `["api.example.com"]`. Up to 5 |
| `uses` | `["weather"]` and `["music"]`, if you need them |
| `about`, `author`, `category` | For the marketplace |

## Functions

### Draw

| | |
| --- | --- |
| `text(words, x, y, { size, weight, color, align, width })` | Words. weight: light, regular, semibold, bold |
| `rect(x, y, w, h, { color, radius, stroke, line })` | A box, with round corners if you like |
| `circle(x, y, r, { color, stroke, line })` | A circle around x, y |
| `line(x1, y1, x2, y2, { color, line, dash })` | A line |
| `shape(points, { color, fill, line, smooth, closed })` | A line through many points: charts, waves |
| `ring(x, y, r, value, { color, line, from, sweep })` | A progress ring. value goes from 0 to 1 |
| `bar(x, y, w, value, { color, height })` | A progress bar. value goes from 0 to 1 |
| `icon(name, x, y, size, { color })` | heart, star, sun, moon, bolt, check, clock, drop, flame, leaf… |
| `background(color)` | Fills the whole widget with a color or a gradient |

`color` can be a name, `"#rrggbb"`, `gradient(…)` or `alpha(…)`. `align` is `"left"`, `"center"` or `"right"`: `x` is then where the text starts, its middle, or where it ends. With a `width`, `x` is always the left side of that box, and long text gets “…”. Add `wrap: true` for text on several lines. `textWidth(words, { size, weight })` tells you how wide a text will be.

Icons: `heart`, `star`, `sun`, `moon`, `cloud`, `bolt`, `music`, `home`, `mail`, `bell`, `check`, `play`, `folder`, `gear`, `game`, `coffee`, `photo`, `globe`, `drop`, `flame`, `leaf`, `clock`, `calendar`, `chart`, `up`, `down`, `plus`, `minus`, `x`, `refresh`, `list`, `note`, `book`, `person`, `pin`, `chip`, `memory`, `disk`, `battery`, `heat`, `speaker`, `next`, `pause`.

### Colors

| | |
| --- | --- |
| `text, secondary, track, accent, white, black` | Change with the light and dark look by themselves |
| `red orange yellow green mint teal cyan blue …` | Also indigo, purple, pink, brown, gray, or "#ff8800" |
| `gradient([a, b], angle)` | From one color to the next |
| `alpha(color, 0.5)` | The same color, see-through |

### Clicks

| | |
| --- | --- |
| `button(words, x, y, w, h, () => { … }, { color, icon, style })` | A button. style: tinted, filled or plain |
| `tap(x, y, w, h, () => { … })` | Makes any place clickable |
| `open("https://…")` | Opens a web page. Only inside a button or tap |

### Remember

| | |
| --- | --- |
| `store.get(name, start, example)` `store.set(name, value)` | Kept even after a restart. example is for the marketplace picture |

### Time

| | |
| --- | --- |
| `now()` `format(date, "HH:mm")` | The time. Also "dddd", "d MMMM", "HH:mm:ss" |
| `timeIn("Tokyo")` | The time in another city: London, New York, Dubai, Sydney… |

Cities for `timeIn()`: Los Angeles, Denver, Chicago, New York, São Paulo, London, Paris, Berlin, Madrid, Rome, Moscow, Istanbul, Jerusalem, Cairo, Johannesburg, Dubai, Delhi, Bangkok, Singapore, Beijing, Seoul, Tokyo, Sydney, Auckland.

### Your PC

| | |
| --- | --- |
| `system().cpu  .memory  .disk  .battery` | Numbers from 0 to 1. battery is null without one |
| `weather().temp  .high  .low  .city  .text` | Needs uses: ["weather"] in widget({ … }) |
| `music().title  .artist  .playing` | Needs uses: ["music"] in widget({ … }) |

### Internet

| | |
| --- | --- |
| `load("https://…", seconds)` | Data from a site (null until it's there). Needs sites: ["…"] |

`load()` doesn't wait: it gives you `null` first and draws again when the data arrives. JSON becomes objects and lists, anything else is text. `loadError(address)` tells you what went wrong. A third value, `load(address, seconds, example)`, is used for the picture in the marketplace, where nothing is really loaded.

## A counter

```js
widget({ name: "Counter", size: "small" })

function draw() {
  const n = store.get("n", 0)
  text(n, width / 2, 34, { size: 56, weight: "bold", align: "center" })
  button("+1", 45, 116, 80, 34, () => store.set("n", n + 1), { style: "filled", color: "blue" })
}
```

There are more examples in the editor (**New**), and the widgets in [`marketplace/source`](../marketplace/source) are all written this way.

## Good to know

- **Something's wrong?** The line turns red and the reason is at the bottom. If the widget is on the desktop, it shows the same message.
- **Limits:** a widget that takes too long (about a quarter of a second), draws more than 3000 things or collects too much data is stopped.
- **Light and dark:** use `"text"`, `"secondary"` and `"track"` for colors and your widget looks right in both. Try the sun and moon button in the preview.
- **Keys:** Ctrl+S saves, Ctrl+Z undoes, Ctrl+/ turns lines into comments, Tab indents.
- **Share it:** [how the marketplace works](../marketplace/README.md).
