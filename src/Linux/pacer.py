# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""JAM Codex Pacer for Linux. GTK runs on the main thread, Mono owns the plan."""
import json
from pathlib import Path
import signal
import subprocess
import sys
import threading

import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
gi.require_foreign("cairo")
from gi.repository import Gtk, Gdk, Gio, GLib

from integration import Tray, TITLE, startup_enabled, set_startup
from placement import Placement, clamp, corner_position, directory
from style import Style
from views import Dashboard, Widget

ENGINE = Path(__file__).resolve().with_name("Pacer.Engine.dll")


def signal_watcher():
    # Some distributions expose GLibUnix without the signal_add binding.
    try:
        gi.require_version("GLibUnix", "2.0")
        from gi.repository.GLibUnix import signal_add
    except (ImportError, ValueError):
        return GLib.unix_signal_add
    return signal_add


class Pacer(Gtk.Application):
    def __init__(self):
        super().__init__(application_id="io.github.JramJAM.CodexPacer",
                         flags=Gio.ApplicationFlags.HANDLES_COMMAND_LINE)
        self.ready = self.updating = self.closing = False
        self.engine = self.tray = self.data = None
        self.timer = self.saver = 0
        self.startup_warning = ""
        self.want_show = self.want_restore = False
        # A second visible window is session-only. Placement still tracks
        # the primary view to restore at the next launch.
        self.independent = False
        self.compact_key = None
        self.remap_dashboard = False
        self.pending = []
        self.allowance_saves = []

    def do_startup(self):
        Gtk.Application.do_startup(self)
        self.hold()
        watch_signal = signal_watcher()
        watch_signal(GLib.PRIORITY_DEFAULT, signal.SIGTERM, self.quit)
        watch_signal(GLib.PRIORITY_DEFAULT, signal.SIGINT, self.quit)
        config = directory("XDG_CONFIG_HOME", ".config")
        state = directory("XDG_STATE_HOME", ".local/state")
        self.place = Placement(state)
        try:
            self.engine = subprocess.Popen(["mono", str(ENGINE), str(config), str(state)],
                                           stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                           encoding="utf-8", bufsize=1)
        except OSError:
            GLib.idle_add(self.failed)
            return
        threading.Thread(target=self.receive, daemon=True).start()

    def receive(self):
        try:
            stream = self.engine.stdout
            GLib.idle_add(self.build, json.loads(stream.readline()))
            for line in stream:
                GLib.idle_add(self.render, json.loads(line))
        except (ValueError, OSError):
            pass
        GLib.idle_add(self.failed)

    def failed(self):
        if self.closing:
            return
        self.closing = True
        dialog = Gtk.MessageDialog(message_type=Gtk.MessageType.ERROR, buttons=Gtk.ButtonsType.CLOSE,
                                   text="Could not run the Pacer engine.")
        dialog.format_secondary_text("Check the Mono runtime and extract the complete download again.")
        dialog.run()
        dialog.destroy()
        self.quit()

    def build(self, themes):
        self.style = Style(themes, self.redraw)
        self.widget = Widget(self)
        self.widget.set_mini(self.place.mini)
        self.full = Dashboard(self)
        for window in (self.full, self.widget):
            window.set_icon_name("appointment-soon")
            window.connect("key-press-event", self.key)
            window.connect("configure-event", self.moved)
        self.full.connect("delete-event", lambda *_: self.quit() or True)
        self.full.connect("focus-in-event", self.dashboard_focused)
        self.full.connect("key-release-event", self.release_compact_key)
        self.widget.connect("delete-event", self.widget_closed)
        self.full.get_screen().connect("monitors-changed", self.monitors_changed)
        self.tray = Tray(self)
        self.startup()
        self.full.hide_button.set_label("_Hide" if self.tray.available else "_Minimize")
        self.command("tick")
        GLib.timeout_add(1500, self.tray_changed)

    def do_command_line(self, command):
        if "--tray" not in command.get_arguments()[1:]:
            remote = command.get_is_remote()
            # Like Windows, reopening a visible card must reach the dashboard.
            # In particular, present() cannot unminimize it on Wayland.
            if remote and self.ready and self.place.compact and self.widget.get_visible():
                self.show_dashboard()
            else:
                self.show(restore=remote)
        return 0

    def startup(self, enabled=None):
        if self.updating:
            return
        self.updating = True
        try:
            self.startup_warning = ""
            error = "Could not change Start at sign-in. Check your autostart folder permissions."
            if enabled is not None:
                try:
                    set_startup(enabled)
                except OSError:
                    self.startup_warning = error
            # Always display the actual entry, including after a failed write.
            try:
                current = startup_enabled()
                if enabled is not None and current != enabled:
                    self.startup_warning = error
            except OSError:
                current = None
                self.startup_warning = "Check permissions or an existing Pacer entry in your autostart folder."
            self.full.settings.update_startup(current, self.startup_warning)
        finally:
            self.updating = False
        self.redraw()

    @property
    def window(self):
        return self.widget if self.place.compact else self.full

    def tray_changed(self):
        if self.closing:
            return
        self.full.hide_button.set_label("_Hide" if self.tray.available else "_Minimize")
        if not self.tray.available and not self.window.get_visible():
            self.show()

    def show(self, restore=True):
        if not self.ready:
            self.want_show = True
            self.want_restore |= restore
            return
        # A repeat launch or tray Open must always lead to usable controls.
        if restore and self.place.compact and self.widget.locked:
            self.select(False)
            return
        self.present_window(self.window)
        self.command("tick")

    def present_window(self, window, target=None):
        compact = window == self.widget
        locked = compact and self.widget.locked
        # Snapping must leave keyboard focus and the grab with the tray menu.
        show_without_focus = compact and (locked or self.independent or target is not None)
        if compact:
            window.set_focus_on_map(not show_without_focus)
        elif self.remap_dashboard:
            # Wayland has no unminimize request. A fresh map restores the
            # dashboard even if the compositor ignored present() while minimized.
            self.remap_dashboard = False
            window.hide()
        remapping = not window.get_visible() and window.get_realized()
        if not window.get_visible():
            if target is not None:
                window.move(*target)
            else:
                beside = self.full if compact and self.independent else None
                self.place.restore(window, compact, beside)
        if show_without_focus:
            window.show()
        else:
            window.present()
            if compact:
                self.widget.switch.grab_focus()
        if remapping:
            # X11 window managers can clear ABOVE while withdrawing a hidden
            # window. Send the new request after GTK maps the window again.
            window.set_keep_above(locked or self.data["AlwaysOnTop"])

    def snap_compact(self, area, corner):
        if not self.place.compact and not self.independent:
            self.independent = True
            self.widget.set_mini(False)
            self.full.set_independent(True)
        # Skip normal restore, including placement beside a dashboard that
        # might never have been mapped on a hidden sign-in launch.
        size = self.widget.get_preferred_size()[1]
        self.present_window(self.widget, corner_position(area, size.width, size.height, corner))
        self.move_compact(corner_position(area, *self.widget.get_size(), corner))
        self.command("tick")

    def center_compact(self, mini, area):
        if not self.independent or self.widget.mini != mini:
            return
        if area is None:
            # Native Wayland delegates placement to the compositor. Remap the
            # same card so it can be placed again, even if minimized.
            self.widget.hide()
            self.present_window(self.widget)
            return
        width, height = self.widget.get_size()
        x = area.x + (area.width - width) // 2
        y = area.y + (area.height - height) // 2
        self.move_compact(clamp(x, y, width, height, area))
        # Overlap with the dashboard is intentional. Raise without taking focus.
        self.widget.get_window().raise_()

    def move_compact(self, target):
        if self.widget.get_window().get_state() & Gdk.WindowState.ICONIFIED:
            self.widget.deiconify()
        self.widget.move(*target)
        self.place.positions["widget"] = list(target)
        self.place.save()

    def show_dashboard(self):
        if self.place.compact:
            self.select(False)
        else:
            self.show()

    def dashboard_focused(self, *_):
        self.remap_dashboard = False
        self.compact_key = None

    def monitors_changed(self, *_):
        if self.ready:
            for window in (self.full, self.widget):
                if window.get_mapped():
                    self.place.restore(window, window == self.widget)

    def moved(self, window, event):
        if self.ready and window.get_mapped():
            if self.saver:
                GLib.source_remove(self.saver)
            self.saver = GLib.timeout_add(300, self.save)
        return False

    def save(self):
        if self.saver:
            GLib.source_remove(self.saver)
            self.saver = 0
        self.place.remember(self.full, False)
        self.place.remember(self.widget, True)
        self.place.save()

    def compact_action(self, shift, mini=False):
        if self.independent and self.widget.mini == mini:
            self.select(False)
        elif self.independent or shift:
            self.independent = True
            self.widget.set_mini(mini)
            self.full.set_independent(True, mini)
            self.present_window(self.widget)
            self.command("tick")
        else:
            self.select(True, mini)

    def widget_closed(self, *_):
        if self.independent:
            self.select(False)
        else:
            self.dismiss()
        return True

    def select(self, compact, mini=False):
        if self.independent:
            self.save()
            self.widget.hide()
            self.independent = False
            self.full.set_independent(False)
            self.show(restore=False)
            return
        if compact == self.place.compact:
            return
        self.place.remember(self.window, self.place.compact)
        self.window.hide()
        self.place.compact = compact
        self.place.mini = mini
        if compact:
            self.widget.set_mini(mini)
        self.place.save()
        self.show(restore=False)

    def dismiss(self):
        self.save()
        if self.tray.available:
            self.window.hide()
        else:
            if self.window == self.full and "Wayland" in type(self.full.get_display()).__name__:
                self.remap_dashboard = True
            self.window.iconify()

    def release_compact_key(self, window, event):
        if event.keyval == self.compact_key:
            self.compact_key = None
            return True
        return False

    def key(self, window, event):
        if window == self.widget and self.widget.locked:
            return True
        if window == self.full and event.keyval == self.compact_key:
            return True
        if event.keyval == Gdk.KEY_Escape:
            if window == self.widget:
                self.select(False)
            elif self.full.settings.get_active():
                self.full.settings.get_popover().hide()
            else:
                self.dismiss()
        elif (window == self.full and self.full.get_focus() in (self.full.mini, self.full.compact)
              and event.keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter, Gdk.KEY_space)
              and event.state & Gdk.ModifierType.SHIFT_MASK):
            self.compact_key = event.keyval
            self.compact_action(True, self.full.get_focus() == self.full.mini)
        elif window == self.widget and event.keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter):
            if self.widget.get_focus() == self.widget.back:
                self.widget.back.clicked()
            else:
                self.widget.switch.clicked()
        elif event.keyval == Gdk.KEY_F5:
            self.refresh()
        elif event.keyval in (Gdk.KEY_q, Gdk.KEY_Q) and event.state & Gdk.ModifierType.CONTROL_MASK:
            self.quit()
        else:
            return False
        return True

    def command(self, action, *args):
        if self.updating or self.closing:
            return
        view = "both" if self.independent else "compact" if self.place.compact else "full"
        message = [view, action, *args]
        self.pending.append(action)
        try:
            self.engine.stdin.write(json.dumps(message) + "\n")
        except OSError:
            self.failed()

    def change_mode(self, weekly):
        self.command("weekly" if weekly else "daily")

    def save_allowance(self, value, on_saved):
        # The dialog and tray editor can submit before either reply arrives.
        # Keep the original recipient in command order.
        if not self.updating and not self.closing:
            self.allowance_saves.append(on_saved)
            self.command("allowance", value)

    def set_locked(self, locked):
        self.command("lock" if locked else "unlock")

    def refresh(self):
        self.command("refresh")

    def tick(self):
        self.timer = 0
        self.command("tick")

    def render(self, data):
        if self.closing:
            return
        action = self.pending.pop(0)
        if action == "parse-reset":
            self.full.reset.parsed(data)
            return
        if action == "allowance":
            self.allowance_saves.pop(0)(data)
        elif action == "reset":
            self.full.reset.saved(data["ResetError"])
        previous_theme = self.style.themes.get(self.style.current)
        if action in ("reload-themes", "import-themes", "remove-theme", "export-themes"):
            self.full.theme.catalog_changed(data["Themes"], data["ThemeError"] or data["ImportStatus"])
        stacking_changed = self.data is None or self.data["AlwaysOnTop"] != data["AlwaysOnTop"]
        if stacking_changed:
            self.full.set_keep_above(data["AlwaysOnTop"])
        if stacking_changed or self.data["Locked"] != data["Locked"]:
            self.widget.set_keep_above(data["AlwaysOnTop"] or data["Locked"])
        self.widget.set_locked(data["Locked"])
        self.data = data
        # The same ID can resolve to new colors or a personal override.
        if (not self.ready or self.style.current != data["Theme"]
                or previous_theme != self.style.themes.get(data["Theme"])):
            self.style.apply(data["Theme"], animate=self.ready)
        else:
            self.redraw()
        if action == "reload-themes":
            self.full.theme.show_picker()
        if not self.ready:
            self.ready = True
            if self.want_show:
                self.show(restore=self.want_restore)
        if data["Alert"] and not (self.full.get_visible() or self.widget.get_visible()):
            notification = Gio.Notification.new(TITLE)
            notification.set_body(data["Alert"])
            self.send_notification("pace", notification)
        if self.timer:
            GLib.source_remove(self.timer)
        self.timer = GLib.timeout_add(data["TickDelay"], self.tick)

    def redraw(self):
        if not self.data:
            return
        d = self.data
        notice = " ".join(filter(None, (d["Texts"]["Notice"], self.place.warning, self.startup_warning,
                                        self.full.settings.opacity.preference.warning)))
        self.updating = True
        try:
            self.full.update(d, self.style.roles, notice)
            self.widget.update(d, self.style.roles, notice)
            self.tray.update_settings()
            self.tray.update(d["TrayLabel"], d["Hint"], d["ShowPoints"], self.full)
        finally:
            self.updating = False

    def do_shutdown(self):
        self.closing = True
        if self.ready:
            self.full.settings.opacity.flush()
            self.save()
        if self.tray:
            self.tray.close()
        if self.engine:
            try:
                self.engine.stdin.close()
            except BrokenPipeError:
                pass
            try:
                self.engine.wait(timeout=3)
            except subprocess.TimeoutExpired:
                self.engine.kill()
                self.engine.wait()
        Gtk.Application.do_shutdown(self)


if __name__ == "__main__":
    GLib.set_application_name(TITLE)
    sys.exit(Pacer().run(sys.argv))
