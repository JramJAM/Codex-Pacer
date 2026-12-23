# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""Linux desktop startup and notification area integration."""
import os
from pathlib import Path
import tempfile

import cairo
import gi

gi.require_version("Gdk", "3.0")
gi.require_version("Gtk", "3.0")
from gi.repository import Gdk, Gio, GLib, Gtk

TITLE = "JAM Codex Pacer"
LAUNCHER = Path(os.environ.pop("PACER_LAUNCHER", Path(__file__).resolve().parents[2] / "jam-codex-pacer"))
WATCHER = "org.kde.StatusNotifierWatcher"
ITEM = "org.kde.StatusNotifierItem"
PATH = "/StatusNotifierItem"
V = GLib.Variant


def _entry():
    root = Path(os.environ.get("XDG_CONFIG_HOME", ""))
    if not root.is_absolute():
        root = Path.home() / ".config"
    return root / "autostart" / "jam-codex-pacer.desktop"


def _desktop():
    # Exec quoting is parsed after desktop-entry string escaping.
    command = str(LAUNCHER)
    if any(ord(c) < 32 for c in command):
        raise OSError("Unsupported launcher path")
    for char in '\\$"\x60':
        command = command.replace(char, "\\" + char)
    command = command.replace("\\", "\\\\").replace("%", "%%")
    return ("[Desktop Entry]\nType=Application\nName=" + TITLE +
            '\nExec="' + command + '" --tray\nTerminal=false\n')


def startup_enabled():
    path = _entry()
    if path.is_symlink():
        raise OSError("Linked startup entry")
    try:
        if not path.is_file() and path.exists():
            raise OSError("Invalid startup entry")
        with path.open("rb") as stream:
            if stream.read(8192) != _desktop().encode():
                raise OSError("Startup entry was changed outside Pacer")
    except FileNotFoundError:
        return False
    return True


def set_startup(enabled):
    path = _entry()
    if startup_enabled() == enabled:
        return
    if not enabled:
        path.unlink()
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent) as stream:
        stream.write(_desktop().encode())
        stream.flush()
        os.link(stream.name, path)


def _icon(label, widget):
    size = 48
    surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, size, size)
    ctx = cairo.Context(surface)
    widget = widget or Gtk.Label()
    style = widget.get_style_context()
    fg = style.get_color(Gtk.StateFlags.NORMAL)
    bg = style.get_background_color(Gtk.StateFlags.NORMAL)
    found = bg.alpha == 1
    if not found:
        found, bg = style.lookup_color("theme_bg_color")
    if found:
        Gdk.cairo_set_source_rgba(ctx, bg)
    else:
        ctx.set_source_rgb(*(1 - v for v in (fg.red, fg.green, fg.blue)))
    ctx.paint()
    Gdk.cairo_set_source_rgba(ctx, fg)
    if label:
        ctx.select_font_face("Sans", cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_BOLD)
        ctx.set_font_size(36)
        x, y, w, h, _, _ = ctx.text_extents(label)
        ctx.translate(size / 2, size / 2)
        ctx.scale(min(1, 44 / max(1, w)), 1)
        ctx.move_to(-w / 2 - x, -h / 2 - y)
        ctx.show_text(label)
    else:
        ctx.set_line_width(4)
        ctx.arc(24, 24, 20, 0, 6.284)
        ctx.move_to(24, 10)
        ctx.line_to(24, 24)
        ctx.line_to(34, 30)
        ctx.stroke()
    return Gdk.pixbuf_get_from_surface(surface, 0, 0, size, size)


# StatusNotifierItem hosts request a pixmap in network-order ARGB. Provide a
# D-Bus menu too, for shells that handle clicks themselves.
_PROPERTIES = dict(Category="s", Id="s", Title="s", Status="s", IconName="s",
                   IconPixmap="a(iiay)", ToolTip="(sa(iiay)ss)", Menu="o", ItemIsMenu="b")


def _interface(name, methods, properties=None):
    xml = '<node><interface name="' + name + '">'
    for prop, kind in (properties or {}).items():
        xml += f'<property name="{prop}" type="{kind}" access="read"/>'
    for method, types in methods.items():
        xml += f'<method name="{method}">'
        for direction, args in zip(("in", "out"), types):
            for kind in args.split():
                xml += f'<arg direction="{direction}" type="{kind}"/>'
        xml += '</method>'
    return Gio.DBusNodeInfo.new_for_xml(xml + '</interface></node>').interfaces[0]


_ITEM = _interface(ITEM, {"Activate": ("i i",), "SecondaryActivate": ("i i",),
                          "ContextMenu": ("i i",)}, _PROPERTIES)
_MENU = _interface("com.canonical.dbusmenu", {
    "GetLayout": ("i i as", "u (ia{sv}av)"), "Event": ("i s v u",),
    "AboutToShow": ("i", "b"), "GetGroupProperties": ("ai as", "a(ia{sv})"),
}, {"Version": "u"})


class Tray:
    def __init__(self, show, dashboard, refresh, quit, changed, set_locked):
        self.changed = changed
        self.show = show
        self.dashboard = dashboard
        self.last_activation = None
        self.available = self.registered = False
        self.owner = self.bus = None
        self.objects = []
        self.menu = Gtk.Menu()
        for text, action in (("Open " + TITLE, dashboard), ("Refresh", refresh), ("Quit", quit)):
            item = Gtk.MenuItem.new_with_label(text)
            item.connect("activate", lambda _, fn=action: fn())
            self.menu.append(item)
        self.lock = Gtk.CheckMenuItem.new_with_label("Lock Compact Mode")
        self.lock_handler = self.lock.connect("toggled", lambda item: set_locked(item.get_active()))
        self.menu.insert(self.lock, 2)
        self.items = self.menu.get_children()
        self.lock_id = self.items.index(self.lock) + 1
        self.locked = False
        self.menu.show_all()
        self.icon = None
        if Gdk.Display.get_default().__class__.__name__ == "X11Display":
            self.icon = Gtk.StatusIcon()
            self.icon.set_title(TITLE)
            self.icon.connect("activate", lambda _: show())
            self.icon.connect("button-press-event", self._press)
            self.icon.connect("popup-menu", lambda *args: self._popup())
            self.icon.connect("notify::embedded", self._check)
        self.submitted = False
        self.subscription = None
        self.update("?", "Daily Allowance · Checking…\nWeekly Pace · Checking…\nForecast unavailable", True)
        if self.icon:
            self.icon.set_visible(True)
        self.watch = Gio.bus_watch_name(Gio.BusType.SESSION, WATCHER,
                                        Gio.BusNameWatcherFlags.NONE, self._found, self._lost)

    def _press(self, icon, event):
        if event.button == 1 and event.type == Gdk.EventType.DOUBLE_BUTTON_PRESS:
            self.dashboard()
            return True
        return False

    def update_lock(self, locked):
        if self.locked == locked:
            return
        self.locked = locked
        with self.lock.handler_block(self.lock_handler):
            self.lock.set_active(locked)
        if self.registered:
            changes = [(self.lock_id, {"toggle-state": V("i", int(locked))})]
            self.bus.emit_signal(None, "/Menu", _MENU.name, "ItemsPropertiesUpdated",
                                 V("(a(ia{sv})a(ias))", (changes, [])))

    def _popup(self):
        self.menu.popup_at_pointer(None)

    def _check(self, *_):
        available = self.registered or (self.icon is not None and self.icon.is_embedded())
        if self.available != available:
            self.available = available
            self.changed()

    def _found(self, bus, name, owner):
        self.owner = owner
        if not self.objects:
            self.bus = bus
            for path, interface in ((PATH, _ITEM), ("/Menu", _MENU)):
                self.objects.append(bus.register_object(path, interface, self._method, self._get, None))
        self.subscription = bus.signal_subscribe(owner, WATCHER, None, "/StatusNotifierWatcher",
                                                 None, Gio.DBusSignalFlags.NONE, self._signal)
        bus.call(owner, "/StatusNotifierWatcher", WATCHER, "RegisterStatusNotifierItem",
                 V("(s)", (PATH,)), None, Gio.DBusCallFlags.NONE, 3000, None, self._ready, owner)

    def _ready(self, bus, result, owner):
        try:
            bus.call_finish(result)
        except GLib.Error:
            return
        if owner == self.owner:
            self.submitted = True
            self._probe()

    def _signal(self, bus, sender, path, interface, signal, params):
        if self.submitted and signal in ("StatusNotifierHostRegistered", "StatusNotifierHostUnregistered"):
            self._probe()

    def _probe(self):
        self.bus.call(self.owner, "/StatusNotifierWatcher", "org.freedesktop.DBus.Properties",
                      "Get", V("(ss)", (WATCHER, "IsStatusNotifierHostRegistered")),
                      None, Gio.DBusCallFlags.NONE, 3000, None, self._host, self.owner)

    def _host(self, bus, result, owner):
        try:
            present = bus.call_finish(result).unpack()[0]
        except GLib.Error:
            return
        if owner == self.owner:
            self.registered = bool(present)
            if self.icon:
                self.icon.set_visible(not self.registered)
            self._check()

    def _disconnect(self):
        self.submitted = False
        self.last_activation = None
        self.owner = None
        if self.subscription:
            self.bus.signal_unsubscribe(self.subscription)
            self.subscription = None

    def _lost(self, bus, name):
        self._disconnect()
        self.registered = False
        if self.icon:
            self.icon.set_visible(True)
        self._check()

    def _get(self, bus, sender, path, interface, prop):
        if path == "/Menu":
            return V("u", 3)
        return V(_PROPERTIES[prop], self.values[prop])

    def _primary_action(self, sender, params):
        # StatusNotifier sends individual activations without a click count.
        x, y = params.unpack()
        now = GLib.get_monotonic_time()
        if self.last_activation:
            host, px, py, when = self.last_activation
            settings = Gtk.Settings.get_default().props
            if (sender == host and now - when <= settings.gtk_double_click_time * 1000
                    and max(abs(x - px), abs(y - py)) <= settings.gtk_double_click_distance):
                self.last_activation = None
                return self.dashboard
        self.last_activation = sender, x, y, now
        return self.show

    def _method(self, bus, sender, path, interface, method, params, reply):
        action = result = None
        if path == PATH and method == "Activate":
            action = self._primary_action(sender, params)
        elif path == PATH:
            self.last_activation = None
            action = self._popup if method == "ContextMenu" else self.show
        elif method == "Event":
            self.last_activation = None
            index, event, _, _ = params.unpack()
            if event == "clicked" and 1 <= index <= len(self.items):
                action = self.items[index - 1].activate
        elif method == "AboutToShow":
            result = V("(b)", (False,))
        else:
            items = [(i, {"label": V("s", item.get_label())}) for i, item in enumerate(self.items, 1)]
            items[self.lock_id - 1][1].update({"toggle-type": V("s", "checkmark"),
                                              "toggle-state": V("i", int(self.locked))})
            if method == "GetLayout":
                children = [V("(ia{sv}av)", (i, attrs, [])) for i, attrs in items]
                result = V("(u(ia{sv}av))", (1, (0, {"children-display": V("s", "submenu")}, children)))
            else:
                result = V("(a(ia{sv}))", (items,))
        reply.return_value(result)
        if action:
            action()

    def update(self, label, hint, points, widget=None):
        pixbuf = _icon(label if points else None, widget)
        rgba = pixbuf.get_pixels()
        argb = bytearray(len(rgba))
        for i in range(4):
            argb[(i + 1) % 4::4] = rgba[i::4]
        values = dict(Category="ApplicationStatus", Id="jam-codex-pacer", Title=TITLE,
                      Status="Active", IconName="", ItemIsMenu=False, Menu="/Menu",
                      ToolTip=("", [], TITLE, GLib.markup_escape_text(hint)),
                      IconPixmap=[(pixbuf.get_width(), pixbuf.get_height(), bytes(argb))])
        if values == getattr(self, "values", None):
            return
        self.values = values
        if self.icon:
            self.icon.set_from_pixbuf(pixbuf)
            # StatusNotifier has a separate title field. GTK needs the full plain text.
            self.icon.set_tooltip_text(TITLE + "\n" + hint)
        if self.registered:
            for signal in ("NewIcon", "NewToolTip"):
                self.bus.emit_signal(None, PATH, ITEM, signal, None)

    def close(self):
        Gio.bus_unwatch_name(self.watch)
        self._disconnect()
        for obj in self.objects:
            self.bus.unregister_object(obj)
        if self.icon:
            self.changed = lambda: None
            self.icon.set_visible(False)
        self.menu.destroy()
