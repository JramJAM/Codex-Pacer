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
        internal static void Attach(ToolStripMenuItem menu, Dashboard view, Budget budget, Func<int?, bool> save)
        {
            var automatic = new ToolStripMenuItem("&Automatic") { Name = "Automatic" };
            var custom = new ToolStripMenuItem("&Custom") { Name = "Custom" };
            var time = new ToolStripTextBox {
                Name = "Time", AccessibleName = "Custom local time (24-hour clock)",
                BorderStyle = BorderStyle.FixedSingle, AutoSize = false, Width = 190
            };
            var status = new ToolStripLabel { Name = "Status" };
            var submit = new ToolStripMenuItem("&Save") { Name = "Save" };
            var cancel = new ToolStripMenuItem("Cance&l") { Name = "Cancel" };
            menu.DropDownItems.AddRange(new ToolStripItem[] { automatic, custom, time, status, submit, cancel });

            const string hint = "24-hour time, e.g. 14:30";
            const string format = "HH':'mm";
            string resetTime = "", draft = "";
            Action<bool> choose = useCustom => {
                automatic.Checked = !useCustom;
                custom.Checked = useCustom;
                time.Enabled = useCustom;
                time.Text = useCustom ? draft : resetTime;
                status.Text = useCustom ? hint : "Follows the weekly reset";
            };
            Action load = delegate {
                var saved = budget.AllowanceTime;
                var reset = budget.Last == null ? (DateTime?)null : budget.Last.Reset.LocalDateTime;
                resetTime = reset.HasValue ? reset.Value.ToString(format, CultureInfo.InvariantCulture) : "";
                var initial = saved.HasValue ? DateTime.Today.AddMinutes(saved.Value) : reset ?? DateTime.Now;
                draft = initial.ToString(format, CultureInfo.InvariantCulture);
                choose(saved.HasValue);
            };
            Action style = delegate {
                time.BackColor = TrayMenu.Token(view.Window, "Input");
                time.ForeColor = TrayMenu.Token(view.Window, "InputText");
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
            time.TextChanged += delegate { status.Text = hint; };
            submit.Click += delegate {
                int? value = custom.Checked ? AllowanceDialog.Parse(time.Text) : null;
                if (custom.Checked && !value.HasValue)
                {
                    status.Text = "Use 00:00 to 23:59";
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
