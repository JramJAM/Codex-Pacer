using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Pacer
{
    internal static class CompactTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Compact mode failed at " + step);
        }

        static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        internal static void CheckTheme(Window window)
        {
            var toggle = (Button)window.FindName("CompactMode");
            Click(toggle);
            window.UpdateLayout();
            var summary = (TextBlock)window.FindName("CompactSummary");
            Check(summary.IsVisible && ((SolidColorBrush)summary.Foreground).Color ==
                ((SolidColorBrush)window.FindResource("Ink")).Color && toggle.IsEnabled, "theme");
            Click(toggle);
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
            Func<Window,Task> ready)
        {
            var w = pacer.Window;
            var toggle = (Button)w.FindName("CompactMode");
            var refresh = (Button)w.FindName("Refresh");
            var actions = (StackPanel)w.FindName("Actions");
            var scroll = (ScrollViewer)w.Content;
            var summary = (TextBlock)w.FindName("CompactSummary");
            var weekly = (RadioButton)w.FindName("WeeklyMode");
            var daily = (RadioButton)w.FindName("DailyMode");
            w.Width = 490;
            w.Height = 710;
            await Task.Delay(150);
            Check(actions.Children.IndexOf(toggle) + 1 == actions.Children.IndexOf(refresh), "button order");
            foreach (var mode in new[] { daily, weekly })
            {
                mode.IsChecked = true;
                Click(toggle);
                await Task.Delay(160);
                Check(w.ActualWidth < 490 && w.ActualHeight < 300 && !daily.IsVisible &&
                    summary.IsVisible && ((Grid)w.FindName("Dial")).IsVisible &&
                    !((TextBlock)w.FindName("Forecast")).IsVisible &&
                    new ButtonAutomationPeer(toggle).GetName().Contains("full dashboard"), "focused view");
                Check(summary.Text.Contains(mode == daily ? "Next allowance" : "Pace target"), "metrics");
                Click(refresh);
                await ready(w);
                await Task.Delay(130);
                Check(scroll.ScrollableHeight < 1 && scroll.ScrollableWidth < 1 &&
                    toggle.IsVisible && refresh.IsVisible && refresh.IsEnabled, "refresh fits");
                capture(w, "focused-" + mode.Name);
                ((Button)w.FindName("Hide")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool max;
                var saved = WindowPlacement.Decode(File.ReadAllText(Path.Combine(directory, "window.txt")), out max);
                Check(!max && saved.Width == 490 && saved.Height == 710, "saved full size");
                pacer.Show();
                await Task.Delay(120);
                Check(summary.IsVisible && w.ActualHeight < 300, "tray preserves compact mode");
                Click(toggle);
                await Task.Delay(160);
                Check(Math.Abs(w.ActualWidth - 490) < 1 && Math.Abs(w.ActualHeight - 710) < 1 &&
                    daily.IsVisible && mode.IsChecked == true && !summary.IsVisible, "restore full view");
            }
            w.WindowState = WindowState.Maximized;
            await Task.Delay(300);
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            Click(toggle);
            await Task.Delay(220);
            Check(w.WindowState == WindowState.Normal && w.ActualWidth > 500 && toggle.IsVisible &&
                scroll.ScrollableWidth < 1, "large text from maximized");
            capture(w, "focused-contrast");
            Click(toggle);
            await Task.Delay(240);
            Check(w.WindowState == WindowState.Maximized, "restore maximized");
            w.WindowState = WindowState.Normal;
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            daily.IsChecked = true;
            await Task.Delay(240);
            Console.WriteLine("Compact daily, weekly, refresh, tray, large text and restore passed.");
        }
    }
}
