// GlassDesk 2.2 - "What's new" after an update. Only people who already used GlassDesk see it
// (a first install gets the welcome screen instead). It lists what changed in every version
// newer than the one you had before, newest first.
using System;
using System.Collections.Generic;
using System.IO;

namespace GlassDesk
{
    internal static class WhatsNew
    {
        /// <summary>Every version's new things. Add the next version at the top.</summary>
        static List<KeyValuePair<Version, WelcomeForm.Tip[]>> All()
        {
            return new List<KeyValuePair<Version, WelcomeForm.Tip[]>>
            {
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 6, 0), new[]
                {
                    new WelcomeForm.Tip("sizes", Lang.L("Community widgets"), Lang.L("See what other people made: marketplace › Community")),
                    new WelcomeForm.Tip("palette", Lang.L("Publish yours"), Lang.L("Share this widget › Publish. No account needed")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 5, 1), new[]
                {
                    new WelcomeForm.Tip("shield", Lang.L("A warning before you add"), Lang.L("You see what a widget can do, and confirm it, every time")),
                    new WelcomeForm.Tip("sizes", Lang.L("Share with a code"), Lang.L("Copy a widget as text and send it to a friend")),
                    new WelcomeForm.Tip("palette", Lang.L("Show only widgets"), Lang.L("Right-click the GlassDesk icon by the clock to hide the dock and fences")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 5, 0), new[]
                {
                    new WelcomeForm.Tip("palette", Lang.L("Every widget, redrawn"), Lang.L("Clean cards like on a Mac, light or dark. For the old look: Settings › Widgets › Widget style › Glass")),
                    new WelcomeForm.Tip("sizes", Lang.L("Widget marketplace"), Lang.L("More widgets, all free. Right-click a widget › Get more widgets")),
                    new WelcomeForm.Tip("sliders", Lang.L("Write a widget with code"), Lang.L("A code editor with a live preview. Settings › Widgets › Code editor")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 4, 0), new[]
                {
                    new WelcomeForm.Tip("palette", Lang.L("Widget Studio"), Lang.L("Make your own widgets: drag text, the time, rings, pictures and buttons onto glass")),
                    new WelcomeForm.Tip("sizes", Lang.L("Share your widgets"), Lang.L("Export one as a .glasswidget file, import ones others made. Their buttons ask first")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 3, 1), new[]
                {
                    new WelcomeForm.Tip("sliders", Lang.L("Liquid glass everywhere"), Lang.L("The top bar, Control Center, Spotlight, Launchpad, the widget panel and the dock's popups")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 3, 0), new[]
                {
                    new WelcomeForm.Tip("dock", Lang.L("A new liquid glass dock"), Lang.L("Clear glass that bends what's behind it, your windows too. DirectX on strong PCs")),
                    new WelcomeForm.Tip("peek", Lang.L("Minimized windows"), Lang.L("Next to the Recycle Bin, as small live pictures. Click one to bring it back")),
                    new WelcomeForm.Tip("sizes", Lang.L("Fences and folders fan out"), Lang.L("Click one in the dock and its files rise above it")),
                    new WelcomeForm.Tip("search", Lang.L("A new Launchpad"), Lang.L("Your apps in a glass window, with search and categories. Ctrl + Alt + L")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 2, 0), new[]
                {
                    new WelcomeForm.Tip("search", Lang.L("Wi-Fi in the top bar"), Lang.L("Click the Wi-Fi icon for the networks around you. Scroll on the sound icon for volume")),
                    new WelcomeForm.Tip("sizes", Lang.L("Rounded screen corners"), Lang.L("Round corners on every screen, like a Mac's display. Not in screenshots")),
                    new WelcomeForm.Tip("peek", Lang.L("Win + ` switches windows"), Lang.L("Goes to the next window of the app in front, like Cmd + ` on a Mac")),
                    new WelcomeForm.Tip("dock", Lang.L("DirectX glass (for strong PCs)"), Lang.L("Your graphics card blurs what's behind the dock and Control Center more and makes its colors richer, like a Mac. Uses more of the graphics card")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 1, 0), new[]
                {
                    new WelcomeForm.Tip("dock", Lang.L("Launchpad"), Lang.L("All your apps on one glass screen. Ctrl + Alt + L, or click Start in the dock (right-click it for the Windows Start menu)")),
                    new WelcomeForm.Tip("peek", Lang.L("Mission Control"), Lang.L("Every open window side by side. Ctrl + Alt + ↑, or a hot corner")),
                    new WelcomeForm.Tip("sliders", Lang.L("Control Center"), Lang.L("Wi-Fi, Bluetooth, dark mode, brightness, sound and music. Click the switches icon in the top bar")),
                    new WelcomeForm.Tip("sizes", Lang.L("Widget panel"), Lang.L("Your widgets on a glass panel at the right. Click the clock in the top bar")),
                    new WelcomeForm.Tip("dock", Lang.L("Mac theme") + ": Tahoe · Sequoia · Leopard", Lang.L("The look of the dock and the top bar")),
                    new WelcomeForm.Tip("dock", Lang.L("Real glass"), Lang.L("Windows itself blurs what's behind the dock and Control Center")),
                    new WelcomeForm.Tip("sizes", Lang.L("Dock color"), Lang.L("Right-click the dock and pick a color")),
                    new WelcomeForm.Tip("search", Lang.L("Language"), "Deutsch · Français · Português · 日本語 · עברית"),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 0, 0), new[]
                {
                    new WelcomeForm.Tip("dock", Lang.L("The GlassDesk dock"), Lang.L("Your apps, open windows, fences and widgets in a glass bar. Settings › Dock.")),
                    new WelcomeForm.Tip("dock", Lang.L("Live liquid glass"), Lang.L("The dock, the top bar and Spotlight show what is really behind them")),
                    new WelcomeForm.Tip("dock", Lang.L("Menu bar"), Lang.L("A glass bar at the top: the app in front, CPU, memory, network, battery, volume and the clock")),
                    new WelcomeForm.Tip("peek", Lang.L("Spotlight Search"), Lang.L("Press {0} to find apps, files, settings and more").Replace("{0}", "Win + Space")),
                    new WelcomeForm.Tip("sizes", Lang.L("Icon colors"), Lang.L("Like macOS: dark icons, clear glass icons, or every icon in one color")),
                    new WelcomeForm.Tip("shield", Lang.L("Rescue key: Ctrl + Alt + X"), Lang.L("If something looks wrong, it turns the dock off and brings the taskbar and panels back.")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(2, 2, 1), new[]
                {
                    new WelcomeForm.Tip("sizes", Lang.L("Small, Medium and Large"), Lang.L("Right-click a widget or a fence and pick a size, like widgets on an iPhone.")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(2, 2, 0), new[]
                {
                    new WelcomeForm.Tip("hide", Lang.L("Double-click to hide all"), Lang.L("Double-click an empty spot on the desktop for a clean wallpaper. Again to bring it back.")),
                    new WelcomeForm.Tip("peek", Lang.L("Peek at your desktop"), Lang.L("Ctrl + Alt + Space brings your fences and widgets over your apps. Esc puts them back.")),
                    new WelcomeForm.Tip("sliders", Lang.L("Quick settings widget"), Lang.L("Volume, brightness, Wi-Fi, Bluetooth, dark mode and mute, right on the desktop.")),
                    new WelcomeForm.Tip("game", Lang.L("Game stats widget"), Lang.L("GPU load, graphics memory, temperatures and CPU. Turn it on in Settings › Widgets.")),
                    new WelcomeForm.Tip("broom", Lang.L("Smart cleanup"), Lang.L("Tray icon › Tidy up old files. Nothing moves until you press Tidy, and Undo puts it back.")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(2, 1, 1), new[]
                {
                    new WelcomeForm.Tip("shield", Lang.L("No more false virus warnings"), Lang.L("The music widget no longer uses a hidden script, so antivirus apps stop flagging GlassDesk.")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(2, 1, 0), new[]
                {
                    new WelcomeForm.Tip("search", Lang.L("Quick search in liquid glass"), Lang.L("Every app sits on its own little glass tile (Ctrl + Alt + F).")),
                    new WelcomeForm.Tip("vinyl", Lang.L("The real album cover"), Lang.L("The music widget shows the cover of what's playing, with the record sliding out.")),
                    new WelcomeForm.Tip("photo", Lang.L("Your own clock photos"), Lang.L("Clock background › My photos. A new picture every 30 minutes.")),
                    new WelcomeForm.Tip("roll", Lang.L("Roll up widgets"), Lang.L("Right-click a widget › Roll up to shrink it to a small bar.")),
                }),
            };
        }

        /// <summary>The cards for an update from <paramref name="from"/> to this version (at most 6).</summary>
        public static List<WelcomeForm.Tip> Since(Version from, Version to)
        {
            var list = new List<WelcomeForm.Tip>();
            foreach (var kv in All())
                if (kv.Key > Norm(from) && kv.Key <= Norm(to)) list.AddRange(kv.Value);
            if (list.Count > 6)
            {
                var rest = new List<string>();
                for (int i = 5; i < list.Count; i++) rest.Add(list[i].Title);
                list = list.GetRange(0, 5);
                list.Add(new WelcomeForm.Tip("star", Lang.L("And also"), string.Join(" · ", rest.ToArray())));
            }
            return list;
        }
        static Version Norm(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
        public static string Short(Version v) { return v.Build > 0 ? v.ToString(3) : v.ToString(2); }

        static string LastFile { get { return Path.Combine(Settings.Folder, "last-version"); } }

        /// <summary>Called at start-up. Returns the version you had before, when you just updated from it
        /// (null on a first install, or when nothing changed). Remembers this version for next time.</summary>
        public static Version JustUpdatedFrom(string welcomeMark, string settingsText)
        {
            Version cur = App.VersionNumber, prev = null;
            try
            {
                if (File.Exists(LastFile)) prev = Updater.ParseVersion(File.ReadAllText(LastFile).Trim());
                // GlassDesk before 2.2 didn't write last-version: the welcome screen's file says which version showed it
                else if (File.Exists(welcomeMark))
                {
                    prev = Updater.ParseVersion(File.ReadAllText(welcomeMark).Trim()) ?? new Version(2, 0, 0);
                    // a setting that only 2.1 and newer save: you already had 2.1, so its news isn't new to you
                    if ((settingsText ?? "").Contains("ClockPhotos=") && prev < new Version(2, 1, 0)) prev = new Version(2, 1, 0);
                }
            }
            catch { }
            try { Directory.CreateDirectory(Settings.Folder); File.WriteAllText(LastFile, App.Version); } catch { }
            if (prev == null || Norm(prev) >= Norm(cur)) return null;
            return prev;
        }
    }
}
