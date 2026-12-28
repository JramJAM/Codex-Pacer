// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Drawing;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;
using Colors = System.Windows.Media.Colors;
using Forms = System.Windows.Forms;

namespace Pacer
{
    internal static class TrayChoiceTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Tray icon choice failed at " + step);
        }

        static Forms.NotifyIcon Tray(Controller pacer)
        {
            var field = typeof(Controller).GetField("tray", BindingFlags.Instance | BindingFlags.NonPublic);
            return (Forms.NotifyIcon)field.GetValue(pacer);
        }

        internal static void RaiseClick(Controller pacer, Forms.MouseButtons button, int clicks)
        {
            var name = clicks == 2 ? "OnMouseDoubleClick" : "OnMouseClick";
            var method = typeof(Forms.NotifyIcon).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            method.Invoke(Tray(pacer), new object[] { new Forms.MouseEventArgs(button, clicks, 0, 0, 0) });
        }

        internal static Task WaitForClick()
        {
            return Task.Delay(Forms.SystemInformation.DoubleClickTime + 160);
        }

        static Forms.ToolStripMenuItem Choice(Forms.NotifyIcon tray, bool expected)
        {
            var item = tray.ContextMenuStrip.Items["ShowPoints"] as Forms.ToolStripMenuItem;
            const string caption = "Show points on tray icon";
            Check(item != null && item.CheckOnClick && item.Enabled && item.Text.Replace("&", "") == caption &&
                item.AccessibilityObject.Name == caption, "accessible checkable menu command");
            bool announced = (item.AccessibilityObject.State & Forms.AccessibleStates.Checked) != 0;
            Check(item.Checked == expected && announced == expected, "checked state");
            return item;
        }

        static Icon Clock(Forms.NotifyIcon tray)
        {
            Choice(tray, false);
            using (var original = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location))
            using (var expected = original.ToBitmap())
            using (var actual = tray.Icon.ToBitmap())
            {
                Check(actual.Size == expected.Size, "original clock size");
                for (int y = 0; y < actual.Height; ++y)
                for (int x = 0; x < actual.Width; ++x)
                    Check(actual.GetPixel(x, y) == expected.GetPixel(x, y), "original clock pixels");
            }
            return tray.Icon;
        }

        static async Task Ready(Controller pacer)
        {
            var refresh = (Button)pacer.Window.FindName("Refresh");
            for (int i = 0; !refresh.IsEnabled && i < 100; ++i) await Task.Delay(40);
            Check(refresh.IsEnabled && !pacer.Window.IsVisible, "hidden refresh");
        }

        static async Task CheckIntervalRestart(string directory, WindowsStartup startup)
        {
            string profile = System.IO.Path.Combine(directory, "forecast");
            new ForecastInterval(profile).Select(5);
            int reads = 0;
            // At 5% used, five seconds of rest moves depletion by 100 seconds.
            var reset = DateTimeOffset.Now.AddHours(167);
            using (var pacer = new Controller(new Budget(profile), delegate {
                ++reads;
                return new Reading(95, reset);
            }, startup, new AppearanceChoice(profile), new ModeChoice(profile), profile))
            {
                pacer.Start(true);
                await Ready(pacer);
                var tray = Tray(pacer);
                string before = tray.Text.Split('\n')[3];
                Check(before.EndsWith("before reset"), "depletion on hidden daily startup");
                for (int i = 0; i < 75 && tray.Text.EndsWith(before); ++i) await Task.Delay(100);
                string after = tray.Text.Split('\n')[3];
                Check(before != after && after.EndsWith("before reset") && reads == 1 &&
                    !pacer.Window.IsVisible, "saved five-second refresh without another usage read");
            }
        }

        internal static async Task Run(Controller pacer, string directory, WindowsStartup startup)
        {
            var now = DateTimeOffset.Now;
            pacer.DrawAt(now);
            var tray = Tray(pacer);
            string hint = tray.Text;
            Choice(tray, true).PerformClick();
            pacer.DrawAt(now);
            var clock = Clock(tray);
            ThemeTests.CaptureMenu(tray.ContextMenuStrip, "menu-clock");
            Check(!pacer.Window.IsVisible && tray.Text == hint, "toggle preserves daily tooltip");
            pacer.Appearance.Style(Colors.Black, Colors.White, Colors.Yellow, true, 1);
            Check(tray.Icon == clock, "contrast change keeps clock");
            pacer.Appearance.Apply();

            // Reopen from the same isolated settings with a new week, then simulate
            // an outage and an improving balance so the fixture never triggers alerts.
            var reset = DateTimeOffset.Now.AddHours(60);
            int reads = 0;
            using (var next = new Controller(new Budget(directory), delegate {
                if (++reads == 2) throw new ReadFailure("Offline");
                return new Reading(reads == 1 ? 60 : 65, reset);
            }, startup, new AppearanceChoice(directory), new ModeChoice(directory), directory))
            {
                bool opened = false;
                next.Window.IsVisibleChanged += delegate { if (next.Window.IsVisible) opened = true; };
                next.Start(true);
                var other = Tray(next);
                var restored = Clock(other);
                await Ready(next);
                var timer = (System.Windows.Threading.DispatcherTimer)typeof(Controller)
                    .GetField("timer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(next);
                Check(timer.IsEnabled && timer.Interval.TotalSeconds >= 59 && timer.Interval.TotalSeconds <= 60,
                    "minute display interval after success");
                Check(other.Icon == restored && other.Text.Contains("Daily Allowance"), "hidden startup");
                RaiseClick(next, Forms.MouseButtons.Left, 1);
                Check(!new ModeChoice(directory).Weekly, "wait for double-click before switching");
                await WaitForClick();
                Check(new ModeChoice(directory).Weekly && !opened && reads == 1, "hidden single click saves weekly without a refresh");
                Check(other.Icon == restored && other.Text.Contains("Weekly Pace"), "mode change keeps clock");
                next.Refresh();
                await Ready(next);
                Check(other.Icon == restored && other.Text.Contains("No current reading"), "offline clock");
                Check(timer.Interval == TimeSpan.FromMinutes(1), "minute display interval during retry");
                Choice(other, false).PerformClick();
                TrayIconTests.CheckTray(next, "?", "Weekly Pace");
                Choice(other, true).PerformClick();
                restored = Clock(other);
                next.Refresh();
                await Ready(next);
                Check(reads == 3 && other.Icon == restored && other.Text.Contains("65% left"), "clock recovery");
                Choice(other, false).PerformClick();
                TrayIconTests.CheckTray(next, ((TextBlock)next.Window.FindName("Left")).Text, "Weekly Pace");
                RaiseClick(next, Forms.MouseButtons.Left, 1);
                await WaitForClick();
                Check(!new ModeChoice(directory).Weekly, "single click returns to daily");
                Check(!opened, "tray actions kept dashboard hidden");
            }
            Check(tray.Icon == clock, "original clock still active");
            Choice(tray, false).PerformClick();
            Choice(tray, true);
            TrayIconTests.CheckTray(pacer, ((TextBlock)pacer.Window.FindName("Left")).Text, "Daily Allowance");
            Check(!pacer.Window.IsVisible, "daily toggle kept dashboard hidden");
            await CheckIntervalRestart(directory, startup);
            Console.WriteLine("Tray menu, accessibility, original clock, hidden restart and recovery passed.");
        }
    }
}
