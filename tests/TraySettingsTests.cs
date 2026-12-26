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

        internal static async Task Run(Controller pacer, string directory)
        {
            var w = pacer.Window;
            pacer.Start(true);
            await Checks.Ready(w);
            var tray = Checks.Menu(pacer);
            var area = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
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
            snap.DropDownItems[0].PerformClick();
            tray.Close();
            await Task.Delay(150);
            var card = pacer.IndependentWindow;
            Check(!w.IsVisible && !w.IsLoaded && card != null && card.IsVisible, "hidden tray start opens only card");
            var origin = card.PointToScreen(new Point());
            Check(origin.X == area.Left && origin.Y == area.Top, "invocation work area");

            var forecast = ((Item)tray.Items["ForecastRefresh"]).DropDownItems.Cast<Item>().ToArray();
            var gearForecast = (MenuItem)w.FindName("ForecastRefresh");
            gearForecast.IsEnabled = false;
            Check(!tray.Items["ForecastRefresh"].Enabled, "disabled forecast follows gear");
            gearForecast.IsEnabled = true;
            forecast[1].PerformClick();
            forecast[1].PerformClick();
            Check(forecast.Single(i => i.Checked) == forecast[1] && ((MenuItem)gearForecast.Items[1]).IsChecked &&
                new ForecastInterval(directory).Seconds == 15, "exclusive and persisted interval");
            ((MenuItem)gearForecast.Items[3]).IsChecked = true;
            Check(forecast.Single(i => i.Checked) == forecast[3], "gear updates tray interval");
            var top = (Item)tray.Items["AlwaysOnTop"];
            top.PerformClick();
            Check(new AlwaysOnTopChoice(directory).AlwaysOnTop && ((MenuItem)w.FindName("AlwaysOnTop")).IsChecked,
                "topmost persisted from tray");
            SettingsTests.CheckTopmost(card, true);
            ((MenuItem)w.FindName("AlwaysOnTop")).IsChecked = false;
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
            snap.DropDownItems[2].PerformClick();
            await Task.Delay(120);
            Check(w.IsVisible && !w.IsHitTestVisible && pacer.IndependentWindow == null, "restore locked compact");
            top.PerformClick();
            top.PerformClick();
            SettingsTests.CheckTopmost(w, true);
            slider.Value = 64;
            CompactTests.CheckOpacity(w, 64, true);
            var lower = w.PointToScreen(new Point(0, w.ActualHeight));
            Check(lower.X == area.Left && lower.Y == area.Bottom, "ordinary compact lower left");
            Console.WriteLine("Tray settings, live opacity, hidden startup, lock and snap actions passed.");
        }
    }
}
