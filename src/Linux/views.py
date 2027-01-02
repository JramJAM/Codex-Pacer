# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""Native GTK dashboard, Compact and Mini views."""
import math
import cairo
from gi.repository import Gtk, Gdk, GLib, Pango
from integration import TITLE
from allowance import SettingsButton, WeeklyReset
from appearance import Appearance, tab_between
from license_view import LicenseView
from placement import clamp


def column(spacing=8):
    return Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=spacing)


def row(*items, equal=False):
    box = Gtk.Box(spacing=8, homogeneous=equal)
    for index, item in enumerate(items):
        box.pack_start(item, equal or index == 0, True, 0)
    return box


def label(text="", style=None, right=False):
    item = Gtk.Label(label=text, xalign=1 if right else 0)
    item.set_line_wrap(True)
    item.set_line_wrap_mode(Pango.WrapMode.WORD_CHAR)
    item.set_max_width_chars(35)
    if style:
        item.get_style_context().add_class(style)
    return item


def button(text, callback):
    item = Gtk.Button.new_with_mnemonic(text)
    item.connect("clicked", lambda _: callback())
    return item


def meter_colors(widget, accent):
    style = widget.get_style_context()
    ink = style.get_color(widget.get_state_flags())
    if accent is None:
        found, accent = style.lookup_color("theme_selected_bg_color")
        if not found:
            accent = ink
    return ink, accent


def sign_color(widget, accent, ink, palette):
    if not palette:
        # System Default and High Contrast follow the active GTK theme.
        style = widget.get_style_context()
        palette = [ink]
        for name in ("theme_selected_fg_color", "theme_bg_color", "theme_fg_color", "theme_base_color"):
            found, value = style.lookup_color(name)
            if found:
                palette.append(value)

    def luminance(c):
        def linear(v):
            return v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4
        return .2126 * linear(c.red) + .7152 * linear(c.green) + .0722 * linear(c.blue)

    background = luminance(accent) + .05

    def contrast(c):
        value = luminance(c) + .05
        return max(value, background) / min(value, background)

    return max(palette, key=contrast)


def draw_plus(button, ctx):
    size = min(button.get_allocated_width(), button.get_allocated_height())
    ink = button.get_style_context().get_color(button.get_state_flags())
    Gdk.cairo_set_source_rgba(ctx, ink)
    ctx.translate(size / 2, size / 2)
    arm = size * .26
    ctx.set_line_width(max(2, size / 8))
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.move_to(-arm, 0)
    ctx.line_to(arm, 0)
    ctx.move_to(0, -arm)
    ctx.line_to(0, arm)
    ctx.stroke()


class Card:
    def __init__(self, compact, app=None):
        self.compact = compact
        self.accent = None
        self.palette = None
        self.fraction = 0
        self.left = label("", "points")
        self.unit = label("", "caption")
        wheel = Gtk.Overlay()
        self.meter = Gtk.DrawingArea()
        # The full card owns pointer input, including the wheel.
        self.meter.set_has_window(False)
        self.meter.connect("draw", self.draw)
        wheel.add(self.meter)
        values = column(0)
        for item in (self.left, self.unit):
            item.set_xalign(.5)
            values.add(item)
        values.set_valign(Gtk.Align.CENTER)
        wheel.add_overlay(values)
        wheel.set_overlay_pass_through(values, True)
        wheel.set_valign(Gtk.Align.CENTER)
        if not compact:
            self.rollover = Gtk.ToggleButton()
            self.rollover.get_style_context().add_class("rollover")
            self.rollover.get_accessible().set_name("Rollover Mode")
            self.rollover.connect_after("draw", draw_plus)
            self.rollover.connect("toggled", self.toggle_rollover, app)
            self.rollover.set_halign(Gtk.Align.START)
            self.rollover.set_valign(Gtk.Align.START)
            wheel.add_overlay(self.rollover)
        self.left.connect("style-updated", self.scale)
        self.scale()
        self.status = label("", "caption", True)
        self.advice = label("", "title-value")
        self.standard_advice = None
        self.goal = label()
        self.detail = label("", "caption")
        content = column(4)
        content.set_valign(Gtk.Align.CENTER)
        if compact:
            content.add(self.status)
        for item in (self.advice, self.goal, self.detail):
            item.set_max_width_chars(22 if compact else 30)
            content.add(item)
        self.box = Gtk.Box(spacing=2 if compact else 12)
        self.box.pack_start(wheel, False, False, 0)
        self.box.pack_start(content, True, True, 0)
        if compact:
            self.advice.connect("style-updated", self.fit_target)

    def scale(self, *_):
        size = self.left.create_pango_layout("−100.0").get_pixel_size()
        side = max(size[0] + 24, size[1] * 4, 100 if self.compact else 122)
        self.meter.set_size_request(side, side)
        # The largest square outside the tip's entire path is about 14.6% of
        # the gauge diameter. Round down and keep focus/hover inside the square.
        if not self.compact:
            corner = min(24, int(side * .14))
            self.rollover.set_size_request(corner, corner)

    def toggle_rollover(self, button, app):
        if not app.updating and button.get_mapped() and button.get_sensitive():
            app.command("rollover" if button.get_active() else "standard")

    def fit_target(self, *_):
        # Preserve the ordinary compact width at large text scales. A fractional
        # stop can need a little tighter spacing than a whole percentage.
        attrs = None
        minimum = -1
        text = self.advice.get_text()
        if self.standard_advice and text != self.standard_advice:
            minimum = self.advice.create_pango_layout(self.standard_advice).get_pixel_size().width
            width = self.advice.create_pango_layout(text).get_pixel_size().width
            available = max(minimum, 288 - self.meter.get_size_request().width,
                            *(line.get_preferred_width()[1] for line in (self.goal, self.detail, self.status)))
            extra = width - available
            if 0 < extra <= width * .06:
                attrs = Pango.AttrList()
                attrs.insert(Pango.attr_letter_spacing_new(-math.ceil(extra * Pango.SCALE / (len(text) - 1))))
        self.advice.set_size_request(minimum, -1)
        self.advice.set_attributes(attrs)

    def draw(self, widget, ctx):
        radius = min(widget.get_allocated_width(), widget.get_allocated_height()) / 2
        tip = max(5, radius / 11)
        track = radius - tip - 1
        if track <= 0:
            return
        ctx.translate(radius, radius)
        ink, accent = meter_colors(widget, self.accent)
        ctx.set_source_rgba(ink.red, ink.green, ink.blue, .25)
        ctx.set_line_width(radius * .08)
        ctx.arc(0, 0, track, 0, math.tau)
        ctx.stroke()
        if not self.fraction:
            return
        start = -math.pi / 2
        end = start + math.tau * max(-1, min(1, self.fraction))
        arc = ctx.arc_negative if self.fraction < 0 else ctx.arc
        arc(0, 0, track, start, end)
        Gdk.cairo_set_source_rgba(ctx, accent)
        ctx.stroke_preserve()
        ctx.set_line_width(1)
        Gdk.cairo_set_source_rgba(ctx, ink)
        ctx.stroke()

        # Translate without rotating so both signs stay upright at any angle.
        ctx.translate(track * math.cos(end), track * math.sin(end))
        ctx.arc(0, 0, tip, 0, math.tau)
        Gdk.cairo_set_source_rgba(ctx, accent)
        ctx.fill_preserve()
        Gdk.cairo_set_source_rgba(ctx, ink)
        ctx.stroke()
        Gdk.cairo_set_source_rgba(ctx, sign_color(widget, accent, ink, self.palette))
        ctx.set_line_width(tip / 3)
        ctx.set_line_cap(cairo.LINE_CAP_ROUND)
        ctx.move_to(-tip / 2, 0)
        ctx.line_to(tip / 2, 0)
        if self.fraction > 0:
            ctx.move_to(0, -tip / 2)
            ctx.line_to(0, tip / 2)
        ctx.stroke()

    def update(self, data, roles):
        t = data["Texts"]
        changed = t["Advice"] != self.advice.get_text() or self.standard_advice != data["StandardAdvice"]
        if not self.compact:
            available = data["CanRollover"]
            self.rollover.set_visible(available)
            self.rollover.set_can_focus(available)
            self.rollover.set_sensitive(available)
            self.rollover.set_active(available and data["Rollover"])
            state = "On" if self.rollover.get_active() else "Off"
            hint = f"Rollover Mode ({state}) — Make unused points from earlier days available today."
            self.rollover.set_tooltip_text(hint)
            self.rollover.get_accessible().set_description(hint)
        self.fraction = data["Fraction"]
        self.accent = None
        self.palette = None
        if roles:
            palette = dict.fromkeys(roles.values())
            for value in palette:
                palette[value] = Gdk.RGBA()
                palette[value].parse(value)
            self.accent = palette[roles["graphicAccent"]]
            self.palette = palette.values()
        self.meter.queue_draw()
        for item, key in ((self.left, "Left"), (self.unit, "Unit"), (self.status, "Status"),
                          (self.advice, "Advice"), (self.goal, "Goal"),
                          (self.detail, "CompactSummary" if self.compact else "Spent")):
            text = t["CompactGoal"] if self.compact and key == "Goal" and "CompactGoal" in t else t[key]
            item.set_text(text)
            item.set_visible(bool(t[key]))
        if self.compact and changed:
            self.standard_advice = data["StandardAdvice"]
            self.fit_target()


def draw_return(widget, ctx):
    ink = widget.get_style_context().get_color(widget.get_state_flags())
    Gdk.cairo_set_source_rgba(ctx, ink)
    ctx.translate(widget.get_allocated_width() / 2 - 8, widget.get_allocated_height() / 2 - 8)
    ctx.set_line_width(1.8)
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.move_to(6, 1.5)
    ctx.line_to(1.5, 6)
    ctx.line_to(6, 10.5)
    ctx.move_to(2, 6)
    ctx.arc(9, 11, 5, -math.pi / 2, 0)
    ctx.line_to(14, 14)
    ctx.stroke()


class Widget(Gtk.ApplicationWindow):
    def __init__(self, app):
        super().__init__(application=app, title=TITLE)
        self.locked = False
        self.mini = False
        self.set_decorated(False)
        visual = self.get_screen().get_rgba_visual()
        if visual:
            self.set_visual(visual)
            self.get_style_context().add_class("widget-window")
        self.set_resizable(False)
        self.card = Card(True)
        # Leave 288 pixels for the meter and text, plus their two-pixel gap.
        self.card.box.set_size_request(290, -1)
        self.notice = label()
        self.notice.set_max_width_chars(22)
        self.details = self.card.detail.get_parent()
        self.details.add(self.notice)
        self.switch = Gtk.Button()
        self.switch.add(self.card.box)
        self.switch.get_style_context().add_class("card")
        # Give the return button its own input window outside the drag/switch target.
        overlay = Gtk.Overlay()
        overlay.add(self.switch)
        self.add(overlay)
        self.card.status.set_margin_end(28)
        self.back = Gtk.Button()
        self.back.get_style_context().add_class("return-button")
        self.back.get_accessible().set_name("Return to dashboard")
        self.back.set_tooltip_text("Return to dashboard (Esc)")
        self.back.connect("clicked", lambda _: None if self.locked else app.select(False))
        arrow = Gtk.DrawingArea(width_request=16, height_request=16)
        arrow.connect("draw", draw_return)
        self.back.add(arrow)
        overlay.add_overlay(self.back)
        self.connect("focus", tab_between, self, self.switch, self.back)
        overlay.connect("get-child-position", self.position_return)
        self.start = None
        self.switch.connect("clicked", lambda _: None if self.locked else app.change_mode(not app.data["Weekly"]))
        self.switch.add_events(Gdk.EventMask.POINTER_MOTION_MASK)
        self.switch.connect("button-press-event", self.press)
        self.switch.connect("motion-notify-event", self.motion)
        self.switch.connect("button-release-event", self.release)
        self.connect("size-allocate", self.shape)
        self.connect("map", lambda w: self.shape(w, w.get_allocation()))
        overlay.show_all()

    def set_mini(self, mini):
        if self.mini == mini:
            return
        self.mini = mini
        self.start = None
        style = self.switch.get_style_context()
        if mini:
            style.add_class("mini")
        else:
            style.remove_class("mini")
        self.details.set_visible(not mini)
        self.card.box.set_size_request(-1 if mini else 290, -1)
        self.back.set_visible(not mini and not self.locked)

    def set_locked(self, locked):
        if locked == self.locked:
            return
        self.locked = locked
        self.start = None
        self.set_accept_focus(not locked)
        self.set_focus_on_map(not locked)
        self.switch.set_can_focus(not locked)
        self.back.set_visible(not locked and not self.mini)
        if locked:
            self.set_focus(None)
        elif self.get_mapped():
            self.switch.grab_focus()
        self.shape(self, self.get_allocation())

    def position_return(self, overlay, button, area):
        status = self.card.status.get_allocation()
        size = button.get_preferred_size()[1]
        area.x = status.x + status.width + 6
        area.y = status.y + (status.height - size.height) // 2
        area.width, area.height = size.width, size.height
        return True

    def shape(self, window, size):
        if not self.get_realized():
            return
        region = cairo.Region()
        r = min(size.width, size.height) // 2
        if not self.mini:
            r = min(12, r)
        for y in range(r):
            inset = round(r - math.sqrt(r*r - (r-y-.5)**2))
            for top in (y, size.height-1-y):
                region.union(cairo.RectangleInt(inset, top, size.width-2*inset, 1))
        region.union(cairo.RectangleInt(0, r, size.width, size.height-2*r))
        self.get_window().shape_combine_region(region, 0, 0)
        # Keep the painted outline intact. An empty native input region lets
        # the window system route input to other applications underneath.
        self.get_window().input_shape_combine_region(cairo.Region() if self.locked else region, 0, 0)

    def press(self, widget, event):
        if self.locked:
            return True
        if event.button != 1:
            return False
        if event.type == Gdk.EventType.BUTTON_PRESS:
            widget.grab_focus()
            self.start = int(event.x_root), int(event.y_root), event.time
        return True

    def motion(self, widget, event):
        if self.locked:
            return True
        if self.start and event.state & Gdk.ModifierType.BUTTON1_MASK:
            x, y, stamp = self.start
            if widget.drag_check_threshold(x, y, int(event.x_root), int(event.y_root)):
                self.start = None
                self.begin_move_drag(1, x, y, stamp)
                return True
        return False

    def release(self, widget, event):
        if self.locked:
            return True
        if event.button != 1:
            return False
        if self.start:
            x, y, _ = self.start
            self.start = None
            if not widget.drag_check_threshold(x, y, int(event.x_root), int(event.y_root)):
                widget.clicked()
        return True

    def update(self, data, roles, notice):
        self.card.update(data, roles)
        self.notice.set_text(notice)
        self.notice.set_visible(bool(notice))
        mode = "Mini" if self.mini else "Compact"
        action = (f"{mode} Mode locked" if self.locked else
                  "Switch to " + ("Daily Allowance" if data["Weekly"] else "Weekly Pace"))
        self.switch.set_tooltip_text(None if self.locked else action)
        self.switch.get_accessible().set_description(
            "Use the tray menu or launch Pacer again to unlock." if self.locked else
            "Drag to move. Press Escape for the full dashboard or F5 to refresh.")
        t = data["Texts"]
        self.switch.get_accessible().set_name(". ".join(
            (action, data["Hint"], t["Advice"], t["Goal"], t["CompactSummary"], t["Status"], notice)))


class Dashboard(Gtk.ApplicationWindow):
    def __init__(self, app):
        super().__init__(application=app, title=TITLE)
        self.set_resizable(False)
        scroll = Gtk.ScrolledWindow()
        self.add(scroll)
        main = column(12)
        main.set_border_width(16)
        scroll.add(main)
        self.license_view = LicenseView(self, scroll.get_child())
        self.labels = {name: label() for name in
                       ("Days", "Weekly", "Reset", "NextLabel", "Next", "Notice", "Forecast")}
        self.heading = label("", "title-value")
        self.remaining = self.target = 0
        self.refresh = button("_Refresh", app.refresh)
        self.mini = button("_Mini", lambda: self.compact_clicked(True))
        self.compact = button("_Compact", lambda: self.compact_clicked(False))
        modes = Gtk.Box(valign=Gtk.Align.CENTER)
        modes.get_style_context().add_class(Gtk.STYLE_CLASS_LINKED)
        modes.get_style_context().add_class("card-modes")
        for item, name in ((self.mini, "Mini"), (self.compact, "Compact")):
            item.connect("style-updated", self.size_compact_label, name)
            item.connect("button-press-event", self.compact_menu)
            modes.add(item)
        self.set_independent(False)
        self.refresh.set_valign(Gtk.Align.CENTER)
        main.add(row(self.heading, modes, self.refresh))
        self.daily = Gtk.RadioButton.new_with_label(None, "Daily Allowance")
        # Native GTK tooltips handle hover. A non-modal popover also works
        # with keyboard focus when the pointer is outside the dashboard.
        self.daily_tip = Gtk.Popover.new(self.daily)
        self.daily_tip.set_modal(False)
        self.daily_tip.set_can_focus(False)
        self.daily_tip.set_position(Gtk.PositionType.BOTTOM)
        self.daily_tip.connect("map", lambda tip: tip.get_window().set_pass_through(True))
        self.daily_tip.add(Gtk.Label(margin=6))
        self.daily_tip.get_child().show()
        self.daily_tip_timer = 0
        self.daily.connect("notify::has-focus", self.daily_focus)
        self.connect("notify::focus-visible", self.daily_focus)
        self.daily.connect("enter-notify-event", self.hide_daily_tip)
        self.daily.connect("unmap", self.hide_daily_tip)
        self.weekly = Gtk.RadioButton.new_with_label_from_widget(self.daily, "Weekly Pace")
        self.weekly.connect("toggled", lambda item: app.change_mode(item.get_active()))
        main.add(row(self.daily, self.weekly, equal=True))
        self.card = Card(False, app)
        main.add(self.card.box)
        main.add(self.labels["Forecast"])
        main.add(Gtk.Separator())
        main.add(row(label("Weekly limit remaining"), self.labels["Days"], self.labels["Weekly"]))
        self.track = Gtk.DrawingArea(height_request=14)
        self.track.connect("draw", self.bar)
        main.add(self.track)
        main.add(row(self.labels["NextLabel"], self.labels["Next"]))
        self.reset = WeeklyReset(app, label("Weekly reset"))
        main.add(row(self.reset, self.labels["Reset"]))
        main.add(Gtk.Separator())
        settings = Gtk.Box(spacing=6)
        self.settings = SettingsButton(self, app)
        self.theme = Appearance(self, app)
        settings.add(self.settings)
        settings.add(self.theme)
        main.add(row(label("Settings"), settings))
        self.points = Gtk.CheckButton(label="Show points on tray icon")
        self.points.connect("toggled", lambda w: app.command("points" if w.get_active() else "clock"))
        main.add(self.points)
        main.add(self.labels["Notice"])
        self.hide_button = button("_Hide", app.dismiss)
        # Keep the checking and updated states on one line at large text scales.
        self.card.status.set_line_wrap(False)
        self.card.status.set_ellipsize(Pango.EllipsizeMode.END)
        main.add(row(self.card.status, self.hide_button, button("_Quit", app.quit)))
        self.fit_pending = False
        scroll.connect("size-allocate", self.schedule_fit)
        main.connect("size-allocate", self.schedule_fit)
        self.labels["Days"].connect("style-updated", self.schedule_fit)
        scroll.show_all()

    def compact_clicked(self, mini):
        active, state = Gtk.get_current_event_state()
        self.get_application().compact_action(active and bool(state & Gdk.ModifierType.SHIFT_MASK), mini)

    def compact_menu(self, item, event):
        app = self.get_application()
        mini = item == self.mini
        if event.button != 3 or not app.independent or app.widget.mini != mini:
            return False
        # Only X11 supplies desktop coordinates. Capture the monitor before
        # opening the menu, while the pointer is still over the Close button.
        area = None
        if app.tray.x11:
            monitor = self.get_display().get_monitor_at_point(math.floor(event.x_root), math.floor(event.y_root))
            area = monitor.get_workarea()
        menu = Gtk.Menu()
        menu.attach_to_widget(item, None)
        action = Gtk.MenuItem.new_with_label("Bring to Center")
        action.connect("activate", lambda _: app.center_compact(mini, area))
        menu.append(action)
        menu.connect("selection-done", lambda popup: popup.destroy())
        menu.show_all()
        menu.popup_at_pointer(event)
        return True

    @staticmethod
    def size_compact_label(item, name):
        # Reserve the wider caption in the current font, so a change never
        # displaces the heading or the refresh button.
        caption = item.get_child()
        width = caption.create_pango_layout("Close " + name).get_pixel_size().width
        caption.set_size_request(width, -1)

    def set_independent(self, opened, mini=False):
        active = self.mini if mini else self.compact
        for item, mode in ((self.mini, "Mini"), (self.compact, "Compact")):
            close = opened and item == active
            name = f"Close {mode} Window" if close else f"{mode} Mode"
            if close:
                hint = name
            elif opened:
                hint = f"Switch the separate window to {mode} Mode."
            else:
                hint = (f"{mode} Mode replaces the dashboard. Shift-click or press Shift+Enter "
                        "to keep both windows open.")
            item.set_label(("Close " if close else "") + "_" + mode)
            item.get_accessible().set_name(name)
            item.get_accessible().set_description(hint)
            item.set_tooltip_text(hint)
            self.size_compact_label(item, mode)

    def daily_focus(self, *_):
        if not self.daily.has_visible_focus():
            self.hide_daily_tip()
        elif not self.daily_tip.get_visible():
            self.daily_tip.show()
            self.daily_tip_timer = GLib.timeout_add_seconds(8, self.hide_daily_tip)

    def hide_daily_tip(self, *_):
        if self.daily_tip_timer:
            GLib.source_remove(self.daily_tip_timer)
            self.daily_tip_timer = 0
        self.daily_tip.hide()

    def schedule_fit(self, *_):
        # Let GTK finish allocating the viewport before updating its request.
        if not self.fit_pending:
            self.fit_pending = True
            GLib.idle_add(self.fit_content)

    def fit_content(self, area=None):
        self.fit_pending = False
        scroll = self.get_child()
        viewport = scroll.get_child()
        main = viewport.get_child()
        frame = extra = gutter = 0
        if area is None:
            if not self.get_mapped():
                return
            area = self.get_display().get_monitor_at_window(self.get_window()).get_workarea()
            frame = max(0, self.get_window().get_frame_extents().height - self.get_size().height)
            extra = scroll.get_allocated_height() - viewport.get_allocated_height()
            gutter = scroll.get_allocated_width() - viewport.get_allocated_width()

        # These labels share a font. Hidden labels miss GTK font changes in Daily Allowance.
        forecast = self.labels["Forecast"]
        sample = forecast if forecast.get_visible() else self.labels["Days"]
        layout = sample.create_pango_layout(self.forecast_sample)
        width = layout.get_pixel_size().width + 2 * main.get_border_width()
        minimum = main.get_preferred_width()[0]
        width = min(max(1, area.width - gutter), max(width, minimum))
        required = main.get_preferred_height_for_width(width)[0]
        height = min(required, max(1, area.height - frame - extra))
        # Without overlay scrolling GTK reserves both scrollbar gutters even
        # when nothing scrolls. Only request bars for axes that overflow.
        horizontal = width < minimum
        scroll.set_policy(Gtk.PolicyType.AUTOMATIC if horizontal else Gtk.PolicyType.EXTERNAL,
                          Gtk.PolicyType.AUTOMATIC if height < required else Gtk.PolicyType.EXTERNAL)
        if (width, height) == (scroll.get_min_content_width(), scroll.get_min_content_height()):
            return
        scroll.set_min_content_width(width)
        scroll.set_min_content_height(height)
        if self.get_mapped() and "X11" in type(self.get_display()).__name__:
            position = self.get_position()
            target = clamp(*position, width + gutter, height + frame + extra, area)
            if target != position:
                self.move(*target)

    def bar(self, widget, ctx):
        width, height = widget.get_allocated_width(), widget.get_allocated_height()
        ink, accent = meter_colors(widget, self.card.accent)
        ctx.set_source_rgba(ink.red, ink.green, ink.blue, .22)
        ctx.paint()
        Gdk.cairo_set_source_rgba(ctx, accent)
        ctx.rectangle(0, 2, self.remaining * width / 100, height-4)
        ctx.fill()
        if self.target:
            Gdk.cairo_set_source_rgba(ctx, ink)
            ctx.rectangle(min(width-3, self.target * width / 100), 0, 3, height)
            ctx.fill()

    def update(self, data, roles, notice):
        self.forecast_sample = data["ForecastSample"]
        hint = data["DailyHint"]
        if hint != self.daily.get_tooltip_text():
            self.daily.set_tooltip_text(hint)
            self.daily.get_accessible().set_description(hint)
            self.daily_tip.get_child().set_text(hint)
        self.card.update(data, roles)
        self.card.status.set_tooltip_text(data["Texts"]["Status"])
        self.remaining, self.target = data["Remaining"], data["Target"]
        self.track.queue_draw()
        self.track.get_accessible().set_name(data["Texts"]["Weekly"] + " remaining")
        t = dict(data["Texts"], Notice=notice)
        t["Forecast"] = t["ForecastLead"] + t["ForecastResult"]
        for name, item in self.labels.items():
            item.set_text(t[name])
            item.set_visible(bool(t[name]))
        self.settings.update(data)
        self.heading.set_text(t["Heading"])
        self.refresh.set_sensitive(not data["Checking"])
        (self.weekly if data["Weekly"] else self.daily).set_active(True)
        self.points.set_active(data["ShowPoints"])
        self.theme.update(data["Theme"])
