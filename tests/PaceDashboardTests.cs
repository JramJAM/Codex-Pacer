// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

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

        static void CheckTip(Window window, int sign, double x = 0, double y = 0)
        {
            var tip = (Grid)window.FindName("MeterTip");
            Check(!tip.IsHitTestVisible && tip.Visibility == (sign == 0 ? Visibility.Collapsed : Visibility.Visible),
                "decorative tip visibility");
            if (sign == 0) return;
            var vertical = (System.Windows.Shapes.Path)window.FindName("MeterPlus");
            Check((vertical.Visibility == Visibility.Visible) == (sign > 0), "tip sign");
            Check(Math.Abs(Canvas.GetLeft(tip) + tip.Width / 2 - x) < .01 &&
                Math.Abs(Canvas.GetTop(tip) + tip.Height / 2 - y) < .01, "tip at moving endpoint");
        }

        static void Select(RadioButton button)
        {
            var peer = new RadioButtonAutomationPeer(button);
            ((ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)).Select();
        }

        internal static void CheckModeColors(Window window)
        {
            window.UpdateLayout();
            var forecast = (TextBlock)window.FindName("Forecast");
            bool weekly = ((RadioButton)window.FindName("WeeklyMode")).IsChecked == true;
            string content = new System.Windows.Documents.TextRange(forecast.ContentStart, forecast.ContentEnd).Text;
            Check(forecast.IsVisible == weekly && (content.Length > 0) == weekly &&
                System.Windows.Automation.AutomationProperties.GetName(forecast) == content, "weekly-only forecast");
            if (weekly)
            {
                var card = (Border)((FrameworkElement)forecast.Parent).Parent;
                Check(Appearance.Contrast(((SolidColorBrush)card.Background).Color,
                    ((SolidColorBrush)forecast.Foreground).Color) >= 4.5, "forecast contrast");
                // Fractional text scaling can differ by a floating-point rounding error.
                Check(forecast.ActualHeight + .001 >= forecast.DesiredSize.Height - forecast.Margin.Top &&
                    forecast.TextWrapping == TextWrapping.Wrap, "forecast fits");
            }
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
            Check(window.FindName("SleepPanel") == null && window.FindName("SleepToggle") == null &&
                window.FindName("SleepHours") == null && window.FindName("Bedtime") == null,
                "retired controls absent");
            var mode = new ModeChoice(directory);
            var view = new Dashboard(new AppearanceChoice(directory));
            view.SetMode(mode);
            var placement = new WindowPlacement(view.Window, directory);
            view.Window.Show();
            var screen = view.Window;
            Func<string,string> text = name => name == "Forecast" ?
                System.Windows.Automation.AutomationProperties.GetName((TextBlock)screen.FindName(name)) :
                ((TextBlock)screen.FindName(name)).Text;
            var now = new DateTimeOffset(2026, 12, 15, 16, 0, 0, TimeSpan.Zero);
            var reset = now.AddHours(84);
            Func<decimal,Plan> sample = amount => new Plan(new Reading(amount, reset), now, TimeZoneInfo.Utc, 65);
            var ahead = sample(60);
            var even = sample(50);
            var behind = sample(45);
            view.Appearance.Style(Colors.Black, Colors.White, Colors.DodgerBlue, false, 1);
            string hint = view.Draw(ahead, now, false, null, null).Text;
            await Task.Delay(120);
            Check(view.WeeklyMode.IsChecked == true && text("Left") == "+" + 10m.ToString("0.0") &&
                text("Advice") == "Ahead of pace" && text("NextLabel") == "Time to reset" &&
                hint.Contains("Weekly Pace " + text("Left")) && hint.EndsWith("Should last until reset"),
                "restored positive pace and tooltip");
            CheckModeColors(screen);
            Check(text("Forecast").Contains("last until reset"), "ahead forecast");
            CheckTip(screen, 1, 66, 5);
            capture(screen, "weekly");
            await ResizeTests.CheckForecast(view, capture);
            view.Draw(sample(52.5m), now, false, null, null);
            CheckTip(screen, 1, 127, 66);
            await Task.Delay(120);
            capture(screen, "ring-right");
            view.Draw(sample(47.5m), now, false, null, null);
            CheckTip(screen, -1, 5, 66);
            await Task.Delay(120);
            capture(screen, "ring-left");
            hint = view.Draw(even, now, false, null, null).Text;
            CheckTip(screen, 0);
            await Task.Delay(120);
            capture(screen, "ring-zero");
            Check(text("Advice") == "At zero" && hint.Contains("Pause") &&
                text("Forecast").Contains("last until reset"), "zero warning and forecast");
            view.Draw(even, now.AddSeconds(5), false, null, null);
            Check(text("Left").StartsWith("+") && text("Advice") == "Ahead of pace", "live recovery");
            view.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            hint = view.Draw(behind, now, false, null, null).Text;
            Check(text("Advice") == "Below pace" && text("Goal").Contains("8h 24m") &&
                hint.Contains("Pause") && text("Left").StartsWith("\u2212"), "negative warning");
            await Task.Delay(120);
            var forecast = (TextBlock)screen.FindName("Forecast");
            Check(forecast.ActualHeight > forecast.LineHeight * 1.5, "long forecast wraps");
            RestartTests.CheckFixedDashboard(screen);
            CheckTip(screen, -1, 66, 127);
            capture(screen, "behind");
            view.Layout.SetCompact(true);
            var pause = new Plan(new Reading(45, now.AddMinutes(4731)), now, TimeZoneInfo.Utc, 65);
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                view.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, scale);
                placement.SetCompact(true, scale);
                view.Draw(pause, now, false, null, null);
                await Task.Delay(120);
                var goal = (TextBlock)screen.FindName("Goal");
                var scroll = (ScrollViewer)screen.Content;
                Check(goal.Text.Contains("3h 15m to reach\u00a0zero.") && scroll.ScrollableWidth < 1 &&
                    scroll.ScrollableHeight < 1, "compact pause fits at " + scale);
                Check(Math.Abs(screen.ActualWidth - Math.Ceiling(300 * scale)) < 1 &&
                    Math.Abs(screen.ActualHeight - Math.Ceiling(134 * scale)) < 1, "narrow compact bounds");
                CompactTests.CheckCardLayout(screen);
                capture(screen, "pause-" + (int)(scale * 100));
                view.Draw(sample(0), now, false, null, null);
                await Task.Delay(100);
                CheckTip(screen, -1, 66, 5);
                CompactTests.CheckCardLayout(screen);
                Check(scroll.ScrollableWidth < 1 && scroll.ScrollableHeight < 1, "compact reset fits at " + scale);
                capture(screen, "reset-" + (int)(scale * 100));
                // A date with a long local time can wrap below a two-line message.
                ((TextBlock)screen.FindName("CompactSummary")).Text = "Reset Wednesday, September 30  ·  11:59 PM";
                screen.UpdateLayout();
                CompactTests.CheckCardLayout(screen);
                Check(scroll.ComputedVerticalScrollBarVisibility != Visibility.Visible &&
                    scroll.ScrollableWidth < 1 && scroll.ScrollableHeight < 1, "two-line reset fits at " + scale);
                capture(screen, "long-reset-" + (int)(scale * 100));
                var percent = new Plan(new Reading(99.8m, now.AddMinutes(10070)), now, TimeZoneInfo.Utc, 100);
                view.Draw(percent, now, false, null, null);
                screen.UpdateLayout();
                CompactTests.CheckCardLayout(screen);
                var summary = (TextBlock)screen.FindName("CompactSummary");
                Check(summary.ActualHeight <= summary.LineHeight + 1, "two decimal percentages on one line at " + scale);
                capture(screen, "percent-" + (int)(scale * 100));
                var normal = screen.RenderSize;
                view.Draw(pause, now, false, "Check your connection and refresh.", "Saved setting unavailable.");
                await Task.Delay(120);
                CompactTests.CheckCardLayout(screen);
                Check(screen.ActualHeight > normal.Height && ((TextBlock)screen.FindName("Notice")).IsVisible,
                    "make room for the warning at " + scale);
                view.Draw(pause, now, false, null, null);
                await Task.Delay(120);
                CompactTests.CheckCardLayout(screen);
                Check(screen.RenderSize == normal, "recover compact size at " + scale);
                placement.SetCompact(false, scale);
            }
            view.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            view.Draw(behind, now, false, null, null);
            Check(text("CompactSummary").Contains("50%") && text("Goal").Contains("8h 24m"),
                "compact target and pause");
            view.Draw(behind, now.AddMinutes(4), false, "Offline", null);
            CheckTip(screen, 0);
            Check(text("CompactSummary") == "" && !text("Goal").Contains("8h") &&
                text("Notice").Contains("fresh"), "compact stale reading");
            view.Draw(sample(0), now, false, null, null);
            Check(text("CompactSummary").StartsWith("Reset ") && text("Goal").Contains("Wait for reset"),
                "compact exhausted");
            view.Layout.SetCompact(false);
            var exampleReset = new DateTimeOffset(2026, 12, 19, 4, 0, 0, TimeSpan.FromHours(-5));
            var exampleNow = exampleReset.AddTicks(-168 * TimeSpan.TicksPerHour * 653 / 1000);
            var example = new Plan(new Reading(63, exampleReset), exampleNow, TimeZoneInfo.Utc, 66);
            view.Draw(example, exampleNow, false, null, null);
            var local = exampleReset.AddMinutes(-627).LocalDateTime;
            Check(text("Forecast").Contains(local.ToString("dddd") + " at " + local.ToShortTimeString()) &&
                text("Forecast").Contains("about 10 hours and 27 minutes before reset") &&
                text("Goal").Contains("3h 52m"), "local run-out time vs. pause duration");
            await Task.Delay(120);
            CheckModeColors(screen);
            capture(screen, "forecast");
            view.Draw(sample(100), now, false, null, null);
            Check(text("Forecast").Contains("No usage"), "no usage");
            await Task.Delay(120);
            var track = (Canvas)screen.FindName("BalanceTrack");
            var marker = (Border)screen.FindName("Marker");
            var bar = (Border)screen.FindName("Bar");
            Check(track.ActualWidth > 0 && Math.Abs(bar.ActualWidth - track.ActualWidth) < 1 &&
                Canvas.GetLeft(marker) + marker.ActualWidth <= track.ActualWidth + 1,
                "full balance and marker fit");
            view.Draw(sample(49.999m), now, false, null, null);
            CheckTip(screen, -1, 65.962, 5);
            await Task.Delay(120);
            capture(screen, "ring-tiny");
            Check(text("Forecast").Contains("less than a minute"), "very close to reset pace");
            view.Draw(sample(0), now, false, null, null);
            Check(text("Goal").Contains("reset") && text("Forecast").Contains("used your full"), "empty balance");
            view.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            view.WeeklyMode.Focus();
            view.Draw(example, exampleNow, false, null, null);
            await Task.Delay(120);
            CheckModeColors(screen);
            capture(screen, "weekly-contrast");
            foreach (var check in new[] { now.AddMinutes(3), now.AddMinutes(-1), reset })
            {
                hint = view.Draw(ahead, check, false, null, null).Text;
                Check(text("Left") == "—" && !hint.Contains("pts") && text("Forecast") == "", "withhold invalid score");
            }
            view.Draw(ahead, now, false, "Offline", null);
            Check(text("Left") == "—" && text("Notice").Contains("Offline") &&
                text("Forecast") == "" && !((TextBlock)screen.FindName("Forecast")).IsVisible, "offline");
            var boundary = reset.AddDays(-3);
            var crossing = new Plan(new Reading(60, reset), boundary.AddSeconds(-10), TimeZoneInfo.Utc, 60);
            view.Draw(crossing, boundary, true, null, null);
            Check(text("Left").StartsWith("+"), "no daily expiry in weekly mode");
            var fresh = new Plan(new Reading(98, reset.AddDays(7)), reset, TimeZoneInfo.Utc, 98);
            view.Draw(fresh, reset, false, null, null);
            Check(text("Advice") == "Below pace" && text("Weekly") == "98%" &&
                text("Forecast").Contains("too early"), "new weekly reading");
            view.Draw(fresh, reset.AddSeconds(59), false, null, null);
            Check(text("Forecast").Contains("too early"), "avoid projecting first seconds of a new week");
            view.Draw(fresh, reset.AddMinutes(1), false, null, null);
            Check(text("Forecast").Contains("about 6 days and 23 hours"), "multi-day shortfall");
            view.SetMode(new ModeChoice(Path.Combine(directory, "daily")));
            Func<decimal, Plan> dailyPlan = amount => new Plan(new Reading(amount, reset), now, TimeZoneInfo.Utc, 80);
            view.Draw(dailyPlan(70), now, false, null, null);
            CheckTip(screen, 1, 66, 127);
            view.Draw(dailyPlan(90), now, false, null, null);
            CheckTip(screen, 1, 66, 5);
            view.Draw(dailyPlan(55), now, false, null, null);
            CheckTip(screen, -1, 5, 66);
            Check(text("Left") == "0" && text("Spent") == "5 points over", "daily overage keeps zero left");
            await Task.Delay(120);
            capture(screen, "daily-over");
            view.Layout.SetCompact(true);
            placement.SetCompact(true, 1.5);
            view.Draw(dailyPlan(55), now, false, null, null);
            await Task.Delay(120);
            CheckTip(screen, -1, 5, 66);
            capture(screen, "compact-daily-over");
            view.Draw(dailyPlan(60), now, false, null, null);
            CheckTip(screen, 0);
            view.Draw(dailyPlan(65), now, false, null, null);
            await Task.Delay(120);
            CheckTip(screen, 1, 127, 66);
            capture(screen, "compact-daily-left");
            view.Draw(null, now, true, null, null);
            CheckTip(screen, 0);
            placement.SetCompact(false, 1.5);
            view.Layout.SetCompact(false);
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
