"""GlassDesk for Linux - the application: tray icon, layout, fences, dialogs."""
import datetime, json, os, random, shutil, sys, time, uuid
import cairo
from gi.repository import Gtk, Gdk, Gio, GLib, GdkPixbuf

from . import core
from . import display_scale
from . import panel_mask
from .core import Settings, Theme
from .glass import Backdrop, popup
from .fences import Organizer, Fence
from . import widgets as W

try:
    import gi
    gi.require_version("AyatanaAppIndicator3", "0.1")
    from gi.repository import AyatanaAppIndicator3 as AppIndicator
except Exception:
    try:
        gi.require_version("AppIndicator3", "0.1")
        from gi.repository import AppIndicator3 as AppIndicator
    except Exception:
        AppIndicator = None

try:
    gi.require_version("Keybinder", "3.0")
    from gi.repository import Keybinder
except Exception:
    Keybinder = None


# A snap may not own a name on the session bus, which is how the app finds the one that's already running. There it uses a socket of its own instead.
SNAP = bool(os.environ.get("SNAP_NAME") == "glassdesk")


def snap_socket():
    return os.path.join(os.environ.get("SNAP_USER_COMMON") or core.CONFIG_DIR, "running.sock")


def tell_running(args):
    """Hands the command line to the GlassDesk that's already running. False when there is none."""
    import socket
    c = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    try:
        c.settimeout(5)
        c.connect(snap_socket())
        c.sendall(json.dumps(args).encode())
        c.shutdown(socket.SHUT_WR)
        c.recv(1)
        return True
    except OSError:
        return False
    finally:
        c.close()


def listen_running(app):
    import socket
    path = snap_socket()
    try:
        if os.path.exists(path):
            os.remove(path)
        srv = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        srv.bind(path)
        os.chmod(path, 0o600)
        srv.listen(4)
    except OSError as e:
        core.log("socket: %s" % e)
        return

    def on_call(*_a):
        try:
            c, _ = srv.accept()
            c.settimeout(2)
            data = b""
            while len(data) < 65536:
                part = c.recv(4096)
                if not part:
                    break
                data += part
            c.sendall(b"1")
            c.close()
            app._command_line([str(a) for a in json.loads(data.decode() or "[]")])
        except Exception as e:
            core.log("socket: %r" % e)
        return True
    GLib.io_add_watch(srv.fileno(), GLib.PRIORITY_DEFAULT, GLib.IOCondition.IN, on_call)
    app._sock = srv


class GlassDeskApp(Gtk.Application):
    def __init__(self):
        super().__init__(application_id=core.APP_ID, flags=Gio.ApplicationFlags.HANDLES_COMMAND_LINE | (Gio.ApplicationFlags.NON_UNIQUE if SNAP else Gio.ApplicationFlags.FLAGS_NONE))
        self.settings = None
        self.windows = {}
        self.widgets = {}
        self.layout_alpha = 1.0
        self._masked_panels = set()
        self._compositor_hidden = set()
        self._before_count = None
        self._pending_draws = set()
        self._ignore_repeat_until = 0
        self._reveal_id = 0
        self._restore_id = 0
        self.fences = {}
        self.visible_all = True
        self.paused = False
        self.started = False
        self.settings_win = None
        self.search_win = None
        self.indicator = None
        self._hold = False
        self._fixed_now = None
        self._screen_id = 0
        self._settle_id = 0
        self.live_groups = {}
        self._drop_target = None
        self._css = None
        self.peeking = False
        self._shade = None
        self.dbl = None
        self._clean_icons = False

    # ------------------------------------------------------------ command line
    def do_command_line(self, cmd):
        try:
            return self._command_line(cmd.get_arguments()[1:])
        except Exception:
            import traceback
            core.log(traceback.format_exc())
            traceback.print_exc()
            if not self.started or core.PREVIEW:
                self.quit()
            return 1

    def _command_line(self, args):
        if "--quit" in args or "--exit" in args:
            if self.started:
                self.quit_app()
            return 0
        self._launched = self.started
        if not self.started:
            self.start("--startup" in args, args)
            if "--preview" in args:
                return 0
            if "--startup" in args:
                return 0
        if "--restore" in args:
            # gives back the desktop icons and your desktop's own panel (for uninstalling, or if anything went wrong)
            core.set_desktop_icons_hidden(False)
            if getattr(self, "mac", None) is not None:
                self.mac.panel_hider.restore()
        mac = getattr(self, "mac", None)
        if mac is not None:
            if "--apps" in args:
                mac.show_apps()
            if "--spotlight" in args:
                mac.show_spotlight()
            if "--control-center" in args:
                mac.toggle_cc()
            if "--widgets" in args:
                mac.toggle_widget_panel()
            if "--overview" in args:
                mac.overview()
        if any(a in args for a in ("--apps", "--spotlight", "--control-center", "--widgets", "--overview", "--restore")):
            return 0
        if "--search" in args:
            self.show_search()
        if "--toggle" in args:
            self.toggle_all()
        if "--settings" in args or (self._launched and not args):
            self.show_settings()
        return 0

    # ------------------------------------------------------------ startup
    def now(self):
        return self._fixed_now or datetime.datetime.now()

    def start(self, at_login, args):
        self.started = True
        self.hold()
        self.settings = Settings()
        if os.environ.get("GLASSDESK_LIGHT"):
            self.settings["theme"] = "light"
        if core.PREVIEW:
            look = core.LOOK.get(os.environ.get("GLASSDESK_PREVIEW_LOOK", ""))
            if look:
                core.apply_look(self.settings, look)
                if os.environ.get("GLASSDESK_LIGHT"):
                    self.settings["theme"] = "light"
            else:
                self.settings["look"] = "glassdesk"
            grp = os.environ.get("GLASSDESK_PREVIEW_GROUP")
            if grp:
                self.settings["groups"] = [grp.split(",")]
            self.settings["show_photos"] = bool(os.environ.get("GLASSDESK_SAMPLE_PHOTO"))
            self.settings["show_game"] = os.environ.get("GLASSDESK_PREVIEW_GAME") != "0"
            for part in (os.environ.get("GLASSDESK_PREVIEW_SIZES") or "").split(","):
                if ":" in part:
                    k, v = part.split(":", 1)
                    self.settings["wsizes"]["w:" + k] = v
        if not self._read_displays() and not core.PREVIEW:
            # KScreen may not be ready at login.
            self._screen_changed()
        else:
            self.switch_display_layout()
        self.pick_wallpaper_accent()
        self.theme = Theme(self.settings)
        self.apply_css()
        self.organizer = Organizer(self)
        self.install_icon()
        self.make_widgets()
        self.rebuild()
        self.organizer.watch()
        if "--preview" in args:
            i = args.index("--preview")
            out = args[i + 1] if i + 1 < len(args) else "preview"
            GLib.timeout_add(900, lambda: self.write_preview(out))
            return
        self.make_tray()
        self.bind_keys()
        try:
            self.start_mac()
        except Exception:
            import traceback
            core.log("mac desktop: " + traceback.format_exc())
        scr = Gdk.Screen.get_default()
        disp = Gdk.Display.get_default()
        disp.connect("monitor-added", self._screen_changed)
        disp.connect("monitor-removed", self._screen_changed)
        scr.connect("size-changed", self._screen_changed)
        scr.connect("monitors-changed", self._screen_changed)
        self._watch_hotplug()
        if not self.settings.get("_first_run_done"):
            self.settings["_first_run_done"] = True
            core.set_autostart(self.settings["start_at_login"])
            self.settings.save()
        elif self.settings.get("start_at_login"):
            core.repair_appimage_autostart()
        # the welcome screen shows once ever; after an update, people who already used GlassDesk see what's new
        from .forms import parse_version
        shown = str(self.settings.get("_welcome_shown") or "")
        prev = parse_version(self.settings.get("last_version") or shown or "")
        self.settings["last_version"] = core.VERSION
        if not shown.startswith(("2.", "3.")):   # first run, and once more for 2.0
            self.settings["_welcome_shown"] = core.VERSION
            GLib.timeout_add(1200, lambda: (self.show_welcome(), False)[1])
        elif prev and prev < parse_version(core.VERSION):
            GLib.timeout_add(1200, lambda: (self.show_whats_new(prev), False)[1])
        self.settings.save()
        # double-click the desktop to hide everything (X11), and the weekly cleanup reminder
        from .tricks import DoubleClick
        self.dbl = DoubleClick(self)
        self.dbl.set_enabled(self.settings.get("double_click_hide", True))
        from . import cleanup
        GLib.timeout_add_seconds(90, lambda: (cleanup.remind(self), False)[1])
        GLib.timeout_add_seconds(6 * 3600, lambda: (cleanup.remind(self), True)[1])
        if self.settings["hide_desktop_icons"]:
            core.set_desktop_icons_hidden(True)
        GLib.timeout_add_seconds(15, self._check_wallpaper)
        GLib.timeout_add_seconds(60, self._minute_jobs)
        GLib.timeout_add_seconds(20, lambda: (self.check_updates(False), False)[1])
        self.daily_backup()

    def install_icon(self):
        """Makes sure the 'glassdesk' icon name resolves even when run from a folder."""
        here = os.path.dirname(os.path.abspath(__file__))
        theme = Gtk.IconTheme.get_default()
        for d in (os.path.join(here, "icons"),):
            if os.path.isdir(d):
                theme.append_search_path(d)
        icon = os.path.join(here, "icons", "glassdesk.png")
        if os.path.exists(icon):
            Gtk.Window.set_default_icon_from_file(icon)

    def make_widgets(self):
        self.widgets = {cls.SETTING: cls(self) for cls in W.ALL}
        if core.PREVIEW:
            self._fixed_now = datetime.datetime(2026, 10, 22, int(os.environ.get("GLASSDESK_PREVIEW_HOUR", "9")), 41)
            for wd in self.widgets.values():
                for fn in ("sample", "set_sample"):
                    if hasattr(wd, fn):
                        getattr(wd, fn)()

    # ------------------------------------------------------------ layout
    def _read_displays(self):
        actual = display_scale.rectangles(Gdk.Display.get_default())
        self._actual = actual
        desktop = os.environ.get("XDG_CURRENT_DESKTOP", "").lower().split(":")
        kde_x11 = "kde" in desktop and type(Gdk.Display.get_default()).__name__ == "X11Display"
        detected = display_scale.read(actual) if kde_x11 and not core.PREVIEW else (1.0, actual)
        self.settings.desktop_factor, self._logical = detected or (1.0, actual)
        self._displays_known = detected is not None
        return detected is not None

    def _layout_opacity(self, value):
        # Keep mapped windows in place. A separate multiplier lets normal
        # show/hide animations finish while the layout is concealed.
        self.layout_alpha = value
        for w in self.all_windows():
            w.sync_opacity()

    def _mask_panels(self):
        # A zero-opacity X window can still have a composited edge while
        # KWin rescales it. Remove its entire bounding region temporarily.
        if not Gdk.Display.get_default().supports_shapes():
            return
        for panel in self.all_windows():
            window = panel.get_window()
            if panel.get_mapped() and window and panel not in self._masked_panels:
                try:
                    panel_mask.set_mask(window, True)
                except (OSError, AttributeError, RuntimeError) as exc:
                    core.log("Using opacity only: %s" % exc)
                    return
                self._masked_panels.add(panel)

    def _unmask_panels(self):
        for panel in self._masked_panels:
            window = panel.get_window()
            if window and not window.is_destroyed():
                panel_mask.set_mask(window, False)
                panel.queue_draw()
        self._masked_panels.clear()

    def _compositor_opacity(self, alpha):
        for panel in self._compositor_hidden:
            window = panel.get_window()
            if window and not window.is_destroyed():
                window.set_opacity(alpha)

    def _release_compositor(self):
        self._compositor_opacity(1.0)
        self._compositor_hidden.clear()
        Gdk.Display.get_default().flush()

    def _prepare_reveal(self):
        # Restore shapes at zero opacity, then wait for every mapped panel
        # to draw at its final dimensions. Never block on an occluded panel.
        self._pending_draws = {w for w in self.all_windows() if w.get_mapped()}
        disconnect = self._before_count is not None and len(self._actual) < self._before_count
        if disconnect:
            # GTK widget opacity is painted into the X buffer. Hide the
            # actual X window before restoring its shape, so even the first
            # expose and the slowest redraw are invisible to KWin.
            for panel in self._pending_draws:
                panel.get_window().set_opacity(0.0)
                self._compositor_hidden.add(panel)
                panel.sync_opacity()
            Gdk.Display.get_default().sync()
        self._unmask_panels()
        for panel in self._pending_draws:
            panel.queue_draw()
        # KWin can reapply the old minimum size before the new GTK size
        # hints arrive. Check actual geometry while the panels are hidden.
        targets = {}
        if disconnect:
            for panel in self._pending_draws:
                width, height = panel.get_size_request()
                if width > 0 and height > 0:
                    targets[panel] = (*panel._pos, width, height)
        retries = 0
        next_check = 0
        deadline = GLib.get_monotonic_time() + 450000
        quiet_since = None
        quiet_us = 100_000

        def ready():
            nonlocal quiet_since, retries, next_check
            now = GLib.get_monotonic_time()
            if targets and retries < 3 and now >= next_check and now < deadline:
                next_check = now + 80000
                corrected = False
                for panel, target in targets.items():
                    window = panel.get_window()
                    if not window or not panel.get_mapped():
                        continue
                    current = (*panel.get_position(), window.get_width(), window.get_height())
                    if current != target:
                        window.move_resize(*target)
                        panel.queue_draw()
                        self._pending_draws.add(panel)
                        corrected = True
                if corrected:
                    retries += 1
                    quiet_since = None
                    return True
            if self._pending_draws and now < deadline:
                return True
            if quiet_since is None:
                self._pending_draws.clear()
                Gdk.Display.get_default().flush()
                quiet_since = now
            if now - quiet_since < quiet_us:
                return True
            return self._reveal_panels()

        self._settle_id = GLib.timeout_add(16, ready)

    def _restore_panels(self):
        self._before_count = None
        self._pending_draws.clear()
        self._restore_id = 0
        for name in ("_screen_id", "_settle_id", "_reveal_id"):
            source = getattr(self, name)
            if source:
                GLib.source_remove(source)
                setattr(self, name, 0)
        self._unmask_panels()
        self._layout_opacity(1.0)
        self._release_compositor()
        return False

    def _reveal_panels(self):
        self._settle_id = 0
        start = GLib.get_monotonic_time()
        self._ignore_repeat_until = start + 600000
        disconnected = self._before_count is not None and len(self._actual) < self._before_count
        self._before_count = None
        if disconnected:
            # Finish the native repaint behind the mask before beginning
            # the animation. Keep the GTK surfaces fully painted throughout.
            Gdk.Display.get_default().sync()
            start = GLib.get_monotonic_time()
        elif self._compositor_hidden:
            # A rapid reconnect interrupted an earlier disconnect.
            for panel in self._compositor_hidden:
                panel.set_opacity(0.0)
            self._release_compositor()

        def frame():
            t = min(1.0, (GLib.get_monotonic_time() - start) / 200000)
            alpha = t * t * (3 - 2 * t)
            self._layout_opacity(alpha)
            if disconnected:
                self._compositor_opacity(alpha)
                if t >= 1:
                    self._compositor_hidden.clear()
            Gdk.Display.get_default().flush()
            if t >= 1:
                self._reveal_id = 0
                if self._restore_id:
                    GLib.source_remove(self._restore_id)
                    self._restore_id = 0
                return False
            return True

        self._reveal_id = GLib.timeout_add(16, frame)
        return False

    def _watch_hotplug(self):
        # Kernel DRM notifications can precede KWin's first XWayland resize.
        # Process them on the GTK thread ahead of queued window events.
        try:
            import pyudev
            monitor = pyudev.Monitor.from_netlink(pyudev.Context(), source="kernel")
            monitor.filter_by("drm")
            monitor.start()
            self._drm_monitor = monitor
            self._drm_watch = GLib.io_add_watch(
                monitor.fileno(), GLib.PRIORITY_HIGH,
                GLib.IO_IN | GLib.IO_HUP | GLib.IO_ERR, self._hotplug_ready)
        except Exception as exc:
            core.log("Using GTK display notifications only: %s" % exc)

    def _hotplug_ready(self, source, condition):
        if condition & (GLib.IO_HUP | GLib.IO_ERR | GLib.IO_NVAL):
            return False
        try:
            while True:
                event = self._drm_monitor.poll(timeout=0)
                if event is None:
                    break
                if (event.subsystem == "drm" and event.action == "change"
                        and event.properties.get("HOTPLUG") == "1"):
                    self._screen_changed(early=True)
                    break
        except Exception as exc:
            core.log("Display hotplug monitor disabled: %s" % exc)
            return False
        return True

    def _screen_changed(self, *a, early=False):
        if (not early and not self._screen_id and not self._settle_id
                and GLib.get_monotonic_time() < self._ignore_repeat_until
                and display_scale.rectangles(Gdk.Display.get_default()) == self._actual):
            return
        # Preserve the original count across repeated notifications.
        if self._before_count is None:
            self._before_count = len(self._actual)
        self._pending_draws.clear()
        if self._reveal_id:
            GLib.source_remove(self._reveal_id)
            self._reveal_id = 0
        if self._restore_id:
            GLib.source_remove(self._restore_id)
        # Recover even if the compositor or a widget fails during placement.
        self._restore_id = GLib.timeout_add(6500, self._restore_panels)
        if self._compositor_hidden:
            self._compositor_opacity(0.0)
        self._layout_opacity(0.0)
        display = Gdk.Display.get_default()
        # On this setup the third display raises the XWayland scale.
        # At the kernel event GTK may still report the old monitor count.
        if ((early and self.settings.desktop_factor > 1.0)
                or display.get_n_monitors() < len(self._actual)):
            self._mask_panels()
        display.flush()
        if self._screen_id:
            GLib.source_remove(self._screen_id)
        if self._settle_id:
            GLib.source_remove(self._settle_id)
            self._settle_id = 0
        attempts = 0
        # A real GTK change supersedes this timer. Give slower monitors
        # time to negotiate before trying to reflow the old geometry.
        wait_until = GLib.get_monotonic_time() + 1800000 if early else 0

        def finish():
            self._settle_id = 0
            self.place_all()
            self._prepare_reveal()
            return False

        def go():
            nonlocal attempts
            if (GLib.get_monotonic_time() < wait_until
                    and display_scale.rectangles(Gdk.Display.get_default()) == self._actual):
                return True
            attempts += 1
            previous = self.settings.desktop_factor
            if not self._read_displays() and attempts < 5:
                self.settings.desktop_factor = previous
                return True
            self._screen_id = 0
            self._settle_id = GLib.timeout_add(900, finish)
            self.switch_display_layout()
            self.theme = Theme(self.settings)
            for w in self.all_windows():
                if getattr(w, "_snap_id", 0):
                    GLib.source_remove(w._snap_id)
                    w._snap_id = 0
                w.apply_size()
            self.place_all()
            return False
        self._screen_id = GLib.timeout_add(600, go)

    def layout_changing(self):
        if self._screen_id or self._settle_id:
            return True
        if display_scale.rectangles(Gdk.Display.get_default()) != self._actual:
            self._screen_changed()
            return True
        return False

    def _on_screen(self, x, y, pw, ph):
        """Moves a saved position back onto a monitor if it is no longer on any screen,
        and pulls a panel that hangs past the edge of its monitor fully back on."""
        disp = Gdk.Display.get_default()
        for i in range(disp.get_n_monitors()):
            g = disp.get_monitor(i).get_workarea()
            # keep it if at least a good part of the panel's top is on this monitor
            if x + min(pw, 80) > g.x and x + 40 < g.x + g.width and y + 20 > g.y - 10 and y + 30 < g.y + g.height:
                if core.PREVIEW:
                    return x, y
                w, h = min(pw, g.width), min(ph, g.height)
                return max(g.x, min(x, g.x + g.width - w)), max(g.y, min(y, g.y + g.height - h))
        wa = self.workarea()
        gap = int(self.theme.s(14))
        x = max(wa.x + gap, min(x, wa.x + wa.width - pw - gap))
        y = max(wa.y + gap, min(y, wa.y + wa.height - min(ph, wa.height // 2) - gap))
        return x, y

    def workarea(self):
        disp = Gdk.Display.get_default()
        mon = disp.get_primary_monitor() or disp.get_monitor(0)
        return mon.get_workarea()

    def rebuild(self):
        S = self.settings
        self.theme = Theme(S)
        ids = self.organizer.fence_ids()
        for fid in list(self.fences):
            if fid not in ids:
                self.fences.pop(fid).destroy()
        for fid in ids:
            if fid not in self.fences:
                self.fences[fid] = Fence(self, fid)
        self.refresh_fences()
        for key, wd in self.widgets.items():
            wd.wanted = bool(S.get(key))
            if key == "show_clip" and not core.PREVIEW:
                wd.set_monitoring(wd.wanted)
        in_dock = self.dock_fence_ids()
        for fid, f in self.fences.items():
            f.wanted = fid not in in_dock
        self._group_hidden = set()      # everything got its own wanted state just above
        self.apply_groups()
        self.place_all()
        self.show_hide()

    def show_hide(self):
        # show first, hide after: switching inside a stack never leaves a gap
        hide = []
        for win in self.all_windows():
            win.apply_size()
            if win.wanted and self.visible_all:
                win.show_all()
            else:
                hide.append(win)
        for win in hide:
            win.hide()

    def all_windows(self):
        return list(self.fences.values()) + list(self.widgets.values())

    def refresh_fences(self):
        groups = self.organizer.assign()
        for fid, f in self.fences.items():
            f.set_items(groups.get(fid, []))

    def place_all(self):
        wa = self.workarea()
        gap = int(self.theme.s(14))
        # fences: columns from the left
        x, y, colw = wa.x + gap, wa.y + gap, 0
        for fid, f in self.fences.items():
            pos = display_scale.to_screen(self.settings, self.settings["positions"].get(f.key))
            pw, ph = f.panel_size()
            if pos:
                f.place(*self._on_screen(pos[0], pos[1], pw, ph))
                continue
            if y + ph > wa.y + wa.height - gap and y > wa.y + gap:
                x += colw + gap
                y, colw = wa.y + gap, 0
            f.place(x, y)
            y += ph + gap
            colw = max(colw, pw)
        # widgets: columns from the right
        order = ["show_clock", "show_system", "show_calendar", "show_weather", "show_music", "show_day", "show_github", "show_focus",
                 "show_network", "show_todo", "show_clip", "show_notes", "show_quote", "show_countdown", "show_photos"]
        order += [k for k in self.widgets if k not in order]   # newer widgets (Quick settings, Game stats...) too
        # first the ones you already placed, then the rest go into free space, in columns from the right
        taken = []
        for f in self.fences.values():
            if f.get_visible() or f.wanted:
                fx, fy = f.panel_origin()
                fw, fh = f.panel_size()
                taken.append((fx, fy, fw, fh))
        new = []
        for key in order:
            wd = self.widgets[key]
            if not wd.wanted:
                continue
            pos = display_scale.to_screen(self.settings, self.settings["positions"].get(wd.key))
            pw, ph = wd.panel_size()
            ph = wd.content_height(ph)
            if pos:
                px, py = self._on_screen(pos[0], pos[1], pw, ph)
                wd.place(px, py)
                taken.append((px, py, pw, ph))
            else:
                new.append((wd, pw, ph))
        for wd, pw, ph in new:
            px, py = self._free_spot(wa, gap, pw, ph, taken)
            wd.place(px, py)
            taken.append((px, py, pw, ph))

    @staticmethod
    def _free_spot(wa, gap, pw, ph, taken):
        """The first place, from the top right, where a pw x ph panel doesn't cover another one."""
        hit = lambda x, y: any(x < tx + tw + gap and tx < x + pw + gap and y < ty + th + gap and ty < y + ph + gap for tx, ty, tw, th in taken)
        right = wa.x + wa.width - gap
        while right - pw >= wa.x:
            y = wa.y + gap
            while y + ph <= wa.y + wa.height - gap:
                if not hit(right - pw, y):
                    return right - pw, y
                y += 10
            right -= 40
        return wa.x + wa.width - gap - pw, wa.y + gap

    def reset_positions(self, fences=True, widgets=True):
        for k in list(self.settings["positions"]):
            if (fences and k.startswith("fence:")) or (widgets and k.startswith("w:")):
                del self.settings["positions"][k]
        self.settings.save()
        self.place_all()

    def settings_changed(self):
        self.pick_wallpaper_accent()
        self.theme = Theme(self.settings)
        self.apply_css()
        self.rebuild()
        for w in self.all_windows():
            w.queue_draw()
        f = self.widgets.get("show_focus")
        if f:
            f.settings_changed()
        if self.dbl:
            self.dbl.set_enabled(self.settings.get("double_click_hide", True))
        self.bind_keys()
        if getattr(self, "mac", None) is not None:
            self.mac.settings_changed()
            self.mac.bind_keys()
        self.settings.save()

    def toggle_all(self):
        if getattr(self, "_fading", False):
            return
        if self.visible_all:
            # fade everything out together, then hide
            vis = [w for w in self.all_windows() if w.get_visible()]
            if vis:
                self._fading = True
                left = [len(vis)]
                def one():
                    left[0] -= 1
                    if left[0] == 0:
                        self._fading = False
                        self._finish_toggle()
                for w in vis:
                    w.fade_to(0.0, 0.17, one)
                return
        self._finish_toggle()

    def _finish_toggle(self):
        self.visible_all = not self.visible_all
        for w in self.all_windows():
            if self.visible_all and w.wanted:
                w.show_all()
            else:
                w.hide()
        # a double-click on the desktop hides the desktop icons too, for a clean wallpaper
        if not self.visible_all and getattr(self, "_clean_req", False):
            core.set_desktop_icons_hidden(True)
            self._clean_icons = True
        elif self.visible_all and self._clean_icons:
            core.set_desktop_icons_hidden(bool(self.settings["hide_desktop_icons"]))
            self._clean_icons = False
        self._clean_req = False

    def toggle_clean(self):
        """Double-click on the desktop: hide (or bring back) every panel and the desktop icons."""
        if getattr(self, "_fading", False) or self.peeking:
            return
        self._clean_req = self.visible_all
        self.toggle_all()

    # ---- peek: panels on top of your apps for a moment (Ctrl + Alt + Space)
    def peek(self):
        if self.peeking:
            return self.end_peek()
        if not self.visible_all:
            return self.toggle_all()
        from .tricks import PeekShade
        vis = [w for w in self.all_windows() if w.get_visible()]
        if not vis:
            return
        self.peeking = True
        self._shade = PeekShade(self)
        self._shade.show_all()
        for w in vis:
            w.set_keep_below(False)
            w.set_keep_above(True)
            gw = w.get_window()
            if gw:
                gw.raise_()
        if Keybinder is not None:
            try:
                Keybinder.bind("Escape", lambda *a: self.end_peek())
            except Exception:
                pass

    def end_peek(self):
        if not self.peeking:
            return
        self.peeking = False
        if Keybinder is not None:
            try:
                Keybinder.unbind("Escape")
            except Exception:
                pass
        for w in self.all_windows():
            w.set_keep_above(False)
            w.set_keep_below(True)
        if self._shade:
            self._shade.destroy()
            self._shade = None

    def hide_widget(self, setting):
        self.settings[setting] = False
        self.settings_changed()

    # ------------------------------------------------------------ periodic jobs
    def _check_wallpaper(self):
        if Backdrop.check_changed():
            if self.settings.get("wall_accent"):
                self.settings_changed()
            for w in self.all_windows():
                w.queue_draw()
        return True

    def _minute_jobs(self):
        S = self.settings
        mins = int(S.get("wallpaper_minutes") or 0)
        if mins and S.get("wallpaper_folder") and os.path.isdir(S["wallpaper_folder"]):
            last = S.get("_wall_last", 0)
            if time.time() - last >= mins * 60:
                self.next_wallpaper()
        if datetime.date.today().isoformat() != S.get("_backup_day"):
            self.daily_backup()
        if time.time() - S.get("last_update_check", 0) > 86400:
            self.check_updates(False)
        return True

    def next_wallpaper(self):
        d = self.settings.get("wallpaper_folder")
        if not d or not os.path.isdir(d):
            return
        files = [os.path.join(d, n) for n in sorted(os.listdir(d)) if n.lower().endswith((".jpg", ".jpeg", ".png", ".webp"))]
        if not files:
            return
        cur = self.settings.get("_wall_cur", "")
        nxt = files[(files.index(cur) + 1) % len(files)] if cur in files else random.choice(files)
        if core.set_wallpaper(nxt):
            self.settings["_wall_cur"], self.settings["_wall_last"] = nxt, time.time()
            self.settings.save()
            GLib.timeout_add(1500, self._check_wallpaper)

    def daily_backup(self):
        try:
            os.makedirs(core.BACKUP_DIR, exist_ok=True)
            day = datetime.date.today().isoformat()
            self.export_backup(os.path.join(core.BACKUP_DIR, "glassdesk-%s.glassdesk" % day))
            files = sorted(f for f in os.listdir(core.BACKUP_DIR) if f.endswith(".glassdesk"))
            for f in files[:-7]:
                os.remove(os.path.join(core.BACKUP_DIR, f))
            self.settings["_backup_day"] = day
            self.settings.save()
        except Exception as e:
            core.log("backup: %s" % e)

    def export_backup(self, path):
        data = {k: v for k, v in self.settings.items() if not k.startswith("_")}
        with open(path, "w") as f:
            json.dump({"glassdesk": core.VERSION, "settings": data}, f, indent=1)

    def import_backup(self, path):
        with open(path) as f:
            data = json.load(f)
        s = data.get("settings", data)
        for k, v in s.items():
            if k in core.DEFAULTS:
                self.settings[k] = v
        self.settings.save_now()
        self.settings_changed()

    def check_updates(self, manual):
        if core.PREVIEW:
            return
        if SNAP:                    # the Snap Store updates it by itself
            if manual:
                self.message("The Snap Store updates GlassDesk", "New versions come by themselves. This is GlassDesk %s." % core.VERSION)
            return
        def done(j, err):
            self.settings["last_update_check"] = time.time()
            self.settings.save()
            if err or not j:
                if manual:
                    self.message("Couldn't check for updates", "GitHub couldn't be reached. Try again later.")
                return
            # look through recent releases (the newest one may be the Windows or Android release) and take the
            # newest that has a Linux download; its version comes from the file name, e.g. glassdesk_1.9.8_all.deb
            import re
            def ver(s):
                try:
                    return tuple(int(p) for p in s.split("."))
                except Exception:
                    return (0,)
            best = None
            for r in (j if isinstance(j, list) else [j]):
                if r.get("draft") or r.get("prerelease"):
                    continue
                for a in r.get("assets", []):
                    n = a.get("name", "")
                    if not re.search(r"\.(deb|AppImage|tar\.gz)$", n):
                        continue
                    m = re.search(r"(\d+\.\d+(?:\.\d+)?)", n) or re.search(r"(\d+\.\d+(?:\.\d+)?)", r.get("tag_name", ""))
                    if m and (best is None or ver(m.group(1)) > ver(best[0])):
                        best = (m.group(1), r.get("html_url") or "https://github.com/%s/releases" % core.REPO)
            tag = best[0] if best else ""
            if best and ver(tag) > ver(core.VERSION):
                core.notify("GlassDesk %s is available" % tag, "Open Settings → About to download it.")
                self.update_available = (tag, best[1])
                if manual:
                    if self.confirm("GlassDesk %s is available" % tag, "Open the download page?"):
                        core.open_path(self.update_available[1])
            elif manual:
                self.message("You're up to date", "GlassDesk %s is the newest version." % core.VERSION)
        core.in_background(lambda: core.http_json("https://api.github.com/repos/%s/releases?per_page=30" % core.REPO), done)

    # ------------------------------------------------------------ tray + keys
    def make_tray(self):
        menu = Gtk.Menu()
        for label, cb in (("Settings", self.show_settings), ("Find on desktop", self.show_search),
                          ("Peek at desktop   Ctrl+Alt+Space", self.peek),
                          ("Organize desktop…", self.show_organize), ("Tidy up old files…", self.show_cleanup),
                          ("Show / hide panels", self.toggle_all), ("Hide everything (clean wallpaper)", self.toggle_clean),
                          (None, None), ("Quit GlassDesk", self.quit_app)):
            mi = Gtk.SeparatorMenuItem() if label is None else Gtk.MenuItem(label=label)
            if cb:
                mi.connect("activate", lambda _m, f=cb: f())
            menu.append(mi)
        menu.show_all()
        self._tray_menu = menu
        icon_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)), "icons")
        if AppIndicator is not None:
            ind = AppIndicator.Indicator.new("glassdesk", "glassdesk", AppIndicator.IndicatorCategory.APPLICATION_STATUS)
            if os.path.isdir(icon_dir):
                ind.set_icon_theme_path(icon_dir)
            ind.set_status(AppIndicator.IndicatorStatus.ACTIVE)
            ind.set_title("GlassDesk")
            ind.set_menu(menu)
            self.indicator = ind
        else:
            try:
                si = Gtk.StatusIcon()
                si.set_from_icon_name("glassdesk")
                si.set_tooltip_text("GlassDesk")
                si.connect("activate", lambda *a: self.show_settings())
                si.connect("popup-menu", lambda s, b, t: menu.popup(None, None, Gtk.StatusIcon.position_menu, s, b, t))
                self.indicator = si
            except Exception:
                self.indicator = None

    def bind_keys(self):
        if Keybinder is None or core.PREVIEW:
            return
        try:
            if not getattr(self, "_keys_init", False):
                Keybinder.init()
                Keybinder.bind("<Ctrl><Alt>G", lambda *a: self.toggle_all())
                Keybinder.bind("<Ctrl><Alt>F", lambda *a: self.show_search())
                self._keys_init = True
            want = bool(self.settings.get("peek_key", True))
            if want != getattr(self, "_peek_bound", False):
                if want:
                    Keybinder.bind("<Ctrl><Alt>space", lambda *a: self.peek())
                else:
                    Keybinder.unbind("<Ctrl><Alt>space")
                self._peek_bound = want
        except Exception as e:
            core.log("keys: %s" % e)

    def quit_app(self):
        if getattr(self, "mac", None) is not None:
            try:
                self.mac.shutdown()
            except Exception as e:
                core.log("mac shutdown: %s" % e)
        self.end_peek()
        if self.settings and (self.settings["hide_desktop_icons"] or self._clean_icons):
            core.set_desktop_icons_hidden(False)
        if self.settings:
            self.settings.save_now()
        for w in self.all_windows():
            w.destroy()
        self.release()
        self.quit()

    # ------------------------------------------------------------ files
    def pin(self, name, fid):
        cat = core.category_of(os.path.join(core.desktop_dir(), name))
        if fid == cat or fid is None:
            self.settings["pins"].pop(name, None)
        else:
            self.settings["pins"][name] = fid
        self.settings.save()

    def move_files(self, paths, folder, copy=False):
        errors = []
        for p in paths:
            src = Gio.File.new_for_path(p)
            dst_path = os.path.join(folder, os.path.basename(p))
            if os.path.abspath(dst_path) == os.path.abspath(p):
                continue
            base, ext = os.path.splitext(dst_path)
            n = 2
            while os.path.exists(dst_path):
                dst_path = "%s (%d)%s" % (base, n, ext)
                n += 1
            dst = Gio.File.new_for_path(dst_path)
            try:
                if copy:
                    if os.path.isdir(p):
                        shutil.copytree(p, dst_path)
                    else:
                        src.copy(dst, Gio.FileCopyFlags.NONE, None, None, None)
                    if dst_path.endswith(".desktop"):
                        # an app dragged in from search: make the launcher runnable from the desktop
                        os.chmod(dst_path, 0o755)
                        try:
                            Gio.File.new_for_path(dst_path).set_attribute_string("metadata::trusted", "true", Gio.FileQueryInfoFlags.NONE, None)
                        except Exception:
                            pass
                else:
                    src.move(dst, Gio.FileCopyFlags.NONE, None, None, None)
            except Exception as e:
                try:
                    (shutil.copytree if os.path.isdir(p) else shutil.copy2)(p, dst_path) if copy else shutil.move(p, dst_path)
                except Exception as e2:
                    errors.append("%s: %s" % (os.path.basename(p), e2))
        if errors:
            self.message("Some files couldn't be moved", "\n".join(errors[:6]))
        self.organizer.refresh_soon()

    def rename_file(self, path):
        old = os.path.basename(path)
        new = self.ask_text("Rename", "New name", old)
        if not new or new == old or "/" in new:
            return
        dst = os.path.join(os.path.dirname(path), new)
        if os.path.exists(dst):
            self.message("Can't rename", "Something called \"%s\" is already there." % new)
            return
        try:
            os.rename(path, dst)
            if old in self.settings["pins"]:
                self.settings["pins"][new] = self.settings["pins"].pop(old)
                self.settings.save()
        except Exception as e:
            self.message("Can't rename", str(e))
        self.organizer.refresh_soon()

    def trash_file(self, path):
        if not self.confirm("Move to Trash?", "\"%s\" will be moved to the Trash." % os.path.basename(path)):
            return
        try:
            Gio.File.new_for_path(path).trash(None)
        except Exception as e:
            self.message("Couldn't move it to the Trash", str(e))
        self.organizer.refresh_soon()

    # ------------------------------------------------------------ fences
    def new_fence_dialog(self):
        name = self.ask_text("New fence", "Name (for example School or Games)", "")
        if not name:
            return
        fid = "c-" + uuid.uuid4().hex[:8]
        self.settings["custom_fences"].append({"id": fid, "name": name.strip()})
        self.settings.save()
        self.rebuild()

    def new_folder_fence_dialog(self):
        d = self.choose_folder("Show a folder as a fence", os.path.expanduser("~/Downloads"))
        if not d:
            return
        fid = "f-" + uuid.uuid4().hex[:8]
        self.settings["folder_fences"].append({"id": fid, "path": d, "name": os.path.basename(d.rstrip("/"))})
        self.settings.save()
        self.organizer.watch()
        self.rebuild()

    def hide_fence(self, fid):
        if fid in core.CAT_NAME:
            self.settings["categories"][fid] = False
        else:
            self.settings["hidden_fences"].append(fid)
        self.settings.save()
        self.rebuild()

    def delete_fence(self, fid):
        name = self.organizer.fence_name(fid)
        if not self.confirm("Delete \"%s\"?" % name, "The fence is removed. Your files stay on your desktop and go back to their normal fences."):
            return
        self.settings["custom_fences"] = [c for c in self.settings["custom_fences"] if c["id"] != fid]
        self.settings["folder_fences"] = [c for c in self.settings["folder_fences"] if c["id"] != fid]
        self.settings["pins"] = {k: v for k, v in self.settings["pins"].items() if v != fid}
        self.settings["rules"] = [r for r in self.settings["rules"] if r.get("fence") != fid]
        self.settings["positions"].pop("fence:" + fid, None)
        self.settings["fence_opts"].pop(fid, None)
        self.settings.save()
        self.rebuild()

    def add_rule_dialog(self, fid):
        pat = self.ask_text("Add a rule", "Send files whose name matches (for example *.pdf or Screenshot*) to \"%s\""
                            % self.organizer.fence_name(fid), "")
        if pat:
            self.settings["rules"].append({"pattern": pat.strip(), "fence": fid})
            self.settings.save()
            self.refresh_fences()

    # ------------------------------------------------------------ dialogs
    def _dialog(self, title):
        d = Gtk.Dialog(title=title, modal=True)
        d.set_default_size(420, -1)
        d.set_keep_above(True)
        d.set_position(Gtk.WindowPosition.CENTER)
        d.set_icon_name("glassdesk")
        return d

    def ask_text(self, title, label, default=""):
        d = self._dialog(title)
        d.add_buttons("Cancel", Gtk.ResponseType.CANCEL, "OK", Gtk.ResponseType.OK)
        d.set_default_response(Gtk.ResponseType.OK)
        box = d.get_content_area()
        box.set_spacing(8)
        box.set_border_width(14)
        lb = Gtk.Label(label=label, xalign=0)
        lb.set_line_wrap(True)
        e = Gtk.Entry(text=default or "")
        e.set_activates_default(True)
        box.add(lb)
        box.add(e)
        d.show_all()
        d.present()
        r = d.run()
        val = e.get_text()
        d.destroy()
        return val if r == Gtk.ResponseType.OK else None

    def ask_multiline(self, title, default=""):
        d = self._dialog(title)
        d.set_default_size(460, 320)
        d.add_buttons("Cancel", Gtk.ResponseType.CANCEL, "Save", Gtk.ResponseType.OK)
        sw = Gtk.ScrolledWindow()
        sw.set_vexpand(True)
        tv = Gtk.TextView()
        tv.set_wrap_mode(Gtk.WrapMode.WORD_CHAR)
        tv.set_left_margin(8); tv.set_right_margin(8); tv.set_top_margin(8)
        tv.get_buffer().set_text(default or "")
        sw.add(tv)
        box = d.get_content_area()
        box.set_border_width(10)
        box.pack_start(sw, True, True, 0)
        d.show_all()
        d.present()
        r = d.run()
        b = tv.get_buffer()
        val = b.get_text(b.get_start_iter(), b.get_end_iter(), False)
        d.destroy()
        return val if r == Gtk.ResponseType.OK else None

    def choose_folder(self, title, start=""):
        d = Gtk.FileChooserDialog(title=title, action=Gtk.FileChooserAction.SELECT_FOLDER)
        d.add_buttons("Cancel", Gtk.ResponseType.CANCEL, "Choose", Gtk.ResponseType.OK)
        d.set_keep_above(True)
        if start and os.path.isdir(start):
            d.set_current_folder(start)
        r = d.run()
        path = d.get_filename()
        d.destroy()
        return path if r == Gtk.ResponseType.OK else None

    def choose_file(self, title, save=False, name=""):
        d = Gtk.FileChooserDialog(title=title, action=Gtk.FileChooserAction.SAVE if save else Gtk.FileChooserAction.OPEN)
        d.add_buttons("Cancel", Gtk.ResponseType.CANCEL, "Save" if save else "Open", Gtk.ResponseType.OK)
        d.set_keep_above(True)
        flt = Gtk.FileFilter()
        flt.set_name("GlassDesk layout")
        flt.add_pattern("*.glassdesk")
        d.add_filter(flt)
        if save:
            d.set_do_overwrite_confirmation(True)
            d.set_current_name(name)
        r = d.run()
        path = d.get_filename()
        d.destroy()
        return path if r == Gtk.ResponseType.OK else None

    def message(self, title, body):
        d = Gtk.MessageDialog(message_type=Gtk.MessageType.INFO, buttons=Gtk.ButtonsType.OK, text=title)
        d.format_secondary_text(body)
        d.set_keep_above(True)
        d.run()
        d.destroy()

    def confirm(self, title, body):
        d = Gtk.MessageDialog(message_type=Gtk.MessageType.QUESTION, buttons=Gtk.ButtonsType.YES_NO, text=title)
        d.format_secondary_text(body)
        d.set_keep_above(True)
        r = d.run()
        d.destroy()
        return r == Gtk.ResponseType.YES

    # ------------------------------------------------------------ windows
    def choose_clock_photos(self):
        """Pick a folder of your own photos for the clock, and switch the clock to them."""
        d = Gtk.FileChooserDialog(title="Choose a folder with your photos for the clock", action=Gtk.FileChooserAction.SELECT_FOLDER)
        d.add_buttons("Cancel", Gtk.ResponseType.CANCEL, "Choose", Gtk.ResponseType.OK)
        start = self.settings.get("clock_photos") or GLib.get_user_special_dir(GLib.UserDirectory.DIRECTORY_PICTURES) or os.path.expanduser("~")
        try:
            d.set_current_folder(start)
        except Exception:
            pass
        ok = d.run() == Gtk.ResponseType.OK
        folder = d.get_filename() if ok else None
        d.destroy()
        if folder:
            self.settings["clock_photos"] = folder
            self.settings["clock_style"] = "mine"
            self.settings.save()
            self.widgets["show_clock"].queue_draw()
        return bool(folder)

    def show_settings(self, page=None):
        from .settings_ui import SettingsWindow
        if self.settings_win is None:
            self.settings_win = SettingsWindow(self)
            self.settings_win.connect("destroy", lambda *a: setattr(self, "settings_win", None))
        self.settings_win.show_all()
        if page:
            try:
                self.settings_win.go(page)
            except Exception as e:
                core.log("settings page: %s" % e)
        self.settings_win.present()

    # ------------------------------------------------------------ 3.3: the Mac desktop
    light_mode = False
    dock = None
    topbar = None

    def start_mac(self):
        """The dock, the top bar and everything around them (see mac.py)."""
        from . import mac
        self.mac = mac.Mac(self)

    def mac_settings_changed(self):
        self.theme = Theme(self.settings)
        if getattr(self, "mac", None) is not None:
            self.mac.settings_changed()

    def dock_fence_ids(self):
        if not self.settings.get("dock_on"):
            return set()
        from .dock import fence_ids_in_docks
        return fence_ids_in_docks(self.settings)

    def dock_fences_changed(self):
        self.rebuild()

    def put_fence_in_dock(self, fid):
        from . import dock as D
        S = self.settings
        if not S.get("dock_on"):
            S["dock_on"] = True
        items = D.current_items(S)
        if not any(r.get("k") == "fence" and r.get("id") == fid for r in items):
            items.append({"k": "fence", "id": fid})
        S.save()
        self.mac_settings_changed()
        self.rebuild()

    def files_into_fence(self, paths, fid):
        folder = self.organizer.folder_of(fid)
        if folder:
            self.move_files([p for p in paths if os.path.dirname(p) != folder], folder)
            return
        desk = core.desktop_dir()
        outside = [p for p in paths if os.path.dirname(os.path.abspath(p)) != os.path.abspath(desk)]
        if outside:
            self.move_files(outside, desk)
        for p in paths:
            self.pin(os.path.basename(p), fid)
        self.refresh_fences()

    def show_apps(self, query=None):
        if getattr(self, "mac", None) is not None:
            self.mac.show_apps(query)
        else:
            from . import mac
            mac.Mac.standalone_apps(self, query)

    def show_spotlight(self):
        if getattr(self, "mac", None) is not None:
            self.mac.show_spotlight()

    def show_good_to_know(self):
        from .macextras import GoodToKnow
        GoodToKnow(self).open()

    def show_welcome(self):
        from .forms import WelcomeWindow
        WelcomeWindow(self).show_all()

    def show_whats_new(self, prev):
        from .forms import WelcomeWindow, whats_new_since, parse_version
        tips = whats_new_since(prev, parse_version(core.VERSION))
        if not tips:
            return
        short = lambda v: ".".join(str(p) for p in (v if v[2] else v[:2]))
        WelcomeWindow(self, "GlassDesk %s is here" % short(parse_version(core.VERSION)),
                      "What's new since version %s, the one you had." % short(prev), tips, "Got it").show_all()

    def show_cleanup(self):
        from . import cleanup
        cleanup.review(self)

    def show_organize(self):
        from .forms import OrganizeWindow
        OrganizeWindow(self).show_all()

    # ------------------------------------------------------------ themed look for menus and windows
    def apply_css(self):
        T = self.theme
        hx = core.rgb_hex
        acc = T.accent
        css = """
menu, .menu, .context-menu {{ background-color: {card}; color: {text}; border: 1px solid {line}; border-radius: 10px; padding: 4px; }}
menu menuitem {{ padding: 6px 12px; border-radius: 6px; color: {text}; }}
menu menuitem:hover {{ background-image: linear-gradient(to right, rgba({ar},{ag},{ab},0.55), rgba({br},{bg},{bb},0.35)); color: {text}; }}
menu menuitem:disabled {{ color: {sub}; }}
menu separator {{ background-color: {line}; margin: 4px 6px; }}
""".format(card=hx(T.ui_card), text=hx(T.ui_text), line=hx(T.ui_line), sub=hx(T.ui_sub),
           ar=int(acc[0] * 255), ag=int(acc[1] * 255), ab=int(acc[2] * 255),
           br=int(T.accent2[0] * 255), bg=int(T.accent2[1] * 255), bb=int(T.accent2[2] * 255))
        scr = Gdk.Screen.get_default()
        if scr is None:
            return
        if self._css is None:
            self._css = Gtk.CssProvider()
            Gtk.StyleContext.add_provider_for_screen(scr, self._css, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION + 1)
        try:
            self._css.load_from_data(css.encode())
        except Exception as e:
            core.log("css: %s" % e)

    # ------------------------------------------------------------ "Match my wallpaper"
    def pick_wallpaper_accent(self):
        if not self.settings.get("wall_accent"):
            return
        try:
            import colorsys
            p = core.wallpaper_path()
            if not p or not os.path.exists(p):
                return
            pb = GdkPixbuf.Pixbuf.new_from_file_at_scale(p, 80, 80, False)
            px, n, rs = pb.get_pixels(), pb.get_n_channels(), pb.get_rowstride()
            score, sums = [0.0] * 24, [[0.0, 0.0, 0.0] for _ in range(24)]
            for yy in range(pb.get_height()):
                for xx in range(pb.get_width()):
                    o = yy * rs + xx * n
                    r, g, b = px[o] / 255, px[o + 1] / 255, px[o + 2] / 255
                    h, l, sat = colorsys.rgb_to_hls(r, g, b)
                    if sat < 0.25 or l < 0.15 or l > 0.9:
                        continue
                    k = int(h * 24) % 24
                    w = sat * (1 - abs(l - 0.55))
                    score[k] += w
                    sums[k][0] += r * w; sums[k][1] += g * w; sums[k][2] += b * w
            best = max(range(24), key=lambda i: score[i])
            if score[best] <= 0:
                return
            avg = [v / score[best] for v in sums[best]]
            h, l, sat = colorsys.rgb_to_hls(*avg)
            c = colorsys.hls_to_rgb(h, max(0.55, min(0.68, l)), max(0.6, sat))
            self.settings["accent"] = core.rgb_hex(c)
        except Exception as e:
            core.log("wallpaper accent: %s" % e)

    # ------------------------------------------------------------ a layout for each monitor setup
    def display_key(self, rects=None):
        parts = ["%d_%d_%d_%d" % tuple(g) for g in (rects or self._logical)]
        import hashlib
        return "d" + hashlib.md5("|".join(sorted(parts)).encode()).hexdigest()[:8]

    def _to_logical_layouts(self):
        """Up to 3.3.1 places were saved in screen pixels, now in logical ones. On a scaled KDE screen, turn the saved
        places over once, so that everything stays where it was."""
        S = self.settings
        if S.get("logical_layouts") or not self._displays_known:
            return
        S["logical_layouts"] = True
        f, old = getattr(S, "desktop_factor", 1.0), self.display_key(self._actual)
        if f == 1.0 or not (S.get("display_key") or S["positions"]):
            return
        def turn(d):
            return {k: display_scale.to_layout(S, v) for k, v in d.items() if v}
        if S["display_key"] == old or not S.get("per_display"):
            S["positions"] = turn(S["positions"])
            if S["display_key"] == old:
                S["display_key"] = self.display_key()
            if not [k for k in S["layouts"] if k != old]:
                # always on this scaled screen: keep the size of everything too
                S["ui_scale"] = max(60, round(S["ui_scale"] / f))
        elif old in S["layouts"]:
            S["layouts"][self.display_key()] = turn(S["layouts"][old])
        S["layouts"].pop(old, None)

    def switch_display_layout(self):
        S = self.settings
        if not core.PREVIEW:
            self._to_logical_layouts()
        if core.PREVIEW or not S.get("per_display"):
            return
        key = self.display_key()
        if key == S.get("display_key"):
            return
        if S.get("display_key"):
            S["layouts"][S["display_key"]] = json.loads(json.dumps(S["positions"]))
        saved = S["layouts"].get(key)
        if saved:
            S["positions"] = json.loads(json.dumps(saved))
        S["display_key"] = key
        S.save()

    # ------------------------------------------------------------ stacks of fences or widgets
    def panel_name(self, win):
        if isinstance(win, Fence):
            return self.organizer.fence_name(win.fid)
        return getattr(win, "NAME", "") or W.NAMES.get(win.SETTING, win.key)

    def window_by_key(self, key):
        for w in self.all_windows():
            if w.key == key:
                return w
        return None

    def group_of(self, key):
        for g in self.settings["groups"]:
            if key in g:
                return g
        return None

    def apply_groups(self):
        """Only the first wanted panel of each stack shows; the others wait in the same spot."""
        self.live_groups = {}
        # panels hidden last time only because of a stack are wanted again before the stacks are worked out anew;
        # otherwise switching one stack would break every other stack
        for k in getattr(self, "_group_hidden", set()):
            w = self.window_by_key(k)
            if w is not None:
                w.wanted = True
        self._group_hidden = set()
        for g in self.settings["groups"]:
            live = [k for k in g if self.window_by_key(k) is not None and self.window_by_key(k).wanted]
            if len(live) < 2:
                continue
            for k in live:
                self.live_groups[k] = live
            for k in live[1:]:
                self.window_by_key(k).wanted = False
                self._group_hidden.add(k)

    def group_members(self, key):
        live = self.live_groups.get(key)
        if not live:
            return []
        return [(k, self.panel_name(self.window_by_key(k))) for k in live]

    def group_size(self, key):
        live = self.live_groups.get(key)
        if not live or not key.startswith("w:"):
            return None
        w = h = 0
        for k in live:
            win = self.window_by_key(k)
            nw, nh = win.natural_size()
            w, h = max(w, nw), max(h, nh)
        return w, h

    def switch_to(self, win, key):
        live = self.live_groups.get(win.key)
        g = self.group_of(win.key)
        if not live or not g or key not in live:
            return
        d = live.index(key) - live.index(win.key)
        pos = self.settings["positions"].get(win.key)
        if pos:
            old = self.settings["positions"].get(key)
            if isinstance(win, Fence):
                self.settings["positions"][key] = list(pos)                      # same spot and size
            else:
                self.settings["positions"][key] = list(pos[:2]) + (list(old[2:]) if old else [])
        g.remove(key)
        g.insert(0, key)
        self.settings.save()
        for k in live:
            self.window_by_key(k).wanted = True
        nxt = self.window_by_key(key)
        if nxt:
            nxt.play_enter(d, win.key)       # start before it shows, so the first frame is the first picture
        self.apply_groups()
        self.place_all()
        self.show_hide()

    def join_group(self, win, target):
        mine = self.group_of(win.key)
        if mine:
            mine.remove(win.key)
            if len(mine) < 2:
                self.settings["groups"].remove(mine)
        g = self.group_of(target.key)
        if g is None:
            g = [target.key]
            self.settings["groups"].append(g)
        g.insert(0, win.key)                  # the one you dropped shows, in the other one's spot
        tp = self.settings["positions"].get(target.key) or display_scale.to_layout(self.settings, target.panel_origin())
        if isinstance(win, Fence):
            self.settings["positions"][win.key] = list(tp)
        else:
            self.settings["positions"][win.key] = list(tp[:2])
        self.settings.save()
        self.rebuild()

    def leave_group(self, win):
        g = self.group_of(win.key)
        if not g:
            return
        g.remove(win.key)
        if len(g) < 2:
            self.settings["groups"].remove(g)
        self.settings["positions"].pop(win.key, None)
        self.settings.save()
        self.rebuild()

    def stack_menu(self, win):
        same = [w for w in self.all_windows() if w is not win and w.get_visible() and isinstance(w, Fence) == isinstance(win, Fence)]
        items = []
        if same:
            items.append(("Stack with", [(self.panel_name(o), (lambda o=o: self.join_group(win, o))) for o in same]))
        if self.live_groups.get(win.key):
            items.append(("Take out of stack", lambda: self.leave_group(win)))
        return items

    def _target_at(self, win, x, y):
        for o in self.all_windows():
            if o is win or not o.get_visible() or isinstance(o, Fence) != isinstance(win, Fence):
                continue
            ox, oy = o.panel_origin()
            pw, ph = o.panel_rect()[2:]
            if ox <= x < ox + pw and oy <= y < oy + ph:
                return o
        return None

    def drag_over(self, win, x, y):
        t = self._target_at(win, x, y)
        if t is self._drop_target:
            return
        if self._drop_target is not None:
            self._drop_target.drop_hint = False
            self._drop_target.queue_draw()
        self._drop_target = t
        if t is not None:
            t.drop_hint = True
            t.queue_draw()

    def drag_ended(self, win, x, y):
        t = self._drop_target
        self._drop_target = None
        if t is None:
            return
        t.drop_hint = False
        t.queue_draw()
        g = self.group_of(win.key)
        if g and t.key in g:
            return
        popup(t, [("Stack “%s” with “%s”?" % (self.panel_name(win), self.panel_name(t)), None), None,
                  ("Stack them", lambda: self.join_group(win, t)),
                  ("No, just put it here", lambda: None)])

    def show_search(self):
        from .forms import Launcher
        if self.search_win is not None:
            self.search_win.present()
            return
        self.search_win = Launcher(self)
        self.search_win.connect("destroy", lambda *a: setattr(self, "search_win", None))
        self.search_win.open()

    # ------------------------------------------------------------ preview (screenshots for docs)
    def write_preview(self, out):
        os.makedirs(out, exist_ok=True)
        extra = os.environ.get("GLASSDESK_PREVIEW_FORMS")
        if extra:
            self._shot_forms(out)
        lines = []
        for w in self.all_windows():
            if not w.wanted or not w.get_visible():
                continue
            a = w.get_allocation()
            surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, a.width, a.height)
            cr = cairo.Context(surf)
            w._on_draw(w, cr)
            name = w.key.replace(":", ".")
            surf.write_to_png(os.path.join(out, name + ".png"))
            x, y = w.get_position()
            lines.append("%s %d %d %d %d" % (name, x, y, a.width, a.height))
        with open(os.path.join(out, "layout.txt"), "w") as f:
            f.write("\n".join(lines) + "\n")
        if self.settings_win is None and os.environ.get("GLASSDESK_PREVIEW_SETTINGS"):
            self.show_settings()
            page = os.environ.get("GLASSDESK_PREVIEW_PAGE")
            if page:
                self.settings_win.stack.set_visible_child_name(page)
                self.settings_win.resize(980, 1000)
            GLib.timeout_add(900, lambda: self._shot_settings(out))
            return False
        self.quit_app()
        return False

    def _shot_forms(self, out):
        from .forms import Launcher, WelcomeWindow, OrganizeWindow
        l = Launcher(self)
        l.load_items()
        l.set_query("")
        l.render_png(os.path.join(out, "launcher.png"), (610, 230))
        l.set_query("12*(3+4)")
        l.render_png(os.path.join(out, "launcher-calc.png"), (610, 230))
        l.set_query("ocea")
        l.render_png(os.path.join(out, "launcher-theme.png"), (610, 230))
        WelcomeWindow(self).render_png(os.path.join(out, "welcome.png"), (640, 290))
        from .forms import whats_new_since, parse_version
        WelcomeWindow(self, "GlassDesk 2.2.1 is here", "What's new since version 2.1, the one you had.",
                      whats_new_since((2, 1, 0), parse_version(core.VERSION)), "Got it").render_png(os.path.join(out, "whatsnew.png"), (640, 230))
        from . import cleanup
        now = __import__("time").time()
        class St:
            def __init__(self, size, days):
                self.st_size, self.st_mtime = size, now - days * 86400
        f = cleanup.folders()
        items = [cleanup.Item("/x/Screenshot from 2026-09-02 18-14-55.png", "shots", "x", St(412000, 85)),
                 cleanup.Item("/x/Screenshot from 2026-10-11 09-22-10.png", "shots", "x", St(1210000, 46)),
                 cleanup.Item("/x/Screenshot from 2026-10-28 20-45-12.png", "shots", "x", St(880000, 29)),
                 cleanup.Item("/x/steam_latest.deb", "installers", "x", St(3900000, 120)),
                 cleanup.Item("/x/discord-0.0.71.deb", "installers", "x", St(98000000, 64)),
                 cleanup.Item("/x/GlassDesk-2.0.0-x86_64.AppImage", "installers", "x", St(1391000, 40)),
                 cleanup.Item("/x/old notes.txt", "desktop", "x", St(4000, 140)),
                 cleanup.Item("/x/ubuntu-26.04-desktop-amd64.iso", "big", None, St(6482409472, 62))]
        cleanup.CleanupWindow(self, items).render_png(os.path.join(out, "cleanup.png"), (640, 230))
        OrganizeWindow(self).render_png(os.path.join(out, "organize.png"), (510, 220))

    def _shot_settings(self, out):
        w = self.settings_win
        win = w.get_window()
        a = w.get_allocation()
        pb = Gdk.pixbuf_get_from_window(win, 0, 0, a.width, a.height)
        if pb:
            pb.savev(os.path.join(out, "settings.png"), "png", [], [])
        self.quit_app()
        return False


def main():
    os.environ.setdefault("NO_AT_BRIDGE", "1")
    if "--preview" in sys.argv:
        os.environ["GLASSDESK_PREVIEW"] = "1"
        core.PREVIEW = True
        if "light" in sys.argv:
            os.environ["GLASSDESK_LIGHT"] = "1"
    if "--version" in sys.argv:
        print("GlassDesk", core.VERSION)
        return 0
    if "--help" in sys.argv or "-h" in sys.argv:
        print("GlassDesk %s - glass desktop organizer and widgets\n\n"
              "  glassdesk             start (or open Settings if already running)\n"
              "  glassdesk --search    find something on your desktop\n"
              "  glassdesk --toggle    show or hide all panels\n"
              "  glassdesk --settings  open Settings\n"
              "  glassdesk --spotlight       open Spotlight\n"
              "  glassdesk --apps            open Applications\n"
              "  glassdesk --control-center  open Control Center\n"
              "  glassdesk --widgets         open the widget panel\n"
              "  glassdesk --overview        your desktop's window overview\n"
              "  glassdesk --restore         give back the desktop icons and your desktop's panel\n"
              "  glassdesk --quit      quit GlassDesk" % core.VERSION)
        return 0
    alone = SNAP and "--preview" not in sys.argv
    if alone and tell_running(sys.argv[1:]):
        return 0
    try:
        app = GlassDeskApp()
        if alone:
            listen_running(app)
        return app.run(sys.argv)
    except Exception as e:
        core.log("crash: %r" % e)
        raise
