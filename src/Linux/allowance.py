# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""Dashboard settings and local time editors."""
from datetime import date, datetime, timedelta
import math
import re
import cairo
from gi.repository import Gtk, Gdk, GLib
from appearance import CompactOpacity, WeeklyRingRange, style_icon_button, tab_between


def draw_gear(widget, ctx):
    ink = widget.get_style_context().get_color(widget.get_state_flags())
    Gdk.cairo_set_source_rgba(ctx, ink)
    ctx.translate(widget.get_allocated_width() / 2, widget.get_allocated_height() / 2)
    ctx.set_line_width(1.6)
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    for tooth in range(8):
        for offset, radius in ((-.28, 6.4), (-.16, 8.5), (.16, 8.5), (.28, 6.4)):
            angle = (tooth + offset) * math.tau / 8
            ctx.line_to(radius * math.cos(angle), radius * math.sin(angle))
    ctx.close_path()
    ctx.new_sub_path()
    ctx.arc(0, 0, 2.8, 0, math.tau)
    ctx.stroke()


HOURS = tuple(str(n) for n in range(1, 13))
MINUTES = tuple(f"{n:02d}" for n in range(60))
PERIODS = ("AM", "PM")
PART_NAMES = ("Hour", "Minute", "AM or PM")
TIME_HINT = "Pick a time or type 9am, 245pm or 14:45."


def time_parts(minutes):
    hour, minute = divmod(minutes, 60)
    return HOURS[(hour - 1) % 12], MINUTES[minute], PERIODS[hour // 12]


def format_time(minutes):
    hour, minute, period = time_parts(minutes)
    return f"{hour}:{minute} {period}"


def initial_time(minutes):
    if minutes is None:
        now = datetime.now()
        minutes = now.hour * 60 + now.minute
    return format_time(minutes)


def parse_time(text):
    """Match ResetInput's clock grammar without accepting dates."""
    if len(text) > 100:
        return None
    match = re.fullmatch(r"([0-9]{1,2})(?::?([0-9]{2}))? *(am|pm)?", text.strip().lower())
    if not match:
        return None
    hour, minute = int(match[1]), int(match[2] or 0)
    if match[3]:
        if not 1 <= hour <= 12:
            return None
        hour = hour % 12 + (12 if match[3] == "pm" else 0)
    return hour * 60 + minute if hour < 24 and minute < 60 else None


def normalize_time(entry, *_):
    minutes = parse_time(entry.get_text())
    if minutes is not None and entry.get_text() != format_time(minutes):
        entry.set_text(format_time(minutes))
    return False


def clock_row(entry, pick):
    def dropdown(name, choices, part):
        combo = Gtk.ComboBoxText()
        combo.get_accessible().set_name(name)
        combo.set_tooltip_text(name)
        for choice in choices:
            combo.append_text(choice)
        combo.connect("changed", lambda widget: pick(part, widget.get_active_text()))
        return combo

    row = Gtk.Box(spacing=4)
    hour = dropdown("Hour (12-hour clock)", HOURS, 1)
    minute = dropdown("Minute", MINUTES, 2)
    period = dropdown("AM or PM", PERIODS, 3)
    for widget in (entry, hour, Gtk.Label(label=":"), minute, period):
        row.add(widget)
    return row, hour, minute, period


def draft(editor):
    return editor.custom.get_active(), editor.entry.get_text()


class WeeklyReset(Gtk.EventBox):
    """Keep the existing GTK caption as the context menu target."""
    def __init__(self, app, caption):
        super().__init__(visible_window=False, can_focus=True, halign=Gtk.Align.START)
        self.add(caption)
        self.get_accessible().set_name(caption.get_text())
        self.app = app
        self.picker = None
        self.saving = False
        self.serial = 0
        self.menu = Gtk.Menu()
        self.menu.attach_to_widget(self, None)
        action = Gtk.MenuItem.new_with_label("Set One-Time Reset")
        action.connect("activate", self.open)
        self.menu.append(action)
        self.menu.show_all()
        self.connect("button-press-event", self.press)
        self.connect("popup-menu", self.popup)
        self.connect_after("draw", self.draw_focus)

    def draw_focus(self, widget, ctx):
        if self.has_visible_focus():
            Gtk.render_focus(self.get_style_context(), ctx, 0, 0,
                             self.get_allocated_width(), self.get_allocated_height())

    def press(self, widget, event):
        if event.button != 3:
            return False
        self.menu.popup_at_pointer(event)
        return True

    def popup(self, widget):
        self.menu.popup_at_widget(self, Gdk.Gravity.SOUTH_WEST, Gdk.Gravity.NORTH_WEST, None)
        self.menu.select_first(True)
        return True

    def open(self, item):
        if self.picker:
            self.picker.present()
            return
        data = self.app.data
        dialog = Gtk.Dialog(title=item.get_label(), application=self.app, transient_for=self.get_toplevel(),
                            modal=True, resizable=False, destroy_with_parent=True)
        self.app.style.dim_parent(dialog)
        self.picker = dialog
        dialog.get_style_context().add_class("reset-dialog")
        dialog.set_position(Gtk.WindowPosition.CENTER_ON_PARENT)
        if data["OneTimeReset"]:
            dialog.add_button("C_lear", Gtk.ResponseType.REJECT)
        dialog.add_button("_Cancel", Gtk.ResponseType.CANCEL)
        dialog.add_button("_Save", Gtk.ResponseType.OK)
        dialog.set_default_response(Gtk.ResponseType.OK)
        dialog.connect("response", self.respond)
        dialog.connect("destroy", self.closed)
        dialog.connect("delete-event", lambda *_: self.saving)
        box = dialog.get_content_area()
        box.set_border_width(12)
        box.set_spacing(6)
        hint = "Pick a day or type a later date. Both fields accept shortcuts like tomorrow, 4pm or 915am."
        box.add(Gtk.Label(label=hint, xalign=0, wrap=True, max_width_chars=36))
        date, clock = data["ResetDefault"].split()
        self.parts = [date, *self.clock_parts(clock)]
        self.versions = [0] * len(self.parts)
        self.drafts = {}
        self.pending = set()
        self.syncing = False
        self.date = Gtk.Grid(column_homogeneous=True, row_spacing=4, column_spacing=4)
        self.date.get_accessible().set_name("Reset date")
        self.days = []
        self.today = None
        for offset in range(8):
            button = Gtk.ToggleButton()
            button.get_style_context().add_class("reset-day")
            button.connect("clicked", self.pick_date)
            self.date.attach(button, offset % 4, offset // 4, 1, 1)
            self.days.append(button)
        self.day = Gtk.Entry(activates_default=True)
        self.clock = Gtk.Entry(activates_default=True, width_chars=10, hexpand=True)
        self.notice = Gtk.Label(xalign=0, wrap=True, max_width_chars=36, no_show_all=True)
        for name, field in (("Reset _date", self.day), ("Local _time", self.clock)):
            caption = Gtk.Label.new_with_mnemonic(name)
            caption.set_xalign(0)
            caption.set_mnemonic_widget(field)
            field.get_accessible().set_name(caption.get_text())
            field.get_accessible().set_description(hint)
            field.connect("changed", self.edited)
            field.connect("focus-out-event", self.parse)
            box.add(caption)
            if field == self.day:
                box.add(field)
                box.add(self.date)
        row, self.hour, self.minute, self.period = clock_row(self.clock, self.pick)
        box.add(row)
        box.add(self.notice)
        self.sync()
        self.day_timer = GLib.timeout_add_seconds(1, self.check_day)
        dialog.show_all()
        self.focus_date()

    def closed(self, dialog):
        GLib.source_remove(self.day_timer)
        self.picker = None

    def focus_date(self):
        next((button for button in self.days if button.get_active()), self.day).grab_focus()

    def check_day(self):
        # Also handles suspend, a change of local time zone and DST.
        if self.today != date.today():
            self.sync()
        return GLib.SOURCE_CONTINUE

    @staticmethod
    def clock_parts(clock):
        # Track AM/PM separately so a click can override just that part
        # while the engine is still parsing a typed hour and minute.
        hour, minute = clock.split(":")
        return time_parts(int(hour) * 60 + int(minute))

    def sync(self):
        self.syncing = True
        try:
            selected, hour, minute, period = self.parts
            today = date.today()
            for offset, button in enumerate(self.days):
                if today != self.today:
                    day = today + timedelta(days=offset)
                    button.iso_date = day.isoformat()
                    weekday = day.strftime("%a") if offset else "Today"
                    button.set_label(f"{weekday}\n{day:%b} {day.day}")
                    button.get_child().set_justify(Gtk.Justification.CENTER)
                    name = ("Today, " if not offset else "") + day.strftime("%A, %B %d, %Y")
                    button.get_accessible().set_name(name)
                    button.set_tooltip_text(name)
                button.set_active(button.iso_date == selected)
            self.today = today
            self.hour.set_active(int(hour) - 1)
            self.minute.set_active(int(minute))
            self.period.set_active(1 if period == "PM" else 0)
            for entry, text in ((self.day, selected), (self.clock, f"{hour}:{minute} {period}")):
                if entry not in self.drafts and entry.get_text() != text:
                    entry.set_text(text)
        finally:
            self.syncing = False

    def pick_date(self, button):
        if not self.syncing and self.today != date.today():
            self.sync()  # Ignore a stale click immediately after waking.
            return
        self.pick(0, button.iso_date)

    def pick(self, part, value):
        if self.syncing or value is None:
            return
        self.notice.hide()
        self.serial += 1
        self.versions[part] = self.serial
        self.parts[part] = value
        # A deliberate selection replaces an invalid draft for the same
        # control. Let valid pending input still supply untouched components.
        self.parse(self.day if part == 0 else self.clock)
        self.sync()

    def edited(self, entry):
        if not self.syncing:
            self.notice.hide()
            self.serial += 1
            self.drafts[entry] = self.serial

    def parse(self, entry, event=None):
        token = self.drafts.get(entry)
        if token and token not in self.pending and self.picker:
            self.pending.add(token)
            self.app.command("parse-reset", str(token), entry.get_text(), "date" if entry == self.day else "time")
        return False

    def parsed(self, data):
        token = int(data["Token"])
        if not self.picker or token not in self.pending:
            return
        self.pending.remove(token)
        entry = next((field for field, version in self.drafts.items() if version == token), None)
        if entry is None:
            return  # A later edit replaced this draft.
        replaced = self.versions[0] > token if entry == self.day else max(self.versions[1:]) > token
        if data["Error"] and not replaced:
            self.saving = False
            self.picker.set_sensitive(True)
            self.notice.set_text(data["Error"])
            self.notice.show()
            return
        del self.drafts[entry]
        # A click or another field may have changed just one part while the
        # engine was parsing. Apply only the parts this edit still owns.
        values = [] if data["Error"] else [data["Date"]]
        if not data["Error"] and data["Time"]:
            values.extend(self.clock_parts(data["Time"]))
        for part, value in enumerate(values):
            if value is not None and token > self.versions[part]:
                self.versions[part] = token
                self.parts[part] = value
        self.sync()
        if self.saving and not self.drafts:
            self.submit()

    def submit(self):
        date, hour, minute, period = self.parts
        hour24 = int(hour) % 12 + (12 if period == "PM" else 0)
        self.app.command("reset", f"{date} {hour24:02d}:{minute}")

    def respond(self, dialog, response):
        if self.saving:
            return
        if response not in (Gtk.ResponseType.OK, Gtk.ResponseType.REJECT):
            dialog.destroy()
            return
        self.saving = True
        dialog.set_sensitive(False)
        if response == Gtk.ResponseType.REJECT:
            self.pending.clear()
            self.app.command("reset", "clear")
        elif self.drafts:
            for entry in self.drafts:
                self.parse(entry)
        else:
            self.submit()

    def saved(self, error):
        self.saving = False
        if not self.picker:
            return
        if error:
            self.picker.set_sensitive(True)
            self.notice.set_text(error)
            self.notice.show()
            self.focus_date()
        else:
            self.picker.destroy()


class AllowanceMenu(Gtk.Menu):
    """Edit a local time without a dialog taking the tray menu's grab."""
    def __init__(self, app):
        super().__init__()
        self.app = app
        self.automatic = Gtk.RadioMenuItem.new_with_label(None, "Automatic")
        self.custom = Gtk.RadioMenuItem.new_with_label_from_widget(self.automatic, "Custom")
        self.choice_handler = self.custom.connect("toggled", self.choose)
        self.field = Gtk.MenuItem()
        self.entry = Gtk.Entry(width_chars=11, xalign=.5, placeholder_text="h:mm AM/PM")
        for widget in (self.entry, self.field):
            widget.get_accessible().set_name("Local time")
            widget.get_accessible().set_description(TIME_HINT)
        self.entry.set_tooltip_text(TIME_HINT)
        self.custom_draft = ""
        self.field.add(self.entry)
        self.field.connect("activate", self.edit)
        self.field.connect("deselect", lambda _: normalize_time(self.entry))
        # GTK menus already own the input grab. Native submenus let us
        # choose a value without opening a competing combo box popup.
        self.parts = []
        for index, (name, values) in enumerate(zip(PART_NAMES, (HOURS, MINUTES, PERIODS))):
            item = Gtk.MenuItem.new_with_label(name)
            menu = Gtk.Menu()
            item.set_submenu(menu)
            for value in values:
                choice = Gtk.MenuItem.new_with_label(value)
                choice.connect("activate", self.pick, index)
                menu.append(choice)
            self.parts.append(item)
        self.notice = Gtk.MenuItem.new_with_label("")
        self.notice.set_sensitive(False)
        self.notice.set_no_show_all(True)
        self.entry.connect("changed", self.changed)
        self.save = Gtk.MenuItem.new_with_label("Save")
        self.save.connect("activate", self.submit)
        self.cancel = Gtk.MenuItem.new_with_label("Cancel")
        self.cancel.connect("activate", self.reset)
        for item in (self.automatic, self.custom, self.field, *self.parts, self.notice, self.save, self.cancel):
            self.append(item)
        self.connect("map", self.reset)
        self.connect("key-press-event", self.key)

    def changed(self, entry):
        self.notice.hide()
        minutes = parse_time(entry.get_text())
        if minutes is not None:
            self.selection = list(time_parts(minutes))
            for item, name, value in zip(self.parts, PART_NAMES, self.selection):
                item.set_label(f"{name} ({value})")
        elif not self.custom.get_active():
            for item, name in zip(self.parts, PART_NAMES):
                item.set_label(name)

    def pick(self, choice, index):
        self.selection[index] = choice.get_label()
        hour, minute, period = self.selection
        self.entry.set_text(f"{hour}:{minute} {period}")
        choice.get_parent().popdown()

    def enable_time(self):
        for widget in (self.entry, *self.parts):
            widget.set_sensitive(self.custom.get_active())

    def reset(self, *_):
        self.reset_from_data(self.app.data)

    def reset_from_data(self, data):
        if not data:
            return
        value = data["AllowanceTime"]
        initial = data["ResetMinute"] if value is None else value
        with self.custom.handler_block(self.choice_handler):
            (self.automatic if value is None else self.custom).set_active(True)
        self.custom_draft = initial_time(initial)
        self.entry.set_text(self.custom_draft if initial is not None else "")
        self.enable_time()
        self.notice.hide()

    def choose(self, *_):
        self.notice.hide()
        self.enable_time()
        if self.custom.get_active():
            self.entry.set_text(self.custom_draft)
            if self.get_mapped():
                self.edit()
        else:
            self.custom_draft = self.entry.get_text()
            reset = self.app.data["ResetMinute"]
            self.entry.set_text("" if reset is None else format_time(reset))

    def edit(self, *_):
        self.custom.set_active(True)
        self.select_item(self.field)
        self.entry.grab_focus()
        self.entry.select_region(0, -1)

    def key(self, menu, event):
        if self.get_selected_item() != self.field or not self.custom.get_active():
            return False
        if event.keyval in (Gdk.KEY_Up, Gdk.KEY_Down, Gdk.KEY_Escape):
            return False
        if event.keyval == Gdk.KEY_Tab:
            self.select_item(self.parts[0])
            return True
        if event.keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter):
            self.submit()
            return True
        # The menu has the keyboard grab. Give editing keys to the entry.
        return Gtk.Entry.do_key_press_event(self.entry, event)

    def submit(self, *_):
        if not self.save.get_sensitive():
            return
        value = "automatic"
        if self.custom.get_active():
            minutes = parse_time(self.entry.get_text())
            if minutes is None:
                self.edit()
                self.notice.set_label("Try 9am, 245pm or 14:45.")
                self.notice.show()
                return
            normalize_time(self.entry)
            value = str(minutes)
        self.save.set_sensitive(False)
        submitted = draft(self)
        self.app.save_allowance(value, lambda data: self.saved(submitted, data))

    def saved(self, submitted, data):
        self.save.set_sensitive(True)
        if submitted != draft(self):
            return
        if data["TimeWarning"]:
            self.notice.set_label(data["TimeWarning"])
            self.notice.show()
        else:
            self.reset_from_data(data)


class SettingsButton(Gtk.MenuButton):
    def __init__(self, owner, app):
        super().__init__()
        style_icon_button(self, "Settings")
        self.owner = owner
        self.app = app
        self.picker = None
        icon = Gtk.DrawingArea(width_request=19, height_request=19)
        icon.connect("draw", draw_gear)
        self.add(icon)
        # A popover lets the scale own pointer drags and keyboard focus.
        menu = Gtk.Popover()
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=4, margin=8)
        menu.add(box)
        menu.get_accessible().set_name("Settings")
        self.allowance = Gtk.Button.new_with_mnemonic("_Daily allowance time…")
        self.allowance.connect("clicked", lambda _: self.open())
        self.startup = Gtk.CheckButton.new_with_mnemonic("_Start at sign-in")
        self.startup.connect("toggled", self.toggle_setting)
        self.topmost = Gtk.CheckButton.new_with_mnemonic("_Always on top")
        hint = "Keep the dashboard, Mini and Compact above other windows if your desktop supports it."
        self.topmost.set_tooltip_text(hint)
        self.topmost.get_accessible().set_description(hint)
        self.topmost.connect("toggled", self.toggle_setting)
        self.lock = Gtk.CheckButton.new_with_mnemonic("_Lock Mini and Compact")
        hint = ("Let clicks pass through Mini and Compact. To unlock it, use the tray menu "
                "or launch Pacer again to open Settings on the dashboard.")
        self.lock.set_tooltip_text(hint)
        self.lock.get_accessible().set_description(hint)
        self.lock.connect("toggled", self.toggle_setting)
        self.forecast = Gtk.MenuButton(use_underline=True, label="_Forecast refresh")
        self.forecast.set_image(Gtk.Image.new_from_icon_name("pan-down-symbolic", Gtk.IconSize.MENU))
        self.forecast.set_image_position(Gtk.PositionType.RIGHT)
        self.forecast.set_always_show_image(True)
        hint = "Update the forecast from the latest reading without checking Codex more often."
        self.forecast.set_tooltip_text(hint)
        self.forecast.get_accessible().set_description(hint)
        submenu = Gtk.Menu()
        submenu.get_accessible().set_name("Forecast refresh")
        self.forecast.set_popup(submenu)
        self.intervals = {}
        group = None
        for seconds in (5, 15, 30, 60):
            label = f"_{seconds} seconds"
            choice = (Gtk.RadioMenuItem.new_with_mnemonic(None, label) if group is None else
                      Gtk.RadioMenuItem.new_with_mnemonic_from_widget(group, label))
            group = choice
            choice.get_accessible().set_name(label[1:])
            # Allow reselecting the current value to repair a failed or invalid save.
            choice.connect_after("activate", self.select_interval, seconds)
            self.intervals[seconds] = choice
            submenu.append(choice)
            choice.show()
        self.position = Gtk.MenuButton(label="Mini/Compact Position")
        self.position.set_image(Gtk.Image.new_from_icon_name("pan-down-symbolic", Gtk.IconSize.MENU))
        self.position.set_image_position(Gtk.PositionType.RIGHT)
        self.position.set_always_show_image(True)
        self.position.set_popup(Gtk.Menu())
        box.add(self.position)
        self.options = (self.topmost, self.allowance, self.forecast, self.lock, self.startup)
        for item in self.options:
            box.add(item)
        self.opacity = CompactOpacity(app.widget)
        box.add(Gtk.Separator())
        box.add(self.opacity)
        adjustment = Gtk.Adjustment(value=10, lower=1, upper=100, step_increment=1, page_increment=5)
        self.weekly_range = WeeklyRingRange(adjustment)
        self.range_dialog = None
        adjustment.connect("value-changed", self.change_range)
        box.add(self.weekly_range)
        box.show_all()
        menu.connect("show", lambda _: app.startup())
        menu.connect("focus", tab_between, owner, self.startup, self.opacity.scale)
        menu.connect("focus", tab_between, owner, self.opacity.scale, self.weekly_range.scale)
        menu.connect("focus", tab_between, owner, self.weekly_range.scale, self.weekly_range.entry)
        menu.connect("closed", self.opacity.flush)
        self.set_popover(menu)

    def change_range(self, adjustment):
        if not self.app.updating:
            self.app.command("weekly-range", str(round(adjustment.get_value())))

    def open_range(self):
        if self.range_dialog:
            self.range_dialog.present()
            return
        dialog = self.range_dialog = Gtk.Dialog(title=self.weekly_range.title, application=self.app,
                                               transient_for=self.owner if self.owner.get_mapped() else None,
                                               resizable=False)
        dialog.add_button("_Done", Gtk.ResponseType.CLOSE)
        dialog.connect("response", lambda widget, _: widget.destroy())
        dialog.connect("destroy", lambda _: setattr(self, "range_dialog", None))
        controls = WeeklyRingRange(self.weekly_range.adjustment)
        controls.set_size_request(290, -1)
        dialog.get_content_area().add(controls)
        dialog.show_all()
        controls.scale.grab_focus()

    def toggle_setting(self, item):
        if self.app.updating:
            return
        self.get_popover().hide()
        if item == self.startup:
            self.app.startup(item.get_active())
        elif item == self.lock:
            self.app.set_locked(item.get_active())
        else:
            self.app.command("topmost" if item.get_active() else "normal")

    def select_interval(self, item, seconds):
        if item.get_active() and not self.app.updating:
            self.get_popover().hide()
            self.app.command("interval", str(seconds))

    @staticmethod
    def update_toggle(item, name, enabled):
        state = "Unavailable" if enabled is None else "On" if enabled else "Off"
        label = f"{name} ({state})"
        if item.get_label() != "_" + label:
            item.set_label("_" + label)
            item.get_accessible().set_name(label)
        item.set_active(enabled is True)

    def update_startup(self, enabled, warning):
        self.update_toggle(self.startup, "Start at sign-in", enabled)
        self.startup.get_accessible().set_description(warning)
        self.startup.set_tooltip_text(warning or None)
        self.startup.set_sensitive(enabled is not None)
        self.startup.set_inconsistent(enabled is None)

    def update(self, data):
        # Earlier engine replies must not pull a moving slider back.
        if "weekly-range" not in self.app.pending:
            self.weekly_range.adjustment.set_value(data["WeeklyRingRange"])
        self.update_toggle(self.topmost, "Always on top", data["AlwaysOnTop"])
        self.update_toggle(self.lock, "Lock Mini and Compact", data["Locked"])
        seconds = data["ForecastSeconds"]
        label = f"Forecast refresh ({seconds} seconds)"
        if self.forecast.get_label() != "_" + label:
            self.forecast.set_label("_" + label)
            self.forecast.get_accessible().set_name(label)
        self.intervals[seconds].set_active(True)
        value = data["AllowanceTime"]
        current = "Automatic" if value is None else format_time(value)
        self.allowance.get_accessible().set_description(current)
        self.allowance.set_tooltip_text(current)

    def open(self):
        self.get_popover().hide()
        if self.picker:
            self.picker.present()
            return
        dialog = Gtk.Dialog(title="Daily allowance time", application=self.app,
                            transient_for=self.owner if self.owner.get_mapped() else None,
                            modal=True, destroy_with_parent=True)
        self.app.style.dim_parent(dialog)
        self.picker = dialog
        dialog.get_style_context().add_class("reset-dialog")
        dialog.set_position(Gtk.WindowPosition.CENTER_ON_PARENT)
        dialog.add_button("_Cancel", Gtk.ResponseType.CANCEL)
        dialog.add_button("_Save", Gtk.ResponseType.OK)
        dialog.set_default_response(Gtk.ResponseType.OK)
        dialog.connect("response", self.respond)
        dialog.connect("destroy", self.closed)
        box = dialog.get_content_area()
        box.set_border_width(16)
        box.set_spacing(12)
        self.automatic = Gtk.RadioButton.new_with_mnemonic(None, "_Automatic")
        self.custom = Gtk.RadioButton.new_with_mnemonic_from_widget(self.automatic, "_Custom")
        options = Gtk.Box(spacing=8, homogeneous=True)
        options.add(self.automatic)
        options.add(self.custom)
        box.add(options)
        self.hint = Gtk.Label(xalign=0, wrap=True, max_width_chars=36)
        box.add(self.hint)
        caption = Gtk.Label.new_with_mnemonic("_Local time")
        caption.set_xalign(0)
        box.add(caption)
        self.entry = Gtk.Entry(activates_default=True, width_chars=10, hexpand=True)
        caption.set_mnemonic_widget(self.entry)
        self.entry.get_accessible().set_name("Local time")
        self.entry.get_accessible().set_description(TIME_HINT)
        self.syncing = False
        row, self.hour, self.minute, self.period = clock_row(self.entry, self.pick)
        box.add(row)
        box.add(Gtk.Label(label=TIME_HINT, xalign=0, wrap=True, max_width_chars=36))
        self.notice = Gtk.Label(xalign=0, wrap=True, max_width_chars=36, no_show_all=True)
        box.add(self.notice)
        self.entry.connect("changed", self.changed)
        self.entry.connect("focus-out-event", normalize_time)
        value = self.app.data["AllowanceTime"]
        initial = value if value is not None else self.app.data["ResetMinute"]
        self.draft = initial_time(initial)
        self.entry.set_text(self.draft)
        selected = self.automatic if value is None else self.custom
        selected.set_active(True)
        self.custom.connect("toggled", self.choose)
        dialog.show_all()
        self.choose(self.custom)

    def changed(self, entry):
        self.notice.hide()
        minutes = parse_time(entry.get_text())
        if minutes is None and self.custom.get_active():
            return  # Leave a partial edit intact while typing.
        self.syncing = True
        try:
            self.hour.set_active((minutes // 60 - 1) % 12 if minutes is not None else -1)
            self.minute.set_active(minutes % 60 if minutes is not None else -1)
            self.period.set_active(minutes // 720 if minutes is not None else -1)
        finally:
            self.syncing = False

    def pick(self, part, value):
        if self.syncing or value is None:
            return
        hour, minute, period = (combo.get_active_text() for combo in (self.hour, self.minute, self.period))
        if hour and minute and period:
            self.entry.set_text(f"{hour}:{minute} {period}")

    def choose(self, custom):
        self.notice.hide()
        for widget in (self.entry, self.hour, self.minute, self.period):
            widget.set_sensitive(custom.get_active())
        if custom.get_active():
            self.entry.set_text(self.draft)
            self.hint.set_text("Use this local time every day. The weekly reset still takes priority if it comes first.")
            self.focus_entry()
        else:
            self.draft = self.entry.get_text()
            reset = self.app.data["ResetMinute"]
            self.entry.set_text("" if reset is None else format_time(reset))
            self.hint.set_text("Use the weekly reset time once Codex reports it." if reset is None else
                               f"Use the weekly reset time each day ({format_time(reset)} local time).")
            self.automatic.grab_focus()

    def focus_entry(self):
        self.entry.grab_focus()
        self.entry.select_region(0, -1)

    def respond(self, dialog, response):
        if response != Gtk.ResponseType.OK:
            dialog.destroy()
            return
        value = "automatic"
        if self.custom.get_active():
            minutes = parse_time(self.entry.get_text())
            if minutes is None:
                self.notice.set_text("Enter a valid time, such as 9:15am or 21:15.")
                self.notice.show()
                self.focus_entry()
                return
            normalize_time(self.entry)
            value = str(minutes)
        dialog.set_response_sensitive(Gtk.ResponseType.OK, False)
        submitted = draft(self)
        self.app.save_allowance(value, lambda data: self.saved(dialog, submitted, data["TimeWarning"]))

    def saved(self, dialog, submitted, warning):
        if dialog != self.picker:
            return
        dialog.set_response_sensitive(Gtk.ResponseType.OK, True)
        if submitted != draft(self):
            return
        if warning:
            self.notice.set_text(warning)
            self.notice.show()
        else:
            dialog.destroy()

    def closed(self, dialog):
        self.picker = None
        if self.owner.get_visible():
            self.grab_focus()
