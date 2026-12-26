// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms = System.Windows.Forms;
using Item = System.Windows.Forms.ToolStripMenuItem;

namespace Pacer
{
    internal static class TraySettingsTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Tray settings failed at " + step);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(System.Drawing.Point point);

        // Dispatch only to the test popup. Never move the system pointer or
        // send input to the notification area or another application.
        static void ClickCorner(Item snap, int index)
        {
            var popup = snap.DropDown;
            var bounds = popup.Items[index].Bounds;
            var point = new IntPtr(((bounds.Top + bounds.Height / 2) << 16) | (bounds.Left + bounds.Width / 2));
            const int move = 0x200, down = 0x201, up = 0x202;
            foreach (int message in new[] { move, down, up })
            {
                var mouse = Forms.Message.Create(popup.Handle, message, message == down ? (IntPtr)1 : IntPtr.Zero, point);
                if (!Forms.Application.FilterMessage(ref mouse)) popup.WindowTarget.OnMessage(ref mouse);
            }
        }

        static void OutsideClick(Window card)
        {
            // Route a press on the test card through the real menu message filter.
            var handle = new System.Windows.Interop.WindowInteropHelper(card).Handle;
            var mouse = Forms.Message.Create(handle, 0x201, (IntPtr)1, (IntPtr)0x00100010);
            Forms.Application.FilterMessage(ref mouse);
        }

        static void MenuKey(Forms.ToolStripDropDown menu, Forms.Keys key)
        {
            var message = Forms.Message.Create(menu.Handle, 0x100, (IntPtr)key, IntPtr.Zero);
            if (!Forms.Application.FilterMessage(ref message))
                Check(message.HWnd == menu.Handle && menu.PreProcessMessage(ref message), "route " + key);
        }

        internal static async Task Run(Controller pacer, string directory)
        {
            var w = pacer.Window;
            pacer.Start(true);
            await Checks.Ready(w);
            var tray = Checks.Menu(pacer);
            var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            // Force the new card to overlap the open menus at the first corner.
            var gearTop = (MenuItem)w.FindName("AlwaysOnTop");
            gearTop.IsChecked = true;
            tray.Show(area.Location);
            var snap = (Item)tray.Items["SnapCompact"];
            Check(tray.Items.OfType<Item>().Skip(3).Select(i => i.Name).SequenceEqual(new[] {
                "SnapCompact", "AlwaysOnTop", "AllowanceTime", "ForecastRefresh", "LockCompact",
                "Startup", "OpacitySetting", "Quit" }), "one sorted group, preserving tray actions");
            Check(snap.Text.Replace("&", "") == "Snap Compact Window To" &&
                snap.DropDownItems.Cast<Item>().Select(i => i.Text).SequenceEqual(
                    new[] { "Top Left", "Top Right", "Bottom Left", "Bottom Right" }), "corner labels");
            snap.ShowDropDown();
            Check(snap.DropDown.Visible && snap.DropDown.Renderer == tray.Renderer, "native themed submenu");
            int closes = 0;
            tray.Closed += delegate { ++closes; };
            snap.DropDown.Closed += delegate { ++closes; };
            ClickCorner(snap, 0);
            await Task.Delay(150);
            var card = pacer.IndependentWindow;
            Check(!w.IsVisible && !w.IsLoaded && card != null && card.IsVisible, "hidden tray start opens only card");
            var origin = card.PointToScreen(new Point());
            Check(origin.X == area.Left && origin.Y == area.Top, "invocation work area");
            Check(tray.Visible && snap.DropDown.Visible && closes == 0, "both menus stay open on first snap");
            foreach (var openMenu in new Forms.ToolStripDropDown[] { tray, snap.DropDown })
                Check(WindowFromPoint(openMenu.PointToScreen(new System.Drawing.Point(8, 10))) == openMenu.Handle,
                    "open menus remain clickable above a topmost card");
            foreach (int index in new[] { 1, 2, 3 })
            {
                ClickCorner(snap, index);
                await Task.Delay(120);
                bool right = index != 2, bottom = index != 1;
                var corner = card.PointToScreen(new Point(right ? card.ActualWidth : 0, bottom ? card.ActualHeight : 0));
                Check(corner.X == (right ? area.Right : area.Left) && corner.Y == (bottom ? area.Bottom : area.Top) &&
                    card == pacer.IndependentWindow, "correction moves the same card immediately");
                Check(tray.Visible && snap.DropDown.Visible && closes == 0, "no close or reopen on correction");
            }
            bool compact;
            var saved = WindowPlacement.Decode(File.ReadAllText(Path.Combine(directory, "widget.txt")), out compact);
            var final = card.PointToScreen(new Point());
            Check(!compact && saved.X == final.X && saved.Y == final.Y, "last choice saved before dismissal");
            OutsideClick(card);
            await Task.Delay(80);
            Check(!tray.Visible && !snap.DropDown.Visible && closes == 2, "outside click dismisses both menus");
            SettingsTests.CheckTopmost(card, true);
            gearTop.IsChecked = false;
            tray.Show(area.Location);
            snap.ShowDropDown();
            snap.DropDownItems[1].Select();
            MenuKey(snap.DropDown, Forms.Keys.Enter);
            await Task.Delay(100);
            var upper = card.PointToScreen(new Point(card.ActualWidth, 0));
            Check(upper.X == area.Right && upper.Y == area.Top && tray.Visible && snap.DropDown.Visible &&
                closes == 2, "keyboard correction keeps submenu visible");
            MenuKey(snap.DropDown, Forms.Keys.Down);
            MenuKey(snap.DropDown, Forms.Keys.Enter);
            var corrected = card.PointToScreen(new Point(0, card.ActualHeight));
            Check(corrected.X == area.Left && corrected.Y == area.Bottom && closes == 2,
                "keyboard stays in the list for another selection");
            MenuKey(snap.DropDown, Forms.Keys.Escape);
            Check(tray.Visible && !snap.DropDown.Visible, "Escape returns to root menu");
            MenuKey(tray, Forms.Keys.Escape);
            Check(!tray.Visible, "Escape dismisses root menu");

            var forecast = ((Item)tray.Items["ForecastRefresh"]).DropDownItems.Cast<Item>().ToArray();
            var gearForecast = (MenuItem)w.FindName("ForecastRefresh");
            gearForecast.IsEnabled = false;
            Check(!tray.Items["ForecastRefresh"].Enabled, "disabled forecast follows gear");
            gearForecast.IsEnabled = true;
            tray.Show(area.Location);
            ((Item)tray.Items["ForecastRefresh"]).ShowDropDown();
            forecast[1].PerformClick();
            Check(!tray.Visible, "ordinary settings still close the tray menu");
            forecast[1].PerformClick();
            Check(forecast.Single(i => i.Checked) == forecast[1] && ((MenuItem)gearForecast.Items[1]).IsChecked &&
                new ForecastInterval(directory).Seconds == 15, "exclusive and persisted interval");
            ((MenuItem)gearForecast.Items[3]).IsChecked = true;
            Check(forecast.Single(i => i.Checked) == forecast[3], "gear updates tray interval");
            var top = (Item)tray.Items["AlwaysOnTop"];
            top.PerformClick();
            Check(new AlwaysOnTopChoice(directory).AlwaysOnTop && gearTop.IsChecked,
                "topmost persisted from tray");
            SettingsTests.CheckTopmost(card, true);
            gearTop.IsChecked = false;
            Check(!top.Checked, "gear updates tray topmost");
            tray.Items["LockCompact"].PerformClick();
            var opacity = (Item)tray.Items["OpacitySetting"];
            var slider = (Forms.TrackBar)((Forms.ToolStripControlHost)opacity.DropDownItems[0]).Control;
            var source = (Slider)w.FindName("CompactOpacity");
            source.IsEnabled = false;
            Check(!opacity.Enabled, "disabled opacity follows gear");
            source.IsEnabled = true;
            tray.Show(area.Location);
            opacity.ShowDropDown();
            slider.Value = 73;
            Check(slider.Visible && opacity.Text.Contains("73%"), "visible percentage");
            tray.Close();
            CompactTests.CheckOpacity(card, 73, true, w);
            Check(File.ReadAllText(Path.Combine(directory, "opacity.txt")).Trim() == "73", "saved opacity");
            source.Value = 85;
            Check(slider.Value == 85, "gear updates tray opacity");

            var open = w.Dispatcher.InvokeAsync(() => tray.Items["AllowanceTime"].PerformClick());
            await Task.Delay(160);
            if (open.Task.IsCompleted) await open.Task;
            var dialog = Application.Current.Windows.Cast<Window>().Single(x => x.Title == "Daily allowance time");
            Check(dialog.IsVisible && !w.IsVisible, "tray editor without dashboard");
            ((RadioButton)dialog.FindName("Custom")).IsChecked = true;
            ((TextBox)dialog.FindName("Time")).Text = "735";
            var save = (Button)dialog.FindName("Save");
            ((RoutedCommand)save.Command).Execute(null, save);
            await open.Task;
            Check(new Budget(directory).AllowanceTime == 455, "tray editor persists time");
            pacer.Show();
            await Task.Delay(160);
            var main = w.RestoreBounds;
            snap.DropDownItems[3].PerformClick();
            await Task.Delay(120);
            var end = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
            Check(card == pacer.IndependentWindow && !card.IsHitTestVisible && w.RestoreBounds == main &&
                end.X == area.Right && end.Y == area.Bottom, "move locked card alone");
            card.Close();
            pacer.ToggleCompact(ModifierKeys.None);
            await Task.Delay(120);
            w.Close();
            Check(!w.IsVisible, "ordinary compact hidden");
            tray.Show(area.Location);
            snap.ShowDropDown();
            ClickCorner(snap, 2);
            await Task.Delay(120);
            Check(w.IsVisible && !w.IsHitTestVisible && pacer.IndependentWindow == null &&
                tray.Visible && snap.DropDown.Visible, "restore locked compact without dismissing");
            top.PerformClick();
            Check(!tray.Visible && !snap.DropDown.Visible, "another tray action dismisses after a snap");
            top.PerformClick();
            SettingsTests.CheckTopmost(w, true);
            slider.Value = 64;
            CompactTests.CheckOpacity(w, 64, true);
            var lower = w.PointToScreen(new Point(0, w.ActualHeight));
            Check(lower.X == area.Left && lower.Y == area.Bottom, "ordinary compact lower left");
            tray.Items["LockCompact"].PerformClick();
            w.Close();
            using (var owner = new Forms.Form { ShowInTaskbar = false, Width = 100, Height = 100 })
            {
                owner.Show();
                await Task.Delay(100);
                Check(!w.IsVisible && !w.IsActive, "unlocked card hidden before tray command");
                tray.Show(area.Location);
                snap.ShowDropDown();
                ClickCorner(snap, 3);
                await Task.Delay(150);
                Check(w.IsVisible && !w.IsActive && tray.Visible && snap.DropDown.Visible,
                    "restoring an unlocked compact leaves the tray in control");
                OutsideClick(w);
                Check(!tray.Visible && !snap.DropDown.Visible, "outside click after restoring ordinary compact");
            }
            Console.WriteLine("Tray settings, repeated snaps, keyboard, dismissal, hidden startup and lock passed.");
        }
    }
}
