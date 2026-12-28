# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""The GTK theme chooser shares the desktop catalog and saved appearance."""
import math
import cairo
from gi.repository import Gdk, GLib, Gtk, Pango
from placement import OpacityPreference, directory


def tab_between(container, direction, owner, first, second):
    # GTK's geometry-based order can skip controls in a nested popover or
    # overlay on Wayland. Leave all other navigation to GTK.
    if not container.get_mapped():
        return False
    current = owner.get_focus()
    if direction == Gtk.DirectionType.TAB_FORWARD and current == first:
        target = second
    elif direction == Gtk.DirectionType.TAB_BACKWARD and current == second:
        target = first
    else:
        return False
    if not target.get_can_focus() or not target.is_sensitive() or not target.get_mapped():
        return False
    target.grab_focus()
    return owner.get_focus() == target


def style_icon_button(button, name):
    button.set_size_request(34, 34)
    button.get_style_context().add_class("appearance-button")
    button.get_accessible().set_name(name)
    button.set_tooltip_text(name)


class IconButton(Gtk.Button):
    def __init__(self, name, callback):
        super().__init__()
        style_icon_button(self, name)
        self.connect("clicked", lambda _: callback())


def draw_palette(widget, ctx):
    ink = widget.get_style_context().get_color(widget.get_state_flags())
    Gdk.cairo_set_source_rgba(ctx, ink)
    ctx.translate(widget.get_allocated_width() / 2, widget.get_allocated_height() / 2)
    ctx.scale(19 / 24, 19 / 24)
    ctx.translate(-12, -12)
    ctx.set_line_width(1.8)
    ctx.move_to(12, 2)
    ctx.curve_to(6, 2, 2, 6, 2, 12)
    ctx.curve_to(2, 18, 7, 22, 12, 22)
    ctx.curve_to(15, 22, 15, 20, 14, 18)
    ctx.curve_to(13, 16, 14, 15, 16, 15)
    ctx.line_to(18, 15)
    ctx.curve_to(21, 15, 22, 13, 22, 11)
    ctx.curve_to(22, 6, 17, 2, 12, 2)
    ctx.stroke()
    for x, y in ((6.5, 12), (9, 7.5), (14, 6.8), (18, 10)):
        ctx.arc(x, y, 1.6, 0, math.tau)
        ctx.fill()


def text(value, style=None):
    item = Gtk.Label(label=value, xalign=0)
    item.set_line_wrap(True)
    item.set_line_wrap_mode(Pango.WrapMode.WORD_CHAR)
    item.set_max_width_chars(40)
    if style:
        item.get_style_context().add_class(style)
    return item


def rounded(ctx, x, y, w, h, r):
    ctx.new_sub_path()
    for i, (cx, cy) in enumerate(((x+w-r, y+r), (x+w-r, y+h-r), (x+r, y+h-r), (x+r, y+r))):
        ctx.arc(cx, cy, r, (i-1) * math.pi/2, i * math.pi/2)
    ctx.close_path()


class ThemeSample(Gtk.DrawingArea):
    def do_get_request_mode(self):
        return Gtk.SizeRequestMode.HEIGHT_FOR_WIDTH

    def do_get_preferred_height_for_width(self, width):
        height = math.ceil(width * 116 / 288) + 24
        return height, height


def draw_preview(widget, ctx, theme):
    """A fictional dashboard. Never depend on the running account or selected theme."""
    roles = theme["Roles"]

    def color(key):
        value = Gdk.RGBA()
        value.parse(roles.get(key, key))
        Gdk.cairo_set_source_rgba(ctx, value)

    def panel(x, y, width, height, r, key):
        rounded(ctx, x, y, width, height, r)
        color(key)
        ctx.fill()

    def caption(value, x, baseline, size, key="primaryText", bold=False):
        color(key)
        ctx.select_font_face("Sans", cairo.FONT_SLANT_NORMAL,
                             cairo.FONT_WEIGHT_BOLD if bold else cairo.FONT_WEIGHT_NORMAL)
        ctx.set_font_size(size)
        ctx.move_to(x, baseline)
        ctx.show_text(value)

    w = widget.get_allocated_width()
    ctx.save()
    ctx.scale(w / 288, w / 288)
    rounded(ctx, .5, .5, 287, 115, 6)
    ctx.clip()
    color("appBackground")
    ctx.paint()
    caption("Today's allowance", 10, 17, 12, bold=True)
    panel(210, 5, 70, 16, 8, "primaryAction")
    caption("5 days left", 218, 16, 9, "onPrimaryAction", True)
    panel(146, 26, 134, 19, 4, "secondaryAction")
    rounded(ctx, 146.5, 26.5, 133, 18, 4)
    color("controlBorder")
    ctx.set_line_width(1)
    ctx.stroke()
    panel(8, 26, 136, 19, 4, "selectedBackground")
    caption("Daily Allowance", 35, 39, 9, "selectedForeground", True)
    caption("Weekly Pace", 179, 39, 9, "onSecondaryAction")
    panel(8, 49, 272, 60, 5, "surface")
    ctx.set_line_width(4)
    ctx.arc(44, 79, 25, 0, math.tau)
    color("decorativeBorder")
    ctx.stroke()
    start = -math.pi / 2
    ctx.arc(44, 79, 25, start, start + .77 * math.tau)
    x, y = ctx.get_current_point()
    color("primaryText")
    ctx.set_line_width(6)
    ctx.stroke_preserve()
    color("graphicAccent")
    ctx.set_line_width(4)
    ctx.stroke()
    ctx.arc(x, y, 5, 0, math.tau)
    color("primaryAction")
    ctx.fill()
    color("onPrimaryAction")
    ctx.set_line_width(1.5)
    ctx.move_to(x-3, y)
    ctx.rel_line_to(6, 0)
    ctx.move_to(x, y-3)
    ctx.rel_line_to(0, 6)
    ctx.stroke()
    caption("10.2", 28, 79, 12, bold=True)
    caption("points left", 26, 89, 7)
    caption("Stop at 52.8%", 86, 69, 13, bold=True)
    caption("Weekly limit remaining", 86, 86, 9, "secondaryText")
    caption("63%", 241, 86, 9, "secondaryText", True)
    panel(85, 92, 183, 8, 4, "primaryText")
    panel(86, 93, 181, 6, 3, "surface")
    panel(86, 93, 181 * .63, 6, 3, "primaryAction")
    ctx.restore()

    height = 116 * w / 288
    color("controlBorder")
    ctx.set_line_width(1)
    rounded(ctx, .5, .5, w-1, height-1, 6)
    ctx.stroke()
    colors = theme["Swatches"]
    step = (w + 3) / len(colors)
    for i, value in enumerate(colors):
        rounded(ctx, i * step + .5, height+9.5, step-4, 13, 3)
        color(value)
        ctx.fill_preserve()
        color("controlBorder")
        ctx.stroke()


class RangeEntry(Gtk.Entry):
    """Apply valid edits immediately but let the user replace the whole number."""
    def __init__(self, adjustment):
        super().__init__(width_chars=4, max_width_chars=4, xalign=.5, input_purpose=Gtk.InputPurpose.DIGITS)
        self.adjustment = adjustment
        self.sync()
        handler = adjustment.connect("value-changed", self.sync)
        self.connect("destroy", lambda _: adjustment.disconnect(handler))
        self.connect("changed", self.edited)
        for signal in ("activate", "focus-out-event", "unmap"):
            self.connect(signal, self.sync)

    def edited(self, entry):
        text = self.get_text()
        if len(text) <= 3 and text.isascii() and text.isdecimal() and 1 <= int(text) <= 100:
            self.adjustment.set_value(int(text))

    def sync(self, *_):
        text = str(round(self.adjustment.get_value()))
        if self.get_text() != text:
            self.set_text(text)


class WeeklyRingRange(Gtk.Box):
    title = "Weekly Ring Range"
    hint = "Choose 1 to 100 points for a full Weekly Pace ring, ahead or behind. Daily Allowance stays automatic."

    def __init__(self, adjustment):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=4, margin=6)
        self.adjustment = adjustment
        self.scale = self.make_slider()
        self.entry = self.make_entry()
        caption = Gtk.Label.new_with_mnemonic("_Weekly Ring Range")
        caption.set_xalign(0)
        caption.set_mnemonic_widget(self.scale)
        self.add(caption)
        row = Gtk.Box(spacing=6)
        row.add(self.scale)
        row.add(self.entry)
        row.add(Gtk.Label(label="points"))
        self.add(row)

    def describe(self, widget):
        widget.get_accessible().set_name(self.title + " (points)")
        widget.get_accessible().set_description(self.hint)
        widget.set_tooltip_text(self.hint)
        return widget

    def make_entry(self):
        return self.describe(RangeEntry(self.adjustment))

    def make_slider(self):
        scale = Gtk.Scale(orientation=Gtk.Orientation.HORIZONTAL, adjustment=self.adjustment,
                          digits=0, draw_value=False, hexpand=True, width_request=110)
        scale.set_round_digits(0)
        scale.get_style_context().add_class("settings-scale")
        return self.describe(scale)


class ScaleMenu(Gtk.Menu):
    """Keep the GTK menu's grab while adjusting a shared settings scale."""
    def __init__(self, control, entry=None):
        super().__init__()
        self.row = Gtk.MenuItem()
        self.scale = control.make_slider()
        self.row.add(self.scale)
        self.append(self.row)
        self.entry = entry
        if entry:
            self.scale.set_size_request(220, -1)
            self.field = Gtk.MenuItem()
            self.field.add(entry)
            self.field.connect("activate", self.edit)
            self.field.connect("deselect", entry.sync)
            self.append(self.field)
        self.connect("button-press-event", self.pointer)
        self.connect("motion-notify-event", self.pointer)
        self.connect("button-release-event", self.pointer)
        self.connect("key-press-event", self.key)

    def edit(self, *_):
        self.select_item(self.field)
        self.entry.grab_focus()
        self.entry.select_region(0, -1)

    def pointer(self, menu, event):
        if Gtk.get_event_widget(event) not in (self.row, self.scale):
            return False
        if event.type == Gdk.EventType.MOTION_NOTIFY:
            if not event.state & Gdk.ModifierType.BUTTON1_MASK:
                return False
        elif event.button != 1:
            return False
        # Menu items own the input window over their contents. Use the
        # themed trough's actual bounds and GTK logical coordinates.
        self.select_item(self.row)
        rect = self.scale.get_range_rect()
        _, left, _ = self.scale.get_window().get_origin()
        x = event.x_root - left - self.scale.get_allocation().x - rect.x
        fraction = min(1, max(0, x / max(1, rect.width)))
        if self.scale.get_direction() == Gtk.TextDirection.RTL:
            fraction = 1 - fraction
        adjustment = self.scale.get_adjustment()
        lower = adjustment.get_lower()
        self.scale.set_value(round(lower + (adjustment.get_upper() - lower) * fraction))
        return True

    def key(self, menu, event):
        if self.entry and self.get_selected_item() == self.field:
            if event.keyval in (Gdk.KEY_Up, Gdk.KEY_Escape):
                return False
            if event.keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter, Gdk.KEY_ISO_Left_Tab):
                self.select_item(self.row)
                return True
            if event.keyval != Gdk.KEY_Tab:
                return Gtk.Entry.do_key_press_event(self.entry, event)
        elif self.entry and event.keyval in (Gdk.KEY_Tab, Gdk.KEY_Return, Gdk.KEY_KP_Enter):
            self.edit()
            return True
        if event.keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter):
            return True
        if event.keyval == Gdk.KEY_Tab:
            self.popdown()
            return True
        return Gtk.bindings_activate(self.scale, event.keyval, event.state)


class CompactOpacity(Gtk.Box):
    def __init__(self, owner):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=4, margin=6)
        self.owner = owner
        self.preference = OpacityPreference(directory("XDG_CONFIG_HOME", ".config"))
        self.pending = 0
        self.dialog = None
        self.scale = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, 50, 100, 1)
        self.scale.set_draw_value(False)
        self.scale.set_round_digits(0)
        self.scale.get_style_context().add_class("settings-scale")
        self.scale.set_increments(1, 5)
        self.scale.set_value(self.preference.percent)
        self.scale.get_accessible().set_name("Mini and Compact opacity (percent)")
        self.scale.connect("value-changed", self.changed)
        header = Gtk.Box(spacing=12)
        caption = Gtk.Label.new_with_mnemonic("Mini and Compact _opacity")
        caption.set_mnemonic_widget(self.scale)
        header.add(caption)
        self.value = Gtk.Label(width_chars=5, xalign=1)
        header.pack_end(self.value, False, False, 0)
        self.add(header)
        self.add(self.scale)
        owner.connect("composited-changed", self.apply)
        self.apply()

    def make_slider(self):
        slider = Gtk.Scale(orientation=Gtk.Orientation.HORIZONTAL, adjustment=self.scale.get_adjustment(),
                           digits=0, width_request=260, margin=12)
        slider.set_round_digits(0)
        slider.connect("format-value", lambda _, value: f"{value:.0f}%")
        slider.get_style_context().add_class("settings-scale")
        slider.get_accessible().set_name(self.scale.get_accessible().get_name())
        return slider

    def open_dialog(self):
        # Panel-rendered D-Bus menus cannot embed a GTK slider.
        if self.dialog:
            self.dialog.present()
            return
        app = self.owner.get_application()
        title = "Mini and Compact opacity"
        self.dialog = Gtk.Dialog(title=title, application=app, resizable=False,
                                 transient_for=app.full if app.full.get_mapped() else None)
        self.dialog.add_button("_Done", Gtk.ResponseType.CLOSE)
        self.dialog.connect("response", lambda dialog, _: dialog.destroy())
        self.dialog.connect("destroy", self.closed)
        slider = self.make_slider()
        self.dialog.get_content_area().add(slider)
        self.dialog.show_all()
        slider.grab_focus()

    def closed(self, *_):
        self.dialog = None
        self.flush()

    def apply(self, *_):
        percent = round(self.scale.get_value())
        self.value.set_text(f"{percent}%")
        supported = self.owner.is_composited()
        Gtk.Widget.set_opacity(self.owner, percent / 100 if supported else 1)
        hint = f"Mini and Compact opacity: {percent}%"
        if not supported:
            hint += ". Transparency requires desktop compositing."
        self.scale.set_tooltip_text(hint)
        self.scale.get_accessible().set_description(hint)

    def changed(self, *_):
        self.apply()
        if self.pending:
            GLib.source_remove(self.pending)
        self.pending = GLib.timeout_add(300, self.flush)

    def flush(self, *_):
        if not self.pending:
            return
        GLib.source_remove(self.pending)
        self.pending = 0
        warning = self.preference.warning
        self.preference.save(round(self.scale.get_value()))
        if warning != self.preference.warning:
            self.owner.get_application().redraw()


class ThemeManager(Gtk.Dialog):
    def __init__(self, toolbar):
        super().__init__(title="Add/remove themes", transient_for=toolbar.picker,
                         modal=True, destroy_with_parent=True)
        self.app = toolbar.app
        self.close_button = self.add_button("_Close", Gtk.ResponseType.CLOSE)
        self.connect("response", lambda *_: self.destroy() if self.close_button.get_sensitive() else None)
        box = self.get_content_area()
        box.set_border_width(16)
        box.set_spacing(10)
        box.add(text("Add a theme or collection from a JSON file. Pacer skips existing IDs and leaves the original file unchanged."))
        self.add_file = Gtk.Button.new_with_mnemonic("_Add themes…")
        self.add_file.connect("clicked", self.choose)
        box.add(self.add_file)
        row = Gtk.Box(spacing=8)
        self.listing = Gtk.ComboBoxText()
        self.listing.get_accessible().set_name("Imported themes")
        self.listing.get_cells()[0].set_property("ellipsize", Pango.EllipsizeMode.END)
        row.pack_start(self.listing, True, True, 0)
        self.remove_button = Gtk.Button.new_with_mnemonic("_Remove")
        self.remove_button.connect("clicked", self.confirm)
        row.add(self.remove_button)
        box.add(row)
        self.notice = text("")
        box.add(self.notice)
        self.refresh("")

    def refresh(self, message):
        themes = self.app.style.themes
        selected = self.listing.get_active_id() or self.app.style.current
        self.listing.remove_all()
        for key, theme in themes.items():
            self.listing.append(key, theme["Name"] + " (" + key + ")")
        if themes and not self.listing.set_active_id(selected):
            self.listing.set_active(0)
        self.listing.set_sensitive(bool(themes))
        self.remove_button.set_sensitive(bool(themes))
        self.add_file.set_sensitive(True)
        self.close_button.set_sensitive(True)
        self.notice.set_text(message or ("" if themes else "No themes added yet."))

    def submit(self, action, value):
        self.add_file.set_sensitive(False)
        self.close_button.set_sensitive(False)
        self.remove_button.set_sensitive(False)
        self.listing.set_sensitive(False)
        self.notice.set_text("Updating themes…")
        self.app.command(action, value)

    def choose(self, button):
        chooser = Gtk.FileChooserNative.new("Add themes", self, Gtk.FileChooserAction.OPEN, "_Add", "_Cancel")
        files = Gtk.FileFilter()
        files.set_name("JSON files")
        files.add_pattern("*.[jJ][sS][oO][nN]")
        chooser.add_filter(files)
        if chooser.run() == Gtk.ResponseType.ACCEPT:
            path = chooser.get_filename()
            if path:
                self.submit("import-themes", path)
        chooser.destroy()

    def confirm(self, button):
        key = self.listing.get_active_id()
        dialog = Gtk.MessageDialog(transient_for=self, modal=True, destroy_with_parent=True,
                                   message_type=Gtk.MessageType.QUESTION,
                                   text="Remove " + self.listing.get_active_text() + "?")
        dialog.format_secondary_text("The original file stays unchanged." +
                                     (" Pacer will use System Default." if key == self.app.style.current else ""))
        dialog.add_buttons("_Cancel", Gtk.ResponseType.CANCEL, "_Remove", Gtk.ResponseType.OK)
        dialog.set_default_response(Gtk.ResponseType.CANCEL)
        if dialog.run() == Gtk.ResponseType.OK:
            self.submit("remove-theme", key)
        dialog.destroy()


class Appearance(Gtk.Box):
    def __init__(self, owner, app, themes):
        super().__init__(spacing=6)
        self.owner, self.app = owner, app
        self.picker = None
        self.manager = None
        self.themes = [dict(Id="system", Name="System Default", Description="Follow desktop colors and appearance.",
                            Swatches=None)] + themes
        self.palette = IconButton("Color themes", self.open)
        icon = Gtk.DrawingArea(width_request=19, height_request=19)
        icon.connect("draw", draw_palette)
        self.palette.add(icon)
        self.add(self.palette)
        self.toggle = IconButton("Switch appearance", lambda: app.command("theme", self.next_mode))
        self.mode_icon = Gtk.DrawingArea(width_request=19, height_request=19)
        self.mode_icon.connect("draw", self.draw_mode)
        self.toggle.add(self.mode_icon)
        self.add(self.toggle)

    def draw_mode(self, widget, ctx):
        ink = widget.get_style_context().get_color(widget.get_state_flags())
        Gdk.cairo_set_source_rgba(ctx, ink)
        ctx.translate(widget.get_allocated_width() / 2, widget.get_allocated_height() / 2)
        ctx.scale(19 / 24, 19 / 24)
        ctx.translate(-12, -12)
        ctx.set_line_width(2)
        ctx.set_line_cap(cairo.LINE_CAP_ROUND)
        ctx.set_line_join(cairo.LINE_JOIN_ROUND)
        if not self.current_dark:
            ctx.arc(12, 12, 4, 0, math.tau)
            for _ in range(4):
                ctx.move_to(12, 2)
                ctx.line_to(12, 4)
                ctx.move_to(6, 6)
                ctx.line_to(4.93, 4.93)
                ctx.translate(12, 12)
                ctx.rotate(math.pi / 2)
                ctx.translate(-12, -12)
        else:
            # Circular arcs between (21, 12.8) and (11.2, 3) in the 24-unit icon.
            ctx.arc(12.0392, 11.9608, 9, .09338, -1.66418)
            ctx.arc_negative(16.8, 7.2, 7, -2.49809, .92730)
            ctx.close_path()
        ctx.stroke()

    def update(self, name):
        theme = self.app.style.themes.get(name)
        if theme and not self.app.style.contrast:
            dark = theme["Dark"]
        elif name == "system" or self.app.style.contrast:
            dark = self.app.style.desktop_mode == "dark"
        else:
            dark = name == "dark"
        self.current_dark = dark
        target = "light" if dark else "dark"
        self.next_mode = "system" if target == self.app.style.desktop_mode else target
        action = "Switch to " + target + " mode"
        if self.app.style.contrast:
            self.next_mode = "system"
            action = "Use system default"
        self.mode_icon.queue_draw()
        self.toggle.set_tooltip_text(action)
        self.toggle.get_accessible().set_name(action)
        if self.picker:
            for card in self.choices:
                selected = card.key == name
                card.preview.set_visible(card.key != "system" and not self.app.style.contrast)
                card.check.set_text("✓" if selected else "")
                with card.handler_block(card.handler):
                    card.set_active(selected)
            label = next((theme["Name"] for theme in self.themes if theme["Id"] == name), name.title())
            self.status.set_text(label + " selected.")

    def closed(self, dialog):
        self.picker = None
        if self.owner.get_visible():
            self.palette.grab_focus()

    def open(self):
        if self.picker:
            self.picker.present()
            return
        dialog = Gtk.Dialog(title="Color themes", transient_for=self.owner, modal=True, destroy_with_parent=True)
        self.picker = dialog
        dialog.set_position(Gtk.WindowPosition.CENTER_ON_PARENT)
        monitor = self.owner.get_display().get_monitor_at_window(self.owner.get_window()).get_workarea()
        self.normal_size = min(1040, int(monitor.width * .95)), min(820, int(monitor.height * .9))
        self.compact_picker = len(self.themes) == 1
        dialog.set_default_size(*((640, 310) if self.compact_picker else self.normal_size))
        done = Gtk.Button.new_with_mnemonic("_Done")
        done.connect("clicked", lambda _: dialog.response(Gtk.ResponseType.CLOSE))
        dialog.connect("response", lambda *_: dialog.destroy())
        dialog.connect("destroy", self.closed)
        dialog.connect("key-press-event", self.key)
        box = dialog.get_content_area()
        box.set_border_width(16)
        box.set_spacing(6)
        heading = Gtk.Box(spacing=16)
        heading.add(text("Color themes", "title-value"))
        self.hint = text("", "caption")
        heading.add(self.hint)
        box.add(heading)
        scroll = Gtk.ScrolledWindow()
        scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        box.pack_start(scroll, True, True, 6)
        self.grid = Gtk.Grid(column_homogeneous=True, column_spacing=14, row_spacing=14,
                             margin_start=4, margin_end=10)
        self.grid.get_accessible().set_name("Color themes")
        self.grid.get_style_context().add_class("themes")
        scroll.add(self.grid)
        self.populate()
        self.grid.connect("size-allocate", self.arrange)
        self.status = text("", "caption")
        footer = Gtk.Box(spacing=8)
        footer.pack_start(self.status, True, True, 0)
        self.manage = Gtk.Button.new_with_mnemonic("_Add/remove themes")
        self.manage.connect("clicked", self.open_manager)
        footer.add(self.manage)
        footer.add(done)
        box.add(footer)
        box.show_all()
        self.update(self.app.style.current)
        current = next((item for item in self.choices if item.get_active()), self.choices[0])
        dialog.set_focus(current)
        dialog.show()

    def populate(self):
        self.hint.set_text("Use Add/remove themes to import a JSON theme or collection." if len(self.themes) == 1
                           else "Choose a theme to apply it immediately.")
        if self.compact_picker and len(self.themes) > 1:
            self.compact_picker = False
            self.picker.resize(*self.normal_size)
        for card in self.grid.get_children():
            card.destroy()
        self.columns = 1
        self.choices = [self.card(theme) for theme in self.themes]
        for i, card in enumerate(self.choices):
            self.grid.attach(card, 0, i, 1, 1)
        self.grid.show_all()

    def open_manager(self, button):
        self.manager = ThemeManager(self)
        self.manager.connect("destroy", lambda *_: setattr(self, "manager", None))
        self.manager.show_all()

    def catalog_changed(self, themes, error):
        if themes is not None:
            added = len(themes) - len(self.app.style.themes)
            self.app.style.themes = {item["Id"]: item for item in themes}
            self.themes[1:] = themes
            if self.picker:
                # Move focus off the card before replacing the grid.
                self.picker.set_focus(self.manage)
                self.populate()
            message = "Theme removed." if added < 0 else "Added 1 theme." if added == 1 else f"Added {added} themes."
        else:
            message = error
        if self.manager:
            self.manager.refresh(message)

    def arrange(self, grid, rect):
        # Change cell coordinates in place so focus survives resizing and font changes.
        em = grid.create_pango_layout("M").get_pixel_size()[0]
        columns = max(1, min(3, (rect.width + 14) // max(300, 20 * em)))
        if columns == self.columns:
            return
        self.columns = columns
        grid.child_set_property(self.choices[0], "width", columns)
        for i, card in enumerate(self.choices[1:]):
            grid.child_set_property(card, "left-attach", i % columns)
            grid.child_set_property(card, "top-attach", 1 + i // columns)

    def card(self, theme):
        card = Gtk.ToggleButton()
        card.key = theme["Id"]
        system = card.key == "system"
        mode = "Automatic" if system else "Dark" if theme["Dark"] else "Light"
        card.get_accessible().set_name(theme["Name"] + ", " + mode)
        card.get_accessible().set_description(theme["Description"])
        details = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=5)
        card.add(details)
        card.preview = ThemeSample(margin_bottom=4)
        card.preview.set_has_window(False)
        if not system:
            card.preview.connect("draw", draw_preview, theme)
        details.add(card.preview)
        title = Gtk.Box(spacing=8)
        details.add(title)
        if system:
            title.add(Gtk.Image.new_from_icon_name("computer-symbolic", Gtk.IconSize.BUTTON))
        title.add(text(theme["Name"], "theme-name"))
        description = text(theme["Description"], "caption")
        if system:
            title.pack_start(description, True, True, 0)
        else:
            badge = text(mode, "theme-badge")
            badge.set_valign(Gtk.Align.CENTER)
            title.add(badge)
            details.add(description)
        card.check = Gtk.Label(width_request=22, height_request=22, valign=Gtk.Align.CENTER)
        card.check.get_style_context().add_class("theme-check")
        title.pack_end(card.check, False, False, 0)
        card.handler = card.connect("clicked", self.changed)
        return card

    def changed(self, card):
        # System Default may be a fallback for a missing saved theme.
        if card.key == "system" or card.key != self.app.style.current or "theme" in self.app.pending:
            self.app.command("theme", card.key)
        else:
            self.update(card.key)

    def key(self, dialog, event):
        if event.keyval == Gdk.KEY_Escape:
            dialog.destroy()
            return True
        card = dialog.get_focus()
        if card in self.choices:
            if event.keyval in (Gdk.KEY_Return, Gdk.KEY_KP_Enter, Gdk.KEY_space):
                card.clicked()
                return True
            i = self.choices.index(card)
            last = len(self.choices) - 1
            if event.keyval == Gdk.KEY_Down and i and (i-1)//self.columns == (last-1)//self.columns:
                return True
            target = {Gdk.KEY_Home: 0, Gdk.KEY_End: last, Gdk.KEY_Up: i-self.columns,
                      Gdk.KEY_Down: i+self.columns if i else 1,
                      Gdk.KEY_Left: i-1, Gdk.KEY_Right: i+1}.get(event.keyval)
            if target is not None:
                item = self.choices[max(0, min(last, target))]
                item.grab_focus()
                item.clicked()
                return True
        return self.app.key(dialog, event)
