// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MouseButtons = System.Windows.Forms.MouseButtons;

namespace Pacer
{
    internal static class CompactTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Compact mode failed at " + step);
        }

        [DllImport("user32.dll")]
        static extern int GetWindowRgn(IntPtr hwnd, IntPtr region);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

        [DllImport("gdi32.dll")]
        static extern bool PtInRegion(IntPtr region, int x, int y);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr region);

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);

        internal static void CheckOpacity(Window window, int? compactPercent, bool locked = false, Window dashboard = null)
        {
            var slider = (Slider)(dashboard ?? window).FindName("CompactOpacity");
            Check(window.FindName("OpacityIcon") == null && (!compactPercent.HasValue ||
                (!slider.IsVisible && slider.Value == compactPercent.Value)), "opacity is a dashboard setting");

            // Inspect the native surface. WPF's Opacity property alone cannot establish window alpha.
            var handle = new WindowInteropHelper(window).Handle;
            const int extendedStyle = -20, layered = 0x80000, transparent = 0x20, noActivate = 0x08000000;
            int style = GetWindowLong(handle, extendedStyle);
            Check((style & (transparent | noActivate)) == (locked ? transparent | noActivate : 0) &&
                (!locked || (style & layered) != 0), "native click-through " + locked);
            int percent = compactPercent ?? 100;
            if (percent == 100 && (style & layered) == 0) return;
            uint key, flags;
            byte alpha;
            Check(GetLayeredWindowAttributes(handle, out key, out alpha, out flags) &&
                (flags & 2) != 0 && Math.Abs(alpha - 255.0 * percent / 100) <= .5,
                "native window opacity " + percent + "% got alpha " + alpha + ", flags " + flags);
        }

        internal static void CheckCardLayout(Window window)
        {
            var scroll = (ScrollViewer)window.Content;
            Check(scroll.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled &&
                scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled &&
                scroll.ComputedHorizontalScrollBarVisibility != Visibility.Visible &&
                scroll.ComputedVerticalScrollBarVisibility != Visibility.Visible, "no widget scrollbars");
            foreach (string id in new[] { "Notice", "AppearanceNotice", "CompactStatus", "ReturnDashboard",
                "Dial", "Advice", "Goal", "CompactSummary" })
            {
                var part = (FrameworkElement)window.FindName(id);
                if (!part.IsVisible) continue;
                var rect = part.TransformToAncestor(window).TransformBounds(new Rect(part.RenderSize));
                var client = new Rect(window.RenderSize);
                client.Inflate(.5, .5);
                Check(client.Contains(rect), id + " fits " + rect + " in " + window.RenderSize);
            }
            var summary = (TextBlock)window.FindName("CompactSummary");
            var text = summary.TransformToAncestor(window).TransformBounds(new Rect(summary.RenderSize));
            var dial = (Grid)window.FindName("Dial");
            // The previous 322-unit layout provided about 208 units before the body transform.
            Check(dial.ActualWidth >= 131 && summary.ActualWidth >= 207 &&
                dial.TranslatePoint(new Point(dial.ActualWidth, 0), summary).X < 0,
                "full-size dial beside the original text column " + dial.RenderSize + " / " + summary.RenderSize);
            Check(summary.IsVisible && new Rect(window.RenderSize).Contains(text) &&
                !((Slider)window.FindName("CompactOpacity")).IsVisible, "summary fits without slider " + text);
        }

        internal static void CheckSlider(Window window)
        {
            var menu = ((Button)window.FindName("Settings")).ContextMenu;
            var slider = (Slider)window.FindName("CompactOpacity");
            var label = (TextBlock)window.FindName("OpacityPercent");
            var track = (Track)slider.Template.FindName("PART_Track", slider);
            var thumb = track.Thumb;
            Check(slider.IsVisible && slider.IsEnabled && slider.IsTabStop &&
                slider.Minimum == 50 && slider.Maximum == 100 &&
                new SliderAutomationPeer(slider).GetName() == "Mini and Compact opacity (percent)",
                "accessible compact opacity slider");
            var area = new Rect(menu.RenderSize);
            var bar = slider.TransformToAncestor(menu).TransformBounds(new Rect(slider.RenderSize));
            var value = label.TransformToAncestor(menu).TransformBounds(new Rect(label.RenderSize));
            Check(label.Text == slider.Value.ToString("0") + "%" && value.Bottom <= bar.Top &&
                bar.Width > thumb.ActualWidth && bar.Height > 0 && area.Contains(bar) && area.Contains(value),
                "opacity slider and percentage fit menu " + label.Text + " " + bar + " " + value);
            var center = new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2);
            var hit = menu.InputHitTest(thumb.TranslatePoint(center, menu)) as DependencyObject;
            Check(hit != null && (hit == thumb || thumb.IsAncestorOf(hit)), "opacity thumb receives hits");
            foreach (double edge in new[] { .1, .9 })
            {
                var point = track.TranslatePoint(new Point(track.ActualWidth * edge, track.ActualHeight / 2), menu);
                hit = menu.InputHitTest(point) as DependencyObject;
                Check(hit != null && (hit == slider || slider.IsAncestorOf(hit)), "opacity track receives hits");
            }
            Check(thumb.Background == ((MenuItem)window.FindName("OpacitySetting")).Foreground,
                "opacity thumb follows the active theme");
        }

        static async Task ChangeOpacity(Window window, string directory)
        {
            var slider = (Slider)window.FindName("CompactOpacity");
            var mode = (RadioButton)window.FindName("WeeklyMode");
            var weekly = mode.IsChecked;
            var bounds = window.RestoreBounds;
            var menu = await SettingsTests.Open(window);
            Check(slider.Value == (weekly == true ? 75 : 100), "saved opacity on menu reopen");
            var startup = (MenuItem)window.FindName("Startup");
            startup.Focus();
            startup.MoveFocus(new TraversalRequest(FocusNavigationDirection.Down));
            Check(slider.IsKeyboardFocused, "navigate down to opacity from startup, got " + Keyboard.FocusedElement);
            var peer = new SliderAutomationPeer(slider);
            var range = (IRangeValueProvider)peer.GetPattern(PatternInterface.RangeValue);
            foreach (int percent in new[] { 50, 100, 75 })
            {
                range.SetValue(percent);
                menu.UpdateLayout();
                CheckOpacity(window, null);
                CheckSlider(window);
                Check(menu.IsOpen && window.RestoreBounds == bounds && mode.IsChecked == weekly &&
                    slider.IsKeyboardFocused, "opacity leaves dashboard, menu and focus intact");
            }
            Slider.IncreaseSmall.Execute(null, slider);
            Check(slider.Value == 76, "increment one percent");
            Slider.DecreaseSmall.Execute(null, slider);
            Press(slider, Key.Up);
            Check(startup.IsKeyboardFocused && slider.Value == 75, "Up returns to startup");
            startup.MoveFocus(new TraversalRequest(FocusNavigationDirection.Down));
            Press(slider, Key.Down);
            var field = (TextBox)window.FindName("WeeklyRingPoints");
            var ring = (Slider)window.FindName("WeeklyRingSlider");
            Check(field.IsKeyboardFocused && slider.Value == 75, "Down moves to weekly range");
            field.Text = "20";
            Check(ring.Value == 20 && menu.IsOpen, "weekly field updates slider");
            field.Text = "101";
            Press(field, Key.Enter);
            Check(field.Text == "20" && ring.Value == 20 && menu.IsOpen, "revert out-of-range draft");
            Press(field, Key.Down);
            Check(ring.IsKeyboardFocused, "weekly range slider focus");
            Slider.IncreaseSmall.Execute(null, ring);
            Check(field.Text == "21" && ring.Value == 21 && menu.IsOpen, "weekly range one-point step");
            ring.Value = 10;
            Press(ring, Key.Down);
            Check(((MenuItem)menu.Items[0]).IsKeyboardFocused, "Down wraps to first command");
            await Task.Delay(400);
            Check(File.ReadAllText(Path.Combine(directory, "opacity.txt")).Trim() == "75", "save compact opacity");
            menu.IsOpen = false;
            await Task.Delay(90);
        }

        static void CheckDamagedOpacity(string directory)
        {
            var profile = Path.Combine(directory, "bad-opacity");
            Directory.CreateDirectory(profile);
            var file = Path.Combine(profile, "opacity.txt");
            File.WriteAllText(file, "49");
            var view = new Dashboard(new AppearanceChoice(profile));
            var opacity = new WidgetOpacity(view.Window, profile);
            Check(opacity.Notice != null && ((Slider)view.Window.FindName("CompactOpacity")).Value == 100 &&
                File.ReadAllText(file) == "49", "invalid opacity falls back without losing the original");
            opacity.Set(80);
            Check(File.ReadAllText(file) == "80" &&
                File.ReadAllText(Directory.GetFiles(profile, "*.damaged")[0]) == "49", "opacity repair");
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                opacity.Set(90);
                Check(opacity.Notice != null && File.ReadAllText(file) == "80", "failed save preserves opacity");
            }
            view.Window.Close();
        }

        internal static void CheckCorners(Window window, bool compact, bool mini = false)
        {
            var region = CreateRectRgn(0, 0, 0, 0);
            Check(region != IntPtr.Zero, "test region");
            try
            {
                int shape = GetWindowRgn(new WindowInteropHelper(window).Handle, region);
                if (!compact)
                {
                    Check(shape == 0, "remove widget region on Escape");
                    return;
                }
                var dpi = VisualTreeHelper.GetDpi(window);
                int x = (int)Math.Round(window.ActualWidth * dpi.DpiScaleX) - 1;
                int y = (int)Math.Round(window.ActualHeight * dpi.DpiScaleY) - 1;
                Check(PtInRegion(region, x / 10, y / 10) != mini, "circle or rounded rectangle");
                Check(shape != 0 && !PtInRegion(region, 0, 0) && !PtInRegion(region, x, 0) &&
                    !PtInRegion(region, 0, y) && !PtInRegion(region, x, y) &&
                    PtInRegion(region, x / 2, y / 2) && PtInRegion(region, x, y / 2) &&
                    PtInRegion(region, x / 2, y), "rounded native widget hit area");
            }
            finally { DeleteObject(region); }
        }

        static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        internal static void Press(UIElement target, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target),
                Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(args);
            Check(args.Handled, "shortcut " + key);
        }

        static bool HitsCard(Window window, FrameworkElement target, Point point)
        {
            var hit = window.InputHitTest(target.TranslatePoint(point, window)) as DependencyObject;
            var card = (Button)window.FindName("SwitchPacing");
            return hit != null && (hit == card || card.IsAncestorOf(hit));
        }

        static async Task CheckCard(Window window, string directory, RadioButton startingMode)
        {
            var card = (Button)window.FindName("SwitchPacing");
            var weekly = (RadioButton)window.FindName("WeeklyMode");
            var peer = new ButtonAutomationPeer(card);
            var invoke = (IInvokeProvider)peer.GetPattern(PatternInterface.Invoke);
            var size = window.RenderSize;
            Check(card.IsVisible && card.Focus() && card.IsKeyboardFocused, "card keyboard focus");
            Check(HitsCard(window, (Border)window.FindName("Overview"), new Point(4, 4)), "card padding");
            foreach (var id in new[] { "Dial", "CompactSummary" })
            {
                var target = (FrameworkElement)window.FindName(id);
                var center = new Point(target.ActualWidth / 2, target.ActualHeight / 2);
                Check(HitsCard(window, target, center), "hit test " + id);
                bool next = weekly.IsChecked != true;
                string action = next ? "Switch to Weekly Pace" : "Switch to Daily Allowance";
                Check(card.Content == null && window.FindName("ModeAction") == null,
                    "no permanent switch instruction");
                Check(peer.GetName() == action && Equals(card.ToolTip, action) &&
                    ToolTipService.GetPlacement(card) == PlacementMode.Mouse &&
                    ToolTipService.GetShowsToolTipOnKeyboardFocus(card) == false,
                    "accessible action and hover tooltip");
                invoke.Invoke();
                await Task.Delay(100);
                Check(weekly.IsChecked == next && new ModeChoice(directory).Weekly == next &&
                    card.IsVisible && window.RenderSize == size, "switch and persist " + id);
            }
            DashboardMouseTests.PrimeMouse(card);
            foreach (var keyEvent in new[] { Keyboard.KeyDownEvent, Keyboard.KeyUpEvent })
                card.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(card),
                    Environment.TickCount, Key.Space) { RoutedEvent = keyEvent });
            Check(startingMode.IsChecked == false, "Space activates card");
            Click(card);
            Check(startingMode.IsChecked == true, "return to starting mode");
        }

        static Button CheckReturn(Window window)
        {
            var back = (Button)window.FindName("ReturnDashboard");
            var status = (TextBlock)window.FindName("CompactStatus");
            var edge = status.TranslatePoint(new Point(status.ActualWidth, status.ActualHeight / 2), back);
            var center = new Point(back.ActualWidth / 2, back.ActualHeight / 2);
            var hit = window.InputHitTest(back.TranslatePoint(center, window)) as DependencyObject;
            Check(back.IsVisible && back.IsEnabled && new ButtonAutomationPeer(back).GetName() == "Return to dashboard"
                && Equals(back.ToolTip, "Return to dashboard (Esc)") && edge.X < 0 && edge.X > -10
                && Math.Abs(edge.Y - center.Y) < 3 && hit != null && (hit == back || back.IsAncestorOf(hit)),
                "return button placement and hit target " + edge);
            return back;
        }

        internal static void CheckTheme(Window window)
        {
            RolloverTests.CheckHidden(window);
            var toggle = (Button)window.FindName("CompactMode");
            DashboardMouseTests.ShiftClick(toggle);
            window.UpdateLayout();
            var summary = (TextBlock)window.FindName("CompactSummary");
            var card = (Button)window.FindName("SwitchPacing");
            Check(card.IsVisible && card.IsEnabled && HitsCard(window, (Grid)window.FindName("Dial"),
                new Point(66, 66)), "themed card");
            Check(summary.IsVisible && ((SolidColorBrush)summary.Foreground).Color ==
                ((SolidColorBrush)window.FindResource("Ink")).Color && toggle.IsEnabled, "theme");
            CheckReturn(window);
            CheckCardLayout(window);
            RolloverTests.CheckCompact(window);
            Press(card, Key.Escape);
            DashboardMouseTests.ShiftClick((Button)window.FindName("MiniMode"));
            window.UpdateLayout();
            MiniTests.CheckRing(window);
            Press(card, Key.Escape);
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
            Func<Window,Task> ready)
        {
            CheckDamagedOpacity(directory);
            var origin = new Point();
            double dx = SystemParameters.MinimumHorizontalDragDistance;
            double dy = SystemParameters.MinimumVerticalDragDistance;
            Check(!WidgetDrag.BeyondThreshold(origin, new Point(dx / 2, -dy / 2)) &&
                WidgetDrag.BeyondThreshold(origin, new Point(-dx, 0)) &&
                WidgetDrag.BeyondThreshold(origin, new Point(0, dy)), "Windows drag threshold");
            var w = pacer.Window;
            var toggle = (Button)w.FindName("CompactMode");
            var refresh = (Button)w.FindName("Refresh");
            var card = (Button)w.FindName("SwitchPacing");
            var status = (TextBlock)w.FindName("CompactStatus");
            var footerStatus = (TextBlock)w.FindName("Status");
            var actions = (StackPanel)w.FindName("Actions");
            var scroll = (ScrollViewer)w.Content;
            var summary = (TextBlock)w.FindName("CompactSummary");
            var weekly = (RadioButton)w.FindName("WeeklyMode");
            var daily = (RadioButton)w.FindName("DailyMode");
            double dashboardMinimum = w.MinWidth;
            Check(actions.Children.IndexOf(toggle) + 1 == actions.Children.IndexOf(refresh), "button order");
            foreach (var mode in new[] { daily, weekly })
            {
                mode.IsChecked = true;
                await Task.Delay(150);
                RestartTests.CheckFixedDashboard(w);
                bool pinned = mode == weekly;
                if (pinned) await SettingsTests.ToggleTopmost(w, true);
                await ChangeOpacity(w, directory);
                var full = w.RestoreBounds;
                DashboardMouseTests.ShiftClick(toggle);
                await Task.Delay(160);
                CheckCorners(w, true);
                SettingsTests.CheckTopmost(w, pinned);
                Check(w.ShowInTaskbar && w.WindowStyle == WindowStyle.None && w.ResizeMode == ResizeMode.NoResize &&
                    Math.Abs(w.ActualWidth - 300) < 1 && Math.Abs(w.ActualHeight - 134) < 1 && !daily.IsVisible &&
                    summary.IsVisible && ((Grid)w.FindName("Dial")).IsVisible &&
                    !((TextBlock)w.FindName("Forecast")).IsVisible &&
                    !toggle.IsVisible && !refresh.IsVisible && !footerStatus.IsVisible &&
                    card.IsKeyboardFocused && new ButtonAutomationPeer(card).GetHelpText().Contains("Escape"),
                    "focused card without footer");
                Check(summary.Text.Contains(mode == daily ? "Next allowance" : "Pace target"), "metrics");
                CheckOpacity(w, 75);
                CheckCardLayout(w);
                await CheckCard(w, directory, mode);
                CheckOpacity(w, 75);
                Press(card, Key.F5);
                await ready(w);
                await Task.Delay(130);
                capture(w, "focused-" + mode.Name);
                Check(scroll.ScrollableHeight < 1 && scroll.ScrollableWidth < 1 &&
                    mode.IsChecked == true && refresh.IsEnabled && status.IsVisible &&
                    status.Text == footerStatus.Text && status.Text.StartsWith("Updated ") &&
                    status.TextAlignment == TextAlignment.Right &&
                    status.TranslatePoint(new Point(), card).Y < 16 &&
                    HitsCard(w, status, new Point(status.ActualWidth - 5, 5)), "refreshed status inside card " +
                    scroll.ScrollableWidth + " x " + scroll.ScrollableHeight);
                var rect = card.TransformToAncestor(w).TransformBounds(new Rect(card.RenderSize));
                Check(Math.Abs(rect.X) < 1 && Math.Abs(rect.Y) < 1 &&
                    Math.Abs(rect.Width - w.ActualWidth) < 1 && Math.Abs(rect.Height - w.ActualHeight) < 1,
                    "card fills widget " + rect + " in " + w.RenderSize);
                w.Left += 20;
                w.Top += 10;
                CheckOpacity(w, 75);
                var moved = w.RestoreBounds;
                var back = CheckReturn(w);
                Click(back);
                await Task.Delay(160);
                CheckCorners(w, false);
                CheckOpacity(w, null);
                Check(w.MinWidth == dashboardMinimum && w.WindowStyle == WindowStyle.SingleBorderWindow && w.ResizeMode == ResizeMode.CanMinimize &&
                    w.IsVisible && toggle.IsVisible && refresh.IsVisible && footerStatus.IsVisible &&
                    !status.IsVisible && Math.Abs(w.Left - full.Left) < 1 && Math.Abs(w.Top - full.Top) < 1,
                    "arrow restores controls and position");
                Check(!back.IsVisible && toggle.IsKeyboardFocused && mode.IsChecked == true &&
                    Math.Abs(w.ActualWidth - full.Width) < 1 && Math.Abs(w.ActualHeight - full.Height) < 1,
                    "arrow restores size, mode and focus " + w.RestoreBounds + " expected " + full + " " + ((TextBlock)w.FindName("Notice")).Text);
                Press(toggle, Key.Escape);
                Check(!w.IsVisible, "full Escape hides");
                pacer.Show();
                DashboardMouseTests.ShiftClick(toggle);
                await Task.Delay(120);
                Check(Math.Abs(w.Left - moved.Left) < 1 && Math.Abs(w.Top - moved.Top) < 1,
                    "session widget position");
                SystemCommands.MinimizeWindow(w);
                await Task.Delay(220);
                Check(!w.IsVisible, "compact minimize hides");
                bool max;
                var saved = WindowPlacement.Decode(File.ReadAllText(Path.Combine(directory, "window.txt")), out max);
                Check(!max && Math.Abs(saved.Width - full.Width) < 1 && Math.Abs(saved.Height - full.Height) < 1,
                    "saved full size");
                TrayChoiceTests.RaiseClick(pacer, MouseButtons.Right, 2);
                Check(!w.IsVisible, "right double-click leaves compact hidden");
                TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 1);
                Check(!w.IsVisible && mode.IsChecked == true, "first click has no immediate effect");
                TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 2);
                await TrayChoiceTests.WaitForClick();
                Check(new ModeChoice(directory).Weekly == pinned, "double-click never changes saved pace");
                Check(toggle.IsVisible && !card.IsVisible && mode.IsChecked == true,
                    "tray click then double-click restores dashboard and mode");
                Check(w.IsActive && toggle.IsKeyboardFocused, "tray double-click activates and focuses dashboard");
                SettingsTests.CheckTopmost(w, pinned);
                Check(w.WindowState == WindowState.Normal && Math.Abs(w.Left - full.Left) < 1 &&
                    Math.Abs(w.Top - full.Top) < 1 && Math.Abs(w.ActualWidth - full.Width) < 1 &&
                    Math.Abs(w.ActualHeight - full.Height) < 1, "tray double-click restores dashboard bounds");
                CheckCorners(w, false);
                CheckOpacity(w, null);
                bool compact;
                WindowPlacement.Decode(File.ReadAllText(Path.Combine(directory, "widget.txt")), out compact);
                Check(!compact, "tray double-click saves dashboard view");
                DashboardMouseTests.ShiftClick(toggle);
                await Task.Delay(120);
                Press(card, Key.Escape);
                await Task.Delay(160);
                RestartTests.CheckFixedDashboard(w);
                Check(Math.Abs(w.ActualWidth - full.Width) < 1 && Math.Abs(w.ActualHeight - full.Height) < 1 &&
                    daily.IsVisible && mode.IsChecked == true && !summary.IsVisible &&
                    !((Button)w.FindName("SwitchPacing")).IsVisible, "restore full view");
                if (pinned) await SettingsTests.ToggleTopmost(w, false);
            }
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            await Task.Delay(200);
            RestartTests.CheckFixedDashboard(w);
            DashboardMouseTests.ShiftClick(toggle);
            await Task.Delay(220);
            CheckCorners(w, true);
            Check(w.WindowState == WindowState.Normal && Math.Abs(w.ActualWidth - 450) < 1 &&
                Math.Abs(w.ActualHeight - 201) < 1 && !toggle.IsVisible && status.IsVisible &&
                scroll.ScrollableWidth < 1 && scroll.ScrollableHeight < 1, "large text in compact mode");
            CheckCardLayout(w);
            CheckOpacity(w, 75);
            capture(w, "focused-contrast");
            Click(CheckReturn(w));
            await Task.Delay(240);
            RestartTests.CheckFixedDashboard(w);
            DashboardMouseTests.ShiftClick(toggle);
            await Task.Delay(160);
            TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 1);
            TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 2);
            await Task.Delay(240);
            RestartTests.CheckFixedDashboard(w);
            Check(toggle.IsVisible && w.IsActive, "tray double-click activates scaled dashboard");
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            daily.IsChecked = true;
            await Task.Delay(240);
            Console.WriteLine("Compact daily, weekly, Settings opacity, refresh, tray, large text and restore passed.");
        }
    }
}
