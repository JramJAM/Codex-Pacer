using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;

namespace Pacer
{
    internal static class PaceDashboardTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Pace dashboard failed at " + step);
        }

        static void Select(RadioButton button)
        {
            var peer = new RadioButtonAutomationPeer(button);
            ((ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)).Select();
        }

        internal static void CheckModeColors(Window window)
        {
            window.UpdateLayout();
            foreach (var key in new[] { "DailyMode", "WeeklyMode" })
            {
                var button = (RadioButton)window.FindName(key);
                var frame = (Border)button.Template.FindName("Frame", button);
                var label = (TextBlock)button.Template.FindName("Label", button);
                var mark = (FrameworkElement)button.Template.FindName("Check", button);
                Check(label.Text == button.Content.ToString() && mark.IsVisible == button.IsChecked, "mode label and check");
                Check(Appearance.Contrast(((SolidColorBrush)frame.Background).Color,
                    ((SolidColorBrush)label.Foreground).Color) >= 4.5, "mode readability");
            }
        }

        internal static async Task Run(Controller pacer, string directory, Action<Window,string> capture)
        {
            var window = pacer.Window;
            var daily = (RadioButton)window.FindName("DailyMode");
            var weekly = (RadioButton)window.FindName("WeeklyMode");
            var file = Path.Combine(directory, "budget.txt");
            var before = File.ReadAllText(file);
            var original = ((TextBlock)window.FindName("Advice")).Text;
            Check(daily.IsChecked == true && weekly.IsChecked == false, "daily default");
            Select(weekly);
            Check(new ModeChoice(directory).Weekly && ((TextBlock)window.FindName("Unit")).Text == "pace points",
                "accessible switch to weekly");
            CheckModeColors(window);
            var mode = new ModeChoice(directory);
            var view = new Dashboard(new AppearanceChoice(directory));
            view.SetMode(mode);
            view.Window.Show();
            var screen = view.Window;
            Func<string,string> text = name => ((TextBlock)screen.FindName(name)).Text;
            var now = new DateTimeOffset(2026, 12, 15, 16, 0, 0, TimeSpan.Zero);
            var reset = now.AddHours(84);
            Func<decimal,Plan> sample = amount => new Plan(new Reading(amount, reset), now, TimeZoneInfo.Utc, 65);
            var ahead = sample(60);
            var even = sample(50);
            var behind = sample(45);
            view.Appearance.Style(Colors.Black, Colors.White, Colors.DodgerBlue, false, 1);
            string hint = view.Draw(ahead, now, false, null, null);
            await Task.Delay(120);
            Check(view.WeeklyMode.IsChecked == true && text("Left") == "+" + 10m.ToString("0.0") &&
                text("Advice") == "Ahead of pace" && text("NextLabel") == "Time to reset" &&
                hint.Contains("Weekly Pace " + text("Left")) && hint.Length + Program.Title.Length < 63,
                "restored positive pace and tooltip");
            CheckModeColors(screen);
            capture(screen, "weekly");
            hint = view.Draw(even, now, false, null, null);
            Check(text("Advice") == "At zero" && hint.Contains("Pause"), "zero warning");
            view.Draw(even, now.AddSeconds(5), false, null, null);
            Check(text("Left").StartsWith("+") && text("Advice") == "Ahead of pace", "live recovery");
            view.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            hint = view.Draw(behind, now, false, null, null);
            Check(text("Advice") == "Below pace" && text("Goal").Contains("8h 24m") &&
                hint.Contains("Pause") && text("Left").StartsWith("\u2212"), "negative warning");
            await Task.Delay(120);
            capture(screen, "behind");
            view.Draw(sample(0), now, false, null, null);
            Check(text("Goal").Contains("reset"), "empty balance");
            view.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            view.WeeklyMode.Focus();
            view.Draw(behind, now, false, null, null);
            await Task.Delay(120);
            CheckModeColors(screen);
            capture(screen, "weekly-contrast");
            foreach (var check in new[] { now.AddMinutes(3), now.AddMinutes(-1), reset })
            {
                hint = view.Draw(ahead, check, false, null, null);
                Check(text("Left") == "—" && !hint.Contains("pts"), "withhold invalid score");
            }
            view.Draw(ahead, now, false, "Offline", null);
            Check(text("Left") == "—" && text("Notice").Contains("Offline"), "offline");
            var boundary = reset.AddDays(-3);
            var crossing = new Plan(new Reading(60, reset), boundary.AddSeconds(-10), TimeZoneInfo.Utc, 60);
            view.Draw(crossing, boundary, true, null, null);
            Check(text("Left").StartsWith("+"), "no daily expiry in weekly mode");
            var fresh = new Plan(new Reading(98, reset.AddDays(7)), reset, TimeZoneInfo.Utc, 98);
            view.Draw(fresh, reset, false, null, null);
            Check(text("Advice") == "Below pace" && text("Weekly") == "98%", "new weekly reading");
            view.Window.Close();

            Check(Controller.Alert(ahead, even, true) != null && Controller.Alert(ahead, behind, true) != null &&
                Controller.Alert(even, behind, true) == null && Controller.Alert(behind, behind, true) == null &&
                Controller.Alert(null, behind, true) == null && Controller.Alert(ahead, fresh, true) == null &&
                Controller.Alert(behind, ahead, true) == null, "weekly crossings only");
            var next = new Plan(new Reading(49, reset), now.AddMinutes(1), TimeZoneInfo.Utc, 65);
            Check(Controller.Alert(even, next, true) != null && Controller.Alert(behind, next, true) == null,
                "recovery between checks");
            Check(Controller.Alert(ahead, even, false) == null && Controller.Alert(ahead, behind, false) != null &&
                Controller.Alert(behind, behind, false) == null, "daily threshold independent of pace");
            Select(daily);
            Check(!new ModeChoice(directory).Weekly && original == ((TextBlock)window.FindName("Advice")).Text &&
                before == File.ReadAllText(file), "daily plan unchanged");
            Console.WriteLine("Dashboard mode, signed pace, warnings, stale readings and tray checks passed.");
        }
    }
}
