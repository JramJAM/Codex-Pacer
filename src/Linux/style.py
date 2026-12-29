# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""GTK owns the system appearance. Custom colors come from the shared catalog."""
from gi.repository import Gtk, Gdk, Gio

BASE = """
.title-value { font-size: 135%; font-weight: bold; }
.points { font-size: 155%; font-weight: bold; }
.caption { font-size: 92%; }
.card { border-radius: 12px; padding: 10px 5px 10px 3px; transition: none; }
.card:focus { outline-offset: -4px; }
.card.mini {
 min-width: 0; min-height: 0; margin: 0; padding: 0; border: none;
 border-radius: 50%; box-shadow: none;
}
.card-modes button { padding-left: 5px; padding-right: 5px; }
.return-button { min-width: 24px; min-height: 24px; padding: 0; }
button.rollover {
 min-width: 0; min-height: 0; margin: 0; padding: 0; border: none; border-radius: 4px;
 background: transparent; color: @theme_fg_color; box-shadow: none; transition: none;
}
button.rollover:hover { background-color: alpha(@theme_fg_color, .14); }
button.rollover:checked { background-color: @theme_selected_bg_color; color: @theme_selected_fg_color; }
button.rollover:checked:hover { box-shadow: inset 0 0 0 1px currentColor; }
button.rollover:focus { outline: 1px solid currentColor; outline-offset: -2px; }
button.reset-day { padding: 6px; border-radius: 5px; }
button.reset-day:hover { border-color: currentColor; }
button.reset-day:checked { box-shadow: inset 0 0 0 2px currentColor; }
button.reset-day:focus { outline: 1px dashed currentColor; outline-offset: -5px; }
.appearance-button { min-width: 24px; padding: 4px; font-size: 125%; }
.theme-name { font-weight: bold; font-size: 108%; }
.themes { background: transparent; }
.theme-item { border: 1px solid alpha(currentColor, .35); border-radius: 8px; padding: 8px; }
.themes .theme-variant { padding: 2px 6px; font-size: 90%; }
.themes .theme-card {
 transition: none; padding: 11px; border-radius: 12px; border: 1px solid alpha(currentColor, .35);
}
.themes button:hover { border-color: currentColor; }
.themes .theme-card:checked { padding: 9px; border: 3px solid currentColor; }
.themes button:focus { outline: 1px dashed currentColor; outline-offset: -6px; }
.theme-badge { font-size: 85%; padding: 1px 6px; border-radius: 5px; border: 1px solid alpha(currentColor, .35); }
.theme-check { border-radius: 50%; border: 1px solid currentColor; font-weight: bold; }
"""

CUSTOM = """
window, headerbar, .background { background: %(appBackground)s; color: %(primaryText)s; text-shadow: none; }
menu, popover, window.dialog, window.messagedialog {
 background: %(elevatedSurface)s; color: %(dialogText)s; border-color: %(decorativeBorder)s;
}
separator { background: %(decorativeBorder)s; }
scrollbar, scrollbar trough { background: %(surface)s; }
scrollbar slider { background: %(graphicAccent)s; }
label { color: inherit; }
textview.license-view, textview.license-view text {
 background-color: %(inputBackground)s; color: %(inputText)s; caret-color: %(inputText)s;
}
textview.license-view text selection {
 background-color: %(selectedBackground)s; color: %(selectedForeground)s;
}
entry {
 background: %(inputBackground)s; color: %(inputText)s; caret-color: %(inputText)s;
 border-color: %(inputBorder)s; box-shadow: none;
}
.reset-dialog headerbar {
 background: %(appBackground)s; color: %(primaryText)s; text-shadow: none;
}
.reset-dialog button { transition: none; }
.settings-scale trough { background: %(inputBackground)s; border-color: %(controlBorder)s; }
.settings-scale highlight { background: %(primaryAction)s; border-color: %(controlBorder)s; }
.settings-scale slider { background: %(primaryAction)s; border-color: %(controlBorder)s; }
.settings-scale slider:hover { background: %(primaryHover)s; }
.settings-scale slider:active { background: %(primaryPressed)s; }
entry:hover, entry:focus { border-color: %(focusIndicator)s; }
button, checkbutton, radiobutton, modelbutton, menuitem {
 background-image: none; background-color: %(secondaryAction)s; color: %(onSecondaryAction)s;
 border-color: %(controlBorder)s; box-shadow: none; text-shadow: none;
}
.card { background-color: %(surface)s; color: %(surfaceText)s; border-color: %(decorativeBorder)s; }
button.rollover { color: %(primaryText)s; }
button.rollover:hover { background-color: alpha(%(primaryText)s, .14); color: %(primaryText)s; }
button.rollover:checked { background-color: %(selectedBackground)s; color: %(selectedForeground)s; }
button.suggested-action { background: %(primaryAction)s; color: %(onPrimaryAction)s; }
button:hover {
 background-color: %(alternateSurface)s; color: %(alternateText)s; border-color: %(selectedBorder)s;
}
menuitem:hover, modelbutton:hover, checkbutton:hover, radiobutton:hover, button.suggested-action:hover {
 background-color: %(primaryHover)s; color: %(onPrimaryHover)s;
}
button:active, button.suggested-action:active { background-color: %(primaryPressed)s; color: %(onPrimaryPressed)s; }
button:checked, check:checked, radio:checked, selection {
 background-image: none; background-color: %(selectedBackground)s; color: %(selectedForeground)s;
 border-color: %(selectedBorder)s;
}
.themes .theme-card, .themes .theme-card:checked, .theme-item {
 background: %(surface)s; color: %(surfaceText)s; border-color: %(decorativeBorder)s;
}
.themes button .caption, .themes .theme-badge { color: %(secondaryText)s; }
.themes .theme-card:hover, .themes .theme-card:checked { border-color: %(selectedBorder)s; }
.themes .theme-card:checked .theme-check { background: %(surfaceText)s; color: %(surface)s; }
.themes button:disabled { color: %(disabledText)s; border-style: dashed; }
*:focus { outline: 2px solid %(focusIndicator)s; outline-offset: -2px; }
*:disabled, button:disabled, checkbutton:disabled, radiobutton:disabled, menuitem:disabled {
 background: %(surface)s; color: %(disabledText)s;
}
"""

WINDOW = """
window.widget-window { background: transparent; box-shadow: none; }
window.widget-window decoration { box-shadow: none; }
"""

FADE_MS = 200
FADE = """
window, window.background, window headerbar, window button, window .theme-card,
window entry, window textview text, window .theme-item, window .theme-check,
window scrollbar, window scrollbar trough, window scrollbar slider, window separator, window scale slider {
 transition-property: color, background-color, background-image, border-color, box-shadow;
 transition-duration: %dms;
 transition-timing-function: ease-out;
}
""" % FADE_MS


def readable(colors):
    """Keep the app usable with low-contrast imports without changing the sample or file."""
    def luminance(value):
        channels = [c / 255 for c in bytes.fromhex(value[1:])]
        r, g, b = [c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in channels]
        return .2126 * r + .7152 * g + .0722 * b + .05

    def ink(foreground, background, minimum=4.5):
        fg, bg = luminance(colors[foreground]), luminance(colors[background])
        if max(fg, bg) / min(fg, bg) >= minimum:
            return colors[foreground]
        return "#000000" if bg / .05 >= 4.5 else "#FFFFFF"

    result = dict(colors)
    result["surfaceText"] = ink("primaryText", "surface")
    result["alternateText"] = ink("primaryText", "alternateSurface")
    result["dialogText"] = ink("primaryText", "elevatedSurface")
    for key, background in (("primaryText", "appBackground"), ("secondaryText", "surface"),
                            ("disabledText", "surface"), ("inputText", "inputBackground"),
                            ("selectedForeground", "selectedBackground"), ("onPrimaryAction", "primaryAction"),
                            ("onPrimaryHover", "primaryHover"), ("onPrimaryPressed", "primaryPressed"),
                            ("onSecondaryAction", "secondaryAction")):
        result[key] = ink(key, background)
    result["focusIndicator"] = ink("focusIndicator", "appBackground", 3)
    result["selectedBorder"] = ink("selectedBorder", "surface", 3)
    result["graphicAccent"] = ink("graphicAccent", "surface", 3)
    return result


class Style:
    def __init__(self, themes, redraw):
        self.themes = {item["Key"]: item for item in themes}
        self.current = "system"
        self.contrast = self.dark = False
        self.desktop_mode = self.fallback = self.roles = None
        self.probe = Gtk.Label()
        self.redraw = redraw
        self.settings = Gtk.Settings.get_default()
        self.screen = Gdk.Screen.get_default()
        self.provider = Gtk.CssProvider()
        self.fade = Gtk.CssProvider()
        self.fade.load_from_data(FADE.encode())
        self.toggle = None
        self.fade_tick = 0
        Gtk.StyleContext.add_provider_for_screen(self.screen, self.provider, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.settings.connect("notify::gtk-theme-name", lambda *_: self.apply(self.current))
        self.settings.connect("notify::gtk-enable-animations", lambda *_: self.stop_fade())
        source = Gio.SettingsSchemaSource.get_default()
        schema = source.lookup("org.gnome.desktop.interface", True) if source else None
        self.desktop = Gio.Settings.new(schema.get_id()) if schema and schema.has_key("color-scheme") else None
        if self.desktop:
            self.desktop.connect("changed::color-scheme", lambda *_: self.apply(self.current))

    def bind_toggle(self, toggle):
        self.toggle = toggle
        toggle.connect("unmap", self.stop_fade)

    def begin_fade(self):
        if not self.toggle or not self.toggle.get_mapped():
            return
        # GTK retargets running CSS transitions. Keep the provider through
        # the last change's full duration, starting at its first drawn frame.
        self.fade_start = None
        if not self.fade_tick:
            Gtk.StyleContext.add_provider_for_screen(self.screen, self.fade,
                                                     Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION + 1)
            self.fade_tick = self.toggle.add_tick_callback(self.fade_frame)

    def fade_frame(self, widget, clock):
        now = clock.get_frame_time()
        if self.fade_start is None:
            self.fade_start = now
        if now - self.fade_start < FADE_MS * 1000:
            return True
        self.fade_tick = 0
        Gtk.StyleContext.remove_provider_for_screen(self.screen, self.fade)
        return False

    def stop_fade(self, *_):
        if self.fade_tick:
            self.toggle.remove_tick_callback(self.fade_tick)
            self.fade_tick = 0
            Gtk.StyleContext.remove_provider_for_screen(self.screen, self.fade)

    def is_dark(self):
        found, bg = self.probe.get_style_context().lookup_color("theme_bg_color")
        return found and .299 * bg.red + .587 * bg.green + .114 * bg.blue < .5

    def apply(self, name, animate=False):
        self.current = name
        self.contrast = "highcontrast" in self.settings.props.gtk_theme_name.lower().replace("-", "")
        if self.contrast or not self.settings.props.gtk_enable_animations:
            self.stop_fade()
        elif animate:
            self.begin_fade()
        if self.fallback:
            Gtk.StyleContext.remove_provider_for_screen(self.screen, self.fallback)
            self.fallback = None
        scheme = self.desktop.get_string("color-scheme") if self.desktop else None
        if not self.contrast and scheme in ("prefer-dark", "prefer-light"):
            self.settings.props.gtk_application_prefer_dark_theme = scheme == "prefer-dark"
        else:
            self.settings.reset_property("gtk-application-prefer-dark-theme")
        self.dark = self.is_dark()
        self.desktop_mode = "dark" if self.dark else "light"
        theme = self.themes.get(name) if not self.contrast else None
        if not self.contrast and (theme or name in ("light", "dark")):
            self.dark = theme["Dark"] if theme else name == "dark"
            self.settings.props.gtk_application_prefer_dark_theme = self.dark
            if self.is_dark() != self.dark:
                # The desktop can pin a single variant at SETTINGS priority.
                # Override that choice while preserving higher priority user CSS.
                self.fallback = Gtk.CssProvider.get_named("Adwaita", "dark" if self.dark else None)
                Gtk.StyleContext.add_provider_for_screen(self.screen, self.fallback,
                                                         Gtk.STYLE_PROVIDER_PRIORITY_SETTINGS + 1)
        self.roles = readable(theme["Roles"]) if theme else None
        self.provider.load_from_data((BASE + (CUSTOM % self.roles if self.roles else "") + WINDOW).encode())
        self.redraw()

    def shade(self, widget, ctx):
        if self.roles:
            color = Gdk.RGBA()
            color.parse(self.roles["modalScrim"])
            color.alpha = self.themes[self.current]["ScrimOpacity"]
            Gdk.cairo_set_source_rgba(ctx, color)
            ctx.paint()
        return False

    def dim_parent(self, dialog):
        parent = dialog.get_transient_for()
        if parent:
            handler = parent.connect_after("draw", self.shade)
            parent.queue_draw()
            dialog.connect("destroy", lambda *_: self.undim(parent, handler))

    @staticmethod
    def undim(parent, handler):
        if parent.handler_is_connected(handler):
            parent.disconnect(handler)
            parent.queue_draw()

    def run_modal(self, parent, dialog):
        handler = parent.connect_after("draw", self.shade)
        parent.queue_draw()
        try:
            return dialog.run()
        finally:
            self.undim(parent, handler)
