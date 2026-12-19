"""GlassDesk 3.3 for Linux: the smaller Mac things.

- Light mode: no glass bending, no magnifying, no animations while a game or a full screen window is in front,
  or while the PC is busy (CPU 30%+ and memory 50%+ for 3 seconds; back after 8 calm seconds)
- the Game Mode banner, for a few seconds when a game comes to the front
- hot corners: push the mouse into a corner for the overview, Applications, Spotlight, the desktop,
  the widget panel or Control Center
- rounded screen corners, like a Mac's display
- light and dark wallpapers that follow dark mode
- "How's GlassDesk going?", asked once ever
- Good to know: the keys and tricks on one page
- your desktop's own panel can step aside while the dock is on (KDE Plasma panels, the Ubuntu Dock)
"""
import json, math, os, time, urllib.parse
import cairo
from gi.repository import Gdk, GLib, Gtk, Pango

from . import core, winlist, macglass
from .macglass import MacWindow, now, ease
from .glass import rounded, fill_round, text

GAME_HINTS = ("steam", "steamapps", "lutris", "heroic", "wine", "proton", "/games/", "gamescope", "sober", "roblox",
              "minecraft", "itch", "bottles", "retroarch", ".exe")


# ------------------------------------------------------------------ light mode
class Energy:
    def __init__(self, mac):
        self.mac = mac
        self.app = mac.app
        self.busy_since = None
        self.calm_since = None
        self.busy = False
        self.game = False
        self.full = False
        self._game_pid = None
        GLib.timeout_add(1000, self.tick)

    def tick(self):
        S = self.app.settings
        st = self.mac.stats
        t = time.time()
        hot = st.cpu * 100 >= S.get("busy_cpu", 30) and st.mem * 100 >= S.get("busy_mem", 50)
        if hot:
            self.calm_since = None
            self.busy_since = self.busy_since or t
            if t - self.busy_since >= 3:
                self.busy = True
        else:
            self.busy_since = None
            self.calm_since = self.calm_since or t
            if t - self.calm_since >= 8:
                self.busy = False
        act = self.mac.W.active_win()
        self.full = act is not None and act.fullscreen
        was_game = self.game
        self.game = act is not None and is_game(act)
        if self.game and not was_game and S.get("game_banner", True) and self.mac.W.active != self._game_pid:
            self._game_pid = self.mac.W.active
            self.mac.toast("Game Mode on", "GlassDesk rests while you play", where="top", secs=3)
        on = (S.get("light_busy", True) and self.busy) or (S.get("light_games", True) and self.game) \
            or (S.get("light_fullscreen", True) and self.full) or bool(S.get("low_power"))
        if on != self.app.light_mode:
            self.app.light_mode = on
            self.mac.light_changed()
        return True


def is_game(w):
    if not w.pid:
        return False
    try:
        exe = os.readlink("/proc/%d/exe" % w.pid).lower()
    except Exception:
        exe = ""
    try:
        with open("/proc/%d/cmdline" % w.pid, "rb") as f:
            cmd = f.read(600).decode("utf-8", "replace").lower()
    except Exception:
        cmd = ""
    hay = exe + " " + cmd + " " + (w.wmclass or "").lower()
    if w.app is not None and w.app.category == "Games":
        return True
    return any(h in hay for h in GAME_HINTS) and "steamwebhelper" not in hay


# ------------------------------------------------------------------ hot corners
HOT_ACTIONS = [("", "Nothing"), ("overview", "Window overview"), ("apps", "Applications"), ("spotlight", "Spotlight"),
               ("desktop", "Show the desktop"), ("widgets", "Widget panel"), ("cc", "Control Center")]


class HotCorner(Gtk.Window):
    """A 2 x 2 pixel see-through window in a corner of the screen: the mouse entering it fires the action."""

    def __init__(self, mac, corner):
        super().__init__(type=Gtk.WindowType.POPUP)
        self.mac, self.corner = mac, corner
        vis = self.get_screen().get_rgba_visual()
        if vis is not None:
            self.set_visual(vis)
        self.set_app_paintable(True)
        self.connect("draw", lambda w, cr: (cr.set_operator(cairo.OPERATOR_SOURCE), cr.set_source_rgba(0, 0, 0, 0), cr.paint(), True)[3])
        self.add_events(Gdk.EventMask.ENTER_NOTIFY_MASK)
        self.connect("enter-notify-event", self._enter)
        self._last = 0
        g = macglass.monitor_geometry()
        x = g.x if corner[1] == "l" else g.x + g.width - 2
        y = g.y if corner[0] == "t" else g.y + g.height - 2
        self.set_size_request(2, 2)
        self.move(x, y)
        self.show_all()

    def _enter(self, *a):
        t = time.time()
        if t - self._last < 1.0:
            return False
        self._last = t
        act = self.mac.app.settings.get("hot_corners", {}).get(self.corner, "")
        if act and not self.mac.app.light_mode:
            self.mac.do_action(act)
        return False


# ------------------------------------------------------------------ rounded screen corners
class ScreenCorner(Gtk.Window):
    def __init__(self, app, corner, r):
        super().__init__(type=Gtk.WindowType.POPUP)
        self.corner, self.r = corner, r
        vis = self.get_screen().get_rgba_visual()
        if vis is not None:
            self.set_visual(vis)
        self.set_app_paintable(True)
        self.connect("draw", self._draw)
        self.connect("realize", lambda *a: self.get_window().input_shape_combine_region(cairo.Region(), 0, 0))
        g = macglass.monitor_geometry()
        x = g.x if corner[1] == "l" else g.x + g.width - r
        y = g.y if corner[0] == "t" else g.y + g.height - r
        self.set_size_request(r, r)
        self.move(x, y)
        self.show_all()

    def _draw(self, _w, cr):
        r = self.r
        cr.set_operator(cairo.OPERATOR_SOURCE)
        cr.set_source_rgba(0, 0, 0, 0)
        cr.paint()
        cr.set_operator(cairo.OPERATOR_OVER)
        cx = r if self.corner[1] == "l" else 0
        cy = r if self.corner[0] == "t" else 0
        cr.rectangle(0, 0, r, r)
        cr.new_sub_path()
        cr.arc(cx, cy, r, 0, 2 * math.pi)
        cr.set_fill_rule(cairo.FILL_RULE_EVEN_ODD)
        cr.set_source_rgba(0, 0, 0, 1)
        cr.fill()
        return True


# ------------------------------------------------------------------ light and dark wallpapers
class Wallpapers:
    def __init__(self, app):
        self.app = app
        self.applied = None
        GLib.timeout_add_seconds(5, self.tick)
        GLib.timeout_add_seconds(20, self.tick)

    def tick(self):
        S = self.app.settings
        light, dark = S.get("wall_light", ""), S.get("wall_dark", "")
        if not light and not dark:
            return True
        if winlist.desktop_name() == "gnome" and core.has("gsettings"):
            # GNOME switches between the two by itself
            key = (light, dark)
            if key != self.applied:
                self.applied = key
                if light:
                    core.run(["gsettings", "set", "org.gnome.desktop.background", "picture-uri", GLib.filename_to_uri(light, None)])
                if dark:
                    core.run(["gsettings", "set", "org.gnome.desktop.background", "picture-uri-dark", GLib.filename_to_uri(dark, None)])
            return True
        want = dark if core.system_prefers_dark() else light
        if want and want != self.applied and os.path.exists(want):
            self.applied = want
            core.set_wallpaper(want)
        return True


# ------------------------------------------------------------------ your desktop's own panel
class PanelHider:
    """While the dock is on, your desktop's own panel can auto-hide (and comes back when the dock goes off)."""

    def __init__(self, app):
        self.app = app

    @staticmethod
    def _qdbus():
        for t in ("qdbus6", "qdbus", "qdbus-qt5"):
            if core.has(t):
                return t
        return None

    def available(self):
        de = winlist.desktop_name()
        if de == "kde":
            return bool(self._qdbus())
        if de == "gnome" and core.has("gsettings"):
            return "dash-to-dock" in core.run(["gsettings", "list-schemas"]) or "ubuntu" in (os.environ.get("XDG_CURRENT_DESKTOP", "").lower())
        return False

    def hide(self):
        S = self.app.settings
        de = winlist.desktop_name()
        if S.get("panel_saved"):
            return
        if de == "kde" and self._qdbus():
            out = core.run([self._qdbus(), "org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell.evaluateScript",
                            "print(JSON.stringify(panels().map(function(p){return p.hiding})))"])
            try:
                prev = json.loads(out.strip().splitlines()[-1])
            except Exception:
                prev = None
            if prev is not None:
                S["panel_saved"] = {"kde": prev}
                core.run([self._qdbus(), "org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell.evaluateScript",
                          "panels().forEach(function(p){p.hiding='autohide'})"])
        elif de == "gnome":
            schema = "org.gnome.shell.extensions.dash-to-dock"
            prev = {k: core.run(["gsettings", "get", schema, k]).strip() for k in ("dock-fixed", "autohide", "intellihide")}
            S["panel_saved"] = {"gnome": prev}
            core.run(["gsettings", "set", schema, "dock-fixed", "false"])
            core.run(["gsettings", "set", schema, "autohide", "true"])
            core.run(["gsettings", "set", schema, "intellihide", "true"])
        S.save()

    def restore(self):
        S = self.app.settings
        saved = S.get("panel_saved")
        if not saved:
            return
        if "kde" in saved and self._qdbus():
            modes = json.dumps(saved["kde"])
            core.run([self._qdbus(), "org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell.evaluateScript",
                      "var m=%s; panels().forEach(function(p,i){ if (i < m.length) p.hiding=m[i] })" % modes])
        if "gnome" in saved:
            schema = "org.gnome.shell.extensions.dash-to-dock"
            for k, v in saved["gnome"].items():
                if v in ("true", "false"):
                    core.run(["gsettings", "set", schema, k, v])
        S["panel_saved"] = None
        S.save()


# ------------------------------------------------------------------ simple windows with normal controls
class _Card(Gtk.Window):
    """A small window with GlassDesk's own look (the app's CSS) and normal GTK controls."""

    def __init__(self, app, title, w=460):
        super().__init__(title=title)
        self.app = app
        self.set_default_size(w, -1)
        self.set_position(Gtk.WindowPosition.CENTER)
        self.set_icon_name("glassdesk")
        self.set_keep_above(True)
        self.get_style_context().add_class("gd-settings")
        try:
            from .settings_ui import themed_css
            prov = Gtk.CssProvider()
            prov.load_from_data(themed_css(app.theme))
            Gtk.StyleContext.add_provider_for_screen(self.get_screen(), prov, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
            st = Gtk.Settings.get_default()
            if st:
                st.set_property("gtk-application-prefer-dark-theme", app.theme.dark)
        except Exception as e:
            core.log("card css: %s" % e)
        hb = Gtk.HeaderBar(title=title)
        hb.set_show_close_button(True)
        self.set_titlebar(hb)
        self.box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=12)
        self.box.set_border_width(22)
        self.add(self.box)

    def label(self, s, cls=None, markup=False):
        lb = Gtk.Label(xalign=0)
        if markup:
            lb.set_markup(s)
        else:
            lb.set_text(s)
        lb.set_line_wrap(True)
        lb.set_max_width_chars(56)
        if cls:
            lb.get_style_context().add_class(cls)
        self.box.pack_start(lb, False, False, 0)
        return lb


class MacSetup(_Card):
    """Asked once: turn on the dock and the top bar?"""

    def __init__(self, app, mac):
        super().__init__(app, "New in GlassDesk 3.3", 500)
        self.mac = mac
        S = app.settings
        self.label("<b><big>A Mac desktop for Linux</big></b>", markup=True)
        self.label("GlassDesk 3.3 brings everything from GlassDesk for Windows: a liquid glass dock, a top bar with "
                   "Control Center and widgets, Spotlight and a new Applications window. Your fences and widgets stay as they are.")
        self.cb_dock = Gtk.CheckButton(label="The dock, at the bottom of the screen")
        self.cb_bar = Gtk.CheckButton(label="The top bar (with Control Center and the widget panel)")
        self.cb_dock.set_active(True)
        self.cb_bar.set_active(winlist.desktop_name() != "gnome")
        self.box.pack_start(self.cb_dock, False, False, 0)
        self.box.pack_start(self.cb_bar, False, False, 0)
        self.cb_panel = None
        if mac.panel_hider.available():
            what = "the KDE panel" if winlist.desktop_name() == "kde" else "the Ubuntu Dock"
            self.cb_panel = Gtk.CheckButton(label="Hide %s while the dock is on (it comes back when you turn the dock off)" % what)
            self.cb_panel.set_active(True)
            self.box.pack_start(self.cb_panel, False, False, 0)
        if winlist.session() == "wayland":
            self.label("You're in a Wayland session: the dock shows the open windows of apps that run through XWayland. "
                       "Other apps that are open get their dot, and clicking them brings them up.", "dim")
        self.label("You can change all of this later in Settings › Dock and Settings › Menu Bar.", "dim")
        row = Gtk.Box(spacing=8)
        later = Gtk.Button(label="Not now")
        ok = Gtk.Button(label="Turn on")
        ok.get_style_context().add_class("suggested-action")
        later.connect("clicked", lambda *a: self.done(False))
        ok.connect("clicked", lambda *a: self.done(True))
        row.pack_end(ok, False, False, 0)
        row.pack_end(later, False, False, 0)
        self.box.pack_end(row, False, False, 6)

    def done(self, yes):
        S = self.app.settings
        S["mac_asked"] = True
        if yes:
            S["dock_on"] = self.cb_dock.get_active()
            S["topbar_on"] = self.cb_bar.get_active()
            S["panel_autohide"] = bool(self.cb_panel and self.cb_panel.get_active())
        S.save()
        self.destroy()
        self.app.mac_settings_changed()
        if yes and (S["dock_on"] or S["topbar_on"]):
            self.app.show_good_to_know()


class GoodToKnow(_Card):
    def __init__(self, app):
        super().__init__(app, "Good to know", 560)
        sp = "Super + Space" if app.settings.get("spotlight_key", True) else "off"
        rows = [
            ("Spotlight", "%s (or Ctrl + Shift + Space), or the magnifier in the top bar." % sp),
            ("Applications", "Ctrl + Alt + L, the grid icon in the dock, or <tt>glassdesk --apps</tt>."),
            ("Window overview", "Ctrl + Alt + ↑, or a hot corner. It opens your desktop's own overview."),
            ("Next window of the same app", "Super + ` (the key above Tab)."),
            ("Peek at the desktop", "Ctrl + Alt + Space brings your fences and widgets up over your apps."),
            ("Hide everything", "Double-click an empty spot on the desktop, or Ctrl + Alt + G."),
            ("The dock", "Point at an open app to see its windows. Drag apps to move them, drag one off the dock to remove it. "
                         "Drop files on an app to open them with it, on a folder to move them there, on the Trash to delete them."),
            ("Docks for each moment", "Right-click the dock › Docks › New dock…, then scroll on the dock to switch."),
            ("Fences in the dock", "Right-click a fence › Put in the dock. Click it in the dock to fan its files out."),
            ("Top bar", "Click the clock for your widgets, the switches for Control Center, scroll on the sound icon to change the volume. "
                        "Right-click the bar to choose what it shows."),
            ("Wayland", "Global keys only work while a GlassDesk window or an XWayland app has the focus. For keys that always work, "
                        "add shortcuts in your system settings for <tt>glassdesk --spotlight</tt>, <tt>glassdesk --apps</tt>, "
                        "<tt>glassdesk --control-center</tt> or <tt>glassdesk --overview</tt>."),
        ]
        for t, d in rows:
            self.label("<b>%s</b>\n<span alpha='75%%'>%s</span>" % (GLib.markup_escape_text(t), d), markup=True)
        b = Gtk.Button(label="Got it")
        b.get_style_context().add_class("suggested-action")
        b.connect("clicked", lambda *a: self.destroy())
        self.box.pack_end(b, False, False, 6)

    def open(self):
        self.show_all()
        self.present()


class Feedback(_Card):
    """How's GlassDesk going? Nothing is sent by itself: "Send on GitHub" opens an issue you can read first."""

    USES = ["Fences", "Widgets", "The dock", "The top bar", "Spotlight", "Something else"]

    def __init__(self, app):
        super().__init__(app, "How's GlassDesk going?", 480)
        self.stars = 0
        self.label("<b><big>How's GlassDesk going?</big></b>", markup=True)
        self.label("This is asked only once. GlassDesk has no server, so nothing is sent by itself: “Send on GitHub” opens a "
                   "GitHub issue with your answers that you can read and change before posting it.", "dim")
        self.label("<b>What do you use?</b>", markup=True)
        grid = Gtk.FlowBox()
        grid.set_selection_mode(Gtk.SelectionMode.NONE)
        grid.set_max_children_per_line(3)
        self.checks = []
        for u in self.USES:
            cb = Gtk.CheckButton(label=u)
            self.checks.append(cb)
            grid.add(cb)
        self.box.pack_start(grid, False, False, 0)
        self.label("<b>How many stars?</b>", markup=True)
        row = Gtk.Box(spacing=4)
        self.star_btns = []
        for i in range(5):
            b = Gtk.Button(label="☆")
            b.set_relief(Gtk.ReliefStyle.NONE)
            b.connect("clicked", lambda _b, n=i + 1: self.set_stars(n))
            self.star_btns.append(b)
            row.pack_start(b, False, False, 0)
        self.box.pack_start(row, False, False, 0)
        self.label("<b>How does it help you, or what should it add?</b>", markup=True)
        self.tv = Gtk.TextView()
        self.tv.set_wrap_mode(Gtk.WrapMode.WORD_CHAR)
        self.tv.set_size_request(-1, 90)
        fr = Gtk.Frame()
        fr.add(self.tv)
        self.box.pack_start(fr, False, False, 0)
        row = Gtk.Box(spacing=8)
        star = Gtk.Button(label="★ Star on GitHub")
        star.connect("clicked", lambda *a: core.open_path("https://github.com/%s" % core.REPO))
        later = Gtk.Button(label="No thanks")
        send = Gtk.Button(label="Send on GitHub")
        send.get_style_context().add_class("suggested-action")
        later.connect("clicked", lambda *a: self.finish(False))
        send.connect("clicked", lambda *a: self.finish(True))
        row.pack_start(star, False, False, 0)
        row.pack_end(send, False, False, 0)
        row.pack_end(later, False, False, 0)
        self.box.pack_end(row, False, False, 6)

    def set_stars(self, n):
        self.stars = n
        for i, b in enumerate(self.star_btns):
            b.set_label("★" if i < n else "☆")

    def finish(self, send):
        S = self.app.settings
        S["feedback_done"] = True
        S.save()
        if send:
            buf = self.tv.get_buffer()
            words = buf.get_text(buf.get_start_iter(), buf.get_end_iter(), False).strip()
            uses = [cb.get_label() for cb in self.checks if cb.get_active()]
            body = "**GlassDesk for Linux %s** (%s, %s)\n\n**Uses:** %s\n**Stars:** %s\n\n%s\n" % (
                core.VERSION, winlist.desktop_name(), winlist.session(), ", ".join(uses) or "—",
                ("★" * self.stars + "☆" * (5 - self.stars)) if self.stars else "—", words or "")
            url = "https://github.com/%s/issues/new?%s" % (core.REPO, urllib.parse.urlencode(
                {"title": "Feedback: GlassDesk for Linux %s" % core.VERSION, "body": body, "labels": "feedback"}))
            core.open_path(url)
        self.destroy()


def maybe_ask_feedback(app):
    S = app.settings
    if S.get("feedback_done") or core.PREVIEW:
        return False
    first = S.get("first_seen") or 0
    if not first:
        S["first_seen"] = int(time.time())
        S.save()
        return False
    if time.time() - first < 2 * 86400:
        return False
    if app.light_mode:
        GLib.timeout_add_seconds(600, lambda: (maybe_ask_feedback(app), False)[1])
        return False
    w = Feedback(app)
    w.show_all()
    return False
