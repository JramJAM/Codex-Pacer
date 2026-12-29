// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace Pacer
{
    internal static class AllowanceDialog
    {
        internal static void Show(Window owner, Appearance appearance, int? minutes, DateTimeOffset? reset,
            Func<int?, bool> save)
        {
            var dialog = ScheduleDialog.Load(owner, "AllowanceDialog.xaml");
            var automatic = (RadioButton)dialog.FindName("Automatic");
            var custom = (RadioButton)dialog.FindName("Custom");
            var hint = (TextBlock)dialog.FindName("Hint");
            var notice = (TextBlock)dialog.FindName("Notice");
            var time = (TextBox)dialog.FindName("Time");
            var controls = (Panel)dialog.FindName("Clock");
            DateTime local = reset.HasValue ? reset.Value.LocalDateTime : DateTime.Now;
            int automaticMinutes = local.Hour * 60 + local.Minute;
            int lastCustom = minutes ?? automaticMinutes;
            string draft = Format(lastCustom);
            var clock = new TimePicker(dialog, picked => {
                lastCustom = picked;
                time.Text = Format(picked);
                notice.Visibility = Visibility.Collapsed;
            });

            time.GotKeyboardFocus += delegate { time.SelectAll(); };
            time.TextChanged += delegate {
                notice.Visibility = Visibility.Collapsed;
                if (time.IsEnabled) clock.Show(Parse(time.Text) ?? lastCustom);
            };
            time.LostKeyboardFocus += delegate {
                if (!time.IsEnabled) return;
                int? parsed = Parse(time.Text);
                if (!parsed.HasValue) return; // Keep unfinished edits intact.
                lastCustom = parsed.Value;
                time.Text = Format(lastCustom);
            };
            automatic.Checked += delegate {
                notice.Visibility = Visibility.Collapsed;
                controls.IsEnabled = time.IsEnabled = false;
                time.Text = reset.HasValue ? Format(automaticMinutes) : "";
                clock.Show(reset.HasValue ? (int?)automaticMinutes : null);
                hint.Text = reset.HasValue ?
                    "Use the weekly reset time each day (" + time.Text + " local time)." :
                    "Use the weekly reset time once Codex reports it.";
            };
            custom.Unchecked += delegate { draft = time.Text; };
            custom.Checked += delegate {
                controls.IsEnabled = time.IsEnabled = true;
                time.Text = draft;
                clock.Show(Parse(draft) ?? lastCustom);
                if (dialog.IsLoaded) time.Focus();
                notice.Visibility = Visibility.Collapsed;
                hint.Text = "Pick a time or type 9am, 245pm or 14:45. The weekly reset still takes priority if it comes first.";
            };
            var selected = minutes.HasValue ? custom : automatic;
            selected.IsChecked = true;
            dialog.Loaded += delegate { if (minutes.HasValue) time.Focus(); else automatic.Focus(); };
            ((Button)dialog.FindName("Cancel")).Click += delegate { dialog.DialogResult = false; };
            var submit = new RoutedCommand();
            time.InputBindings.Add(new KeyBinding(submit, Key.Enter, ModifierKeys.None));
            ((Button)dialog.FindName("Save")).Command = submit;
            dialog.CommandBindings.Add(new CommandBinding(submit, delegate {
                int? value = null;
                if (custom.IsChecked == true)
                {
                    value = Parse(time.Text);
                    if (!value.HasValue)
                    {
                        ScheduleDialog.Error(notice, "Enter a time such as 9am, 245pm or 14:45.", time);
                        return;
                    }
                }
                if (value.HasValue) time.Text = Format(value.Value);
                if (save(value)) dialog.DialogResult = true;
                else ScheduleDialog.Error(notice, "Could not save the time. Check your settings folder permissions and try again.");
            }));

            ScheduleDialog.Show(owner, appearance, dialog);
        }

        internal static int? Parse(string text)
        {
            return ResetInput.ParseTime(text);
        }

        internal static string Format(int minutes)
        {
            return DateTime.MinValue.AddMinutes(minutes).ToString(TimePicker.Format, CultureInfo.InvariantCulture);
        }
    }

    internal static class ScheduleDialog
    {
        internal static Window Load(Window owner, string resource)
        {
            Window dialog;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                dialog = (Window)XamlReader.Load(stream);
            // A tray-only launch may not have created the dashboard HWND yet.
            if (owner.IsVisible) dialog.Owner = owner;
            else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.Resources.MergedDictionaries.Add(owner.Resources);
            return dialog;
        }

        internal static void Show(Window owner, Appearance appearance, Window dialog)
        {
            var page = (StackPanel)dialog.FindName("Page");
            Action apply = delegate {
                double scale = appearance.StyleDialog(dialog);
                page.LayoutTransform = new ScaleTransform(scale, scale);
                var target = dialog.Owner ?? dialog;
                var area = Screen.FromHandle(new WindowInteropHelper(target).Handle).WorkingArea;
                var dpi = VisualTreeHelper.GetDpi(target);
                dialog.MaxWidth = area.Width / dpi.DpiScaleX;
                dialog.MaxHeight = area.Height / dpi.DpiScaleY;
            };
            DependencyPropertyChangedEventHandler hide = delegate { if (!owner.IsVisible) dialog.Close(); };
            apply();
            dialog.SourceInitialized += delegate { apply(); };
            appearance.Changed += apply;
            owner.IsVisibleChanged += hide;
            try { appearance.ShowDialog(dialog); }
            finally
            {
                owner.IsVisibleChanged -= hide;
                appearance.Changed -= apply;
            }
        }

        internal static void Error(TextBlock notice, string message, TextBox field = null)
        {
            notice.Text = message;
            notice.Visibility = Visibility.Visible;
            notice.BringIntoView();
            if (field != null)
            {
                field.Focus();
                field.SelectAll();
            }
        }
    }
}
