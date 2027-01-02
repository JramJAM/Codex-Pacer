// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Pacer
{
    internal static class MiniTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Mini failed at " + step);
        }

        static void Click(Window window, string name)
        {
            ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void CheckRange(Window main, Window card)
        {
            var tip = (Grid)main.FindName("MeterTip");
            var other = (Grid)card.FindName("MeterTip");
            var points = (TextBlock)card.FindName("Left");
            string number = points.Text;
            double before = Canvas.GetTop(tip);
            var slider = (Slider)main.FindName("WeeklyRingSlider");
            slider.Value = 100;
            Check(Canvas.GetTop(tip) != before && Canvas.GetTop(tip) == Canvas.GetTop(other) &&
                points.Text == number && ((TextBlock)main.FindName("Left")).Text == number, "live weekly range");
            slider.Value = 10;
        }

        internal static void CheckRing(Window window)
        {
            window.UpdateLayout();
            var dial = (Grid)window.FindName("Dial");
            var value = (TextBlock)window.FindName("Left");
            var bounds = dial.TransformToAncestor(window).TransformBounds(new Rect(dial.RenderSize));
            var center = new Point(window.ActualWidth / 2, window.ActualHeight / 2);
            Check(dial.IsVisible && value.IsVisible && value.Text.Length > 0 &&
                Math.Abs(window.ActualWidth - window.ActualHeight) < 1 &&
                Math.Abs(bounds.Left + bounds.Width / 2 - center.X) < 1.5 &&
                Math.Abs(bounds.Top + bounds.Height / 2 - center.Y) < 1.5 &&
                dial.ActualWidth == 132 && dial.ActualHeight == 132 && new Rect(window.RenderSize).Contains(bounds),
                "ring fits and is centered " + bounds + " in " + window.RenderSize);
            // The five-unit focus border and the tip extending one unit past
            // the track must stay separate at every angle and text scale.
            var button = (Button)window.FindName("SwitchPacing");
            var ring = dial.TransformToVisual(button).TransformBounds(new Rect(dial.RenderSize));
            ring.Inflate(6, 6);
            Check(new Rect(button.RenderSize).Contains(ring), "clearance for focus and signed tip " + ring);
            var track = ((SolidColorBrush)window.FindResource("Track")).Color;
            var card = ((SolidColorBrush)window.FindResource("Card")).Color;
            var guide = ((SolidColorBrush)window.FindResource("TrackGuide")).Color;
            Check(Appearance.Contrast(track, card) >= 1.15 ||
                (guide.A == 255 && Appearance.Contrast(guide, card) >= 3), "visible unfilled track");
            foreach (string name in new[] { "ReturnDashboard", "CompactStatus", "CompactSummary", "Notice",
                "AppearanceNotice", "Advice", "Goal", "Rollover", "DashboardHeader", "Details" })
                Check(!((UIElement)window.FindName(name)).IsVisible, "hidden " + name);
            Check(((SolidColorBrush)value.Foreground).Color == ((SolidColorBrush)window.FindResource("Ink")).Color,
                "theme follows dashboard");
            CompactTests.CheckCorners(window, true, true);
        }

        internal static async Task Run(Controller pacer, bool restart)
        {
            var w = pacer.Window;
            var mini = (Button)w.FindName("MiniMode");
            var action = (Button)w.FindName("SwitchPacing");
            pacer.Start(false);
            await Checks.Ready(w);
            await Task.Delay(160);
            if (restart)
            {
                CheckRing(w);
                CompactTests.CheckOpacity(w, 75);
                CompactTests.Press(action, Key.Escape);
                await Task.Delay(140);
                RestartTests.CheckFixedDashboard(w);
                Check(mini.IsKeyboardFocused, "Escape restores Mini focus after restart");
                return;
            }

            Check(new ButtonAutomationPeer(mini).GetHelpText().Contains("Shift"), "Shift hint");
            var full = w.RestoreBounds;
            double footerHeight = ((StackPanel)w.FindName("Actions")).ActualHeight;
            Checks.Capture(w, "mini-dashboard");
            DashboardMouseTests.ShiftClick(mini);
            await Task.Delay(140);
            CheckRing(w);
            Checks.Capture(w, "mini-daily");
            Check(action.IsKeyboardFocused, "keyboard target");
            Click(w, "SwitchPacing");
            Check(((RadioButton)w.FindName("WeeklyMode")).IsChecked == true, "switch to weekly");
            CheckRing(w);
            Checks.Capture(w, "mini-weekly");
            Click(w, "SwitchPacing");
            CompactTests.Press(action, Key.Escape);
            await Task.Delay(140);
            Check(w.RestoreBounds == full && mini.IsKeyboardFocused, "Escape restores dashboard " + w.RestoreBounds + " / " + full + " focus " + mini.IsKeyboardFocused);
            CompactTests.CheckCorners(w, false);

            Click(w, "MiniMode");
            await Task.Delay(140);
            var card = pacer.IndependentWindow;
            Check(card != null && w.IsVisible && new ButtonAutomationPeer(mini).GetName() == "Close Mini Window",
                "Plain click opens alongside");
            CheckRing(card);
            RestartTests.CheckFooter(w);
            Check(((StackPanel)w.FindName("Actions")).ActualHeight == footerHeight, "single row with Close Mini");
            Checks.Capture(w, "mini-alongside");
            Click(card, "SwitchPacing");
            Check(((RadioButton)w.FindName("WeeklyMode")).IsChecked == true, "shared pacing");
            CheckRange(w, card);
            ((Slider)w.FindName("CompactOpacity")).Value = 75;
            var tray = Checks.Menu(pacer);
            tray.Items["LockCompact"].PerformClick();
            await Task.Delay(100);
            CompactTests.CheckOpacity(card, 75, true, w);
            CompactLockTests.CheckHits(card, true);
            SettingsTests.CheckTopmost(card, true);
            var position = card.RestoreBounds;
            TrayChoiceTests.RaiseClick(pacer, Forms.MouseButtons.Left, 1);
            await TrayChoiceTests.WaitForClick();
            Check(((RadioButton)w.FindName("DailyMode")).IsChecked == true &&
                ((TextBlock)card.FindName("Unit")).Text.Contains("left") && card.RestoreBounds == position &&
                card.IsVisible && w.IsVisible && !card.IsHitTestVisible, "single click updates locked Mini alongside dashboard");
            tray.Items["LockCompact"].PerformClick();
            CheckRing(card);
            CompactLockTests.CheckHits(card, false);
            Click(w, "CompactMode");
            await Task.Delay(140);
            CompactTests.CheckCardLayout(pacer.IndependentWindow);
            Check(((StackPanel)w.FindName("Actions")).ActualHeight == footerHeight, "single row with Close Compact");
            Checks.Capture(w, "compact-alongside");
            Click(pacer.IndependentWindow, "SwitchPacing");
            CheckRange(w, pacer.IndependentWindow);
            Click(pacer.IndependentWindow, "SwitchPacing");
            Click(w, "MiniMode");
            await Task.Delay(140);
            card = pacer.IndependentWindow;
            CheckRing(card);
            var area = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(card).Handle).WorkingArea;
            tray.Show(area.Location);
            ((Forms.ToolStripMenuItem)tray.Items["WidgetPosition"]).DropDownItems[3].PerformClick();
            tray.Close();
            await Task.Delay(100);
            var corner = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
            Check(corner.X == area.Right && corner.Y == area.Bottom, "tray snap");
            Click(w, "Hide");
            CompactTests.Press((Button)card.FindName("SwitchPacing"), Key.Escape);
            await Task.Delay(140);
            Check(w.IsVisible && pacer.IndependentWindow == null, "Escape restores a hidden dashboard");
            DashboardMouseTests.ShiftClick(mini);
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1.5);
            await Task.Delay(150);
            CheckRing(w);
            Check(Math.Abs(w.ActualWidth - DashboardLayout.MiniSize(1.5)) < 1, "text scaling");
            Checks.Capture(w, "mini-contrast");
            Console.WriteLine("Mini shape, Escape, pacing, Shift, opacity, lock, switching and snap passed.");
        }
    }
}
