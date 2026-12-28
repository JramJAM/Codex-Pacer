# SPDX-FileCopyrightText: 2026 JramJAM
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

"""GTK owns the system appearance. Custom colors come from the shared catalog."""
from gi.repository import Gtk, Gdk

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
.themes button {
 transition: none; padding: 11px; border-radius: 12px; border: 1px solid alpha(currentColor, .35);
}
.themes button:hover { border-color: currentColor; }
.themes button:checked { padding: 9px; border: 3px solid currentColor; }
.themes button:focus { outline: 1px dashed currentColor; outline-offset: -6px; }
.theme-badge { font-size: 85%; padding: 1px 6px; border-radius: 5px; border: 1px solid alpha(currentColor, .35); }
.theme-check { border-radius: 50%; border: 1px solid currentColor; font-weight: bold; }
"""

CUSTOM = """
window, menu, popover, .background { background-color: %(appBackground)s; color: %(primaryText)s; }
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
.compact-opacity trough { background: %(inputBackground)s; border-color: %(controlBorder)s; }
.compact-opacity highlight { background: %(primaryAction)s; border-color: %(controlBorder)s; }
.compact-opacity slider { background: %(primaryAction)s; border-color: %(controlBorder)s; }
.compact-opacity slider:hover { background: %(primaryHover)s; }
.compact-opacity slider:active { background: %(primaryPressed)s; }
entry:hover, entry:focus { border-color: %(focusIndicator)s; }
button, checkbutton, radiobutton, modelbutton, menuitem {
 background-image: none; background-color: %(secondaryAction)s; color: %(onSecondaryAction)s;
 border-color: %(controlBorder)s; box-shadow: none; text-shadow: none;
}
.card { background-color: %(surface)s; color: %(primaryText)s; border-color: %(decorativeBorder)s; }
button.rollover { color: %(primaryText)s; }
button.rollover:hover { background-color: alpha(%(primaryText)s, .14); color: %(primaryText)s; }
button.rollover:checked { background-color: %(selectedBackground)s; color: %(selectedForeground)s; }
button:hover, menuitem:hover, modelbutton:hover, checkbutton:hover, radiobutton:hover {
 background-color: %(primaryHover)s; color: %(onPrimaryHover)s;
}
button:active { background-color: %(primaryPressed)s; color: %(onPrimaryPressed)s; }
button:checked, check:checked, radio:checked, selection {
 background-image: none; background-color: %(selectedBackground)s; color: %(selectedForeground)s;
}
.themes button, .themes button:checked {
 background: %(surface)s; color: %(primaryText)s; border-color: %(decorativeBorder)s;
}
.themes button .caption, .themes .theme-badge { color: %(secondaryText)s; }
.themes button:hover { border-color: %(focusIndicator)s; }
.themes button:checked { border-color: %(selectedBorder)s; }
.themes button:checked .theme-check { background: %(selectedBackground)s; color: %(selectedForeground)s; }
.themes button:disabled { color: %(disabledText)s; border-style: dashed; }
*:focus { outline: 2px solid %(focusIndicator)s; outline-offset: -2px; }
*:disabled { color: %(disabledText)s; }
"""

WINDOW = """
window.widget-window { background: transparent; box-shadow: none; }
window.widget-window decoration { box-shadow: none; }
"""

class Style:
    def __init__(self, themes, redraw):
        self.themes = {item["Id"]: item for item in themes}
        self.current = "system"
        self.contrast = False
        self.desktop_mode = None
        self.probe = Gtk.Label()
        self.redraw = redraw
        self.settings = Gtk.Settings.get_default()
        self.provider = Gtk.CssProvider()
        Gtk.StyleContext.add_provider_for_screen(Gdk.Screen.get_default(), self.provider,
                                                 Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.settings.connect("notify::gtk-theme-name", lambda *_: self.apply(self.current))

    def apply(self, name):
        self.current = name
        contrast = "highcontrast" in self.settings.props.gtk_theme_name.lower().replace("-", "")
        self.contrast = contrast
        # Read the desktop before applying a saved manual mode, including after restart.
        self.settings.reset_property("gtk-application-prefer-dark-theme")
        found, background = self.probe.get_style_context().lookup_color("theme_bg_color")
        self.desktop_mode = "dark" if found and background.green < .5 else "light"
        if not contrast and name in ("dark", "light"):
            self.settings.props.gtk_application_prefer_dark_theme = name == "dark"
        self.roles = None if contrast else self.themes.get(name, {}).get("Roles")
        self.provider.load_from_data((BASE + (CUSTOM % self.roles if self.roles else "") + WINDOW).encode())
        self.redraw()
