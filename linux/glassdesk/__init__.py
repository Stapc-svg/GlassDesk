"""GlassDesk for Linux."""
import os

# core imports GTK. Select the backend before that first import.
if (os.environ.get("XDG_SESSION_TYPE") == "wayland"
        and os.environ.get("DISPLAY")
        and not os.environ.get("GLASSDESK_NATIVE_WAYLAND")):
    os.environ.setdefault("GDK_BACKEND", "x11")

from .core import VERSION
