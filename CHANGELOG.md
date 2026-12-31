# Changelog

## 3.8.0

**Widgets are alive.** They move smoothly, answer your mouse, and you can pull, tick and play with them.

- **All built-in widgets move now.** Pull the hours of the weather and see the sky change, slide from month to month, tick off a to-do, and numbers roll over instead of jumping.
- **Pixel weather, new:** pull the sun over the sky or slide along the hours. Click the sky to watch the whole day go by, and the city to choose another one. The sun moves even without the internet.
- **More live widgets in the marketplace:** Fish tank, Piano, Bricks, Bubble wrap, Dice, Water and Stopwatch. You can try a widget on its page before you add it.
- **Pixel weather, Water, Dice and Stopwatch that you already have** become the new ones by themselves. They keep what they remember.
- **Widget settings:** right-click a widget › **Widget settings…** to change its colors, how many fish it has, and so on.
- **Easy on your PC:** widgets rest when you can't see them, in games and in low power mode. You can turn the movement and the sounds off in Settings › Widgets.

**Widget Studio** (no code)

- **17 new blocks:** checklist, counter, switch, slider, timer, stopwatch, city time, live graph, note, habit, search, landscape, pixel pet, snow and rain, water, quotes and a wheel that decides.
- **Everything can move:** float, jump, swing, spin, glow… and grow, lift or turn when the mouse is on it. A click can open something, play music, turn on dark mode or throw confetti.
- **Try it:** use your widget right in the Studio before you put it on the desktop.
- **Colors for the card**, more designs to start from, and **Turn it into code…** to see how your widget is written.

**Code editor**

- **31 new functions** to move, drag, scroll, play sounds, draw pixel art and more. Read [the guide](docs/WIDGET-CODE.md).
- **Settings without extra code:** write `settings: { color: "blue", fish: 5 }`, and GlassDesk makes the window.
- **Suggestions while you type**, find and replace, 15 examples, a list of all functions, and an **Output** page for `print()`.
- **Pull a number** with Ctrl and watch the widget change. Ctrl + click on a color opens the colors.
- The widget next to your code is alive too.

**Also**

- **Nothing you make gets lost:** what isn't saved yet in the Widget Studio or the code editor is kept every moment. If GlassDesk or Windows closes, it's there again the next time.
- **A broken widget can't break GlassDesk.** If the code of a widget freezes everything, GlassDesk starts again by itself after ten seconds, without that widget, and tells you.
- A window shows what's new, once after the update. Later you find it in Settings › About.
- **Weather and other data come sooner:** when the internet isn't there yet, for example just after Windows starts, GlassDesk tries again after 5 seconds instead of a minute or more.
- Fixed: the focus timer only told you that the time was up when you clicked something.
- Fixed: widgets from the Studio with a second hand or CPU numbers only changed once a minute.
- **The website** plays live widgets too. Try them before you add one.
- Widgets made with something new from 3.8 say so in their file. Older versions of GlassDesk can't show them.
- **Your language, everywhere:** Settings, menus and all windows are complete again in Chinese, Spanish, Russian, German, French, Portuguese, Japanese and Hebrew. Only the list of functions in the code editor is in English.

## Linux 3.3.2

Most of these fixes were found and written by [ChrisJAtlas](https://github.com/ChrisJAtlas). Thank you!

- **No more title bars and frames around widgets** on KDE Plasma Wayland (#74).
- **Fixed a crash** when you copy something. With the Clipboard widget off, GlassDesk doesn't look at the clipboard at all anymore (#75).
- **Starting at login keeps working** after you replace the AppImage with a newer one (#76).
- **Monitors with different scaling** on KDE: widgets keep their size and place (#77), also on rotated monitors.
- **No flashing widgets** when you unplug a monitor (#78).
- **The Snap Store version starts again.**

## 3.7.1

- **The installer works again.** The one of 3.7.0 stopped with error 2229 on every PC. Nothing else changed.

## 3.7.0

**GlassDesk for Windows is now made in Rust.** It was written again from the start. From now on, new features and fixes come to this version only; the C# version stops at 3.6.1.

- **Everything moves with you.** Your fences, the files in them, rules, stacks, places, widgets, widgets you made, notes, to-dos, the dock and all settings. A window shows what came along, and a copy of how it was before is kept in the backups folder (Settings › About › **Open copy**).
- **One glass look** for fences, widgets, the dock, menus and settings.
- **Notifications** in the widget panel. Click one to open its app, or clear them.
- **A new dock page in Settings** with pictures of every choice, and a list to add, move and remove what's in the dock.
- **Widgets with buttons can be dragged** by any spot, and the top bar stays when you change windows.
- **Weather finds the right city** when a name has more than one word.
- **The Marketplace** has its own place in the menu and in Settings.
- Not in this version: choosing between DirectX and standard graphics for the dock, and your own order and folders in Launchpad. Words that are new in 3.7 are only in English and Hebrew for now.

## 3.6.1

- **Marketplace** is now in the Settings sidebar.
- Fixed: the **Edit** button and switch of your own widgets, and **Rename** and **Delete** of your own fences, were in the wrong place or hidden in Settings.

## 3.6.0

- **Community widgets.** The marketplace has a new **Community** page with widgets other people made.
- **Publish your widget**: Share › Share this widget… › **Publish**. No account needed. Every widget is checked by hand before others can see it, and you can send 5 a day.
- **Report this widget**, on every community widget's page.
- The terms of service now cover publishing, so you're asked to agree once more.
- Share codes and files still work, for sharing privately.

## 3.5.1

- **New installs show only the widgets.** The dock, the top bar and the fences are off until you turn them on (right-click the GlassDesk icon by the clock), and your normal desktop icons and taskbar stay. If you update, everything stays as you had it; choose **Show only widgets** from the same icon to get the new way.
- **A warning before every widget you add**, with what it can do. Updates that want more ask again.
- **Marketplace terms of service**, shown the first time you open it. Nothing is loaded from the internet until you agree.
- **Share widgets with a code.** Copy a widget as text, paste it in a chat, and the other person adds it with **Add a share code…**. Or save it as a file. The marketplace no longer sends people to GitHub.
- New in the marketplace: **Catch the star**, a 30-second game.

## 3.5.0

- **Every widget is redrawn to look like it belongs on a Mac.** Solid cards with smooth corners, big clear numbers, and lots of space, in light and dark: clock, calendar, weather, notes, to-do, music, system, network, GitHub, focus, countdown, today, quote, photos, quick settings and game stats.
  - This is the new default. **To go back**: Settings › Widgets › Widget style › **Glass** or **Liquid glass**, for all widgets, or right-click one › Style. If you picked your own photos for the clock, the clock keeps its Glass look and your photos.
  - The cards use a new typeface, *GlassDesk Sans*, made from [Inter](https://github.com/rsms/inter) (free, SIL Open Font License). Hebrew, Chinese and Japanese text uses the Windows fonts.
- **Write your own widgets with code.** Settings › Widgets › Code editor, or tray icon › Widgets.
  - A small language that looks like JavaScript, with the code on the left and your widget on the right. It changes as you type, and you can click it.
  - Text, shapes, rings, bars, charts, icons, gradients, buttons, the time in 24 cities, CPU, memory, weather, music, data from the internet, and a memory that survives a restart. Every function is explained in the editor: click one to add it.
  - A mistake turns its line red and says what's wrong in plain words.
  - Five examples to start from, and a [full guide](docs/WIDGET-CODE.md).
- **The widget marketplace.** Settings › Widgets, or right-click any widget › **Get more widgets**. Add a widget with one click, and hide, update or remove it the same way.
  - 14 widgets to begin with: World clock, Moon, Year in dots, Habits, Water, Crypto prices, Exchange rates, Top tech stories, PC rings, Tic-tac-toe, Stopwatch, Word clock, Dice and Now playing mini. They're built in, so they work offline too.
- **Safe to try.** A widget written in code runs in GlassDesk's own sandbox. It can't see your files, start programs, or stop GlassDesk from working (endless loops and widgets that eat memory are stopped).
  - It can only reach the sites in its list, over https, and never anything on your home network.
  - You see what a widget can do **before** you add it. If an update wants more, you're asked again.
  - Every file from the marketplace must match its checksum, or it isn't used.
- Widget Studio shows the new cards.

## 3.4.0

Windows 3.3.0 and 3.3.1 never had a release of their own, so this update also brings them: the new dock, minimized windows in the dock, fences and folders that fan out, the new Applications window and liquid glass everywhere (see 3.3.1 and 3.3.0 below).

- **Widget Studio: make your own widgets.** Open it from Settings › Widgets, the tray menu, Spotlight ("widget studio") or right-click any widget › New widget.
  - **Drag blocks onto a glass panel**: text, the time, the date, a clock face, a number, a ring, a bar, a countdown, the weather, what's playing, an icon, a shape, a picture and a button. Your wallpaper is behind it, so it looks the way it will on the desktop.
  - **Move and resize** blocks with the mouse. They snap to the edges and the middle of the widget and of the other blocks, with pink guide lines (hold Alt to turn snapping off, Shift to move in a straight line). Arrow keys nudge, Ctrl+D duplicates, Delete removes, Ctrl+Z / Ctrl+Y undo and redo, Ctrl+S saves. Double-click a text block to type in it, and right-click a block to bring it to the front or send it to the back.
  - **Every block has its settings** on the right: text, size, bold, alignment, 13 colors or any color, opacity, what a ring or bar shows (CPU, memory, battery, disk, or how far into the day, week, month or year), the date format, the icon, the corners…
  - **Rings, bars and numbers are live**, and so are the time, the clock face, the countdown, the weather and the song that's playing.
  - **Buttons** open an app, a file, a folder or a web page. A music block plays and pauses when you click it.
  - **Start from a ready-made one**: Big clock, PC at a glance, Countdown, Quick links, Day progress, Now playing.
  - **Put on desktop**: your widget is a real GlassDesk widget. You can move it, resize it, stack it, roll it up and give it the liquid glass style. Right-click it › Edit in Widget Studio, Duplicate, Export or Delete.
- **Share widgets**: Export saves a `.glasswidget` file with its pictures inside. Import (or drop the file on Widget Studio) adds one someone else made.
  - **Safe to share**: a widget can't run code. It only shows things, and its buttons can only open an app, a file, a folder or a web page.
  - Before you add a shared widget, GlassDesk shows what its buttons open. Each button asks once before it opens anything the first time.
- **Drop pictures from File Explorer** onto Widget Studio to add them as Picture blocks.
- **Settings › Widgets › Make your own** lists the widgets you made, with Edit and a switch to show or hide each one.
- Your widgets are saved in `%AppData%\GlassDesk\widgets`.

## Linux 3.3.1

- **Fixed: GlassDesk said it needed Python and GTK when they were already installed** ([#58](https://github.com/Stapc-svg/GlassDesk/issues/58), thanks @ChrisJAtlas for the diagnosis and the fix). If another Python came first in your PATH (Homebrew/Linuxbrew, pyenv, Conda…) and it had no GTK, the launcher gave up instead of using the system's Python. It also only knew Python versions up to 3.13. This affected the AppImage, the .deb and the tar.gz, which all use the same launcher.
  - Now it tries your default `python3` first, then the system's own (`/usr/bin/python3`…), then every `python3.N` it can find, newest first, and uses the first one that has GTK. No version list to keep up to date.
  - If none works, the message lists the Pythons it tried. `GLASSDESK_PYTHON=/path/to/python3` picks one yourself.
  - `install.sh` (tar.gz) uses the same search, so it no longer tries to install GTK that is already there.

## Linux 3.3.0

Everything GlassDesk for Windows got from 2.3 to 3.3.1, now on Linux (rebuilt in Python and GTK, no Windows code):

**The dock**
- **Liquid glass**, like the macOS 26 dock and GlassDesk 3.3 for Windows: clear in the middle (your windows show through), with a rim that bends your wallpaper like a thick lens and catches the light. Frosted, Dark, Light and Solid glass too; on KDE Plasma those use KWin's own blur (real glass).
- Quick, springy **magnification**, the launch **bounce**, one dot under open apps, a glass name label and a soft plate under the icon you point at.
- **Your apps, then the apps that are open.** Click an app to open it or go to its window; the app in front minimizes. Point at an open app for **live pictures of its windows** (click one to go to it, × to close it).
- **Minimized windows go into the dock**, next to the Trash, as a small picture with the app's icon on the corner.
- **Folders and fences fan out** (or open as a grid): click to open a file, drag a file out, drop files in. Right-click a fence › **Put in the dock**.
- **Trash** (full or empty, drop files on it, Empty Trash), drop files on an app to open them with it, on a folder to move them there. Drop a program (.desktop) or a folder between icons to keep it.
- Drag icons to move them, drag one off the dock to remove it. Right-click › Add separator after this.
- **Docks for each moment** (Work, Games…): scroll on the dock to switch. Export and import them as a `.glassdock` file.
- **Icon colors** (Default, Dark, Clear, Tinted, Color glass, Mono, Vivid, Pastel), **icon packs** (folders in `~/.config/glassdesk/icons`, Mac names work) and Mac-style tiles.
- Bottom, left or right; always, smart (hides when a window needs the room) or until you point at the edge; it steps aside for full screen apps. Maximized windows stop above it.
- Your desktop's own panel can auto-hide while the dock is on (KDE Plasma panels, the Ubuntu Dock), and comes back as it was.

**The top bar, Control Center and widgets**
- A top bar like a Mac's menu bar: the GlassDesk menu (Settings, Restart GlassDesk, Sleep, Restart, Shut Down, Lock Screen), the app in front and its window, and on the right network speed (off by default), Task Manager, battery (three styles), Wi-Fi, sound (scroll to change the volume), Control Center, Spotlight and the clock. Right-click it to choose what it shows.
- **Control Center**: Wi-Fi, Bluetooth, keep awake, dark mode, Focus, screenshot, brightness, sound and what's playing.
- **Wi-Fi**: the networks around you, strongest first; click one to connect (NetworkManager).
- **Task Manager**: CPU, memory and the apps using the most memory.
- **Widget panel**: click the clock and your widgets slide in on glass at the right.

**Spotlight and Applications**
- **Spotlight** (Super + Space, or Ctrl + Shift + Space): a glass search pill with Apps, Files, Actions and Clipboard buttons. Apps, your desktop, your folders and recent files, GlassDesk and system actions, math and web search.
- **Applications** (Ctrl + Alt + L, or the grid icon in the dock): every app in a glass window, with search, category chips, arrow keys and Tab, a right-click menu, and drag an app onto the dock to keep it.

**More of the Mac**
- **Hot corners**: the window overview, Applications, Spotlight, the desktop, the widget panel or Control Center.
- **Window overview** (Ctrl + Alt + ↑) opens your desktop's own (GNOME Activities, KDE Overview).
- **Super + `** goes to the next window of the same app.
- **Rounded screen corners**, **light and dark wallpapers** that follow dark mode, and a **Game Mode** banner.
- **Light mode**: no glass, no magnifying, no animations while a game or a full screen app is in front, or while the PC is busy.
- **New Settings, like macOS System Settings**: a sidebar with colored icons, search, back and forward, and new pages (Glass, Dock, Menu Bar, Spotlight & Launchpad, Desktop & Windows, Energy). **One glass look** changes the dock, the top bar, the panels, Spotlight and your widgets together.
- **“How's GlassDesk going?”**: asked once, after two days. Nothing is sent by itself; “Send on GitHub” opens an issue you can read first.
- Commands for your own shortcuts (they work on Wayland too): `glassdesk --spotlight`, `--apps`, `--control-center`, `--widgets`, `--overview`, and `--restore` (gives back the desktop icons and your desktop's panel).
- People who update are asked once whether they want the dock and the top bar.

**On Wayland** GlassDesk runs through XWayland, so the dock sees the open windows of apps that run through XWayland. Other open apps still get their dot, and clicking them brings them up. Global keys work while a GlassDesk window or an XWayland app has the focus; use the commands above for keys that always work.

## Linux 2.2.3

- **Fixed: clicking a theme in Settings › Appearance did nothing** ([#54](https://github.com/Stapc-svg/GlassDesk/issues/54), thanks @ChrisJAtlas for finding the cause). The theme cards waited for a mouse-button release that the gallery around them had already taken. Now the gallery itself picks the theme, with one click (or Enter), and the light outline still follows the mouse.
- **The see-through Settings window can be turned off** ([#55](https://github.com/Stapc-svg/GlassDesk/issues/55)). On KDE Plasma with Wayland it could draw wrongly. Settings › Appearance › Glass › **See-through Settings window**: it starts off in Wayland sessions and on everywhere else, and Settings reopens right away when you switch it.

## 3.3.1 (released with 3.4.0)

- **Liquid glass everywhere**: the top bar, Control Center, Spotlight, Launchpad, the widget panel and the dock's popups (window previews, stacks) are now clear liquid glass like the dock: no blur, a light tint so text reads, and edges that bend what's behind them, your windows too. The top bar's bottom edge bends what's under it.
  - It's the "Liquid glass" look in Settings › Glass (the usual one). Frosted and Dark glass still blur.
  - One copying thread serves every piece of glass at once (on strong PCs, one DirectX picture is cut up for all of them), and it only copies the thin strips around the glass, only while that glass is showing.
  - The dock's popups take one copy when they open (they're only open for a moment).

## 3.3.0 (released with 3.4.0)

- **A new dock, rebuilt from scratch like the macOS 26 dock.**
  - **Liquid glass** (the usual look): clear, no blur. You see straight through the middle, and the rim bends what is behind it like a thick lens, with light catching the edges. It bends **everything on screen**, your windows too: GlassDesk keeps a copy of the thin strip of screen around the dock and takes the dock itself back out of it. (Settings › Glass › What the liquid glass bends: "Wallpaper only" never copies the screen.)
  - **Frosted, Dark and Light glass**: the same rim over Windows' own smooth blur.
  - **DirectX on strong PCs**: GlassDesk checks your graphics card. On a strong PC (3 GB or more of video memory, 4+ CPU cores) the graphics card hands over the picture behind the dock (DirectX desktop duplication, only when the screen changed) and blurs the glass. Other PCs use the normal way. Settings › Glass › Graphics: Automatic, DirectX or Standard. If DirectX ever crashes GlassDesk, it turns itself off.
  - **Faster animations**: magnifying, icons appearing, hiding and showing the dock all move quicker, with the macOS launch bounce.
  - One small dot under open apps, a glass name label above the icon you point at, a soft plate under it, and the icon goes darker while you click it.
  - The old Tahoe / Sequoia / Leopard dock looks and the glass bulge are gone (the top bar keeps its themes).
- **Minimized windows go into the dock**, like macOS: next to the Recycle Bin, as a small live picture with the app's icon on the corner. Click it to bring the window back; right-click to close it. (Settings › Dock › Minimize windows into the dock.)
- **Fences and folders fan out**: click a fence or a folder in the dock and its files rise above it in an arc, newest at the bottom, each with its name on a dark pill. On top: **Open in File Explorer** for a folder, **Back to the desktop** for a fence (or "N more…" when it has more files than fit). Click to open, drag a file out, drop files on the fan to put them in. Settings › Dock › Folders and fences open as: Fan or Grid.
- **A new Launchpad: "Applications"**, like the Apps view of macOS 26. A glass window in the middle of the screen instead of the whole screen: type to search, category chips (Productivity, Creativity, Utilities, Developer Tools, Entertainment, Social, Games, Other), a smoothly scrolling grid, arrow keys and Tab, a right-click menu, and drag an app onto the dock to keep it. The old Launchpad folders are gone.

## 3.2.6

- **Fixed: the Recycle Bin icon didn't change after emptying it** (or after deleting something):
  - GlassDesk stopped checking the bin while "full screen", and since the Windows taskbar is hidden, an ordinary maximized window (like File Explorer, where you empty the bin) counted as full screen. The bin is now checked all the time, and right away when GlassDesk wakes up again.
  - With the dock but no fences, the "the bin just changed" notice had no window to arrive at and was lost. It now reaches the dock or the top bar.
  - Emptying from the dock's menu checks again a moment later, once Windows has finished.
  - Icon packs: a pack's "Trash Full" and "Trash Empty" pictures are used; with only one trash picture, sheets of paper peek out of it when the bin is full.
  - Windows' own bin icon is now big and sharp (256 px) instead of a small one stretched up.

## 3.2.5

- **"How's GlassDesk going?"**: asked once ever, a few minutes in, after you've had GlassDesk for at least two days (never during a game). How you use it (pick any), a 1–5 star rating, and a few words on how it helps you or what to add. GlassDesk has no server, so nothing is sent by itself: **Send on GitHub** opens a GitHub issue already filled in with your answers, which you can read and change before you post it. There's also a link to star GlassDesk on GitHub.
- **New GitHub page** (README): what's new in 3.2 with screenshots, and an honest note about the false antivirus alarm (#46).

## 3.2.4

- **New Settings, like macOS System Settings**: a search field at the top, GlassDesk's card, and a sidebar of pages with colored icons, in groups. Back and forward buttons at the top of every page.
  - **General**, **Appearance**, **Glass**
  - **Widgets**, **Organizer**
  - **Dock**, **Menu Bar**, **Spotlight & Launchpad**, **Desktop & Windows**
  - **Energy**, **About**
  The Dock page used to hold almost everything; now each thing has its own page.
- **Search**: type any word (dock, battery, Wi-Fi, glass…) and every matching setting is listed, with a button to go there.
- **One glass look for everything** (Settings › Glass): Liquid glass, Frosted, Dark glass, Leopard or Solid changes the dock, the top bar, Control Center, Spotlight, Launchpad and your desktop widgets together. Real glass, DirectX glass and Transparency are on the same page.
- **Appearance**: Auto, Light and Dark as pictures, like the Mac.

## 3.2.3

- **The Windows key opens Launchpad** instead of the Start menu, like a Mac. Press it again to close Launchpad. GlassDesk notices the Start menu coming up (the same window notice screen readers use, no keyboard hook) and puts Launchpad in front of it, so the Start menu may flash for a moment. Turn it off in Settings › Dock › "Windows key opens Launchpad". The real Start menu is still there: right-click Start in the dock.

## 3.2.2

- **Fixed: Spotlight, Launchpad, Control Center and the widget panel closed right after opening.** The glass window under them was made "always on top" in a way that also made it the active window for a moment, and every panel thinks another active window means you clicked somewhere else. Now:
  - the glass windows (and the Game Mode banner and screen corners) stay on top without ever becoming the active window;
  - panels close only when another program really comes to the front, never because of one of GlassDesk's own windows;
  - a glass window that was closed is made again instead of failing over and over.

## 3.2.1

- **Everything is real glass**: like the dock and Control Center, Windows itself now blurs what's behind (your windows too, not just the wallpaper) under:
  - the **top bar**
  - **Spotlight** (the search field, its buttons and the results)
  - the **widget panel**
  - **Launchpad** (the whole screen, like a Mac)
  - the **Game Mode** banner
  With DirectX glass on (Settings › Dock), all of them get it. GlassDesk still never takes a picture of the screen. The Black look and the Leopard theme stay solid.

## 3.2

More of the Mac, with ideas from WacOS build-69 (no WacOS code, and nothing that brings the antivirus warnings back).

**Menu bar and Control Center**
- **Restart GlassDesk**: in the GlassDesk menu (click the logo at the top left). Restarts only GlassDesk (dock, top bar, desktop), not the PC.
- **Wi-Fi list**: click the Wi-Fi icon for the networks around you, strongest first, with signal and lock. Click a saved one to connect; for a new one Windows asks for the password. Right-click for Wi-Fi settings.
- **Network speed** next to the other icons: upload and download. Off by default (right-click the top bar › Show › Network speed).
- **Battery styles**: icon and number, icon only, or the number inside a bigger battery that fills in proportion (right-click the top bar › Battery).
- **Scroll over the sound icon** to change the volume.

**Dock and Launchpad**
- **Your own separators**: right-click any app in the dock › Add separator after this.
- **Launchpad: drag an app onto the dock** to keep it there.
- **Launchpad folders**: drag an app onto another app to make a folder (with a 2 × 2 preview of its apps). Click it to open, right-click to rename or ungroup. Drag apps between others to put them in your own order. Right-click › Sort A to Z puts the order back.
- **Recent files**: right-click a folder in the dock (like Downloads) and its newest files are at the top.

**Windows and desktop**
- **Rounded screen corners**: small, medium or large, on every screen, like a Mac's display. They don't show up in screenshots. Off by default.
- **Win + `** goes to the next window of the app in front, like Cmd + ` on a Mac.
- **Light and dark wallpapers**: pick one of each and Windows' wallpaper follows light and dark mode by itself.
- **Game Mode banner**: a small "Game Mode on" note for a few seconds when a game comes to the front (can be turned off).

The window and desktop ones are in Settings › Dock › Mac features.

## 3.1.2

- **DirectX glass (for strong PCs)**: a new switch in Settings › Dock. Windows' composition engine, which runs on DirectX on your graphics card, takes what is behind the dock and Control Center, blurs it more and makes its colors much richer, like the glass on a Mac. GlassDesk still never sees what's behind it (no screenshots). Off by default because it uses more of the graphics card.
  - If it can't run on your PC (older Windows 10, for example), the normal Windows blur is used instead.
  - If it ever makes GlassDesk close, it turns itself off the next time GlassDesk starts.

## 3.1.1

- **Fixed: desktop icons missing after uninstalling GlassDesk (issue #48).** GlassDesk hides the normal Windows desktop icons (its fences replace them) using Windows' own "Show desktop icons" switch, which Windows remembers. If GlassDesk was closed by a restart or shutdown, or wasn't running when you uninstalled it, the switch could stay off. Now:
  - Uninstalling turns the desktop icons back on and puts the taskbar back, whether GlassDesk is running or not.
  - When Windows shuts down or restarts, GlassDesk gives the icons and the taskbar back first (it hides them again when it starts).
  - `GlassDesk.exe --restore` does the same by hand.

## 3.1

GlassDesk 3.1 brings the 3.1.0 – 3.2.10 test builds together in one release. More of the Mac, with ideas taken from WacOS (no code copied):

**New Mac features**
- **Launchpad**: all your apps as big icons on frosted glass over the whole screen, page by page. Type to find one, Enter to open. Ctrl + Alt + L, or click Start in the dock (right-click it for the Windows Start menu).
- **Mission Control**: every open window side by side as a live picture; minimized windows show their last picture. Click one to go to it, hover for a close button. Ctrl + Alt + ↑. Windows fly in from where they are and back when it closes.
- **Control Center**: click the switches icon in the top bar for Wi-Fi and Bluetooth (real on/off), dark mode, keep awake, focus, screenshot, brightness, sound and music. It pops out of the top bar with a spring.
- **Widget panel**: click the clock in the top bar and your widgets slide in on a glass panel at the right.
- **Hot corners**: push the mouse into a corner for Mission Control, Launchpad, Spotlight, the desktop, the widget panel or Control Center. Off by default.
- **Mac themes** for the dock and the top bar: Tahoe, Sequoia and Leopard (a 3D glass shelf).
- **Five more languages**: German, French, Portuguese, Japanese and Hebrew.

**A new dock**
- **Real glass**: Windows itself blurs whatever is behind the dock and Control Center (the Start menu's blur), with a see-through tint, light along the top and a bright rim. GlassDesk never takes a picture of the screen.
- **Dock color**: right-click the dock › Dock color, or Settings › Dock. Automatic, 12 ready colors or any color you pick.
- **Icons that change color by themselves**: "Automatic" (dark icons when Windows is dark) and "Tinted from wallpaper".
- **Glow in each icon's color**: the dots under open apps and the light under the icon you point at take the icon's own color.
- **Minimized windows show their last picture** in the dock's window preview.
- **Smoother**: icons follow the mouse closely, and popups open only when you stop on something.
- **The Windows taskbar stays invisible** while the dock is on (Windows' own auto-hide, kept down by GlassDesk).

**Start with Windows**
- A button in Settings › General puts GlassDesk in your Startup apps (a normal Startup-folder shortcut) or takes it out.

**Safer for antivirus apps (issue #46)**
- No screenshots, no reading the clipboard in the background, no registry Run key, no watching the mouse buttons, no pretending to press keys (music buttons send Windows media commands), and "End task" is gone from the top bar.

## 3.0.0

GlassDesk 3.0 brings everything built in the 2.3 – 2.5.9 test builds together in one release:

- **The GlassDesk dock**: apps, open windows with live previews, fences, folders, groups and widgets in a glass bar. Drag and drop everything, magnify, docks for each moment (Work, Games…), backup and restore. Rescue key Ctrl + Alt + X.
- **Live liquid glass** on the dock, the top bar, Spotlight and the dock's popups, with a lens bulge under the icon you point at.
- **Top bar** like a Mac: the app in front, your background apps, Task Manager, battery, Wi-Fi, volume, clock and a notch. Right-click it to change it.
- **Spotlight (Win + Space)**: apps, files, settings, actions, math, clipboard and web search.
- **Icon packs and icon colors**: Default, Dark, Clear, Tinted, Color glass, Mono, Vivid and Pastel, for apps and widgets.
- **Widgets in the dock** that pop up their full version, live and clickable.
- **Light mode** for games, full screen and a busy PC: no glass, no blur, no animations.
- **A smooth 60 fps dock**, the Windows taskbar hidden for you, and a "Good to know" page.

The test builds, in detail:

### Test build 2.5.9

- **Smooth 60 fps dock**: every icon, widget, fence and group is now drawn once into a ready picture about as big as it shows (with its shadow and icon color), and each frame only copies them with a fast filter. Drawing a frame went from about 18 ms to about 2–3 ms on the test machine (60 fps needs under 16 ms). While the dock moves, it also asks Windows for exact 1 ms timing, so frames come evenly instead of every 15 or 31 ms.
- **More icon colors**: Color glass (see-through, in the icon's own colors), Mono, Vivid and Pastel, next to Default, Dark, Clear and Tinted.
- **Icon packs to choose from**: every folder in GlassDesk's icons folder is a pack (right-click the dock › Icon pack, or Settings › Dock). Packs can have sub-folders. Better matching for macOS 26 icon names (Apps, System Settings, System Information, Console, Screen Sharing, iPhone Mirroring, Passwords, Archive Utility…).

### Test build 2.5.8

- **No white outline on the dock**: the bright white edge, the glint and the white sheen on top are gone. "Glass edge" now draws only a faint line (turn it off in Settings › Dock for none at all).
- **Sizes for apps, the Start button and widgets**: "Icon size" is now "Dock size", and under it apps, the Start button and widgets each have their own size (40–100% of the dock size). Smaller ones sit in the middle of the dock.

### Test build 2.5.7

- **Light mode when the PC is busy** (on by default): when the CPU is at 30% or more and memory at 50% or more for 3 seconds, the dock and the top bar switch to light mode (no glass, no blur, no animations). They go back once it stays calmer for 8 seconds, so it doesn't flicker. Both numbers can be changed in Settings › Dock.
- **Liquid glass bulge**: under the icon you point at, the dock's glass swells like a lens; what's behind it shows bigger, with its own bright rim.
- **Good to know**: one page with the keys and tricks (rescue key, Spotlight, peek, drag, point, right-click, scroll, light mode). Right-click the dock or the top bar › Good to know, or Settings › Dock.

### Test build 2.5.6

- **The top bar steps aside in full screen**: a browser or video in full screen (F11, YouTube…) and full screen games now hide it, and it comes back when you leave full screen. Before, it only listened for Windows' own full screen message, which browsers often don't send.
- **Light mode for games and full screen** (on by default, Settings › Dock): when a game (from Steam, Epic, Xbox, Riot, Roblox, a Games folder…) or anything full screen is in front, the dock and the top bar copy and blur nothing, have no glass and no animations (no magnify, no pop-ins), and window previews don't take a picture of the screen. Everything goes back to normal when you switch away.

### Test build 2.5.5

- **Widgets in the dock pop up like fences**: point at a widget in the dock and its full desktop version opens above it, live: the weather with the hourly forecast, the big clock, CPU, memory, disks and battery, the music player… Its buttons work there too (play, pause, next, the focus timer). "To desktop" puts the widget back on the desktop.

### Test build 2.5.4

- **Fence popups from the dock have no black corners**: Windows 11 rounds the window's corners less than GlassDesk did, so the corners showed dark. The glass now fills the whole popup and its bright edge follows Windows' corner. Same for window previews.
- **Spotlight shows apps like the dock**: your icon pack, the Mac-style tiles and your icon colors (Dark, Clear, Tinted). With tinted icons the selected row and the buttons take your tint color too.

### Test build 2.5.3

- **Widgets take the icon colors too**: with Dark, Clear or Tinted icons, the clock, date, weather, CPU, network, battery, timer and music widgets (and fences and groups) get the same look. They still update live.
- **Stacked fences go into the dock whole**: dragging a stack of fences (tabs) onto the dock puts every fence of the stack in it, side by side. A stack that came in with only one fence before is completed when GlassDesk starts.

### Test build 2.5.2

- **Task Manager in the top bar**: click the little activity icon for CPU and memory, the apps using the most memory (switch to one or end it), Task Manager and startup apps. Right-click it to open Task Manager straight away.
- **Background apps show once each**: Windows keeps an entry for every version an app ever had (WhatsApp, Roblox…), so they showed many times. Now one per app, with a proper name ("WhatsApp", not "WhatsApp.Root").
- **Window previews**: the glass no longer pulls a band of what's outside into the left and right edges; big panels only get a hint of bending.

### Test build 2.5.1

- **Right-click on the dock** opens the menu above the dock, never under it, and the app's name bubble hides while the menu is open.
- **No more duplicate apps**: File Explorer pinned to the taskbar no longer shows up twice (its shortcut has no program in it, so it is now matched by name). Doubles already in your dock are removed once.
- **Real glass in the window previews and stacks**: like Spotlight, they show what is really behind them (apps too), not a blurred wallpaper.
- **No more smeared icons in the dock's glass**: when Windows includes the dock itself in the copy of the screen, the dock's own picture is taken back out before blurring, so the glass shows only what is behind it.
- **Icon colors like macOS**: Default, Dark, Clear and Tinted with 8 colors or your own (right-click the dock › Icon colors, or Settings › Dock).
- **Background apps in the top bar**: the apps by the Windows clock (Discord, Steam, OneDrive…) that are running now. Click one to open it, right-click to hide it. Extra ones go in a "more" list.
- **Change the top bar**: right-click it (or Settings › Dock › Top bar) for its look (like the dock, dark, light, clear or black), what it shows, the notch and its height.

### Test build 2.5.0

- **Live liquid glass.** The dock, the menu bar and Spotlight are now real liquid glass: they show what is behind them right now (apps too), blurred, with richer colors (about 1.4x, Apple's recipe), and bent near the rounded edge like a thick lens, with a faint rainbow and a bright hairline rim. It updates a few times a second and only redraws when something behind changed.
- **Smoother dock.** It draws straight into the window's memory (no extra copy per frame), so magnification and sliding are smoother and lighter.
- **Turning the dock on:** first the Windows taskbar goes away, then the dock appears at the very bottom of the screen. "Hide" is now the default for the taskbar.
- **Spotlight (Win + Space):** a glass search pill with four round buttons (Apps, Files, Actions, Clipboard). Find apps, desktop and recent files, Windows settings and GlassDesk commands, do quick math, or search the web. If Windows keeps Win + Space for itself, Spotlight uses Ctrl + Shift + Space (Settings › Dock shows which). Also in the menu bar (magnifier) and the tray menu.
- **Icon packs work with Windows apps:** pictures named like Mac apps are matched to their Windows counterparts (Finder → File Explorer, Launchpad → Start, Terminal, Activity Monitor → Task Manager, App Store → Microsoft Store, Mail → Outlook, Safari → your browser…). A folder named "icons" in GlassDesk's settings folder is used automatically, and those icons are shown as they are, without an extra tile.

### Test build 2.4.3

- **Settings › Dock is easier to understand:** every choice now shows a small picture of what it does: where the dock goes, when it shows, the Windows taskbar, the 7 looks, the hover effects and the notch. A "How to use the dock" strip at the top shows the 4 things to know.

### Test build 2.4.2

- Fixed: the menu bar showed only an empty blurred strip. Its glass window covered it; the bar now always stays on top of its glass (the dock too).
- Fixed: Windows 11 kept bringing the taskbar back. With "Hide" or "Auto-hide" chosen, GlassDesk checks once a second and puts it away again.

### Test build 2.4.1

- **Much lighter on the PC.** The dock's glass used Windows' acrylic, which made the whole system lag on some PCs; it now uses plain blur and moves the glass only a few times a second while icons animate. App tiles are drawn once and reused, and slow PCs get 30 frames a second instead of 60. Low power mode turns the real blur off.
- **A menu bar like a Mac:** the GlassDesk mark, the app in front in bold with its window title, and small icons on the right (battery, Wi-Fi, volume, quick settings) next to the date and time.
- **Notch settings** (Settings › Dock › Menu bar and notch): a notch hanging from the top, a floating pill, or none, and choose what it shows: CPU, memory, network speed and now playing.

### Test build 2.4.0

- **Menu bar** at the top of the screen (with the dock): the app in front, a curved island with CPU and memory rings, network speed, battery, volume and the clock. Click parts of it to open Task Manager, sound, network, battery or the clock. Settings › Dock › Menu bar.
- **A dock for each moment.** Make docks like Work, Study and Games, each with its own apps, fences and widgets. Scroll the mouse wheel on the dock to switch (its name shows for a moment), or right-click › Docks.
- **Backup:** export your docks to a .glassdock file and import them on another PC.
- Deleting a dock asks first; fences follow the dock they are in.

### Test build 2.3.3

- **Fixed: the dock didn't start after updating to 2.3.1/2.3.2** (it crashed while adding your taskbar apps), so the glass and blur never showed. It starts again, and your taskbar apps are added.
- **Stronger glass:** the dock uses Windows' acrylic, the frosted glass of the Start menu (plain blur on older Windows 10).
- **Mac-style icons:** every app icon sits on the same glossy rounded tile tinted with its own color; square logos get rounded corners (Settings › Dock › Mac-style icons).
- Fixed weather failing with "Block length does not match".

### Test build 2.3.2

- **Real glass behind the dock.** Windows now blurs whatever is behind the dock, including open apps, not just a copy of the wallpaper (Settings › Dock › Real blur, on by default; Dark and Light looks stay solid).
- **Nicer icons and widgets.** Every icon gets a soft shadow; widget tiles get a glossy finish. The clock has numbers and a red second hand, weather shows a sky with sun glow or stars, CPU and memory show as rings, battery as a battery.
- **Your own icons.** Right-click an app, folder or the Recycle Bin › Change icon… to use any PNG, ICO or JPG. Or pick an icon pack folder in Settings › Dock › Icon pack: pictures named like your apps (chrome.png, spotify.png, trash.png…) are used automatically.

### Test build 2.3.1

- **The Windows taskbar hides by itself while the dock is on** (Settings › Dock › Windows taskbar: Auto-hide, Hide or Keep). It no longer slides up over the dock while you use the dock.
- **Your taskbar apps are in the dock.** The apps pinned to the Windows taskbar are added to the dock once (and Settings › Dock › Taskbar apps adds them again). GlassDesk's own windows, like Settings, now show in the dock too.
- **Point at a folder, fence or group to open it**, no click needed. It rises out of the dock with a short animation and closes when the mouse leaves. Clicking a folder opens it in File Explorer.

### Test build 2.3.0

- **The GlassDesk dock (Windows).** A glass bar at the bottom, left or right of the screen with your apps, the apps that are open, fences, folders, widgets and the Recycle Bin. Icons grow under the mouse like on a Mac (or grow, bounce, or stay still). Settings › Dock, or right-click the dock.
- **Open apps and live previews.** Open apps get dots under their icon; apps you didn't pin show up after yours. Point at an open app to see live pictures of its windows with their titles; click one to switch to it, or close / minimize it from there. Scroll for more windows, Esc to close. A player that is playing music gets play / pause / next buttons in its preview. Clicking the app that's in front minimizes it, like the taskbar.
- **Fences in the dock.** Drag a fence by its title onto the dock (or right-click it › Put in the dock). Click it in the dock to open it; drop files on it to put them in; drag it off the dock to put it back on the desktop.
- **Groups, folders and drag and drop.** Hold one app over another to group them. Click a folder (Downloads is there from the start) to see its newest files. Drop files on an app to open them with it, on a folder to move them, on the Recycle Bin to delete them, or between icons to pin programs and folders.
- **Widgets in the dock:** clock, date, weather, CPU and memory, network speed, battery, focus timer and now playing. Drag a desktop widget onto the dock to move it there.
- **7 looks** (follow Windows, frosted glass, clear, dark, light, midnight, aurora), with tint, corners, icon size, magnification, edge and shine.
- **When it shows:** always (maximized windows stop above it), smart (hides while a window needs the space) or auto-hide. It also hides during full-screen games and videos. It can replace the Windows taskbar if you want.
- **Rescue key: Ctrl + Alt + X.** If anything looks wrong, it turns the dock off, brings the Windows taskbar back and puts every fence and widget back on the screen. The taskbar also comes back if GlassDesk closes or crashes.
- New installs start with the dock on. People who update get asked once whether they want it.
- Spanish, Russian and Chinese for everything new.
- Also includes the 2.2.2 fence scrollbar fix.

## 2.2.2

- **Fixed: the scrollbar in a fence couldn't be grabbed** ([#37](https://github.com/Stapc-svg/GlassDesk/issues/37), thanks @hoffulysse-lab). It was drawn on the fence's resize edge, so grabbing it resized the fence instead. It now sits just inside the edge, gets wider when the mouse is on it, can be dragged, and clicking the track jumps there. Windows and Linux.

## 2.2.1

- **Small, Medium and Large widgets, like on an iPhone.** Right-click a widget and pick a size. Weather, Calendar and Clock get their own layout for each size: Small shows the basics, Medium adds the next hours or the month, Large shows everything. Other widgets get smaller or bigger. Fences get the same three sizes from their right-click menu: Small (2 × 2 icons), Medium (4 × 2) and Large (4 × 4).
- **Proper Windows file details.** GlassDesk.exe now shows its real version, publisher and copyright in Properties › Details, and has a standard Windows app manifest. Missing details made a few antivirus scanners suspicious of it.
- **Every release is scanned on VirusTotal**, and the result is added to the release notes.
- **Linux gets 2.2:** double-click to hide everything, peek (Ctrl + Alt + Space), the Quick settings and Game stats widgets, smart cleanup, what's new after updates, and Small / Medium / Large widgets and fences.

## 2.2.0

- **Double-click to hide everything.** Double-click an empty spot on the desktop and every fence, widget and desktop icon fades away, for a clean wallpaper in screenshots or video calls. Double-click again to bring it all back. (Settings › General › Behavior.)
- **Peek at your desktop (Ctrl + Alt + Space).** Your fences and widgets come up on top of your open apps, with the apps dimmed behind them. Open a file, press Esc, click outside or press the shortcut again and they go back behind your windows.
- **Quick settings widget.** Volume and brightness sliders, and Wi-Fi, Bluetooth, dark mode and mute buttons, right on the desktop. Scroll over it to change the volume. Brightness works on laptop screens and on monitors that allow it (DDC/CI).
- **Game stats widget.** Graphics card load (any NVIDIA, AMD or Intel GPU, the same numbers as Task Manager), graphics memory, CPU, a load graph, and the PC's temperature. NVIDIA cards also show GPU temperature and fan speed. Off by default: turn it on in Settings › Widgets.
- **What's new after every update.** When GlassDesk updates, people who already used it see a window with what's new since the version they had. New users get the welcome screen instead. Settings › About › What's new shows it again.
- **Important updates pop up.** GlassDesk now looks for updates three times a day. If a release's title says "important update", its window opens straight away instead of a quiet notification, and it can't be skipped.
- **Smart cleanup — only when you say yes.** GlassDesk can find old screenshots, installers you downloaded weeks ago, desktop files you haven't opened in two months and huge old downloads. Nothing moves until you look at the list and press **Tidy**. Files go to plain folders (Old screenshots, Old installers, Old desktop files), big files to the Recycle Bin, and **Undo** puts everything back. Tray menu › Tidy up old files…, or turn on a weekly reminder in Settings › Organizer › Smart cleanup.

## 2.1.1

- **No more false virus warnings.** Microsoft Defender and some other antivirus apps flagged 2.1.0 as malware. It wasn't: the music widget used a small hidden PowerShell script to read which song is playing, and antivirus apps treat hidden PowerShell scripts as suspicious. GlassDesk now reads the song and its cover itself, with no script and no extra program running. The music widget works the same as before.
- The old `music-helper.ps1` file is deleted from GlassDesk's settings folder the first time 2.1.1 runs.

## 2.1.0

- **Quick search in liquid glass.** When you use liquid glass, the search window (Ctrl + Alt + F) is liquid glass too, and every app sits on its own little lens of glass. While the list scrolls, the tiles use the plain look so scrolling stays smooth on slower PCs.
- **The real album cover in the music widget.** The cover of the song or video that's playing (Spotify, YouTube in your browser, any player) now shows as a square sleeve, with the vinyl record sliding out of it while it plays. Many apps send the cover a few seconds after the title, so GlassDesk now keeps checking for a few seconds instead of giving up straight away.
- **Your own clock photos.** Clock background › **My photos**, then pick a folder. The clock shows one of your pictures and changes to the next every 30 minutes. You can also right-click the clock › Choose my clock photos….
- **Roll up widgets.** Right-click any widget › **Roll up** shrinks it to a small bar with its name (the clock bar still shows the time). Click the bar to open it again. **Roll up all widgets** and **Expand all widgets** do every widget at once.

## 2.0.0

GlassDesk 2.0 brings together everything since 1.9:

- **Liquid glass:** real lens bending, frost and a thin rainbow edge. Choose Regular or Clear. Turning it on now warns you first that it uses more memory (about 100–200 MB).
- **A style for each widget** (Glass or Liquid glass), each with its own design: Notes, Reminders-style to-dos, Activity rings, gauges and more.
- **Live desktop preview and widget pictures in Settings,** and a **Widgets tab** in quick search.
- **Online calendar, every drive in System, game screenshot fences, the clipboard widget,** and Chinese, Spanish and Russian.
- **A new animated welcome screen** shows what's new: the logo pops in, the title slides in, the four cards rise one after another, and a light sweeps across each. It appears once after updating.

## 1.20.1

- **No white patch on liquid glass.** The light glint in the top-left corner and the brightening of the rim are gone, so the edges keep the wallpaper's own colors.

## 1.20.0

- **More realistic liquid glass.**
  - **Blur:** the glass is now frosted, most at the thick rounded rim and least in the flat middle, like real thick glass. **Regular** is frosted all over, like Apple's default glass; **Clear** stays sharp in the middle with soft, blurry edges.
  - **Curved distortion:** the bending now also leans toward the corners and is smoothed like the surface of a liquid. Straight lines in your wallpaper curve as they pass through the edge, instead of turning into straight stripes along the sides.
  - **No corner seams:** the diagonal crease that showed in the corners of each panel is gone.
- **Settings scrolls cleanly.** Scrolling in Settings could leave smeared, doubled rows (repeated labels). The page now redraws in one go on every scroll step.

## 1.19.0

- **Real liquid glass.** The glass now works like a thick, clear lens. Near the rounded edges you see what's just *outside* the panel, squeezed into the rim, the way a drop of water or Apple's Liquid Glass bends light. Before, it pulled from inside and mostly looked like a tinted box. Colors look a little richer through the glass, a thin rainbow fringe shows at the edges, and a small glint sits only where the rim faces the light (top left and bottom right), with no white frame.
- **Clearer glass.** Much less gray tint: the bending does the work. On bright or busy wallpapers, use Liquid glass type › **Regular**, which is softly frosted like Apple's default glass.
- **Removed** the mouse-following light and the melting bridges between panels.

## 1.18.0

Four ideas taken from Apple's Liquid Glass, rebuilt for Windows:

- **Regular and Clear liquid glass.** Settings › Appearance (or Widgets) › Liquid glass type. **Regular** bends a softly blurred picture and is a little frosted, so it's easier to read. **Clear** shows the most of your wallpaper.
- **The light follows your mouse.** As the mouse gets near a liquid glass panel, a bright light slides along the rim toward it, with a softer glint on the opposite side, like tilting an iPhone.
- **Press bounce and shimmer.** Clicking a liquid glass panel squishes it slightly, it springs back, and a band of light sweeps across it.
- **Panels melt together.** Liquid glass panels close to each other join with a liquid bridge: thin when they're a little apart, wide when they're almost touching. It follows live while you drag. Turn it off with "Melt nearby panels together".

## 1.17.3

- **Settings scrolls smoothly again.** The desktop preview and the widget pictures were redrawing every panel over and over, even while you scrolled. Now:
  - they pause while the page is scrolling,
  - they only update when they are on screen,
  - each panel's picture is reused until that panel actually changes,
  - and each widget picture is shrunk once and then just copied, instead of being scaled again on every scroll step.
- **Widget pictures work for widgets that are off.** Widgets you never turned on had no size yet, so their picture stayed empty. They are now drawn at their normal size, faded.

## 1.17.2

- **Liquid glass for everything.** Settings › Appearance › Glass style now has a fifth choice, **Liquid**. It turns every panel into clear liquid glass that bends the wallpaper at its edges, fences included. Before, Liquid glass could only be picked per widget, from right-click › Style.
- The last thin white line along the top edge of panels is gone too.

## 1.17.1

- **No more white borders.** The white line around every widget and fence is gone, in both the Glass and the Liquid glass styles. Liquid glass keeps its bent edges and only a soft shine inside the glass.

## 1.17.0

- **Real liquid glass.** The macOS style is now called **Liquid glass** and works like a thick, clear pane of glass. Your wallpaper bends around the rounded edges like through a lens, colors split slightly at the rim like a prism, and light catches the edges: brightest at the top left, with a softer glint on the opposite corner. The middle stays clear.
- On bright wallpapers the glass gets slightly darker behind the text, so words stay readable. On dark wallpapers it stays completely clear.
- The bent glass is worked out once for each position and size and then reused, so it costs nothing while the widgets update.

## 1.16.0

- **See each widget in Settings, not just its name.** On the Widgets page, every widget's row has a small live picture of it next to its switch, in the style you picked (Glass or macOS). Widgets that are off are shown faded, so you can see what turning one on will add.

## 1.15.0

- **Smooth scrolling in quick search (Ctrl + Alt + F).** Scrolling used to stutter and jump a whole row at a time. Now the list glides, the glass background is drawn once instead of on every step, and icons load in the background while the window is open, so scrolling never waits for one. You can also drag the scroll bar or click its track to jump.
- **A Widgets tab in quick search.** It shows a small live picture of every widget. Click one (or press Enter) to put it on your desktop or take it off: a check means it's on, a plus means it's off. Typing filters the widgets too.

## 1.14.0

- **See your desktop in Settings.** The Appearance, Widgets and Organizer pages start with a live picture of your desktop: your wallpaper with every fence and widget exactly where it is and how it looks. Turn a widget on, switch it to the macOS style or change the glass, and the picture changes within a second. Point at a panel in the picture to see its name.

## 1.13.0

- **The macOS style is now see-through glass**, like the new "liquid glass" look on a Mac: the blurred desktop shows through, light catches the top edge, and a soft shadow lifts it off the wallpaper.
- **Every widget has its own macOS design and color**, like the Mac app it stands for:
  - **Notes** is a yellow paper note with ruled lines and a folded corner. The first line is the title.
  - **To-do** looks like Reminders: a big count of what's left and blue circles.
  - **Today** uses Activity-style rings inside each other (day, week, month, year).
  - **System** shows round gauges like the Batteries widget, one for each drive.
  - Clock in orange, calendar and countdown in red, music in pink, focus in orange, quote in purple, network in light blue, GitHub in indigo, all with titles in that color.

## 1.12.0

- **Choose a style for each widget.** Right-click any widget › Style and pick **Glass** (the GlassDesk look) or **macOS** (solid rounded cards like the widgets on a Mac). Settings › Widgets › Widget style switches all of them at once.
- In the macOS style the clock becomes a round clock face with the day and time beside it, the weather card turns into the sky (blue by day, dark at night, grey when it rains), and the calendar marks today in red.
- In the Glass style, the clock's Style menu also lets you pick Photos, Drawn sky or No picture, and the weather's Style menu turns its picture on or off.

## 1.11.0

Ideas and bug reports from the XDA thread:

- **Recycle Bin icon stays right.** It could show empty while it was full until GlassDesk was restarted. GlassDesk now watches the Recycle Bin folders on every drive and changes the icon the moment something is deleted or the bin is emptied, and it also checks the bin folders directly when Windows gives the wrong answer.
- **Every drive in the System monitor.** Internal drives and USB drives each get their own bar with free space, and the widget grows or shrinks when you plug a drive in or out. Settings › Widgets › System drives turns this off.
- **Online calendar.** Connect Google Calendar, Outlook or iCloud with the calendar's private iCal (.ics) link (right-click the calendar › Connect a calendar…). Days with events get a dot, and the next two events show under the month. It refreshes every 15 minutes, and repeating events are included.
- **Game screenshots as fences.** Settings › Organizer › Game screenshots finds the Xbox Game Bar, NVIDIA, AMD and Windows screenshot folders and adds them as folder fences in one click.

## 1.10.0

- **GlassDesk speaks your language** (asked for in issue #24): 简体中文 (Chinese), Español and Русский, besides English. It follows your Windows language automatically, or pick one in Settings › General › Language. Menus, Settings, widgets, the welcome screen, search and theme descriptions are translated, and dates follow the language too. Chinese uses Microsoft YaHei so every character shows up.
- Translations are plain text files in `assets/lang/` (English, a tab, the translation), so anyone can add or fix a language.

## 1.9.10

- **New Clipboard widget:** shows the last things you copied (links, colors, file paths and text, each with a little colored mark). Click one to copy it again. It's kept in memory only, never saved to disk, and copies from password managers are skipped. Right-click to pause it or clear the history.

## 1.9.9

- **Smooth fade-in:** panels and widgets fade in gently, one after another, instead of popping up.
- **Smooth fade-out:** Ctrl + Alt + G (show / hide panels) fades everything out before hiding it.
- **Hover glow:** a panel's edge lights up softly in your accent color and its shadow deepens while the mouse is over it.
- **Smooth scrolling in Settings:** the mouse wheel glides the page instead of jumping.
- All of this is switched off in power-saving mode.

## 1.9.8

- **Weather pictures:** the weather widget shows a sky that matches the weather: sun, a few clouds, overcast, rain, thunderstorm, snow, fog, and a starry night with a crescent moon. Turn it off in Settings › Widgets › Weather picture.
- **Half picture, half glass:** the weather picture and the clock photo cover the top of the widget and fade smoothly into the glass, so the lower part stays clear and easy to read.

## 1.9.7

- **Photo backgrounds for the clock:** free public-domain (CC0) photos that change with the time of day: green hills in the morning, snowy mountains by day, a city sunset in the evening and city lights at night. Choose **Photos**, **Drawn sky** or **Off** in Settings › Widgets › Clock background. Photo credits: assets/scenes/CREDITS.md.

## 1.9.6

- **New weather design:** city and today's high/low, a big glowing icon and temperature, glass chips for humidity, wind and chance of rain, a sunrise-to-sunset arc showing where the sun is now, and the next 5 hours.
- **Vinyl music widget:** the cover now sits on a spinning vinyl record with a tone arm that lowers while a song plays, and a soft glow in the cover's colors.
- **Sky scene clock:** the clock sits on a little landscape whose sky, sun, moon and stars follow the real time of day. Turn it off in Settings › Widgets › Sky scene.

## 1.9.5

- **No more white title bars:** the Settings window and the small pop-up boxes now use your theme's colors for their title bar. GlassDesk was misreading the Windows version (Windows reports "Windows 8" to apps unless asked properly), which also switched off dark title bars and rounded corners on Windows 10/11.
- **Weather has a backup service:** if Open-Meteo can't be reached, GlassDesk asks wttr.in instead. Errors are written to error.log in the GlassDesk folder.

## 1.9.4

- **Glass settings window:** the Settings window now shows your blurred wallpaper through it, like the desktop panels.
- **Glass scroll bar:** a thin, rounded scroll bar that matches the theme replaces the white Windows one. Drag it, click above/below it, or scroll over it.
- **Updates just work:** GlassDesk now always checks its official GitHub page for new versions. No need to type a GitHub address any more. It finds the newest Windows installer even when the latest release is for Linux or Android.
- **Recycle Bin icon fixed:** the full/empty icon now updates within a few seconds when you delete or empty files anywhere, and works on PCs where Windows reported the bin as empty by mistake.

## 1.9.3

- **Weather works with "City, Country":** typing "Tel Aviv, Israel" or "Paris France" now finds the place (before, only the plain city name worked).
- **Weather recovers by itself:** if there's no internet when the PC starts, the widget tries again every minute instead of waiting 30 minutes. Weather in a stack keeps updating too.
- **Softer theme previews:** the bars in the theme cards are see-through glass instead of bright white.

## 1.9.2

- Fixed: switching tabs in one stack made every other stack lose its tabs and come apart.

## 1.9.1

- Switching tabs in a stack: the new content now rises up into place instead of sliding in from the side.

## 1.9.0

- **All your apps in search:** Ctrl + Alt + F now lists every app installed on your PC (from the Start menu), not only your desktop. Filter with **All**, **Desktop** and **Apps**.
- **Drag apps onto fences:** drag an app from search onto any fence. GlassDesk puts a shortcut on your desktop in that fence (the app itself is never moved).
- **Blurrier search:** the search window now fully blurs what is behind it.

## 1.8.9

- Fixed: switching inside a stack could make the whole stack disappear, or show an empty or old picture for a moment. A panel is now fully drawn before it appears.

## 1.8.8

- **Smoother stack switching:** the tab highlight glides from the old tab to the new one, the content slides in smoothly, and there is no more flash or jump when you switch.

## 1.8.7

- Fixed: stacked fences and widgets sometimes showed no tabs after GlassDesk started, until you rescanned the desktop.

## Linux 2.1.0

Everything from GlassDesk 2.1 for Windows, now on Linux:

- **Quick search in liquid glass.** With Glass style › Liquid glass, the search window is liquid glass, and every app sits on its own little lens of glass.
- **The real album cover in the music widget**, as a sleeve with the vinyl record sliding out of it while a song plays. It works with any player that shares the song (Spotify, Firefox, Chrome, VLC, Rhythmbox).
- **Your own clock photos.** Clock background › **My photos**, then choose a folder (Settings, or right-click the clock › Choose my clock photos…). A new photo shows every 30 minutes.
- **Roll up widgets.** Right-click a widget › **Roll up** shrinks it to a small bar (the clock's bar shows the time). Click the bar to open it again. **Roll up all widgets** and **Expand all widgets** are in the same menu.

## Android 2.0

- **New Liquid glass design:** clear, thick glass like iOS 26. It's nearly see-through, brighter toward the rounded edge like a lens, with a soft shade inside the bottom edge and a faint prism fringe on the rim. Pick **Clear** or **Regular** (a little frosted, easier to read on busy wallpapers) under Appearance › Glass type, with the iOS accent colors.
- A **"New in GlassDesk 2.0"** card at the top of the Widgets tab, until you tap it.
- Android doesn't let home-screen widgets see the wallpaper behind them, so the widgets can't bend it like on Windows and Linux. The glass is drawn to look thick and clear instead.

## Linux 2.0.0

- **Liquid glass** comes to Linux: Settings › Appearance › Glass style › **Liquid glass**. The wallpaper bends at each panel's rounded edges like a thick lens, with frost and a thin rainbow fringe at the rim. Liquid glass type lets you choose **Regular** (a little frosted) or **Clear**. Before turning it on, GlassDesk warns that it uses about 100–200 MB more memory. It needs python3-numpy, which the .deb now recommends; without numpy, the option is hidden.
- **Animated welcome screen** for 2.0, shown once after updating.
- Includes everything from Linux 1.9.8–1.9.10 (new weather, clock backgrounds, vinyl music, clipboard, fades).

## Linux 1.9.10

- **New Clipboard widget:** the last things you copied; click one to copy it again. Memory only, never saved; copies marked private by password managers are skipped. Right-click to pause or clear.

## Linux 1.9.9

- **Smooth fade-in** of panels and widgets, one after another; **fade-out** before hiding them all.
- **Hover glow:** the edge lights up softly in your accent color and the shadow deepens under the mouse.
- Needs a compositor (GNOME, KDE, Cinnamon…); without one, panels simply appear.

## Linux 1.9.8

Everything from Windows 1.9.3–1.9.8, now on Linux:

- **New weather widget:** city with today's high/low, a big glowing icon and temperature, glass chips for humidity, wind and chance of rain, a sunrise-to-sunset arc, and the next 5 hours.
- **Weather pictures:** a drawn sky that matches the weather (sun, clouds, rain, storm, snow, fog, starry night) covers the top of the widget and fades into the glass. Settings › Widgets › Weather picture.
- **Weather that works more often:** "City, Country" names are found, it retries every minute after an error, and wttr.in is used when Open-Meteo can't be reached.
- **Clock backgrounds:** free CC0 photos for morning, day, sunset and night that fade into the glass, or a drawn sky with sun, moon, stars and mountains. Settings › Widgets › Clock background.
- **Vinyl music widget:** the cover spins on a vinyl record while a song plays, with a tone arm and a glow in the cover's colors.
- **Glass Settings window:** the blurred wallpaper shows through the Settings window (with a compositor), with a thin glass scroll bar.
- **Softer theme previews:** see-through bars instead of bright white.
- **Updates:** the update check finds the newest release that has a Linux download, even when the latest release is for Windows or Android.

## Linux 1.9.2

- **All your apps in search:** the search window lists every app in your app menu, not only your desktop. Filter with **All**, **Desktop** and **Apps**.
- **Drag apps onto fences:** drag an app from search onto a fence to put a launcher for it there (the app itself is never moved).
- **Blurrier search** window.
- Switching tabs in a stack: the highlight glides, the content rises up into place, and switching one stack no longer breaks the others.

## Linux 1.8.6

Everything from GlassDesk 1.8 for Windows, now on Linux:

- **26 themes** in a gallery (Settings → Appearance), including Windows themes like *Mica material* and *Acrylic material*. Settings and right-click menus follow your theme. **Match my wallpaper** takes the accent color from your wallpaper.
- **File stacks:** 4+ files of one type fold into a stack inside their fence.
- **Stacks of fences and widgets:** drag one onto another, then click the tabs to switch, with a slide animation. A stack keeps one size.
- **Music widget** (any MPRIS player: Spotify, Firefox, Chrome, VLC, Rhythmbox…) and **Today widget**.
- **New search launcher** with a calculator, theme switching, commands and web search.
- **Organize desktop** preview, **resizable widgets**, fences that resize from any edge, panels kept on screen, and **a layout for each monitor setup**.
- A **welcome screen** the first time GlassDesk starts.

## 1.8.6

- **Switch animation:** switching tabs in a stack slides the new widget or fence in with a fade.
- **Same size:** all widgets in a stack are now the same size (the biggest one).
- Switching tabs is faster.

## 1.8.5

- **Stacked widgets show tabs** too, like stacked fences. Click a tab to switch. The dots and mouse-wheel switching are gone.

## 1.8.4

- **Stacked fences show tabs:** the title shows a tab for every fence in the stack. Click a tab to switch. Every fence in a stack keeps the same size.

## 1.8.3

- **Drag to stack:** drag a widget onto another widget (or a fence onto another fence) and GlassDesk offers to stack them. Click the top of a stack or its dots to flip to the next one; widgets also flip with the mouse wheel.
- **Fence stacks:** fences can be stacked too.
- **Acrylic material** now blurs the wallpaper fully.

## 1.8.2

- **Smarter search:** type a sum (12*(3+4)) to get the answer, a theme name to switch to it, a command (settings, organize, dark, light, new fence), or press Ctrl + Enter to search the web.
- **Today widget:** four rings showing how much of the day, week, month and year has passed.
- **Match my wallpaper:** the accent color can come from your wallpaper and change when it does (Settings → Appearance).

## 1.8.1

- **Stacks:** 4 or more files of the same type in a fence become one stack. Click it to open or close it.
- **Widget groups:** right-click a widget → Group with. Grouped widgets share one spot; scroll over it or click the dots to switch.
- **Organize desktop:** a preview of where every file goes, with a tick for each one. Unticked files go to an "Unsorted" fence. Open it from the tray menu or Settings → Organizer.
- **Layouts per monitor setup:** GlassDesk remembers a layout for each set of monitors and brings it back when you dock or undock.

- **New search:** Ctrl + Alt + F opens a launcher with a grid of icons on the blurred wallpaper, drawn in your theme.
- **Music widget:** shows the song playing in any app (Spotify, YouTube, Apple Music...) with its cover, progress and play / pause / next buttons. When nothing plays, it shows the last song you listened to.
- **Welcome screen:** shown once, the first time GlassDesk starts. It never comes back, even after updates.
- **Themed menus:** right-click menus and the Settings window take their colors from your theme.

- **Windows themes:** 10 new themes in their own section: Mica material, Acrylic material, Mica Alt, Windows Light, Windows Dark, Bloom, Glow, Sunrise, Flow and Captured Motion.
- Fixed: theme names in Settings were too big. Panels past the screen edge move back on screen. Fences resize from the right edge, bottom edge or corner.
- **16 themes** in a new gallery in Settings → Appearance: GlassDesk, Clean, Midnight, Ocean, Sunset, Forest, Rose, Aurora, Frost, Ember, Lavender, Mint, Neon, Graphite, Paper and Classic
- Every theme has its own glass colors for dark and light mode; Auto mode, accent color, glass style, tint and corners still work on top
- New effects: a soft accent glow inside the glass, a glowing neon edge (Neon), and solid flat panels (Clean, Paper)
- GlassDesk is the new default look; people updating keep their current look as "Classic"
- **Resize widgets:** drag a widget's bottom-right corner and everything inside grows or shrinks with it (60% to 220%). Right-click → Reset size, or Settings → Widgets → Reset all sizes
- **A more premium Settings window:** glowing sidebar, a colorful banner on every page, softer cards, and gradient switches, sliders and buttons in your accent color

## Linux (beta) fixes
- Panels that ended up off-screen (after changing the resolution or unplugging a monitor) now come back on screen, and GlassDesk re-arranges itself when the screen changes
- The Photo frame now shows your photo right away at startup, and when you turn it on after choosing a folder
- Broken shortcuts (links to deleted files) show up in the Other fence again, so you can delete them

## 1.7.2 for Android
- **GlassDesk for Android:** 11 home-screen widgets: Clock, System, Calendar, Notes, To-do, Weather, Quote, Countdown and three Fences of up to 8 apps
- **Two designs:** GlassDesk (frosted glass with a soft glow, the default) and Clean (bright and simple), each with light and dark themes and accent colors
- A settings app with live previews that follows the design you pick
- Tick off to-dos, open apps, refresh the weather and change the quote right from the home screen

## 1.7.2
- **GlassDesk for Linux (beta):** fences, all 12 widgets, glass blur, settings, search, tray icon, backup and start at login, as a .deb, an AppImage and a tar.gz installer
- New glassy logo and app icon

## 1.7.1
- Fixed: a grid of tiny squares on the glass panels (the grain texture was removed).

## 1.7.0
- New **GitHub stats** widget: stars, followers, repos, top repo and 14-day activity.
- New **Network meter** widget: live download/upload speed.
- New **Focus timer** widget: Pomodoro with notifications.

## 1.6.1
- Sharp, large icons in fences (no more blocky icons or big shortcut-arrow boxes)

## 1.6.0
- **Blur that always works:** GlassDesk now blurs your wallpaper itself and paints it behind every panel, instead of relying on Windows' blur (which didn't show on many PCs)
- The blur follows panels while you drag them and updates when your wallpaper changes (including slideshows and the wallpaper changer)
- Panels keep their soft shadow in every glass style

## 1.5.0
- **Backup & sync:** export your whole layout to a `.glassdesk` file and import it on any PC; automatic daily backups (last 7 kept)
- **Themes:** Ocean, Sunset, Forest, Midnight, Frost and Rose in one click
- **Wallpaper changer:** rotates your desktop background from a folder
- **Fence upgrades:** a color for each fence, small / medium / large icons, and "Roll up until I point at it"
- **New widgets:** Countdown and Quote of the day

## 1.4.1
- New **See-through** glass style: no blur, the wallpaper shows clearly, text gets a soft shadow

## 1.4.0
- **Real frosted glass:** panels now use Windows' acrylic blur (the Start menu's glass), so your wallpaper shows through blurred
- New glass drawing: light rim that catches the top-left and bottom-right corners, a diagonal sheen, a soft inner glow and fine frosted grain
- **Glass style** setting: Frosted, Light blur or Clear (Settings → Appearance)
- Clearer default tint (30%); "Glass opacity" is now called "Glass tint"
- Panels switch to the lighter blur while you drag them, so moving stays smooth

## 1.3.0
- **Rules:** send files to a fence by name, for example `*.pdf` goes to School or `Screenshot*` goes to Images
- **Sort by** name, type, date modified or size, for each fence (right-click the fence title)
- **Quick search:** press Ctrl + Alt + F, type a few letters, press Enter to open
- **Weather widget:** today and the next 3 days for your city, from Open-Meteo (free, no account)
- **To-do widget:** tick tasks off on the desktop; double-click to edit the list
- **Photo frame widget:** shows pictures from a folder, one at a time
- **Auto-updater:** checks GitHub Releases once a day and installs new versions with one click

## 1.2.0
- Make your own fences and drag icons into them
- Drag & drop: between fences, onto folders (moves the file), in from / out to File Explorer, onto the Recycle Bin
- Right-click an icon → **Move to fence**
- Windows desktop icons are hidden by default so fences don't overlap them; Recycle Bin lives in a fence
- New fences are placed in free space on the screen
- Fixed: system monitor (CPU / RAM / disk / battery) not updating
- Fixed: Organizer settings page showing blank
- `.html` files now sort into Documents

## 1.1.1
- Shows a message with the reason instead of closing silently, and writes `%AppData%\GlassDesk\error.log`
- More reliable fonts on Windows 11

## 1.1.0
- MSI installer (per-user, no admin needed)
- Starts automatically with Windows

## 1.0.0
- First release: glass fences, clock, system monitor, calendar and notes widgets, settings window
