using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Pacer
{
    internal static class ResizeTests
    {
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);

        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Resize test failed at " + step);
        }

        static void CheckMinimum(Window window, ScrollViewer scroll, Button hide)
        {
            Check(window.MinWidth > 340 && Math.Abs(window.ActualWidth - window.MinWidth) < 1,
                "footer minimum width " + window.ActualWidth + "/" + window.MinWidth);
            Check(Math.Abs(window.ActualHeight - window.MinHeight) < 1, "minimum enforced " + window.ActualHeight + "/" + window.MinHeight +
                " " + ((TextBlock)window.FindName("Heading")).Text);
            double available = System.Windows.Forms.Screen.FromHandle(
                new WindowInteropHelper(window).Handle).WorkingArea.Height / VisualTreeHelper.GetDpi(window).DpiScaleY;
            if (window.MinHeight >= Math.Floor(available)) return;
            double bottom = hide.TranslatePoint(new Point(0, hide.ActualHeight), scroll).Y;
            Check(scroll.ScrollableHeight == 0 && bottom <= scroll.ViewportHeight &&
                scroll.ViewportHeight - bottom < 14, "footer fits at " + window.MinHeight +
                " gap " + (scroll.ViewportHeight - bottom) + " overflow " + scroll.ScrollableHeight);
        }

        static async Task CheckRestoredFooter(Controller pacer)
        {
            var w = pacer.Window;
            var scroll = (ScrollViewer)w.Content;
            var hide = (Button)w.FindName("Hide");
            var compact = (Button)w.FindName("CompactMode");
            var refresh = (Button)w.FindName("Refresh");
            double narrow = w.MinWidth;
            foreach (var action in new[] { compact, hide })
            {
                w.Width = 340;
                await Task.Delay(150);
                w.Height = w.MinHeight;
                await Task.Delay(150);
                CheckMinimum(w, scroll, hide);
                RestartTests.CheckFooter(w);
                Check(compact.Focus() && refresh.Focus() && hide.Focus(), "footer keyboard focus");
                action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(160);
                if (action == compact)
                    ((Button)w.FindName("ReturnDashboard")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else
                    TrayChoiceTests.RaiseClick(pacer, System.Windows.Forms.MouseButtons.Left, 1);
                await Task.Delay(180);
                Check(Math.Abs(w.ActualWidth - narrow) < 1 && w.MinWidth == narrow, "minimum on return");
                RestartTests.CheckFooter(w);
                w.Width = 480;
                await Task.Delay(180);
                RestartTests.CheckFooter(w);
                double gap = scroll.ViewportHeight - hide.TranslatePoint(new Point(0, hide.ActualHeight), scroll).Y;
                Check(Math.Abs(w.ActualHeight - w.MinHeight) < 1 && gap < 14,
                    "no leftover row after " + action.Name + " and widening, gap " + gap);
            }
            w.Width = narrow;
            await Task.Delay(180);
            Console.WriteLine("Single-row footer at {0} and after widening from compact and tray.", narrow);
        }

        static void CheckFrame(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            Bounds r;
            Check(GetWindowRect(handle, out r), "window bounds");
            // Ask Windows which parts of the real non-client frame can be dragged.
            int[] targets = { 13, 12, 14, 10, 0, 11, 16, 15, 17 };
            int[] xs = { r.Left + 2, (r.Left + r.Right) / 2, r.Right - 3 };
            int[] ys = { r.Top + 2, (r.Top + r.Bottom) / 2, r.Bottom - 3 };
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == 0) continue;
                int pos = (ys[i / 3] << 16) | (xs[i % 3] & 65535);
                int hit = (int)SendMessage(handle, 0x84, IntPtr.Zero, new IntPtr(pos));
                Check(hit == targets[i], "native resize edge " + targets[i] + " got " + hit);
            }
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
            Func<Window,Task> ready)
        {
            var window = pacer.Window;
            var scroll = (ScrollViewer)window.Content;
            var panel = (StackPanel)window.FindName("Details");
            var mode = (RadioButton)window.FindName("WeeklyMode");
            var hide = (Button)window.FindName("Hide");
            Check(window.SizeToContent == SizeToContent.Manual && window.ResizeMode == ResizeMode.CanResize, "manual sizing");
            CheckFrame(window);
            window.Width = 480;
            window.Height = 780;
            await Task.Delay(160);
            var dial = (Grid)window.FindName("Dial");
            Func<FrameworkElement, double> height = element =>
                element.TransformToAncestor(scroll).TransformBounds(new Rect(element.RenderSize)).Height;
            double original = height(dial);
            double originalButton = height(hide);
            double originalText = height((TextBlock)window.FindName("Goal"));
            window.Height = 600;
            await Task.Delay(160);
            Check(height(dial) < original && height(dial) >= original * .85 &&
                height(hide) < originalButton && height((TextBlock)window.FindName("Goal")) < originalText,
                "shorter window shrinks the dial, text and buttons");
            window.Width = 400;
            await Task.Delay(160);
            capture(window, "compact-daily");
            Check(scroll.ScrollableWidth < 1 && scroll.ScrollableHeight < 1, "compact daily fits");
            window.Height = 780;
            await Task.Delay(160);
            Check(height(dial) < original, "width alone compacts the dashboard");
            window.Width = 480;
            await Task.Delay(160);
            Check(Math.Abs(height(dial) - original) < 1, "restore original scale");
            // Exercise both sides of the footer breakpoint and the widths where
            // a transient vertical bar used to force the horizontal bar to appear.
            foreach (int width in new[] { 372, 373, 374, 387, 388, 389, 390 })
            {
                window.Width = width;
                await Task.Delay(100);
                window.Height = window.MinHeight;
                await Task.Delay(140);
                RestartTests.CheckFooter(window);
                Check(Math.Abs(window.ActualWidth - Math.Max(window.MinWidth, width)) < 1 &&
                    Math.Abs(window.ActualHeight - window.MinHeight) < 1,
                    "footer at minimum " + width);
            }
            window.Width = 340;
            window.Height = 395;
            await Task.Delay(160);
            capture(window, "narrow");
            Check(Grid.GetRow(panel) == 1, "narrow daily layout");
            CheckMinimum(window, scroll, hide);
            await CheckRestoredFooter(pacer);
            mode.IsChecked = true;
            pacer.Refresh();
            await ready(window);
            await Task.Delay(150);
            CheckMinimum(window, scroll, hide);
            await CheckRestoredFooter(pacer);
            capture(window, "narrow-bottom");
            var daily = (RadioButton)window.FindName("DailyMode");
            double weeklyHeight = window.ActualHeight;
            daily.IsChecked = true;
            await Task.Delay(180);
            CheckMinimum(window, scroll, hide);
            Check(window.ActualHeight < weeklyHeight, "return to shorter daily minimum");
            double custom = window.ActualHeight + 12;
            window.Height = custom;
            await Task.Delay(120);
            mode.IsChecked = true;
            await Task.Delay(180);
            CheckMinimum(window, scroll, hide);
            daily.IsChecked = true;
            await Task.Delay(180);
            Check(Math.Abs(window.ActualHeight - custom) < 1, "restore temporarily constrained height");
            window.Width = 480;
            await Task.Delay(180);
            window.Height = window.MinHeight;
            await Task.Delay(180);
            Check(Math.Abs(window.ActualHeight - window.MinHeight) < 1, "start at standard-width minimum");
            foreach (var choice in new[] { mode, daily })
            {
                choice.IsChecked = true;
                await Task.Delay(160);
                Console.WriteLine("{0} minimum at 480: {1}", choice.Name, window.MinHeight);
                Check(Math.Abs(window.ActualWidth - 480) < 1 && Math.Abs(window.ActualHeight - window.MinHeight) < 1 &&
                    scroll.ScrollableHeight == 0, "follow minimum at standard width " + window.ActualHeight + "/" + window.MinHeight);
            }
            window.Height = 650;
            await Task.Delay(180);
            var enlarged = window.RenderSize;
            foreach (var choice in new[] { mode, daily, mode })
            {
                choice.IsChecked = true;
                await Task.Delay(160);
                Check(window.RenderSize == enlarged, "preserve enlarged size across mode switches");
            }
            window.Width = 340;
            window.Height = 305;
            await Task.Delay(180);
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1.25);
            await Task.Delay(250);
            CheckMinimum(window, scroll, hide);
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 2);
            await Task.Delay(250);
            Check(window.MinWidth > 600 && scroll.ScrollableWidth == 0, "large text widens the dashboard");
            scroll.ScrollToBottom();
            await Task.Delay(120);
            RestartTests.CheckFooter(window, true);
            var corner = hide.TranslatePoint(new Point(hide.ActualWidth, hide.ActualHeight), scroll);
            Check(corner.X <= scroll.ViewportWidth + 1 && corner.Y <= scroll.ViewportHeight + 1,
                "oversized footer remains reachable");
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            window.Width = 420;
            window.Height = 600;
            await Task.Delay(160);
            capture(window, "compact-weekly");
            Check(scroll.ScrollableWidth < 1 && scroll.ScrollableHeight < 1, "compact weekly fits");
            window.Width = 950;
            window.Height = 535;
            await Task.Delay(160);
            capture(window, "wide");
            Check(Grid.GetColumn(panel) == 1 && scroll.ScrollableWidth < 1, "wide weekly layout");
            window.Width = 525;
            window.Height = 490;
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            await Task.Delay(160);
            capture(window, "scaled-window");
            Check(scroll.ScrollableWidth < 1 && Grid.GetColumn(panel) == 0 &&
                height(dial) > original * 1.25, "large text");
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            window.Width = 525;
            await Task.Delay(120);
            var size = window.RenderSize;
            hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var file = Path.Combine(directory, "window.txt");
            Check(!window.IsVisible && File.Exists(file), "hide and save");
            pacer.Show();
            await Task.Delay(140);
            Check(window.RenderSize == size, "tray normal");
            SystemCommands.MaximizeWindow(window);
            await Task.Delay(300);
            Check(window.WindowState == WindowState.Maximized, "maximize");
            pacer.Show();
            Check(window.WindowState == WindowState.Maximized, "open while maximized");
            SystemCommands.MinimizeWindow(window);
            await Task.Delay(260);
            Check(!window.IsVisible, "minimize hides");
            bool maximized;
            var saved = WindowPlacement.Decode(File.ReadAllText(file), out maximized);
            Check(maximized && Math.Abs(saved.Width - 525) < 2 && Math.Abs(saved.Height - size.Height) < 2,
                "save normal bounds when minimized from maximized");
            pacer.Show();
            await Task.Delay(280);
            Check(window.IsVisible && window.WindowState == WindowState.Maximized, "maximize from tray");
            SystemCommands.RestoreWindow(window);
            await Task.Delay(280);
            Check(window.WindowState == WindowState.Normal && window.RenderSize == size, "restore manual size");
            var next = new Dashboard(new AppearanceChoice(directory));
            var placement = new WindowPlacement(next.Window, directory);
            next.Window.Show();
            await Task.Delay(210);
            Check(placement.Warning == null && next.Window.WindowState == WindowState.Maximized, "reopen maximized");
            next.Window.WindowState = WindowState.Normal;
            await Task.Delay(180);
            Check(next.Window.RenderSize == size, "reopen normal bounds");
            var now = DateTimeOffset.Now;
            next.SetMode(new ModeChoice(directory));
            var full = new Plan(new Reading(100, now.AddHours(167)), now, TimeZoneInfo.Local, 100);
            next.Draw(full, now, false, null, null);
            foreach (int width in new[] { 810, 340, 880, 425 })
            {
                next.Window.Width = width;
                await Task.Delay(100);
                var track = (Canvas)next.Window.FindName("BalanceTrack");
                var marker = (Border)next.Window.FindName("Marker");
                var bar = (Border)next.Window.FindName("Bar");
                var card = (Border)next.Window.FindName("Overview");
                Check(track.ActualWidth > 0 && track.ActualWidth < card.ActualWidth &&
                    Math.Abs(bar.ActualWidth - track.ActualWidth) < 1 &&
                    Canvas.GetLeft(marker) + marker.ActualWidth <= track.ActualWidth + 1,
                    "full balance and marker fit after resize");
            }
            next.Window.Close();

            var work = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea;
            File.WriteAllText(file, WindowPlacement.Encode(
                new System.Drawing.Rectangle(work.Left, work.Bottom - 305, 340, 305), false));
            var restored = new Dashboard(new AppearanceChoice(directory));
            new WindowPlacement(restored.Window, directory);
            var offline = Path.Combine(directory, "offline-daily");
            restored.SetMode(new ModeChoice(offline));
            restored.Draw(null, DateTimeOffset.Now, false, "Offline", null);
            restored.Window.Show();
            await Task.Delay(250);
            CheckMinimum(restored.Window, (ScrollViewer)restored.Window.Content, restored.Hide);
            Bounds bounds;
            Check(GetWindowRect(new WindowInteropHelper(restored.Window).Handle, out bounds) &&
                bounds.Bottom <= work.Bottom + 1, "short saved dashboard stays on screen");
            restored.SetMode(new ModeChoice(directory));
            await Task.Delay(250);
            CheckMinimum(restored.Window, (ScrollViewer)restored.Window.Content, restored.Hide);
            restored.Window.Close();
            ((RadioButton)window.FindName("DailyMode")).IsChecked = true;
            Console.WriteLine("All native edges and corners, resize, scaling, tray and maximize/restore passed.");
        }
    }
}
