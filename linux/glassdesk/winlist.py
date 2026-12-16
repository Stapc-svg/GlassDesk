"""GlassDesk 3.3 for Linux: the open windows and the installed apps, for the dock, the top bar and Applications.

Open windows come from the window manager's standard list (EWMH: _NET_CLIENT_LIST and friends), read
straight from libX11 through ctypes, so nothing extra has to be installed. GlassDesk only reads these
properties and sends the same requests any taskbar sends (activate, minimize, close).

On Wayland, apps can't see each other's windows. GlassDesk runs through XWayland there, so it only sees
the windows of apps that also run through XWayland; for the rest it can still tell that the app is
running (from its process) and show the dot under its icon.

Installed apps come from the .desktop files (Gio.AppInfo), like every Linux app launcher.
"""
import ctypes, ctypes.util, os, re, time
from gi.repository import Gdk, GdkPixbuf, Gio, GLib, Gtk

from . import core

try:
    import gi
    gi.require_version("GdkX11", "3.0")
    from gi.repository import GdkX11
except Exception:   # pragma: no cover
    GdkX11 = None

_U, _I = ctypes.c_ulong, ctypes.c_int


class _Ev(ctypes.Structure):
    _fields_ = [("type", ctypes.c_int), ("serial", ctypes.c_ulong), ("send_event", ctypes.c_int),
                ("display", ctypes.c_void_p), ("window", ctypes.c_ulong), ("atom", ctypes.c_ulong),
                ("pad", ctypes.c_long * 18)]


class _ClientMessage(ctypes.Structure):
    _fields_ = [("type", ctypes.c_int), ("serial", ctypes.c_ulong), ("send_event", ctypes.c_int),
                ("display", ctypes.c_void_p), ("window", ctypes.c_ulong), ("message_type", ctypes.c_ulong),
                ("format", ctypes.c_int), ("data", ctypes.c_long * 5)]


class X11:
    """The few libX11 calls GlassDesk needs. Raises OSError when there's no X server (or XWayland)."""
    _one = None

    @classmethod
    def get(cls):
        if cls._one is None:
            try:
                cls._one = X11()
            except Exception as e:
                core.log("x11: %s" % e)
                cls._one = False
        return cls._one or None

    def __init__(self):
        name = ctypes.util.find_library("X11")
        if not name or not os.environ.get("DISPLAY"):
            raise OSError("no X11")
        x = ctypes.cdll.LoadLibrary(name)
        vp = ctypes.c_void_p
        x.XOpenDisplay.restype = vp
        x.XOpenDisplay.argtypes = [ctypes.c_char_p]
        x.XDefaultRootWindow.restype = _U
        x.XDefaultRootWindow.argtypes = [vp]
        x.XDefaultScreen.argtypes = [vp]
        x.XInternAtom.restype = _U
        x.XInternAtom.argtypes = [vp, ctypes.c_char_p, _I]
        x.XGetWindowProperty.argtypes = [vp, _U, _U, ctypes.c_long, ctypes.c_long, _I, _U, ctypes.POINTER(_U), ctypes.POINTER(_I),
                                         ctypes.POINTER(_U), ctypes.POINTER(_U), ctypes.POINTER(vp)]
        x.XFree.argtypes = [vp]
        x.XSendEvent.argtypes = [vp, _U, _I, ctypes.c_long, vp]
        x.XFlush.argtypes = [vp]
        x.XIconifyWindow.argtypes = [vp, _U, _I]
        x.XSelectInput.argtypes = [vp, _U, ctypes.c_long]
        x.XPending.argtypes = [vp]
        x.XNextEvent.argtypes = [vp, vp]
        x.XConnectionNumber.argtypes = [vp]
        x.XQueryPointer.argtypes = [vp, _U, ctypes.POINTER(_U), ctypes.POINTER(_U), ctypes.POINTER(_I), ctypes.POINTER(_I),
                                    ctypes.POINTER(_I), ctypes.POINTER(_I), ctypes.POINTER(ctypes.c_uint)]
        x.XChangeProperty.argtypes = [vp, _U, _U, _U, _I, _I, vp, _I]
        x.XDeleteProperty.argtypes = [vp, _U, _U]
        x.XSetErrorHandler.restype = vp
        x.XSetErrorHandler.argtypes = [vp]
        self.x = x
        self.d = x.XOpenDisplay(None)
        if not self.d:
            raise OSError("can't open the display")
        # a window can go away between two calls: ignore those errors instead of exiting
        self._handler = ctypes.CFUNCTYPE(ctypes.c_int, vp, vp)(lambda d, e: 0)
        x.XSetErrorHandler(self._handler)
        self.root = x.XDefaultRootWindow(self.d)
        self.screen = x.XDefaultScreen(self.d)
        self._atoms = {}

    def atom(self, name):
        a = self._atoms.get(name)
        if a is None:
            a = self._atoms[name] = self.x.XInternAtom(self.d, name.encode(), 0)
        return a

    def prop(self, w, name, kind="card", length=1 << 20):
        """A window property: 'card' -> list of ints, 'str' -> str, 'atoms' -> list of atom ints."""
        t, f = _U(), _I()
        n, after, data = _U(), _U(), ctypes.c_void_p()
        if self.x.XGetWindowProperty(self.d, w, self.atom(name), 0, length, 0, 0, ctypes.byref(t), ctypes.byref(f),
                                     ctypes.byref(n), ctypes.byref(after), ctypes.byref(data)) != 0 or not data:
            return None
        try:
            if f.value == 32:
                arr = ctypes.cast(data, ctypes.POINTER(ctypes.c_ulong))
                return [arr[i] for i in range(n.value)]
            if f.value == 8:
                raw = ctypes.string_at(data, n.value)
                return raw if kind == "bytes" else raw.decode("utf-8", "replace")
            return None
        finally:
            self.x.XFree(data)

    def send(self, w, name, data, target=None):
        ev = _ClientMessage()
        ev.type = 33                  # ClientMessage
        ev.send_event = 1
        ev.display = self.d
        ev.window = w
        ev.message_type = self.atom(name)
        ev.format = 32
        for i, v in enumerate(data[:5]):
            ev.data[i] = v
        mask = (1 << 20) | (1 << 19)  # SubstructureRedirect | SubstructureNotify
        self.x.XSendEvent(self.d, target or self.root, 0, mask, ctypes.byref(ev))
        self.x.XFlush(self.d)

    def pointer(self):
        r, c = _U(), _U()
        rx, ry, wx, wy, m = _I(), _I(), _I(), _I(), ctypes.c_uint()
        self.x.XQueryPointer(self.d, self.root, ctypes.byref(r), ctypes.byref(c), ctypes.byref(rx), ctypes.byref(ry),
                             ctypes.byref(wx), ctypes.byref(wy), ctypes.byref(m))
        return rx.value, ry.value, m.value

    def set_cardinals(self, w, name, values, kind="CARDINAL"):
        arr = (ctypes.c_ulong * max(1, len(values)))(*values)
        self.x.XChangeProperty(self.d, w, self.atom(name), self.atom(kind), 32, 0, ctypes.cast(arr, ctypes.c_void_p), len(values))
        self.x.XFlush(self.d)

    def delete(self, w, name):
        self.x.XDeleteProperty(self.d, w, self.atom(name))
        self.x.XFlush(self.d)


def xid_of(gtk_window):
    gw = gtk_window.get_window() if gtk_window is not None else None
    if gw is None or GdkX11 is None:
        return 0
    try:
        return gw.get_xid()
    except Exception:
        return 0


def set_strut(gtk_window, side, size, start, end):
    """Keep maximized windows out of the dock's or the top bar's space (like any panel). size 0 = none."""
    X, xid = X11.get(), xid_of(gtk_window)
    if not X or not xid:
        return
    v = [0] * 12
    if size > 0:
        i = {"left": 0, "right": 1, "top": 2, "bottom": 3}[side]
        v[i] = int(size)
        v[4 + 2 * i] = int(start)
        v[5 + 2 * i] = int(end)
        X.set_cardinals(xid, "_NET_WM_STRUT_PARTIAL", v)
        X.set_cardinals(xid, "_NET_WM_STRUT", v[:4])
    else:
        X.delete(xid, "_NET_WM_STRUT_PARTIAL")
        X.delete(xid, "_NET_WM_STRUT")


def set_kde_blur(gtk_window, rects):
    """KDE Plasma's KWin blurs what is behind a window that asks for it: real glass, like Windows' blur.
    rects: [(x, y, w, h)] in window coordinates, or None for no blur. Other desktops ignore it."""
    X, xid = X11.get(), xid_of(gtk_window)
    if not X or not xid:
        return
    if rects:
        vals = []
        for r in rects:
            vals += [int(max(0, r[0])), int(max(0, r[1])), int(max(1, r[2])), int(max(1, r[3]))]
        X.set_cardinals(xid, "_KDE_NET_WM_BLUR_BEHIND_REGION", vals)
    else:
        X.delete(xid, "_KDE_NET_WM_BLUR_BEHIND_REGION")


# ------------------------------------------------------------------ installed apps
CATEGORY_MAP = [
    ("Games", ("Game",)),
    ("Developer Tools", ("Development", "IDE", "Building", "Debugger", "TerminalEmulator")),
    ("Creativity", ("Graphics", "2DGraphics", "3DGraphics", "Photography", "Publishing", "AudioVideoEditing", "Music")),
    ("Productivity", ("Office", "WordProcessor", "Spreadsheet", "Presentation", "Calendar", "ContactManagement",
                      "Finance", "ProjectManagement", "TextEditor", "Education", "Science")),
    ("Social", ("Chat", "InstantMessaging", "Email", "IRCClient", "Telephony", "VideoConference", "News")),
    ("Entertainment", ("AudioVideo", "Video", "Audio", "Player", "TV", "Recorder")),
    ("Utilities", ("Utility", "System", "Settings", "Accessibility", "FileManager", "FileTools", "Archiving",
                   "Monitor", "Security", "Network", "WebBrowser", "Calculator", "Viewer")),
]
CATEGORIES = [c for c, _ in CATEGORY_MAP] + ["Other"]
CATEGORY_ORDER = ["Productivity", "Creativity", "Utilities", "Developer Tools", "Entertainment", "Social", "Games", "Other"]


class App:
    __slots__ = ("id", "name", "info", "icon", "keys", "exe", "category", "wmclass", "comment", "path")

    def __init__(self, info):
        self.info = info
        self.id = info.get_id() or ""
        self.name = info.get_display_name() or info.get_name() or self.id
        self.icon = info.get_icon()
        self.path = info.get_filename() or ""
        exe = info.get_executable() or ""
        self.exe = os.path.basename(exe).lower()
        if self.exe in ("flatpak", "env", "sh", "bash", "snap", "gtk-launch", "python3"):
            cmd = info.get_commandline() or ""
            m = re.search(r"(?:--command=|run\s+)(\S+)", cmd)
            self.exe = os.path.basename(m.group(1)).lower() if m else ""
        self.wmclass = (info.get_startup_wm_class() or "").lower()
        self.comment = info.get_description() or ""
        cats = info.get_categories() or ""
        self.category = "Other"
        for name, keys in CATEGORY_MAP:
            if any(k in cats.split(";") for k in keys):
                self.category = name
                break
        base = self.id[:-8] if self.id.endswith(".desktop") else self.id
        self.keys = {base.lower(), base.lower().split(".")[-1], self.name.lower()}
        if self.exe:
            self.keys.add(self.exe)
        if self.wmclass:
            self.keys.add(self.wmclass)

    def launch(self, files=()):
        try:
            ctx = Gdk.Display.get_default().get_app_launch_context()
            if files:
                self.info.launch_uris([Gio.File.new_for_path(p).get_uri() for p in files], ctx)
            else:
                self.info.launch([], ctx)
            return True
        except Exception as e:
            core.log("launch %s: %s" % (self.id, e))
            return False


class Catalog:
    """Every app that has a .desktop file, refreshed when apps are installed or removed."""
    _apps = None
    _by_id = {}
    _mon = None

    @classmethod
    def apps(cls):
        if cls._apps is None:
            cls.reload()
            if cls._mon is None:
                try:
                    cls._mon = Gio.AppInfoMonitor.get()
                    cls._mon.connect("changed", lambda *a: cls.reload())
                except Exception:
                    pass
        return cls._apps

    @classmethod
    def reload(cls):
        out = []
        seen = set()
        for info in Gio.AppInfo.get_all():
            try:
                if not info.should_show() or info.get_id() in seen:
                    continue
                if isinstance(info, Gio.DesktopAppInfo) and (info.get_nodisplay() or info.get_is_hidden()):
                    continue
                seen.add(info.get_id())
                out.append(App(info))
            except Exception:
                continue
        out.sort(key=lambda a: a.name.lower())
        cls._apps = out
        cls._by_id = {a.id: a for a in out}

    @classmethod
    def by_id(cls, app_id):
        cls.apps()
        a = cls._by_id.get(app_id)
        if a is None and app_id:
            try:
                info = Gio.DesktopAppInfo.new(app_id) if not app_id.startswith("/") else Gio.DesktopAppInfo.new_from_filename(app_id)
                if info is not None:
                    a = App(info)
                    cls._by_id[app_id] = a
            except Exception:
                a = None
        return a

    @classmethod
    def find(cls, *names):
        """The first installed app matching any of these ids or names (for Mac names and defaults)."""
        cls.apps()
        for n in names:
            if not n:
                continue
            n = n.lower()
            a = cls._by_id.get(n if n.endswith(".desktop") else n + ".desktop")
            if a:
                return a
            for a in cls._apps:
                if n in a.keys:
                    return a
        return None

    @classmethod
    def default_for(cls, mime):
        try:
            info = Gio.AppInfo.get_default_for_type(mime, False)
            return cls.by_id(info.get_id()) if info else None
        except Exception:
            return None


# Mac app names -> their usual Linux counterparts (for icon packs and the default dock)
MAC_NAMES = {
    "finder": ("org.gnome.Nautilus", "nautilus", "org.kde.dolphin", "dolphin", "thunar", "nemo", "pcmanfm", "caja"),
    "terminal": ("org.gnome.Terminal", "org.gnome.Console", "org.kde.konsole", "konsole", "xfce4-terminal", "tilix", "xterm"),
    "activity monitor": ("org.gnome.SystemMonitor", "gnome-system-monitor", "org.kde.plasma-systemmonitor", "ksysguard", "htop"),
    "app store": ("org.gnome.Software", "org.kde.discover", "discover", "pamac-manager", "mintinstall"),
    "mail": ("org.mozilla.Thunderbird", "thunderbird", "org.gnome.Evolution", "org.kde.kmail2", "geary"),
    "safari": ("firefox", "org.mozilla.firefox", "google-chrome", "chromium", "brave-browser", "microsoft-edge"),
    "system settings": ("org.gnome.Settings", "gnome-control-center", "systemsettings", "org.kde.systemsettings", "xfce-settings-manager"),
    "calculator": ("org.gnome.Calculator", "org.kde.kcalc", "kcalc", "galculator"),
    "calendar": ("org.gnome.Calendar", "org.kde.merkuro.calendar", "korganizer"),
    "music": ("org.gnome.Rhythmbox3", "rhythmbox", "org.kde.elisa", "spotify", "com.spotify.Client"),
    "photos": ("org.gnome.Loupe", "org.gnome.eog", "eog", "org.kde.gwenview", "shotwell"),
    "textedit": ("org.gnome.TextEditor", "org.gnome.gedit", "org.kde.kate", "org.kde.kwrite", "mousepad", "xed"),
    "preview": ("org.gnome.Evince", "org.gnome.Papers", "org.kde.okular", "okular"),
    "notes": ("org.gnome.TextEditor", "org.kde.kate", "mousepad"),
    "camera": ("org.gnome.Snapshot", "org.gnome.Cheese", "org.kde.kamoso"),
    "maps": ("org.gnome.Maps",),
    "weather": ("org.gnome.Weather", "org.kde.kweather"),
    "clock": ("org.gnome.clocks", "org.kde.kclock"),
    "contacts": ("org.gnome.Contacts",),
    "disk utility": ("org.gnome.DiskUtility", "gnome-disks", "org.kde.partitionmanager"),
    "screenshot": ("org.gnome.Screenshot", "org.kde.spectacle", "flameshot"),
    "visual studio code": ("code", "code-oss", "codium", "com.visualstudio.code"),
}


def default_dock_apps():
    """A first dock: files, browser, mail, music, photos, text editor, terminal, software, settings."""
    picks = []
    for mac in ("finder", "safari", "mail", "music", "photos", "textedit", "calculator", "terminal", "app store", "system settings"):
        a = Catalog.find(*MAC_NAMES[mac])
        if a is None and mac == "safari":
            a = Catalog.default_for("x-scheme-handler/https")
        if a and a.id not in picks:
            picks.append(a.id)
    return picks


# ------------------------------------------------------------------ icons
_icon_cache = {}


def icon_surface(app_or_gicon, size, name_hint=""):
    """A cairo surface of an app icon at size px (from the icon theme). None if nothing is found."""
    import cairo
    gicon = app_or_gicon.icon if isinstance(app_or_gicon, App) else app_or_gicon
    key = (str(gicon) if gicon is not None else name_hint, int(size))
    s = _icon_cache.get(key)
    if s is not None:
        return s
    theme = Gtk.IconTheme.get_default()
    pb = None
    try:
        flags = Gtk.IconLookupFlags.FORCE_SIZE
        if gicon is not None:
            if isinstance(gicon, Gio.FileIcon):
                pb = GdkPixbuf.Pixbuf.new_from_file_at_scale(gicon.get_file().get_path(), size, size, True)
            else:
                inf = theme.lookup_by_gicon(gicon, size, flags)
                pb = inf.load_icon() if inf else None
        if pb is None and name_hint:
            inf = theme.lookup_icon(name_hint, size, flags)
            pb = inf.load_icon() if inf else None
        if pb is None:
            inf = theme.lookup_icon("application-x-executable", size, flags)
            pb = inf.load_icon() if inf else None
    except Exception:
        pb = None
    if pb is None:
        return None
    s = Gdk.cairo_surface_create_from_pixbuf(pb, 1, None)
    _icon_cache[key] = s
    if len(_icon_cache) > 600:
        _icon_cache.pop(next(iter(_icon_cache)))
    return s


def themed_icon(name, size):
    return icon_surface(None, size, name_hint=name)


def file_icon(path, size):
    """The icon the file manager shows for this file (or a small picture of an image)."""
    import cairo
    key = ("file", path, int(size))
    s = _icon_cache.get(key)
    if s is not None:
        return s
    pb = None
    ext = os.path.splitext(path)[1].lower()
    try:
        if ext in (".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".svg") and os.path.getsize(path) < 40 << 20:
            pb = GdkPixbuf.Pixbuf.new_from_file_at_scale(path, size, size, True)
    except Exception:
        pb = None
    if pb is None:
        try:
            if path.endswith(".desktop"):
                info = Gio.DesktopAppInfo.new_from_filename(path)
                if info is not None:
                    return icon_surface(info.get_icon(), size)
            fi = Gio.File.new_for_path(path).query_info("standard::icon", Gio.FileQueryInfoFlags.NONE, None)
            return icon_surface(fi.get_icon(), size)
        except Exception:
            return themed_icon("folder" if os.path.isdir(path) else "text-x-generic", size)
    s = Gdk.cairo_surface_create_from_pixbuf(pb, 1, None)
    _icon_cache[key] = s
    return s


def surface_from_argb(data, w, h):
    """_NET_WM_ICON pixels (straight ARGB in longs) -> premultiplied cairo surface."""
    import cairo
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
    buf = surf.get_data()
    st = surf.get_stride()
    try:
        import numpy as np
        a = np.array(data[: w * h], dtype=np.uint64).astype(np.uint32).reshape(h, w)
        al = (a >> 24) & 255
        r = ((a >> 16) & 255) * al // 255
        g = ((a >> 8) & 255) * al // 255
        b = (a & 255) * al // 255
        out = np.ndarray(shape=(h, st // 4), dtype=np.uint32, buffer=buf)
        out[:, :w] = (al << 24) | (r << 16) | (g << 8) | b
    except Exception:
        mv = memoryview(buf).cast("B")
        for yy in range(h):
            for xx in range(w):
                p = data[yy * w + xx] & 0xFFFFFFFF
                al = p >> 24
                o = yy * st + xx * 4
                mv[o] = (p & 255) * al // 255
                mv[o + 1] = ((p >> 8) & 255) * al // 255
                mv[o + 2] = ((p >> 16) & 255) * al // 255
                mv[o + 3] = al
    surf.mark_dirty()
    return surf


# ------------------------------------------------------------------ open windows
class Win:
    __slots__ = ("xid", "title", "wmclass", "instance", "pid", "hidden", "fullscreen", "app", "gtk_id", "desktop_file",
                 "icon", "thumb", "thumb_at", "geom")

    def __init__(self, xid):
        self.xid = xid
        self.title = self.wmclass = self.instance = self.gtk_id = self.desktop_file = ""
        self.pid = 0
        self.hidden = self.fullscreen = False
        self.app = None
        self.icon = None
        self.thumb = None
        self.thumb_at = 0
        self.geom = None


class Windows:
    """The open windows, kept up to date from X events. Callbacks run on the GTK main loop."""

    SKIP_TYPES = ("_NET_WM_WINDOW_TYPE_DOCK", "_NET_WM_WINDOW_TYPE_DESKTOP", "_NET_WM_WINDOW_TYPE_TOOLBAR",
                  "_NET_WM_WINDOW_TYPE_MENU", "_NET_WM_WINDOW_TYPE_SPLASH", "_NET_WM_WINDOW_TYPE_UTILITY",
                  "_NET_WM_WINDOW_TYPE_NOTIFICATION", "_NET_WM_WINDOW_TYPE_DROPDOWN_MENU",
                  "_NET_WM_WINDOW_TYPE_POPUP_MENU", "_NET_WM_WINDOW_TYPE_TOOLTIP")

    def __init__(self):
        self.X = X11.get()
        self.wins = {}            # xid -> Win
        self.order = []           # stacking order of xids, as the WM lists them
        self.active = 0
        self.listeners = []
        self.running_ids = set()  # app ids with a process running (for Wayland-native apps too)
        self._dirty = 0
        self._watch = 0
        self._proc_at = 0
        self.ok = self.X is not None and bool(self.X.prop(self.X.root, "_NET_SUPPORTED") or [])
        if self.X is not None:
            self.X.x.XSelectInput(self.X.d, self.X.root, 1 << 22)   # PropertyChangeMask
            self.X.x.XFlush(self.X.d)
            fd = self.X.x.XConnectionNumber(self.X.d)
            self._watch = GLib.io_add_watch(fd, GLib.PRIORITY_DEFAULT, GLib.IO_IN, self._on_x)
        self.refresh()
        GLib.timeout_add_seconds(3, self._slow)

    # ---- events
    def _on_x(self, *a):
        X = self.X
        ev = _Ev()
        n = 0
        while X.x.XPending(X.d) and n < 400:
            X.x.XNextEvent(X.d, ctypes.byref(ev))
            n += 1
        if n:
            self.changed_soon()
        return True

    def changed_soon(self, ms=60):
        if not self._dirty:
            self._dirty = GLib.timeout_add(ms, self._dirty_go)

    def _dirty_go(self):
        self._dirty = 0
        self.refresh()
        return False

    def _slow(self):
        # a safety net for missed events, and the process scan for apps whose windows we can't see
        self.refresh()
        return True

    def on_change(self, cb):
        self.listeners.append(cb)

    # ---- reading
    def refresh(self):
        X = self.X
        old_active = self.active
        ids = []
        if X is not None:
            ids = X.prop(X.root, "_NET_CLIENT_LIST_STACKING") or X.prop(X.root, "_NET_CLIENT_LIST") or []
            act = X.prop(X.root, "_NET_ACTIVE_WINDOW")
            self.active = act[0] if act else 0
        own = set()
        try:
            for w in Gtk.Window.list_toplevels():
                xid = xid_of(w)
                if xid:
                    own.add(xid)
        except Exception:
            pass
        new = {}
        for xid in ids:
            if xid in own:
                continue
            w = self.wins.get(xid)
            fresh = w is None
            if fresh:
                w = Win(xid)
                X.x.XSelectInput(X.d, xid, 1 << 22)
            if not self._read(w, fresh):
                continue
            new[xid] = w
        self.wins = new
        self.order = [x for x in ids if x in new]
        now = time.time()
        if now - self._proc_at > 2.5:
            self._proc_at = now
            self.running_ids = self._scan_procs()
        for w in new.values():
            if w.app is not None:
                self.running_ids.add(w.app.id)
        if old_active != self.active and old_active in self.wins:
            pass
        for cb in list(self.listeners):
            try:
                cb()
            except Exception as e:
                core.log("windows listener: %s" % e)

    def _read(self, w, fresh):
        X = self.X
        types = X.prop(w.xid, "_NET_WM_WINDOW_TYPE") or []
        skip = {X.atom(n) for n in self.SKIP_TYPES}
        if any(t in skip for t in types):
            return False
        state = X.prop(w.xid, "_NET_WM_STATE") or []
        if X.atom("_NET_WM_STATE_SKIP_TASKBAR") in state:
            return False
        if X.atom("_NET_WM_WINDOW_TYPE_DIALOG") in types and X.prop(w.xid, "WM_TRANSIENT_FOR"):
            return False
        w.hidden = X.atom("_NET_WM_STATE_HIDDEN") in state
        w.fullscreen = X.atom("_NET_WM_STATE_FULLSCREEN") in state
        w.title = X.prop(w.xid, "_NET_WM_NAME", "str") or X.prop(w.xid, "WM_NAME", "str") or ""
        if fresh:
            cls = X.prop(w.xid, "WM_CLASS", "str") or ""
            parts = cls.split("\0")
            w.instance = parts[0] if parts else ""
            w.wmclass = parts[1] if len(parts) > 1 else w.instance
            pid = X.prop(w.xid, "_NET_WM_PID")
            w.pid = pid[0] if pid else 0
            w.gtk_id = X.prop(w.xid, "_GTK_APPLICATION_ID", "str") or ""
            w.desktop_file = X.prop(w.xid, "_KDE_NET_WM_DESKTOP_FILE", "str") or X.prop(w.xid, "_BAMF_DESKTOP_FILE", "str") or ""
            w.app = match_app(w)
        return True

    def _scan_procs(self):
        """App ids whose program is running (from /proc), for apps whose windows can't be seen."""
        exes = set()
        uid = os.getuid()
        try:
            for pid in os.listdir("/proc"):
                if not pid.isdigit():
                    continue
                try:
                    if os.stat("/proc/" + pid).st_uid != uid:
                        continue
                    with open("/proc/%s/cmdline" % pid, "rb") as f:
                        argv = f.read(400).split(b"\0")
                    if argv and argv[0]:
                        exes.add(os.path.basename(argv[0].decode("utf-8", "replace")).lower())
                        if len(argv) > 1 and argv[0].endswith((b"python3", b"python")) and argv[1]:
                            exes.add(os.path.basename(argv[1].decode("utf-8", "replace")).lower())
                    with open("/proc/%s/comm" % pid) as f:
                        exes.add(f.read().strip().lower())
                except Exception:
                    continue
        except Exception:
            return set()
        out = set()
        for a in Catalog.apps():
            if a.exe and a.exe in exes:
                out.add(a.id)
        return out

    # ---- the windows of an app
    def of_app(self, app_id):
        return [w for x, w in self._ordered() if w.app is not None and w.app.id == app_id]

    def unmatched(self):
        """Open windows of apps that aren't installed with a .desktop file, grouped by window class."""
        groups = {}
        for x, w in self._ordered():
            if w.app is None:
                groups.setdefault(w.wmclass or w.instance or str(w.xid), []).append(w)
        return groups

    def _ordered(self):
        return [(x, self.wins[x]) for x in self.order if x in self.wins]

    def active_win(self):
        return self.wins.get(self.active)

    def minimized(self):
        return [w for x, w in self._ordered() if w.hidden]

    # ---- actions
    def activate(self, w):
        if self.X is None:
            return
        self.X.send(w.xid, "_NET_ACTIVE_WINDOW", [2, int(Gtk.get_current_event_time() or 0), 0])
        self.changed_soon(120)

    def minimize(self, w):
        if self.X is None:
            return
        self.grab_thumb(w, force=True)
        self.X.x.XIconifyWindow(self.X.d, w.xid, self.X.screen)
        self.X.x.XFlush(self.X.d)
        self.changed_soon(120)

    def close(self, w):
        if self.X is None:
            return
        self.X.send(w.xid, "_NET_CLOSE_WINDOW", [int(Gtk.get_current_event_time() or 0), 2])
        self.changed_soon(300)

    def window_icon(self, w, size):
        """The window's own icon (_NET_WM_ICON), for apps without a .desktop file."""
        if w.icon is not None:
            return w.icon
        data = self.X.prop(w.xid, "_NET_WM_ICON") if self.X else None
        best = None
        i = 0
        while data and i + 2 < len(data):
            iw, ih = data[i], data[i + 1]
            if iw <= 0 or ih <= 0 or i + 2 + iw * ih > len(data):
                break
            if best is None or abs(iw - size) < abs(best[0] - size) or (best[0] < size <= iw):
                best = (iw, ih, i + 2)
            i += 2 + iw * ih
        if best:
            iw, ih, off = best
            w.icon = surface_from_argb(data[off: off + iw * ih], iw, ih)
        return w.icon

    def grab_thumb(self, w, force=False, max_side=420):
        """A small picture of a window, while it is on screen (kept for when it gets minimized)."""
        if GdkX11 is None or w is None or (w.hidden and not force):
            return w.thumb if w else None
        now = time.time()
        if not force and w.thumb is not None and now - w.thumb_at < 4:
            return w.thumb
        try:
            disp = Gdk.Display.get_default()
            gw = GdkX11.X11Window.foreign_new_for_display(disp, w.xid)
            if gw is None:
                return w.thumb
            ww, wh = gw.get_width(), gw.get_height()
            if ww < 8 or wh < 8:
                return w.thumb
            pb = Gdk.pixbuf_get_from_window(gw, 0, 0, ww, wh)
            if pb is not None:
                k = min(1.0, max_side / float(max(ww, wh)))
                pb = pb.scale_simple(max(1, int(ww * k)), max(1, int(wh * k)), GdkPixbuf.InterpType.BILINEAR)
                w.thumb = Gdk.cairo_surface_create_from_pixbuf(pb, 1, None)
                w.thumb_at = now
        except Exception as e:
            core.log("thumb: %s" % e)
        return w.thumb


def match_app(w):
    """Which installed app a window belongs to."""
    if w.gtk_id:
        a = Catalog.by_id(w.gtk_id + ".desktop")
        if a:
            return a
    if w.desktop_file:
        d = os.path.basename(w.desktop_file)
        a = Catalog.by_id(d if d.endswith(".desktop") else d + ".desktop")
        if a:
            return a
    cls, inst = (w.wmclass or "").lower(), (w.instance or "").lower()
    apps = Catalog.apps()
    for a in apps:
        if a.wmclass and a.wmclass in (cls, inst):
            return a
    exe = ""
    if w.pid:
        try:
            exe = os.path.basename(os.readlink("/proc/%d/exe" % w.pid)).lower()
        except Exception:
            exe = ""
    for key in (cls, inst):
        if not key:
            continue
        a = Catalog.by_id(key + ".desktop")
        if a:
            return a
    for a in apps:
        if (cls and cls in a.keys) or (inst and inst in a.keys) or (exe and exe == a.exe):
            return a
    return None


_windows = None


def windows():
    global _windows
    if _windows is None:
        _windows = Windows()
    return _windows


def session():
    """'x11', 'wayland' or 'none'."""
    if os.environ.get("XDG_SESSION_TYPE") == "wayland" or os.environ.get("WAYLAND_DISPLAY"):
        return "wayland"
    return "x11" if os.environ.get("DISPLAY") else "none"


def desktop_name():
    d = (os.environ.get("XDG_CURRENT_DESKTOP") or os.environ.get("DESKTOP_SESSION") or "").lower()
    if "kde" in d or "plasma" in d:
        return "kde"
    if "gnome" in d or "ubuntu" in d or "unity" in d or "pop" in d:
        return "gnome"
    if "xfce" in d:
        return "xfce"
    if "cinnamon" in d or "x-cinnamon" in d:
        return "cinnamon"
    return d or "other"


def show_overview():
    """Mission Control on Linux: the desktop's own window overview."""
    de = desktop_name()
    if de == "gnome" and core.has("gdbus"):
        core.run(["gdbus", "call", "--session", "--dest", "org.gnome.Shell", "--object-path", "/org/gnome/Shell",
                  "--method", "org.freedesktop.DBus.Properties.Set", "org.gnome.Shell", "OverviewActive", "<true>"])
        return True
    if de == "kde":
        for tool in ("qdbus6", "qdbus", "qdbus-qt5"):
            if core.has(tool):
                core.run([tool, "org.kde.kglobalaccel", "/component/kwin", "org.kde.kglobalaccel.Component.invokeShortcut", "Overview"])
                return True
        if core.has("gdbus"):
            core.run(["gdbus", "call", "--session", "--dest", "org.kde.kglobalaccel", "--object-path", "/component/kwin",
                      "--method", "org.kde.kglobalaccel.Component.invokeShortcut", "Overview"])
            return True
    if de == "cinnamon" and core.has("gdbus"):
        core.run(["gdbus", "call", "--session", "--dest", "org.Cinnamon", "--object-path", "/org/Cinnamon",
                  "--method", "org.Cinnamon.ShowExpo"])
        return True
    return False


def show_desktop(on=True):
    X = X11.get()
    if X:
        X.send(X.root, "_NET_SHOWING_DESKTOP", [1 if on else 0])
