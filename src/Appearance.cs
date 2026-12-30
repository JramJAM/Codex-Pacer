// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
        bool dark, highContrast;
        internal bool Dark { get { return dark; } }
        internal bool? Manual { get { return choice.Dark; } }
        ThemeColors colors;
        internal event Action Changed;
        internal ThemePicker Picker { get; private set; }
        internal Theme Active { get { return Catalog.FromKey(choice.ThemeId); } }

        public Appearance(Window window, DashboardLayout layout, AppearanceChoice choice, ThemeCatalog catalog = null)
        {
            Catalog = catalog ?? ThemeCatalog.Load(choice.Folder);
            choice.Resolve(Catalog);
            this.window = window;
            this.layout = layout;
            this.choice = choice;
            toggle = (Button)window.FindName("SwitchAppearance");
            toggle.Click += delegate { ChangeAppearance(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); };
            toggle.PreviewMouseRightButtonDown += (sender, e) => {
                e.Handled = true;
                ChangeAppearance(true);
            };
            ((Button)window.FindName("OpenThemes")).Click += delegate { OpenThemes(); };
            window.IsVisibleChanged += delegate {
                if (!window.IsVisible && Picker != null) Picker.Window.Close();
            };
        }

        internal void OpenThemes()
        {
            if (Picker != null) { Picker.Window.Activate(); return; }
            var previous = Active;
            Catalog.Reload();
            choice.Resolve(Catalog);
            var current = Active;
            if (previous != current && (previous == null || current == null ||
                !ThemeJson.Equivalent(previous.Source, current.Source))) AppearanceOverlay.Fade();
            Apply();
            Picker = new ThemePicker(window, this);
            Picker.Window.Closed += delegate { Picker = null; };
            Picker.Window.SourceInitialized += delegate { Apply(); };
            ShowDialog(Picker.Window);
            if (window.IsVisible) ((Button)window.FindName("OpenThemes")).Focus();
        }

        internal void ShowDialog(Window dialog)
        {
            // Keep modal dimming synchronized when a picker or system change restyles its owner.
            var overlay = AppearanceOverlay.Attach(dialog.Owner);
            Action dim = delegate {
                var theme = highContrast ? null : Active;
                if (overlay != null) overlay.Dim(theme);
            };
            dim();
            Changed += dim;
            try { dialog.ShowDialog(); }
            finally
            {
                Changed -= dim;
                if (overlay != null) overlay.Remove();
            }
        }

        internal void ChangeAppearance(bool reset)
        {
            var other = reset ? null : Catalog.Partner(Active);
            if (reset || other != null) Select(other);
            else Choose(!dark, null);
        }

        internal string Import(ThemeCatalog incoming)
        {
            choice.Resolve(Catalog, true);
            var previous = Active;
            var error = Catalog.Import(incoming);
            if (previous != Active) AppearanceOverlay.Fade();
            return error;
        }

        internal void Select(Theme theme)
        {
            Choose(null, theme);
        }

        void Choose(bool? mode, Theme theme)
        {
            // A removed theme is already absent from the catalog when the manager resets it.
            if (choice.Dark != mode || choice.ThemeId != (theme == null ? null : theme.Key)) AppearanceOverlay.Fade();
            choice.Set(mode, theme);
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

        public void Apply()
        {
            var settings = new UISettings();
            bool contrast = SystemParameters.HighContrast;
            Color paper = contrast ? SystemColors.WindowColor : SystemColor(settings, UIColorType.Background);
            Color ink = contrast ? SystemColors.WindowTextColor : SystemColor(settings, UIColorType.Foreground);
            Color accent = contrast ? SystemColors.HighlightColor : SystemColor(settings, UIColorType.Accent);
            Style(paper, ink, accent, contrast, settings.TextScaleFactor);
        }

        internal void Style(Color paper, Color ink, Color accent, bool contrast, double scale)
        {
            bool windowsDark = Luminance(paper) < Luminance(ink);
            highContrast = contrast;
            if (contrast || !SystemParameters.ClientAreaAnimation) AppearanceOverlay.Stop();
            var system = ThemeColors.Windows(paper, ink, accent, contrast, windowsDark);
            var custom = contrast ? null : Active;
            dark = contrast ? windowsDark : custom != null ? custom.Dark : choice.Dark ?? windowsDark;
            colors = custom != null ? ThemeColors.Custom(custom) :
                dark == windowsDark ? system : ThemeColors.Windows(ink, paper, accent, false, dark);

            var partner = Catalog.Partner(Active);
            string source = contrast ? "Windows contrast theme" :
                custom != null ? custom.Name : choice.Dark.HasValue ? "Manual" : "System Default";
            string label = "App appearance: " + (dark ? "Dark" : "Light") + " (" + source + ")";
            string target = partner != null ? partner.Name + " (" + partner.Mode + ")" :
                dark ? "light mode" : "dark mode";
            string help = "Click to switch to " + target + ". Right-click or Shift-click to restore System Default.";
            if (contrast) help += " Windows contrast takes precedence.";
            ((UIElement)window.FindName("MoonIcon")).Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
            ((UIElement)window.FindName("SunIcon")).Visibility = dark ? Visibility.Collapsed : Visibility.Visible;
            toggle.ToolTip = label + "\n" + help;
            AutomationProperties.SetName(toggle, label);
            AutomationProperties.SetHelpText(toggle, help);

            string warning = choice.Warning;
            if (choice.ThemeId != null && Active == null)
                warning = "Saved theme unavailable. Using System Default. Choose a theme to update your preference.";
            if (Catalog.Warning != null) warning = (Catalog.Warning + " " + warning).Trim();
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
                Picker.Update(contrast, scale, warning);
            }
        }

        internal void StyleCard(Dashboard card)
        {
            colors.Apply(card.Window);
            card.Layout.SetTextScale(layout.TextScale);
        }

        internal double StyleDialog(Window dialog)
        {
            TitleBar(dialog, highContrast ? null : Active, dark && !highContrast);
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
            int foreground = theme == null ? -1 : ColorRef(ThemeColors.Readable(theme, theme.Roles["navigationText"], theme.Roles["navigationBackground"]));
            int edge = theme == null ? -1 : ColorRef(theme.Roles["decorativeBorder"]);
            DwmSetWindowAttribute(handle, 20, ref mode, 4);
            DwmSetWindowAttribute(handle, 34, ref edge, 4);
            DwmSetWindowAttribute(handle, 35, ref background, 4);
            DwmSetWindowAttribute(handle, 36, ref foreground, 4);
        }
    }
}
