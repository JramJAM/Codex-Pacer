# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""The GTK theme chooser shares the desktop catalog and saved appearance."""
import locale
import math
import random
import cairo
from gi.repository import Atk, Gdk, GLib, Gtk, Pango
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


def draw_preview(widget, ctx, theme):
    """A fixed fictional album. Samples retain the authored swatches and roles."""
    roles = theme["Roles"]
    swatches = theme["Swatches"]

    def rgb(value):
        return tuple(channel / 255 for channel in bytes.fromhex(value[1:]))

    def panel(x, y, width, height, key, radius=4):
        rounded(ctx, x, y, width, height, radius)
        ctx.set_source_rgb(*rgb(roles[key]))
        ctx.fill()

    def caption(value, x, baseline, size, key="primaryText"):
        ctx.set_source_rgb(*rgb(roles[key]))
        ctx.select_font_face("Sans", cairo.FONT_SLANT_NORMAL, cairo.FONT_WEIGHT_BOLD)
        ctx.set_font_size(size)
        ctx.move_to(x, baseline)
        ctx.show_text(value)

    def landscape(width):
        # Draw the album cover in Theme Builder's 600 by 300 coordinate space.
        # A local seed keeps the stars, reflections and trees fixed on redraw.
        rand = random.Random(1945).random
        colors = {name: rgb(value) for name, value in roles.items()}
        colors.update({f"s{i}": rgb(value) for i, value in enumerate(swatches, 1)})

        def fill(key, opacity=1):
            ctx.set_source_rgba(*colors[key], opacity)
            ctx.fill()

        def gradient(top, bottom, *stops):
            paint = cairo.LinearGradient(0, top, 0, bottom)
            for offset, key in stops:
                paint.add_color_stop_rgb(offset, *colors[key])
            ctx.set_source(paint)
            ctx.rectangle(0, top, 600, bottom - top)
            ctx.fill()

        def ridge(key, opacity, *points):
            ctx.move_to(*points[:2])
            for i in range(2, len(points), 2):
                ctx.line_to(points[i], points[i+1])
            fill(key, opacity)

        def pines(x, count, step, y, scale):
            for i in range(count):
                ctx.save()
                ctx.translate(x + step * i, y + i * .48)
                size = scale * (.25 + rand() * .8) * (1 - .63 * i / count)
                ctx.scale(size, size)
                ridge("s2", 1, 0,-75, 6,-55, 3,-56, 9,-41, 5,-42, 12,-26, 7,-27, 15,-11,
                      9,-12, 17,0, -17,0, -10,-11, -16,-10, -7,-29, -11,-29, -5,-45, -8,-45, -3,-57, -5,-57)
                ctx.restore()

        ctx.save()
        ctx.translate(75, 49)
        ctx.rectangle(0, 0, width, 54)
        ctx.clip()
        ctx.scale(width / 600, 54 / 300)
        gradient(0, 211, (0, "alternateSurface"), (.63, "s4"), (1, "graphicAccent"))
        for _ in range(43):
            ctx.arc(rand() * 600, rand() * 108, rand() * .95 + .4, 0, math.tau)
            fill("s1", .4 + rand() * .45)
        ctx.save()
        ctx.translate(410, 94)
        ctx.scale(600 / width, 300 / 54)
        ctx.arc(0, 0, min(width * .069, 54 * .17), 0, math.tau)
        fill("graphicAccent")
        ctx.restore()
        ridge("s1", .37, 308,107, 345,104, 366,100, 387,102, 463,107)
        ridge("s1", .37, 38,83, 95,76, 123,79, 172,83)
        ridge("s4", 1, 0,156, 61,116, 128,158, 188,118, 231,144, 319,89, 356,126, 374,116, 408,141,
              487,90, 509,101, 557,66, 600,83, 600,207, 0,207)
        ridge("s5", .54, 0,164, 80,136, 148,171, 211,118, 234,139, 312,100, 292,134, 315,127,
              345,161, 407,145, 468,111, 487,90, 501,121, 543,101, 600,53, 600,207, 0,207)
        ridge("s5", 1, 0,178, 45,133, 73,141, 115,102, 137,119, 213,56, 238,81, 259,87,
              292,120, 307,113, 387,170, 413,161, 458,191, 458,208, 0,208)
        ridge("primaryText", 1, 82,132, 115,102, 137,119, 213,56, 238,81, 259,87, 292,120, 253,96,
              249,106, 234,97, 221,81, 214,100, 205,94, 190,116, 191,105, 159,127, 157,116, 134,131,
              118,113, 111,125, 106,121)
        ridge("s4", .56, 213,56, 185,100, 157,116, 134,131, 163,98)
        ridge("s2", .58, 0,130, 92,160, 128,151, 198,176, 220,168, 307,200, 325,205, 0,205)
        ridge("s2", .58, 600,106, 562,99, 487,147, 464,142, 369,178, 332,196, 302,206, 600,206)
        gradient(203, 300, (0, "s4"), (1, "s5"))
        ridge("s5", .55, 0,203, 600,203, 547,218, 481,214, 388,241, 404,224, 358,219, 307,207,
              272,226, 223,248, 180,229, 115,228, 0,274)
        for _ in range(65):
            ctx.rectangle(rand() * 600, 204 + rand() * 94, rand() * 52, rand() * 1.5)
            fill("s1", .3)
        for i in range(24):
            ctx.rectangle(386 + rand() * 34, 205 + i * 3, rand() * 50, 2.3 - i * .07)
            fill("graphicAccent", .9)
        ridge("s2", 1, 0,171, 54,177, 99,193, 132,192, 186,203, 257,209, 0,215)
        ridge("s2", 1, 600,139, 558,151, 533,166, 507,170, 466,186, 409,191, 361,200, 310,204, 600,205)
        pines(0, 52, 4, 182, .9)
        pines(600, 58, -4, 172, 1.05)
        pines(0, 40, 4, 250, 1.13)
        pines(600, 36, -4, 254, 1.22)
        ridge("s2", 1, 0,214, 71,222, 153,254, 203,259, 277,288, 321,300, 0,300)
        ridge("s2", 1, 600,226, 534,240, 501,264, 454,271, 388,300, 600,300)
        ctx.restore()

    width, height = widget.get_allocated_width(), widget.get_allocated_height()
    scale = min(width / 288, (height - 24) / 116)
    if scale <= 0:
        return
    ctx.save()
    ctx.scale(scale, scale)
    w = width / scale
    rounded(ctx, .5, .5, w - 1, 115, 6)
    ctx.clip()
    ctx.set_source_rgb(*rgb(roles["appBackground"]))
    ctx.paint()
    caption("Live preview", 9, 17, 12)
    panel(w - 65, 5, 58, 16, "selectedBackground", 8)
    caption("Normal", w - 55, 16, 9, "selectedForeground")
    panel(6, 26, w - 12, 84, "surface", 5)
    panel(6, 26, 64, 84, "navigationBackground")
    caption("Gallery", 14, 43, 11, "navigationText")
    caption("Library", 14, 61, 9, "navigationText")
    panel(10, 66, 55, 17, "selectedBackground")
    caption("Albums", 14, 78, 9, "selectedForeground")
    caption("Favorites", 14, 98, 9, "navigationText")
    caption("Edit album", 75, 43, 11)
    landscape(int(w - 185))
    caption("Album name", w - 103, 59, 9, "secondaryText")
    panel(w - 103, 64, 90, 17, "inputBackground")
    caption("Weekend away", w - 98, 76, 9, "inputText")
    panel(w - 59, 86, 46, 17, "primaryAction")
    caption("Save", w - 49, 98, 10, "onPrimaryAction")
    ctx.restore()
    step = (width + 3) / 5
    for i, value in enumerate(swatches):
        rounded(ctx, i * step + .5, height - 14.5, step - 4, 14, 3)
        ctx.set_source_rgb(*rgb(value))
        ctx.fill_preserve()
        ctx.set_source_rgba(.52, .55, .6, .65)
        ctx.set_line_width(1)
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


def one_line(value):
    return " ".join(value.splitlines())


class ThemeManager(Gtk.Dialog):
    def __init__(self, toolbar):
        super().__init__(title="Add/remove themes", transient_for=toolbar.picker,
                         modal=True, destroy_with_parent=True)
        self.app = toolbar.app
        self.app.style.dim_parent(self)
        self.set_default_size(545, 520)
        self.close_button = self.add_button("_Close", Gtk.ResponseType.CLOSE)
        self.connect("response", lambda *_: self.destroy() if self.close_button.get_sensitive() else None)
        self.connect("delete-event", lambda *_: not self.close_button.get_sensitive())
        box = self.get_content_area()
        box.set_border_width(16)
        box.set_spacing(10)
        box.add(text("Your themes", "title-value"))
        box.add(text("Add a JSON theme or collection. Pacer skips existing IDs and leaves the original file unchanged."))
        commands = Gtk.Box(spacing=8)
        self.add_file = Gtk.Button.new_with_mnemonic("_Add themes…")
        self.add_file.get_style_context().add_class("suggested-action")
        self.add_file.connect("clicked", self.choose)
        commands.add(self.add_file)
        self.export_all = Gtk.Button.new_with_mnemonic("Export _whole collection…")
        self.export_all.connect("clicked", self.export)
        commands.add(self.export_all)
        box.add(commands)
        scroll = Gtk.ScrolledWindow(min_content_height=70)
        scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        scroll.get_accessible().set_name("Imported themes")
        self.rows = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6, margin_end=8)
        scroll.add(self.rows)
        box.pack_start(scroll, True, True, 0)
        self.notice = text("")
        self.notice.get_accessible().set_role(Atk.Role.STATUSBAR)
        box.add(self.notice)
        self.refresh(self.app.data["ThemeWarning"], rebuild=True)

    def refresh(self, message, rebuild=False):
        themes = self.app.style.themes
        if rebuild:
            for row in self.rows.get_children():
                row.destroy()
            self.removals = {}
            if not themes:
                self.rows.add(text("No themes added yet."))
            for key, theme in themes.items():
                row = Gtk.Box(spacing=8)
                row.get_style_context().add_class("theme-item")
                title = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=3)
                identity = "{Name}, {Mode} ({Id})".format(**theme)
                title.set_tooltip_text(identity)
                for value, css in ((theme["Name"], "theme-name"), ("{Mode} · {Id}".format(**theme), "caption")):
                    item = text(one_line(value), css)
                    item.set_line_wrap(False)
                    item.set_ellipsize(Pango.EllipsizeMode.END)
                    title.add(item)
                row.pack_start(title, True, True, 0)
                export = Gtk.MenuButton(label="Export", valign=Gtk.Align.CENTER)
                export.get_accessible().set_name("Export " + identity)
                menu = Gtk.Menu()
                actions = ("Export light and dark together…", "Export light and dark separately…") \
                    if theme["Partner"] else ("Export theme…",)
                for index, action in enumerate(actions):
                    option = Gtk.MenuItem(label=action)
                    option.connect("activate", self.export, theme, bool(index))
                    menu.add(option)
                menu.show_all()
                export.set_popup(menu)
                row.add(export)
                remove = self.removals[key] = Gtk.Button(label="Remove…", valign=Gtk.Align.CENTER)
                remove.get_accessible().set_name("Remove " + identity)
                remove.connect("clicked", self.confirm, theme)
                row.add(remove)
                self.rows.add(row)
            self.rows.show_all()
        self.rows.set_sensitive(True)
        self.export_all.set_sensitive(bool(themes))
        self.add_file.set_sensitive(True)
        self.close_button.set_sensitive(True)
        self.add_file.grab_focus()
        self.notice.set_text(message or "")

    def submit(self, action, *values):
        for widget in (self.add_file, self.close_button, self.export_all, self.rows):
            widget.set_sensitive(False)
        self.notice.set_text("Exporting themes…" if action == "export-themes" else "Updating themes…")
        self.app.command(action, *values)

    def select_file(self, title, action, accept, name=None):
        chooser = Gtk.FileChooserNative.new(title, self, action, accept, "_Cancel")
        if action != Gtk.FileChooserAction.SELECT_FOLDER:
            files = Gtk.FileFilter()
            files.set_name("JSON files")
            files.add_pattern("*.[jJ][sS][oO][nN]")
            chooser.add_filter(files)
        if name:
            chooser.set_current_name(name)
        try:
            if self.app.style.run_modal(self, chooser) == Gtk.ResponseType.ACCEPT:
                return chooser.get_filename()
        finally:
            chooser.destroy()

    def choose(self, button):
        path = self.select_file("Add themes", Gtk.FileChooserAction.OPEN, "_Add")
        if path:
            self.submit("import-themes", path)

    def export(self, button, theme=None, separate=False):
        if separate:
            path = self.select_file("Export light and dark separately", Gtk.FileChooserAction.SELECT_FOLDER, "_Export")
        else:
            path = self.select_file("Export themes", Gtk.FileChooserAction.SAVE, "_Export",
                                    theme["FileName"] if theme else "Color themes.json")
            if path and not path.lower().endswith(".json"):
                path += ".json"
        if path:
            self.submit("export-themes", theme["Key"] if theme else "", path, "separate" if separate else "together")

    def confirm(self, button, theme):
        dialog = Gtk.MessageDialog(transient_for=self, modal=True, destroy_with_parent=True,
                                   message_type=Gtk.MessageType.QUESTION,
                                   text="Remove {Name} ({Mode})?".format(**theme))
        dialog.format_secondary_text(theme["Id"] + "\nThe original file stays unchanged." +
                                     (" Pacer will use System Default." if theme["Key"] == self.app.style.current else ""))
        dialog.add_buttons("_Cancel", Gtk.ResponseType.CANCEL, "_Remove", Gtk.ResponseType.OK)
        dialog.set_default_response(Gtk.ResponseType.CANCEL)
        if self.app.style.run_modal(self, dialog) == Gtk.ResponseType.OK:
            self.submit("remove-theme", theme["Id"])
        dialog.destroy()


class Appearance(Gtk.Box):
    def __init__(self, owner, app):
        super().__init__(spacing=6)
        self.owner, self.app = owner, app
        self.picker = None
        self.manager = None
        self.choices = []
        self.current_dark = False
        self.palette = IconButton("Color themes", self.open)
        icon = Gtk.DrawingArea(width_request=19, height_request=19)
        icon.connect("draw", draw_palette)
        self.palette.add(icon)
        self.add(self.palette)
        self.toggle = IconButton("Switch appearance", self.switch)
        app.style.bind_toggle(self.toggle)
        self.toggle.connect("button-press-event", self.reset)
        self.mode_icon = Gtk.DrawingArea(width_request=19, height_request=19)
        self.mode_icon.connect("draw", self.draw_mode)
        self.toggle.add(self.mode_icon)
        self.add(self.toggle)

    def reset(self, button, event):
        if event.button != 3:
            return False
        self.app.command("theme", "system")
        return True

    def switch(self):
        active, state = Gtk.get_current_event_state()
        reset = active and state & Gdk.ModifierType.SHIFT_MASK
        self.app.command("theme", "system" if reset else self.next_mode)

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
        style = self.app.style
        theme = style.themes.get(name)
        partner = style.themes.get(theme["Partner"]) if theme else None
        changed = self.current_dark != style.dark
        self.current_dark = style.dark
        target = "light" if style.dark else "dark"
        self.next_mode = partner["Key"] if partner else target
        mode = "Dark" if style.dark else "Light"
        source = ("system high contrast" if style.contrast else theme["Name"] if theme else
                  "System Default" if name == "system" else "app preference")
        state = f"{mode} mode ({source})"
        action = "{Name} ({Mode})".format(**partner) if partner else target + " mode"
        priority = " High contrast takes priority." if style.contrast else ""
        self.mode_icon.queue_draw()
        self.toggle.set_tooltip_text(f"{state}. Click to switch to {action}. "
                                     "Right-click or Shift-click to restore System Default." + priority)
        self.toggle.get_accessible().set_name("App appearance, " + state)
        if not self.picker:
            return
        for card in self.choices:
            if changed and card.variant and card.theme["Dark"] != style.dark:
                self.render(card, style.themes[card.theme["Partner"]])
            self.mark(card)
        if changed:
            self.sort()
        label = ("{Name} ({Mode})".format(**theme) if partner else theme["Name"] if theme else
                 "System Default" if name == "system" else name.title() + " mode")
        status = self.app.data["ThemeWarning"] or (label + " selected." + priority)
        self.status.set_text(one_line(status))
        self.status.set_tooltip_text(status)

    def mark(self, card):
        selected = card.key == self.app.style.current
        card.preview.set_visible(card.key != "system" and not self.app.style.contrast)
        card.check.set_text("✓" if selected else "")
        with card.handler_block(card.handler):
            card.set_active(selected)

    def closed(self, dialog):
        self.picker = None
        self.choices = []
        if self.owner.get_visible():
            self.palette.grab_focus()

    def open(self):
        if self.picker:
            self.picker.present()
            return
        dialog = Gtk.Dialog(title="Color themes", transient_for=self.owner, modal=True, destroy_with_parent=True)
        self.picker = dialog
        self.app.style.dim_parent(dialog)
        dialog.set_position(Gtk.WindowPosition.CENTER_ON_PARENT)
        monitor = self.owner.get_display().get_monitor_at_window(self.owner.get_window()).get_workarea()
        self.normal_size = min(1040, int(monitor.width * .95)), min(680, int(monitor.height * .9))
        self.compact_picker = not self.app.style.themes
        dialog.set_default_size(*((660, 238) if self.compact_picker else self.normal_size))
        done = Gtk.Button.new_with_mnemonic("_Done")
        done.get_style_context().add_class("suggested-action")
        done.connect("clicked", lambda _: dialog.response(Gtk.ResponseType.CLOSE))
        dialog.connect("response", lambda *_: dialog.destroy())
        dialog.connect("destroy", self.closed)
        dialog.connect("key-press-event", self.key)
        dialog.connect("focus", self.tab, done)
        box = dialog.get_content_area()
        box.set_border_width(16)
        box.set_spacing(6)
        self.heading = Gtk.Box(spacing=14)
        self.heading.add(text("Color themes", "title-value"))
        self.hint = text("", "caption")
        self.heading.add(self.hint)
        box.add(self.heading)
        self.scroll = Gtk.ScrolledWindow(min_content_height=90)
        self.scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        box.pack_start(self.scroll, True, True, 6)
        self.grid = Gtk.Grid(column_homogeneous=True, column_spacing=14, row_spacing=14,
                             margin_start=4, margin_end=10, valign=Gtk.Align.START)
        self.grid.get_accessible().set_name("Color themes")
        self.grid.get_style_context().add_class("themes")
        self.scroll.add(self.grid)
        self.populate()
        dialog.connect("size-allocate", self.arrange)
        self.status = text("", "caption")
        self.status.get_accessible().set_role(Atk.Role.STATUSBAR)
        self.footer = Gtk.Box(spacing=8)
        self.footer.pack_start(self.status, True, True, 0)
        self.manage = Gtk.Button.new_with_mnemonic("_Add/remove themes")
        self.manage.connect("clicked", self.open_manager)
        commands = Gtk.Box(spacing=8, halign=Gtk.Align.END)
        commands.add(self.manage)
        commands.add(done)
        self.footer.add(commands)
        box.add(self.footer)
        box.show_all()
        self.update(self.app.style.current)
        current = next((item for item in self.choices if item.get_active()), self.choices[0])
        dialog.set_focus(current)
        dialog.show()

    def populate(self):
        themes = self.app.style.themes
        paired = any(t["Partner"] for t in themes.values())
        self.hint.set_text("Use Add/remove themes to import a JSON theme or collection." if not themes else
                           "Use the sun or moon to preview. Select a card to apply it." if paired else
                           "Choose a theme to apply it immediately.")
        if self.compact_picker and themes:
            self.compact_picker = False
            self.picker.resize(*self.normal_size)
        # A library edit must preserve manual previews on surviving pairs.
        overrides = {c.key for c in self.choices if c.variant and c.theme["Dark"] != self.current_dark}
        for cell in self.grid.get_children():
            cell.destroy()
        self.columns = 1
        self.choices = [self.card(dict(Key="system", Name="System Default", Mode="Automatic", Partner=None,
                                       Description="Follow desktop colors and appearance."), -1)]
        seen = set()
        for index, theme in enumerate(themes.values()):
            if theme["Key"] in seen:
                continue
            other = themes.get(theme["Partner"])
            if other:
                seen.add(other["Key"])
                if theme["Dark"] != self.current_dark:
                    theme, other = other, theme
                if other["Key"] in overrides:
                    theme = other
            self.choices.append(self.card(theme, index))
        for i, card in enumerate(self.choices):
            self.grid.attach(card.cell, 0, i, 1, 1)
        self.sort()
        self.grid.show_all()

    def open_manager(self, button):
        if self.manager:
            self.manager.present()
            return
        self.manager = ThemeManager(self)
        self.manager.connect("destroy", self.manager_closed)
        self.manager.show_all()

    def manager_closed(self, *_):
        self.manager = None
        if self.picker:
            self.manage.grab_focus()

    def catalog_changed(self, themes, message):
        if themes is not None:
            self.app.style.themes = {item["Key"]: item for item in themes}
            if self.picker:
                self.picker.set_focus(self.manage)
                self.populate()
        if self.manager:
            self.manager.refresh(message or ("Theme removed." if themes is not None else "Export complete."),
                                 rebuild=themes is not None)

    def arrange(self, dialog, rect):
        # Resize after allocation. GTK 3 ignores grid resize requests during it.
        GLib.idle_add(self.reflow, dialog, rect.width)

    def reflow(self, dialog, width):
        if dialog != self.picker:
            return
        em = self.grid.create_pango_layout("M").get_pixel_size()[0]
        narrow = width < max(540, 46 * em)
        for box in (self.heading, self.footer):
            box.set_orientation(Gtk.Orientation.VERTICAL if narrow else Gtk.Orientation.HORIZONTAL)
        self.heading.set_spacing(4 if narrow else 14)
        columns = max(1, min(3, (width - 40) // max(300, 20 * em)))
        if columns != self.columns:
            self.columns = columns
            self.position_cards()
        focus = self.picker.get_focus()
        for card in self.choices:
            if focus and focus in (card, card.variant):
                rect = card.cell.get_allocation()
                self.scroll.get_vadjustment().clamp_page(rect.y, rect.y + rect.height)
                break

    def sort(self):
        self.choices[1:] = sorted(self.choices[1:], key=lambda c: (locale.strxfrm(c.name.get_text().casefold()), c.index))
        self.position_cards()

    def position_cards(self):
        # Move the cells in place so the active control keeps focus.
        self.grid.child_set_property(self.choices[0].cell, "width", self.columns)
        for i, card in enumerate(self.choices[1:]):
            self.grid.child_set_property(card.cell, "left-attach", i % self.columns)
            self.grid.child_set_property(card.cell, "top-attach", 1 + i // self.columns)

    def card(self, theme, index):
        card = Gtk.ToggleButton()
        card.get_style_context().add_class("theme-card")
        card.cell, card.index, card.variant = card, index, None
        details = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        card.add(details)
        card.preview = Gtk.DrawingArea(height_request=140, hexpand=True)
        card.preview.set_has_window(False)
        if index >= 0:
            card.preview.connect("draw", lambda widget, ctx: draw_preview(widget, ctx, card.theme))
        details.add(card.preview)
        title = Gtk.Box(spacing=8)
        details.add(title)
        card.name = text("", "theme-name")
        card.name.set_line_wrap(False)
        card.name.set_ellipsize(Pango.EllipsizeMode.END)
        card.description = text("", "caption")
        card.check = Gtk.Label(width_request=22, height_request=22, valign=Gtk.Align.CENTER)
        card.check.get_style_context().add_class("theme-check")
        if index == -1:
            title.add(Gtk.Image.new_from_icon_name("computer-symbolic", Gtk.IconSize.BUTTON))
            title.add(card.name)
            title.pack_start(card.description, True, True, 0)
        else:
            title.pack_start(card.name, True, True, 0)
            if not theme["Partner"]:
                badge = text(theme["Mode"], "theme-badge")
                badge.set_valign(Gtk.Align.CENTER)
                title.add(badge)
            details.add(card.description)
        title.add(card.check)
        if theme["Partner"]:
            # Sibling buttons share a measured slot without nesting focus or click targets.
            card.cell = Gtk.Overlay()
            card.cell.add(card)
            card.variant = Gtk.Button(always_show_image=True)
            card.variant.get_style_context().add_class("theme-variant")
            card.variant.connect("clicked", self.preview, card)
            slot = Gtk.Box()
            title.add(slot)
            size = Gtk.SizeGroup.new(Gtk.SizeGroupMode.BOTH)
            size.add_widget(slot)
            size.add_widget(card.variant)
            card.cell.add_overlay(card.variant)
            card.cell.connect("get-child-position", self.position_variant, slot)
        self.render(card, theme)
        card.handler = card.connect("clicked", self.changed)
        return card

    @staticmethod
    def position_variant(overlay, button, rect, slot):
        # Both no-window widgets share coordinates, even before realization.
        box, cell = slot.get_allocation(), overlay.get_allocation()
        rect.x, rect.y = box.x - cell.x, box.y - cell.y
        rect.width, rect.height = box.width, box.height
        return True

    def render(self, card, theme):
        card.key, card.theme = theme["Key"], theme
        card.name.set_text(one_line(theme["Name"]))
        card.description.set_text(one_line(theme["Description"]))
        caption = "{Name} ({Mode})".format(**theme)
        card.get_accessible().set_name(caption)
        card.get_accessible().set_description(theme["Description"])
        card.set_tooltip_text((caption + "\n" + theme["Description"]).rstrip())
        card.preview.queue_draw()
        if card.variant:
            icon = "weather-clear-night-symbolic" if theme["Dark"] else "weather-clear-symbolic"
            card.variant.set_label(theme["Mode"])
            card.variant.set_image(Gtk.Image.new_from_icon_name(icon, Gtk.IconSize.BUTTON))
            other = self.app.style.themes[theme["Partner"]]
            hint = "Preview {Name} ({Mode}). Select the card to apply it.".format(**other)
            card.variant.get_accessible().set_name(hint)
            card.variant.set_tooltip_text(hint)

    def preview(self, button, card):
        self.render(card, self.app.style.themes[card.theme["Partner"]])
        self.mark(card)
        self.sort()

    def tab(self, dialog, direction, done):
        # GTK's geometry traversal can enter an overlay before its card.
        if direction not in (Gtk.DirectionType.TAB_FORWARD, Gtk.DirectionType.TAB_BACKWARD):
            return False
        items = [item for card in self.choices for item in (card, card.variant) if item]
        items.extend([self.manage, done])
        current = dialog.get_focus()
        if current not in items:
            return False
        step = 1 if direction == Gtk.DirectionType.TAB_FORWARD else -1
        target = items[(items.index(current) + step) % len(items)]
        target.grab_focus()
        return dialog.get_focus() == target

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
