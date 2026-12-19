"""GlassDesk 3.3 for Linux: the Mac desktop, put together.

Starts and stops the dock and the top bar from Settings, opens Control Center, the widget panel, Spotlight and
Applications, and handles the keys, hot corners, screen corners, light mode and the one-time questions.
"""
import os, subprocess, sys
from gi.repository import Gdk, GLib, Gtk

from . import core, winlist, macglass

try:
    import gi
    gi.require_version("Keybinder", "3.0")
    from gi.repository import Keybinder
except Exception:   # pragma: no cover
    Keybinder = None


class Mac:
    def __init__(self, app):
        self.app = app
        self.W = winlist.windows()
        from .topbar import Stats
        from .macextras import Energy, Wallpapers, PanelHider
        self.stats = Stats()
        self.energy = Energy(self)
        self.wallpapers = Wallpapers(app)
        self.panel_hider = PanelHider(app)
        self.bar = None
        self.panel = None          # Control Center, Wi-Fi or Task Manager
        self.wpanel = None         # the widget panel
        self.spot = None
        self.apps_win = None
        self.open_from_bar = None
        self.corners = []
        self.hot = []
        self._toast = None
        self._awake = None
        self._keys = []
        app.dock = None
        self.settings_changed()
        self.bind_keys()
        S = app.settings
        if not S.get("mac_asked") and not core.PREVIEW:
            GLib.timeout_add(2600, self.ask_once)
        from .macextras import maybe_ask_feedback
        GLib.timeout_add_seconds(300, lambda: (maybe_ask_feedback(app), False)[1])
        if not S.get("first_seen"):
            S["first_seen"] = int(GLib.get_real_time() / 1e6)
            S.save()

    def ask_once(self):
        from .macextras import MacSetup
        # the welcome screen comes first on a new install
        from .forms import WelcomeWindow
        if any(isinstance(t, WelcomeWindow) and t.get_visible() for t in Gtk.Window.list_toplevels()):
            GLib.timeout_add(3000, self.ask_once)
            return False
        MacSetup(self.app, self).show_all()
        return False

    # ------------------------------------------------------------ on / off
    def settings_changed(self):
        S = self.app.settings
        app = self.app
        app.theme = core.Theme(S)
        if S.get("dock_on"):
            if app.dock is None:
                from .dock import Dock
                app.dock = Dock(app)
                app.dock.show_all()
            else:
                app.dock.settings_changed()
            if S.get("panel_autohide") and self.panel_hider.available():
                self.panel_hider.hide()
            elif not S.get("panel_autohide"):
                self.panel_hider.restore()
        elif app.dock is not None:
            app.dock.shutdown()
            app.dock.destroy()
            app.dock = None
            self.panel_hider.restore()
        if S.get("topbar_on"):
            if self.bar is None:
                from .topbar import TopBar
                self.bar = TopBar(app, self)
                self.bar.show_all()
            else:
                self.bar.settings_changed()
        elif self.bar is not None:
            from . import winlist as wl
            wl.set_strut(self.bar, "top", 0, 0, 0)
            self.bar.destroy()
            self.bar = None
        app.topbar = self.bar
        self.make_corners()
        app.rebuild()

    def set_on(self, key, on):
        self.app.settings[key] = on
        self.app.settings.save()
        self.settings_changed()

    def set_look(self, look):
        self.app.settings["mac_look"] = look
        self.app.settings.save()
        self.settings_changed()

    def light_changed(self):
        for w in (self.app.dock, self.bar):
            if w is not None:
                w.queue_draw()
        if self.app.dock is not None:
            self.app.dock._blur_key = None
            self.app.dock._update_blur()
            self.app.dock._update_input()

    def make_corners(self):
        from .macextras import HotCorner, ScreenCorner
        for w in self.corners + self.hot:
            w.destroy()
        self.corners, self.hot = [], []
        if core.PREVIEW:
            return
        S = self.app.settings
        r = {"small": 8, "medium": 12, "large": 18}.get(S.get("screen_corners", "off"), 0)
        if r:
            for c in ("tl", "tr", "bl", "br"):
                self.corners.append(ScreenCorner(self.app, c, int(self.app.theme.s(r))))
        for c, act in (S.get("hot_corners") or {}).items():
            if act:
                self.hot.append(HotCorner(self, c))

    def shutdown(self):
        if self.app.dock is not None:
            self.app.dock.shutdown()
        self.panel_hider.restore()
        self.set_keep_awake(False)

    # ------------------------------------------------------------ keys
    def bind_keys(self):
        if Keybinder is None or core.PREVIEW:
            return
        S = self.app.settings
        try:
            Keybinder.init()
        except Exception:
            pass
        for k in self._keys:
            try:
                Keybinder.unbind(k)
            except Exception:
                pass
        self._keys = []

        def bind(key, fn):
            try:
                if Keybinder.bind(key, lambda *a: fn()):
                    self._keys.append(key)
                    return True
            except Exception as e:
                core.log("key %s: %s" % (key, e))
            return False
        if S.get("spotlight_key", True):
            if not bind("<Super>space", self.show_spotlight):
                bind("<Ctrl><Shift>space", self.show_spotlight)
        if S.get("apps_key", True):
            bind("<Ctrl><Alt>L", self.show_apps)
        bind("<Ctrl><Alt>Up", self.overview)
        if S.get("next_window_key", True):
            bind("<Super>grave", self.next_window)

    # ------------------------------------------------------------ opening things
    def do_action(self, act):
        {"overview": self.overview, "apps": self.show_apps, "spotlight": self.show_spotlight,
         "desktop": lambda: winlist.show_desktop(True), "widgets": self.toggle_widget_panel, "cc": self.toggle_cc}.get(act, lambda: None)()

    def show_apps(self, query=None):
        from .apps import AppsWindow
        if self.apps_win is not None:
            self.apps_win.close()
            return
        self.close_panels()
        self.apps_win = AppsWindow(self.app, self)
        self.apps_win.open(query)

    @staticmethod
    def standalone_apps(app, query=None):
        Mac(app).show_apps(query)

    def show_spotlight(self):
        from .spotlight import Spotlight
        if self.spot is not None:
            self.spot.close()
            return
        self.close_panels()
        self.spot = Spotlight(self.app, self)
        self.spot.open()

    def close_panels(self):
        if self.panel is not None:
            self.panel.close()
        if self.wpanel is not None:
            self.wpanel.close()

    def toggle_cc(self):
        from .topbar import ControlCenter
        if self.panel is not None and self.panel.key == "cc":
            self.panel.close()
            return
        self.close_panels()
        self.panel = ControlCenter(self.app, self)
        self.open_from_bar = "cc"
        self.panel.open()
        if self.bar is not None:
            self.bar.queue_draw()

    def toggle_popup(self, key, x):
        from .topbar import WifiPanel, TaskPanel
        if self.panel is not None and self.panel.key == key:
            self.panel.close()
            return
        self.close_panels()
        self.panel = (WifiPanel if key == "wifi" else TaskPanel)(self.app, self)
        self.open_from_bar = key
        self.panel.open(x)

    def toggle_widget_panel(self):
        from .topbar import WidgetPanel
        if self.wpanel is not None:
            self.wpanel.close()
            return
        self.close_panels()
        self.wpanel = WidgetPanel(self.app, self)
        self.open_from_bar = "clock"
        self.wpanel.open()

    def widget_keys_in_panel(self):
        return set()

    def overview(self):
        if not winlist.show_overview():
            self.toast("No window overview here", "Your desktop doesn't offer one GlassDesk can open")

    def next_window(self):
        act = self.W.active_win()
        if act is None:
            return
        if act.app is not None:
            wins = [w for w in self.W.of_app(act.app.id)]
        else:
            wins = [w for x, w in self.W._ordered() if w.wmclass == act.wmclass]
        if len(wins) < 2:
            return
        # the one at the bottom of the stack comes up: cycles through all of them
        self.W.activate(wins[0])

    def bounce_app(self, app_id):
        d = self.app.dock
        if d is not None:
            it = d._by_key.get("app:" + app_id)
            if it is not None:
                from .macglass import now
                it.bounce_t0 = now()
                d.animate()

    def toast(self, msg, sub="", where="bottom", secs=1.8):
        from .macglass import Toast
        if self._toast is None:
            self._toast = Toast(self.app)
        self._toast.show_text(msg, sub, where, secs)

    # ------------------------------------------------------------ the system
    def system_settings(self, page=""):
        de = winlist.desktop_name()
        if de == "kde":
            kcm = {"wifi": "kcm_networkmanagement", "network": "kcm_networkmanagement", "bluetooth": "kcm_bluetooth",
                   "sound": "kcm_pulseaudio", "display": "kcm_kscreen", "power": "kcm_powerdevilprofilesconfig",
                   "background": "kcm_wallpaper", "startup": "kcm_autostart"}.get(page)
            for tool in ("systemsettings", "systemsettings5"):
                if core.has(tool):
                    subprocess.Popen([tool] + ([kcm] if kcm else []), start_new_session=True)
                    return
        if core.has("gnome-control-center"):
            p = {"startup": "applications", "power": "power", "background": "background"}.get(page, page)
            subprocess.Popen(["gnome-control-center"] + ([p] if p else []), start_new_session=True)
            return
        if page == "startup" and core.has("gnome-session-properties"):
            subprocess.Popen(["gnome-session-properties"], start_new_session=True)
            return
        for tool in ("xfce4-settings-manager", "cinnamon-settings", "mate-control-center", "lxqt-config"):
            if core.has(tool):
                subprocess.Popen([tool], start_new_session=True)
                return
        self.toast("Couldn't find your system settings")

    def open_system_monitor(self):
        a = winlist.Catalog.find(*winlist.MAC_NAMES["activity monitor"])
        if a is not None:
            a.launch()
        elif core.has("htop"):
            for term in ("x-terminal-emulator", "gnome-terminal", "konsole", "xterm"):
                if core.has(term):
                    subprocess.Popen([term, "-e", "htop"], start_new_session=True)
                    return

    def screenshot(self):
        for cmd in (["gnome-screenshot", "-i"], ["spectacle"], ["flameshot", "gui"], ["xfce4-screenshooter"], ["mate-screenshot", "-i"]):
            if core.has(cmd[0]):
                subprocess.Popen(cmd, start_new_session=True)
                return
        if core.has("gdbus") and winlist.desktop_name() == "gnome":
            subprocess.Popen(["gdbus", "call", "--session", "--dest", "org.freedesktop.portal.Desktop", "--object-path",
                              "/org/freedesktop/portal/desktop", "--method", "org.freedesktop.portal.Screenshot.Screenshot", "", "{'interactive': <true>}"],
                             start_new_session=True)
            return
        self.toast("No screenshot tool found", "Install gnome-screenshot, Spectacle or Flameshot")

    def toggle_dark(self):
        from .quick import DarkMode
        v = not DarkMode.get()
        DarkMode.set(v)
        GLib.timeout_add(600, lambda: (self.app.settings_changed(), False)[1])

    def empty_trash(self):
        if self.app.dock is not None:
            self.app.dock.ask_empty_trash()
        else:
            from .dock import empty_trash, trash_count
            n = trash_count()
            if n and self.app.confirm("Empty Trash?", "%d item%s will be deleted for good." % (n, "" if n == 1 else "s")):
                empty_trash()

    def power(self, what):
        if what == "lock":
            for cmd in (["loginctl", "lock-session"], ["xdg-screensaver", "lock"]):
                if core.has(cmd[0]):
                    subprocess.Popen(cmd, start_new_session=True)
                    return
            return
        if what == "suspend":
            subprocess.Popen(["systemctl", "suspend"], start_new_session=True)
            return
        names = {"reboot": ("Restart the computer?", "Your open apps will be closed."),
                 "poweroff": ("Shut down the computer?", "Your open apps will be closed."),
                 "logout": ("Log out?", "Your open apps will be closed.")}
        t, b = names[what]
        if not self.app.confirm(t, b):
            return
        if what == "logout":
            de = winlist.desktop_name()
            if de == "gnome" and core.has("gnome-session-quit"):
                subprocess.Popen(["gnome-session-quit", "--logout", "--no-prompt"], start_new_session=True)
            elif de == "kde" and core.has("qdbus"):
                subprocess.Popen(["qdbus", "org.kde.Shutdown", "/Shutdown", "logout"], start_new_session=True)
            else:
                subprocess.Popen(["loginctl", "terminate-session", os.environ.get("XDG_SESSION_ID", "")], start_new_session=True)
            return
        subprocess.Popen(["systemctl", what], start_new_session=True)

    def restart_glassdesk(self):
        """Restarts only GlassDesk (the dock, the top bar and your desktop), not the computer."""
        try:
            self.app.settings.save_now()
        except Exception:
            pass
        self.shutdown()
        exe = core.launcher_command()
        if exe == "python3 -m glassdesk":
            cmd = [sys.executable, "-m", "glassdesk"]
            cwd = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
        else:
            cmd, cwd = [exe], None
        subprocess.Popen(["sh", "-c", 'sleep 1; exec "$@"', "glassdesk"] + cmd, cwd=cwd, start_new_session=True)
        self.app.quit_app()

    # keep awake: a systemd-inhibit that runs while it's on
    def keep_awake_on(self):
        return self._awake is not None and self._awake.poll() is None

    def set_keep_awake(self, on):
        if on and not self.keep_awake_on() and core.has("systemd-inhibit"):
            self._awake = subprocess.Popen(["systemd-inhibit", "--what=idle:sleep", "--who=GlassDesk", "--why=Keep awake",
                                            "sleep", "infinity"], start_new_session=True)
        elif not on and self._awake is not None:
            try:
                self._awake.terminate()
            except Exception:
                pass
            self._awake = None
        return self.keep_awake_on()

    # Focus (do not disturb): GNOME's notification banners, or the notification server's own "inhibit"
    def focus_on(self):
        if core.has("gsettings") and winlist.desktop_name() == "gnome":
            out = core.run(["gsettings", "get", "org.gnome.desktop.notifications", "show-banners"]).strip()
            if out in ("true", "false"):
                return out == "false"
        return getattr(self, "_inhibit", None) is not None

    def set_focus(self, on):
        if core.has("gsettings") and winlist.desktop_name() == "gnome":
            core.run(["gsettings", "set", "org.gnome.desktop.notifications", "show-banners", "false" if on else "true"])
            return self.focus_on()
        from gi.repository import Gio
        try:
            bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
            if on and getattr(self, "_inhibit", None) is None:
                r = bus.call_sync("org.freedesktop.Notifications", "/org/freedesktop/Notifications", "org.freedesktop.Notifications",
                                  "Inhibit", GLib.Variant("(ssa{sv})", ("glassdesk", "Focus", {})), GLib.VariantType("(u)"),
                                  Gio.DBusCallFlags.NONE, 2000, None)
                self._inhibit = r.unpack()[0]
            elif not on and getattr(self, "_inhibit", None) is not None:
                bus.call_sync("org.freedesktop.Notifications", "/org/freedesktop/Notifications", "org.freedesktop.Notifications",
                              "UnInhibit", GLib.Variant("(u)", (self._inhibit,)), None, Gio.DBusCallFlags.NONE, 2000, None)
                self._inhibit = None
        except Exception as e:
            core.log("focus: %s" % e)
            self.toast("Focus isn't available here", "Your notification service can't be paused from GlassDesk")
        return self.focus_on()
