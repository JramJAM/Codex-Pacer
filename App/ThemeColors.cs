using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Pacer
{
    // Only the Windows path derives shades. Custom colors are always original swatches.
    internal sealed class ThemeColors : Dictionary<string, Color>
    {
        internal static ThemeColors Custom(Theme theme)
        {
            var r = theme.Roles;
            var colors = new ThemeColors
            {
                {"Surface", r["appBackground"]}, {"Card", r["surface"]},
                {"Ink", r["primaryText"]}, {"Secondary", r["secondaryText"]},
                {"Disabled", r["disabledText"]}, {"Edge", r["decorativeBorder"]},
                {"ControlBorder", r["controlBorder"]}, {"SelectedBorder", r["selectedBorder"]},
                {"Focus", r["focusIndicator"]}, {"Accent", r["primaryAction"]},
                {"OnAccent", r["onPrimaryAction"]}, {"Hover", r["primaryHover"]},
                {"OnHover", r["onPrimaryHover"]}, {"Pressed", r["primaryPressed"]},
                {"OnPressed", r["onPrimaryPressed"]}, {"Button", r["secondaryAction"]},
                {"OnButton", r["onSecondaryAction"]}, {"Input", r["inputBackground"]},
                {"InputBorder", r["inputBorder"]}, {"Selected", r["selectedBackground"]},
                {"OnSelected", r["selectedForeground"]}, {"Tint", r["informationBackground"]},
                {"OnTint", r["informationForeground"]}, {"Warning", r["warningBackground"]},
                {"OnWarning", r["warningForeground"]}, {"Elevated", r["elevatedSurface"]},
                {"Graphic", r["graphicAccent"]}, {"Track", r["alternateSurface"]}
            };
            // Keep the graphic accent intact. Choose a contrasting outline for the meter.
            Color meter = colors["Graphic"];
            if (Appearance.Contrast(meter, colors["Card"]) < 3 ||
                Appearance.Contrast(meter, colors["Track"]) < 3)
                meter = colors["Accent"];
            if (Appearance.Contrast(meter, colors["Card"]) < 3) meter = colors["Ink"];
            if (Appearance.Contrast(meter, colors["Track"]) < 3) colors["Track"] = colors["Card"];
            colors["MeterColor"] = meter;
            return colors;
        }

        internal static ThemeColors Windows(Color paper, Color ink, Color accent, bool contrast, bool dark)
        {
            Color card = contrast ? paper : Mix(paper, ink, dark ? .16 : 0);
            Color surface = contrast ? paper : Mix(paper, ink, dark ? .11 : .04);
            for (int i = 0; !contrast && i < 12 && Appearance.Contrast(accent, card) < 3.1; ++i)
                accent = Mix(accent, ink, .12);
            Color label = Appearance.Contrast(accent, paper) > Appearance.Contrast(accent, ink) ? paper : ink;
            if (contrast && Appearance.Contrast(accent, SystemColors.HighlightTextColor) >= 4.5)
                label = SystemColors.HighlightTextColor;
            Color secondary = contrast ? ink : Mix(card, ink, .73);
            Color edge = contrast ? ink : Mix(card, ink, .105);
            Color tint = contrast ? paper : Mix(surface, accent, .15);
            return new ThemeColors
            {
                {"Surface", surface}, {"Card", card}, {"Ink", ink}, {"Secondary", secondary},
                {"Disabled", secondary}, {"Edge", edge}, {"ControlBorder", edge},
                {"SelectedBorder", contrast ? ink : accent}, {"Focus", ink},
                {"Accent", accent}, {"OnAccent", label}, {"Hover", accent}, {"OnHover", label},
                {"Pressed", ink}, {"OnPressed", paper}, {"Button", card}, {"OnButton", ink},
                {"Input", card}, {"InputBorder", secondary}, {"Selected", accent}, {"OnSelected", label},
                {"Tint", tint}, {"OnTint", ink}, {"Warning", tint}, {"OnWarning", ink},
                {"Elevated", card}, {"Graphic", contrast ? ink : accent}, {"Track", contrast ? paper : Mix(card, ink, .13)},
                {"MeterColor", contrast ? ink : accent}
            };
        }

        static Color Mix(Color first, Color second, double amount)
        {
            return Color.FromRgb((byte)(first.R + (second.R - first.R) * amount),
                (byte)(first.G + (second.G - first.G) * amount),
                (byte)(first.B + (second.B - first.B) * amount));
        }

        internal static SolidColorBrush Brush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public void Apply(Window window)
        {
            foreach (var pair in this)
            {
                var current = window.Resources[pair.Key] as SolidColorBrush;
                if (current == null || current.Color != pair.Value) window.Resources[pair.Key] = Brush(pair.Value);
            }
        }
    }
}
