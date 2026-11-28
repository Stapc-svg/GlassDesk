"""GlassDesk 2.2 for Linux: double-click the desktop to hide everything, and peek (Ctrl + Alt + Space).

Double-click: a few times a second GlassDesk asks the X server where the pointer is and whether the
left button is down (XQueryPointer, the same call any app can make). When two clicks land on the
desktop itself, every panel hides, and the desktop icons too. This needs X11: on Wayland, apps can't
see clicks outside their own windows, so use the tray menu or Ctrl + Alt + G there.
"""
import ctypes, ctypes.util, os, time
import cairo
from gi.repository import Gdk, GLib, Gtk

from . import core


class _X11:
    """Just enough of libX11, through ctypes."""

    def __init__(self):
        name = ctypes.util.find_library("X11")
        if not name or not os.environ.get("DISPLAY") or os.environ.get("XDG_SESSION_TYPE") == "wayland":
            raise OSError("no X11")
        x = ctypes.cdll.LoadLibrary(name)
        x.XOpenDisplay.restype = ctypes.c_void_p
        x.XOpenDisplay.argtypes = [ctypes.c_char_p]
        x.XDefaultRootWindow.restype = ctypes.c_ulong
        x.XDefaultRootWindow.argtypes = [ctypes.c_void_p]
        u, i = ctypes.c_ulong, ctypes.c_int
        x.XQueryPointer.argtypes = [ctypes.c_void_p, u, ctypes.POINTER(u), ctypes.POINTER(u), ctypes.POINTER(i), ctypes.POINTER(i),
                                    ctypes.POINTER(i), ctypes.POINTER(i), ctypes.POINTER(ctypes.c_uint)]
        x.XInternAtom.restype = u
        x.XInternAtom.argtypes = [ctypes.c_void_p, ctypes.c_char_p, i]
        x.XGetWindowProperty.argtypes = [ctypes.c_void_p, u, u, ctypes.c_long, ctypes.c_long, i, u, ctypes.POINTER(u), ctypes.POINTER(i),
                                         ctypes.POINTER(ctypes.c_ulong), ctypes.POINTER(ctypes.c_ulong), ctypes.POINTER(ctypes.c_void_p)]
        x.XQueryTree.argtypes = [ctypes.c_void_p, u, ctypes.POINTER(u), ctypes.POINTER(u), ctypes.POINTER(ctypes.POINTER(u)), ctypes.POINTER(ctypes.c_uint)]
        x.XFree.argtypes = [ctypes.c_void_p]
        self.x = x
        self.d = x.XOpenDisplay(None)
        if not self.d:
            raise OSError("no display")
        self.root = x.XDefaultRootWindow(self.d)
        self.a_type = x.XInternAtom(self.d, b"_NET_WM_WINDOW_TYPE", 0)
        self.a_desk = x.XInternAtom(self.d, b"_NET_WM_WINDOW_TYPE_DESKTOP", 0)

    def pointer(self):
        """(button 1 down, the top-level window under the pointer: 0 = the bare root window)."""
        r, c = ctypes.c_ulong(), ctypes.c_ulong()
        rx, ry, wx, wy, m = ctypes.c_int(), ctypes.c_int(), ctypes.c_int(), ctypes.c_int(), ctypes.c_uint()
        self.x.XQueryPointer(self.d, self.root, ctypes.byref(r), ctypes.byref(c), ctypes.byref(rx), ctypes.byref(ry),
                             ctypes.byref(wx), ctypes.byref(wy), ctypes.byref(m))
        return bool(m.value & (1 << 8)), c.value, (rx.value, ry.value)

    def _is_desktop(self, w):
        t, f = ctypes.c_ulong(), ctypes.c_int()
        n, after, data = ctypes.c_ulong(), ctypes.c_ulong(), ctypes.c_void_p()
        if self.x.XGetWindowProperty(self.d, w, self.a_type, 0, 16, 0, 4, ctypes.byref(t), ctypes.byref(f),
                                     ctypes.byref(n), ctypes.byref(after), ctypes.byref(data)) != 0 or not data:
            return None
        try:
            atoms = ctypes.cast(data, ctypes.POINTER(ctypes.c_ulong))
            return any(atoms[i] == self.a_desk for i in range(n.value))
        finally:
            self.x.XFree(data)

    def is_desktop(self, w, depth=0):
        """True when w (or the program window inside its frame) is the desktop."""
        if w == 0:
            return True
        k = self._is_desktop(w)
        if k is not None:
            return k
        if depth >= 2:
            return False
        r, p = ctypes.c_ulong(), ctypes.c_ulong()
        kids, n = ctypes.POINTER(ctypes.c_ulong)(), ctypes.c_uint()
        if not self.x.XQueryTree(self.d, w, ctypes.byref(r), ctypes.byref(p), ctypes.byref(kids), ctypes.byref(n)):
            return False
        try:
            return any(self.is_desktop(kids[i], depth + 1) for i in range(n.value))
        finally:
            if kids:
                self.x.XFree(kids)


class DoubleClick:
    def __init__(self, app):
        self.app = app
        self.x = None
        try:
            self.x = _X11()
        except Exception as e:
            core.log("double-click: %s" % e)
        self.down = False
        self.last = (0, (0, 0), 0)
        self.armed = False
        self._id = 0

    @property
    def works(self):
        return self.x is not None

    def set_enabled(self, on):
        if on and self.x and not self._id:
            self._id = GLib.timeout_add(25, self.check)
        elif not on and self._id:
            GLib.source_remove(self._id)
            self._id = 0

    def check(self):
        try:
            down, win, pos = self.x.pointer()
        except Exception:
            return True
        if down == self.down:
            return True
        self.down = down
        if down:
            st = Gtk.Settings.get_default()
            ms = st.get_property("gtk-double-click-time") if st else 400
            dist = st.get_property("gtk-double-click-distance") if st else 5
            t0, p0, w0 = self.last
            now = time.time() * 1000
            if t0 and now - t0 <= ms and abs(pos[0] - p0[0]) <= dist * 2 and abs(pos[1] - p0[1]) <= dist * 2 and win == w0:
                self.armed, self.last = True, (0, (0, 0), 0)
            else:
                self.armed = False
                self.last = (now, pos, win)
        elif self.armed:
            self.armed = False
            _d, w, _p = self.x.pointer()
            # a desktop with icons: a double-click there may be opening a file, so only when GlassDesk hides them
            if w == 0 or (self.x.is_desktop(w) and self.app.settings["hide_desktop_icons"]):
                self.app.toggle_clean()
        return True


class PeekShade(Gtk.Window):
    """A dark see-through layer over the apps while peeking. Clicking it ends the peek."""

    def __init__(self, app):
        super().__init__(type=Gtk.WindowType.TOPLEVEL)
        self.app = app
        vis = self.get_screen().get_rgba_visual()
        if vis is not None:
            self.set_visual(vis)
        self.set_app_paintable(True)
        self.set_decorated(False)
        self.set_skip_taskbar_hint(True)
        self.set_skip_pager_hint(True)
        self.set_keep_above(True)
        self.set_title("GlassDesk peek")
        scr = Gdk.Screen.get_default()
        self.move(0, 0)
        self.resize(scr.get_width(), scr.get_height())
        self.alpha = 0.0
        self.t0 = time.time()
        self.add_events(Gdk.EventMask.BUTTON_PRESS_MASK | Gdk.EventMask.KEY_PRESS_MASK)
        self.connect("draw", self._draw)
        self.connect("button-press-event", lambda *a: app.end_peek())
        self.connect("key-press-event", lambda w, e: app.end_peek() if e.keyval == Gdk.KEY_Escape else None)
        GLib.timeout_add(16, self._fade)

    def _fade(self):
        self.alpha = min(0.45, 0.45 * (time.time() - self.t0) / 0.16)
        self.queue_draw()
        return self.alpha < 0.45

    def _draw(self, _w, cr):
        cr.set_operator(cairo.OPERATOR_SOURCE)
        cr.set_source_rgba(0, 0, 0, self.alpha)
        cr.paint()
        return True
