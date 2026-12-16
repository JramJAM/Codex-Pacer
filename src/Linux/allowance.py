"""Choose when a new daily allowance starts on the local clock."""
from datetime import datetime
import math
import cairo
from gi.repository import Gtk, Gdk
from appearance import IconButton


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


def selector(box, caption, count, selected):
    field = Gtk.ComboBoxText()
    for value in range(count):
        field.append_text(f"{value:02d}")
    field.set_active(selected)
    field.get_accessible().set_name(caption)
    label = Gtk.Label.new_with_mnemonic("_" + caption)
    label.set_mnemonic_widget(field)
    column = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=4)
    column.add(label)
    column.add(field)
    box.add(column)
    return field


class AllowanceButton(IconButton):
    def __init__(self, owner, app):
        super().__init__("Set daily allowance time", self.open)
        self.owner = owner
        self.app = app
        self.picker = None
        icon = Gtk.DrawingArea(width_request=19, height_request=19)
        icon.connect("draw", draw_gear)
        self.add(icon)

    def update(self, data):
        value = data["AllowanceTime"]
        current = "Automatic" if value is None else f"{value // 60:02d}:{value % 60:02d}"
        action = f"Set daily allowance time ({current})"
        self.get_accessible().set_name(action)
        self.set_tooltip_text(action)

    def open(self):
        if self.picker:
            self.picker.present()
            return
        dialog = Gtk.Dialog(title="Daily allowance time", transient_for=self.owner,
                            modal=True, destroy_with_parent=True)
        self.picker = dialog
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
        box.add(Gtk.Label(label="Local time (24-hour clock)"))
        fields = Gtk.Box(spacing=12, halign=Gtk.Align.CENTER, homogeneous=True)
        box.add(fields)
        value = self.app.data["AllowanceTime"]
        initial = value if value is not None else self.app.data["ResetMinute"]
        if initial is None:
            now = datetime.now()
            initial = now.hour * 60 + now.minute
        self.draft = divmod(initial, 60)
        self.hour = selector(fields, "Hour", 24, self.draft[0])
        self.minute = selector(fields, "Minute", 60, self.draft[1])
        self.notice = Gtk.Label(xalign=0, wrap=True, max_width_chars=36, no_show_all=True)
        box.add(self.notice)
        selected = self.automatic if value is None else self.custom
        selected.set_active(True)
        self.custom.connect("toggled", self.choose, fields)
        self.choose(self.custom, fields)
        dialog.show_all()
        selected.grab_focus()

    def choose(self, custom, fields):
        fields.set_sensitive(custom.get_active())
        if custom.get_active():
            self.hour.set_active(self.draft[0])
            self.minute.set_active(self.draft[1])
            self.hint.set_text("Use this local time every day. The weekly reset still takes priority if it comes first.")
        else:
            self.draft = self.hour.get_active(), self.minute.get_active()
            reset = self.app.data["ResetMinute"]
            self.hour.set_active(-1 if reset is None else reset // 60)
            self.minute.set_active(-1 if reset is None else reset % 60)
            self.hint.set_text("Use the weekly reset time once Codex reports it." if reset is None else
                               f"Use the weekly reset time each day ({reset // 60:02d}:{reset % 60:02d} local time).")

    def respond(self, dialog, response):
        if response != Gtk.ResponseType.OK:
            dialog.destroy()
            return
        dialog.set_response_sensitive(Gtk.ResponseType.OK, False)
        value = self.hour.get_active() * 60 + self.minute.get_active()
        self.app.command("allowance", str(value) if self.custom.get_active() else "automatic")

    def saved(self, warning):
        if self.picker and warning:
            self.notice.set_text(warning)
            self.notice.show()
            self.picker.set_response_sensitive(Gtk.ResponseType.OK, True)
        elif self.picker:
            self.picker.destroy()

    def closed(self, dialog):
        self.picker = None
        if self.owner.get_visible():
            self.grab_focus()
