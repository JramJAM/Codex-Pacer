// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Pacer
{
    internal sealed class ResetDialog
    {
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        readonly Window dialog;
        readonly UniformGrid days;
        readonly TextBox dateText, time;
        readonly Button hour, minute, meridiem;
        const string TimeFormat = "h:mm tt";
        readonly TextBlock notice;
        readonly Func<string, string> save;
        DateTime value;
        bool syncing;

        internal static void Show(Window owner, Appearance appearance, string initial, bool active,
            Func<string, string> save)
        {
            var editor = new ResetDialog(owner, initial, active, save);
            ScheduleDialog.Show(owner, appearance, editor.dialog);
        }

        ResetDialog(Window owner, string initial, bool active, Func<string, string> save)
        {
            this.save = save;
            dialog = ScheduleDialog.Load(owner, "ResetDialog.xaml");
            days = (UniformGrid)dialog.FindName("Date");
            dateText = (TextBox)dialog.FindName("DateText");
            time = (TextBox)dialog.FindName("Time");
            notice = (TextBlock)dialog.FindName("Notice");
            hour = Picker("Hour", 12, n => (n + 1).ToString(Invariant),
                () => (value.Hour + 11) % 12, n => (n + 1) % 12 + value.Hour / 12 * 12, n => value.Minute);
            minute = Picker("Minute", 60, n => n.ToString("00", Invariant),
                () => value.Minute, n => value.Hour, n => n);
            meridiem = Picker("Meridiem", 2, n => n == 0 ? "AM" : "PM",
                () => value.Hour / 12, n => value.Hour % 12 + n * 12, n => value.Minute);
            var clear = (Button)dialog.FindName("Clear");
            value = DateTime.ParseExact(initial, "yyyy-MM-dd HH:mm", Invariant);
            for (int i = 0; i <= 7; i++)
            {
                var button = new RadioButton { Style = (Style)dialog.FindResource("Day") };
                button.Click += delegate {
                    var today = DateTime.Today;
                    if (!today.Equals(days.Tag))
                    {
                        PreviewDay(today);
                        return;
                    }
                    value = (DateTime)button.Tag + value.TimeOfDay;
                    Display(true, false);
                };
                days.Children.Add(button);
            }
            Display(true, true);
            var submit = new RoutedCommand();
            foreach (var field in new[] { dateText, time })
            {
                field.GotKeyboardFocus += delegate { field.SelectAll(); };
                field.TextChanged += delegate { Preview(field); };
                field.LostKeyboardFocus += delegate { Commit(field, false); };
                field.InputBindings.Add(new KeyBinding(submit, Key.Enter, ModifierKeys.None));
            }
            // A reset editor can stay open across midnight or a suspended session.
            // Change only the available days, never the stored date or a draft.
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += delegate {
                var today = DateTime.Today;
                if (!today.Equals(days.Tag)) PreviewDay(today);
            };
            dialog.Loaded += delegate {
                int index = (value.Date - (DateTime)days.Tag).Days;
                if (index >= 0 && index < days.Children.Count) days.Children[index].Focus();
                else dateText.Focus();
                timer.Start();
            };
            dialog.Closed += delegate { timer.Stop(); };
            clear.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            clear.Click += delegate { Apply("clear"); };
            ((Button)dialog.FindName("Cancel")).Click += delegate { dialog.DialogResult = false; };
            ((Button)dialog.FindName("Save")).Command = submit;
            dialog.CommandBindings.Add(new CommandBinding(submit, delegate {
                if (Commit(dateText, true) && Commit(time, true))
                    Apply(value.ToString("yyyy-MM-dd HH:mm", Invariant));
            }));
        }

        void Apply(string input)
        {
            string error = save(input);
            if (error == null) dialog.DialogResult = true;
            else ScheduleDialog.Error(notice, error);
        }

        // Never reformat a field while the user is still typing. In particular,
        // the digits of a year must not change the stored time while entering a date.
        void Preview(TextBox field)
        {
            if (syncing) return;
            notice.Visibility = Visibility.Collapsed;
            if (field == dateText) PreviewDay(DateTime.Today);
            else
            {
                var input = new ResetInput(time.Text, DateTime.Today);
                ShowTime(input.Error == null && input.Minutes.HasValue ? input.Minutes.Value :
                    value.Hour * 60 + value.Minute);
            }
        }

        void PreviewDay(DateTime today)
        {
            var input = new ResetInput(dateText.Text, today, true);
            ShowDays(days, today, input.Error == null && input.Day.HasValue ? input.Day.Value : value.Date);
        }

        bool Commit(TextBox field, bool report)
        {
            if (syncing) return true;
            bool isDate = field == dateText;
            if (field.Text == value.ToString(isDate ? "yyyy-MM-dd" : TimeFormat, Invariant)) return true;
            var input = new ResetInput(field.Text, DateTime.Today, isDate);
            var error = input.Error;
            // A cross-field shortcut must not discard a second unfinished edit.
            var other = isDate ? time : dateText;
            if (error == null && (isDate ? input.Minutes.HasValue : input.Day.HasValue) &&
                other.Text != value.ToString(isDate ? TimeFormat : "yyyy-MM-dd", Invariant))
                error = "Finish the other field before using this shortcut.";
            if (error != null)
            {
                if (report) ScheduleDialog.Error(notice, error, field);
                return false;
            }
            value = (input.Day ?? value.Date) + (input.Minutes.HasValue ?
                TimeSpan.FromMinutes(input.Minutes.Value) : value.TimeOfDay);
            Display(isDate || input.Day.HasValue, !isDate || input.Minutes.HasValue);
            return true;
        }

        internal static void ShowDays(UniformGrid days, DateTime today, DateTime selected)
        {
            // Calendar dates advance by one even across short and long DST days.
            int offset = 0;
            foreach (RadioButton button in days.Children)
            {
                var day = today.AddDays(offset++);
                if (!day.Equals(button.Tag))
                {
                    button.Tag = day;
                    var title = day == today ? "Today" : day.ToString("ddd", Invariant);
                    button.Content = title + "\n" + day.ToString("MMM d", Invariant);
                    var full = day.ToString("dddd, MMMM d, yyyy", Invariant);
                    AutomationProperties.SetName(button, day == today ? "Today, " + full : full);
                    button.ToolTip = full;
                }
                button.IsChecked = day == selected;
            }
            days.Tag = today;
        }

        void ShowTime(int minutes)
        {
            SetLabel(hour, (minutes / 60 + 11) % 12);
            SetLabel(meridiem, minutes / 720);
            SetLabel(minute, minutes % 60);
        }

        void SetLabel(Button button, int number)
        {
            string prefix = button == meridiem ? "" : button.Name + "  ";
            string label = prefix + ((MenuItem)button.ContextMenu.Items[number]).Header;
            button.Content = label + "   ▾";
            AutomationProperties.SetName(button, label);
        }

        void Display(bool showDate, bool showTime)
        {
            if (showDate) ShowDays(days, DateTime.Today, value.Date);
            syncing = true;
            if (showDate) dateText.Text = value.ToString("yyyy-MM-dd", Invariant);
            if (showTime)
            {
                time.Text = value.ToString(TimeFormat, Invariant);
                ShowTime(value.Hour * 60 + value.Minute);
            }
            syncing = false;
            notice.Visibility = Visibility.Collapsed;
        }

        Button Picker(string name, int count, Func<int, string> label, Func<int> selected,
            Func<int, int> hourFor, Func<int, int> minuteFor)
        {
            var button = (Button)dialog.FindName(name);
            var menu = button.ContextMenu;
            menu.PlacementTarget = button;
            menu.Resources.MergedDictionaries.Add(dialog.Resources);
            // Scale the cells so the popup measures the full grid at large text sizes.
            var scale = new System.Windows.Data.Binding("LayoutTransform") { Source = dialog.FindName("Page") };
            for (int n = 0; n < count; n++)
            {
                int number = n;
                var option = new MenuItem {
                    Header = label(number),
                    Style = (Style)dialog.FindResource("TimeOption")
                };
                option.SetBinding(FrameworkElement.LayoutTransformProperty, scale);
                option.Click += delegate {
                    value = value.Date.AddHours(hourFor(number))
                        .AddMinutes(minuteFor(number));
                    Display(false, true);
                    button.Focus();
                };
                menu.Items.Add(option);
            }
            button.Click += delegate { menu.IsOpen = true; };
            menu.Opened += delegate {
                int current = selected();
                foreach (MenuItem option in menu.Items) option.IsChecked = option == menu.Items[current];
                ((MenuItem)menu.Items[current]).Focus();
            };
            return button;
        }
    }
}
