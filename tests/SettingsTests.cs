// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Pacer
{
    internal static class SettingsTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Settings failed at " + step);
        }

        internal static async Task<ContextMenu> Open(Window window)
        {
            var gear = (Button)window.FindName("Settings");
            gear.Focus();
            var menu = gear.ContextMenu;
            KeyboardFocusChangedEventHandler activate = delegate { DashboardMouseTests.PrimeMouse(menu); };
            menu.PreviewGotKeyboardFocus += activate;
            try { gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            finally { menu.PreviewGotKeyboardFocus -= activate; }
            await Task.Delay(100);
            var names = menu.Items.Cast<MenuItem>().Select(item => item.Name);
            Check(menu.IsOpen && menu.IsVisible && menu.PlacementTarget == gear &&
                names.SequenceEqual(new[] { "AlwaysOnTop", "AllowanceTime", "ForecastRefresh",
                    "LockCompact", "WidgetPosition", "Startup", "OpacitySetting", "WeeklyRingSetting" }) &&
                ((MenuItem)menu.Items[0]).IsKeyboardFocused,
                "sorted menu at gear with first command focused, open " + menu.IsOpen + ", visible " + menu.IsVisible +
                ", focus " + Keyboard.FocusedElement);
            return menu;
        }

        internal static void Enter(MenuItem item)
        {
            Press(item, Key.Enter);
        }

        static void Press(MenuItem item, Key command)
        {
            // Exercise WPF's menu command routing without sending input to the desktop.
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(item), 0, command)
                { RoutedEvent = Keyboard.KeyDownEvent };
            item.RaiseEvent(key);
            Check(key.Handled, "menu handles " + command);
        }

        static void CheckInterval(MenuItem menu, int seconds)
        {
            var options = menu.Items.Cast<MenuItem>().ToArray();
            Check(new MenuItemAutomationPeer(menu).GetName() == "Forecast refresh (" + seconds + " seconds)" &&
                options.Length == 4, "forecast refresh header and choices");
            int index = 0;
            foreach (int value in new[] { 5, 15, 30, 60 })
            {
                var item = options[index++];
                var peer = new MenuItemAutomationPeer(item);
                Check(peer.GetName() == value + " seconds" && item.IsCheckable && item.IsChecked == (value == seconds),
                    "exclusive accessible refresh choice " + value);
            }
        }

        static async Task ForecastRefresh(Controller pacer)
        {
            var settings = await Open(pacer.Window);
            var menu = (MenuItem)pacer.Window.FindName("ForecastRefresh");
            var time = (MenuItem)pacer.Window.FindName("AllowanceTime");
            CheckInterval(menu, 60);
            Check(((MenuItem)settings.Items[0]).MoveFocus(new TraversalRequest(FocusNavigationDirection.Down)) &&
                time.IsKeyboardFocused && new MenuItemAutomationPeer(time).GetName() == "Daily allowance time…" &&
                time.MoveFocus(new TraversalRequest(FocusNavigationDirection.Down)) &&
                menu.IsKeyboardFocused, "navigate to forecast refresh");
            Press(menu, Key.Right);
            await Task.Delay(100);
            var first = (MenuItem)menu.Items[0];
            Check(menu.IsSubmenuOpen && first.IsVisible && first.Focus(), "open forecast submenu");
            Enter(first);
            await Task.Delay(100);
            CheckInterval(menu, 5);
            var field = typeof(Controller).GetField("timer",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var timer = (System.Windows.Threading.DispatcherTimer)field.GetValue(pacer);
            Check(timer.Interval == TimeSpan.FromSeconds(5), "immediate five-second forecast cadence");
            settings.IsOpen = false;
            await Task.Delay(80);
            settings = await Open(pacer.Window);
            menu.IsSubmenuOpen = true;
            await Task.Delay(100);
            CheckInterval(menu, 5);
            foreach (int seconds in new[] { 5, 15, 30, 60 })
            {
                var choice = menu.Items.Cast<MenuItem>().Single(i =>
                    new MenuItemAutomationPeer(i).GetName() == seconds + " seconds");
                var toggle = (IToggleProvider)new MenuItemAutomationPeer(choice).GetPattern(PatternInterface.Toggle);
                toggle.Toggle();
                CheckInterval(menu, seconds);
            }
            settings.IsOpen = false;
            await Task.Delay(80);
        }

        static void CheckState(MenuItem item, bool? enabled)
        {
            string state = enabled == null ? "Unavailable" : enabled.Value ? "On" : "Off";
            var peer = new MenuItemAutomationPeer(item);
            Check(peer.GetName() == "Start with Windows (" + state + ")" &&
                item.IsEnabled == enabled.HasValue && item.IsChecked == (enabled == true) &&
                item.IsCheckable == enabled.HasValue, "startup state " + state + ", got " + peer.GetName());
        }

        internal static async Task Toggle(Window window, bool initial)
        {
            var menu = await Open(window);
            var item = (MenuItem)window.FindName("Startup");
            CheckState(item, initial);
            var position = (MenuItem)window.FindName("WidgetPosition");
            Check(position.Focus() && position.MoveFocus(new TraversalRequest(FocusNavigationDirection.Down)) &&
                item.IsKeyboardFocused, "navigate to startup");
            Enter(item);
            await Task.Delay(100);
            CheckState(item, !initial);
            menu.IsOpen = false;
            await Task.Delay(80);
        }

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hwnd, int index);

        internal static void CheckTopmost(Window window, bool expected)
        {
            const int extendedStyle = -20, topmost = 0x8;
            var handle = new WindowInteropHelper(window).Handle;
            Check(handle != IntPtr.Zero && window.Topmost == expected &&
                ((GetWindowLong(handle, extendedStyle) & topmost) != 0) == expected, "native topmost " + expected);
        }

        internal static async Task ToggleTopmost(Window window, bool enable)
        {
            CheckTopmost(window, !enable);
            var menu = await Open(window);
            var item = (MenuItem)window.FindName("AlwaysOnTop");
            var peer = new MenuItemAutomationPeer(item);
            var toggle = (IToggleProvider)peer.GetPattern(PatternInterface.Toggle);
            Check(toggle != null && item.IsChecked != enable && item.Focus(), "focus checkable Always on top");
            if (enable) Enter(item);
            else toggle.Toggle();
            await Task.Delay(100);
            CheckTopmost(window, enable);
            Check(menu.IsOpen && item.IsKeyboardFocused && item.IsChecked == enable &&
                peer.GetName() == "Always on top (" + (enable ? "On" : "Off") + ")", "accessible topmost state");
            menu.IsOpen = false;
            await Task.Delay(80);
        }

        internal static async Task Run(Controller pacer, WindowsStartup startup, string keyPath)
        {
            var window = pacer.Window;
            RestartTests.CheckFixedDashboard(window);
            var dashboardScroll = (ScrollViewer)window.Content;
            Check(dashboardScroll.ScrollableHeight < 1 && dashboardScroll.ScrollableWidth < 1,
                "daily default fits after the missing-theme notice closes");
            Check(!((StackPanel)window.FindName("Details")).Children.OfType<CheckBox>().Any(),
                "no startup row on dashboard");
            await ForecastRefresh(pacer);
            await Toggle(window, false);
            Check(startup.Enabled, "enable persisted");
            var trayStartup = (System.Windows.Forms.ToolStripMenuItem)Checks.Menu(pacer).Items["Startup"];
            Check(trayStartup.Checked, "gear updates tray startup");
            trayStartup.PerformClick();
            Check(!startup.Enabled && !((MenuItem)window.FindName("Startup")).IsChecked, "tray disables sign-in");
            trayStartup.PerformClick();
            Check(startup.Enabled && ((MenuItem)window.FindName("Startup")).IsChecked, "tray enables sign-in");
            using (var key = Registry.CurrentUser.OpenSubKey(keyPath, true))
            {
                key.SetValue(Program.Title, "other");
                var menu = await Open(window);
                CheckState((MenuItem)window.FindName("Startup"), null);
                Check(!Checks.Menu(pacer).Items["Startup"].Enabled, "tray startup conflict");
                Check((string)key.GetValue(Program.Title) == "other" && ((MenuItem)menu.Items[0]).IsEnabled &&
                    ((TextBlock)window.FindName("StartupNotice")).IsVisible, "protect conflicting entry");
                menu.IsOpen = false;
                key.DeleteValue(Program.Title);
            }
            await Toggle(window, false);
            Check(startup.Enabled, "recovered after external change");
            await ToggleTopmost(window, true);
            var settings = await Open(window);
            var time = (MenuItem)window.FindName("AllowanceTime");
            var item = (MenuItem)window.FindName("Startup");
            var top = (MenuItem)window.FindName("AlwaysOnTop");
            var compactLock = (MenuItem)window.FindName("LockCompact");
            compactLock.IsChecked = true;
            var toggle = (IToggleProvider)new MenuItemAutomationPeer(item).GetPattern(PatternInterface.Toggle);
            toggle.Toggle();
            await Task.Delay(100);
            Check(!startup.Enabled, "accessible toggle disables startup");
            CheckState(item, false);
            toggle.Toggle();
            await Task.Delay(100);
            Check(startup.Enabled, "accessible toggle enables startup");
            CheckState(item, true);
            var forecast = (MenuItem)window.FindName("ForecastRefresh");
            forecast.IsSubmenuOpen = true;
            await Task.Delay(100);
            var minute = (MenuItem)forecast.Items[3];
            var themes = pacer.Appearance.Catalog.Themes;
            foreach (var theme in themes.Concat(new Theme[] { null }))
            {
                pacer.Appearance.Select(theme);
                settings.UpdateLayout();
                CompactTests.CheckSlider(window);
                var field = (TextBox)window.FindName("WeeklyRingPoints");
                var range = (Slider)window.FindName("WeeklyRingSlider");
                Check(field.IsVisible && field.Foreground == window.FindResource("InputText") &&
                    field.Background == window.FindResource("Input") && range.IsVisible, "weekly range colors");
                field.IsEnabled = false;
                Check(field.Foreground == window.FindResource("Disabled"), "disabled weekly range");
                field.IsEnabled = true;
                Checks.Capture(settings, "weekly-range");
                var slider = (Slider)window.FindName("CompactOpacity");
                slider.IsEnabled = false;
                Check(((Control)slider.Template.FindName("Handle", slider)).Background == window.FindResource("Disabled"),
                    "disabled opacity thumb");
                slider.IsEnabled = true;
                Check(settings.Background == window.FindResource("Elevated") &&
                    minute.Foreground == window.FindResource("Ink") &&
                    ((FrameworkElement)minute.Template.FindName("Tick", minute)).IsVisible &&
                    top.Foreground == window.FindResource("Ink") &&
                    ((FrameworkElement)top.Template.FindName("Tick", top)).IsVisible &&
                    compactLock.Foreground == window.FindResource("Ink") &&
                    ((FrameworkElement)compactLock.Template.FindName("Tick", compactLock)).IsVisible &&
                    item.Foreground == window.FindResource("Ink") &&
                    ((FrameworkElement)item.Template.FindName("Tick", item)).IsVisible,
                    "menu surface, label and check mark");
                var triggers = time.Template.Triggers.OfType<Trigger>().ToArray();
                Check(triggers.Any(t => t.Property == MenuItem.IsHighlightedProperty) &&
                    triggers.Any(t => t.Property == UIElement.IsKeyboardFocusedProperty), "highlight and focus");
                item.IsEnabled = false;
                Check(item.Foreground == window.FindResource("Disabled"), "disabled state");
                item.IsEnabled = true;
                compactLock.IsEnabled = false;
                Check(compactLock.Foreground == window.FindResource("Disabled"), "disabled lock state");
                compactLock.IsEnabled = true;
            }
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            await Task.Delay(120);
            CompactTests.CheckSlider(window);
            Check(settings.FontSize == window.FontSize * 1.5 && item.Foreground == window.FindResource("Ink") &&
                minute.FontSize == settings.FontSize && minute.ActualWidth >= minute.DesiredSize.Width &&
                top.ActualWidth >= top.DesiredSize.Width && top.ActualHeight >= top.DesiredSize.Height &&
                compactLock.ActualWidth >= compactLock.DesiredSize.Width &&
                compactLock.ActualHeight >= compactLock.DesiredSize.Height &&
                item.ActualWidth >= item.DesiredSize.Width && item.ActualHeight >= item.DesiredSize.Height,
                "contrast and text scaling");
            compactLock.IsChecked = false;
            settings.IsOpen = false;
            pacer.Appearance.Apply();
            await Task.Delay(150);
            await ToggleTopmost(window, false);
            Console.WriteLine("Settings menu, keyboard navigation, themes and isolated sign-in checks passed.");
        }
    }
}
