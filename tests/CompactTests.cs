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

        static void CheckCorners(Window window, bool compact)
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
            var toggle = (Button)window.FindName("CompactMode");
            Click(toggle);
            window.UpdateLayout();
            var summary = (TextBlock)window.FindName("CompactSummary");
            var card = (Button)window.FindName("SwitchPacing");
            Check(card.IsVisible && card.IsEnabled && HitsCard(window, (Grid)window.FindName("Dial"),
                new Point(66, 66)), "themed card");
            Check(summary.IsVisible && ((SolidColorBrush)summary.Foreground).Color ==
                ((SolidColorBrush)window.FindResource("Ink")).Color && toggle.IsEnabled, "theme");
            CheckReturn(window);
            Press(card, Key.Escape);
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
            Func<Window,Task> ready)
        {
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
            w.Width = 490;
            w.Height = 710;
            await Task.Delay(150);
            double dashboardMinimum = w.MinWidth;
            Check(actions.Children.IndexOf(toggle) + 1 == actions.Children.IndexOf(refresh), "button order");
            foreach (var mode in new[] { daily, weekly })
            {
                mode.IsChecked = true;
                bool pinned = mode == weekly;
                if (pinned) await SettingsTests.ToggleTopmost(w, true);
                var full = w.RestoreBounds;
                Click(toggle);
                await Task.Delay(160);
                CheckCorners(w, true);
                SettingsTests.CheckTopmost(w, pinned);
                Check(w.ShowInTaskbar && w.WindowStyle == WindowStyle.None && w.ResizeMode == ResizeMode.NoResize &&
                    Math.Abs(w.ActualWidth - 322) < 1 && w.ActualHeight < 156 && !daily.IsVisible &&
                    summary.IsVisible && ((Grid)w.FindName("Dial")).IsVisible &&
                    !((TextBlock)w.FindName("Forecast")).IsVisible &&
                    !toggle.IsVisible && !refresh.IsVisible && !footerStatus.IsVisible &&
                    card.IsKeyboardFocused && new ButtonAutomationPeer(card).GetHelpText().Contains("Escape"),
                    "focused card without footer");
                Check(summary.Text.Contains(mode == daily ? "Next allowance" : "Pace target"), "metrics");
                await CheckCard(w, directory, mode);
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
                var moved = w.RestoreBounds;
                var back = CheckReturn(w);
                Click(back);
                await Task.Delay(160);
                CheckCorners(w, false);
                Check(w.MinWidth == dashboardMinimum && w.WindowStyle == WindowStyle.SingleBorderWindow && w.ResizeMode == ResizeMode.CanResize &&
                    w.IsVisible && toggle.IsVisible && refresh.IsVisible && footerStatus.IsVisible &&
                    !status.IsVisible && Math.Abs(w.Left - full.Left) < 1 && Math.Abs(w.Top - full.Top) < 1,
                    "arrow restores controls and position");
                Check(!back.IsVisible && toggle.IsKeyboardFocused && mode.IsChecked == true &&
                    Math.Abs(w.ActualWidth - full.Width) < 1 && Math.Abs(w.ActualHeight - full.Height) < 1,
                    "arrow restores size, mode and focus");
                Press(toggle, Key.Escape);
                Check(!w.IsVisible, "full Escape hides");
                pacer.Show();
                Click(toggle);
                await Task.Delay(120);
                Check(Math.Abs(w.Left - moved.Left) < 1 && Math.Abs(w.Top - moved.Top) < 1,
                    "session widget position");
                SystemCommands.MinimizeWindow(w);
                await Task.Delay(220);
                Check(!w.IsVisible, "compact minimize hides");
                bool max;
                var saved = WindowPlacement.Decode(File.ReadAllText(Path.Combine(directory, "window.txt")), out max);
                Check(!max && saved.Width == 490 && saved.Height == 710, "saved full size");
                TrayChoiceTests.RaiseClick(pacer, MouseButtons.Right, 2);
                Check(!w.IsVisible, "right double-click leaves compact hidden");
                TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 1);
                await Task.Delay(120);
                CheckCorners(w, true);
                Check(summary.IsVisible && w.ActualHeight < 300, "tray preserves compact mode");
                SettingsTests.CheckTopmost(w, pinned);
                TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 2);
                await Task.Delay(160);
                Check(toggle.IsVisible && !card.IsVisible && mode.IsChecked == true,
                    "tray click then double-click restores dashboard and mode");
                Check(w.IsActive && toggle.IsKeyboardFocused, "tray double-click activates and focuses dashboard");
                SettingsTests.CheckTopmost(w, pinned);
                Check(w.WindowState == WindowState.Normal && Math.Abs(w.Left - full.Left) < 1 &&
                    Math.Abs(w.Top - full.Top) < 1 && Math.Abs(w.ActualWidth - full.Width) < 1 &&
                    Math.Abs(w.ActualHeight - full.Height) < 1, "tray double-click restores dashboard bounds");
                CheckCorners(w, false);
                bool compact;
                WindowPlacement.Decode(File.ReadAllText(Path.Combine(directory, "widget.txt")), out compact);
                Check(!compact, "tray double-click saves dashboard view");
                Click(toggle);
                await Task.Delay(120);
                Press(card, Key.Escape);
                await Task.Delay(160);
                Check(Math.Abs(w.ActualWidth - 490) < 1 && Math.Abs(w.ActualHeight - 710) < 1 &&
                    daily.IsVisible && mode.IsChecked == true && !summary.IsVisible &&
                    !((Button)w.FindName("SwitchPacing")).IsVisible, "restore full view");
                if (pinned) await SettingsTests.ToggleTopmost(w, false);
            }
            w.WindowState = WindowState.Maximized;
            await Task.Delay(300);
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            Click(toggle);
            await Task.Delay(220);
            CheckCorners(w, true);
            Check(w.WindowState == WindowState.Normal && Math.Abs(w.ActualWidth - 483) < 1 && !toggle.IsVisible && status.IsVisible &&
                scroll.ScrollableWidth < 1 && scroll.ScrollableHeight < 1, "large text from maximized");
            capture(w, "focused-contrast");
            Click(CheckReturn(w));
            await Task.Delay(240);
            Check(w.WindowState == WindowState.Maximized, "restore maximized");
            Click(toggle);
            await Task.Delay(160);
            TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 1);
            TrayChoiceTests.RaiseClick(pacer, MouseButtons.Left, 2);
            await Task.Delay(240);
            Check(w.WindowState == WindowState.Maximized && toggle.IsVisible,
                "tray double-click restores maximized dashboard " + w.WindowState);
            Check(w.IsActive, "tray double-click activates maximized dashboard");
            w.WindowState = WindowState.Normal;
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            daily.IsChecked = true;
            await Task.Delay(240);
            Console.WriteLine("Compact daily, weekly, refresh, tray, large text and restore passed.");
        }
    }
}
