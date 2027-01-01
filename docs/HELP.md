# Help

[Using it](#use) · [FAQ](#faq) · [Privacy](#privacy) · [Linux](#linux) · [Android](#android) · [Contributing](#contributing) · [Everything it can do](FEATURES.md)

<a id="use"></a>

## 💬 Using GlassDesk

<details>
<summary><b>Keys and clicks</b></summary>

| Key | What happens |
|---|---|
| <kbd>Windows</kbd> | Launchpad (you can turn this off) |
| <kbd>Win</kbd> + <kbd>Space</kbd> | Spotlight |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>L</kbd> | Launchpad |
| <kbd>Win</kbd> + <kbd>`</kbd> | Switch between the app's windows |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>X</kbd> | Rescue: turns the dock off and brings the taskbar back |

| Action | What happens |
|---|---|
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>G</kbd> | Show or hide all panels |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>F</kbd> | Find anything on your desktop |
| Click the tray icon | Open Settings |
| Drag a fence's title bar | Move it. Drag the bottom-right corner to resize |
| Double-click a fence title | Roll the fence up or down |
| Double-click an icon | Open it (single-click is an option) |
| Right-click an icon | Open, show in File Explorer, copy path, **Move to fence**, delete, properties |
| Right-click a widget | Its size, its style, **Widget settings…** (if it has some), roll up, hide |
| Pull something in a widget | The sun and the hours of the weather, sliders, lists. Pull an empty place to move the widget itself |
| Right-click a fence title | Rename, sort by, add a rule, stack with, new fence, hide, delete |
| Drag a widget onto a widget (or a fence onto a fence) | Offers to stack them. Click a tab to switch |
| Click a file stack | Open or close it |
| Tray icon → Organize desktop… | Preview and choose how your desktop gets sorted |

#### Drag & drop

| Drag… | Result |
|---|---|
| Icon → another fence | It stays in that fence. The file is **not** moved. Right-click → *Back to …* undoes it |
| Icon → a folder icon | Moves the file into that folder. Hold <kbd>Ctrl</kbd> to copy. <kbd>Ctrl</kbd>+<kbd>Z</kbd> in File Explorer undoes it |
| File Explorer → a fence | Moves the file onto your desktop, into that fence (<kbd>Ctrl</kbd> to copy) |
| Icon → File Explorer / an app | Works like dragging any file, for example into an email |
| Icon → Recycle Bin | Asks first, then moves it to the Recycle Bin |

</details>

<details>
<summary><b>Troubleshooting</b></summary>

- **It closes or something breaks:** GlassDesk shows a message with the reason and writes details to `%AppData%\GlassDesk\error.log`. Please attach that file when you open an issue.
- **Want the normal desktop icons back:** Settings → Organizer → turn off *Hide Windows desktop icons*. Exiting GlassDesk from the tray also brings them back.
- **“This widget froze GlassDesk”:** the code of that widget has a mistake. GlassDesk stopped it and started again without it. Look for a newer version in the marketplace, or turn the widget off and on to give it another try.
- **Widgets stand still:** Settings → Widgets → turn on *Live widgets*. They also rest in low power mode, with Windows' battery saver, in full-screen games, and behind other windows.
- **Panels are off-screen after changing monitors:** Settings → Widgets → *Reset widget positions*, and Settings → Organizer → *Reset fence layout*.

</details>

<details>
<summary><b>Updates</b></summary>

GlassDesk checks this repository's [Releases](../../../releases) once a day, by itself (there's nothing to set up). It picks the newest release that has a Windows installer, even when the latest release is for Linux or Android. When a newer version is there, it shows a notification. One click downloads the `.msi` from GitHub and installs it; your fences, widgets and settings are kept. You can also click **Check now** in Settings → About.

**Publishing a new version** (for maintainers):

1. Raise the version in `rust/Cargo.toml` (and `Cargo.lock`).
2. Build the program and the `.msi` (see [rust/README.md](../rust/README.md)).
3. On GitHub, create a release and attach the installer named with its version, like `GlassDesk-Setup-1.9.10.msi` (the updater and the winget robot read the version from the file name). The release notes are shown to people in the update window.

The updater only downloads installers from `github.com` over HTTPS, and only runs files that are real Windows Installer packages.

</details>

<details>
<summary><b>Requirements</b></summary>

- Windows 10 or Windows 11, 64-bit (nothing else to install), or Linux with Python 3 and GTK 3, or Android 8.0 or newer

</details>

<details>
<summary><b>Build from source</b></summary>

The `.exe` and `.msi` are not stored in the repository. Build them yourself, or download them from Releases.

#### On Windows

You need [Rust](https://rustup.rs) and the Visual Studio C++ build tools.

```bat
cd rust
cargo build --release
```

This writes `rust\target\release\glassdesk.exe`. How to make it and the installer on Linux is in [rust/README.md](../rust/README.md).

#### Project layout

```
rust/              GlassDesk for Windows, since 3.7 (what each file does: rust/README.md)
rust/installer/    the MSI definition (WiX format, built with wixl)
src/               the old C# version, up to 3.6.1. No new features go here
linux/             GlassDesk for Linux (Python + GTK) and its packaging (build-linux.sh)
android/           GlassDesk for Android: home-screen widgets and their settings app (Java, build.sh)
docs/screenshots/  images used in this README
```

Android: see [android/README.md](../android/README.md).

</details>

<a id="faq"></a>

## ❓ FAQ

<details><summary><b>Is it really free? What's the catch?</b></summary>

No catch. GlassDesk is open source under the MIT license: no account, no ads, no tracking and no paid version. It's made by one person in their free time.
</details>

<details><summary><b>Will it mess up my files?</b></summary>

No. Fences only <i>show</i> your desktop icons in groups; files stay exactly where they are. The cleanup tool moves nothing until you press <b>Tidy</b>, and <b>Undo</b> puts everything back. Uninstall GlassDesk and your normal desktop icons come right back.
</details>

<details><summary><b>Will it slow down my PC or my games?</b></summary>

It's one app you download in 6 MB, with no browser engine inside. It uses close to 0% CPU when nothing moves, widgets stop when you can't see them, and it pauses itself (gaming mode) when a game or anything full screen is in front. See <a href="../README.md#light">the numbers</a>.
</details>

<details><summary><b>My antivirus or SmartScreen warns about it. Is it safe?</b></summary>

The installer is new and not code-signed, so SmartScreen may say "Windows protected your PC" (click <b>More info → Run anyway</b>), and a few scanners that share one engine wrongly flag it. The full source is in this repository, and you can build it yourself. More in <a href="../../../issues/46">#46</a>.
</details>

<details><summary><b>How do I get my old taskbar and desktop back?</b></summary>

Press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>X</kbd> to turn the dock off and bring the taskbar and every panel back. Exiting GlassDesk from the tray, or uninstalling it, brings back your normal desktop icons.
</details>

<details><summary><b>Does it work on Windows 10? On a Mac?</b></summary>

Windows 10 and 11, Linux (beta) and Android 8+. There is no macOS version: on a Mac you already have the real thing. 🙂
</details>

<a id="privacy"></a>

## 🛡️ Privacy

- GlassDesk only goes online to check GitHub for updates and for widgets that need it (weather from [Open-Meteo](https://open-meteo.com), GitHub stats).
- To bend your windows, liquid glass copies the thin strip of screen around the dock, the top bar and an open panel. That copy stays in memory on your PC and is never saved or sent anywhere. Settings › Appearance › **Live glass** turns it off.

<a id="linux"></a>

## 🐧 GlassDesk for Linux (beta)

> **Beta:** the Linux version is new. It works, but it hasn't been tested on every distro and desktop yet. Please [open an issue](../../../issues) if something looks wrong, and attach `~/.config/glassdesk/error.log`.

GlassDesk also runs on **Ubuntu, Linux Mint, Debian, Fedora, Arch, openSUSE** and more, on GNOME, KDE Plasma, Cinnamon, XFCE and MATE. It has the same fences, widgets, glass and settings, rebuilt with Python and GTK. **New in Linux 3.3:** the liquid glass dock (with minimized windows and fences that fan out), the top bar with Control Center and the widget panel, Spotlight, the Applications window, hot corners and the new Settings, like on Windows.

![GlassDesk 1.8 on Linux](screenshots/linux-desktop-1.8.jpg)

| Your Linux | Download from [Releases](../../../releases) | How |
|---|---|---|
| Ubuntu, Mint, Debian, Pop!_OS, Zorin | `glassdesk_<version>_all.deb` | Double-click it, or `sudo apt install ./glassdesk_*_all.deb` |
| Any distro (one file) | `GlassDesk-<version>-x86_64.AppImage` | Allow executing, then double-click |
| Fedora, Arch, openSUSE, others | `GlassDesk-<version>-linux.tar.gz` | Unzip, then run `./install.sh` |
| Any distro with Snap | [Snap Store](https://snapcraft.io/glassdesk) | `sudo snap install glassdesk` |

More details: [linux/README.md](../linux/README.md).

<a id="android"></a>

## 🤖 GlassDesk for Android

GlassDesk is on your phone too, as **home-screen widgets**: clock, weather, calendar, to-do, notes, system, countdown, quote and three **fences** that hold up to 8 apps each.

<p align="center">
  <img src="screenshots/android-film.gif" width="80%" alt="GlassDesk for Android launch video (animated)">
</p>

<p align="center">
  <img src="screenshots/android-glassdesk.jpg" width="24%" alt="GlassDesk widgets on Android">
  <img src="screenshots/android-fences.jpg" width="24%" alt="Fences on Android">
  <img src="screenshots/android-productive.jpg" width="24%" alt="To-do, notes and more on Android">
  <img src="screenshots/android-clean.jpg" width="24%" alt="The Clean design on Android">
</p>

- **Three designs:** *GlassDesk* (frosted glass with a soft glow, the default), *Clean* (bright and simple) and, new in 2.0, *Liquid glass* (clear, thick glass like iOS 26, in Clear or Regular), with your choice of accent color.
- **Tap to act:** tick off to-dos, open apps from a fence, refresh the weather, or get a new quote, right on the home screen.
- **Resizable** widgets that redraw to fit, and a settings app that follows the design you pick.
- **No account, ads or tracking.** Weather comes from [Open-Meteo](https://open-meteo.com).

<p align="center"><img src="screenshots/android-liquid.jpg" width="80%" alt="The Liquid glass design on Android, Clear and Regular"></p>

**Install:** download **`GlassDesk-Android-2.0.apk`** from [Releases](../../../releases) on your phone, open it and tap Install (Android 8.0 or newer). Then open GlassDesk and tap **Add** under a widget.

▶ [Watch the full launch video](../../../releases/download/android-v1.7.2/GlassDesk-1.7.2-Android-Film.mp4)

More details: [android/README.md](../android/README.md).

<a id="contributing"></a>

## 🤝 Contributing

Bug reports, ideas and pull requests are all welcome.

- 🐛 **Found a bug?** [Open an issue](../../../issues) and attach `%AppData%\GlassDesk\error.log` (or `~/.config/glassdesk/error.log` on Linux).
- 💡 **Have an idea?** Open an issue and describe what you'd like to see.
- 🌍 **Speak another language?** Translations live in [`assets/lang`](../assets/lang).
- 🛠️ **Want to code?** See *Build from source* above. The pictures in the README are made by [`rust/photos.ps1`](../rust/photos.ps1).

## Credits

Clock photos: [Budgie Desktop backgrounds](https://github.com/BuddiesOfBudgie/budgie-backgrounds), public domain (CC0). Weather pictures are drawn by GlassDesk itself.
