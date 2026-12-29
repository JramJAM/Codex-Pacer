# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""Dashboard pointer handling and the offline license viewer."""
from pathlib import Path

from gi.repository import Gdk, Gtk
from integration import TITLE


class LicenseView:
    def __init__(self, owner, viewport):
        self.owner = owner
        self.start = self.dialog = None
        # Capture before descendants, including controls scrolled under the
        # corner. GTK reports gesture coordinates in the fixed client widget.
        self.click = Gtk.GestureMultiPress.new(owner.get_child())
        self.click.set_propagation_phase(Gtk.PropagationPhase.CAPTURE)
        self.click.set_button(1)
        self.click.connect("pressed", self.press)
        self.click.connect("update", self.motion)
        self.click.connect("released", self.release)
        self.click.connect("cancel", self.cancel)
        for signal in ("leave-notify-event", "grab-broken-event", "grab-notify", "unmap"):
            viewport.connect(signal, self.cancel)
        for signal in ("focus-out-event", "key-release-event", "grab-broken-event"):
            owner.connect(signal, self.cancel)
        owner.connect("key-press-event", self.key_press)
        viewport.get_hadjustment().connect("value-changed", self.cancel)
        viewport.get_vadjustment().connect("value-changed", self.cancel)

    def key_press(self, owner, event):
        if event.keyval not in (Gdk.KEY_Shift_L, Gdk.KEY_Shift_R):
            self.cancel()
        return False

    def cancel(self, *_):
        if self.start:
            window, compressed, _, _ = self.start
            window.set_event_compression(compressed)
            self.start = None
        return False

    @staticmethod
    def inside(event, x, y, held):
        if not event or not (0 <= x < 8 and 0 <= y < 8) or event.get_pointer_emulated():
            return False
        # Ignore Caps Lock and the conventional Num Lock mask.
        mod = Gdk.ModifierType
        expected = mod.SHIFT_MASK | (mod.BUTTON1_MASK if held else 0)
        if event.state & ~(mod.LOCK_MASK | mod.MOD2_MASK) != expected:
            return False
        device = event.get_source_device() or event.get_device()
        return device and device.get_source() in (Gdk.InputSource.MOUSE, Gdk.InputSource.TOUCHPAD,
                                                  Gdk.InputSource.TRACKPOINT)

    def press(self, gesture, count, x, y):
        self.cancel()
        event = gesture.get_last_event(None)
        if self.dialog is None and self.inside(event, x, y, False):
            gesture.set_state(Gtk.EventSequenceState.CLAIMED)
            self.start = (event.window, event.window.get_event_compression(), int(x), int(y))
            event.window.set_event_compression(False)

    def motion(self, gesture, sequence):
        if self.start:
            valid, x, y = gesture.get_point(sequence)
            _, _, left, top = self.start
            if (not valid or not self.inside(gesture.get_last_event(sequence), x, y, True)
                    or self.owner.drag_check_threshold(left, top, int(x), int(y))):
                self.cancel()

    def release(self, gesture, count, x, y):
        if self.start:
            _, _, left, top = self.start
            self.cancel()
            if (self.inside(gesture.get_last_event(None), x, y, True)
                    and not self.owner.drag_check_threshold(left, top, int(x), int(y))):
                self.open()

    def open(self):
        if self.dialog:
            self.dialog.present()
            return
        try:
            text = (Path(__file__).resolve().parents[1] / "LICENSE").read_text(encoding="utf-8")
        except (OSError, UnicodeError):
            text = "Could not read app/LICENSE. Extract the complete download again."
        dialog = Gtk.Dialog(title=TITLE + " — License", transient_for=self.owner,
                            modal=True, resizable=True, destroy_with_parent=True)
        self.owner.get_application().style.dim_parent(dialog)
        self.dialog = dialog
        dialog.set_position(Gtk.WindowPosition.CENTER_ON_PARENT)
        area = self.owner.get_display().get_monitor_at_window(self.owner.get_window()).get_workarea()
        width, height = int(area.width * .95), int(area.height * .9)
        dialog.set_default_size(min(646, width), min(520, height))
        dialog.set_size_request(min(380, width), min(300, height))
        dialog.connect("response", lambda *_: dialog.destroy())
        dialog.connect("destroy", lambda *_: setattr(self, "dialog", None))
        close = dialog.add_button("_Close", Gtk.ResponseType.CLOSE)
        box = dialog.get_content_area()
        box.set_border_width(16)
        box.set_spacing(8)
        heading = Gtk.Label(label="MIT + Commons Clause", xalign=0, wrap=True)
        heading.get_style_context().add_class("title-value")
        box.add(heading)
        scroll = Gtk.ScrolledWindow()
        scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        box.pack_start(scroll, True, True, 0)
        view = Gtk.TextView(editable=False, wrap_mode=Gtk.WrapMode.WORD_CHAR,
                            top_margin=8, bottom_margin=8, left_margin=8, right_margin=8)
        view.get_accessible().set_name("License")
        view.get_style_context().add_class("license-view")
        buffer = view.get_buffer()
        buffer.set_text(text)
        buffer.place_cursor(buffer.get_start_iter())
        scroll.add(view)
        dialog.set_focus(close)
        dialog.show_all()
