// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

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
        readonly DashboardLayout layout;
        readonly Button toggle;
        readonly AppearanceChoice choice;
        internal readonly ThemeCatalog Catalog;
        bool dark;
        ThemeColors colors;
        internal event Action Changed;
        internal ThemePicker Picker { get; private set; }
        internal Theme Active { get { return Catalog.Find(choice.ThemeId); } }

        public Appearance(Window window, DashboardLayout layout, AppearanceChoice choice, ThemeCatalog catalog = null)
        {
            Catalog = catalog ?? ThemeCatalog.Load(choice.Folder);
            this.window = window;
            this.layout = layout;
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
            Picker = new ThemePicker(window, this);
            Picker.Window.Closed += delegate { Picker = null; };
            Picker.Window.SourceInitialized += delegate { Apply(); };
            Picker.Window.ShowDialog();
            if (window.IsVisible) ((Button)window.FindName("OpenThemes")).Focus();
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

        internal static double Luminance(Color color) { return ThemeCatalog.Luminance(color); }
        internal static double Contrast(Color a, Color b) { return ThemeCatalog.Contrast(a, b); }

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
            if (switchMode)
            {
                bool requested = !dark;
                choice.Set(contrast || requested == windowsDark ? (bool?)null : requested);
            }

            var system = ThemeColors.Windows(paper, ink, accent, contrast, windowsDark);
            var custom = contrast ? null : Active;
            dark = contrast ? windowsDark : custom != null ? custom.Dark : choice.Dark ?? windowsDark;
            colors = custom != null ? ThemeColors.Custom(custom) :
                dark == windowsDark ? system : ThemeColors.Windows(ink, paper, accent, false, dark);

            string action = contrast ? "Use system default" :
                dark ? "Switch to light mode" : "Switch to dark mode";
            ((UIElement)window.FindName("MoonIcon")).Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
            ((UIElement)window.FindName("SunIcon")).Visibility = dark ? Visibility.Collapsed : Visibility.Visible;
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
            layout.SetTextScale(scale);
            if (Changed != null) Changed();
            if (Picker != null)
            {
                TitleBar(Picker.Window, custom, dark && !contrast);
                Picker.Update(Active, choice.Dark, contrast, scale, warning ?? Catalog.Warning);
            }
        }

        internal void StyleCard(Dashboard card)
        {
            colors.Apply(card.Window);
            card.Layout.SetTextScale(layout.TextScale);
        }

        internal double StyleDialog(Window dialog)
        {
            TitleBar(dialog, SystemParameters.HighContrast ? null : Active, dark && !SystemParameters.HighContrast);
            return layout.TextScale;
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
