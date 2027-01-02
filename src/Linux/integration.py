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

from allowance import AllowanceMenu
from appearance import ScaleMenu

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
    "AboutToShowGroup": ("ai", "ai ai"), "EventGroup": ("a(isvu)", "ai"),
    "AboutToShow": ("i", "b"), "GetGroupProperties": ("ai as", "a(ia{sv})"),
}, {"Version": "u"})


def menu_item(menu, text, action=None):
    item = Gtk.MenuItem.new_with_label(text)
    if action:
        item.connect("activate", lambda _: action())
    else:
        item.set_submenu(Gtk.Menu())
    menu.append(item)
    return item


class Tray:
    def __init__(self, app):
        self.app = app
        self.changed = app.tray_changed
        self.show = app.show
        self.dashboard = app.show_dashboard
        self.last_activation = None
        self.click_timer = 0
        self.available = self.registered = False
        self.owner = self.bus = None
        self.objects = []
        self.x11 = Gdk.Display.get_default().__class__.__name__ == "X11Display"
        self.area = None
        self.prepared = False
        self.settings = app.full.settings
        self.menu = Gtk.Menu()
        menu_item(self.menu, "Open " + TITLE, self.dashboard)
        menu_item(self.menu, "Refresh", app.refresh)
        self.controls = {}
        self._add_toggle(app.full.points, app.full.points.get_label())
        self.snap = menu_item(self.menu, self.settings.position.get_label())
        corners = self.snap.get_submenu()
        self.position_menus = (corners, self.settings.position.get_popup())
        for menu in self.position_menus:
            for corner in ("Top Left", "Top Right", "Bottom Left", "Bottom Right"):
                menu_item(menu, corner, lambda name=corner, source=menu: self._snap(source, name))
            menu.append(Gtk.SeparatorMenuItem())
            menu.show_all()
            menu.connect("show", lambda _: self.refresh_monitors())
        self.menu.append(Gtk.SeparatorMenuItem())
        self._settings_menu()
        self.menu.append(Gtk.SeparatorMenuItem())
        menu_item(self.menu, "Quit", app.quit)
        for menu in (self.menu, corners, self.controls[self.settings.forecast].get_submenu(),
                     self.allowance, *(part.get_submenu() for part in self.allowance.parts),
                     self.opacity.get_submenu(), self.weekly_range.get_submenu()):
            menu.connect("button-release-event", self._setting_release)
            menu.connect("activate-current", self._setting_key)
        # Stable IDs for both top-level items and submenu children.
        fixed = [self.menu] + self.menu.get_children()
        for item in self.menu.get_children():
            if item.get_submenu() and item not in self.dialogs:
                fixed.extend(item.get_submenu().get_children())
        self.items = dict(enumerate(fixed))
        self.ids = {item: index for index, item in self.items.items()}
        self.next_id = len(fixed)
        self.revision = 0
        self.monitors = None
        self.lock_id = self.ids[self.lock]
        self.properties = {}
        self.refresh_monitors()
        self.menu.show_all()
        self.icon = None
        if self.x11:
            self.icon = Gtk.StatusIcon()
            self.icon.set_title(TITLE)
            # Pointer presses are consumed below. Keep keyboard activation.
            self.icon.connect("activate", lambda _: self.show())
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
        if event.button != 1:
            return False
        # GTK delivers two ordinary presses before the native double press.
        self._cancel_click()
        if event.type == Gdk.EventType.DOUBLE_BUTTON_PRESS:
            self.dashboard()
        else:
            self._defer_click()
        return True

    def _cancel_click(self):
        if self.click_timer:
            GLib.source_remove(self.click_timer)
            self.click_timer = 0
        self.last_activation = None

    def _defer_click(self):
        delay = Gtk.Settings.get_default().props.gtk_double_click_time
        self.click_timer = GLib.timeout_add(delay, self._single_click)

    def _single_click(self):
        self.click_timer = 0
        self.last_activation = None
        if self.app.data and not self.app.closing:
            self.app.change_mode(not self.app.data["Weekly"])
        return GLib.SOURCE_REMOVE

    def _add_toggle(self, source, label):
        item = Gtk.CheckMenuItem.new_with_label(label)
        item.connect("toggled", self._toggle, source)
        self.menu.append(item)
        self.controls[source] = item

    def _settings_menu(self):
        gear = self.settings
        for source in gear.options:
            label = source.get_label().lstrip("_")
            if source == gear.forecast:
                item = menu_item(self.menu, label)
                group = None
                for choice in gear.intervals.values():
                    radio = Gtk.RadioMenuItem.new_with_label_from_widget(group, choice.get_label().lstrip("_"))
                    radio.connect_after("activate", self._choose_interval, choice)
                    item.get_submenu().append(radio)
                    group = radio
                    self.controls[choice] = radio
            elif source == gear.allowance:
                self.allowance = AllowanceMenu(self.app)
                item = Gtk.MenuItem.new_with_label(label)
                item.set_submenu(self.allowance)
                self.menu.append(item)
            else:
                self._add_toggle(source, label)
                continue
            self.controls[source] = item
        self.lock = self.controls[gear.lock]
        self.opacity = Gtk.MenuItem()
        self.opacity.set_submenu(ScaleMenu(gear.opacity))
        self.opacity.get_submenu().connect("hide", gear.opacity.flush)
        self.menu.append(self.opacity)
        self.weekly_range = Gtk.MenuItem()
        self.weekly_range.set_submenu(ScaleMenu(gear.weekly_range, gear.weekly_range.make_entry()))
        self.menu.append(self.weekly_range)
        # Shell-rendered D-Bus menus cannot host GTK editors. Keep the
        # existing dialog actions for those clients.
        self.dialogs = {self.controls[gear.allowance]: gear.open, self.opacity: gear.opacity.open_dialog,
                        self.weekly_range: gear.open_range}
        gear.opacity.scale.connect("value-changed", lambda _: self.update_settings())
        gear.weekly_range.adjustment.connect("value-changed", lambda _: self.update_settings())

    def _toggle(self, item, source):
        if not self.syncing and item.get_sensitive():
            source.set_active(item.get_active())

    def _choose_interval(self, item, source):
        if not self.syncing and item.get_active():
            source.activate()

    def update_settings(self):
        self.syncing = True
        try:
            ready = self.app.data is not None
            enabled = ready and self.x11 and bool(self.monitors)
            self.snap.set_sensitive(enabled)
            self.settings.position.set_sensitive(enabled)
            for menu in self.position_menus:
                for child in menu.get_children():
                    if not isinstance(child, Gtk.SeparatorMenuItem):
                        child.set_sensitive(enabled)
            for source, item in self.controls.items():
                enabled = ready and source.get_sensitive()
                if isinstance(item, Gtk.RadioMenuItem):
                    enabled = enabled and self.settings.forecast.get_sensitive()
                item.set_sensitive(enabled)
                if isinstance(item, Gtk.CheckMenuItem):
                    item.set_active(source.get_active())
                    item.set_inconsistent(source.get_inconsistent())
            startup = self.settings.startup
            suffix = " (Unavailable)" if startup.get_inconsistent() else ""
            self.controls[startup].set_label("Start at sign-in" + suffix)
            scale = self.settings.opacity.scale
            self.opacity.set_sensitive(ready and scale.get_sensitive())
            self.opacity.set_label(f"Mini and Compact opacity ({scale.get_value():.0f}%)…")
            control = self.settings.weekly_range
            self.weekly_range.set_sensitive(ready and control.get_sensitive())
            self.weekly_range.set_label(f"{control.title} ({control.adjustment.get_value():.0f})…")
        finally:
            self.syncing = False
        self._publish_properties()

    def _prepare(self, point=None):
        self.refresh_monitors()
        # A newly opened Compact starts on the tray monitor.
        if self.x11:
            display = self.menu.get_display()
            if point is None:
                point = display.get_default_seat().get_pointer().get_position()[1:]
            self.area = display.get_monitor_at_point(*point).get_workarea()
        self.app.startup()

    def _keep_open(self, menu, item):
        # Activate settings directly, before GTK dismisses the whole chain.
        # Other root commands, submenu navigation and dismissal stay native.
        return (item in menu.get_children() and item.is_sensitive() and not item.get_submenu()
                and (menu != self.menu or item in self.controls.values()))

    def _setting_release(self, menu, event):
        item = Gtk.get_event_widget(event)
        if event.button != 1 or not self._keep_open(menu, item):
            return False
        item.activate()
        return True

    def _setting_key(self, menu, force_hide):
        item = menu.get_selected_item()
        if self._keep_open(menu, item):
            menu.stop_emission_by_name("activate-current")
            item.activate()

    def refresh_monitors(self):
        display = self.menu.get_display()
        monitors = []
        for number in range(1, display.get_n_monitors() + 1):
            monitor = display.get_monitor(number - 1)
            name = (monitor.get_model() or "").strip()
            label = f"Monitor {number}" + (f" — {name}" if name else "")
            monitors.append((monitor, label))
        if monitors == self.monitors:
            return
        self.area = None
        self.monitors = monitors
        # Never reuse IDs from a disconnected display. A panel can deliver a
        # delayed click even after the new layout has been announced.
        for menu in self.position_menus:
            for child in menu.get_children()[5:]:
                if menu == self.snap.get_submenu():
                    index = self.ids.pop(child)
                    del self.items[index], self.properties[index]
                child.destroy()
            for monitor, label in monitors:
                item = menu_item(menu, label, lambda target=monitor: self._center(target))
                if menu == self.snap.get_submenu():
                    self.items[self.next_id] = item
                    self.ids[item] = self.next_id
                    self.next_id += 1
                item.show()
        self.revision += 1
        self.update_settings()
        if self.registered:
            self.bus.emit_signal(None, "/Menu", _MENU.name, "LayoutUpdated",
                                 V("(ui)", (self.revision, self.ids[self.snap])))

    def _center(self, monitor):
        if self.snap.get_sensitive() and any(target == monitor for target, _ in self.monitors):
            self.app.snap_compact(monitor.get_workarea())

    def _snap(self, menu, corner):
        if not self.snap.get_sensitive():
            return
        display = self.menu.get_display()
        card = self.app.widget
        if card.get_visible():
            area = display.get_monitor_at_window(card.get_window()).get_workarea()
        elif menu == self.settings.position.get_popup():
            area = display.get_monitor_at_window(self.app.full.get_window()).get_workarea()
        else:
            area = self.area or (display.get_primary_monitor() or display.get_monitor(0)).get_workarea()
        self.app.snap_compact(area, corner)

    def _popup(self, point=None):
        if not self.x11:
            # A StatusNotifier ContextMenu call supplies no Wayland input
            # serial or parent surface for a pointer popup. Anchor Settings
            # to our own window instead. Panel-rendered menus use /Menu.
            self.dashboard()
            if self.settings.get_mapped():
                self.settings.set_active(True)
            return
        if point is None:
            self._prepare()
            self.menu.popup_at_pointer(None)
            return
        # StatusNotifier ContextMenu supplies X11 screen pixels without a
        # GTK trigger event. Anchor the popup at the same logical point.
        root = Gdk.get_default_root_window()
        scale = root.get_scale_factor()
        rect = Gdk.Rectangle()
        rect.x, rect.y = (n // scale for n in point)
        rect.width = rect.height = 1
        self._prepare((rect.x, rect.y))
        self.menu.popup_at_rect(root, rect, Gdk.Gravity.SOUTH_EAST, Gdk.Gravity.NORTH_WEST, None)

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
        self._cancel_click()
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
                self._cancel_click()
                return self.dashboard
        if self.click_timer:
            # The previous click cannot be part of this pair.
            self._cancel_click()
            self._single_click()
        self.last_activation = sender, x, y, now
        self._defer_click()

    def _publish_properties(self):
        # Export the GTK menu itself so panel-rendered menus use the same
        # labels, enabled states, radio groups and activation callbacks.
        changes = []
        for index, item in self.items.items():
            if index == 0:
                props = {"children-display": V("s", "submenu")}
            elif isinstance(item, Gtk.SeparatorMenuItem):
                props = {"type": V("s", "separator")}
            else:
                props = {"label": V("s", item.get_label()), "enabled": V("b", item.get_sensitive())}
                if item.get_submenu() and item not in self.dialogs:
                    props["children-display"] = V("s", "submenu")
                if isinstance(item, Gtk.CheckMenuItem):
                    props["toggle-type"] = V("s", "radio" if isinstance(item, Gtk.RadioMenuItem) else "checkmark")
                    props["toggle-state"] = V("i", -1 if item.get_inconsistent() else int(item.get_active()))
            old = self.properties.get(index, {})
            if props != old:
                changes.append((index, {key: value for key, value in props.items() if old.get(key) != value}))
                self.properties[index] = props
        if self.registered and changes:
            self.bus.emit_signal(None, "/Menu", _MENU.name, "ItemsPropertiesUpdated",
                                 V("(a(ia{sv})a(ias))", (changes, [])))

    def _layout(self, index, depth):
        item = self.items[index]
        menu = item if index == 0 else None if item in self.dialogs else item.get_submenu()
        children = []
        if menu and depth:
            children = [V("(ia{sv}av)", self._layout(self.ids[child], depth - 1))
                        for child in menu.get_children()]
        return index, self.properties[index], children

    def _event(self, index, event, data, timestamp):
        if index == 0:
            if event == "opened":
                if not self.prepared:
                    self._prepare()
                self.prepared = False
            elif event == "closed":
                self.prepared = False
        elif event == "clicked":
            item = self.items[index]
            parent = item.get_parent().get_attach_widget()
            if item.get_sensitive() and (not parent or parent.get_sensitive()):
                if item in self.dialogs:
                    self.dialogs[item]()
                elif not item.get_submenu():
                    item.activate()

    def _method(self, bus, sender, path, interface, method, params, reply):
        action = result = None
        if path == PATH and method == "Activate":
            action = self._primary_action(sender, params)
        elif path == PATH:
            self.last_activation = None
            if method == "ContextMenu":
                action = lambda: self._popup(params.unpack())
        elif method in ("Event", "EventGroup"):
            self.last_activation = None
            events = [params.unpack()] if method == "Event" else params.unpack()[0]
            for event in events:
                if event[0] in self.properties:
                    self._event(*event)
            if method == "EventGroup":
                result = V("(ai)", ([e[0] for e in events if e[0] not in self.properties],))
        elif method in ("AboutToShow", "AboutToShowGroup"):
            ids = params.unpack() if method == "AboutToShow" else params.unpack()[0]
            revision = self.revision
            if 0 in ids:
                self._prepare()
                self.prepared = True
            elif self.ids[self.snap] in ids:
                self.refresh_monitors()
            updated = [i for i in ids if i in (0, self.ids[self.snap]) and revision != self.revision]
            result = (V("(b)", (bool(updated),)) if method == "AboutToShow" else
                      V("(aiai)", (updated, [i for i in ids if i not in self.properties])))
        elif method == "GetLayout":
            index, depth, _ = params.unpack()
            if index not in self.properties:
                reply.return_dbus_error(_MENU.name + ".InvalidMenuitem", "Unknown menu item")
                return
            result = V("(u(ia{sv}av))", (self.revision, self._layout(index, depth)))
        elif method == "GetGroupProperties":
            ids, _ = params.unpack()
            items = [(i, self.properties[i]) for i in ids or self.properties if i in self.properties]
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
