using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.UI.ViewManagement;

namespace Pacer
{
    internal sealed class Appearance
    {
        readonly Window window;
        readonly Button toggle;
        readonly AppearanceChoice choice;
        bool dark;

        public Appearance(Window window, AppearanceChoice choice)
        {
            this.window = window;
            this.choice = choice;
            toggle = (Button)window.FindName("SwitchAppearance");
            toggle.Click += delegate { Apply(true); };
        }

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

        public void Apply(bool switchMode = false)
        {
            var settings = new UISettings();
            bool contrast = SystemParameters.HighContrast;
            Color paper = contrast ? SystemColors.WindowColor : SystemColor(settings, UIColorType.Background);
            Color ink = contrast ? SystemColors.WindowTextColor : SystemColor(settings, UIColorType.Foreground);
            Color accent = contrast ? SystemColors.HighlightColor : SystemColor(settings, UIColorType.Accent);
            Style(paper, ink, accent, contrast, settings.TextScaleFactor, switchMode);
        }

        internal void Style(Color paper, Color ink, Color accent, bool contrast, double scale, bool switchMode = false)
        {
            bool windowsDark = Luminance(paper) < Luminance(ink);
            if (switchMode && !contrast)
            {
                bool requested = !dark;
                choice.Set(requested == windowsDark ? (bool?)null : requested);
            }

            // Use the Windows foreground and background pair in either order.
            dark = contrast ? windowsDark : choice.Dark ?? windowsDark;
            if (dark != windowsDark)
            {
                Color previous = paper;
                paper = ink;
                ink = previous;
            }

            string action = contrast ? "Windows contrast theme is active" :
                dark ? "Switch to light mode" : "Switch to dark mode";
            toggle.IsEnabled = !contrast;
            toggle.Content = dark ? "\uE706" : "\uE708";
            toggle.ToolTip = action;
            AutomationProperties.SetName(toggle, action);
            var notice = (TextBlock)window.FindName("AppearanceNotice");
            notice.Text = choice.Warning;
            notice.Visibility = string.IsNullOrEmpty(choice.Warning) ? Visibility.Collapsed : Visibility.Visible;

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
