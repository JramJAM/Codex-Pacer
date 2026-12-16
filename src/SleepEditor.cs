using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Pacer
{
    internal sealed class SleepEditor
    {
        readonly CheckBox toggle;
        readonly TextBox hours, bedtime;
        readonly TextBlock notice, summary;
        internal readonly SleepChoice Choice;
        internal event Action Changed;

        internal SleepEditor(Window window, SleepChoice choice)
        {
            Choice = choice;
            toggle = (CheckBox)window.FindName("SleepToggle");
            hours = (TextBox)window.FindName("SleepHours");
            bedtime = (TextBox)window.FindName("Bedtime");
            notice = (TextBlock)window.FindName("SleepNotice");
            summary = (TextBlock)window.FindName("SleepSummary");
            Restore();
            Message(choice.Warning);
            window.Deactivated += delegate { Commit(); };
            toggle.Checked += delegate { Commit(); };
            toggle.Unchecked += delegate { Commit(); };
            foreach (var field in new[] { hours, bedtime })
            {
                field.GotKeyboardFocus += delegate { field.SelectAll(); };
                field.LostKeyboardFocus += delegate { Commit(); };
                field.KeyDown += (sender, e) => {
                    if (e.Key != Key.Enter) return;
                    Commit();
                    field.SelectAll();
                    e.Handled = true;
                };
            }
        }

        void Message(string message)
        {
            notice.Text = message;
            notice.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        }

        void Restore()
        {
            hours.Text = Choice.HoursText;
            bedtime.Text = Choice.BedtimeText;
            toggle.IsChecked = Choice.Enabled;
            summary.Text = Choice.Enabled ? "Every night, local time. Target pauses. Usage still counts." :
                "Optional · Exclude these hours every night, in local time.";
        }

        internal void Commit()
        {
            bool enabled = toggle.IsChecked == true;
            if (enabled == Choice.Enabled && hours.Text == Choice.HoursText && bedtime.Text == Choice.BedtimeText)
                return;
            TimeSpan duration, start;
            if (!SleepChoice.TryDuration(hours.Text, out duration) || !SleepChoice.TryBedtime(bedtime.Text, out start))
            {
                Restore();
                Message("Previous schedule kept. Enter 0.02 to 23.99 hours, such as 7.5, and a bedtime like 23:00 or 11 PM.");
                return;
            }
            Choice.Set(enabled, duration, start);
            Restore();
            Message(Choice.Warning);
            if (Changed != null) Changed();
        }
    }
}
