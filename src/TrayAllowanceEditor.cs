// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.Windows.Forms;

namespace Pacer
{
    // Keep the editor inside the menu's focus and dismissal boundary. The
    // dashboard dialog and this editor use the same parser and save operation.
    internal static class TrayAllowanceEditor
    {
        static ToolStripComboBox Picker(string name, int count, Func<int, string> label)
        {
            var picker = new ToolStripComboBox {
                Name = name, AccessibleName = name == "Meridiem" ? "AM or PM" : name,
                DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 190
            };
            for (int i = 0; i < count; i++) picker.Items.Add(label(i));
            return picker;
        }

        internal static void Attach(ToolStripMenuItem menu, Dashboard view, Budget budget, Func<int?, bool> save)
        {
            var automatic = new ToolStripMenuItem("&Automatic") { Name = "Automatic" };
            var custom = new ToolStripMenuItem("&Custom") { Name = "Custom" };
            var time = new ToolStripTextBox {
                Name = "Time", AccessibleName = "Custom local time (12 or 24 hours)",
                BorderStyle = BorderStyle.FixedSingle, AutoSize = false, Width = 190
            };
            var hour = Picker("Hour", 12, i => "Hour  " + (i + 1).ToString(CultureInfo.InvariantCulture));
            var minute = Picker("Minute", 60, i => "Minute  " + i.ToString("00", CultureInfo.InvariantCulture));
            var period = Picker("Meridiem", 2, i => i == 0 ? "AM" : "PM");
            var pickers = new[] { hour, minute, period };
            var status = new ToolStripLabel { Name = "Status" };
            var submit = new ToolStripMenuItem("&Save") { Name = "Save" };
            var cancel = new ToolStripMenuItem("Cance&l") { Name = "Cancel" };
            menu.DropDownItems.AddRange(new ToolStripItem[] {
                automatic, custom, time, hour, minute, period, status, submit, cancel });

            const string hint = "Pick a time or type 9am or 14:30";
            string resetTime = "", draft = "";
            int initial = 0;
            bool syncing = false;
            Action preview = delegate {
                int? value = AllowanceDialog.Parse(time.Text);
                if (!value.HasValue && custom.Checked) value = initial;
                syncing = true;
                hour.SelectedIndex = value.HasValue ? (value.Value / 60 + 11) % 12 : -1;
                minute.SelectedIndex = value.HasValue ? value.Value % 60 : -1;
                period.SelectedIndex = value.HasValue ? value.Value / 720 : -1;
                syncing = false;
            };
            foreach (var picker in pickers)
                picker.SelectedIndexChanged += delegate {
                    if (syncing || !custom.Checked) return;
                    int hours = (hour.SelectedIndex + 1) % 12 + period.SelectedIndex * 12;
                    time.Text = AllowanceDialog.Format(hours * 60 + minute.SelectedIndex);
                };
            Action<bool> choose = useCustom => {
                automatic.Checked = !useCustom;
                custom.Checked = useCustom;
                time.Enabled = useCustom;
                foreach (var picker in pickers) picker.Enabled = useCustom;
                time.Text = useCustom ? draft : resetTime;
                preview();
                status.Text = useCustom ? hint : "Follows the weekly reset";
            };
            Action load = delegate {
                var saved = budget.AllowanceTime;
                var reset = budget.Last == null ? (DateTime?)null : budget.Last.Reset.LocalDateTime;
                var local = reset ?? DateTime.Now;
                int minutes = local.Hour * 60 + local.Minute;
                resetTime = reset.HasValue ? AllowanceDialog.Format(minutes) : "";
                initial = saved ?? minutes;
                draft = AllowanceDialog.Format(initial);
                choose(saved.HasValue);
            };
            Action style = delegate {
                time.BackColor = TrayMenu.Token(view.Window, "Input");
                time.ForeColor = TrayMenu.Token(view.Window, "InputText");
                foreach (var picker in pickers)
                {
                    picker.BackColor = time.BackColor;
                    picker.ForeColor = time.ForeColor;
                }
                menu.DropDown.Invalidate();
            };
            menu.DropDownOpening += delegate { style(); load(); };
            view.Appearance.Changed += delegate { if (menu.DropDown.Visible) style(); };
            automatic.Click += delegate {
                if (custom.Checked) draft = time.Text;
                choose(false);
            };
            custom.Click += delegate {
                if (!custom.Checked) choose(true);
                time.Focus();
                time.SelectAll();
            };
            time.TextChanged += delegate { preview(); status.Text = hint; };
            time.TextBox.LostFocus += delegate {
                if (!custom.Checked) return;
                var value = AllowanceDialog.Parse(time.Text);
                if (value.HasValue) time.Text = AllowanceDialog.Format(value.Value);
            };
            submit.Click += delegate {
                int? value = custom.Checked ? AllowanceDialog.Parse(time.Text) : null;
                if (custom.Checked && !value.HasValue)
                {
                    status.Text = "Invalid time. Try 9am or 14:30.";
                    time.Focus();
                    time.SelectAll();
                    return;
                }
                if (!save(value))
                {
                    status.Text = "Could not save the time";
                    return;
                }
                load();
                status.Text = "Saved";
            };
            cancel.Click += delegate { load(); status.Text = "Changes canceled"; };
            time.KeyDown += (sender, e) => {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                submit.PerformClick();
            };
        }
    }
}
