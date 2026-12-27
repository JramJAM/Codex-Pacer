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
            var date = (System.Windows.Controls.Calendar)dialog.FindName("Date");
            var selected = (TextBlock)dialog.FindName("SelectedDay");
            var time = (TextBox)dialog.FindName("Time");
            var notice = (TextBlock)dialog.FindName("Notice");
            var clear = (Button)dialog.FindName("Clear");
            var parts = initial.Split(' ');
            var initialDate = DateTime.ParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            date.Language = System.Windows.Markup.XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
            date.FirstDayOfWeek = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
            date.DisplayDateStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            date.BlackoutDates.AddDatesInPast();
            date.SelectedDatesChanged += delegate {
                notice.Visibility = Visibility.Collapsed;
                selected.Text = date.SelectedDate.HasValue ? date.SelectedDate.Value.ToString("ddd, MMM d, yyyy") : "Choose a day";
            };
            date.DisplayDate = initialDate;
            date.SelectedDate = initialDate;
            time.Text = parts[1];
            Action<string> apply = value => {
                string error = save(value);
                if (error == null) dialog.DialogResult = true;
                else ScheduleDialog.Error(notice, error);
            };
            var submit = new RoutedCommand();
            time.GotKeyboardFocus += delegate { time.SelectAll(); };
            time.TextChanged += delegate { notice.Visibility = Visibility.Collapsed; };
            time.InputBindings.Add(new KeyBinding(submit, Key.Enter, ModifierKeys.None));
            dialog.Loaded += delegate { date.Focus(); };
            clear.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            clear.Click += delegate { apply("clear"); };
            ((Button)dialog.FindName("Cancel")).Click += delegate { dialog.DialogResult = false; };
            ((Button)dialog.FindName("Save")).Command = submit;
            dialog.CommandBindings.Add(new CommandBinding(submit, delegate {
                var minutes = AllowanceDialog.Parse(time.Text);
                if (!date.SelectedDate.HasValue) ScheduleDialog.Error(notice, "Choose a date on the calendar.");
                else if (minutes.HasValue)
                    apply(date.SelectedDate.Value.AddMinutes(minutes.Value).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                else ScheduleDialog.Error(notice, "Enter a time from 00:00 to 23:59.", time);
            }));
            ScheduleDialog.Show(owner, appearance, dialog);
        }
    }
}
