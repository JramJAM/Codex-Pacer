using System;
using System.IO;
using Microsoft.Win32;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pacer
{
    internal static class Checks
    {
        [STAThread]
        static int Main()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Pacer UI " + Guid.NewGuid().ToString("N"));
            string keyPath = @"Software\PacerTest-" + Guid.NewGuid().ToString("N");
            try
            {
                var startup = new WindowsStartup(keyPath, Path.Combine(directory, Program.Title + ".exe"));
                CheckStartup(startup, keyPath, directory);
                ReaderTests.Run();
                BudgetTests.Run();
                Console.WriteLine("Reader and budget checks passed.");
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var now = DateTimeOffset.Now;
                var reset = DateTime.Today.AddDays(now.Hour < 4 ? 4 : 5).AddHours(4);
                var budget = new Budget(directory);
                budget.Update(new Reading(66, reset), now);
                int calls = 0;
                using (var pacer = new Controller(budget, delegate {
                    ++calls;
                    if (calls == 2) throw new ReadFailure("Check your connection and refresh.");
                    return new Reading(calls == 1 ? 63 : 52, reset);
                }, startup))
                {
                    app.Startup += async delegate {
                        try
                        {
                            bool opened = false;
                            pacer.Window.IsVisibleChanged += delegate { if (pacer.Window.IsVisible) opened = true; };
                            pacer.Start(true);
                            await Ready(pacer.Window);
                            if (opened || budget.Last.Remaining != 63)
                                throw new Exception("Tray start should refresh without showing the dashboard.");
                            Menu(pacer).MenuItems[0].PerformClick();
                            await Inspect(pacer, startup);
                            Console.WriteLine("Dashboard checks passed.");
                            Menu(pacer).MenuItems[3].PerformClick();
                        }
                        catch (Exception ex) { Console.WriteLine(ex); app.Shutdown(1); }
                    };
                    return app.Run();
                }
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
            finally
            {
                Registry.CurrentUser.DeleteSubKey(keyPath, false);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        static void CheckStartup(WindowsStartup startup, string keyPath, string directory)
        {
            if (WindowsStartup.TrayOnly(new string[0]) || !WindowsStartup.TrayOnly(new[] { "--tray" }) ||
                WindowsStartup.TrayOnly(new[] { "--other" }) || startup.Enabled)
                throw new Exception("Unexpected startup default or arguments.");
            startup.Enabled = true;
            startup.Enabled = true;
            using (var key = Registry.CurrentUser.OpenSubKey(keyPath, true))
            {
                string expected = "\"" + Path.Combine(directory, Program.Title + ".exe") + "\" --tray";
                if ((string)key.GetValue(Program.Title) != expected ||
                    !new WindowsStartup(keyPath, Path.Combine(directory, Program.Title + ".exe")).Enabled)
                    throw new Exception("Startup command or persistence.");
                startup.Enabled = false;
                startup.Enabled = false;
                key.SetValue(Program.Title, "unrelated");
                foreach (var enable in new[] { true, false })
                {
                    try { startup.Enabled = enable; throw new Exception("Conflict was ignored."); }
                    catch (InvalidOperationException) { }
                    if ((string)key.GetValue(Program.Title) != "unrelated") throw new Exception("Conflict overwritten.");
                }
                key.DeleteValue(Program.Title);
            }
            Console.WriteLine("Isolated Windows startup checks passed.");
        }

        static System.Windows.Forms.ContextMenu Menu(Controller pacer)
        {
            // Exercise the real tray commands without clicking the user's notification area.
            var field = typeof(Controller).GetField("menu", BindingFlags.Instance | BindingFlags.NonPublic);
            return (System.Windows.Forms.ContextMenu)field.GetValue(pacer);
        }

        static async Task Ready(Window window)
        {
            for (int i = 0; i < 100; i++)
            {
                await Task.Delay(40);
                if (((Button)window.FindName("Refresh")).IsEnabled) return;
            }
            throw new Exception("UI timeout");
        }

        static async Task Inspect(Controller pacer, WindowsStartup startup)
        {
            Window window = pacer.Window;
            Func<string,string> text = name => ((TextBlock)window.FindName(name)).Text;
            await Ready(window);
            if (text("Left") != 10.2m.ToString("0.#") || text("Weekly") != "63%")
                throw new Exception("Unexpected dashboard values. " + text("Notice"));
            if (!window.IsVisible) throw new Exception("Unable to open from tray.");
            var toggle = (CheckBox)window.FindName("Startup");
            if (toggle.IsChecked != false || !toggle.IsEnabled) throw new Exception("Unexpected checkbox state");
            toggle.IsChecked = true;
            toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            if (!startup.Enabled) throw new Exception("Enable at sign-in");
            await Task.Delay(120);
            Capture(window, "allowance");
            toggle.IsChecked = false;
            toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            if (startup.Enabled) throw new Exception("Disable at sign-in");
            Appearance.Style(window, Colors.White, Colors.Black, Colors.RoyalBlue, false, 1.5);
            await Task.Delay(150);
            Capture(window, "scaled");
            ((Button)window.FindName("Hide")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.IsVisible) throw new Exception("Hide");
            Menu(pacer).MenuItems[0].PerformClick();
            if (!window.IsVisible) throw new Exception("Reopen");
            Menu(pacer).MenuItems[1].PerformClick();
            await Ready(window);
            if (!text("Notice").Contains("Last known")) throw new Exception("Offline warning");
            Appearance.Style(window, Colors.Black, Colors.White, Colors.Yellow, true, 1);
            await Task.Delay(150);
            Capture(window, "offline");
            Appearance.Style(window, Colors.White, Colors.Black, Colors.Teal, false, 1);
            pacer.Refresh();
            await Ready(window);
            if (text("Advice") != "Stop for today" || text("Notice") != "") throw new Exception("Stop");
            await Task.Delay(150);
            Capture(window, "stop");
            var view = new Dashboard();
            DateTimeOffset now = DateTimeOffset.Now;
            var plan = new Plan(new Reading(55, now.AddDays(3)), now, TimeZoneInfo.Local, 60);
            view.Draw(plan, plan.NextDay, false, "Offline", null);
            if (((TextBlock)view.Window.FindName("Weekly")).Text != "—")
                throw new Exception("Expired daily values remained visible.");
            view.Draw(null, now, false, "Offline", null);
            if (((TextBlock)view.Window.FindName("Advice")).Text != "Unavailable")
                throw new Exception("No-reading state");
            view.Window.Close();
        }

        static void Capture(Window window, string name)
        {
            string output = Environment.GetEnvironmentVariable("PACER_TEST_IMAGES");
            if (string.IsNullOrEmpty(output)) return;
            window.UpdateLayout();
            var root = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight,
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(output, name + ".png"))) encoder.Save(file);
        }
    }
}
