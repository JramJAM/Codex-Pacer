// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Pacer
{
    // Resolve legible UI colors without modifying the saved theme or its picker sample.
    internal sealed class ThemeColors : Dictionary<string, Color>
    {
        internal static Color Readable(Theme theme, Color preferred, Color fill, double minimum = 4.5)
        {
            if (Appearance.Contrast(preferred, fill) >= minimum) return preferred;
            foreach (var swatch in theme.Swatches)
                if (Appearance.Contrast(swatch, fill) > Appearance.Contrast(preferred, fill)) preferred = swatch;
            if (Appearance.Contrast(preferred, fill) >= minimum) return preferred;
            return Appearance.Contrast(Colors.Black, fill) > Appearance.Contrast(Colors.White, fill) ?
                Colors.Black : Colors.White;
        }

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
                {"OnButton", r["onSecondaryAction"]}, {"Input", r["inputBackground"]}, {"InputText", r["inputText"]},
                {"InputBorder", r["inputBorder"]}, {"Selected", r["selectedBackground"]},
                {"OnSelected", r["selectedForeground"]}, {"Warning", r["warningBackground"]},
                {"OnWarning", r["warningForeground"]}, {"Elevated", r["elevatedSurface"]},
                {"Graphic", r["graphicAccent"]}, {"Track", r["alternateSurface"]}
            };
            colors["Ink"] = Readable(theme, colors["Ink"], colors["Surface"]);
            colors["Secondary"] = Readable(theme, colors["Secondary"], colors["Surface"]);
            foreach (var fill in new[] { "Card", "Elevated" })
                if (Appearance.Contrast(colors["Ink"], colors[fill]) < 4.5 ||
                    Appearance.Contrast(colors["Secondary"], colors[fill]) < 4.5)
                    colors[fill] = colors["Surface"];
            foreach (var fill in new[] { "Button", "Hover", "Pressed", "Accent", "Selected", "Warning" })
                colors["On" + fill] = Readable(theme, colors["On" + fill], colors[fill]);
            colors["InputText"] = Readable(theme, colors["InputText"], colors["Input"]);
            colors["Focus"] = Readable(theme, colors["Focus"], colors["Surface"], 3);
            colors["Disabled"] = Readable(theme, colors["Disabled"], colors["Card"], 3);
            colors["SelectedBorder"] = Readable(theme, colors["SelectedBorder"], colors["Card"], 3);
            colors["ControlBorder"] = Readable(theme, colors["ControlBorder"], colors["Card"], 1.1);

            // Dark schemes can already use their darkest swatch for the window.
            // In that case put the header on a lighter, readable theme surface.
            Color header = colors["Surface"], title = colors["Ink"];
            Color badge = r["informationBackground"], text = r["informationForeground"];
            if (!Darker(badge, header))
            {
                if (theme.Dark)
                {
                    badge = colors["Surface"];
                    text = colors["Ink"];
                    bool useCard = Darker(badge, colors["Card"]);
                    header = useCard ? colors["Card"] : r["navigationBackground"];
                    title = useCard ? colors["Ink"] : r["navigationText"];
                }
                else
                {
                    badge = r["navigationBackground"];
                    text = r["navigationText"];
                }
                // Future collections may reuse the same navigation and surface colors.
                if (!Darker(badge, header))
                {
                    bool darkSurface = Darker(colors["Surface"], colors["Ink"]);
                    header = text = darkSurface ? colors["Ink"] : colors["Surface"];
                    badge = title = darkSurface ? colors["Surface"] : colors["Ink"];
                }
            }
            colors.SetHeader(header, Readable(theme, title, header), badge, Readable(theme, text, badge),
                colors["ControlBorder"]);
            // Keep the graphic accent intact. Choose a contrasting outline for the meter.
            Color meter = colors["Graphic"];
            if (Appearance.Contrast(meter, colors["Card"]) < 3 ||
                Appearance.Contrast(meter, colors["Track"]) < 3)
                meter = colors["Accent"];
            if (Appearance.Contrast(meter, colors["Card"]) < 3) meter = colors["Ink"];
            if (Appearance.Contrast(meter, colors["Track"]) < 3) colors["Track"] = colors["Card"];
            colors["TrackGuide"] = Appearance.Contrast(colors["Track"], colors["Card"]) < 1.15
                ? colors["Secondary"] : Colors.Transparent;
            colors["MeterColor"] = meter;
            colors["OnGraphic"] = Readable(theme, colors["Ink"], colors["Graphic"], 3);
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
            var colors = new ThemeColors
            {
                {"Surface", surface}, {"Card", card}, {"Ink", ink}, {"Secondary", secondary},
                {"Disabled", secondary}, {"Edge", edge}, {"ControlBorder", edge},
                {"SelectedBorder", contrast ? ink : accent}, {"Focus", ink},
                {"Accent", accent}, {"OnAccent", label}, {"Hover", accent}, {"OnHover", label},
                {"Pressed", ink}, {"OnPressed", paper}, {"Button", card}, {"OnButton", ink},
                {"Input", card}, {"InputText", ink}, {"InputBorder", secondary}, {"Selected", accent}, {"OnSelected", label},
                {"Warning", tint}, {"OnWarning", ink},
                {"Elevated", card}, {"Graphic", contrast ? ink : accent}, {"Track", contrast ? paper : Mix(card, ink, .13)},
                {"TrackGuide", contrast ? ink : Colors.Transparent},
                {"MeterColor", contrast ? ink : accent}, {"OnGraphic", contrast ? paper : label}
            };
            Color badge = contrast || dark ? paper : Mix(surface, accent, .24);
            colors.SetHeader(surface, ink, badge, ink, contrast ? ink : accent);
            return colors;
        }

        static bool Darker(Color fill, Color background)
        {
            return Appearance.Luminance(fill) < Appearance.Luminance(background) &&
                   Appearance.Contrast(fill, background) >= 1.2;
        }

        void SetHeader(Color header, Color title, Color badge, Color text, Color outline)
        {
            this["Header"] = header;
            this["HeaderText"] = title;
            this["Badge"] = badge;
            this["BadgeText"] = text;
            this["BadgeEdge"] = Appearance.Contrast(header, badge) >= 3 ? badge :
                Appearance.Contrast(header, outline) >= 3 ? outline : title;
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
