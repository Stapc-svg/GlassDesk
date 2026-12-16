"""The Settings window."""
import os, datetime
from gi.repository import Gtk, Gdk, GLib

from . import core

CSS = b"""
.gd-settings { background: #12141c; color: #eef1f8; }
.gd-settings stacksidebar, .gd-settings stacksidebar list { background: #0d0f15; border-right: 1px solid rgba(255,255,255,0.06); }
.gd-settings stacksidebar row { padding: 10px 16px; color: rgba(238,241,248,0.75); }
.gd-settings stacksidebar row:selected { background: rgba(124,156,255,0.22); color: #fff; border-radius: 10px; }
.gd-settings .page-title { font-size: 22px; font-weight: 700; margin-bottom: 6px; }
.gd-settings .section { font-size: 11px; font-weight: 700; letter-spacing: 1px; color: rgba(238,241,248,0.5); margin-top: 14px; }
.gd-settings .card { background: rgba(255,255,255,0.045); border: 1px solid rgba(255,255,255,0.08); border-radius: 14px; }
.gd-settings .card row { padding: 10px 14px; background: transparent; }
.gd-settings .card row:hover { background: rgba(255,255,255,0.03); }
.gd-settings .sub { color: rgba(238,241,248,0.55); font-size: 12px; }
.gd-settings .title { font-size: 14px; }
.gd-settings label { color: #eef1f8; }
.gd-settings .sub, .gd-settings label.sub { color: rgba(238,241,248,0.55); }
.gd-settings .section, .gd-settings label.section { color: rgba(238,241,248,0.5); }
.gd-settings button, .gd-settings combobox button, .gd-settings spinbutton, .gd-settings spinbutton entry, .gd-settings spinbutton button {
  border-radius: 9px; padding: 6px 14px; background: #232735; background-image: none; color: #eef1f8;
  border: 1px solid rgba(255,255,255,0.10); box-shadow: none; text-shadow: none; }
.gd-settings button:hover { background: #2c3142; }
.gd-settings button label { color: inherit; }
.gd-settings scale trough { background: rgba(255,255,255,0.12); border: none; min-height: 4px; }
.gd-settings scale highlight { background: #7C9CFF; border: none; }
.gd-settings scale slider { background: #fff; border: none; min-width: 16px; min-height: 16px; }
.gd-settings switch { background: rgba(255,255,255,0.15); border: none; }
.gd-settings switch:checked { background: #7C9CFF; }
.gd-settings switch slider { background: #fff; border: none; }
.gd-settings menu, .gd-settings .menu { background: #232735; color: #eef1f8; }
.gd-settings button.suggested-action { background: #7C9CFF; color: #0b1020; border: none; }
.gd-settings button.suggested-action label { color: #0b1020; }
.gd-settings .gd-side { background: #0d0f15; border-right: 1px solid rgba(255,255,255,0.06); }
.gd-settings .gd-sidelist, .gd-settings .gd-sidelist row { background: transparent; }
.gd-settings .gd-sidelist row { padding: 6px 10px; margin: 1px 8px; border-radius: 8px; color: rgba(238,241,248,0.85); }
.gd-settings .gd-sidelist row:selected { background: #7C9CFF; color: #FFFFFF; }
.gd-settings .gd-sidelist row:selected label { color: #FFFFFF; }
.gd-settings .gd-me { padding: 10px; border-radius: 12px; background: rgba(255,255,255,0.05); }
.gd-settings entry { background: rgba(255,255,255,0.08); color: #eef1f8; border: 1px solid rgba(255,255,255,0.10); border-radius: 9px; box-shadow: none; }
.gd-settings row.gd-flash { background: rgba(124,156,255,0.28); }
.gd-settings headerbar { background: #0d0f15; border-bottom: 1px solid rgba(255,255,255,0.06); color: #fff; }
"""


GLASS_CSS = """
.gd-settings.gd-glass { background: transparent; }
.gd-settings.gd-glass stacksidebar, .gd-settings.gd-glass stacksidebar list { background: rgba(0,0,0,0.16); }
.gd-settings.gd-glass .gd-side { background: rgba(0,0,0,0.16); }
.gd-settings.gd-glass scrolledwindow, .gd-settings.gd-glass viewport, .gd-settings.gd-glass stack { background: transparent; }
.gd-settings scrollbar, .gd-settings scrollbar contents, .gd-settings scrollbar trough { background: transparent; border: none; }
.gd-settings scrollbar slider { min-width: 5px; min-height: 40px; border-radius: 99px; border: none; margin: 3px; background: rgba(255,255,255,0.28); }
.gd-settings scrollbar slider:hover { min-width: 7px; background: rgba(255,255,255,0.45); }
.gd-settings scrollbar slider:active { background: rgba(255,255,255,0.6); }
.gd-settings scrollbar button { min-width: 0; min-height: 0; padding: 0; border: none; background: transparent; }
"""


def themed_css(T):
    """The Settings window in the colors of the theme you picked."""
    hx = core.rgb_hex
    css = CSS.decode()
    light = not T.dark
    for old, new in (("#12141c", hx(T.ui_bg)), ("#0d0f15", hx(T.ui_side)), ("#7C9CFF", hx(T.accent)),
                     ("#232735", hx(T.ui_card if light else core.mix(T.ui_card, (1, 1, 1), 0.05))),
                     ("#2c3142", hx(core.mix(T.ui_card, T.accent, 0.15))), ("#eef1f8", hx(T.ui_text)), ("#0b1020", "#FFFFFF")):
        css = css.replace(old, new)
    css += GLASS_CSS
    if light:
        css = css.replace("rgba(238,241,248", "rgba(20,22,34").replace("rgba(255,255,255,0.0", "rgba(0,0,0,0.0") \
                 .replace("rgba(255,255,255,0.1", "rgba(0,0,0,0.1").replace("rgba(255,255,255,0.12)", "rgba(0,0,0,0.12)") \
                 .replace("rgba(255,255,255,0.15)", "rgba(0,0,0,0.15)").replace("color: #fff;", "color: %s;" % hx(T.ui_text))
    return css.encode()


class LookCard(Gtk.DrawingArea):
    """A small preview of one theme for the gallery."""

    def __init__(self, win, look):
        super().__init__()
        self.win, self.look = win, look
        # 2.2.3 (issue #54): the card has no window of its own, so clicks go to the FlowBox around it, which
        # picks the theme (child-activated). Before, the card waited for a button release that the FlowBox
        # had already taken, so clicking a theme did nothing.
        self.set_has_window(False)
        self.set_size_request(132, 112)
        self.hot = False                       # set by the FlowBox while the mouse is over this card
        self.connect("draw", self.draw)
        self.set_tooltip_text("%s: %s" % (look["name"], look["desc"]))

    def draw(self, _w, cr):
        import cairo, math
        from .glass import rounded, text
        L = self.look
        T = self.win.app.theme
        w = self.get_allocated_width()
        sh = 76
        dark = T.dark if L["mode"] == "auto" else L["mode"] == "dark"
        top, bot = L["dark"] if dark else L["light"]
        acc = core.hex_rgb(L["accent"])
        # stage: a little wallpaper
        rounded(cr, 1, 1, w - 2, sh, 12)
        g = cairo.LinearGradient(0, 0, w, sh)
        g.add_color_stop_rgb(0, 0.32, 0.22, 0.62)
        g.add_color_stop_rgb(1, 0.78, 0.3, 0.55)
        cr.set_source(g)
        cr.fill()
        # mini panel in the theme's colors
        px, py, pw, ph = 16, 14, w - 32, sh - 26
        rr = max(4, L["radius"] * 0.5)
        rounded(cr, px, py, pw, ph, rr)
        g = cairo.LinearGradient(0, py, 0, py + ph)
        a = 1 if L["solid"] else 0.55 + L["tint"] / 250
        g.add_color_stop_rgba(0, *(top + (a,)))
        g.add_color_stop_rgba(1, *(bot + (a,)))
        cr.set_source(g)
        cr.fill_preserve()
        cr.set_source_rgba(*(acc + (0.9,)) if L["neon"] else (1, 1, 1, 0.35))
        cr.set_line_width(1.6 if L["neon"] else 1)
        cr.stroke()
        tc = (1, 1, 1) if dark else (0.1, 0.1, 0.14)
        cr.set_source_rgb(*acc)
        cr.arc(px + 12, py + 12, 3.5, 0, 2 * math.pi)
        cr.fill()
        for i, (ww, al) in enumerate(((0.45, 0.28 if dark else 0.35), (0.7, 0.42 if dark else 0.5))):   # see-through, not bright white
            rounded(cr, px + 22 if i == 0 else px + 10, py + 9 + i * 12, pw * ww, 6, 3)
            cr.set_source_rgba(*(tc + (al,)))
            cr.fill()
        rounded(cr, px + 10, py + ph - 11, pw - 20, 4, 2)
        cr.set_source_rgba(*(tc + (0.14,)))
        cr.fill()
        rounded(cr, px + 10, py + ph - 11, (pw - 20) * 0.6, 4, 2)
        cr.set_source_rgb(*acc)
        cr.fill()
        sel = self.win.S.get("look") == L["id"]
        if sel or self.hot:
            rounded(cr, 1, 1, w - 2, sh, 12)
            cr.set_source_rgba(*(T.accent + (1,)) if sel else (1, 1, 1, 0.5))
            cr.set_line_width(2.5 if sel else 1.2)
            cr.stroke()
        text(cr, L["name"], 2, sh + 6, w - 4, size=9.6, bold=True, color=T.ui_text + (1,))
        text(cr, L["desc"], 2, sh + 22, w - 4, size=8, color=T.ui_sub + (1,))
        return True


def draw_side_icon(cr, n, color, glyph):
    """A small rounded square in a color with a white symbol, like the icons in System Settings."""
    import cairo, math
    from .glass import rounded
    rounded(cr, 0.5, 0.5, n - 1, n - 1, n * 0.24)
    g = cairo.LinearGradient(0, 0, 0, n)
    g.add_color_stop_rgb(0, *core.mix(color, (1, 1, 1), 0.18))
    g.add_color_stop_rgb(1, *color)
    cr.set_source(g)
    cr.fill()
    if glyph is None:
        return True
    cr.set_source_rgba(1, 1, 1, 0.96)
    cr.set_line_width(n * 0.08)
    cr.set_line_cap(cairo.LINE_CAP_ROUND)
    cr.set_line_join(cairo.LINE_JOIN_ROUND)
    c, k = n / 2.0, n / 24.0
    if glyph == "gear":
        for i in range(8):
            a = i * math.pi / 4
            cr.move_to(c + math.cos(a) * 5 * k, c + math.sin(a) * 5 * k)
            cr.line_to(c + math.cos(a) * 8 * k, c + math.sin(a) * 8 * k)
        cr.stroke()
        cr.arc(c, c, 5.2 * k, 0, 2 * math.pi)
        cr.stroke()
    elif glyph == "half":
        cr.arc(c, c, 7 * k, 0, 2 * math.pi)
        cr.stroke()
        cr.arc(c, c, 7 * k, math.pi / 2, 3 * math.pi / 2)
        cr.fill()
    elif glyph == "drop":
        cr.move_to(c, 4 * k)
        cr.curve_to(c + 8 * k, 12 * k, c + 6 * k, 20 * k, c, 20 * k)
        cr.curve_to(c - 6 * k, 20 * k, c - 8 * k, 12 * k, c, 4 * k)
        cr.fill()
    elif glyph == "widgets":
        for (x, y) in ((5, 5), (13, 5), (5, 13), (13, 13)):
            rounded(cr, x * k, y * k, 6 * k, 6 * k, 1.6 * k)
            cr.fill()
    elif glyph == "fence":
        rounded(cr, 4 * k, 6 * k, 16 * k, 13 * k, 2.5 * k)
        cr.stroke()
        cr.move_to(4 * k, 10 * k); cr.line_to(20 * k, 10 * k)
        cr.stroke()
    elif glyph == "dock":
        rounded(cr, 3 * k, 14 * k, 18 * k, 6 * k, 2.5 * k)
        cr.fill()
        for x in (6, 10.5, 15):
            rounded(cr, x * k, 9 * k, 3.5 * k, 3.5 * k, 1 * k)
            cr.fill()
    elif glyph == "bar":
        rounded(cr, 3 * k, 4 * k, 18 * k, 5 * k, 1.5 * k)
        cr.fill()
        rounded(cr, 3 * k, 4 * k, 18 * k, 16 * k, 2.5 * k)
        cr.stroke()
    elif glyph == "search":
        cr.arc(10.5 * k, 10.5 * k, 5 * k, 0, 2 * math.pi)
        cr.stroke()
        cr.move_to(14.5 * k, 14.5 * k); cr.line_to(19 * k, 19 * k)
        cr.stroke()
    elif glyph == "windows":
        rounded(cr, 3 * k, 6 * k, 12 * k, 10 * k, 2 * k)
        cr.stroke()
        rounded(cr, 9 * k, 9 * k, 12 * k, 10 * k, 2 * k)
        cr.fill()
    elif glyph == "leaf":
        cr.move_to(5 * k, 19 * k)
        cr.curve_to(5 * k, 8 * k, 12 * k, 5 * k, 19 * k, 5 * k)
        cr.curve_to(19 * k, 13 * k, 14 * k, 19 * k, 5 * k, 19 * k)
        cr.fill()
    elif glyph == "backup":
        cr.arc(c, c, 7 * k, -math.pi * 0.9, math.pi * 0.6)
        cr.stroke()
        cr.move_to(4 * k, 7 * k); cr.line_to(5.2 * k, 11.5 * k); cr.line_to(9.5 * k, 10 * k)
        cr.stroke()
    elif glyph == "info":
        cr.arc(c, 7 * k, 1.5 * k, 0, 2 * math.pi)
        cr.fill()
        cr.move_to(c, 11 * k); cr.line_to(c, 18 * k)
        cr.set_line_width(n * 0.12)
        cr.stroke()
    return True


def wayland_session():
    return os.environ.get("XDG_SESSION_TYPE") == "wayland" or bool(os.environ.get("WAYLAND_DISPLAY"))


def settings_glass_on(S):
    """2.2.3 (issue #55): the see-through Settings window. On KDE Plasma under Wayland (GlassDesk runs through
    XWayland there) it can draw wrongly, so it starts off in Wayland sessions; Settings > Appearance has a switch."""
    v = S.get("settings_glass")
    if v is None or v == "auto":
        return not wayland_session()
    return bool(v)


class SettingsWindow(Gtk.Window):
    def __init__(self, app):
        super().__init__(title="GlassDesk Settings")
        self.app = app
        self.S = app.settings
        self.set_default_size(860, 620)
        self.set_icon_name("glassdesk")
        self.set_position(Gtk.WindowPosition.CENTER)
        self.prov = Gtk.CssProvider()
        self.prov.load_from_data(themed_css(app.theme))
        Gtk.StyleContext.add_provider_for_screen(self.get_screen(), self.prov, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        st = Gtk.Settings.get_default()
        if st:
            st.set_property("gtk-application-prefer-dark-theme", app.theme.dark)
        hb = Gtk.HeaderBar(title="GlassDesk Settings")
        hb.set_show_close_button(True)
        self.set_titlebar(hb)
        # back and forward, like System Settings on a Mac
        nav = Gtk.Box(spacing=0)
        nav.get_style_context().add_class("linked")
        self.back_btn = Gtk.Button.new_from_icon_name("go-previous-symbolic", Gtk.IconSize.BUTTON)
        self.fwd_btn = Gtk.Button.new_from_icon_name("go-next-symbolic", Gtk.IconSize.BUTTON)
        self.back_btn.connect("clicked", lambda *a: self.history_step(-1))
        self.fwd_btn.connect("clicked", lambda *a: self.history_step(1))
        nav.pack_start(self.back_btn, False, False, 0)
        nav.pack_start(self.fwd_btn, False, False, 0)
        hb.pack_start(nav)
        self.history, self.hpos = [], -1
        self.index = []          # every setting, for search: (page, page title, title, sub, row)
        self.get_style_context().add_class("gd-settings")
        # glass: the blurred wallpaper shows through the whole window (needs a compositor)
        scr = self.get_screen()
        vis = scr.get_rgba_visual()
        self.glass = vis is not None and scr.is_composited() and not app.theme.solid and settings_glass_on(self.S)
        if self.glass:
            self.set_visual(vis)
            self.set_app_paintable(True)
            self.get_style_context().add_class("gd-glass")
            self.connect("draw", self._paint_glass)
            self.connect("configure-event", lambda *a: self.queue_draw())
        self.stack = Gtk.Stack()
        self.stack.set_transition_type(Gtk.StackTransitionType.CROSSFADE)
        self.stack.set_transition_duration(140)
        self.side = self.make_sidebar()
        box = Gtk.Box()
        box.pack_start(self.side, False, False, 0)
        box.pack_start(self.stack, True, True, 0)
        self.add(box)
        self.build()
        self.build_search_page()
        self.fill_sidebar()
        self.go("general")

    def _paint_glass(self, _w, cr):
        from .glass import Backdrop
        T = self.app.theme
        w, h = self.get_allocated_width(), self.get_allocated_height()
        gw = self.get_window()
        try:
            disp = self.get_display()
            mon = disp.get_monitor_at_window(gw).get_geometry()
            ox, oy = gw.get_origin()[1:]
            pb = Backdrop.get(mon.width, mon.height, "acrylic")
            if pb is not None:
                Gdk.cairo_set_source_pixbuf(cr, pb, mon.x - ox, mon.y - oy)
                cr.paint()
        except Exception as e:
            core.log("settings glass: %s" % e)
        import cairo
        g = cairo.LinearGradient(0, 0, 0, h)
        a = 0.78 if T.dark else 0.72
        g.add_color_stop_rgba(0, *(T.ui_bg[:3] + (a,)))
        g.add_color_stop_rgba(1, *(core.mix(T.ui_bg, T.accent, 0.08)[:3] + (a,)))
        cr.set_source(g)
        cr.paint()
        return False

    # ---- helpers
    def page(self, name, title):
        sw = Gtk.ScrolledWindow()
        sw.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        v = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=8)
        v.set_border_width(26)
        lb = Gtk.Label(label=title, xalign=0)
        lb.get_style_context().add_class("page-title")
        v.pack_start(lb, False, False, 0)
        sw.add(v)
        self.stack.add_titled(sw, name, title)
        self._page = v
        self._page_name, self._page_title = name, title
        self._card = None
        return v

    def section(self, title):
        lb = Gtk.Label(label=title.upper(), xalign=0)
        lb.get_style_context().add_class("section")
        self._page.pack_start(lb, False, False, 0)
        self._card = Gtk.ListBox()
        self._card.set_selection_mode(Gtk.SelectionMode.NONE)
        self._card.get_style_context().add_class("card")
        self._page.pack_start(self._card, False, False, 0)

    def row(self, title, sub, control):
        if self._card is None:
            self.section("")
        hb = Gtk.Box(spacing=12)
        tv = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=2)
        t = Gtk.Label(label=title, xalign=0)
        t.get_style_context().add_class("title")
        tv.pack_start(t, False, False, 0)
        if sub:
            s = Gtk.Label(label=sub, xalign=0)
            s.set_line_wrap(True)
            s.set_max_width_chars(60)
            s.get_style_context().add_class("sub")
            tv.pack_start(s, False, False, 0)
        hb.pack_start(tv, True, True, 0)
        if control is not None:
            control.set_valign(Gtk.Align.CENTER)
            hb.pack_end(control, False, False, 0)
        r = Gtk.ListBoxRow()
        r.add(hb)
        self._card.add(r)
        if getattr(self, "_page_name", None) and self._page_name != "search":
            self.index.append((self._page_name, self._page_title, title, sub or "", r))
        return r

    def toggle(self, key, after=None):
        sw = Gtk.Switch(active=bool(self.S.get(key)))
        def on(s, _p):
            self.S[key] = s.get_active()
            if after:
                after(s.get_active())
            self.app.settings_changed()
        sw.connect("notify::active", on)
        return sw

    def button(self, label, cb, primary=False):
        b = Gtk.Button(label=label)
        if primary:
            b.get_style_context().add_class("suggested-action")
        b.connect("clicked", lambda *a: cb())
        return b

    def combo(self, key, options, after=None):
        c = Gtk.ComboBoxText()
        for val, lbl in options:
            c.append(val, lbl)
        c.set_active_id(str(self.S.get(key)))
        def on(cb):
            v = cb.get_active_id()
            self.S[key] = int(v) if isinstance(self.S.get(key), int) and v.isdigit() else v
            if after:
                after()
            self.app.settings_changed()
        c.connect("changed", on)
        return c

    def slider(self, key, lo, hi, step=1):
        sc = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, lo, hi, step)
        sc.set_value(self.S.get(key))
        sc.set_size_request(220, -1)
        sc.set_value_pos(Gtk.PositionType.RIGHT)
        sc.set_digits(0)
        self._sl = getattr(self, "_sl", {})
        def on(s):
            self.S[key] = int(s.get_value())
            if key in self._sl:
                GLib.source_remove(self._sl[key])
            self._sl[key] = GLib.timeout_add(120, lambda: (self._sl.pop(key, None), self.app.settings_changed(), False)[2])
        sc.connect("value-changed", on)
        return sc

    def spin(self, key, lo, hi):
        sp = Gtk.SpinButton.new_with_range(lo, hi, 1)
        sp.set_value(self.S.get(key))
        def on(s):
            self.S[key] = int(s.get_value())
            self.app.settings_changed()
        sp.connect("value-changed", on)
        return sp

    # ---- pages
    def build(self):
        S = self.S
        # General
        self.page("general", "General")
        self.section("Startup")
        self.row("Start GlassDesk when I sign in", "Adds GlassDesk to your desktop's startup apps.",
                 self.toggle("start_at_login", core.set_autostart))
        self.section("Behaviour")
        self.row("Lock panel positions", "Stops fences and widgets from being moved by accident.", self.toggle("lock_positions"))
        self.row("Open items with a single click", "Instead of a double-click.", self.toggle("single_click"))
        self.row("Hide the normal desktop icons", "So they don't sit under the fences. Works on GNOME, Cinnamon, MATE and XFCE.",
                 self.toggle("hide_desktop_icons", core.set_desktop_icons_hidden))
        works = self.app.dbl is not None and self.app.dbl.works
        self.row("Double-click the desktop to hide everything",
                 "Double-click an empty spot for a clean wallpaper; again to bring it back. Needs X11 and works where GlassDesk hides the desktop icons."
                 if works else "Needs an X11 session; on Wayland use the GlassDesk menu › Hide everything, or Ctrl + Alt + G.",
                 self.toggle("double_click_hide"))
        self.section("Keyboard shortcuts")
        sub = "Ctrl + Alt + F finds anything on your desktop; Ctrl + Alt + G shows or hides all panels." \
            if __import__("glassdesk.app", fromlist=["Keybinder"]).Keybinder else \
            "Add these in your system's Keyboard settings → Custom shortcuts:  glassdesk --search  and  glassdesk --toggle"
        self.row("Search and show/hide", sub, self.button("Search now", self.app.show_search))
        self.row("Peek shortcut", "Ctrl + Alt + Space brings your fences and widgets over your apps. Esc puts them back.", self.toggle("peek_key"))

        # Appearance
        self.page("appearance", "Appearance")
        self.section("Theme")
        self.row("Color mode", "Auto follows your system's dark/light setting.",
                 self.combo("theme", [("auto", "Auto"), ("dark", "Dark"), ("light", "Light")]))
        cb = Gtk.ColorButton()
        rgba = Gdk.RGBA()
        rgba.parse(S["accent"])
        cb.set_rgba(rgba)
        def acc(b):
            c = b.get_rgba()
            S["accent"] = "#%02X%02X%02X" % (int(c.red * 255), int(c.green * 255), int(c.blue * 255))
            self.app.settings_changed()
        cb.connect("color-set", acc)
        self.row("Accent color", "Used for highlights, charts and today's date.", cb)
        self.row("Match my wallpaper", "Picks the accent color from your wallpaper, and changes with it.", self.toggle("wall_accent"))
        for title, group in (("Themes", ""), ("Windows themes", "windows")):
            self.section(title)
            fb = Gtk.FlowBox()
            fb.set_selection_mode(Gtk.SelectionMode.NONE)
            fb.set_activate_on_single_click(True)
            fb.connect("child-activated", lambda _fb, child: self.pick_look(child.get_child().look))
            # the light outline under the mouse (the cards have no window of their own, so the FlowBox tracks it)
            fb.add_events(Gdk.EventMask.POINTER_MOTION_MASK | Gdk.EventMask.LEAVE_NOTIFY_MASK)
            def hover(box, ev, leave=False):
                child = None if leave else box.get_child_at_pos(int(ev.x), int(ev.y))
                over = child.get_child() if child is not None else None
                for c in box.get_children():
                    card = c.get_child()
                    if card.hot != (card is over):
                        card.hot = card is over
                        card.queue_draw()
                return False
            fb.connect("motion-notify-event", hover)
            fb.connect("leave-notify-event", lambda box, ev: hover(box, ev, True))
            fb.set_max_children_per_line(5)
            fb.set_min_children_per_line(3)
            fb.set_column_spacing(10)
            fb.set_row_spacing(10)
            fb.set_homogeneous(True)
            for look in core.LOOKS:
                if look["group"] == group:
                    fb.add(LookCard(self, look))
            fb.set_margin_start(14); fb.set_margin_end(14); fb.set_margin_top(12); fb.set_margin_bottom(12)
            self._card.add(fb)
        self.page("glass", "Glass")
        self.section("One glass look for everything")
        looks = Gtk.ComboBoxText()
        from . import macglass
        for k, lbl in macglass.LOOKS:
            looks.append(k, lbl)
        looks.set_active_id(macglass.look_of(S))
        def set_look(cb):
            k = cb.get_active_id()
            S["mac_look"] = k
            # the desktop widgets follow too
            if k == "liquid" and liquid.AVAILABLE:
                S["glass_style"] = "liquid"
            elif k in ("frosted", "dark", "light") and S.get("glass_style") == "liquid":
                S["glass_style"] = "frosted"
            self.app.settings_changed()
        looks.connect("changed", set_look)
        from . import liquid
        self.row("Glass", "Liquid glass is clear (no blur): its rim bends what's behind it like a thick lens. Frosted, Dark and Light glass "
                 "blur what's behind them. Changes the dock, the top bar, Control Center, Spotlight, Applications and your widgets together.", looks)
        self.row("Tint", "A little more color behind text, so it's easier to read on busy wallpapers.", self.slider("mac_tint", 0, 60))
        from . import winlist as _wl
        if _wl.desktop_name() == "kde":
            self.row("Real blur (KDE Plasma)", "Frosted, Dark and Light glass use KWin's own blur, so your windows behind them are blurred too.", None)
        self.row("What the liquid glass bends", "Your wallpaper. On Linux apps can't read what other windows show (and on Wayland they're not allowed to), "
                 "so the middle of the glass is see-through instead and shows your windows as they are.", None)
        self.section("Desktop widgets and fences")
        styles = [("frosted", "Frosted"), ("blur", "Light blur"), ("clear", "Clear"), ("transparent", "See-through")]
        from . import liquid
        if liquid.AVAILABLE:
            styles.append(("liquid", "Liquid glass"))
        gs = self.combo("glass_style", styles)
        prev = {"v": S["glass_style"]}
        def guard(cb):
            # liquid glass keeps extra copies of the wallpaper in memory: say so before turning it on
            if cb.get_active_id() == "liquid" and prev["v"] != "liquid":
                d = Gtk.MessageDialog(transient_for=self, modal=True, message_type=Gtk.MessageType.INFO, buttons=Gtk.ButtonsType.YES_NO,
                                      text="Turn on liquid glass?")
                d.format_secondary_text("Liquid glass bends and blurs your wallpaper through every panel. To do that, GlassDesk keeps "
                                        "extra copies of your wallpaper in memory, so it uses more RAM (about 100–200 MB more, "
                                        "depending on your screen size).")
                ok = d.run() == Gtk.ResponseType.YES
                d.destroy()
                if not ok:
                    cb.set_active_id(prev["v"])
                    return
            prev["v"] = cb.get_active_id()
        gs.connect("changed", guard)
        self.row("Glass style for widgets", "Frosted is the softest blur; Liquid glass bends the wallpaper at the edges like a thick lens.", gs)
        if liquid.AVAILABLE:
            self.row("Liquid glass type", "Regular is a little frosted and easy to read; Clear shows the most of your wallpaper.",
                     self.combo("liquid_kind", [("regular", "Regular"), ("clear", "Clear")]))
        self.row("Glass tint", "How dark (or light) the glass is.", self.slider("opacity", 0, 100))
        sg = Gtk.Switch(active=settings_glass_on(S))
        def glass_settings(sw, _p):
            S["settings_glass"] = sw.get_active()
            S.save()
            GLib.idle_add(self._reopen, "appearance")   # the window's see-through mode is set when it opens
        sg.connect("notify::active", glass_settings)
        self.row("See-through Settings window", "Glass behind this window. If it draws wrongly (seen on KDE Plasma with Wayland), "
                 "turn it off." + (" Off by default on Wayland." if wayland_session() else ""), sg)
        self.row("Corner radius", None, self.slider("radius", 0, 28))
        self.row("Size", "Makes every panel bigger or smaller.", self.slider("ui_scale", 70, 160, 5))
        # Widgets
        self.page("widgets", "Widgets")
        self.section("Show on the desktop")
        for key, name, sub in (("show_clock", "Clock", "Time, date, week number and a greeting"),
                               ("show_system", "System monitor", "CPU, memory, disk and battery"),
                               ("show_calendar", "Calendar", "Month view"), ("show_notes", "Notes", "Double-click to write"),
                               ("show_todo", "To-do list", "Click the box to tick a task off"),
                               ("show_weather", "Weather", "Open-Meteo or wttr.in, free and without an account"),
                               ("show_photos", "Photo frame", "Pictures from a folder"), ("show_countdown", "Countdown", "Days until a date"),
                               ("show_quote", "Quote of the day", "Double-click for another"),
                               ("show_github", "GitHub stats", "Stars, followers, repos and your last 14 days"),
                               ("show_network", "Network meter", "Live download and upload speed"),
                               ("show_focus", "Focus timer", "Pomodoro: focus, then a short break"),
                               ("show_music", "Music", "The song that's playing, or the last one you listened to"),
                               ("show_day", "Today", "Rings for the day, week, month and year"),
                               ("show_clip", "Clipboard", "The last things you copied; click one to copy it again. Memory only, never saved"),
                               ("show_quick", "Quick settings", "Volume, brightness, Wi-Fi, Bluetooth, dark mode and mute"),
                               ("show_game", "Game stats", "Graphics card load, memory and temperature, CPU and its temperature")):
            self.row(name, sub, self.toggle(key))
        self.section("Stacks and sizes")
        self.row("Stack widgets", "Drag a widget onto another one, then click the tabs to switch. Fences stack the same way.", None)
        self.row("Small, Medium and Large", "Right-click a widget or a fence and pick a size. Weather, Calendar and Clock change their layout for each size.", None)
        self.row("Resize widgets", "Drag a widget's bottom-right corner; everything inside grows with it.",
                 self.button("Reset all sizes", lambda: (S["zoom"].clear(), [setattr(w, "zoom", 1.0) for w in self.app.widgets.values()], self.app.settings_changed())))
        self.row("Layout for each monitor setup", "Remembers where everything goes when you plug in or unplug a monitor.", self.toggle("per_display"))
        self.section("Widget options")
        self.row("GitHub username", "Public data only, no sign-in needed.",
                 self.button("Change…", lambda: self.app.widgets["show_github"].choose_user()))
        self.row("Weather city", "You can add the country, e.g. Paris, France", self.button("Change…", lambda: self.app.widgets["show_weather"].on_double_click(0, 0)))
        self.row("Weather picture", "A sky that matches the weather (sun, clouds, rain, storm, snow, fog, night) fading into the glass", self.toggle("weather_scene"))
        self.row("Clock background", "Photos change with the time of day; My photos shows your own pictures, a new one every 30 minutes",
                 self.combo("clock_style", [("photo", "Photos"), ("mine", "My photos"), ("drawn", "Drawn sky"), ("off", "Off")]))
        self.row("My clock photos", self.S.get("clock_photos") or "Pick a folder with your own pictures",
                 self.button("Choose…", self.app.choose_clock_photos))
        self.row("Focus minutes", None, self.spin("focus_minutes", 1, 120))
        self.row("Break minutes", None, self.spin("break_minutes", 1, 60))
        self.row("Photo folder", None, self.button("Choose…", lambda: self.app.widgets["show_photos"].on_double_click(0, 0)))
        self.row("Reset widget positions", "Puts every widget back on the right side of the screen.",
                 self.button("Reset", lambda: self.app.reset_positions(fences=False)))

        # Organizer
        self.page("organizer", "Organizer")
        self.section("Desktop folder")
        self.row(core.desktop_dir(), "GlassDesk sorts what is in this folder.", self.button("Open", lambda: core.open_path(core.desktop_dir())))
        self.row("Stack similar files", "4 or more files of the same type become one stack. Click it to open.", self.toggle("stacks"))
        self.row("Organize desktop", "See where every file goes and pick which ones to sort.", self.button("Preview…", self.app.show_organize, True))
        self.section("Smart cleanup")
        from . import cleanup
        self.row("Suggest tidying old files", "Once a week, if there's a lot to tidy. Nothing moves until you say yes.", self.toggle("smart_cleanup"))
        self.row("Old screenshots", "Older than 2 weeks → Pictures › Old screenshots", self.toggle("clean_shots"))
        self.row("Old installers", ".deb, .rpm, .AppImage… in Downloads older than 2 weeks → Downloads › Old installers", self.toggle("clean_installers"))
        self.row("Forgotten desktop files", "Not opened in 2 months → Desktop › Old desktop files (app launchers stay)", self.toggle("clean_desktop"))
        self.row("Big old downloads", "Over 500 MB and a month old → Trash, only the ones you tick", self.toggle("clean_big"))
        self.row("Look now", "See what could be tidied. You choose what moves.", self.button("Review…", self.app.show_cleanup, True))
        if cleanup.can_undo():
            self.row("Undo last tidy-up", "Put the files from the last tidy-up back where they were.",
                     self.button("Undo", lambda: (cleanup.undo(), self.app.refresh_fences(), self.rebuild())))
        self.section("Category fences")
        for key, name, _e in core.CATEGORIES:
            sw = Gtk.Switch(active=S["categories"].get(key, True))
            def on(s, _p, k=key):
                S["categories"][k] = s.get_active()
                self.app.settings_changed()
            sw.connect("notify::active", on)
            self.row(name, None, sw)
        self.section("Your fences")
        for c in S["custom_fences"]:
            self.row(c["name"], "Drag icons into it.", self.button("Delete", lambda fid=c["id"]: (self.app.delete_fence(fid), self.rebuild())))
        for f in S["folder_fences"]:
            self.row(f.get("name") or f["path"], f["path"], self.button("Delete", lambda fid=f["id"]: (self.app.delete_fence(fid), self.rebuild())))
        hb = Gtk.Box(spacing=8)
        hb.pack_start(self.button("New fence…", lambda: (self.app.new_fence_dialog(), self.rebuild()), True), False, False, 0)
        hb.pack_start(self.button("New folder fence…", lambda: (self.app.new_folder_fence_dialog(), self.rebuild())), False, False, 0)
        if S["hidden_fences"]:
            hb.pack_start(self.button("Show hidden fences", lambda: (S.__setitem__("hidden_fences", []), self.app.settings_changed(), self.rebuild())), False, False, 0)
        self.row("Add a fence", None, hb)
        self.section("Rules")
        for i, r in enumerate(S["rules"]):
            self.row("%s  →  %s" % (r["pattern"], self.app.organizer.fence_name(r["fence"])), None,
                     self.button("Remove", lambda i=i: (S["rules"].pop(i), self.app.settings_changed(), self.rebuild())))
        if not S["rules"]:
            self.row("No rules yet", "Right-click a fence title → Add a rule, for example *.pdf → School.", None)
        self.section("Layout")
        self.row("Reset fence layout", "Puts every fence back in columns on the left.",
                 self.button("Reset", lambda: self.app.reset_positions(widgets=False)))

        # Dock
        self.page("dock", "Dock")
        self.section("Dock")
        self.row("Show the dock", "Your apps, the apps that are open, folders, fences, minimized windows and the Trash, at the edge of the screen.",
                 self.toggle("dock_on"))
        self.row("Position on screen", None, self.combo("dock_pos", [("bottom", "Bottom"), ("left", "Left"), ("right", "Right")]))
        self.row("When it shows", "Smart hides it while a window needs the room; the last one hides it until you push the mouse to the edge. "
                 "It always steps aside for full screen apps.",
                 self.combo("dock_hide", [("always", "Always"), ("smart", "Smart"), ("auto", "Until I point at the edge")]))
        self.row("Maximized windows stop above it", "Like any panel (when the dock is always shown).", self.toggle("dock_reserve"))
        self.row("Size", None, self.slider("dock_size", 32, 96))
        self.row("Magnification", "Icons grow under the mouse.", self.combo("dock_effect", [("magnify", "On"), ("none", "Off")]))
        mag = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, 1.2, 2.2, 0.1)
        mag.set_value(float(S.get("dock_magnify", 1.6)))
        mag.set_size_request(220, -1)
        mag.set_digits(1)
        mag.set_value_pos(Gtk.PositionType.RIGHT)
        def on_mag(sc):
            S["dock_magnify"] = round(sc.get_value(), 1)
            S.save()
            if self.app.dock is not None:
                self.app.dock.settings_changed()
        mag.connect("value-changed", on_mag)
        self.row("How much", None, mag)
        self.section("Windows and stacks")
        self.row("Show open apps that aren't in the dock", None, self.toggle("dock_running"))
        self.row("Minimize windows into the dock", "Next to the Trash, as a small picture with the app's icon on the corner. Click it to bring the window back.",
                 self.toggle("dock_minimize"))
        self.row("Window previews", "Point at an open app for pictures of its windows. Click one to go to it.", self.toggle("dock_previews"))
        self.row("Names above icons", None, self.toggle("dock_labels"))
        self.row("Folders and fences open as", "Put a fence in the dock: right-click it › Put in the dock.",
                 self.combo("dock_stack_view", [("fan", "Fan"), ("grid", "Grid")]))
        self.section("Icons")
        from . import macglass as _mg
        self.row("Icon colors", None, self.combo("icon_style", [(k, l) for k, l in _mg.ICON_STYLES]))
        tb = Gtk.ColorButton()
        rg = Gdk.RGBA()
        rg.parse(S.get("icon_tint", "#7C9CFF"))
        tb.set_rgba(rg)
        def on_tint(b):
            c = b.get_rgba()
            S["icon_tint"] = "#%02X%02X%02X" % (int(c.red * 255), int(c.green * 255), int(c.blue * 255))
            self.app.settings_changed()
        tb.connect("color-set", on_tint)
        self.row("Tint color", "For Tinted icons.", tb)
        self.row("Mac-style tiles", "Every app icon on the same rounded tile in its own color.", self.toggle("icon_tiles"))
        packs = [("", "None")] + [(n, n) for n in _mg.Packs.names()]
        self.row("Icon pack", "Every folder in GlassDesk's icons folder is a pack. Pictures named like your apps are used for them "
                 "(Mac names work too: Finder, Safari, Terminal, System Settings…).", self.combo("icon_pack", packs))
        self.row("Icons folder", _mg.Packs.root(), self.button("Open", lambda: (os.makedirs(_mg.Packs.root(), exist_ok=True), core.open_path(_mg.Packs.root()))))
        self.section("Docks for each moment")
        from . import dock as _dk
        names = list((S.get("docks") or {}).keys())
        self.row("Your docks", (", ".join(names) or "Dock") + ". Scroll on the dock to switch between them.",
                 self.button("New dock…", lambda: self.app.dock.new_dock() if self.app.dock is not None else None))
        hb2 = Gtk.Box(spacing=8)
        hb2.pack_start(self.button("Export…", lambda: self.app.dock.export_docks() if self.app.dock is not None else None), False, False, 0)
        hb2.pack_start(self.button("Import…", lambda: self.app.dock.import_docks() if self.app.dock is not None else None), False, False, 0)
        self.row("Backup", "Your docks in a .glassdock file, for another PC.", hb2)
        self.section("Your desktop's own panel")
        from .macextras import PanelHider
        if PanelHider(self.app).available():
            self.row("Hide it while the dock is on", "The KDE panel or the Ubuntu Dock auto-hides; it comes back as it was when you turn the dock off.",
                     self.toggle("panel_autohide"))
        else:
            self.row("Your desktop's panel", "GlassDesk can hide the KDE Plasma panel and the Ubuntu Dock for you. For other panels, set them to auto-hide in your desktop's settings.", None)
        if _wl.session() == "wayland":
            self.row("Wayland", "The dock sees the open windows of apps that run through XWayland. Other open apps get their dot, "
                     "and clicking them brings them up.", None)

        # Menu bar
        self.page("menubar", "Menu Bar")
        self.section("Top bar")
        self.row("Show the top bar", "The app in front, Control Center, Wi-Fi, sound, battery, Spotlight and the clock. Click the clock for your widgets.",
                 self.toggle("topbar_on"))
        items = S.setdefault("bar_items", {})
        for k, name, sub, default in (("netspeed", "Network speed", "Upload and download", False),
                                      ("taskmgr", "Task Manager", "CPU, memory and the apps using the most", True),
                                      ("battery", "Battery", None, True), ("wifi", "Wi-Fi", "Click for the networks around you", True),
                                      ("volume", "Sound", "Scroll over it to change the volume", True), ("cc", "Control Center", None, True),
                                      ("spotlight", "Spotlight", None, True)):
            sw = Gtk.Switch(active=bool(items.get(k, default)))
            def on_item(w, _p, k=k):
                items[k] = w.get_active()
                S.save()
                if self.app.topbar is not None:
                    self.app.topbar.queue_draw()
            sw.connect("notify::active", on_item)
            self.row(name, sub, sw)
        self.row("Battery", None, self.combo("bar_battery", [("icon_number", "Icon and number"), ("icon", "Icon only"), ("inside", "Number inside the battery")]))
        self.row("Show the date", None, self.toggle("bar_date"))
        self.row("Show seconds", None, self.toggle("bar_seconds"))

        # Spotlight and Launchpad
        self.page("spotlight", "Spotlight & Launchpad")
        self.section("Spotlight")
        self.row("Super + Space opens Spotlight", "If your desktop already uses Super + Space, it's Ctrl + Shift + Space.", self.toggle("spotlight_key"))
        self.row("Try it", "Apps, files, actions, your clipboard, quick math and web search.", self.button("Open Spotlight", lambda: self.app.show_spotlight(), True))
        self.section("Applications")
        self.row("Ctrl + Alt + L opens Applications", "All your apps in a glass window, by category. Drag one onto the dock to keep it.", self.toggle("apps_key"))
        self.row("Try it", None, self.button("Open Applications", lambda: self.app.show_apps(), True))
        self.section("Keys that always work")
        self.row("Your own shortcuts", "On Wayland, global keys only reach GlassDesk while one of its windows (or an XWayland app) has the focus. "
                 "Add custom shortcuts in your system settings for:  glassdesk --spotlight   glassdesk --apps   glassdesk --control-center   "
                 "glassdesk --widgets   glassdesk --overview", None)

        # Desktop and windows
        self.page("desktop", "Desktop & Windows")
        self.section("Hot corners")
        from .macextras import HOT_ACTIONS
        hc = S.setdefault("hot_corners", {})
        for corner, name in (("tl", "Top left"), ("tr", "Top right"), ("bl", "Bottom left"), ("br", "Bottom right")):
            c = Gtk.ComboBoxText()
            for k, lbl in HOT_ACTIONS:
                c.append(k or "none", lbl)
            c.set_active_id(hc.get(corner) or "none")
            def on_corner(cb, corner=corner):
                v = cb.get_active_id()
                hc[corner] = "" if v == "none" else v
                S.save()
                if getattr(self.app, "mac", None) is not None:
                    self.app.mac.make_corners()
            c.connect("changed", on_corner)
            self.row(name, None, c)
        self.section("Windows")
        self.row("Super + ` goes to the next window of the same app", "Like Cmd + ` on a Mac (` is the key above Tab).", self.toggle("next_window_key"))
        self.row("Window overview", "Ctrl + Alt + ↑, or a hot corner. Opens your desktop's own overview (GNOME Activities, KDE Overview).",
                 self.button("Open", lambda: self.app.mac.overview() if getattr(self.app, "mac", None) else None))
        self.row("Rounded screen corners", "Like a Mac's display. On Linux they show up in screenshots.",
                 self.combo("screen_corners", [("off", "Off"), ("small", "Small"), ("medium", "Medium"), ("large", "Large")]))
        self.row("Game Mode banner", "A small note for a few seconds when a game comes to the front.", self.toggle("game_banner"))
        self.section("Light and dark wallpapers")
        def pick_wall(key):
            p = self.app.choose_file("Choose a wallpaper")
            if p:
                S[key] = p
                S.save()
                self.rebuild()
        for key, name in (("wall_light", "Light mode wallpaper"), ("wall_dark", "Dark mode wallpaper")):
            hb3 = Gtk.Box(spacing=8)
            hb3.pack_start(self.button("Choose…", lambda k=key: pick_wall(k)), False, False, 0)
            if S.get(key):
                hb3.pack_start(self.button("Clear", lambda k=key: (S.__setitem__(k, ""), S.save(), self.rebuild())), False, False, 0)
            self.row(name, os.path.basename(S.get(key)) if S.get(key) else "Your wallpaper follows light and dark mode by itself.", hb3)
        self.section("Wallpaper changer")
        lbl = Gtk.Label(label=S["wallpaper_folder"] or "No folder chosen")
        def pick():
            d = self.app.choose_folder("Wallpaper folder", S["wallpaper_folder"])
            if d:
                S["wallpaper_folder"] = d
                lbl.set_text(d)
                S.save()
        self.row("Folder", None, self.button("Choose…", pick))
        self.row("Change every", "0 = off",
                 self.combo("wallpaper_minutes", [("0", "Off"), ("15", "15 minutes"), ("30", "30 minutes"), ("60", "Hour"), ("1440", "Day")]))
        self.row("Next wallpaper now", None, self.button("Next", self.app.next_wallpaper))


        # Energy
        self.page("energy", "Energy")
        self.section("Light mode")
        self.row("For games", "No glass, no blur, no animations while a game is in front (Steam, Lutris, Heroic, Wine, Roblox…).", self.toggle("light_games"))
        self.row("For full screen", "Videos, browsers in full screen (F11) and full screen apps.", self.toggle("light_fullscreen"))
        self.row("When the PC is busy", "When the CPU and the memory are both high for 3 seconds. Back to normal after 8 calm seconds.", self.toggle("light_busy"))
        self.row("CPU at least (%)", None, self.slider("busy_cpu", 10, 95))
        self.row("Memory at least (%)", None, self.slider("busy_mem", 10, 95))
        self.row("Low power mode", "Always light: good for old or slow PCs.", self.toggle("low_power"))

        # Backup
        self.page("backup", "Backup & sync")
        self.section("Your layout")
        def exp():
            p = self.app.choose_file("Export layout", True, "my-desktop-%s.glassdesk" % datetime.date.today().isoformat())
            if p:
                self.app.export_backup(p if p.endswith(".glassdesk") else p + ".glassdesk")
        def imp():
            p = self.app.choose_file("Import layout")
            if p:
                try:
                    self.app.import_backup(p)
                    self.rebuild()
                except Exception as e:
                    self.app.message("Couldn't import that file", str(e))
        self.row("Export", "Saves fences, rules, widgets and looks to a .glassdesk file you can import on any Linux PC.",
                 self.button("Export…", exp, True))
        self.row("Import", "Loads a .glassdesk file.", self.button("Import…", imp))
        self.row("Automatic backups", "One a day, last 7 kept, in " + core.BACKUP_DIR, self.button("Open folder", lambda: core.open_path(core.BACKUP_DIR)))

        # About
        self.page("about", "About")
        self.section("GlassDesk for Linux")
        self.row("Version " + core.VERSION, "Free and open source. No subscription, no ads.",
                 self.button("Check for updates", lambda: self.app.check_updates(True), True))
        self.row("GitHub", "github.com/" + core.REPO, self.button("Open", lambda: core.open_path("https://github.com/" + core.REPO)))
        self.row("Settings file", core.SETTINGS_FILE, self.button("Open folder", lambda: core.open_path(core.CONFIG_DIR)))
        self.row("Good to know", "The keys and tricks on one page.", self.button("Open", self.app.show_good_to_know))
        self.row("How's GlassDesk going?", "Tell us on GitHub what you use and what to add. Nothing is sent by itself.",
                 self.button("Give feedback…", lambda: __import__("glassdesk.macextras", fromlist=["Feedback"]).Feedback(self.app).show_all()))
        self.row("Restart GlassDesk", "Only GlassDesk (the dock, the top bar and your desktop), not the computer.",
                 self.button("Restart", lambda: self.app.mac.restart_glassdesk() if getattr(self.app, "mac", None) else None))
        self.row("Quit GlassDesk", "Panels close; your files are not touched.", self.button("Quit", self.app.quit_app))

    def pick_look(self, look):
        core.apply_look(self.S, look)
        self.app.settings_changed()
        self.prov.load_from_data(themed_css(self.app.theme))
        st = Gtk.Settings.get_default()
        if st:
            st.set_property("gtk-application-prefer-dark-theme", self.app.theme.dark)
        self.queue_draw()

    def _reopen(self, page=None):
        app = self.app
        self.destroy()
        app.show_settings(page)
        return False

    def rebuild(self):
        name = self.stack.get_visible_child_name()
        for c in self.stack.get_children():
            self.stack.remove(c)
        self.index = []
        self.build()
        self.build_search_page()
        self.show_all()
        if name:
            self.stack.set_visible_child_name(name)

    # ---- the sidebar, like System Settings
    PAGES = [
        ("general", "General", (0.56, 0.57, 0.62), "gear", 0), ("appearance", "Appearance", (0.18, 0.18, 0.22), "half", 0),
        ("glass", "Glass", (0.3, 0.62, 1.0), "drop", 0),
        ("widgets", "Widgets", (0.22, 0.5, 1.0), "widgets", 1), ("organizer", "Organizer", (1.0, 0.6, 0.18), "fence", 1),
        ("dock", "Dock", (0.2, 0.2, 0.25), "dock", 2), ("menubar", "Menu Bar", (0.24, 0.48, 0.96), "bar", 2),
        ("spotlight", "Spotlight & Launchpad", (0.55, 0.42, 0.96), "search", 2), ("desktop", "Desktop & Windows", (0.2, 0.72, 0.62), "windows", 2),
        ("energy", "Energy", (0.28, 0.76, 0.38), "leaf", 3), ("backup", "Backup & sync", (0.95, 0.42, 0.38), "backup", 3),
        ("about", "About", (0.5, 0.52, 0.58), "info", 3)]

    def make_sidebar(self):
        v = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=0)
        v.set_size_request(236, -1)
        v.get_style_context().add_class("gd-side")
        self.search = Gtk.SearchEntry()
        self.search.set_placeholder_text("Search")
        self.search.set_margin_start(12); self.search.set_margin_end(12); self.search.set_margin_top(12); self.search.set_margin_bottom(8)
        self.search.connect("search-changed", self.on_search)
        v.pack_start(self.search, False, False, 0)
        # GlassDesk's card
        card = Gtk.Box(spacing=10)
        card.get_style_context().add_class("gd-me")
        card.set_margin_start(12); card.set_margin_end(12); card.set_margin_bottom(8)
        da = Gtk.DrawingArea()
        da.set_size_request(38, 38)
        da.connect("draw", lambda w, cr: self._draw_mark(cr, 38))
        card.pack_start(da, False, False, 0)
        tv = Gtk.Box(orientation=Gtk.Orientation.VERTICAL)
        t = Gtk.Label(label="GlassDesk", xalign=0)
        t.get_style_context().add_class("title")
        s2 = Gtk.Label(label="Version %s for Linux" % core.VERSION, xalign=0)
        s2.get_style_context().add_class("sub")
        tv.pack_start(t, False, False, 0)
        tv.pack_start(s2, False, False, 0)
        card.pack_start(tv, True, True, 0)
        v.pack_start(card, False, False, 0)
        self.side_list = Gtk.ListBox()
        self.side_list.get_style_context().add_class("gd-sidelist")
        self.side_list.set_selection_mode(Gtk.SelectionMode.SINGLE)
        self.side_list.connect("row-activated", lambda lb, row: self.go(row.page))
        self.side_list.set_header_func(self._side_header, None)
        sw = Gtk.ScrolledWindow()
        sw.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        sw.add(self.side_list)
        v.pack_start(sw, True, True, 0)
        return v

    def _side_header(self, row, before, _data):
        if before is not None and before.group != row.group:
            sep = Gtk.Box()
            sep.set_size_request(-1, 12)
            row.set_header(sep)
        else:
            row.set_header(None)

    def fill_sidebar(self):
        for c in self.side_list.get_children():
            self.side_list.remove(c)
        names = {c: True for c in self.stack.list_child_names()} if hasattr(self.stack, "list_child_names") else None
        for name, title, color, glyph, group in self.PAGES:
            if self.stack.get_child_by_name(name) is None:
                continue
            r = Gtk.ListBoxRow()
            r.page, r.group = name, group
            hb = Gtk.Box(spacing=10)
            da = Gtk.DrawingArea()
            da.set_size_request(24, 24)
            da.connect("draw", lambda w, cr, c=color, g=glyph: draw_side_icon(cr, 24, c, g))
            hb.pack_start(da, False, False, 0)
            hb.pack_start(Gtk.Label(label=title, xalign=0), True, True, 0)
            r.add(hb)
            self.side_list.add(r)
        self.side_list.show_all()

    def _draw_mark(self, cr, n):
        from .topbar import logo
        draw_side_icon(cr, n, self.app.theme.accent, None)
        logo(cr, n * 0.18, n * 0.18, n * 0.64, (1, 1, 1, 1))
        return True

    def go(self, page, remember=True):
        if page == "dock" and self.stack.get_child_by_name("dock") is None:
            page = "general"
        if self.stack.get_child_by_name(page) is None:
            return
        self.stack.set_visible_child_name(page)
        for r in self.side_list.get_children():
            if getattr(r, "page", None) == page:
                self.side_list.select_row(r)
        if remember and (self.hpos < 0 or self.history[self.hpos] != page):
            self.history = self.history[: self.hpos + 1] + [page]
            self.hpos = len(self.history) - 1
        self._nav_buttons()

    def history_step(self, d):
        i = self.hpos + d
        if 0 <= i < len(self.history):
            self.hpos = i
            self.go(self.history[i], remember=False)

    def _nav_buttons(self):
        self.back_btn.set_sensitive(self.hpos > 0)
        self.fwd_btn.set_sensitive(self.hpos < len(self.history) - 1)

    # ---- search: every matching setting, with a button to go there
    def build_search_page(self):
        sw = Gtk.ScrolledWindow()
        sw.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        self.search_box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=8)
        self.search_box.set_border_width(26)
        sw.add(self.search_box)
        self.stack.add_titled(sw, "search", "Search")

    def on_search(self, entry):
        q = entry.get_text().strip().lower()
        if not q:
            if self.hpos >= 0:
                self.go(self.history[self.hpos], remember=False)
            return
        for c in self.search_box.get_children():
            self.search_box.remove(c)
        lb = Gtk.Label(label="Results for “%s”" % entry.get_text().strip(), xalign=0)
        lb.get_style_context().add_class("page-title")
        self.search_box.pack_start(lb, False, False, 0)
        norm = lambda t: t.lower().replace("-", "")
        nq = norm(q)
        hits = [x for x in self.index if q in (x[1] + " " + x[2] + " " + x[3]).lower() or (nq and nq in norm(x[1] + x[2] + x[3]))]
        hits.sort(key=lambda x: (nq not in norm(x[2]), x[1]))
        card = Gtk.ListBox()
        card.set_selection_mode(Gtk.SelectionMode.NONE)
        card.get_style_context().add_class("card")
        for page, ptitle, title, sub, row in hits[:60]:
            hb = Gtk.Box(spacing=12)
            tv = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=2)
            t = Gtk.Label(label=title, xalign=0)
            t.get_style_context().add_class("title")
            tv.pack_start(t, False, False, 0)
            s2 = Gtk.Label(label=ptitle + ((" · " + sub) if sub else ""), xalign=0)
            s2.set_line_wrap(True)
            s2.set_max_width_chars(60)
            s2.get_style_context().add_class("sub")
            tv.pack_start(s2, False, False, 0)
            hb.pack_start(tv, True, True, 0)
            b = Gtk.Button(label="Show")
            b.set_valign(Gtk.Align.CENTER)
            b.connect("clicked", lambda _b, pg=page, rw=row: self._show_row(pg, rw))
            hb.pack_end(b, False, False, 0)
            r = Gtk.ListBoxRow()
            r.add(hb)
            card.add(r)
        if not hits:
            r = Gtk.ListBoxRow()
            r.add(Gtk.Label(label="Nothing found. Try another word, like dock, battery, Wi-Fi or glass.", xalign=0))
            card.add(r)
        self.search_box.pack_start(card, False, False, 0)
        self.search_box.show_all()
        self.stack.set_visible_child_name("search")
        self.side_list.unselect_all()

    def _show_row(self, page, row):
        self.search.set_text("")
        self.go(page)
        def flash():
            row.grab_focus()
            sc = row.get_style_context()
            sc.add_class("gd-flash")
            GLib.timeout_add(1400, lambda: (sc.remove_class("gd-flash"), False)[1])
            return False
        GLib.timeout_add(180, flash)
