"""The GTK theme chooser shares the desktop catalog and saved appearance."""
import math
import cairo
from gi.repository import Gdk, GLib, Gtk, Pango
from placement import OpacityPreference, directory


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


def swatches(widget, ctx, colors):
    style = widget.get_style_context()
    ink = style.get_color(widget.get_state_flags())
    ctx.set_line_width(1)
    for i, value in enumerate(colors):
        color = Gdk.RGBA()
        color.parse(value)
        Gdk.cairo_set_source_rgba(ctx, color)
        x = 1 + i * 22
        for j, (cx, cy) in enumerate(((x+15, 5), (x+15, 25), (x+5, 25), (x+5, 5))):
            ctx.arc(cx, cy, 5, (j-1) * math.pi/2, j * math.pi/2)
        ctx.close_path()
        ctx.fill_preserve()
        ctx.set_source_rgba(ink.red, ink.green, ink.blue, .35)
        ctx.stroke()


def draw_transparency(widget, ctx):
    style = widget.get_style_context()
    Gdk.cairo_set_source_rgba(ctx, style.get_color(widget.get_state_flags()))
    ctx.translate(widget.get_allocated_width() / 2, widget.get_allocated_height() / 2)
    ctx.rectangle(-6.5, -6.5, 13, 13)
    ctx.set_line_width(1)
    ctx.stroke()
    ctx.rectangle(-6, -6, 6, 12)
    for x, y in ((0, -6), (3, -3), (0, 0), (3, 3)):
        ctx.rectangle(x, y, 3, 3)
    ctx.fill()


class CompactOpacity(Gtk.Box):
    def __init__(self, owner):
        super().__init__(spacing=2, halign=Gtk.Align.END, valign=Gtk.Align.END,
                         margin_end=12, margin_bottom=7)
        self.owner = owner
        self.preference = OpacityPreference(directory("XDG_CONFIG_HOME", ".config"))
        self.pending = 0
        self.scale = Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, 50, 100, 1)
        self.scale.set_draw_value(False)
        self.scale.set_round_digits(0)
        self.scale.set_size_request(112, -1)
        self.scale.get_style_context().add_class("compact-opacity")
        self.scale.set_increments(1, 5)
        self.scale.set_value(self.preference.percent)
        self.scale.get_accessible().set_name("Compact window opacity (percent)")
        self.scale.connect("value-changed", self.changed)
        self.add(self.scale)
        icon = Gtk.DrawingArea(width_request=16, height_request=16, valign=Gtk.Align.CENTER)
        icon.set_tooltip_text("Compact window opacity")
        icon.connect("draw", draw_transparency)
        self.add(icon)
        owner.connect("composited-changed", self.apply)
        owner.connect("hide", self.flush)
        self.apply()

    def apply(self, *_):
        percent = round(self.scale.get_value())
        supported = self.owner.is_composited()
        Gtk.Widget.set_opacity(self.owner, percent / 100 if supported else 1)
        hint = f"Compact Mode opacity: {percent}%"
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


class Appearance(Gtk.Box):
    def __init__(self, owner, app, themes):
        super().__init__(spacing=6)
        self.owner, self.app = owner, app
        self.picker = None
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
            current = None
            for card in self.choices.get_children():
                card.check.set_opacity(1 if card.key == name else 0)
                card.preview.set_visible(card.key != "system" and not self.app.style.contrast)
                if card.key == name:
                    current = card
            if "theme" not in self.app.pending:
                self.choices.select_row(current)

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
        dialog.set_default_size(min(680, int(monitor.width * .95)), min(620, int(monitor.height * .9)))
        dialog.add_button("_Done", Gtk.ResponseType.CLOSE)
        dialog.connect("response", lambda *_: dialog.destroy())
        dialog.connect("destroy", self.closed)
        dialog.connect("key-press-event", self.key)
        box = dialog.get_content_area()
        box.set_border_width(16)
        box.set_spacing(6)
        box.add(text("Color themes", "title-value"))
        box.add(text("Choose a theme to apply it immediately."))
        scroll = Gtk.ScrolledWindow()
        scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        box.pack_start(scroll, True, True, 6)
        self.choices = Gtk.ListBox()
        self.choices.get_accessible().set_name("Color themes")
        self.choices.get_style_context().add_class("themes")
        scroll.add(self.choices)
        for theme in self.themes:
            self.choices.add(self.card(theme))
        box.show_all()
        self.update(self.app.style.current)
        # Initial keyboard focus can select the first row when GTK maps the dialog.
        # Bind after focusing so opening from a manual mode never saves System Default.
        dialog.show()
        (self.choices.get_selected_row() or self.choices.get_row_at_index(0)).grab_focus()
        self.update(self.app.style.current)
        self.choices.connect("row-selected", self.changed)

    def card(self, theme):
        card = Gtk.ListBoxRow()
        card.key = theme["Id"]
        mode = "Automatic" if card.key == "system" else "Dark" if theme["Dark"] else "Light"
        card.get_accessible().set_name(theme["Name"] + ", " + mode)
        card.get_accessible().set_description(theme["Description"])
        line = Gtk.Box(spacing=10)
        card.add(line)
        content = Gtk.Box(spacing=8)
        line.pack_start(content, True, True, 0)
        details = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=3)
        details.set_valign(Gtk.Align.CENTER)
        title = Gtk.Box(spacing=10)
        title.add(text(theme["Name"], "theme-name"))
        title.add(text(mode, "caption"))
        details.add(title)
        details.add(text(theme["Description"], "caption"))
        content.pack_start(details, True, True, 0)
        card.preview = Gtk.DrawingArea(width_request=110, height_request=30,
                                       valign=Gtk.Align.CENTER, halign=Gtk.Align.START)
        if theme["Swatches"]:
            card.preview.connect("draw", swatches, theme["Swatches"])
        content.add(card.preview)
        content.connect("size-allocate", lambda box, rect: box.set_orientation(
            Gtk.Orientation.VERTICAL if rect.width < 440 else Gtk.Orientation.HORIZONTAL))
        card.check = text("✓", "title-value")
        line.add(card.check)
        return card

    def changed(self, choices, card):
        if card and (card.key != self.app.style.current or "theme" in self.app.pending):
            self.app.command("theme", card.key)

    def key(self, dialog, event):
        if event.keyval == Gdk.KEY_Escape:
            dialog.destroy()
            return True
        card = self.choices.get_focus_child() or self.choices.get_selected_row() or self.choices.get_row_at_index(0)
        if card:
            i = card.get_index()
            last = len(self.themes) - 1
            target = {Gdk.KEY_Home: 0, Gdk.KEY_End: last, Gdk.KEY_Up: i-1, Gdk.KEY_Down: i+1,
                      Gdk.KEY_Left: i-1, Gdk.KEY_Right: i+1}.get(event.keyval)
            if target is not None:
                item = self.choices.get_row_at_index(max(0, min(last, target)))
                item.grab_focus()
                self.choices.select_row(item)
                return True
        return self.app.key(dialog, event)
