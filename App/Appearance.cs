using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.UI.ViewManagement;

namespace Pacer
{
    internal static class Appearance
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        static Color SystemColor(UISettings settings, UIColorType name)
        {
            var value = settings.GetColorValue(name);
            return Color.FromRgb(value.R, value.G, value.B);
        }

        static Color Mix(Color first, Color second, double amount)
        {
            return Color.FromRgb((byte)(first.R + (second.R - first.R) * amount),
                (byte)(first.G + (second.G - first.G) * amount),
                (byte)(first.B + (second.B - first.B) * amount));
        }

        static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }

        static double Luminance(Color color)
        {
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }

        static double Contrast(Color a, Color b)
        {
            double ratio = (Luminance(a) + .05) / (Luminance(b) + .05);
            return Math.Max(ratio, 1 / ratio);
        }

        public static void Apply(Window window)
        {
            var settings = new UISettings();
            bool contrast = SystemParameters.HighContrast;
            Color paper = contrast ? SystemColors.WindowColor : SystemColor(settings, UIColorType.Background);
            Color ink = contrast ? SystemColors.WindowTextColor : SystemColor(settings, UIColorType.Foreground);
            Color accent = contrast ? SystemColors.HighlightColor : SystemColor(settings, UIColorType.Accent);
            Style(window, paper, ink, accent, contrast, settings.TextScaleFactor);
        }

        internal static void Style(Window window, Color paper, Color ink, Color accent, bool contrast, double scale)
        {
            bool dark = Luminance(paper) < Luminance(ink);
            int title = dark && !contrast ? 1 : 0;
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref title, 4);
            Color card = contrast ? paper : Mix(paper, ink, dark ? .16 : 0);
            Color surface = contrast ? paper : Mix(paper, ink, dark ? .11 : .04);
            for (int i = 0; !contrast && i < 12 && Contrast(accent, card) < 3.1; ++i)
                accent = Mix(accent, ink, .12);
            Color label = Contrast(accent, paper) > Contrast(accent, ink) ? paper : ink;
            Action<string, Color> set = (name, color) => window.Resources[name] = new SolidColorBrush(color);
            set("Ink", ink);
            set("Surface", surface);
            set("Card", card);
            set("Secondary", contrast ? ink : Mix(card, ink, .73));
            set("Accent", accent);
            if (contrast && Contrast(accent, SystemColors.HighlightTextColor) >= 4.5)
                label = SystemColors.HighlightTextColor;
            set("OnAccent", label);
            set("Track", contrast ? paper : Mix(card, ink, .13));
            set("Edge", contrast ? ink : Mix(card, ink, .105));
            set("Tint", contrast ? paper : Mix(surface, accent, .15));
            ((FrameworkElement)window.FindName("Body")).LayoutTransform = new ScaleTransform(scale, scale);
            window.MaxHeight = SystemParameters.WorkArea.Height;
            window.MaxWidth = SystemParameters.WorkArea.Width;
        }
    }
}
