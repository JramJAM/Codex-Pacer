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
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var menu = gear.ContextMenu;
            var time = (MenuItem)menu.Items[0];
            Check(menu.IsOpen && menu.IsVisible && menu.PlacementTarget == gear && menu.Items.Count == 3 &&
                time.IsKeyboardFocused && new MenuItemAutomationPeer(time).GetName() == "Daily allowance time…",
                "open at gear with editor focused, open " + menu.IsOpen + ", visible " + menu.IsVisible +
                ", focus " + Keyboard.FocusedElement);
            return menu;
        }

        internal static void Enter(MenuItem item)
        {
            // Exercise WPF's menu command routing without sending input to the desktop.
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(item), 0, Key.Enter)
                { RoutedEvent = Keyboard.KeyDownEvent };
            item.RaiseEvent(key);
            Check(key.Handled, "Enter activates the menu item");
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
            var item = (MenuItem)menu.Items[1];
            CheckState(item, initial);
            Check(((MenuItem)menu.Items[0]).MoveFocus(new TraversalRequest(FocusNavigationDirection.Down)) &&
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
            var item = (MenuItem)menu.Items[2];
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
            Check(window.Width == 480 && window.Height < 645 && ((ScrollViewer)window.Content).ScrollableHeight < 1,
                "smaller daily default fits");
            Check(!((StackPanel)window.FindName("Details")).Children.OfType<CheckBox>().Any(),
                "no startup row on dashboard");
            await Toggle(window, false);
            Check(startup.Enabled, "enable persisted");
            using (var key = Registry.CurrentUser.OpenSubKey(keyPath, true))
            {
                key.SetValue(Program.Title, "other");
                var menu = await Open(window);
                CheckState((MenuItem)menu.Items[1], null);
                Check((string)key.GetValue(Program.Title) == "other" && ((MenuItem)menu.Items[0]).IsEnabled &&
                    ((TextBlock)window.FindName("StartupNotice")).IsVisible, "protect conflicting entry");
                menu.IsOpen = false;
                key.DeleteValue(Program.Title);
            }
            await Toggle(window, false);
            Check(startup.Enabled, "recovered after external change");
            await ToggleTopmost(window, true);
            var settings = await Open(window);
            var time = (MenuItem)settings.Items[0];
            var item = (MenuItem)settings.Items[1];
            var top = (MenuItem)settings.Items[2];
            var toggle = (IToggleProvider)new MenuItemAutomationPeer(item).GetPattern(PatternInterface.Toggle);
            toggle.Toggle();
            await Task.Delay(100);
            Check(!startup.Enabled, "accessible toggle disables startup");
            CheckState(item, false);
            toggle.Toggle();
            await Task.Delay(100);
            Check(startup.Enabled, "accessible toggle enables startup");
            CheckState(item, true);
            var themes = ThemeCatalog.Load().Themes;
            foreach (var theme in themes.Concat(new Theme[] { null }))
            {
                pacer.Appearance.Select(theme);
                settings.UpdateLayout();
                Check(settings.Background == window.FindResource("Elevated") &&
                    top.Foreground == window.FindResource("Ink") &&
                    ((FrameworkElement)top.Template.FindName("Tick", top)).IsVisible &&
                    item.Foreground == window.FindResource("Ink") &&
                    ((FrameworkElement)item.Template.FindName("Tick", item)).IsVisible,
                    "menu surface, label and check mark");
                var triggers = time.Template.Triggers.OfType<Trigger>().ToArray();
                Check(triggers.Any(t => t.Property == MenuItem.IsHighlightedProperty) &&
                    triggers.Any(t => t.Property == UIElement.IsKeyboardFocusedProperty), "highlight and focus");
                item.IsEnabled = false;
                Check(item.Foreground == window.FindResource("Disabled"), "disabled state");
                item.IsEnabled = true;
            }
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            await Task.Delay(120);
            Check(settings.FontSize == window.FontSize * 1.5 && item.Foreground == window.FindResource("Ink") &&
                top.ActualWidth >= top.DesiredSize.Width && top.ActualHeight >= top.DesiredSize.Height &&
                item.ActualWidth >= item.DesiredSize.Width && item.ActualHeight >= item.DesiredSize.Height,
                "contrast and text scaling");
            settings.IsOpen = false;
            pacer.Appearance.Apply();
            await Task.Delay(150);
            await ToggleTopmost(window, false);
            Console.WriteLine("Settings menu, keyboard navigation, themes and isolated sign-in checks passed.");
        }
    }
}
