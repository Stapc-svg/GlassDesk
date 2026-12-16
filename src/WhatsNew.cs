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
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 3, 0), new[]
                {
                    new WelcomeForm.Tip("search", Lang.L("A smarter Spotlight"), Lang.L("Conversions (5 km in miles), the time in other cities, days until a date, color codes, percentages, and your open windows")),
                    new WelcomeForm.Tip("shield", Lang.L("Force Quit Apps: Ctrl + Alt + Esc"), Lang.L("End an app that stopped responding. Apps that don't respond are marked in red")),
                    new WelcomeForm.Tip("sizes", Lang.L("Screenshots like a Mac"), Lang.L("Whole screen, a window or an area, a timer, and a small picture afterwards. In the GlassDesk menu at the top left")),
                    new WelcomeForm.Tip("peek", Lang.L("Quick Look"), Lang.L("In Spotlight, press Ctrl + Y on a file to see it without opening an app")),
                    new WelcomeForm.Tip("dock", Lang.L("About This PC and the logo menu"), Lang.L("Click the logo at the top left: About This PC, Sleep, Restart, Shut Down, Lock Screen and Recent Items")),
                }),
                new KeyValuePair<Version, WelcomeForm.Tip[]>(new Version(3, 2, 0), new[]
                {
                    new WelcomeForm.Tip("dock", Lang.L("Launchpad folders"), Lang.L("Drag an app onto another to make a folder, or onto the dock to keep it there")),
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
