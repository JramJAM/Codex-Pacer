// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Pacer
{
    internal static class ResetDialog
    {
        internal static void Show(Window owner, Appearance appearance, string initial, bool active,
            Func<string, string> save)
        {
            var dialog = ScheduleDialog.Load(owner, "ResetDialog.xaml");
            var date = (TextBox)dialog.FindName("Date");
            var time = (TextBox)dialog.FindName("Time");
            var notice = (TextBlock)dialog.FindName("Notice");
            var clear = (Button)dialog.FindName("Clear");
            var parts = initial.Split(' ');
            date.Text = parts[0];
            time.Text = parts[1];
            Action<string> apply = value => {
                string error = save(value);
                if (error == null) dialog.DialogResult = true;
                else ScheduleDialog.Error(notice, error);
            };
            var submit = new RoutedCommand();
            foreach (var field in new[] { date, time })
            {
                field.GotKeyboardFocus += delegate { field.SelectAll(); };
                field.TextChanged += delegate { notice.Visibility = Visibility.Collapsed; };
                field.InputBindings.Add(new KeyBinding(submit, Key.Enter, ModifierKeys.None));
            }
            dialog.Loaded += delegate { date.Focus(); };
            clear.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            clear.Click += delegate { apply("clear"); };
            ((Button)dialog.FindName("Cancel")).Click += delegate { dialog.DialogResult = false; };
            ((Button)dialog.FindName("Save")).Command = submit;
            dialog.CommandBindings.Add(new CommandBinding(submit, delegate {
                var minutes = AllowanceDialog.Parse(time.Text);
                if (minutes.HasValue)
                    apply(date.Text.Trim() + " " + DateTime.Today.AddMinutes(minutes.Value)
                        .ToString("HH:mm", CultureInfo.InvariantCulture));
                else ScheduleDialog.Error(notice, "Enter a time from 00:00 to 23:59.", time);
            }));
            ScheduleDialog.Show(owner, appearance, dialog);
        }
    }
}
