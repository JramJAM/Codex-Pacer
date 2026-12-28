// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Pacer
{
    internal static class CompactLockTests
    {
        [DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(Drawing.Point point);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Compact lock failed at " + step);
        }

        // Give the child a real window from another process under its saved card.
        // Query Windows hit testing directly without moving the pointer or sending input.
        internal static Forms.Form ShowTarget(ProcessStartInfo start)
        {
            var target = new Forms.Form {
                FormBorderStyle = Forms.FormBorderStyle.None, StartPosition = Forms.FormStartPosition.Manual,
                Size = new Drawing.Size(1, 1)
            };
            target.Show();
            start.EnvironmentVariables["PACER_TEST_TARGET"] = target.Handle.ToString();
            return target;
        }

        internal static void CheckHits(Window window, bool locked)
        {
            var card = new WindowInteropHelper(window).Handle;
            var target = new IntPtr(long.Parse(Environment.GetEnvironmentVariable("PACER_TEST_TARGET")));
            var origin = window.PointToScreen(new Point());
            var end = window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight));
            // Keep the test surface directly behind the card even if another app opens.
            Check(SetWindowPos(target, card, (int)origin.X, (int)origin.Y, (int)(end.X - origin.X),
                (int)(end.Y - origin.Y), 0x0010), "position test surface without activation");
            var expected = locked ? target : card;
            var points = window.ActualWidth == window.ActualHeight ?
                new[] { new Point(window.ActualWidth / 2, window.ActualHeight / 2) } :
                new[] { new Point(12, 12), new Point(55, 65), new Point(160, 80), new Point(282, 17) };
            foreach (var point in points)
            {
                var screen = window.PointToScreen(point);
                var actual = WindowFromPoint(new Drawing.Point((int)screen.X, (int)screen.Y));
                Check(actual == expected, "native hit at " + point + ", locked " + locked +
                    ", expected " + expected + ", got " + actual);
            }
        }

        internal static async Task Run(Controller pacer, ManualResetEventSlim release, string directory, string step)
        {
            var w = pacer.Window;
            var tray = (Forms.ToolStripMenuItem)Checks.Menu(pacer).Items["LockCompact"];
            var setting = (MenuItem)w.FindName("LockCompact");
            var card = (Button)w.FindName("SwitchPacing");
            var rollover = (UIElement)w.FindName("Rollover");
            var back = (Button)w.FindName("ReturnDashboard");
            var compact = (Button)w.FindName("CompactMode");
            bool hidden = step == "locked-tray";
            pacer.Start(hidden);
            await Checks.Ready(w);
            await Task.Delay(180);
            Check(tray.CheckOnClick && tray.AccessibilityObject.Name == "Lock Mini and Compact" &&
                setting.IsCheckable && setting.IsChecked == tray.Checked && tray.Checked == (step != "lock"),
                "synchronized initial state");
            if (step == "lock")
            {
                var settings = await SettingsTests.Open(w);
                var peer = new MenuItemAutomationPeer(setting);
                Check(setting.Focus(), "focus Settings command");
                SettingsTests.Enter(setting);
                await Task.Delay(100);
                Check(settings.IsOpen && peer.GetName() == "Lock Mini and Compact (On)" && tray.Checked &&
                    new CompactLockChoice(directory).Locked, "Settings updates tray and saves");
                SettingsTests.CheckTopmost(w, false);
                Checks.Capture(settings, "lock-settings");
                foreach (int percent in new[] { 100, 75 })
                {
                    ((Slider)w.FindName("CompactOpacity")).Value = percent;
                    settings.IsOpen = false;
                    await Task.Delay(100);
                    compact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(180);
                    var bounds = w.RestoreBounds;
                    Check(!card.IsVisible && !back.IsVisible && !w.IsHitTestVisible && !rollover.IsVisible &&
                        ((TextBlock)w.FindName("CompactSummary")).IsVisible, "visible read-only card");
                    SettingsTests.CheckTopmost(w, true);
                    CompactTests.CheckOpacity(w, percent, true);
                    CheckHits(w, true);
                    if (percent == 100) Checks.Capture(w, "locked");
                    release.Reset();
                    pacer.Refresh();
                    await Task.Delay(60);
                    Check(((TextBlock)w.FindName("CompactStatus")).Text.StartsWith("Checking"), "refresh started");
                    release.Set();
                    await Checks.Ready(w);
                    Check(((TextBlock)w.FindName("CompactStatus")).Text.StartsWith("Updated"), "refresh finished");
                    tray.PerformClick();
                    await Task.Delay(120);
                    Check(!setting.IsChecked && w.IsHitTestVisible && card.IsVisible && back.IsVisible && !rollover.IsVisible &&
                        w.RestoreBounds == bounds, "tray unlock restores input in place");
                    SettingsTests.CheckTopmost(w, false);
                    CompactTests.CheckOpacity(w, percent);
                    CheckHits(w, false);
                    tray.PerformClick();
                    await Task.Delay(120);
                    Check(setting.IsChecked && w.RestoreBounds == bounds, "relock in place");
                    CheckHits(w, true);
                    if (percent == 75) break;
                    Checks.Menu(pacer).Items[0].PerformClick();
                    await Task.Delay(180);
                    RestartTests.CheckFixedDashboard(w);
                    settings = await SettingsTests.Open(w);
                }
                ThemeTests.CaptureMenu(Checks.Menu(pacer), "lock-tray");
                Console.WriteLine("Native cross-process hit testing passed at 100% and 75% opacity.");
                return;
            }
            if (!hidden)
            {
                Check(w.IsVisible && !w.IsHitTestVisible && !w.ShowActivated, "locked startup");
                CompactTests.CheckOpacity(w, 75, true);
                SettingsTests.CheckTopmost(w, true);
            }
            else Check(!w.IsVisible, "locked tray startup stays hidden");
            pacer.Show();
            await Task.Delay(200);
            RestartTests.CheckFixedDashboard(w);
            SettingsTests.CheckTopmost(w, false);
            Check(w.IsHitTestVisible && w.ShowActivated && compact.IsVisible, "reopen reaches dashboard");
            var menu = await SettingsTests.Open(w);
            if (hidden)
            {
                ((IToggleProvider)new MenuItemAutomationPeer(setting).GetPattern(PatternInterface.Toggle)).Toggle();
                Check(!tray.Checked && !new CompactLockChoice(directory).Locked, "accessible unlock");
            }
            menu.IsOpen = false;
            if (!hidden) compact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(140);
        }
    }
}
