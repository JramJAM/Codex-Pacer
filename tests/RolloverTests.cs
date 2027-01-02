// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Pacer
{
    internal static class RolloverTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Rollover Mode failed at " + step);
        }

        static Rect Bounds(Window window, string name)
        {
            var element = (FrameworkElement)window.FindName(name);
            return element.IsVisible ? element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize))
                : Rect.Empty;
        }

        static Rect[] Layout(Window window)
        {
            window.UpdateLayout();
            return new[] { "DailyMode", "WeeklyMode", "Overview", "Dial", "Unit", "Advice", "Goal", "Spent", "BalanceTrack", "Details",
                "DashboardHeader", "Modes", "Footer", "CompactSummary", "CompactStatus", "ReturnDashboard",
                "SwitchPacing" }.Select(name => Bounds(window, name)).Concat(new[] { window.RestoreBounds }).ToArray();
        }

        internal static void CheckCorner(Window window)
        {
            var toggle = (ToggleButton)window.FindName("Rollover");
            var button = Bounds(window, "Rollover");
            var dial = Bounds(window, "Dial");
            var center = new Point(dial.Left + dial.Width / 2, dial.Top + dial.Height / 2);
            // The moving sign reaches 61 + 6 units from the center of the 132-unit dial.
            Check(button.Right < center.X && button.Bottom < center.Y &&
                (center - button.BottomRight).Length > 67 * dial.Width / 132 &&
                Bounds(window, "Overview").Contains(button), "button clears the ring and both moving signs");
            var hit = window.InputHitTest(new Point(button.Left + button.Width / 2, button.Top + button.Height / 2))
                as DependencyObject;
            Check(hit == toggle || hit != null && toggle.IsAncestorOf(hit), "separate hit target outside the dial");
            Check(toggle.Foreground == window.FindResource(toggle.IsChecked == true ? "OnAccent" : "Ink") &&
                (toggle.IsChecked == true ? toggle.Background == window.FindResource("Accent") :
                 ((SolidColorBrush)toggle.Background).Color.A == 0), "themed toggle state");
        }

        internal static void CheckHidden(Window window)
        {
            var toggle = (ToggleButton)window.FindName("Rollover");
            Check(!toggle.IsVisible && !toggle.IsEnabled && !toggle.Focus() && !toggle.IsKeyboardFocused,
                "hidden toggle is not a focus stop");
            var point = ((Grid)window.FindName("Dial")).TranslatePoint(new Point(5, 5), window);
            var hit = window.InputHitTest(point) as DependencyObject;
            Check(hit != toggle && (hit == null || !toggle.IsAncestorOf(hit)), "no hidden hit target");
        }

        internal static void CheckCompact(Window window)
        {
            CheckHidden(window);
            var card = (Button)window.FindName("SwitchPacing");
            var point = ((Grid)window.FindName("Dial")).TranslatePoint(new Point(6, 6), window);
            var hit = window.InputHitTest(point) as DependencyObject;
            Check(hit == card || hit != null && card.IsAncestorOf(hit), "compact corner belongs to the card");
        }

        static async Task SwitchView(Window window, string name)
        {
            var button = (Button)window.FindName(name);
            if (name == "CompactMode") DashboardMouseTests.ShiftClick(button);
            else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(130);
            window.UpdateLayout();
        }

        internal static async Task Run(Controller pacer, Budget budget, string directory)
        {
            var w = pacer.Window;
            var button = (ToggleButton)w.FindName("Rollover");
            var peer = new ToggleButtonAutomationPeer(button);
            var toggle = (IToggleProvider)peer.GetPattern(PatternInterface.Toggle);
            pacer.Start(false);
            await Checks.Ready(w);
            var daily = (RadioButton)w.FindName("DailyMode");
            var tip = (ToolTip)daily.ToolTip;
            var dailyPeer = new RadioButtonAutomationPeer(daily);
            var initial = Layout(w);
            Check(ToolTipService.GetIsEnabled(daily) && tip.PlacementTarget == daily && daily.Focus(), "daily hint focus");
            await Task.Delay(120);
            Check((daily.IsMouseOver || tip.IsOpen && tip.IsVisible) && daily.IsKeyboardFocused &&
                initial.SequenceEqual(Layout(w)) && dailyPeer.GetHelpText() == (string)tip.Content &&
                (string)tip.Content == "Equal share   25 pts\nRollover   0 pts\nStop at   75%", "daily hint and layout");
            toggle.Toggle();
            Check(((string)tip.Content).StartsWith("Base pace") && dailyPeer.GetHelpText() == (string)tip.Content &&
                daily.IsChecked == true && initial.SequenceEqual(Layout(w)), "tip updates without switching modes");
            toggle.Toggle();
            button.Focus();
            Check(!tip.IsOpen || daily.IsMouseOver, "focus hint closes on blur");
            var file = Path.Combine(directory, "budget.txt");
            var before = File.ReadAllText(file);
            Check(toggle != null && peer.GetName() == "Rollover Mode" && button.IsChecked == false, "default and name");
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                bool dark = scale == 1 || scale == 2;
                pacer.Appearance.Style(dark ? Colors.Black : Colors.White, dark ? Colors.White : Colors.Black,
                    Colors.DodgerBlue, scale == 2, scale);
                await Task.Delay(130);
                Check(tip.FontSize == w.FontSize * scale, "daily hint follows text scale");
                button.Visibility = Visibility.Collapsed;
                var original = Layout(w);
                button.Visibility = Visibility.Visible;
                Check(original.SequenceEqual(Layout(w)), "presence leaves layout unchanged");
                CheckCorner(w);
                Check(button.Focus(), "keyboard focus");
                toggle.Toggle();
                await Task.Delay(50);
                Check(original.SequenceEqual(Layout(w)), "focus and selection keep original layout at " + scale);
                CheckCorner(w);
                string left = PacingDisplay.Points(400m / 7);
                string stop = "Stop at " + PacingDisplay.Points(300m / 7) + "%";
                var points = (TextBlock)w.FindName("Left");
                var advice = (TextBlock)w.FindName("Advice");
                Check(button.IsChecked == true && button.ToolTip.ToString().Contains("(On)") &&
                    points.Text == left && advice.Text == stop && !new ModeChoice(directory).Weekly &&
                    new Budget(directory).Rollover, "day four and saved state");
                TrayIconTests.CheckTray(pacer, left, "Daily Allowance");
                await SwitchView(w, "CompactMode");
                CheckCompact(w);
                Check(!tip.IsOpen && !daily.IsVisible, "no compact hint");
                var compact = Layout(w);
                Check(points.Text == left && advice.Text == stop, "compact uses rollover");
                await SwitchView(w, "ReturnDashboard");
                toggle.Toggle();
                Check(points.Text == "25" && advice.Text == "Stop at 75%", "return to equal shares");
                await SwitchView(w, "CompactMode");
                CheckCompact(w);
                Check(compact.SequenceEqual(Layout(w)) && points.Text == "25" && advice.Text == "Stop at 75%",
                    "compact layout and equal shares");
                await SwitchView(w, "ReturnDashboard");
            }
            toggle.Toggle();
            string hint = (string)tip.Content;
            ((RadioButton)w.FindName("WeeklyMode")).IsChecked = true;
            Check((string)tip.Content == hint && daily.IsChecked == false, "daily hint while weekly is selected");
            CheckHidden(w);
            ((RadioButton)w.FindName("DailyMode")).IsChecked = true;
            Check(button.IsVisible && button.IsChecked == true && File.ReadAllText(file) == before,
                "switching views preserves preference and original reading");
            var now = DateTimeOffset.Now;
            var baseline = Layout(w);
            var balance = (TextBlock)w.FindName("Left");
            budget.Update(new Reading(30, budget.Last.Reset), now);
            pacer.DrawAt(now);
            Check(button.IsVisible && button.IsChecked == true && balance.Text == "0", "eligibility survives spending");
            pacer.DrawAt(now + PacingDisplay.MaxAge);
            Check((string)tip.Content == "Waiting for a current reading.", "expired daily hint");
            CheckHidden(w);
            budget.Update(new Reading(36, now.AddHours(91)), now);
            pacer.DrawAt(now);
            CheckHidden(w);
            Check(baseline.SequenceEqual(Layout(w)) && balance.Text == "9" && budget.Rollover, "below pace stays dormant");
            await SwitchView(w, "CompactMode");
            CheckCompact(w);
            Check(balance.Text == "9", "compact below pace");
            await SwitchView(w, "ReturnDashboard");
            budget.Update(new Reading(100, now.AddHours(165)), now);
            pacer.DrawAt(now);
            CheckHidden(w);
            Check(balance.Text == PacingDisplay.Points(100m / 7) && budget.Rollover, "exact pace after reset");
            budget.Update(new Reading(100, budget.Last.Reset), budget.Last.NextDay);
            pacer.DrawAt(budget.Last.Checked);
            Check(button.IsVisible && button.IsChecked == true && balance.Text == PacingDisplay.Points(200m / 7),
                "choice resumes on the next eligible day");
            Console.WriteLine("Rollover Mode, tray, separate hit target and unchanged dashboard/compact layouts passed.");
        }
    }
}
