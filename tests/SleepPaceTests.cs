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
    internal static class SleepPaceTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Sleep Modifier failed at " + step);
        }

        internal static void Run()
        {
            var reset = new DateTimeOffset(2026, 12, 19, 4, 0, 0, TimeSpan.Zero);
            var now = reset.AddHours(-102);
            var week = new AwakeWindow(reset, TimeSpan.FromHours(23), TimeSpan.FromHours(8), TimeZoneInfo.Utc);
            var plan = new Plan(new Reading(55, reset), now, TimeZoneInfo.Utc, 66);
            var pace = new WeeklyPace(plan, now, week);
            Check(pace.Target == 6500m / 112 && pace.Points < 0 && !pace.Sleeping, "47 of 112 awake hours elapsed");
            Check(pace.AwakeBreak == TimeSpan.FromMinutes(204) && pace.UntilEven == TimeSpan.FromMinutes(684) &&
                pace.CanRecover && new WeeklyPace(plan, now + pace.UntilEven, week).Points == 0, "overnight break");
            // 47 hours used to spend 45 points. Another 55 take 57h 26m 40s awake and four nights.
            Check(pace.RunOut == now.AddHours(89).AddMinutes(26).AddSeconds(40), "forecast skips four nights");
            var midpoint = reset.AddDays(-4).AddHours(11);
            var balanced = new Plan(new Reading(50, reset), midpoint, TimeZoneInfo.Utc, 50);
            var even = new WeeklyPace(balanced, midpoint, week);
            Check(even.Points == 0 && even.RunOut == reset.AddHours(-5), "exactly on pace until last bedtime");
            var bed = now.AddHours(1);
            var asleep = new WeeklyPace(plan, bed.AddHours(4), week);
            var up = new WeeklyPace(plan, bed.AddHours(8), week);
            Check(asleep.Sleeping && !up.Sleeping && asleep.Points == up.Points && up.Points ==
                new WeeklyPace(plan, bed, week).Points && asleep.RunOut == up.RunOut &&
                asleep.UntilEven == up.UntilEven.Add(TimeSpan.FromHours(4)), "stationary target and forecast");
            var spent = new Plan(new Reading(52, reset), bed, TimeZoneInfo.Utc, 55);
            Check(new WeeklyPace(spent, bed.AddHours(4), week).Points == asleep.Points - 3,
                "sleep does not hide usage");
            var empty = new Plan(new Reading(0, reset), now, TimeZoneInfo.Utc, 55);
            Check(!new WeeklyPace(empty, now, week).CanRecover && !new WeeklyPace(empty, now, week).RunOut.HasValue,
                "empty allowance");
            var end = new WeeklyPace(plan, reset.AddHours(-3), week);
            Check(end.NoAwakeTimeLeft && end.Target == 0 && !end.RunOut.HasValue, "sleep through reset");
            var start = reset.AddDays(-7);
            var first = new Plan(new Reading(95, reset), start, TimeZoneInfo.Utc, 95);
            var early = new WeeklyPace(first, start.AddHours(2), week);
            Check(early.Target == 100 && early.JustStarted && !early.RunOut.HasValue, "no awake history");
            var original = new WeeklyPace(plan, now);
            Check(original.Target == 10200m / 168 && !original.Adjusted && original.AwakeBreak == original.UntilEven,
                "unmodified week");
            Console.WriteLine("Nightly pacing, overnight recovery and projection passed.");
        }

        static void Toggle(CheckBox box)
        {
            var peer = new CheckBoxAutomationPeer(box);
            ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)).Toggle();
        }

        internal static void CheckFields(Window window)
        {
            window.UpdateLayout();
            var panel = (StackPanel)window.FindName("SleepPanel");
            var toggle = (CheckBox)window.FindName("SleepToggle");
            Check(panel.IsVisible && toggle.IsVisible && toggle.ActualWidth >= toggle.DesiredSize.Width &&
                toggle.ActualWidth > 0, "checkbox placement");
            foreach (var id in new[] { "SleepHours", "Bedtime" })
            {
                var field = (TextBox)window.FindName(id);
                double right = field.TranslatePoint(new Point(field.ActualWidth, 0), panel).X;
                Check(field.IsVisible && field.ActualWidth >= field.Width - 1 && field.ActualHeight >= 20 &&
                    right <= panel.ActualWidth + 1, "field fit " + id + " " + field.RenderSize + " " + right + "/" + panel.ActualWidth);
                Check(Appearance.Contrast(((SolidColorBrush)field.Background).Color,
                    ((SolidColorBrush)field.Foreground).Color) >= 4.5, "field readability");
            }
        }

        internal static async Task Inspect(Controller pacer, string directory, Action<Window,string> capture)
        {
            var window = pacer.Window;
            var file = Path.Combine(directory, "budget.txt");
            var untouched = File.ReadAllText(file);
            var toggle = (CheckBox)window.FindName("SleepToggle");
            Check(!toggle.IsVisible, "daily hidden");
            ((RadioButton)window.FindName("WeeklyMode")).IsChecked = true;
            var hours = (TextBox)window.FindName("SleepHours");
            var bedtime = (TextBox)window.FindName("Bedtime");
            Check(!toggle.IsChecked.Value && hours.Text == "8" && bedtime.Text == "23:00", "initial fields");
            Toggle(toggle);
            CheckFields(window);
            TrayIconTests.CheckTray(pacer, ((TextBlock)window.FindName("Left")).Text, "Weekly Pace");
            Check(new SleepChoice(directory).Enabled, "toggle on");
            window.Activate();
            hours.Focus();
            hours.Text = "7.5";
            bedtime.Focus();
            bedtime.Text = "10:30 PM";
            hours.Focus();
            var saved = new SleepChoice(directory);
            Check(saved.Duration == TimeSpan.FromMinutes(450) && saved.Bedtime == TimeSpan.FromMinutes(1350),
                "field edit saved");
            hours.Text = "24";
            bedtime.Focus();
            Check(((TextBlock)window.FindName("SleepNotice")).IsVisible && hours.Text == saved.HoursText &&
                new SleepChoice(directory).Duration == saved.Duration, "invalid change rejected");
            bedtime.Text = "11 PM";
            hours.Focus();
            hours.Text = "8";
            toggle.Focus();
            var sleep = new SleepChoice(directory);
            var mode = new ModeChoice(directory);
            var view = new Dashboard(new AppearanceChoice(directory), sleep: sleep);
            view.SetMode(mode);
            var screen = view.Window;
            screen.Show();
            var now = new DateTimeOffset(new DateTime(2026, 12, 14, 22, 0, 0, DateTimeKind.Local));
            var reset = now.AddHours(102);
            var plan = new Plan(new Reading(55, reset), now, TimeZoneInfo.Local, 66);
            view.Appearance.Style(Colors.White, Colors.Black, Colors.Teal, false, 1);
            string hint = view.Draw(plan, now, false, null, null);
            await Task.Delay(120);
            CheckFields(screen);
            var modifier = (CheckBox)screen.FindName("SleepToggle");
            var goal = (TextBlock)screen.FindName("Goal");
            var advice = new TextBlockAutomationPeer(goal);
            var forecast = new TextBlockAutomationPeer((TextBlock)screen.FindName("Forecast"));
            Check(modifier.IsChecked == true &&
                hint.Contains(new WeeklyPace(plan, now, WeeklyPace.Schedule(plan, sleep)).Signed), "restored guidance and tray");
            Check(goal.Text == "Pause for about 3h 24m to reach zero." && advice.GetName() == goal.Text,
                "only the required pause across bedtime, including accessible text");
            Check(forecast.GetName().Contains("about 12 hours and 33 minutes before reset."),
                "overnight forecast still follows the schedule");
            capture(screen, "sleep");
            Toggle(modifier);
            view.Draw(plan, now, false, null, null);
            Check(goal.Text == "Pause for about 9h 36m to reach zero." && advice.GetName() == goal.Text,
                "same pause wording without sleep");
            Toggle(modifier);
            view.Draw(new Plan(new Reading(0, reset), now, TimeZoneInfo.Local, 66), now, false, null, null);
            Check(goal.Text == "Weekly limit reached. Wait for reset.", "no recovery advice when empty");
            var above = new Plan(new Reading(60, reset), now, TimeZoneInfo.Local, 66);
            Check(Controller.Alert(above, plan, true, sleep) != null && Controller.Alert(above, above, true, sleep) == null &&
                Controller.Alert(above, plan, true) == null, "only crossing on selected basis");
            view.Draw(plan, now, false, "Offline", null);
            Check(!((TextBlock)screen.FindName("Forecast")).IsVisible, "no stale projection");
            view.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            view.Draw(plan, now, false, null, null);
            ((TextBox)screen.FindName("Bedtime")).Focus();
            ((StackPanel)screen.FindName("SleepPanel")).BringIntoView();
            await Task.Delay(150);
            CheckFields(screen);
            capture(screen, "sleep-contrast");
            screen.Close();
            Toggle(toggle);
            TrayIconTests.CheckTray(pacer, ((TextBlock)window.FindName("Left")).Text, "Weekly Pace");
            Check(!new SleepChoice(directory).Enabled && ((TextBlock)window.FindName("Unit")).Text == "pace points",
                "toggle off");
            ((RadioButton)window.FindName("DailyMode")).IsChecked = true;
            Check(!toggle.IsVisible && untouched == File.ReadAllText(file), "daily plan preserved");
            Console.WriteLine("Sleep Modifier fields, restart, validation and daily isolation passed.");
        }
    }
}
