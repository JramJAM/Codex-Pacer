using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Screen = System.Windows.Forms.Screen;
using Rectangle = System.Drawing.Rectangle;

namespace Pacer
{
    internal static class RestartTests
    {
        static string Profile(Guid id)
        {
            return Path.Combine(Path.GetTempPath(), "Pacer restart " + id.ToString("N"));
        }

        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Restart test failed: " + step);
        }

        internal static void Run()
        {
            var id = Guid.NewGuid();
            var directory = Profile(id);
            Directory.CreateDirectory(directory);
            try
            {
                var work = Screen.PrimaryScreen.WorkingArea;
                string full = Path.Combine(directory, "window.txt");
                string widget = Path.Combine(directory, "widget.txt");
                var original = WindowPlacement.Encode(new Rectangle(work.X + 24, work.Y + 24, 460, 510), false);
                File.WriteAllText(full, WindowPlacement.Encode(new Rectangle(work.X, work.Y, 340, 305), false));
                foreach (string step in new[] { "cached", "reopen", "larger",
                    "footer", "footer-restart", "close", "legacy", "hidden", "tray", "compact", "pinned",
                    "full", "max", "missing", "invalid" })
                {
                    if (step == "larger")
                        File.WriteAllText(full, WindowPlacement.Encode(new Rectangle(work.X, work.Y, 340, 640), false));
                    if (step == "footer")
                        File.WriteAllText(full, WindowPlacement.Encode(new Rectangle(work.X, work.Y, 388, 444), false));
                    if (step == "close") File.WriteAllText(full, original);
                    if (step == "missing") File.WriteAllText(widget, "1|990000|-990000|999|999|1");
                    if (step == "invalid") File.WriteAllText(widget, "damaged");
                    var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                        "--placement-test " + id.ToString("N") + " " + step) { UseShellExecute = false };
                    using (var child = Process.Start(start))
                    {
                        if (!child.WaitForExit(15000)) { child.Kill(); child.WaitForExit(); throw new TimeoutException(step); }
                        Check(child.ExitCode == 0, step);
                    }
                    if (step == "close")
                    {
                        bool maximized;
                        var saved = WindowPlacement.Decode(File.ReadAllText(full), out maximized);
                        Check(!maximized && Math.Abs(saved.Width - 520) <= 1, "close saved the final dashboard size");
                        File.WriteAllText(full, original);
                    }
                    if (step == "compact") Check(File.ReadAllText(full) == original, "full placement unchanged");
                }
                var backups = Directory.GetFiles(directory, "widget.txt.*.damaged");
                Check(backups.Length == 1 && File.ReadAllText(backups[0]) == "damaged", "preserve invalid settings");
                Console.WriteLine("Separate-process close, full, compact, tray, maximize and fallback checks passed.");
            }
            finally { Directory.Delete(directory, true); }
        }

        internal static int Child(Guid id, string step)
        {
            var dir = Profile(id);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var startup = new WindowsStartup(@"Software\PacerRestart-" + id, Assembly.GetExecutingAssembly().Location);
            bool cached = step == "cached" || step == "reopen" || step == "larger" || step.StartsWith("footer");
            var reset = DateTimeOffset.Now.AddHours(100);
            if (step == "cached")
                new Budget(dir).Update(new Reading(60, reset), DateTimeOffset.Now.AddMinutes(-10));
            using (var release = new ManualResetEventSlim(!cached))
            using (var pacer = new Controller(new Budget(dir), token => {
                release.Wait(token);
                return new Reading(55, reset);
            },
                startup, new AppearanceChoice(dir), new ModeChoice(dir), dir))
            {
                app.Startup += async delegate {
                    try
                    {
                        if (cached) await CheckCachedStart(pacer, release, step);
                        else await Inspect(pacer, dir, step);
                        // The close case must terminate on its own, without a fallback Quit.
                        if (step == "close") SystemCommands.CloseWindow(pacer.Window);
                        else Checks.Menu(pacer).Items[4].PerformClick();
                    }
                    catch (Exception ex) { Console.WriteLine(ex); app.Shutdown(1); }
                };
                return app.Run();
            }
        }

        static async Task CheckCachedStart(Controller pacer, ManualResetEventSlim release, string step)
        {
            var w = pacer.Window;
            var notice = (TextBlock)w.FindName("Notice");
            var status = (TextBlock)w.FindName("Status");
            var balance = (TextBlock)w.FindName("Weekly");
            pacer.Start(false);
            await Task.Delay(300);
            double height = w.ActualHeight;
            bool footer = step.StartsWith("footer");
            CheckFooter(w);
            Check(w.MinWidth > 340 && Math.Abs(w.ActualWidth - Math.Max(w.MinWidth, footer ? 388 : 340)) < 1 &&
                !notice.IsVisible && notice.Text == "" &&
                status.Text.StartsWith("Checking Codex") && balance.Text == (step == "cached" ? "60%" : "55%"),
                step + " cached balance without a temporary notice");
            release.Set();
            await Checks.Ready(w);
            await Task.Delay(200);
            Check(status.Text.StartsWith("Updated ") && balance.Text == "55%" && !notice.IsVisible,
                step + " fresh reading");
            CheckFooter(w);
            if (footer)
            {
                Check(Math.Abs(height - w.ActualHeight) < 1, "stable footer height after refresh");
                return;
            }
            var scroll = (ScrollViewer)w.Content;
            Check(Math.Abs(w.ActualHeight - height) < 1 && scroll.ScrollableHeight == 0 &&
                Math.Abs(w.ActualHeight - (step == "larger" ? 640 : w.MinHeight)) < 1,
                step + " height " + height + " to " + w.ActualHeight + " minimum " + w.MinHeight);
        }

        internal static void CheckFooter(Window window, bool allowVerticalScroll = false)
        {
            var scroll = (ScrollViewer)window.Content;
            var status = (TextBlock)window.FindName("Status");
            var actions = (StackPanel)window.FindName("Actions");
            var hide = (Button)window.FindName("Hide");
            var bottom = hide.TranslatePoint(new Point(hide.ActualWidth, hide.ActualHeight), scroll);
            var start = actions.TranslatePoint(new Point(), scroll);
            var end = status.TranslatePoint(new Point(status.ActualWidth, status.ActualHeight), scroll);
            Check(scroll.ScrollableWidth == 0 && (allowVerticalScroll || scroll.ScrollableHeight == 0),
                "no unnecessary scrollbars at " + window.RenderSize);
            var textEnd = status.ContentEnd.GetCharacterRect(System.Windows.Documents.LogicalDirection.Backward);
            Check(DockPanel.GetDock(actions) == Dock.Right && status.TextWrapping == TextWrapping.NoWrap &&
                textEnd.Right <= status.ActualWidth + .5 && end.X + 4 <= start.X &&
                status.TranslatePoint(new Point(), scroll).X >= 8 && bottom.X <= scroll.ViewportWidth - 8 &&
                bottom.Y <= scroll.ViewportHeight + 1, "full footer and margins at " + window.RenderSize);
            var middle = status.TranslatePoint(new Point(0, status.ActualHeight / 2), scroll);
            foreach (Button button in actions.Children)
            {
                var center = button.TranslatePoint(new Point(0, button.ActualHeight / 2), scroll);
                Check(button.IsVisible && button.ActualWidth > 0 && Math.Abs(center.Y - middle.Y) < 2,
                    "inline " + button.Name);
            }
        }

        static async Task Inspect(Controller pacer, string dir, string step)
        {
            var w = pacer.Window;
            var card = (Button)w.FindName("SwitchPacing");
            var toggle = (Button)w.FindName("CompactMode");
            bool tray = step == "tray" || step == "hidden";
            pacer.Start(tray);
            await Task.Delay(250);
            if (tray)
            {
                Check(!w.IsVisible && !w.IsLoaded, "hidden startup");
                Check(w.Topmost, "load saved Always on top while hidden");
                if (step == "hidden") return;
                Checks.Menu(pacer).Items[0].PerformClick();
                await Task.Delay(220);
            }
            bool compact = step == "tray" || step == "compact" || step == "max" || step == "missing";
            Check(w.IsVisible && card.IsVisible == compact && toggle.IsVisible != compact, step + " view");
            SettingsTests.CheckTopmost(w, step == "tray" || step == "compact" || step == "pinned");
            if (step == "pinned")
            {
                ((Button)w.FindName("Hide")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!w.IsVisible, "hide pinned dashboard");
                Checks.Menu(pacer).Items[0].PerformClick();
                await Task.Delay(200);
                await SettingsTests.ToggleTopmost(w, false);
                return;
            }
            var handle = new WindowInteropHelper(w).Handle;
            var point = w.PointToScreen(new Point());
            var work = Screen.FromHandle(handle).WorkingArea;
            if (compact)
            {
                Check(w.WindowState == WindowState.Normal && w.WindowStyle == WindowStyle.None &&
                    work.Contains((int)point.X, (int)point.Y) && w.ActualWidth < 999, step + " visible widget");
                if (step != "missing")
                    Check(Math.Abs(point.X - work.Left - 90) < 2 && Math.Abs(point.Y - work.Top - 80) < 2,
                        step + " position " + point);
                if (step == "tray" || step == "missing") return;
                CompactTests.Press(card, Key.Escape);
                await Task.Delay(250);
                SettingsTests.CheckTopmost(w, step == "compact");
                Check(toggle.IsVisible && w.WindowState == (step == "max" ? WindowState.Maximized : WindowState.Normal) &&
                    Math.Abs(w.RestoreBounds.Width - 460) < 1 && Math.Abs(w.RestoreBounds.Height - 510) < 1,
                    step + " Escape " + w.RestoreBounds + " " + w.WindowState);
                return;
            }
            if (step == "invalid") Check(((TextBlock)w.FindName("Notice")).Text.Contains("Invalid widget"), "warning");
            else Check(Math.Abs(w.ActualWidth - 460) < 1, "legacy full size");
            if (step == "close")
            {
                ((Button)w.FindName("Hide")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(150);
                Check(!w.IsVisible, "dedicated tray hide");
                Checks.Menu(pacer).Items[0].PerformClick();
                await Task.Delay(200);
                Check(w.IsVisible, "tray restore before close");
                w.Width = 520;
                await Task.Delay(150);
                return;
            }
            if (step == "legacy") await SettingsTests.ToggleTopmost(w, true);
            if (step == "full")
            {
                w.WindowState = WindowState.Maximized;
                await Task.Delay(240);
            }
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(180);
            SettingsTests.CheckTopmost(w, step == "legacy");
            if (step == "legacy")
            {
                var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
                w.Left = (work.Left + 90) / dpi.DpiScaleX;
                w.Top = (work.Top + 80) / dpi.DpiScaleY;
                await Task.Delay(120);
            }
            bool saved;
            WindowPlacement.Decode(File.ReadAllText(Path.Combine(dir, "widget.txt")), out saved);
            Check(saved, "view stored on change");
        }
    }
}
