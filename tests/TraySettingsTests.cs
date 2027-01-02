// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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
        static void Click(Forms.ToolStripItem item)
        {
            var bounds = item.Bounds;
            ClickAt(item.Owner, bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        }

        static void ClickAt(Forms.Control control, int x, int y)
        {
            var point = new IntPtr((y << 16) | x);
            const int move = 0x200, down = 0x201, up = 0x202;
            foreach (int message in new[] { move, down, up })
            {
                var mouse = Forms.Message.Create(control.Handle, message, message == down ? (IntPtr)1 : IntPtr.Zero, point);
                if (!Forms.Application.FilterMessage(ref mouse)) control.WindowTarget.OnMessage(ref mouse);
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

        static void TypeField(Forms.ToolStripTextBox time, string text)
        {
            var field = time.TextBox;
            ClickAt(field, 15, field.Height / 2);
            Check(field.Focused, "menu field receives focus");
            field.SelectAll();
            foreach (char digit in text)
            {
                var key = Forms.Message.Create(field.Handle, 0x102, (IntPtr)digit, IntPtr.Zero);
                if (!Forms.Application.FilterMessage(ref key)) field.WindowTarget.OnMessage(ref key);
            }
            Check(field.Text == text, "typing into the menu field");
        }

        static void ControlKey(Forms.Control control, Forms.Keys key)
        {
            Check(control.Focused, "control focused for " + key);
            var message = Forms.Message.Create(control.Handle, 0x100, (IntPtr)key, IntPtr.Zero);
            if (!Forms.Application.FilterMessage(ref message) && !control.PreProcessMessage(ref message))
                control.WindowTarget.OnMessage(ref message);
        }

        static async Task CheckEditor(Controller pacer, string directory)
        {
            var tray = Checks.Menu(pacer);
            var editor = (Item)tray.Items["AllowanceTime"];
            var controls = editor.DropDownItems;
            var time = (Forms.ToolStripTextBox)controls["Time"];
            var hour = (Forms.ToolStripComboBox)controls["Hour"];
            var minute = (Forms.ToolStripComboBox)controls["Minute"];
            var period = (Forms.ToolStripComboBox)controls["Meridiem"];
            var pickers = new[] { hour, minute, period };
            int closes = 0;
            editor.DropDown.Closed += delegate { ++closes; };
            Click(editor);
            await Task.Delay(100);
            Check(editor.DropDown.Visible && !time.Enabled && pickers.All(p => !p.Enabled),
                "automatic time opens inside tray");
            Click(controls["Custom"]);
            Check(time.TextBox.Focused && time.TextBox.ClientSize.Height >= time.Font.Height,
                "custom time opens ready for typing");
            Check(pickers.All(p => p.Enabled && p.Visible && !string.IsNullOrEmpty(p.AccessibleName)) &&
                hour.Items.Count == 12 && minute.Items.Count == 60 && period.Items.Count == 2,
                "hour, minute and AM/PM lists");
            Action<string, int, int, int> preview = (text, h, m, ampm) => {
                TypeField(time, text);
                Check(hour.SelectedIndex == h - 1 && minute.SelectedIndex == m && period.SelectedIndex == ampm,
                    "preview " + text);
            };
            preview("9am", 9, 0, 0);
            preview("245pm", 2, 45, 1);
            preview("915am", 9, 15, 0);
            preview("4pm", 4, 0, 1);
            preview("09:00", 9, 0, 0);
            preview("14:45", 2, 45, 1);
            preview("1430", 2, 30, 1);
            hour.Focus();
            Check(time.Text == "2:30 PM", "focus change formats time");
            ControlKey(hour.ComboBox, Forms.Keys.End);
            minute.SelectedIndex = 0;
            Check(time.Text == "12:00 PM", "pick noon");
            period.SelectedIndex = 0;
            Check(time.Text == "12:00 AM", "pick midnight");
            minute.SelectedIndex = 57;
            period.SelectedIndex = 1;
            Check(time.Text == "12:57 PM", "period preserves minute");
            Click(controls["Cancel"]);
            Check(!time.Enabled && new Budget(directory).AllowanceTime == null, "cancel picker changes");
            Click(controls["Custom"]);
            TypeField(time, "2530");
            Click(controls["Save"]);
            Check(new Budget(directory).AllowanceTime == null && controls["Status"].Text.Contains("Invalid"),
                "invalid time keeps editor open");
            TypeField(time, "735");
            Click(controls["Automatic"]);
            Check(!time.Enabled && time.Text != "735", "automatic displays reset time");
            Click(controls["Custom"]);
            Check(AllowanceDialog.Parse(time.Text) == 455, "switching back retains the custom draft");
            var themes = pacer.Appearance.Catalog.Themes;
            foreach (var theme in new[] { themes.First(t => !t.Dark), themes.First(t => t.Dark), null })
            {
                pacer.Appearance.Select(theme);
                Check(AllowanceDialog.Parse(time.Text) == 455 &&
                    pickers.All(p => p.BackColor == time.BackColor && p.ForeColor == time.ForeColor) &&
                    time.BackColor == TrayMenu.Token(pacer.Window, "Input") &&
                    time.ForeColor == TrayMenu.Token(pacer.Window, "InputText"), "live theme preserves draft");
            }
            Click(controls["Save"]);
            Check(new Budget(directory).AllowanceTime == 455 && time.Text == "7:35 AM", "saved time");
            minute.SelectedIndex = 59;
            Click(controls["Save"]);
            Check(new Budget(directory).AllowanceTime == 479 && time.Text == "7:59 AM", "save picked time");
            TypeField(time, "15");
            Click(controls["Cancel"]);
            Check(new Budget(directory).AllowanceTime == 479 && time.Text == "7:59 AM", "cancel restores saved time");
            Click(controls["Automatic"]);
            Click(controls["Save"]);
            Check(!time.Enabled && new Budget(directory).AllowanceTime == null, "restore automatic time");
            Click(controls["Custom"]);
            TypeField(time, "245pm");
            ControlKey(time.TextBox, Forms.Keys.Enter);
            Check(new Budget(directory).AllowanceTime == 885, "Enter saves time inside tray");
            Check(tray.Visible && editor.DropDown.Visible && closes == 0, "editor stays open for corrections");
            TypeField(time, "930");
            ControlKey(time.TextBox, Forms.Keys.Escape);
            Check(tray.Visible && !editor.DropDown.Visible, "Escape from time field returns to tray");
            Click(editor);
            Check(time.Text == "2:45 PM" && time.Enabled && hour.SelectedIndex == 1 &&
                minute.SelectedIndex == 45 && period.SelectedIndex == 1, "discard draft on Escape");
            TypeField(time, "1530");
        }

        internal static async Task Run(Controller pacer, string directory, WindowsStartup startup)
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
            var snap = (Item)tray.Items["WidgetPosition"];
            Check(tray.Items.OfType<Item>().Skip(3).Select(i => i.Name).SequenceEqual(new[] {
                "WidgetPosition", "AlwaysOnTop", "AllowanceTime", "ForecastRefresh", "LockCompact",
                "Startup", "OpacitySetting", "WeeklyRingSetting", "Quit" }), "one sorted group, preserving tray actions");
            Check(snap.Text.Replace("&", "") == "Mini/Compact Position" &&
                snap.DropDownItems.OfType<Item>().Take(4).Select(i => i.Text).SequenceEqual(
                    new[] { "Top Left", "Top Right", "Bottom Left", "Bottom Right" }), "corner labels");
            snap.ShowDropDown();
            Check(snap.DropDown.Visible && snap.DropDown.Renderer == tray.Renderer, "native themed submenu");
            int closes = 0;
            tray.Closed += delegate { ++closes; };
            snap.DropDown.Closed += delegate { ++closes; };
            Click(snap.DropDownItems[0]);
            await Task.Delay(150);
            var card = pacer.IndependentWindow;
            Check(!w.IsVisible && !w.IsLoaded && card != null && card.IsVisible, "hidden tray start opens only card");
            var origin = card.PointToScreen(new Point());
            area = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(card).Handle).WorkingArea;
            Check(origin.X == area.Left && origin.Y == area.Top, "widget work area");
            Check(tray.Visible && snap.DropDown.Visible && closes == 0, "both menus stay open on first snap");
            foreach (var openMenu in new Forms.ToolStripDropDown[] { tray, snap.DropDown })
                Check(WindowFromPoint(openMenu.PointToScreen(new System.Drawing.Point(8, 10))) == openMenu.Handle,
                    "open menus remain clickable above a topmost card");
            foreach (int index in new[] { 1, 2, 3 })
            {
                Click(snap.DropDownItems[index]);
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

            var forecastMenu = (Item)tray.Items["ForecastRefresh"];
            var forecast = forecastMenu.DropDownItems.Cast<Item>().ToArray();
            var gearForecast = (MenuItem)w.FindName("ForecastRefresh");
            gearForecast.IsEnabled = false;
            Check(!tray.Items["ForecastRefresh"].Enabled, "disabled forecast follows gear");
            gearForecast.IsEnabled = true;
            tray.Show(area.Location);
            int rootCloses = 0, forecastCloses = 0;
            tray.Closed += delegate { ++rootCloses; };
            forecastMenu.DropDown.Closed += delegate { ++forecastCloses; };
            var points = (Item)tray.Items["ShowPoints"];
            var signIn = (Item)tray.Items["Startup"];
            foreach (bool enabled in new[] { true, false })
            {
                Click(points);
                Check(points.Checked == !enabled && new TrayIconChoice(directory).ShowPoints == !enabled,
                    "show points stays in sync");
                Click(signIn);
                Check(tray.Visible && signIn.Checked == enabled && startup.Enabled == enabled &&
                    ((MenuItem)w.FindName("Startup")).IsChecked == enabled, "repeat isolated sign-in setting");
            }
            Click(forecastMenu);
            foreach (int index in new[] { 0, 2, 1, 1 })
            {
                Click(forecast[index]);
                await Task.Delay(60);
                Check(tray.Visible && forecastMenu.DropDown.Visible && forecastCloses == 0 &&
                    forecast.Single(i => i.Checked) == forecast[index] &&
                    new ForecastInterval(directory).Seconds == ForecastInterval.Options[index],
                    "repeated forecast correction without closing");
            }
            Check(forecast.Single(i => i.Checked) == forecast[1] && ((MenuItem)gearForecast.Items[1]).IsChecked &&
                new ForecastInterval(directory).Seconds == 15, "exclusive and persisted interval");
            ((MenuItem)gearForecast.Items[3]).IsChecked = true;
            Check(forecast.Single(i => i.Checked) == forecast[3], "gear updates tray interval");
            var top = (Item)tray.Items["AlwaysOnTop"];
            Click(top);
            Check(tray.Visible && !forecastMenu.DropDown.Visible, "move from interval list to root toggle");
            Check(new AlwaysOnTopChoice(directory).AlwaysOnTop && gearTop.IsChecked,
                "topmost persisted from tray");
            SettingsTests.CheckTopmost(card, true);
            gearTop.IsChecked = false;
            Check(!top.Checked, "gear updates tray topmost");
            foreach (bool locked in new[] { true, false, true })
            {
                Click(tray.Items["LockCompact"]);
                Check(tray.Visible && new CompactLockChoice(directory).Locked == locked &&
                    card.IsHitTestVisible != locked, "repeat lock setting");
            }
            var opacity = (Item)tray.Items["OpacitySetting"];
            var slider = (Forms.TrackBar)((Forms.ToolStripControlHost)opacity.DropDownItems[0]).Control;
            var source = (Slider)w.FindName("CompactOpacity");
            source.IsEnabled = false;
            Check(!opacity.Enabled, "disabled opacity follows gear");
            source.IsEnabled = true;
            Click(opacity);
            await Task.Delay(80);
            ClickAt(slider, 25, slider.Height / 2);
            Check(slider.Value < 100 && slider.Visible && tray.Visible, "opacity track press");
            ClickAt(slider, 40, slider.Height / 2);
            Check(slider.Value < 95 && slider.Visible && tray.Visible, "second opacity track press");
            slider.Value = 73;
            Check(slider.Visible && opacity.Text.Contains("73%"), "visible percentage");
            CompactTests.CheckOpacity(card, 73, true, w);
            await Task.Delay(350);
            Check(File.ReadAllText(Path.Combine(directory, "opacity.txt")).Trim() == "73", "saved opacity");
            source.Value = 85;
            Check(slider.Value == 85, "gear updates tray opacity");
            ControlKey(slider, Forms.Keys.Left);
            Check(slider.Value == 84 && source.Value == 84 && slider.Visible, "keyboard opacity");
            ControlKey(slider, Forms.Keys.Enter);
            Check(tray.Visible && slider.Visible, "Enter keeps the opacity control open");
            ControlKey(slider, Forms.Keys.Escape);
            Check(tray.Visible && !slider.Visible, "Escape from slider returns to tray");

            var range = (Item)tray.Items["WeeklyRingSetting"];
            var pointsField = (Forms.ToolStripTextBox)range.DropDownItems["WeeklyRingPoints"];
            var track = (Forms.TrackBar)((Forms.ToolStripControlHost)range.DropDownItems["WeeklyRingSlider"]).Control;
            var gearField = (TextBox)w.FindName("WeeklyRingPoints");
            var gearSlider = (Slider)w.FindName("WeeklyRingSlider");
            Click(range);
            await Task.Delay(80);
            Check(pointsField.Text == "10" && track.Value == 10 && track.Visible, "default weekly range");
            TypeField(pointsField, "20");
            Check(gearField.Text == "20" && gearSlider.Value == 20 && track.Value == 20 &&
                new WeeklyRingRange(directory).Points == 20, "weekly range saved and mirrored");
            TypeField(pointsField, "0");
            ControlKey(pointsField.TextBox, Forms.Keys.Enter);
            Check(pointsField.Text == "20" && track.Value == 20, "invalid range restored");
            ControlKey(pointsField.TextBox, Forms.Keys.Down);
            ControlKey(track, Forms.Keys.Right);
            Check(pointsField.Text == "21" && gearSlider.Value == 21, "weekly range keyboard step");
            ControlKey(track, Forms.Keys.Up);
            track.Value = 100;
            Check(gearField.Text == "100" && pointsField.Text == "100" && gearSlider.Value == 100,
                "tray slider updates gear and both fields");
            gearField.Text = "1";
            Check(track.Value == 1 && pointsField.Text == "1" && range.Text.Contains("1 point)"),
                "gear field updates tray");
            gearSlider.Value = 10;
            Check(track.Value == 10 && pointsField.Text == "10" && new WeeklyRingRange(directory).Points == 10,
                "gear slider updates tray");
            ControlKey(pointsField.TextBox, Forms.Keys.Escape);
            Check(tray.Visible && !track.Visible, "Escape from weekly range returns to tray");

            await CheckEditor(pacer, directory);
            Check(!w.IsVisible && rootCloses == 0 && tray.Visible, "one continuous tray session");
            OutsideClick(card);
            Check(!tray.Visible && rootCloses == 1 && new Budget(directory).AllowanceTime == 885,
                "outside press closes tray, discarding unsaved editor draft");
            tray.Show(area.Location);
            top.Select();
            MenuKey(tray, Forms.Keys.Enter);
            Check(tray.Visible && top.Checked && gearTop.IsChecked, "keyboard toggle keeps tray open");
            MenuKey(tray, Forms.Keys.Enter);
            Check(tray.Visible && !top.Checked && !gearTop.IsChecked, "keyboard corrects toggle");
            Click(tray.Items["AllowanceTime"]);
            var field = (Forms.ToolStripTextBox)((Item)tray.Items["AllowanceTime"]).DropDownItems["Time"];
            TypeField(field, "0300");
            Click(opacity);
            await Task.Delay(80);
            Check(slider.Visible && tray.Visible && new Budget(directory).AllowanceTime == 885,
                "move directly from editor to slider without saving a draft");
            OutsideClick(card);
            Check(!tray.Visible && !slider.Visible, "outside click from focused opacity slider");
            tray.Show(area.Location);
            Click(tray.Items[0]);
            await Task.Delay(160);
            Check(!tray.Visible && w.IsVisible, "Open still dismisses the tray and shows the dashboard");
            var main = w.RestoreBounds;
            snap.DropDownItems[3].PerformClick();
            await Task.Delay(120);
            var end = card.PointToScreen(new Point(card.ActualWidth, card.ActualHeight));
            Check(card == pacer.IndependentWindow && !card.IsHitTestVisible && w.RestoreBounds == main &&
                end.X == area.Right && end.Y == area.Bottom, "move locked card alone");
            card.Close();
            DashboardMouseTests.ShiftClick((System.Windows.Controls.Button)w.FindName("CompactMode"));
            await Task.Delay(120);
            w.Close();
            Check(!w.IsVisible, "ordinary compact hidden");
            tray.Show(area.Location);
            snap.ShowDropDown();
            Click(snap.DropDownItems[2]);
            await Task.Delay(120);
            Check(w.IsVisible && !w.IsHitTestVisible && pacer.IndependentWindow == null &&
                tray.Visible && snap.DropDown.Visible, "restore locked compact without dismissing");
            Click(top);
            Check(tray.Visible && !snap.DropDown.Visible, "move between snap and settings");
            Click(top);
            SettingsTests.CheckTopmost(w, true);
            slider.Value = 64;
            CompactTests.CheckOpacity(w, 64, true);
            var lower = w.PointToScreen(new Point(0, w.ActualHeight));
            Check(lower.X == area.Left && lower.Y == area.Bottom, "ordinary compact lower left");
            Click(tray.Items["LockCompact"]);
            Click(tray.Items[1]);
            Check(!tray.Visible, "Refresh still dismisses normally");
            await Checks.Ready(w);
            w.Close();
            using (var owner = new Forms.Form { ShowInTaskbar = false, Width = 100, Height = 100 })
            {
                owner.Show();
                await Task.Delay(100);
                Check(!w.IsVisible && !w.IsActive, "unlocked card hidden before tray command");
                tray.Show(area.Location);
                snap.ShowDropDown();
                Click(snap.DropDownItems[3]);
                await Task.Delay(150);
                Check(w.IsVisible && !w.IsActive && tray.Visible && snap.DropDown.Visible,
                    "restoring an unlocked compact leaves the tray in control");
                OutsideClick(w);
                Check(!tray.Visible && !snap.DropDown.Visible, "outside click after restoring ordinary compact");
            }
            Console.WriteLine("Continuous tray settings, time editor, opacity, snaps, keyboard and dismissal passed.");
        }
    }
}
