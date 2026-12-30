// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using Microsoft.Win32;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pacer
{
    internal static class Checks
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "--placement-test" && args[2] == "corner")
                return DashboardMouseTests.Isolate(Guid.ParseExact(args[1], "N"));
            if (args.Length == 3 && args[0] == "--placement-test")
                return RestartTests.Child(Guid.ParseExact(args[1], "N"), args[2]);
            string directory = Path.Combine(Path.GetTempPath(), "Pacer UI " + Guid.NewGuid().ToString("N"));
            string keyPath = @"Software\PacerTest-" + Guid.NewGuid().ToString("N");
            try
            {
                var startup = new WindowsStartup(keyPath, Path.Combine(directory, Program.Title + ".exe"));
                CheckStartup(startup, keyPath, directory);
                TrayIconTests.Run();
                AppearanceChoiceTests.Run();
                ModeChoiceTests.Run();
                WeeklyPaceTests.Run();
                ForecastTests.Run();
                WindowPlacementTests.Run();
                CompactSnapTests.Run();
                RestartTests.Run();
                ThemeCatalogTests.Run();
                ReaderTests.Run();
                BudgetTests.Run();
                Console.WriteLine("Reader and budget checks passed.");
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var now = DateTimeOffset.Now;
                var reset = DateTime.Today.AddDays(now.Hour < 4 ? 4 : 5).AddHours(4);
                // An enabled schedule from an older version must be ignored and preserved.
                string legacy = Path.Combine(directory, "sleep.txt");
                const string oldSetting = "1|on|480|1380";
                Directory.CreateDirectory(directory);
                File.WriteAllText(legacy, oldSetting);
                var assets = Directory.CreateDirectory(Path.Combine(directory, "app", "assets"));
                File.Copy("assets/JAM Themes.json", Path.Combine(assets.FullName, "JAM Themes.json"));
                var budget = new Budget(directory);
                budget.Update(new Reading(66, reset), now);
                // The gallery and scaled UI checks can span an automatic refresh.
                // Change the fictional reading only at the intended tray test step.
                int sample = 63;
                using (var allowRead = new System.Threading.ManualResetEventSlim())
                using (var pacer = new Controller(budget, token => {
                    if (!allowRead.Wait(5000, token)) throw new Exception("Test reading timed out.");
                    if (sample < 0) throw new ReadFailure("Check your connection and refresh.");
                    return new Reading(sample, reset);
                }, startup, new AppearanceChoice(directory), new ModeChoice(directory), directory))
                {
                    app.Startup += async delegate {
                        try
                        {
                            bool opened = false;
                            pacer.Window.IsVisibleChanged += delegate { if (pacer.Window.IsVisible) opened = true; };
                            pacer.Start(true);
                            TrayIconTests.CheckTray(pacer, "?", "Checking");
                            allowRead.Set();
                            await Ready(pacer.Window);
                            TrayIconTests.CheckTray(pacer, 10.2m.ToString("0.#"), "Daily Allowance");
                            if (opened || budget.Last.Remaining != 63)
                                throw new Exception("Tray start should refresh without showing the dashboard.");
                            Menu(pacer).Items[0].PerformClick();
                            await Inspect(pacer, startup, keyPath, directory, allowRead, value => sample = value);
                            TrayIconTests.HiddenPace(pacer, budget);
                            await TrayChoiceTests.Run(pacer, directory, startup);
                            Console.WriteLine("Dashboard checks passed.");
                            Menu(pacer).Items["Quit"].PerformClick();
                        }
                        catch (Exception ex) { Console.WriteLine(ex); app.Shutdown(1); }
                    };
                    int result = app.Run();
                    if (File.ReadAllText(legacy) != oldSetting) throw new Exception("Legacy setting changed");
                    return result;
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

        internal static System.Windows.Forms.ContextMenuStrip Menu(Controller pacer)
        {
            // Exercise the real tray commands without clicking the user's notification area.
            var field = typeof(Controller).GetField("menu", BindingFlags.Instance | BindingFlags.NonPublic);
            return (System.Windows.Forms.ContextMenuStrip)field.GetValue(pacer);
        }

        internal static async Task Ready(Window window)
        {
            for (int i = 0; i < 100; i++)
            {
                await Task.Delay(40);
                if (((Button)window.FindName("Refresh")).IsEnabled) return;
            }
            throw new Exception("UI timeout");
        }

        static async Task Inspect(Controller pacer, WindowsStartup startup, string keyPath, string directory,
            System.Threading.ManualResetEventSlim allowRead, Action<int> setSample)
        {
            Window window = pacer.Window;
            Func<string,string> text = name => ((TextBlock)window.FindName(name)).Text;
            await Ready(window);
            if (text("Left") != 10.2m.ToString("0.#") || text("Weekly") != "63%")
                throw new Exception("Unexpected dashboard values. " + text("Notice"));
            if (!window.IsVisible) throw new Exception("Unable to open from tray.");
            await ThemeTests.FirstImport(pacer.Appearance, directory, Capture);
            await SettingsTests.Run(pacer, startup, keyPath);
            await CheckAppearance(pacer, directory);
            await PaceDashboardTests.Run(pacer, directory, Capture);
            await ThemeTests.Run(pacer, directory, Capture, Menu(pacer));
            await AllowanceDialogTests.Run(pacer, directory);
            if (!startup.Enabled || text("Weekly") != "63%") throw new Exception("Switch affected app state");
            await SettingsTests.Toggle(window, true);
            if (startup.Enabled) throw new Exception("Disable at sign-in");
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.RoyalBlue, false, 1.5);
            var appearanceButton = (Button)window.FindName("SwitchAppearance");
            window.Activate();
            appearanceButton.Focus();
            await Task.Delay(150);
            Capture(window, "scaled");
            ((Button)window.FindName("Hide")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (window.IsVisible) throw new Exception("Hide");
            Menu(pacer).Items[0].PerformClick();
            if (!window.IsVisible) throw new Exception("Reopen");
            await Ready(window);
            var current = TrayIconTests.CheckTray(pacer, text("Left"), "Daily Allowance");
            allowRead.Reset();
            setSample(-1);
            Menu(pacer).Items[1].PerformClick();
            if (current != TrayIconTests.CheckTray(pacer, text("Left"), "Daily Allowance"))
                throw new Exception("Routine refresh replaced a current icon.");
            allowRead.Set();
            await Ready(window);
            TrayIconTests.CheckTray(pacer, "?", "No current reading");
            if (text("Notice") != "Check your connection and refresh." || !text("Status").StartsWith("Last read "))
                throw new Exception("Offline warning and last successful reading");
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1);
            var button = (Button)window.FindName("SwitchAppearance");
            if (!button.IsEnabled || !AutomationProperties.GetHelpText(button).Contains("Windows contrast takes precedence") || ((SolidColorBrush)window.Resources["Ink"]).Color != Colors.White)
                throw new Exception("High contrast must take precedence.");
            await Task.Delay(150);
            Capture(window, "offline");
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            setSample(52);
            pacer.Refresh();
            await Ready(window);
            if (text("Advice") != "Stop for today" || text("Notice") != "") throw new Exception("Stop");
            TrayIconTests.CheckTray(pacer, "0", "Daily Allowance 0 pts · Stop");
            await Task.Delay(150);
            Capture(window, "stop");
            await CompactTests.Run(pacer, directory, Capture, Ready);
            await ResizeTests.Run(pacer, directory, Capture, Ready);
            var view = new Dashboard(new AppearanceChoice(directory));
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

        static async Task CheckAppearance(Controller pacer, string directory)
        {
            Window window = pacer.Window;
            var button = (Button)window.FindName("SwitchAppearance");
            var badge = (TextBlock)window.FindName("Days");
            Func<bool> isDark = () => ((SolidColorBrush)window.Resources["Surface"]).Color.R <
                                      ((SolidColorBrush)window.Resources["Ink"]).Color.R;
            if (button.IsEnabled)
            {
                for (int i = 0; i < 2; ++i)
                {
                    bool dark = isDark();
                    string action = dark ? "switch to light mode" : "switch to dark mode";
                    if (((UIElement)window.FindName("MoonIcon")).IsVisible != dark ||
                        ((UIElement)window.FindName("SunIcon")).IsVisible == dark ||
                        !AutomationProperties.GetHelpText(button).Contains(action) || !((string)button.ToolTip).Contains(action))
                        throw new Exception("Appearance action label");
                    var bounds = button.TransformToAncestor(window).TransformBounds(new Rect(button.RenderSize));
                    var label = badge.TransformToAncestor(window).TransformBounds(new Rect(badge.RenderSize));
                    if (bounds.Right > label.Left || bounds.Top > label.Bottom || bounds.Bottom < label.Top)
                        throw new Exception("Appearance button must sit to the left of the badge.");
                    Capture(window, dark ? "dark" : "light");
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(120);
                    if (isDark() == dark) throw new Exception("Appearance did not switch.");
                    var saved = new AppearanceChoice(directory);
                    if (saved.Dark != !dark)
                        throw new Exception("Expected explicit mode until reset.");
                    if (i == 0)
                    {
                        var reopened = new Dashboard(saved);
                        reopened.Window.Show();
                        var restored = (Button)reopened.Window.FindName("SwitchAppearance");
                        if (!Equals(restored.ToolTip, button.ToolTip)) throw new Exception("Restart appearance");
                        reopened.Window.Close();
                    }
                }
            }
            pacer.Appearance.ChangeAppearance(true);
            pacer.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            if (isDark()) throw new Exception("Follow light Windows setting");
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.RoyalBlue, false, 1);
            if (!isDark()) throw new Exception("Follow dark Windows setting");
            var accent = ((SolidColorBrush)window.Resources["Accent"]).Color;
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Teal, false, 1);
            if (((SolidColorBrush)window.Resources["Accent"]).Color == accent) throw new Exception("Live accent");
            pacer.Appearance.ChangeAppearance(false);
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1);
            if (!isDark() || !button.IsEnabled) throw new Exception("Override must yield to high contrast");
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Teal, false, 1);
            if (isDark() || !button.IsEnabled) throw new Exception("Restore override after contrast");
            pacer.Appearance.ChangeAppearance(false);
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1);
            pacer.Appearance.ChangeAppearance(true);
            if (new AppearanceChoice(directory).Dark.HasValue) throw new Exception("Contrast reset");
            Console.WriteLine("Appearance switching and restore checks passed.");
        }

        internal static void Capture(FrameworkElement window, string name)
        {
            string output = Environment.GetEnvironmentVariable("PACER_TEST_IMAGES");
            if (string.IsNullOrEmpty(output)) return;
            window.UpdateLayout();
            var root = window is Window ? (FrameworkElement)((Window)window).Content : window;
            var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight,
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(output, name + ".png"))) encoder.Save(file);
        }
    }
}
