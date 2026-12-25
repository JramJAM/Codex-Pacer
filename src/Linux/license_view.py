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
        # Use the existing viewport's implicit button grab. No extra widget,
        # focus target or input window is needed in the dashboard margin.
        viewport.add_events(Gdk.EventMask.BUTTON_PRESS_MASK | Gdk.EventMask.BUTTON_RELEASE_MASK |
                            Gdk.EventMask.BUTTON1_MOTION_MASK | Gdk.EventMask.LEAVE_NOTIFY_MASK)
        viewport.connect("button-press-event", self.press)
        viewport.connect("motion-notify-event", self.motion)
        viewport.connect("button-release-event", self.release)
        for signal in ("leave-notify-event", "grab-broken-event", "grab-notify", "unmap"):
            viewport.connect(signal, self.cancel)
        for signal in ("focus-out-event", "key-press-event", "key-release-event", "grab-broken-event"):
            owner.connect(signal, self.cancel)
        viewport.get_hadjustment().connect("value-changed", self.cancel)
        viewport.get_vadjustment().connect("value-changed", self.cancel)

    def cancel(self, *_):
        if self.start:
            window, compressed, _, _ = self.start
            window.set_event_compression(compressed)
            self.start = None
        return False

    @staticmethod
    def inside(viewport, event, held):
        # Ignore Caps Lock and the conventional Num Lock mask.
        mod = Gdk.ModifierType
        expected = mod.SHIFT_MASK | (mod.BUTTON1_MASK if held else 0)
        if event.state & ~(mod.LOCK_MASK | mod.MOD2_MASK) != expected:
            return False
        if event.window != viewport.get_bin_window() or event.get_pointer_emulated():
            return False
        device = event.get_source_device() or event.get_device()
        if not device or device.get_source() not in (Gdk.InputSource.MOUSE, Gdk.InputSource.TOUCHPAD,
                                                     Gdk.InputSource.TRACKPOINT):
            return False
        # The bin moves as the viewport scrolls. Anchor to the client corner
        # and reject content if both axes have scrolled past the blank margin.
        border = viewport.get_child().get_border_width()
        if event.x >= border and event.y >= border:
            return False
        dx, dy = event.window.get_position()
        return 2 <= event.x + dx < 10 and 2 <= event.y + dy < 10

    def press(self, viewport, event):
        self.cancel()
        if (self.dialog is None and event.type == Gdk.EventType.BUTTON_PRESS
                and event.button == 1 and self.inside(viewport, event, False)):
            self.start = (event.window, event.window.get_event_compression(), int(event.x), int(event.y))
            event.window.set_event_compression(False)
            return True
        return False

    def motion(self, viewport, event):
        if self.start:
            _, _, x, y = self.start
            if (not self.inside(viewport, event, True)
                    or viewport.drag_check_threshold(x, y, int(event.x), int(event.y))):
                self.cancel()
        return False

    def release(self, viewport, event):
        self.motion(viewport, event)
        activate = self.start is not None and event.button == 1
        self.cancel()
        if activate:
            self.open()
        return activate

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
