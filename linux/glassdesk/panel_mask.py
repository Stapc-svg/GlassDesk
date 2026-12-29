"""Temporary X11 bounding shape on the GTK display connection."""
import ctypes as c
from functools import lru_cache


@lru_cache(maxsize=1)
def _backend():
    gdk = c.CDLL("libgdk-3.so.0")
    ext = c.CDLL("libXext.so.6")
    gdk.gdk_display_get_default.restype = c.c_void_p
    gdk.gdk_x11_display_get_xdisplay.argtypes = [c.c_void_p]
    gdk.gdk_x11_display_get_xdisplay.restype = c.c_void_p
    display = gdk.gdk_x11_display_get_xdisplay(gdk.gdk_display_get_default())
    if not display:
        raise RuntimeError("X11 display unavailable")
    args = [c.c_void_p, c.c_ulong, c.c_int, c.c_int, c.c_int]
    ext.XShapeCombineRectangles.argtypes = args + [c.c_void_p, c.c_int, c.c_int, c.c_int]
    ext.XShapeCombineRectangles.restype = None
    ext.XShapeCombineMask.argtypes = args + [c.c_ulong, c.c_int]
    ext.XShapeCombineMask.restype = None
    return display, ext


def set_mask(window, hidden):
    xid = window.get_xid()  # Skip native Wayland before accessing Xlib.
    display, ext = _backend()
    # ShapeBounding = 0, ShapeSet = 0. An empty list conceals the
    # entire window. A None pixmap restores default bounds at any size.
    if hidden:
        ext.XShapeCombineRectangles(display, xid, 0, 0, 0, None, 0, 0, 0)
    else:
        ext.XShapeCombineMask(display, xid, 0, 0, 0, 0, 0)
