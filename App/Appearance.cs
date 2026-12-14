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
        readonly ThemeCatalog catalog;
        bool dark;
        internal ThemePicker Picker { get; private set; }
        internal Theme Active { get { return catalog.Find(choice.ThemeId); } }

        public Appearance(Window window, AppearanceChoice choice, ThemeCatalog catalog = null)
        {
            this.catalog = catalog ?? ThemeCatalog.Load();
            this.window = window;
            this.choice = choice;
            toggle = (Button)window.FindName("SwitchAppearance");
            toggle.Click += delegate { Apply(true); };
            ((Button)window.FindName("OpenThemes")).Click += delegate { OpenThemes(); };
            window.IsVisibleChanged += delegate {
                if (!window.IsVisible && Picker != null) Picker.Window.Close();
            };
        }

        internal void OpenThemes()
        {
            if (Picker != null) { Picker.Window.Activate(); return; }
            Picker = new ThemePicker(window, catalog, Select);
            Picker.Window.Closed += delegate { Picker = null; };
            Picker.Window.SourceInitialized += delegate { Apply(); };
            Picker.Window.Show();
        }

        internal void Select(Theme theme)
        {
            choice.Set(null, theme);
            Apply();
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        static Color SystemColor(UISettings settings, UIColorType name)
        {
            var value = settings.GetColorValue(name);
            return Color.FromRgb(value.R, value.G, value.B);
        }

        static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }

        internal static double Luminance(Color color)
        {
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }

        internal static double Contrast(Color a, Color b)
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

            var system = ThemeColors.Windows(paper, ink, accent, contrast, windowsDark);
            var custom = contrast ? null : Active;
            dark = contrast ? windowsDark : custom != null ? custom.Dark : choice.Dark ?? windowsDark;
            var colors = custom != null ? ThemeColors.Custom(custom) :
                dark == windowsDark ? system : ThemeColors.Windows(ink, paper, accent, false, dark);

            string action = contrast ? "Windows contrast theme is active" :
                dark ? "Switch to light mode" : "Switch to dark mode";
            if (custom != null) action += " using Windows colors";
            toggle.IsEnabled = !contrast;
            toggle.Content = dark ? "\uE706" : "\uE708";
            toggle.ToolTip = action;
            AutomationProperties.SetName(toggle, action);

            string warning = choice.Warning;
            if (choice.ThemeId != null && Active == null)
                warning = "Saved theme unavailable. Using System Default. Choose a theme to update your preference.";
            var notice = (TextBlock)window.FindName("AppearanceNotice");
            notice.Text = warning;
            notice.Visibility = string.IsNullOrEmpty(warning) ? Visibility.Collapsed : Visibility.Visible;

            colors.Apply(window);
            TitleBar(window, custom, dark && !contrast);
            ((FrameworkElement)window.FindName("Body")).LayoutTransform = new ScaleTransform(scale, scale);
            window.MaxHeight = SystemParameters.WorkArea.Height;
            window.MaxWidth = SystemParameters.WorkArea.Width;
            if (Picker != null)
            {
                TitleBar(Picker.Window, custom, dark && !contrast);
                Picker.Update(Active, choice.Dark, system, contrast, scale, warning ?? catalog.Warning);
            }
        }

        // Windows 11 DWM accepts COLORREF values. -1 returns ownership to Windows.
        static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        static void TitleBar(Window target, Theme theme, bool dark)
        {
            IntPtr handle = new WindowInteropHelper(target).Handle;
            if (handle == IntPtr.Zero) return;
            int mode = dark ? 1 : 0;
            int background = theme == null ? -1 : ColorRef(theme.Roles["navigationBackground"]);
            int foreground = theme == null ? -1 : ColorRef(theme.Roles["navigationText"]);
            int edge = theme == null ? -1 : ColorRef(theme.Roles["decorativeBorder"]);
            DwmSetWindowAttribute(handle, 20, ref mode, 4);
            DwmSetWindowAttribute(handle, 34, ref edge, 4);
            DwmSetWindowAttribute(handle, 35, ref background, 4);
            DwmSetWindowAttribute(handle, 36, ref foreground, 4);
        }
    }
}
