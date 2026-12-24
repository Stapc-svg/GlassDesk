# GlassDesk Rust

The second version of GlassDesk, written again in Rust. It does what the regular GlassDesk 3.6 does, and it is an app of its own:

| | Regular GlassDesk | GlassDesk Rust |
| --- | --- | --- |
| Written in | C# (folder [`src`](../src)) | Rust (this folder) |
| Version | 3.6 | 0.9 (test version) |
| Settings | `%AppData%\GlassDesk` | `%AppData%\GlassDesk Rust` |
| Installer | `GlassDesk-Setup-3.6.1.msi` | `GlassDesk-Rust-0.9.2-x64.msi` |
| Works on | Windows, Linux, Android widgets | Windows 10 and 11, 64-bit |

Both can be installed, but only one can run at a time. The first start of GlassDesk Rust copies your settings and your own widgets from the regular one, and never writes to them. Each one only updates itself.

## What it has

- **Desktop files in glass panels**: sorted by type, your own panels and rules, folders as panels, stacks, dragging, the real Windows file menu, panels that open under the mouse
- **Liquid glass that bends your wallpaper at its edges, in one theme for everything**: panels, widgets, the dock, the top bar, menus, the settings and every other window. Frosted and clear glass are there too
- **17 widgets** that look like your panels, or cards if you like those more. The clock, the calendar and the weather come in three sizes, with a photo or a drawn sky behind them on glass
- **The marketplace**, the code editor and the Widget Studio, with the same files and share codes as the regular GlassDesk
- **The dock**: magnifying icons, live previews, folders that fan out, groups, icon packs and colors, docks for every moment, widgets that open from it, pictures of minimized windows
- **The top bar** with background apps, Control Center, a Task Manager menu and the widget panel
- **Search**, all your apps on one page, Mission Control, hot corners, round screen corners
- **26 themes**, wallpapers that change by themselves or with light and dark mode, organizing and tidying up, daily backups, updates, nine languages

## What is different from the regular one

- When windows are behind the dock or behind something that opens, the glass is made from small, blurred pictures of those windows, and changes about once a second. The regular one shows them live
- Words that only this version has are in English and Hebrew. The other languages use the regular GlassDesk's words and show English for the rest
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
| `gfx.rs`, `scenes.rs` | Drawing: shapes, text, icons, blur, and the skies behind widgets |
| `glass.rs`, `menu.rs` | The glass everything is made of, and our own menus |
| `code.rs`, `widget.js` | Runs widget code. A widget gets 64 MB of memory, a quarter of a second per picture, and only the sites it names. It can't reach files or programs |
| `fence.rs` | Which file goes into which panel, and how a panel looks |
| `info.rs`, `widgets.js` | The built-in widgets, written with the same commands other people use |
| `dock.rs`, `bar.rs`, `views.rs` | The dock, the top bar, and what opens over everything |
| `market.rs`, `editor.rs`, `maker.rs`, `tidy.rs`, `news.rs` | The marketplace, the code editor, the Widget Studio, tidying up, and the welcome window |
| `cfg.rs`, `themes.rs`, `lang.rs`, `ui.rs` | Settings, themes, languages and the settings window |
| `os.rs`, `shell.rs`, `sys.rs`, `win.rs`, `win/` | Everything that talks to Windows |
| `tests.rs`, `check.ps1` | Tests, also with widgets that try to misbehave, and a check on a real Windows PC at GitHub |
