// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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
                scroll.ViewportHeight - bottom < 8 * ((StackPanel)window.FindName("Body")).LayoutTransform.Value.M22 + 3, "footer fits at " + window.MinHeight +
                " gap " + (scroll.ViewportHeight - bottom) + " overflow " + scroll.ScrollableHeight);
        }

        internal static async Task CheckForecast(Dashboard view, Action<Window,string> capture)
        {
            var w = view.Window;
            var forecast = (TextBlock)w.FindName("Forecast");
            var scroll = (ScrollViewer)w.Content;
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0, 1.0 })
            {
                view.Appearance.Style(Colors.Black, Colors.White, Colors.DodgerBlue, false, scale);
                await Task.Delay(180);
                CheckMinimum(w, scroll, view.Hide);
                var start = forecast.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                var end = forecast.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
                double gap = forecast.ActualWidth - end.Right;
                Console.WriteLine("Weekly minimum {0}, text scale {1}, forecast {2}, spare {3:F2}",
                    w.RenderSize, scale, forecast.RenderSize, gap);
                Check(forecast.IsVisible && forecast.TextWrapping == TextWrapping.Wrap &&
                    Math.Abs(start.Top - end.Top) < 1 && gap >= -0.5 && gap < 3,
                    "one complete, snug forecast line at " + scale);
                if (scale == 1.5) capture(w, "weekly-large");
                scroll.ScrollToBottom();
                await Task.Delay(80);
                RestartTests.CheckFooter(w, true);
            }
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
                CheckMinimum(w, scroll, hide);
                RestartTests.CheckFooter(w);
                Check(compact.Focus() && refresh.Focus() && hide.Focus(), "footer keyboard focus");
                if (action == compact) DashboardMouseTests.ShiftClick(compact);
                else action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(160);
                if (action == compact)
                    ((Button)w.FindName("ReturnDashboard")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else
                {
                    TrayChoiceTests.RaiseClick(pacer, System.Windows.Forms.MouseButtons.Left, 1);
                    Check(!w.IsVisible, "single tray click leaves dashboard hidden");
                    TrayChoiceTests.RaiseClick(pacer, System.Windows.Forms.MouseButtons.Left, 2);
                }
                await Task.Delay(180);
                Check(Math.Abs(w.ActualWidth - narrow) < 1 && w.MinWidth == narrow, "minimum on return");
                RestartTests.CheckFooter(w);
                CheckMinimum(w, scroll, hide);
            }
        }

        static void CheckFrame(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            Bounds r;
            Check(GetWindowRect(handle, out r), "window bounds");
            // Ask Windows which parts of the real non-client frame can be dragged.
            int[] xs = { r.Left + 2, (r.Left + r.Right) / 2, r.Right - 3 };
            int[] ys = { r.Top + 2, (r.Top + r.Bottom) / 2, r.Bottom - 3 };
            for (int i = 0; i < xs.Length * ys.Length; i++)
            {
                if (i == 4) continue; // Skip the client area.
                int pos = (ys[i / 3] << 16) | (xs[i % 3] & 65535);
                int hit = (int)SendMessage(handle, 0x84, IntPtr.Zero, new IntPtr(pos));
                Check(hit < 10 || hit > 17, "unexpected resize handle " + hit);
            }
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture,
            Func<Window,Task> ready)
        {
            var window = pacer.Window;
            var scroll = (ScrollViewer)window.Content;
            var mode = (RadioButton)window.FindName("WeeklyMode");
            var daily = (RadioButton)window.FindName("DailyMode");
            var hide = (Button)window.FindName("Hide");
            RestartTests.CheckFixedDashboard(window);
            CheckFrame(window);
            capture(window, "fixed-daily");
            Console.WriteLine("Daily minimum {0} at DPI scale {1}", window.RenderSize,
                VisualTreeHelper.GetDpi(window).DpiScaleX);
            var size = window.RenderSize;
            await CheckRestoredFooter(pacer);
            mode.IsChecked = true;
            pacer.Refresh();
            await ready(window);
            await Task.Delay(180);
            CheckMinimum(window, scroll, hide);
            await CheckRestoredFooter(pacer);
            Console.WriteLine("Weekly after compact {0}, daily {1}", window.RenderSize, size);
            Check(Math.Abs(window.ActualWidth - size.Width) < 1 && window.ActualHeight > size.Height,
                "weekly forecast adds height only");
            daily.IsChecked = true;
            await Task.Delay(180);
            Check(window.RenderSize == size, "return to shorter daily minimum");

            SystemCommands.MaximizeWindow(window);
            await Task.Delay(300);
            RestartTests.CheckFixedDashboard(window);
            Check(window.RenderSize == size, "maximize command ignored");
            SystemCommands.MinimizeWindow(window);
            await Task.Delay(260);
            var file = Path.Combine(directory, "window.txt");
            Check(!window.IsVisible && File.Exists(file), "minimize hides and saves");
            bool maximized;
            var saved = WindowPlacement.Decode(File.ReadAllText(file), out maximized);
            Check(!maximized && Math.Abs(saved.Width - size.Width) < 1 && Math.Abs(saved.Height - size.Height) < 1,
                "save fixed bounds");
            pacer.Show();
            await Task.Delay(280);
            RestartTests.CheckFixedDashboard(window);
            Check(window.IsVisible && window.RenderSize == size, "restore from tray");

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
            restored.Window.Close();
            Console.WriteLine("Fixed native frame, minimum height, tray and restore passed.");
        }
    }
}
