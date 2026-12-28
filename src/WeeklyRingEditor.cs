// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using Forms = System.Windows.Forms;

namespace Pacer
{
    // Both menus edit the same setting. Leave incomplete input alone until the
    // field loses focus, without ever sending invalid values to the display.
    internal static class WeeklyRingEditor
    {
        internal static void Attach(Dashboard view, Forms.ToolStripMenuItem item, WeeklyRingRange range, Action redraw)
        {
            var window = view.Window;
            var gear = (MenuItem)window.FindName("WeeklyRingSetting");
            var field = (TextBox)window.FindName("WeeklyRingPoints");
            var slider = (Slider)window.FindName("WeeklyRingSlider");
            var trayField = new Forms.ToolStripTextBox {
                Name = "WeeklyRingPoints", AccessibleName = "Weekly Ring Range in points",
                ToolTipText = "Type a whole number from 1 to 100.", AutoSize = false, Width = 200,
                BorderStyle = Forms.BorderStyle.FixedSingle
            };
            var traySlider = new Forms.TrackBar {
                AccessibleName = "Weekly Ring Range in points", TickStyle = Forms.TickStyle.None,
                Minimum = (int)slider.Minimum, Maximum = (int)slider.Maximum, Width = 200,
                SmallChange = (int)slider.SmallChange, LargeChange = (int)slider.LargeChange
            };
            item.DropDownItems.Add(trayField);
            item.DropDownItems.Add(new Forms.ToolStripControlHost(traySlider) { Name = "WeeklyRingSlider" });
            bool syncing = false;
            Action sync = delegate {
                if (syncing) return;
                syncing = true;
                try
                {
                    string text = range.Points.ToString(CultureInfo.InvariantCulture);
                    if (field.Text != text) field.Text = text;
                    if (trayField.Text != text) trayField.Text = text;
                    slider.Value = traySlider.Value = range.Points;
                    item.Text = "Weekly Ring Ran&ge (" + text + (range.Points == 1 ? " point)" : " points)");
                }
                finally { syncing = false; }
            };
            Action<int> select = points => {
                if (syncing) return;
                range.Select(points);
                sync();
                redraw();
            };
            Action<string> edit = text => {
                int points;
                if (WeeklyRingRange.TryParse(text, out points)) select(points);
            };
            sync();
            slider.ValueChanged += delegate { select((int)Math.Round(slider.Value)); };
            traySlider.ValueChanged += delegate { select(traySlider.Value); };
            field.TextChanged += delegate { edit(field.Text); };
            trayField.TextChanged += delegate { edit(trayField.Text); };
            field.LostKeyboardFocus += delegate { sync(); };
            trayField.TextBox.LostFocus += delegate { sync(); };
            view.Settings.ContextMenu.Closed += delegate { sync(); };
            item.DropDownClosed += delegate { sync(); };

            gear.GotKeyboardFocus += (sender, e) => {
                if (e.OriginalSource == gear) field.Focus();
            };
            field.GotKeyboardFocus += delegate { field.SelectAll(); };
            field.PreviewKeyDown += (sender, e) => {
                if (e.Key == Key.Enter) { sync(); field.SelectAll(); }
                else if (e.Key == Key.Up) ((Slider)window.FindName("CompactOpacity")).Focus();
                else if (e.Key == Key.Down || (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None))
                    slider.Focus();
                else return;
                e.Handled = true;
            };
            slider.PreviewKeyDown += (sender, e) => {
                if (e.Key == Key.Up || (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Shift)) field.Focus();
                else if (e.Key == Key.Down) view.AlwaysOnTop.Focus();
                else return;
                e.Handled = true;
            };

            Action style = delegate {
                trayField.BackColor = TrayMenu.Token(window, "Input");
                trayField.ForeColor = TrayMenu.Token(window, "InputText");
                traySlider.BackColor = TrayMenu.Token(window, "Card");
            };
            item.DropDownOpening += delegate { style(); };
            view.Appearance.Changed += delegate { if (item.DropDown.Visible) style(); };
            item.DropDownOpened += delegate { trayField.Focus(); trayField.SelectAll(); };
            trayField.KeyDown += (sender, e) => {
                if (e.KeyCode == Forms.Keys.Enter) { sync(); trayField.SelectAll(); }
                else if (e.KeyCode == Forms.Keys.Down || e.KeyCode == Forms.Keys.Tab) traySlider.Focus();
                else return;
                e.SuppressKeyPress = true;
            };
            traySlider.KeyDown += (sender, e) => {
                if (e.KeyCode != Forms.Keys.Up && e.KeyCode != Forms.Keys.Tab) return;
                trayField.Focus();
                trayField.SelectAll();
                e.SuppressKeyPress = true;
            };
        }
    }
}
