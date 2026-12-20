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
                         margin_end=12, margin_bottom=4)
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
        dialog.set_default_size(min(1040, int(monitor.width * .95)), min(820, int(monitor.height * .9)))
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
        heading.add(text("Choose a theme to apply it immediately.", "caption"))
        box.add(heading)
        scroll = Gtk.ScrolledWindow()
        scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        box.pack_start(scroll, True, True, 6)
        self.grid = Gtk.Grid(column_homogeneous=True, column_spacing=14, row_spacing=14,
                             margin_start=4, margin_end=10)
        self.grid.get_accessible().set_name("Color themes")
        self.grid.get_style_context().add_class("themes")
        scroll.add(self.grid)
        self.columns = 1
        self.choices = [self.card(theme) for theme in self.themes]
        for i, card in enumerate(self.choices):
            self.grid.attach(card, 0, i, 1, 1)
        self.grid.connect("size-allocate", self.arrange)
        self.status = text("", "caption")
        footer = Gtk.Box(spacing=8)
        footer.pack_start(self.status, True, True, 0)
        footer.add(done)
        box.add(footer)
        box.show_all()
        self.update(self.app.style.current)
        current = next((item for item in self.choices if item.get_active()), self.choices[0])
        dialog.set_focus(current)
        dialog.show()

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
        if card.key != self.app.style.current or "theme" in self.app.pending:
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
