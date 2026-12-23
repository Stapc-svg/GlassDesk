# GlassDesk in Rust (test version)

GlassDesk is being written again in Rust, one part at a time. The version you can download today is still the C# one in [`src`](../src). This folder doesn't change it.

## What works

- Desktop files in glass panels: sorted by type, your own panels and rules, folders as panels, stacks, dragging, the real Windows file menu
- 12 built-in widgets: clock, calendar, system, weather, to-do, notes, countdown, quote, network, focus timer, music, day
- Widgets from the marketplace and from code: the same files and the same share codes as GlassDesk 3.5
- The settings window: light or dark, colors, glass, widgets, panels, rules and energy, with a search. It also works without a mouse
- `Ctrl + Alt + G` hides or shows everything, `Ctrl + Alt + Space` brings your panels in front of your windows
- Tray icon and menu, and starting with Windows. The first start copies your settings from the C# version and never writes to them

## Not built yet

Dock, menu bar, Applications window and search, Widget Studio, code editor and marketplace window, updates and installer, photo, GitHub and game widgets, languages, Linux.

## Build it

On Windows, with [Rust](https://rustup.rs) and the Visual Studio C++ build tools:

```
cargo test
cargo build --release
```

The program is `target\release\glassdesk.exe`. Close the normal GlassDesk before you start it. Its settings are in `%AppData%\GlassDesk 4`.

On Linux, `win.sh` builds the Windows program. The comments in it say what it needs.

## How it's put together

| File | What it does |
| --- | --- |
| `gfx.rs` | Drawing: shapes, text, icons, blur |
| `code.rs`, `widget.js` | Runs widget code. A widget gets 64 MB of memory, a quarter of a second per picture, and only the sites it names. It can't reach files or programs |
| `fence.rs` | Which file goes into which panel, and how a panel looks |
| `info.rs`, `widgets.js` | The built-in widgets, written with the same commands other people use |
| `cfg.rs` | Reads and saves the settings |
| `ui.rs`, `win/settings.rs` | The settings window |
| `os.rs`, `win.rs` | Everything that talks to Windows |
| `tests.rs` | Tests, also with widgets that try to misbehave |
