# GlassDesk for Windows, in Rust

Since 3.7 this is GlassDesk for Windows 10 and 11 (64-bit). The C# version in [`src`](../src) stops at 3.6.1.

**The move from 3.6:** both use the same folder, `%AppData%\GlassDesk`, and the same files, so nothing has to be converted. The first start copies the settings and widgets to `backups\before-3.7`, and brings along what was made in a Rust test version (`%AppData%\GlassDesk Rust`) if that was used last. The installer has the same `UpgradeCode` as the C# one, so it takes its place. `win/moving.rs` does this, and `check.ps1` tests it on a real Windows PC with 3.6.1 and 3.1.

## What it has

- **Desktop files in glass panels**: sorted by type, your own panels and rules, folders as panels, stacks, dragging, the real Windows file menu, panels that open under the mouse
- **Liquid glass that bends your wallpaper at its edges, in one theme for everything**: panels, widgets, the dock, the top bar, menus, the settings and every other window. Frosted and clear glass are there too
- **17 live widgets** that move smoothly and answer the mouse. They look like your panels, or cards if you like those more. The clock, the calendar and the weather come in three sizes, with a photo or a drawn sky behind them on glass
- **The marketplace**, the code editor and the Widget Studio, with the same files and share codes as GlassDesk 3.6, and more to move and to click since 3.8
- **The dock**: magnifying icons, live previews, folders that fan out, groups, icon packs and colors, docks for every moment, widgets that open from it, pictures of minimized windows
- **The top bar** with background apps, Control Center, a Task Manager menu and the widget panel
- **Search**, all your apps on one page, Mission Control, hot corners, round screen corners
- **26 themes**, wallpapers that change by themselves or with light and dark mode, organizing and tidying up, daily backups, updates, nine languages

## What is different from 3.6

- When windows are behind the dock or behind something that opens, the glass is made from small, blurred pictures of those windows, and changes about once a second. 3.6 showed them live
- Some words that only this version has are in English and Hebrew. The other languages use the older words, have the new ones of 3.8, and show English for the rest
- There is no Linux version yet

## Build it

On Windows, with [Rust](https://rustup.rs) and the Visual Studio C++ build tools:

```
cargo test
cargo build --release
```

The program is `target\release\glassdesk.exe`. On Linux, `win.sh` builds the Windows program and `installer/build.sh EXE OUT.msi` makes the installer (it needs `wixl`). The comments in them say what they need.

## How it's put together

| File | What it does |
| --- | --- |
| `gfx.rs`, `scenes.rs`, `bay.rs` | Drawing: shapes, text, icons, blur, the skies behind widgets, and the living pixel landscape |
| `glass.rs`, `menu.rs` | The glass everything is made of, and our own menus |
| `code.rs`, `widget.js` | Runs widget code. A widget gets 64 MB of memory, a quarter of a second per picture, and only the sites it names. It can't reach files or programs |
| `fence.rs` | Which file goes into which panel, and how a panel looks |
| `info.rs`, `widgets.js` | The built-in widgets, written with the same commands other people use |
| `studio.js`, `tocode.rs`, `studio_code.js` | Plays the widgets from the Widget Studio, and turns them into code |
| `player.rs`, `options.rs`, `sound.rs` | A living widget in one of our windows, the settings of a widget, and small sounds |
| `dock.rs`, `bar.rs`, `views.rs` | The dock, the top bar, and what opens over everything |
| `market.rs`, `editor.rs`, `help.rs`, `maker.rs`, `tidy.rs`, `news.rs` | The marketplace, the code editor with its examples and list of functions, the Widget Studio, tidying up, and the windows that say hello and what's new |
| `cfg.rs`, `themes.rs`, `lang.rs`, `ui.rs` | Settings, themes, languages and the settings window |
| `os.rs`, `shell.rs`, `sys.rs`, `win.rs`, `win/` | Everything that talks to Windows. `win/guard.rs` starts GlassDesk again when a widget freezes it, without that widget |
| `tests.rs`, `check.ps1`, `live.ps1` | Tests, also with widgets that try to misbehave, and checks on a real Windows PC at GitHub |
